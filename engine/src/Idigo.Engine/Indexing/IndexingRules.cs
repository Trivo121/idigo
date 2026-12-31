using Idigo.Contract;
using Idigo.Index;

namespace Idigo.Engine.Indexing;

/// <summary>When the indexer may work, and how hard. See "Being a good guest" in docs/BACKEND.md.</summary>
static class IndexingRules
{
    const long GB = 1024L * 1024 * 1024;
    static readonly TimeSpan Away = TimeSpan.FromMinutes(2);

    public static (PausedBy? Reason, Orders Orders) Decide(PcState pc, Settings settings, bool pausedByUser, bool pictures, int cores)
    {
        PausedBy? reason =
            pausedByUser ? PausedBy.User
            : pc.BatterySaver || pc.OnBattery && !settings.IndexOnBattery ? PausedBy.Battery
            : pc.FullScreen ? PausedBy.Fullscreen
            : pc.FreeDisk < 2 * GB ? PausedBy.DiskFull
            : null;
        var away = !pc.OnBattery && pc.Idle >= Away;
        var (threads, rest) = settings.IndexSpeed switch
        {
            _ when pc.OnBattery => (1, 1.0),
            IndexSpeed.Quiet => (1, 1.0),
            IndexSpeed.Fast when away => (Math.Clamp(cores / 2, 2, 8), 0.0),
            _ => (cores >= 4 ? 2 : 1, 0.0),
        };
        return (reason, new Orders
        {
            // With little free memory the indexer lets go of its models until there is more. That passes by itself, so it is not shown.
            Paused = reason is not null || pc.FreeMemory < GB,
            Threads = threads, Rest = rest, Pictures = pictures, SecondLook = away, FullSpeed = settings.IndexSpeed == IndexSpeed.Fast && away,
        });
    }
}
