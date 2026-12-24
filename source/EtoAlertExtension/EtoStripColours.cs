// The coloured waypoints, in an AppDomain slot. Use only types of mscorlib: see Slot.
using Waypoints = System.Collections.Generic.Dictionary<string, System.Collections.Generic.HashSet<string>>;

using System.Reflection;
using HarmonyLib;
using Microsoft.Extensions.Logging;
using vatsys;

namespace EtoAlertExtension;

/// <summary>
/// Shows the ETO alert on the ETOs of the strip, as vatSys does: the ETO has the warning colour and no background. A PETO
/// without the alert is inverse, as vatSys draws it. VatSysExtensions.Alerts does not colour strip items, so this class
/// patches the strips of vatSys with Harmony.
/// </summary>
/// <remarks>
/// <para>
/// <c>StripPanelDX.PaintStripItem</c> paints one item of a strip. It calls <c>SetItemBrushes</c> to select the colours
/// of the item, and then draws the item with the brushes of the panel.
/// </para>
/// <list type="bullet">
/// <item>The prefix of <c>PaintStripItem</c> checks if the item is the ETO (<c>ETOP</c>) of a coloured waypoint.</item>
/// <item>vatSys calls <c>SetItemBrushes(item, hasAlert, hasAlarm, hasEto, hasPeto, ...)</c> to select the colours. Its
/// <c>hasEto</c> selects the colours of the ETO alert (warning text, no background, also with a PETO), but vatSys does
/// not raise the ETO alert, and always gives false. The prefix of <c>SetItemBrushes</c> gives true for a coloured ETO.</item>
/// </list>
/// <para>
/// vatSys paints the strips on the UI thread. The result goes from one prefix to the other in a thread-static field.
/// </para>
/// <para>
/// Harmony finds a patch method by the ID of its module and its metadata token. When the extension host loads the same
/// build of the extension again, both copies have the same module ID, and Harmony can call the patch methods of the old
/// copy. So the patch methods read the waypoints from an AppDomain slot, which all the copies share, and not from a static
/// field of their copy. See the patches of VatSysExtensions.Alerts.
/// </para>
/// </remarks>
sealed class EtoStripColours(ILogger<EtoStripColours> logger) : IDisposable
{
    const string HarmonyId = $"{Extension.Id}.strips";
    const string SlotName = $"{Extension.Id}.v1.StripColours";

    // The index of hasEto in the parameters of SetItemBrushes. The prefix uses __3: keep them the same.
    const int HasEtoParameter = 3;

    // Item 0 is the waypoints of the coloured ETOs, by callsign, or null if the strips are not patched. It is replaced,
    // so that the patches can read it without a lock.
    static readonly Waypoints?[] Slot = GetSlot();

    // The logger of the copy that patched the strips. Null in a copy that Harmony calls in place of that copy.
    static volatile ILogger? _logger;

    [ThreadStatic]
    static bool _colourPending;

    readonly Harmony _harmony = new(HarmonyId);
    bool _started;

    // Logs the first error of each patch only, because vatSys paints the strips many times each second
    static int _loggedPaintError;

    /// <exception cref="MissingMemberException">This version of vatSys is not supported.</exception>
    public void Start()
    {
        const string panelTypeName = "vatsys.StripPanelDX";
        var panel = typeof(StripItem).Assembly.GetType(panelTypeName)
            ?? throw new MissingMemberException($"Cannot find {panelTypeName}. This version of vatSys is not supported.");

        var paintStripItem = Find(panel, "PaintStripItem", p =>
            p.Length >= 4
            && p[1].ParameterType == typeof(StripItem)
            && p[2].ParameterType == typeof(FDP2.FDR)
            && p[3].ParameterType == typeof(IList<FDP2.FDR.ExtractedRoute.Segment>));

        var setItemBrushes = Find(panel, "SetItemBrushes", p =>
            p.Length > HasEtoParameter
            && p[0].ParameterType == typeof(StripItem)
            && p[HasEtoParameter].ParameterType == typeof(bool)
            && p[HasEtoParameter].Name == "hasEto");

        if (Interlocked.CompareExchange(ref Slot[0], new Waypoints(StringComparer.OrdinalIgnoreCase), null) is not null)
            throw new InvalidOperationException("The strips are already patched.");

        _started = true;
        _logger = logger;
        try
        {
            _harmony.Patch(paintStripItem, prefix: new HarmonyMethod(typeof(EtoStripColours), nameof(PaintStripItem)));
            _harmony.Patch(setItemBrushes, prefix: new HarmonyMethod(typeof(EtoStripColours), nameof(SetItemBrushes)));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// Removes the patches. The strips show their normal colours.
    /// </summary>
    public void Dispose()
    {
        if (!_started)
            return;

        _started = false;
        _harmony.UnpatchAll(HarmonyId);
        Volatile.Write(ref Slot[0], null);
        RepaintStrips();
    }

    /// <summary>
    /// Sets the ETOs that show the ETO alert: the waypoints of each callsign.
    /// </summary>
    public void Show(IReadOnlyDictionary<string, string[]> waypoints)
    {
        if (!_started)
            return;

        var next = new Waypoints(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in waypoints)
            next[pair.Key] = new HashSet<string>(pair.Value, StringComparer.OrdinalIgnoreCase);

        Volatile.Write(ref Slot[0], next);
        RepaintStrips();
    }

    static MethodInfo Find(Type type, string name, Func<ParameterInfo[], bool> parameters) =>
        AccessTools.GetDeclaredMethods(type).SingleOrDefault(m => m.Name == name && parameters(m.GetParameters()))
        ?? throw new MissingMemberException($"Cannot find {type.Name}.{name}. This version of vatSys is not supported.");

    // The strips repaint when the alerts change. But a change here can come after that repaint (for example, a new
    // waypoint of an alert that is already active), so raise Alerts.AlertsChanged again.
    void RepaintStrips()
    {
        try
        {
            MMI.InvokeOnGUI(() =>
            {
                try
                {
                    var alerts = typeof(Track).Assembly.GetType("vatsys.Alerts");
                    var instance = AccessTools.Field(alerts, "Instance")?.GetValue(null);
                    var handler = (EventHandler?)AccessTools.Field(alerts, "AlertsChanged")?.GetValue(instance);
                    handler?.Invoke(instance, EventArgs.Empty);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Cannot repaint the strips");
                }
            });
        }
        catch (Exception ex)
        {
            // For example, vatSys is closing
            logger.LogWarning(ex, "Cannot repaint the strips");
        }
    }

    // PaintStripItem(Strip strip, StripItem item, FDP2.FDR fdr, IList<Segment> route, ...). An item of a route point
    // shows the point at item.PointIndex in the route, as in vatSys.
    static void PaintStripItem(StripItem __1, FDP2.FDR __2, IList<FDP2.FDR.ExtractedRoute.Segment> __3)
    {
        _colourPending = false;
        if (Volatile.Read(ref Slot[0]) is not { } coloured || __1.Type != StripItemType.ETOP)
            return;

        try
        {
            if (__2?.Callsign is not { } callsign || !coloured.TryGetValue(callsign, out var waypoints))
                return;

            var segment = __1.PointIndexSpecified && __1.PointIndex < __3.Count ? __3[__1.PointIndex] : null;
            _colourPending = segment?.Intersection?.Name is { } name && waypoints.Contains(name);
        }
        catch (Exception ex)
        {
            if (Interlocked.Exchange(ref _loggedPaintError, 1) == 0)
                _logger?.LogError(ex, "Cannot find the ETO on the strip");
        }
    }

    // SetItemBrushes(StripItem item, bool hasAlert, bool hasAlarm, bool hasEto, ...). PaintStripItem calls it one time,
    // after its prefix.
    static void SetItemBrushes(ref bool __3)
    {
        if (!_colourPending)
            return;

        _colourPending = false;
        __3 = true;
    }

    static Waypoints?[] GetSlot()
    {
        // All the copies get the same instance of an interned string. Thus, all the copies use the same lock.
        lock (string.Intern(SlotName))
        {
            var value = AppDomain.CurrentDomain.GetData(SlotName);
            if (value is null)
            {
                value = new Waypoints?[1];
                AppDomain.CurrentDomain.SetData(SlotName, value);
            }

            return value as Waypoints?[] ?? throw new InvalidOperationException(
                $"The AppDomain slot {SlotName} contains a {value.GetType()}. The expected type is {typeof(Waypoints[])}.");
        }
    }
}
