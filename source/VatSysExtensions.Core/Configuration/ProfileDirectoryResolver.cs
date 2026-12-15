using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using vatsys;

namespace VatSysExtensions.Core.Configuration;

/// <summary>
/// Finds the directory of the vatSys profile.
/// </summary>
public static class ProfileDirectoryResolver
{
    /// <summary>
    /// Gets the directory of the vatSys profile that is loaded.
    /// </summary>
    /// <param name="directoryInfo">The directory of the profile, or <c>null</c> if no profile is loaded.</param>
    /// <returns><c>false</c> if no profile is loaded.</returns>
    public static bool TryGetProfileDirectory([NotNullWhen(true)] out DirectoryInfo? directoryInfo)
    {
        directoryInfo = null;
        if (!Profile.Loaded)
            return false;

        // vatSys does not make the short name of the profile public
        var shortNameObject = typeof(Profile).GetField("shortName", BindingFlags.Static | BindingFlags.NonPublic)!;
        var shortName = (string)shortNameObject.GetValue(shortNameObject);

        directoryInfo = new DirectoryInfo(Path.Combine(Helpers.GetFilesFolder(), "Profiles", shortName));
        return true;
    }
}
