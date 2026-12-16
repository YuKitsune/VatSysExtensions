using System.IO;
using NuGet.Versioning;
using Shouldly;

namespace VatSysExtensionHost.Tests;

public class ProfileManifestTests
{
    [Fact]
    public void Parse_ValidManifest_ReadsTheRules()
    {
        var manifest = ProfileManifest.Parse("""
            {
              "schemaVersion": "1.0.0",
              "allowUnlisted": false,
              "extensions": {
                "a": { "policy": "required", "version": "[1.0.0, 2.0.0)" },
                "b": { "policy": "Disallowed", "reason": "It conflicts with a" },
                "c": {}
              }
            }
            """, "test");

        manifest.AllowUnlisted.ShouldBeFalse();
        manifest.FindRule("a").ShouldBe(new ProfileExtensionRule("a", ExtensionPolicy.Required, VersionRange.Parse("[1.0.0, 2.0.0)"), null));
        manifest.FindRule("b").ShouldBe(new ProfileExtensionRule("b", ExtensionPolicy.Disallowed, null, "It conflicts with a"));
        manifest.FindRule("c").ShouldBe(new ProfileExtensionRule("c", ExtensionPolicy.Optional, null, null));
        manifest.FindRule("d").ShouldBeNull();
    }

    [Fact]
    public void Parse_AllowUnlistedIsMissing_AllowsUnlisted()
    {
        var manifest = ProfileManifest.Parse("""{ "schemaVersion": "1.0.0" }""", "test");

        manifest.AllowUnlisted.ShouldBeTrue();
        manifest.Rules.ShouldBeEmpty();
    }

    [Fact]
    public void Parse_PolicyIsNotValid_Throws()
    {
        var exception = Should.Throw<InvalidDataException>(() => ProfileManifest.Parse("""
            {
              "schemaVersion": "1.0.0",
              "extensions": { "a": { "policy": "maybe" } }
            }
            """, "test"));

        exception.Message.ShouldContain("The policy maybe of a is not required, optional, or disallowed");
    }

    [Fact]
    public void Parse_VersionRangeIsNotValid_Throws()
    {
        var exception = Should.Throw<InvalidDataException>(() => ProfileManifest.Parse("""
            {
              "schemaVersion": "1.0.0",
              "extensions": { "a": { "version": "not a range" } }
            }
            """, "test"));

        exception.Message.ShouldContain("is not a valid NuGet version range");
    }

    [Fact]
    public void Parse_SchemaVersionIsMissing_Throws()
    {
        var exception = Should.Throw<InvalidDataException>(() => ProfileManifest.Parse("{}", "test"));

        exception.Message.ShouldContain("The schema version is missing");
    }

    [Fact]
    public void ReadSource_NoSource_ReturnsNull()
    {
        ProfileManifest.ReadSource("""{ "schemaVersion": "1.0.0" }""", "test").ShouldBeNull();
    }

    [Fact]
    public void ReadSource_HttpsSource_ReturnsTheUrl()
    {
        var source = ProfileManifest.ReadSource("""
            { "schemaVersion": "1.0.0", "source": "https://example.com/extensions.json" }
            """, "test");

        source.ShouldBe(new Uri("https://example.com/extensions.json"));
    }

    [Theory]
    [InlineData("http://example.com/extensions.json")]
    [InlineData("extensions.json")]
    public void ReadSource_SourceIsNotHttps_Throws(string source)
    {
        var exception = Should.Throw<InvalidDataException>(() => ProfileManifest.ReadSource($$"""
            { "schemaVersion": "1.0.0", "source": "{{source}}" }
            """, "test"));

        exception.Message.ShouldContain("is not an HTTPS URL");
    }
}
