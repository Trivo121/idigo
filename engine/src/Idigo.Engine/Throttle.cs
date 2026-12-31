namespace Idigo.Engine;

/// <summary>Sends at once, but not more often than allowed. The last news always arrives.</summary>
sealed class Throttle : IDisposable
{
    readonly Lock state = new();
    readonly TimeSpan gap;
    readonly Action send;
    readonly Timer timer;
    bool waiting;
    long last = -1_000_000;

    public Throttle(TimeSpan gap, Action send)
    {
        (this.gap, this.send) = (gap, send);
        timer = new Timer(_ => Send());
    }

    public void Poke()
    {
        lock (state)
        {
            if (waiting) return;
            waiting = true;
            timer.Change(TimeSpan.FromMilliseconds(Math.Max(0, last + gap.TotalMilliseconds - Environment.TickCount64)), Timeout.InfiniteTimeSpan);
        }
    }

    void Send()
    {
        lock (state) (waiting, last) = (false, Environment.TickCount64);
        try
        {
            send();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Also when the engine is closing and the database is already closed.
            Contract.Log.Error("sending news", e);
        }
    }

    public void Dispose() => timer.Dispose();
}
