namespace Idigo.Files;

public interface IRecycleBin
{
    /// <summary>Whether the drive of this file has a Recycle Bin. Most USB sticks have none.</summary>
    bool ExistsFor(string path);

    /// <summary>Sends the file there, or throws. Must never delete it for good.</summary>
    void Send(string path);
}
