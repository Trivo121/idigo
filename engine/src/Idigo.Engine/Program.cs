using System.Text;
using Idigo.Contract;
using Idigo.Engine;
using Idigo.Engine.Indexing;

// idigo-engine --data <folder>             answers the app
// idigo-engine --data <folder> --indexer   reads pictures. Started by the first one.
if (args is not ["--data", { Length: > 0 } folder, ..])
{
    Console.Error.WriteLine("Usage: idigo-engine --data <folder>");
    return 2;
}
var app = new AppFolder(folder);
// Only messages may go to standard output. A forgotten Console.WriteLine must not break the connection.
var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { NewLine = "\n" };
Console.SetOut(TextWriter.Null);

if (args.Contains("--indexer")) return IndexerProgram.Run(app, input, output);

Log.Open(app, "engine");
// On a laptop with two cores, two requests that wait for a model or a disk would hold up all others.
ThreadPool.SetMinThreads(Math.Max(8, Environment.ProcessorCount), Environment.ProcessorCount);
AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("the engine", (Exception)e.ExceptionObject);
TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("a task", e.Exception); e.SetObserved(); };
new Rpc(input, output).Run(send => new App(app, send));
return 0;
