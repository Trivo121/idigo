using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Idigo.Library;

namespace Idigo.Files;

/// <summary>
/// Where deleted files wait. Always on the drive they came from, so moving them is only a rename.
/// Never inside the app's own data: uninstalling the app must not delete anyone's photos.
/// </summary>
public sealed class HeldFolders(string home)
{
    public const string Name = ".idigo-deleted";

    /// <summary>The top folder of a drive, where files from outside the user's own folder wait. Replaced in tests, so that they stay in their own folder.</summary>
    internal Func<string, string?> TopOf = file => OperatingSystem.IsWindows() ? Path.GetPathRoot(file) : null;

    public static HeldFolders ForThisUser() => new(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>The places to try for a file, best first. The last one is the folder the user chose.</summary>
    public IEnumerable<string> PlacesFor(string file, string source)
    {
        if (FolderPath.Contains(home, file)) yield return Path.Combine(home, Name);
        else if (TopOf(file) is { Length: > 0 } top)
            yield return Path.Combine(top, Name, OperatingSystem.IsWindows() ? WindowsIdentity.GetCurrent().User!.Value : Environment.UserName);
        yield return Path.Combine(source, Name);
    }

    /// <summary>Makes a folder for one held file. False when this place cannot be used.</summary>
    public static bool Prepare(string place, string one)
    {
        try
        {
            if (!Directory.Exists(place))
            {
                if (OperatingSystem.IsWindows()) CreatePrivate(place);
                else Directory.CreateDirectory(place);
                var hidden = Path.GetFileName(place) == Name ? place : Path.GetDirectoryName(place)!;
                // Another user of this PC may have made it, and then only they may change it.
                if (File.GetAttributes(hidden) is var now && !now.HasFlag(FileAttributes.Hidden)) File.SetAttributes(hidden, now | FileAttributes.Hidden);
            }
            Directory.CreateDirectory(Path.Combine(place, one));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    static void CreatePrivate(string place)
    {
        var rights = new DirectorySecurity();
        rights.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var who in (IdentityReference[])[WindowsIdentity.GetCurrent().User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)])
            rights.AddAccessRule(new FileSystemAccessRule(who, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        Directory.CreateDirectory(Path.GetDirectoryName(place)!);
        try
        {
            new DirectoryInfo(place).Create(rights);
        }
        catch (Exception e) when (e is IOException or NotSupportedException or PlatformNotSupportedException)
        {
            // FAT and exFAT know no rights.
            Directory.CreateDirectory(place);
        }
    }
}
