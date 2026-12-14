using NuGet.Versioning;

namespace VatSysExtensionHost;

/// <summary>
/// The result of <see cref="ExtensionResolver.Resolve"/>.
/// </summary>
/// <param name="StartOrder">The extensions to start, in this sequence. Each extension comes after its dependencies.</param>
/// <param name="Disallowed">The extensions that the profile does not allow, and the reason for each.</param>
/// <param name="Problems">The extensions that cannot start, and the reason for each.</param>
/// <param name="ProfileErrors">The requirements of the profile that are not met.</param>
sealed record Resolution(
    IReadOnlyList<LoadedExtension> StartOrder,
    IReadOnlyDictionary<LoadedExtension, string> Disallowed,
    IReadOnlyDictionary<LoadedExtension, string> Problems,
    IReadOnlyList<string> ProfileErrors);

/// <summary>
/// Chooses the version of each extension to start, from the manifests only. It does not load an assembly.
/// </summary>
/// <remarks>
/// <para>For each ID, the resolver chooses the latest version that the profile allows. Then, until no choice changes:</para>
/// <list type="bullet">
/// <item>
/// If the chosen version of a dependency is not in all the ranges that need it, the resolver chooses the latest version
/// that is in all of them. If there is no such version, the dependency cannot start.
/// </item>
/// </list>
/// <para>
/// An extension cannot start if a dependency is missing or cannot start, or if it is in a dependency cycle. The other
/// extensions start.
/// </para>
/// </remarks>
static class ExtensionResolver
{
    // The choices change only when a range needs an older version. This limit stops a loop that does not end.
    const int MaxIterations = 100;

    /// <summary>
    /// Gets why the profile does not allow the extension.
    /// </summary>
    /// <returns>The reason, or <c>null</c> if the profile allows the extension.</returns>
    public static string? GetDisallowedReason(ExtensionManifest manifest, ProfileManifest? profile)
    {
        if (profile is null)
            return null;

        var rule = profile.FindRule(manifest.Id);
        if (rule is null)
            return profile.AllowUnlisted ? null : "The profile allows only the extensions that it lists";

        return rule.Policy == ExtensionPolicy.Disallowed
            ? rule.Reason ?? "The profile does not allow this extension"
            : null;
    }

    public static Resolution Resolve(IReadOnlyList<LoadedExtension> extensions, ProfileManifest? profile)
    {
        var disallowed = new Dictionary<LoadedExtension, string>();
        var problems = new Dictionary<LoadedExtension, string>();
        var failedIds = new HashSet<string>();

        // The versions that the profile allows. The extensions that are not in the profile range stay loaded, but do not
        // start.
        var candidates = new List<LoadedExtension>();
        foreach (var extension in extensions)
        {
            var reason = GetDisallowedReason(extension.Manifest, profile);
            if (reason is not null)
            {
                disallowed.Add(extension, reason);
                continue;
            }

            var range = profile?.FindRule(extension.Id)?.Version;
            if (range is null || range.Satisfies(extension.Version))
                candidates.Add(extension);
        }

        // The latest version first. The sort is stable, thus for the same version the first location wins.
        var candidatesById = candidates
            .GroupBy(e => e.Id)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Version).ToList());
        var chosen = candidatesById.ToDictionary(p => p.Key, p => p.Value[0]);

        ChooseDependencyVersions(chosen, candidatesById, problems, failedIds);
        RemoveExtensionsWithMissingDependencies(chosen, problems, failedIds);
        var startOrder = SortByDependencies(chosen, problems);

        IReadOnlyList<string> profileErrors = profile is null
            ? []
            : GetProfileErrors(profile, extensions, startOrder, problems);

        return new Resolution(startOrder, disallowed, problems, profileErrors);
    }

    static void ChooseDependencyVersions(
        Dictionary<string, LoadedExtension> chosen,
        Dictionary<string, List<LoadedExtension>> candidatesById,
        Dictionary<LoadedExtension, string> problems,
        HashSet<string> failedIds)
    {
        for (var iteration = 0; iteration < MaxIterations; iteration++)
        {
            var conflict = FindConflict(chosen);
            if (conflict is null)
                return;

            var (id, constraints) = conflict.Value;
            var match = candidatesById[id].FirstOrDefault(e => constraints.All(c => c.Range.Satisfies(e.Version)));
            if (match is not null)
            {
                chosen[id] = match;
                continue;
            }

            var ranges = string.Join("; ", constraints.Select(c => $"{c.Dependent.Name} {c.Dependent.Version} needs {c.Range.ToNormalizedString()}"));
            problems[chosen[id]] = $"No installed version of {id} is in all the ranges that need it: {ranges}";
            failedIds.Add(id);
            chosen.Remove(id);
        }

        foreach (var extension in chosen.Values)
            problems[extension] = "The extension host cannot choose the versions of the dependencies";

        failedIds.UnionWith(chosen.Keys);
        chosen.Clear();
    }

    // Finds a chosen dependency whose version is not in all the ranges that need it
    static (string Id, List<(LoadedExtension Dependent, VersionRange Range)> Constraints)? FindConflict(
        Dictionary<string, LoadedExtension> chosen)
    {
        var constraints = chosen.Values
            .SelectMany(e => e.Manifest.Dependencies.Select(d => (Id: d.Key, Dependent: e, Range: d.Value)))
            .Where(c => chosen.ContainsKey(c.Id))
            .GroupBy(c => c.Id);

        foreach (var group in constraints)
        {
            if (group.All(c => c.Range.Satisfies(chosen[group.Key].Version)))
                continue;

            return (group.Key, group.Select(c => (c.Dependent, c.Range)).ToList());
        }

        return null;
    }

    // Removes the extensions whose dependencies are missing or cannot start, until no extension is removed
    static void RemoveExtensionsWithMissingDependencies(
        Dictionary<string, LoadedExtension> chosen,
        Dictionary<LoadedExtension, string> problems,
        HashSet<string> failedIds)
    {
        bool removed;
        do
        {
            removed = false;
            foreach (var extension in chosen.Values.ToList())
            {
                var missing = extension.Manifest.Dependencies.FirstOrDefault(d => !chosen.ContainsKey(d.Key));
                if (missing.Key is null)
                    continue;

                var range = missing.Value.ToNormalizedString();
                problems[extension] = failedIds.Contains(missing.Key)
                    ? $"It needs {missing.Key} {range}, which cannot start"
                    : $"It needs {missing.Key} {range}, which is not installed, or which the profile does not allow";

                failedIds.Add(extension.Id);
                chosen.Remove(extension.Id);
                removed = true;
            }
        } while (removed);
    }

    // Puts each extension after its dependencies. The extensions in a dependency cycle, and the extensions that need
    // them, cannot start.
    static List<LoadedExtension> SortByDependencies(
        Dictionary<string, LoadedExtension> chosen,
        Dictionary<LoadedExtension, string> problems)
    {
        var startOrder = new List<LoadedExtension>();
        var remaining = chosen.Values.ToList();
        while (remaining.Count > 0)
        {
            var ready = remaining
                .Where(e => e.Manifest.Dependencies.Keys.All(id => startOrder.Any(s => s.Id == id)))
                .OrderBy(e => e.Name)
                .ToList();

            if (ready.Count == 0)
            {
                var cycle = FindCycle(remaining);
                var cycleText = string.Join(" → ", cycle.Append(cycle[0]).Select(e => e.Id));
                foreach (var extension in remaining)
                {
                    problems[extension] = cycle.Contains(extension)
                        ? $"It is in a dependency cycle: {cycleText}"
                        : $"It needs an extension that is in a dependency cycle: {cycleText}";
                }

                break;
            }

            startOrder.AddRange(ready);
            remaining.RemoveAll(ready.Contains);
        }

        return startOrder;
    }

    // Each remaining extension has a dependency in the remaining extensions, thus a walk along the dependencies always
    // comes back to an extension that it found before
    static List<LoadedExtension> FindCycle(List<LoadedExtension> remaining)
    {
        var path = new List<LoadedExtension>();
        var current = remaining[0];
        while (!path.Contains(current))
        {
            path.Add(current);
            var previous = current;
            current = remaining.First(e => previous.Manifest.Dependencies.ContainsKey(e.Id));
        }

        return path.Skip(path.IndexOf(current)).ToList();
    }

    static List<string> GetProfileErrors(
        ProfileManifest profile,
        IReadOnlyList<LoadedExtension> extensions,
        List<LoadedExtension> startOrder,
        Dictionary<LoadedExtension, string> problems)
    {
        var errors = new List<string>();
        foreach (var rule in profile.Rules.Values.Where(r => r.Policy == ExtensionPolicy.Required))
        {
            if (startOrder.Any(e => e.Id == rule.Id))
                continue;

            var range = rule.Version is null ? "" : $" {rule.Version.ToNormalizedString()}";
            var installed = extensions.Where(e => e.Id == rule.Id).ToList();
            var problem = installed.Select(e => problems.TryGetValue(e, out var p) ? p : null).FirstOrDefault(p => p is not null);

            if (installed.Count == 0)
            {
                errors.Add($"The profile needs the extension {rule.Id}{range}, but it is not installed.");
            }
            else if (problem is not null)
            {
                errors.Add($"The profile needs the extension {installed[0].Name}{range}, but it cannot start: {problem}.");
            }
            else
            {
                var versions = string.Join(", ", installed.Select(e => e.Version.ToFullString()));
                errors.Add($"The profile needs the extension {installed[0].Name}{range}, but no installed version is in that range. Installed: {versions}.");
            }
        }

        return errors;
    }
}
