using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Idigo.Contract;
using Idigo.Index;

namespace Idigo.Engine.Indexing;

/// <summary>The indexer process. It reads orders from its input and quits when the input closes.</summary>
static partial class IndexerProgram
{
    public static readonly string TextModels = Path.Combine(AppContext.BaseDirectory, "models");

    public static int Run(AppFolder app, TextReader input, TextWriter output)
    {
        Log.Open(app, "indexer");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("the indexer", (Exception)e.ExceptionObject);
        Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;

        // After a crash of the engine, the old indexer may still be finishing a picture. Two must never write at once.
        using var only = OnlyOne(app);
        if (only is null) return 1;
        Log.Write($"The indexer started as process {Environment.ProcessId}.");

        using var indexer = new Indexer(app, TextModels, report =>
        {
            output.WriteLine(JsonSerializer.Serialize(report, Json.Options));
            output.Flush();
        });
        var listening = new Thread(() =>
        {
            var saving = (bool?)null;
            try
            {
                while (input.ReadLine() is { } line)
                {
                    var orders = JsonSerializer.Deserialize<Orders>(line, Json.Options)!;
                    if (saving != !orders.FullSpeed) SaveEnergy(!orders.FullSpeed);
                    saving = !orders.FullSpeed;
                    indexer.Obey(orders);
                }
            }
            catch (Exception e)
            {
                Log.Error("listening for orders", e);
            }
            indexer.Stop();
            // The picture being read may take a while. It is not at fault, so it must not count as a failed attempt.
            Thread.Sleep(1000);
            indexer.ForgetStarted();
            Environment.Exit(0);
        }) { IsBackground = true };
        listening.Start();
        indexer.Run();
        return 0;
    }

    static FileStream? OnlyOne(AppFolder app)
    {
        for (var n = 0; n < 100; n++)
        {
            try
            {
                return new FileStream(Path.Combine(app.Root, "indexer.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                Thread.Sleep(100);
            }
        }
        return null;
    }

    /// <summary>Windows "efficiency mode": the slower, cooler cores and a lower clock.</summary>
    static void SaveEnergy(bool on)
    {
        if (!OperatingSystem.IsWindows()) return;
        const int powerThrottling = 4;
        const uint executionSpeed = 1;
        var state = new PowerThrottling { Version = 1, Control = executionSpeed, State = on ? executionSpeed : 0 };
        SetProcessInformation(Process.GetCurrentProcess().Handle, powerThrottling, ref state, (uint)Marshal.SizeOf<PowerThrottling>());
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PowerThrottling
    {
        public uint Version, Control, State;
    }

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessInformation(nint process, int kind, ref PowerThrottling state, uint size);
}
