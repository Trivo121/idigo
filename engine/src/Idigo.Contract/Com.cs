using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;

namespace Idigo.Contract;

/// <summary>Help for calling the parts of Windows that are COM objects.</summary>
[SupportedOSPlatform("windows")]
public static partial class Com
{
    /// <summary>Runs work on a thread of its own, of the kind that the Windows shell and the clipboard need.</summary>
    public static T OnShellThread<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>();
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task.GetAwaiter().GetResult();
    }

    public static T Create<T>(Guid kind) where T : class
    {
        const uint inThisProcess = 1;
        Check(CoCreateInstance(kind, 0, inThisProcess, typeof(T).GUID, out var made));
        return (T)made;
    }

    /// <summary>A file or folder as the shell sees it.</summary>
    public static T ShellItem<T>(string path) where T : class
    {
        Check(SHCreateItemFromParsingName(path, 0, typeof(T).GUID, out var made));
        return (T)made;
    }

    /// <summary>Must happen on the thread that made the object, so it cannot wait for the garbage collector.</summary>
    public static void Release(params object?[] made)
    {
        foreach (var one in made) (one as ComObject)?.FinalRelease();
    }

    public static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [LibraryImport("ole32")]
    private static partial int CoCreateInstance(in Guid kind, nint outer, uint context, in Guid wanted, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<object>))] out object made);

    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string path, nint context, in Guid wanted, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<object>))] out object made);
}
