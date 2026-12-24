using System.IO;
using System.Text.Json;

namespace EtoAlertExtension;

/// <summary>
/// The settings in <c>settings.json</c>, next to the extension assembly.
/// </summary>
sealed record EtoSettings
{
    public const string FileName = "settings.json";

    /// <summary>
    /// The alert is active when the pilot estimate (PETO) of a waypoint differs from the estimate of vatSys by more than
    /// this many seconds (see <see cref="PetoDifferences"/>). The default is 150, as in vatSys.
    /// </summary>
    public double ThresholdSeconds { get; init; } = 150;

    public TimeSpan Threshold => TimeSpan.FromSeconds(ThresholdSeconds);

    /// <summary>
    /// Reads the settings. Without the file, the settings are the defaults.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is not valid.</exception>
    public static EtoSettings Load(string path)
    {
        if (!File.Exists(path))
            return new EtoSettings();

        EtoSettings? settings;
        try
        {
            settings = JsonSerializer.Deserialize<EtoSettings>(
                File.ReadAllText(path),
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true,
                });
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{path} is not valid JSON: {ex.Message}", ex);
        }

        settings ??= new EtoSettings();
        if (double.IsNaN(settings.ThresholdSeconds) || settings.ThresholdSeconds <= 0)
            throw new InvalidDataException($"ThresholdSeconds in {path} is {settings.ThresholdSeconds}. It must be more than 0.");

        return settings;
    }
}
