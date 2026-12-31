using System.Diagnostics;
using Idigo.Tests;

// dotnet run --project tests/Idigo.FileSafety -- <empty folder on the drive to test> [operations]
//
// Deletes, restores and recycles made-up files at random, in a second process that is killed again and
// again without warning. After every kill it recovers, and then every file must still exist exactly once.
// Run it on NTFS, on an exFAT stick, and on an external disk. Real pictures are never touched.

if (args is ["--worker", var where, var from])
{
    var workspace = new Workspace(where);
    var worker = new SafetyRun(workspace, int.Parse(from));
    workspace.Trash.Recover();
    worker.Check();
    Console.WriteLine("ready");
    // Until it is killed.
    while (true)
    {
        worker.One();
        Console.WriteLine("done");
    }
}

if (args.Length == 0 || Directory.Exists(args[0]) && Directory.EnumerateFileSystemEntries(args[0]).Any())
{
    Console.WriteLine("Give the path of a new or empty folder, on the drive to test.");
    return 2;
}
var root = Path.GetFullPath(args[0]);
var wanted = args.Length > 1 ? int.Parse(args[1]) : 10_000;
var first = new Workspace(root);
SafetyRun.MakeFiles(first, 200);
first.Library.Dispose();
var random = new Random(1);
var (operations, kills) = (0, 0);
for (var clock = Stopwatch.StartNew(); operations < wanted; kills++)
{
    using var worker = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--worker", root, $"{kills}"]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
    if (worker.StandardOutput.ReadLine() != "ready")
    {
        Console.WriteLine($"FAILED after {operations} operations and {kills} kills. The files are still in {root}\n{worker.StandardError.ReadToEnd()}");
        return 1;
    }
    var counting = Task.Run(() =>
    {
        var count = 0;
        while (worker.StandardOutput.ReadLine() is not null) count++;
        return count;
    });
    Thread.Sleep(random.Next(5, 200));
    if (worker.HasExited)
    {
        Console.WriteLine($"FAILED: the worker stopped by itself. The files are still in {root}\n{worker.StandardError.ReadToEnd()}");
        return 1;
    }
    worker.Kill();
    worker.WaitForExit();
    operations += counting.Result;
    if (kills % 100 == 99) Console.WriteLine($"{operations} operations, {kills + 1} kills, {clock.Elapsed.TotalSeconds:F0} seconds");
}
using (var last = new Workspace(root))
{
    var run = new SafetyRun(last, 0);
    last.Trash.Recover();
    run.Check();
}
Console.WriteLine($"Passed: {operations} operations, {kills} kills, on {new DriveInfo(Path.GetPathRoot(root)!).DriveFormat}. Nothing lost, copied or overwritten.");
return 0;
