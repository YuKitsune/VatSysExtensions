using vatsys;
using vatsys.Plugin;

namespace VatSysExtensions.Core;

/// <summary>
/// Gives the custom label items and the track colours, as <c>ILabelPlugin</c> does for a plugin. Register it with
/// <see cref="ICustomItemRegistry"/>.
/// </summary>
/// <remarks>
/// vatSys calls the methods on its own threads, each time that it paints a label. Return quickly, and return
/// <c>null</c> for the item types and the tracks that the provider does not know. The first provider that does not return
/// <c>null</c> gives the result.
/// </remarks>
public interface ILabelItemProvider
{
    /// <summary>
    /// Gets the label item of the type <paramref name="itemType"/>, or <c>null</c> if the provider does not know the type.
    /// </summary>
    CustomLabelItem? GetCustomLabelItem(string itemType, Track track, FDP2.FDR flightDataRecord, RDP.RadarTrack radarTrack);

    /// <summary>
    /// Gets the colour of the track on the ASD, or <c>null</c> to keep the colour that vatSys selects.
    /// </summary>
    CustomColour? SelectASDTrackColour(Track track);

    /// <summary>
    /// Gets the colour of the track on the ground display, or <c>null</c> to keep the colour that vatSys selects.
    /// </summary>
    CustomColour? SelectGroundTrackColour(Track track);
}
