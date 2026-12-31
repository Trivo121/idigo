using System.Text.Json;
using Idigo.Contract;

namespace Idigo.Engine;

/// <summary>JSON-RPC 2.0, one message per line. See docs/CONTRACT.md.</summary>
sealed class Rpc(TextReader input, TextWriter output)
{
    static readonly TimeSpan LastAnswers = TimeSpan.FromSeconds(2);
    readonly Lock writing = new();
    int running;

    sealed record Answer(long Id, object? Result) { public string Jsonrpc => "2.0"; }
    sealed record Message(string Method, object? Params) { public string Jsonrpc => "2.0"; }
    sealed record Failure(long Id, Error Error) { public string Jsonrpc => "2.0"; }
    sealed record Error(int Code, string Message, ErrorData Data);
    sealed record ErrorData(ErrorCode Code);

    /// <summary>Answers requests until the input closes, which means that the app wants the engine to quit.</summary>
    public void Run(Func<Action<string, object>, App> open)
    {
        using var app = open((method, value) => Write(new Message(method, value)));
        while (input.ReadLine() is { } line)
        {
            if (line.Length == 0) continue;
            Interlocked.Increment(ref running);
            // A slow search must not hold up the others, so answers come in any order.
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    Handle(app, line);
                }
                finally
                {
                    Interlocked.Decrement(ref running);
                }
            });
        }
        SpinWait.SpinUntil(() => Volatile.Read(ref running) == 0, LastAnswers);
    }

    void Handle(App app, string line)
    {
        long id;
        string method;
        JsonElement values;
        try
        {
            var message = JsonDocument.Parse(line).RootElement;
            (id, method) = (message.GetProperty("id").GetInt64(), message.GetProperty("method").GetString()!);
            values = message.TryGetProperty("params", out var p) ? p : default;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Log.Write("A line on the input was not a valid message.");
            return;
        }
        try
        {
            var result = app.Answer(method, values);
            // "result" must be there even when it is null.
            if (result is null) WriteLine($$"""{"jsonrpc":"2.0","id":{{id}},"result":null}""");
            else Write(new Answer(id, result));
        }
        catch (IdigoException e)
        {
            Write(new Failure(id, new Error(-32000, e.Message, new ErrorData(e.Code))));
        }
        catch (Exception e)
        {
            Log.Error(method, e);
            Write(new Failure(id, new Error(-32000, "Something went wrong.", new ErrorData(ErrorCode.Internal))));
        }
    }

    void Write(object message) => WriteLine(JsonSerializer.Serialize(message, message.GetType(), Json.Options));

    void WriteLine(string line)
    {
        lock (writing)
        {
            try
            {
                output.WriteLine(line);
                output.Flush();
            }
            catch (IOException)
            {
                // The app is gone. The input closes in a moment too.
            }
        }
    }
}
