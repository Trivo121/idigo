using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using Idigo.Contract;

namespace Idigo.Engine;

/// <summary>What the PC is doing now. The indexer steps aside when the user needs the PC.</summary>
sealed record PcState
{
    public bool OnBattery { get; init; }
    public bool BatterySaver { get; init; }
    public bool FullScreen { get; init; }
    public TimeSpan Idle { get; init; }
    public long FreeMemory { get; init; } = long.MaxValue;
    public long FreeDisk { get; init; } = long.MaxValue;
}

static partial class Pc
{
    public static PcLevel Level()
    {
        var gigabytes = Memory().Total / (1024.0 * 1024 * 1024);
        // 8 GB PCs report a little less, because the graphics part takes some of it.
        if (gigabytes < 6 || Environment.ProcessorCount < 4 || !Avx2.IsSupported) return PcLevel.Minimum;
        return gigabytes >= 7 && Environment.ProcessorCount >= 12 ? PcLevel.Comfortable : PcLevel.Standard;
    }

    public static PcState Now(AppFolder app)
    {
        var state = new PcState { FreeDisk = new DriveInfo(app.Root).AvailableFreeSpace, FreeMemory = Memory().Free };
        if (!OperatingSystem.IsWindows()) return state;
        if (GetSystemPowerStatus(out var power)) state = state with { OnBattery = power.PluggedIn == 0, BatterySaver = power.Saver == 1 };
        var input = new LastInput { Size = 8 };
        if (GetLastInputInfo(ref input)) state = state with { Idle = TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - input.Time)) };
        // 2: an app fills the screen, 3: a game, 4: a presentation.
        return SHQueryUserNotificationState(out var screen) == 0 ? state with { FullScreen = screen is 2 or 3 or 4 } : state;
    }

    static (long Total, long Free) Memory()
    {
        if (!OperatingSystem.IsWindows()) return (GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, long.MaxValue);
        var memory = new MemoryStatus { Size = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref memory) ? ((long)memory.Total, (long)memory.Available) : (long.MaxValue, long.MaxValue);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PowerStatus
    {
        public byte PluggedIn, Flag, Percent, Saver;
        public uint Left, Full;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct LastInput
    {
        public uint Size, Time;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Size, Load;
        public ulong Total, Available, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, AvailableExtended;
    }

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out PowerStatus status);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLastInputInfo(ref LastInput info);

    [LibraryImport("shell32")]
    private static partial int SHQueryUserNotificationState(out int state);
}
