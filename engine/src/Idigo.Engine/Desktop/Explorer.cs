using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Idigo.Contract;

namespace Idigo.Engine.Desktop;

[SupportedOSPlatform("windows")]
static partial class Explorer
{
    /// <summary>Opens the folder with this file selected.</summary>
    public static void Show(string path) => Com.OnShellThread(() =>
    {
        var item = ILCreateFromPathW(path);
        if (item == 0) throw new IdigoException(ErrorCode.FileMissing, "This file cannot be found.");
        try
        {
            Com.Check(SHOpenFolderAndSelectItems(item, 0, 0, 0));
            return true;
        }
        finally
        {
            ILFree(item);
        }
    });

    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint ILCreateFromPathW(string path);

    [LibraryImport("shell32")]
    private static partial void ILFree(nint item);

    [LibraryImport("shell32")]
    private static partial int SHOpenFolderAndSelectItems(nint folder, uint count, nint items, uint flags);
}
