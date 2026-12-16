using NuGet.Versioning;
using Shouldly;

namespace VatSysExtensionHost.Tests;

public class VersionRangeExtensionsTests
{
    [Theory]
    [InlineData("[1.0.0, )")]
    [InlineData("(, 2.0.0)")]
    [InlineData("[1.0.0, 2.0.0)")]
    [InlineData("[1.0.0, 1.0.0]")]
    public void CanMatchAnyVersion_RangeWithVersions_ReturnsTrue(string range)
    {
        VersionRange.Parse(range).CanMatchAnyVersion().ShouldBeTrue();
    }

    // The constructor makes the ranges, because the parser of some NuGet versions does not accept them
    [Theory]
    [InlineData("1.0.0", true, "1.0.0", false)]
    [InlineData("1.0.0", false, "1.0.0", true)]
    [InlineData("2.0.0", true, "1.0.0", true)]
    public void CanMatchAnyVersion_RangeWithoutVersions_ReturnsFalse(string min, bool minInclusive, string max, bool maxInclusive)
    {
        var range = new VersionRange(NuGetVersion.Parse(min), minInclusive, NuGetVersion.Parse(max), maxInclusive);

        range.CanMatchAnyVersion().ShouldBeFalse();
    }
}
