using vatsys;
using Segment = vatsys.FDP2.FDR.ExtractedRoute.Segment;

namespace EtoAlertExtension;

/// <summary>
/// Finds the waypoints where the pilot estimate (PETO) differs from the estimate of vatSys (ETO).
/// </summary>
/// <remarks>
/// <para>
/// vatSys does not keep calculating the ETO of a waypoint that has a PETO, so the PETO is compared with the ETO that
/// vatSys had when the PETO was entered. <c>FDP2.SetPETO</c> keeps it:
/// </para>
/// <list type="bullet">
/// <item>The ETO of the waypoint becomes the PETO, and <c>IsPETO</c> is true.</item>
/// <item>If the PETO is less than 150 seconds from the ETO, the SETO becomes the PETO: vatSys accepts it.</item>
/// <item>Otherwise the SETO is the ETO before the PETO (of the first PETO, if the pilot gives a second one).</item>
/// </list>
/// <para>
/// So the difference between the ETO and the SETO of a PETO waypoint is the difference between the PETO and the estimate
/// of vatSys. The waypoints that the aircraft passed have an ATO, and are not checked: a position report also sets
/// <c>IsPETO</c>.
/// </para>
/// </remarks>
static class PetoDifferences
{
    /// <summary>
    /// The names of the waypoints that the aircraft did not pass, where the PETO differs from the estimate of vatSys by
    /// more than <paramref name="threshold"/>. Empty if there is none.
    /// </summary>
    public static string[] Find(FDP2.FDR.ExtractedRoute route, TimeSpan threshold) =>
        route.ToList()
            .Where(s => IsDifferentPeto(s, threshold) && !string.IsNullOrEmpty(s.Intersection?.Name))
            .Select(s => s.Intersection.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    // vatSys uses DateTime.MaxValue for a time that it does not have
    static bool IsDifferentPeto(Segment segment, TimeSpan threshold) =>
        segment.Type == Segment.SegmentTypes.WAYPOINT
        && segment.IsPETO
        && segment.ATO == DateTime.MaxValue
        && segment.ETO != DateTime.MaxValue
        && segment.SETO != DateTime.MaxValue
        && (segment.ETO - segment.SETO).Duration() > threshold;
}
