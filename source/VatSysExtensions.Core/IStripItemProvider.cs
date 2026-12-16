using vatsys;
using vatsys.Plugin;

namespace VatSysExtensions.Core;

/// <summary>
/// Gives the custom strip items, as <c>IStripPlugin</c> does for a plugin. Register it with
/// <see cref="ICustomItemRegistry"/>.
/// </summary>
/// <remarks>
/// vatSys calls the method on its own threads, each time that it paints a strip. Return quickly, and return <c>null</c>
/// for the item types that the provider does not know. The first provider that does not return <c>null</c> gives the
/// result.
/// </remarks>
public interface IStripItemProvider
{
    /// <summary>
    /// Gets the strip item of the type <paramref name="itemType"/>, or <c>null</c> if the provider does not know the type.
    /// </summary>
    CustomStripItem? GetCustomStripItem(string itemType, Track track, FDP2.FDR flightDataRecord, RDP.RadarTrack radarTrack);
}
