namespace Idigo.Index;

/// <summary>From the engine to the indexer, one line of JSON. Each one replaces the one before.</summary>
public sealed record Orders
{
    public bool Paused { get; init; } = true;
    public int Threads { get; init; } = 2;
    /// <summary>How long to rest after each picture, compared with the time it took. 1 is as long.</summary>
    public double Rest { get; init; }
    /// <summary>Whether the picture model is there and wanted.</summary>
    public bool Pictures { get; init; }
    /// <summary>The user is away and the PC is plugged in, so difficult pages can be read again.</summary>
    public bool SecondLook { get; init; }
    /// <summary>The user asked for speed and is away. Otherwise Windows runs the indexer in its efficiency mode.</summary>
    public bool FullSpeed { get; init; }
    /// <summary>Goes up when files were added, changed or removed.</summary>
    public long Library { get; init; }
    /// <summary>What the user is looking at now and has no thumbnail yet.</summary>
    public long[] Urgent { get; init; } = [];
    /// <summary>Goes up when the user asks to try skipped files again.</summary>
    public int Retry { get; init; }
}

/// <summary>From the indexer to the engine, when something changed.</summary>
/// <param name="Working">False when everything is done, up to the state of the library named in <paramref name="Library"/>.</param>
/// <param name="PictureMs">What one picture took on average lately. 0 when not known yet.</param>
public sealed record Report(bool Working, long Library, double PictureMs, double TextMs);
