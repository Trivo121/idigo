namespace Idigo.Contract;

public enum ErrorCode
{
    NotFound, FileMissing, FileInUse, NoPermission, NameTaken, PathTaken, DriveUnavailable,
    CloudOnly, DiskFull, Offline, NotSupported, EngineStopped, Internal,
}

/// <summary>Something the user should read. The message is shown as it is: what happened, and what to do.</summary>
public sealed class IdigoException(ErrorCode code, string message) : Exception(message)
{
    public ErrorCode Code { get; } = code;
}
