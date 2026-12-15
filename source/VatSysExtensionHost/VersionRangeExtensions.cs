using NuGet.Versioning;

namespace VatSysExtensionHost;

static class VersionRangeExtensions
{
    /// <summary>
    /// <c>false</c> if no version can be in the range (for example, <c>[2.0.0, 1.0.0]</c>).
    /// </summary>
    public static bool CanMatchAnyVersion(this VersionRange range)
    {
        if (!range.HasLowerAndUpperBounds)
            return true;

        var comparison = range.MinVersion.CompareTo(range.MaxVersion);
        return comparison < 0 || (comparison == 0 && range.IsMinInclusive && range.IsMaxInclusive);
    }
}
