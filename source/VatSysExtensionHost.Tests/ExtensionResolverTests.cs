using Shouldly;
using static VatSysExtensionHost.Tests.TestExtensions;

namespace VatSysExtensionHost.Tests;

public class ExtensionResolverTests
{
    [Fact]
    public void Resolve_WithoutAProfile_StartsAllTheExtensions()
    {
        var a = Create("a", "1.0.0");
        var b = Create("b", "1.0.0");

        var resolution = ExtensionResolver.Resolve([a, b], profile: null);

        resolution.StartOrder.ShouldBe(new[] { a, b });
        resolution.Problems.ShouldBeEmpty();
        resolution.ProfileErrors.ShouldBeEmpty();
    }

    [Fact]
    public void Resolve_ManyVersions_StartsTheLatestVersion()
    {
        var old = Create("a", "1.0.0");
        var latest = Create("a", "2.0.0");

        var resolution = ExtensionResolver.Resolve([old, latest], profile: null);

        resolution.StartOrder.ShouldBe(new[] { latest });
        resolution.Problems.ShouldBeEmpty();
    }

    [Fact]
    public void Resolve_SameVersionTwoTimes_StartsTheFirst()
    {
        var first = Create("a", "1.0.0");
        var second = Create("a", "1.0.0");

        var resolution = ExtensionResolver.Resolve([first, second], profile: null);

        resolution.StartOrder.ShouldBe(new[] { first });
    }

    [Fact]
    public void Resolve_Dependencies_StartBeforeTheExtensionsThatNeedThem()
    {
        var a = Create("a", "1.0.0", ("b", "[1.0.0, )"));
        var b = Create("b", "1.0.0", ("c", "[1.0.0, )"));
        var c = Create("c", "1.0.0");

        var resolution = ExtensionResolver.Resolve([a, b, c], profile: null);

        resolution.StartOrder.ShouldBe(new[] { c, b, a });
    }

    [Fact]
    public void Resolve_MissingDependency_GivesAProblem()
    {
        var a = Create("a", "1.0.0", ("b", "[1.0.0, )"));

        var resolution = ExtensionResolver.Resolve([a], profile: null);

        resolution.StartOrder.ShouldBeEmpty();
        resolution.Problems[a].ShouldContain("It needs b");
        resolution.Problems[a].ShouldContain("not installed");
    }

    [Fact]
    public void Resolve_DependencyThatCannotStart_GivesAProblem()
    {
        var a = Create("a", "1.0.0", ("b", "[1.0.0, )"));
        var b = Create("b", "1.0.0", ("c", "[1.0.0, )"));
        var other = Create("other", "1.0.0");

        var resolution = ExtensionResolver.Resolve([a, b, other], profile: null);

        resolution.StartOrder.ShouldBe(new[] { other });
        resolution.Problems[b].ShouldContain("not installed");
        resolution.Problems[a].ShouldContain("which cannot start");
    }

    [Fact]
    public void Resolve_DependencyRange_ChoosesTheLatestVersionInTheRange()
    {
        var a = Create("a", "1.0.0", ("b", "[1.0.0, 2.0.0)"));
        var b1 = Create("b", "1.0.0");
        var b15 = Create("b", "1.5.0");
        var b2 = Create("b", "2.0.0");

        var resolution = ExtensionResolver.Resolve([a, b1, b15, b2], profile: null);

        resolution.StartOrder.ShouldBe(new[] { b15, a });
        resolution.Problems.ShouldBeEmpty();
    }

    [Fact]
    public void Resolve_NoVersionInAllTheRanges_GivesAProblem()
    {
        var a = Create("a", "1.0.0", ("b", "[1.0.0, 2.0.0)"));
        var c = Create("c", "1.0.0", ("b", "[2.0.0, )"));
        var b1 = Create("b", "1.0.0");
        var b2 = Create("b", "2.0.0");

        var resolution = ExtensionResolver.Resolve([a, c, b1, b2], profile: null);

        resolution.StartOrder.ShouldBeEmpty();
        resolution.Problems[b2].ShouldContain("No installed version of b is in all the ranges");
        resolution.Problems[a].ShouldContain("which cannot start");
        resolution.Problems[c].ShouldContain("which cannot start");
    }

    [Fact]
    public void Resolve_DependencyCycle_GivesAProblem()
    {
        var a = Create("a", "1.0.0", ("b", "[1.0.0, )"));
        var b = Create("b", "1.0.0", ("a", "[1.0.0, )"));
        var c = Create("c", "1.0.0", ("a", "[1.0.0, )"));
        var other = Create("other", "1.0.0");

        var resolution = ExtensionResolver.Resolve([a, b, c, other], profile: null);

        resolution.StartOrder.ShouldBe(new[] { other });
        resolution.Problems[a].ShouldContain("It is in a dependency cycle");
        resolution.Problems[b].ShouldContain("It is in a dependency cycle");
        resolution.Problems[c].ShouldContain("It needs an extension that is in a dependency cycle");
    }

    [Fact]
    public void Resolve_DisallowedExtension_GivesAProblem()
    {
        var a = Create("a", "1.0.0");
        var profile = Profile("""
            {
              "schemaVersion": "1.0.0",
              "extensions": { "a": { "policy": "disallowed", "reason": "It conflicts with b" } }
            }
            """);

        var resolution = ExtensionResolver.Resolve([a], profile);

        resolution.StartOrder.ShouldBeEmpty();
        resolution.Problems[a].ShouldBe("The profile does not allow this extension: It conflicts with b");
    }

    [Fact]
    public void Resolve_UnlistedExtension_WhenTheProfileDoesNotAllowUnlisted_GivesAProblem()
    {
        var listed = Create("listed", "1.0.0");
        var unlisted = Create("unlisted", "1.0.0");
        var profile = Profile("""
            {
              "schemaVersion": "1.0.0",
              "allowUnlisted": false,
              "extensions": { "listed": {} }
            }
            """);

        var resolution = ExtensionResolver.Resolve([listed, unlisted], profile);

        resolution.StartOrder.ShouldBe(new[] { listed });
        resolution.Problems[unlisted].ShouldContain("allows only the extensions that it lists");
    }

    [Fact]
    public void Resolve_VersionOutsideTheProfileRange_GivesAProblem()
    {
        var a1 = Create("a", "1.0.0");
        var a2 = Create("a", "2.0.0");
        var profile = Profile("""
            {
              "schemaVersion": "1.0.0",
              "extensions": { "a": { "version": "[1.0.0, 2.0.0)" } }
            }
            """);

        var resolution = ExtensionResolver.Resolve([a1, a2], profile);

        resolution.StartOrder.ShouldBe(new[] { a1 });
        resolution.Problems.Keys.ShouldBe(new[] { a2 });
        resolution.Problems[a2].ShouldContain("The profile allows only the versions");
    }

    [Fact]
    public void Resolve_DependencyThatTheProfileDoesNotAllow_GivesAProblem()
    {
        var a = Create("a", "1.0.0", ("b", "[1.0.0, )"));
        var b = Create("b", "1.0.0");
        var profile = Profile("""
            {
              "schemaVersion": "1.0.0",
              "extensions": { "b": { "policy": "disallowed" } }
            }
            """);

        var resolution = ExtensionResolver.Resolve([a, b], profile);

        resolution.StartOrder.ShouldBeEmpty();
        resolution.Problems[a].ShouldContain("which the profile does not allow");
    }

    [Fact]
    public void Resolve_RequiredExtensionThatIsNotInstalled_GivesAProfileError()
    {
        var profile = Profile("""
            {
              "schemaVersion": "1.0.0",
              "extensions": { "a": { "policy": "required" } }
            }
            """);

        var resolution = ExtensionResolver.Resolve([], profile);

        resolution.ProfileErrors.ShouldHaveSingleItem().ShouldContain("but it is not installed");
    }

    [Fact]
    public void Resolve_RequiredExtensionWithNoVersionInTheRange_GivesAProfileError()
    {
        var a = Create("a", "1.0.0");
        var profile = Profile("""
            {
              "schemaVersion": "1.0.0",
              "extensions": { "a": { "policy": "required", "version": "[2.0.0, )" } }
            }
            """);

        var resolution = ExtensionResolver.Resolve([a], profile);

        var error = resolution.ProfileErrors.ShouldHaveSingleItem();
        error.ShouldContain("no installed version is in that range");
        error.ShouldContain("Installed: 1.0.0");
    }

    [Fact]
    public void Resolve_RequiredExtensionThatCannotStart_GivesAProfileError()
    {
        var a = Create("a", "1.0.0", ("b", "[1.0.0, )"));
        var profile = Profile("""
            {
              "schemaVersion": "1.0.0",
              "extensions": { "a": { "policy": "required" } }
            }
            """);

        var resolution = ExtensionResolver.Resolve([a], profile);

        var error = resolution.ProfileErrors.ShouldHaveSingleItem();
        error.ShouldContain("but it cannot start");
        error.ShouldContain("It needs b");
    }

    [Fact]
    public void Resolve_RequiredExtensionThatStarts_GivesNoProfileError()
    {
        var a = Create("a", "1.0.0");
        var profile = Profile("""
            {
              "schemaVersion": "1.0.0",
              "extensions": { "a": { "policy": "required" } }
            }
            """);

        var resolution = ExtensionResolver.Resolve([a], profile);

        resolution.StartOrder.ShouldBe(new[] { a });
        resolution.ProfileErrors.ShouldBeEmpty();
    }
}
