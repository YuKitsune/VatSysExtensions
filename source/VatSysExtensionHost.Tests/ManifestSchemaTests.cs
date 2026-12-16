using Shouldly;

namespace VatSysExtensionHost.Tests;

public class ManifestSchemaTests
{
    [Theory]
    [InlineData("1.0.0")]
    [InlineData("1.5.2")]
    public void FindProblem_SupportedVersion_ReturnsNull(string schemaVersion)
    {
        ManifestSchema.FindProblem(schemaVersion).ShouldBeNull();
    }

    [Theory]
    [InlineData(null, "The schema version is missing")]
    [InlineData("", "The schema version is missing")]
    [InlineData("1", "is not a SemVer 2.0 version")]
    [InlineData("2.0.0", "This extension host reads only version 1.x.x")]
    [InlineData("0.9.0", "This extension host reads only version 1.x.x")]
    public void FindProblem_UnsupportedVersion_ReturnsTheProblem(string? schemaVersion, string expected)
    {
        ManifestSchema.FindProblem(schemaVersion).ShouldNotBeNull().ShouldContain(expected);
    }
}
