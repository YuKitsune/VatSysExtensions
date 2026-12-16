using System.IO;
using System.Net.Http;

namespace VatSysExtensionHost;

/// <summary>
/// The result of <see cref="ProfileManifestLoader.LoadAsync"/>.
/// </summary>
/// <param name="Manifest">The manifest, or <c>null</c> if the profile has no manifest.</param>
/// <param name="Warnings">The problems that did not stop the load (for example, a failed download).</param>
sealed record ProfileManifestResult(ProfileManifest? Manifest, IReadOnlyList<string> Warnings);

/// <summary>
/// Reads the <c>extensions.json</c> file of the profile. If the file has a <c>source</c>, the loader downloads the
/// manifest from that URL, and keeps a copy for when the URL is not available.
/// </summary>
/// <param name="cacheDirectory">The directory that keeps the copies of the remote manifests.</param>
sealed class ProfileManifestLoader(string cacheDirectory)
{
    // A slow server must not delay vatSys for a long time
    static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(5);

    static readonly HttpClient HttpClient = new();

    /// <summary>
    /// Reads the manifest of the profile.
    /// </summary>
    /// <param name="profileDirectory">The directory of the vatSys profile.</param>
    /// <exception cref="InvalidDataException">The manifest is not valid.</exception>
    /// <exception cref="InvalidOperationException">The remote manifest cannot be used, and there is no copy.</exception>
    public async Task<ProfileManifestResult> LoadAsync(string profileDirectory)
    {
        var localPath = Path.Combine(profileDirectory, ProfileManifest.FileName);
        if (!File.Exists(localPath))
            return new ProfileManifestResult(null, []);

        var localJson = File.ReadAllText(localPath);
        var source = ProfileManifest.ReadSource(localJson, localPath);
        if (source is null)
        {
            return new ProfileManifestResult(ProfileManifest.Parse(localJson, localPath), []);
        }

        // The remote manifest replaces the local manifest
        var copyPath = Path.Combine(cacheDirectory, $"{Hashing.Sha256(source.AbsoluteUri)}.json");
        try
        {
            var remoteJson = await Download(source);

            // Check the manifest before it replaces the copy, so that the copy is always valid
            var manifest = ProfileManifest.Parse(remoteJson, source.AbsoluteUri);
            if (ProfileManifest.ReadSource(remoteJson, source.AbsoluteUri) is not null)
            {
                throw new InvalidDataException($"{source} is a remote manifest, thus it cannot have a source");
            }

            Directory.CreateDirectory(cacheDirectory);
            File.WriteAllText(copyPath, remoteJson);
            return new ProfileManifestResult(manifest, []);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException)
        {
            // A failed download or a manifest that is not valid uses the copy, so that a bad change to the remote
            // manifest does not stop the extensions
            if (!File.Exists(copyPath))
            {
                throw new InvalidOperationException($"Cannot use the extension manifest from {source}: {ex.Message}",
                    ex);
            }

            var warning = $"Cannot use the extension manifest from {source}: {ex.Message}. The extension host uses the copy from {File.GetLastWriteTime(copyPath):g}.";
            return new ProfileManifestResult(ProfileManifest.Parse(File.ReadAllText(copyPath), copyPath), [warning]);
        }
    }

    static async Task<string> Download(Uri source)
    {
        using var timeout = new CancellationTokenSource(DownloadTimeout);
        using var response = await HttpClient.GetAsync(source, timeout.Token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }
}
