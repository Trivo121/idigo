using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using Microsoft.ML.OnnxRuntime;

namespace Idigo.Vision;

/// <summary>How every model is opened.</summary>
static class Models
{
    static Models()
    {
        // On Windows this library reports usage to Microsoft by default. Nothing may leave this PC.
        OrtEnv.Instance().DisableTelemetryEvents();
    }

    public static InferenceSession Open(string file, int threads)
    {
        using var options = new SessionOptions
        {
            IntraOpNumThreads = threads, InterOpNumThreads = 1,
            // Slightly slower, but gives memory back after each picture.
            EnableCpuMemArena = false,
            LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_FATAL,
        };
        // Otherwise the threads keep the processor busy for a while after each picture, waiting for more work.
        options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        return new InferenceSession(file, options);
    }

    /// <summary>
    /// Whether the processor adds up eight-bit numbers without overflowing (VNNI). Without it, the
    /// smaller picture model quietly gives wrong results, so another file is used.
    /// </summary>
    public static bool HasVnni { get; } =
        RuntimeInformation.ProcessArchitecture == Architecture.X64 && X86Base.IsSupported
        && ((X86Base.CpuId(7, 0).Ecx & 1 << 11) != 0 || (X86Base.CpuId(7, 1).Eax & 1 << 4) != 0);
}
