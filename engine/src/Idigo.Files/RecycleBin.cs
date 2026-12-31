using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Idigo.Contract;

namespace Idigo.Files;

public static class RecycleBin
{
    public static IRecycleBin OfThisPc() => OperatingSystem.IsWindows() ? new WindowsRecycleBin() : new NoRecycleBin();

    /// <summary>For development on other systems. Files stay in Recently Deleted.</summary>
    sealed class NoRecycleBin : IRecycleBin
    {
        public bool ExistsFor(string path) => true;
        public void Send(string path) => throw new IdigoException(ErrorCode.NotSupported, "This only works on Windows.");
    }
}

[SupportedOSPlatform("windows")]
sealed partial class WindowsRecycleBin : IRecycleBin
{
    // Ask before destroying a file that the bin cannot keep, for example because it is too large.
    const uint AllowUndo = 0x40, NoConfirmation = 0x10, NoErrorWindow = 0x400, Silent = 0x4, AskBeforeDestroying = 0x4000;
    const uint RecycleOnDelete = 0x00080000, StopAtFirstError = 0x00100000;

    public bool ExistsFor(string path) => new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Fixed;

    public void Send(string path) => Com.OnShellThread(() =>
    {
        IFileOperation? operation = null;
        object? item = null;
        var watcher = new Watcher();
        try
        {
            operation = Com.Create<IFileOperation>(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"));
            item = Com.ShellItem<IShellItem>(path);
            operation.SetOperationFlags(AllowUndo | NoConfirmation | NoErrorWindow | Silent | AskBeforeDestroying | RecycleOnDelete | StopAtFirstError);
            operation.DeleteItem((IShellItem)item, watcher);
            operation.PerformOperations();
        }
        catch (Exception e)
        {
            // Whatever it was, what counts is where the file is now. That is checked below.
            Log.Error("sending a file to the Recycle Bin", e);
        }
        finally
        {
            Com.Release(operation, item);
        }
        if (File.Exists(path)) throw new IdigoException(ErrorCode.NotSupported, "Windows can’t keep this file in the Recycle Bin. It stays in Recently Deleted.");
        if (!watcher.Recycled) Log.Write("Windows deleted a file without saying that it is in the Recycle Bin.");
        return true;
    });

    /// <summary>Stops the operation if Windows is about to destroy the file, because the bin is turned off for that drive.</summary>
    [GeneratedComClass]
    sealed partial class Watcher : IFileOperationProgressSink
    {
        const uint WillBeRecycled = 0x80;
        const int Ok = 0, Abort = unchecked((int)0x80004004);

        public bool Recycled { get; private set; }

        public int PreDeleteItem(uint flags, nint item) => (flags & WillBeRecycled) != 0 ? Ok : Abort;

        public int PostDeleteItem(uint flags, nint item, int result, nint newItem)
        {
            Recycled = result >= 0 && newItem != 0;
            return Ok;
        }

        public int StartOperations() => Ok;
        public int FinishOperations(int result) => Ok;
        public int PreRenameItem(uint flags, nint item, nint name) => Ok;
        public int PostRenameItem(uint flags, nint item, nint name, int result, nint newItem) => Ok;
        public int PreMoveItem(uint flags, nint item, nint folder, nint name) => Ok;
        public int PostMoveItem(uint flags, nint item, nint folder, nint name, int result, nint newItem) => Ok;
        public int PreCopyItem(uint flags, nint item, nint folder, nint name) => Ok;
        public int PostCopyItem(uint flags, nint item, nint folder, nint name, int result, nint newItem) => Ok;
        public int PreNewItem(uint flags, nint folder, nint name) => Ok;
        public int PostNewItem(uint flags, nint folder, nint name, nint template, uint attributes, int result, nint newItem) => Ok;
        public int UpdateProgress(uint total, uint done) => Ok;
        public int ResetTimer() => Ok;
        public int PauseTimer() => Ok;
        public int ResumeTimer() => Ok;
    }
}

// The order of the methods is the order in Windows. Methods that are not used are only there to keep the places.

[GeneratedComInterface, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
partial interface IShellItem;

[GeneratedComInterface, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
partial interface IFileOperation
{
    void Advise(nint watcher, out uint cookie);
    void Unadvise(uint cookie);
    void SetOperationFlags(uint flags);
    void SetProgressMessage(nint text);
    void SetProgressDialog(nint dialog);
    void SetProperties(nint properties);
    void SetOwnerWindow(uint window);
    void ApplyPropertiesToItem(nint item);
    void ApplyPropertiesToItems(nint items);
    void RenameItem(nint item, nint name, nint watcher);
    void RenameItems(nint items, nint name);
    void MoveItem(nint item, nint folder, nint name, nint watcher);
    void MoveItems(nint items, nint folder);
    void CopyItem(nint item, nint folder, nint name, nint watcher);
    void CopyItems(nint items, nint folder);
    void DeleteItem(IShellItem item, IFileOperationProgressSink watcher);
    void DeleteItems(nint items);
    void NewItem(nint folder, uint attributes, nint name, nint template, nint watcher);
    void PerformOperations();
}

[GeneratedComInterface, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
partial interface IFileOperationProgressSink
{
    [PreserveSig] int StartOperations();
    [PreserveSig] int FinishOperations(int result);
    [PreserveSig] int PreRenameItem(uint flags, nint item, nint name);
    [PreserveSig] int PostRenameItem(uint flags, nint item, nint name, int result, nint newItem);
    [PreserveSig] int PreMoveItem(uint flags, nint item, nint folder, nint name);
    [PreserveSig] int PostMoveItem(uint flags, nint item, nint folder, nint name, int result, nint newItem);
    [PreserveSig] int PreCopyItem(uint flags, nint item, nint folder, nint name);
    [PreserveSig] int PostCopyItem(uint flags, nint item, nint folder, nint name, int result, nint newItem);
    [PreserveSig] int PreDeleteItem(uint flags, nint item);
    [PreserveSig] int PostDeleteItem(uint flags, nint item, int result, nint newItem);
    [PreserveSig] int PreNewItem(uint flags, nint folder, nint name);
    [PreserveSig] int PostNewItem(uint flags, nint folder, nint name, nint template, uint attributes, int result, nint newItem);
    [PreserveSig] int UpdateProgress(uint total, uint done);
    [PreserveSig] int ResetTimer();
    [PreserveSig] int PauseTimer();
    [PreserveSig] int ResumeTimer();
}
