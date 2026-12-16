using System.IO;
using NuGet.Versioning;
using Shouldly;

namespace VatSysExtensionHost.Tests;

public sealed class ExtensionManifestTests : IDisposable
{
    readonly TemporaryDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Read_ValidManifest_ReadsAllTheProperties()
    {
        var path = _directory.WriteFile("my-extension/extension.json", """
            {
              "schemaVersion": "1.0.0",
              "id": "dev.example.my-extension",
              "name": "My Extension",
              "version": "1.2.3-beta.1",
              "developer": "Example Developer",
              "description": "Does a useful thing.",
              "license": "MIT",
              "links": { "homepage": "https://example.com" },
              "icon": "icon.png",
              "entryAssembly": "lib/MyExtension.dll",
              "dependencies": { "dev.example.other": "[1.0.0, 2.0.0)" }
            }
            """);

        var manifest = ExtensionManifest.Read(path);

        manifest.ManifestPath.ShouldBe(Path.GetFullPath(path));
        manifest.Id.ShouldBe("dev.example.my-extension");
        manifest.Name.ShouldBe("My Extension");
        manifest.Version.ShouldBe(NuGetVersion.Parse("1.2.3-beta.1"));
        manifest.Developer.ShouldBe("Example Developer");
        manifest.Description.ShouldBe("Does a useful thing.");
        manifest.License.ShouldBe("MIT");
        manifest.Links["homepage"].ShouldBe("https://example.com");
        manifest.Icon.ShouldBe("icon.png");
        manifest.EntryAssemblyPath.ShouldBe(Path.Combine(manifest.Directory, "lib", "MyExtension.dll"));
        manifest.Dependencies["dev.example.other"].ShouldBe(VersionRange.Parse("[1.0.0, 2.0.0)"));
    }

    [Fact]
    public void Read_OptionalPropertiesAreMissing_ReadsTheManifest()
    {
        var path = _directory.WriteFile("extension.json", """
            {
              "schemaVersion": "1.0.0",
              "id": "a",
              "name": "A",
              "version": "1.0.0",
              "entryAssembly": "A.dll"
            }
            """);

        var manifest = ExtensionManifest.Read(path);

        manifest.Developer.ShouldBeNull();
        manifest.Links.ShouldBeEmpty();
        manifest.Dependencies.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("id")]
    [InlineData("name")]
    [InlineData("version")]
    [InlineData("entryAssembly")]
    public void Read_RequiredPropertyIsMissing_Throws(string propertyName)
    {
        var properties = new Dictionary<string, string>
        {
            ["schemaVersion"] = "1.0.0",
            ["id"] = "a",
            ["name"] = "A",
            ["version"] = "1.0.0",
            ["entryAssembly"] = "A.dll"
        };
        properties.Remove(propertyName);
        var path = _directory.WriteFile("extension.json", System.Text.Json.JsonSerializer.Serialize(properties));

        var exception = Should.Throw<InvalidDataException>(() => ExtensionManifest.Read(path));

        exception.Message.ShouldContain($"The property {propertyName} is missing");
    }

    [Fact]
    public void Read_FileIsNotJson_Throws()
    {
        var path = _directory.WriteFile("extension.json", "not json");

        var exception = Should.Throw<InvalidDataException>(() => ExtensionManifest.Read(path));

        exception.Message.ShouldContain("not valid JSON");
    }

    [Fact]
    public void Read_SchemaVersionIsNotSupported_Throws()
    {
        var path = _directory.WriteFile("extension.json", Manifest(schemaVersion: "2.0.0"));

        var exception = Should.Throw<InvalidDataException>(() => ExtensionManifest.Read(path));

        exception.Message.ShouldContain("This extension host reads only version 1.x.x");
    }

    [Fact]
    public void Read_VersionIsNotSemVer_Throws()
    {
        var path = _directory.WriteFile("extension.json", Manifest(version: "1.0"));

        var exception = Should.Throw<InvalidDataException>(() => ExtensionManifest.Read(path));

        exception.Message.ShouldContain("is not a valid SemVer 2.0 version");
    }

    [Fact]
    public void Read_EntryAssemblyIsOutsideTheDirectory_Throws()
    {
        var path = _directory.WriteFile("a/extension.json", Manifest(entryAssembly: "../Other.dll"));

        var exception = Should.Throw<InvalidDataException>(() => ExtensionManifest.Read(path));

        exception.Message.ShouldContain("must be in the directory of the manifest");
    }

    [Fact]
    public void Read_ExtensionDependsOnItself_Throws()
    {
        var path = _directory.WriteFile("extension.json", Manifest(dependencies: """{ "a": "[1.0.0, )" }"""));

        var exception = Should.Throw<InvalidDataException>(() => ExtensionManifest.Read(path));

        exception.Message.ShouldContain("cannot depend on itself");
    }

    [Fact]
    public void Read_DependencyRangeIsNotValid_Throws()
    {
        var path = _directory.WriteFile("extension.json", Manifest(dependencies: """{ "b": "not a range" }"""));

        var exception = Should.Throw<InvalidDataException>(() => ExtensionManifest.Read(path));

        exception.Message.ShouldContain("is not a valid NuGet version range");
    }

    [Fact]
    public void Read_DependencyRangeCannotMatchAVersion_Throws()
    {
        var path = _directory.WriteFile("extension.json", Manifest(dependencies: """{ "b": "[2.0.0, 1.0.0]" }"""));

        // Some NuGet versions do not parse this range, thus the message can be about the parse
        var exception = Should.Throw<InvalidDataException>(() => ExtensionManifest.Read(path));

        exception.Message.ShouldContain("The version range [2.0.0, 1.0.0] of b");
    }

    static string Manifest(
        string schemaVersion = "1.0.0",
        string version = "1.0.0",
        string entryAssembly = "A.dll",
        string dependencies = "{}")
    {
        return $$"""
            {
              "schemaVersion": "{{schemaVersion}}",
              "id": "a",
              "name": "A",
              "version": "{{version}}",
              "entryAssembly": "{{entryAssembly}}",
              "dependencies": {{dependencies}}
            }
            """;
    }
}
