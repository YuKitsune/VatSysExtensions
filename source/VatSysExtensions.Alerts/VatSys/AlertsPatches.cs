using System.Collections;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Microsoft.Extensions.Logging;
using vatsys;
using VatSysExtensions.Alerts.Internal;

namespace VatSysExtensions.Alerts.VatSys;

/// <summary>
/// The Harmony patches that add the alerts of the plugins to the alerts of vatSys.
/// </summary>
/// <remarks>
/// <para>
/// The patches do not replace the alert system of vatSys: vatSys keeps its own alerts. They add the alerts of all the
/// contributors (see <see cref="AlertContributors"/>) to the results of the methods that the labels, the strips, and
/// the tone use:
/// </para>
/// <list type="bullet">
/// <item><c>GetAlerts(track)</c> and <c>HasAlert(track)</c>: postfixes add the alerts of the callsign of the track.
/// <c>AircraftAlerts</c> is not patched: only <c>vatsys.Alerts</c> reads it, to find its own alerts by track.</item>
/// <item><c>UpdateAuralAlerts</c>: a prefix plays the tone of the most urgent alert of vatSys and the plugins.</item>
/// <item><c>ASDControlDX.PaintLabel</c>: a transpiler shows the text of the alert in place of its type.</item>
/// </list>
/// <para>
/// Each plugin that has the library applies these patches, and the patches of different copies (also of different
/// versions) can be on vatSys at the same time. So each patch has the same result if it runs one time or many times:
/// the postfixes do not add an alert that is already in the result, the tone prefixes calculate the same tone, and the
/// transpiler does not change a method that another copy changed.
/// </para>
/// <para>
/// The patches of other plugins on the same methods can stop this (see <see cref="WarnAboutOtherPatches"/>). The
/// transpiler does not fail when another plugin already changed the label: the other patches still work.
/// </para>
/// <para>
/// The patch methods do not use the state of this copy of the library. Harmony finds a patch method by the ID of its
/// module and its metadata token, and two copies of the same build have the same module ID (for example, when the
/// extension host loads the same build again), so Harmony can call the patch methods of the other copy.
/// </para>
/// </remarks>
static class AlertsPatches
{
    const int ExpectedLabelTextReplacements = 2;

    /// <summary>
    /// The start of the Harmony ID of each copy, so that a copy can tell its patches from those of other plugins. Keep it
    /// the same in all versions.
    /// </summary>
    public const string HarmonyIdPrefix = "VatSysExtensions.Alerts.";

    // The logger of a bridge of this copy. Null in a copy that has no bridge, but that Harmony calls.
    static volatile ILogger? _logger;

    // The errors that were logged, so that an error in a method that vatSys calls for each frame is logged once
    static readonly HashSet<string> LoggedErrors = [];

    public static void Apply(Harmony harmony, VatSysAlertInterop interop, ILogger logger)
    {
        _logger = logger;
        var alerts = interop.AlertsType;

        Patch(harmony, AccessTools.Method(alerts, "GetAlerts", [typeof(Track)]), postfix: nameof(GetAlerts));
        Patch(harmony, AccessTools.Method(alerts, "HasAlert", [typeof(Track)]), postfix: nameof(HasAlert));
        Patch(harmony, AccessTools.Method(alerts, "UpdateAuralAlerts"), prefix: nameof(UpdateAuralAlerts));

        // Without the label text, the alerts are still shown: a plugin alert then shows its type (a number) in the label
        try
        {
            harmony.Patch(
                interop.PaintLabel,
                transpiler: new HarmonyMethod(typeof(AlertsPatches), nameof(PaintLabelTranspiler)));
        }
        catch (Exception ex)
        {
            harmony.Unpatch(interop.PaintLabel, HarmonyPatchType.Transpiler, harmony.Id);
            logger.LogWarning(ex, "Cannot show the text of the plugin alerts in the labels. The labels show the alert type");
        }

        WarnAboutOtherPatches(alerts, interop, logger);
    }

    /// <summary>
    /// The copies of this library patch vatSys so that they work together. Another plugin that patches the same methods
    /// can stop that: for example, a prefix of UpdateAuralAlerts that skips vatSys also skips the tone prefixes of the
    /// copies, which then expect that another copy played the tone. Log these plugins, so that the controller can find them.
    /// </summary>
    static void WarnAboutOtherPatches(Type alerts, VatSysAlertInterop interop, ILogger logger)
    {
        MethodBase?[] methods =
        [
            AccessTools.Method(alerts, "GetAlerts", [typeof(Track)]),
            AccessTools.Method(alerts, "HasAlert", [typeof(Track)]),
            AccessTools.Method(alerts, "UpdateAuralAlerts"),
            interop.PaintLabel,
        ];

        foreach (var method in methods)
        {
            if (method is null || Harmony.GetPatchInfo(method) is not { } info)
                continue;

            var others = info.Owners.Where(o => !o.StartsWith(HarmonyIdPrefix, StringComparison.Ordinal)).ToList();
            if (others.Count > 0)
            {
                logger.LogWarning(
                    "Another plugin patches {Method} of vatSys ({Owners}). The alerts of the plugins can be wrong: for example, a tone does not play, or a label does not show the text of an alert",
                    $"{method.DeclaringType?.Name}.{method.Name}",
                    string.Join(", ", others));
            }
        }
    }

    static void Patch(Harmony harmony, MethodInfo? original, string? prefix = null, string? postfix = null)
    {
        if (original is null)
            throw new MissingMemberException($"Cannot find the vatSys method for the patch {prefix ?? postfix}. This version of vatSys is not supported.");

        harmony.Patch(
            original,
            prefix: prefix is null ? null : new HarmonyMethod(typeof(AlertsPatches), prefix),
            postfix: postfix is null ? null : new HarmonyMethod(typeof(AlertsPatches), postfix));
    }

    // The labels and the strips call this for each track, for each frame. Most aircraft have no plugin alerts, so it
    // does not allocate for them.
    static void GetAlerts(Track __0, ref object __result)
    {
        try
        {
            if (__result is not IList result || VatSysAlertInterop.GetCallsign(__0) is not { } callsign)
                return;

            IList? merged = null;
            foreach (var contributor in AlertContributors.Default.All)
            {
                foreach (var alert in Ask(contributor.Item1, () => contributor.Item2(callsign)))
                {
                    if (result.Contains(alert) || merged?.Contains(alert) == true)
                        continue;

                    merged ??= Copy(result);
                    merged.Add(alert);
                }
            }

            if (merged is not null)
                __result = Sort(merged);
        }
        catch (Exception ex)
        {
            LogError(nameof(GetAlerts), ex);
        }
    }

    static void HasAlert(Track __0, ref bool __result)
    {
        try
        {
            if (__result || VatSysAlertInterop.GetCallsign(__0) is not { } callsign)
                return;

            __result = AlertContributors.Default.All.Any(c => Ask(c.Item1, () => c.Item2(callsign)).Any());
        }
        catch (Exception ex)
        {
            LogError(nameof(HasAlert), ex);
        }
    }

    // vatSys calls it when a track or an alert changes. vatSys would play the tone of its own alerts only, and stop the
    // tone of a plugin. With more than one copy, each prefix calculates the same tone; the first one is enough.
    static bool UpdateAuralAlerts(bool __runOriginal)
    {
        if (!__runOriginal)
            return false;

        var contributors = AlertContributors.Default.All;
        if (contributors.Length == 0)
            return true;

        try
        {
            var interop = VatSysAlertInterop.Shared;

            // The same as vatSys: the most urgent alert that is not inhibited or cancelled, on an aircraft that the
            // controller has jurisdiction of
            var priority = 0;
            foreach (var alert in interop.GetVatSysAlerts())
            {
                if (interop.IsInhibited(alert) || interop.IsCancelled(alert))
                    continue;

                if (VatSysAlertInterop.IsAudible(interop.GetTrack(alert)) || VatSysAlertInterop.IsAudible(interop.GetTrack2(alert)))
                    priority = MoreUrgent(priority, (int)interop.GetPriority(alert));
            }

            foreach (var contributor in contributors)
                priority = MoreUrgent(priority, Ask(contributor.Item1, contributor.Item4, 0));

            interop.SetTone(priority == 0 ? null : (AlertPriorities)priority);
            return false;
        }
        catch (Exception ex)
        {
            LogError(nameof(UpdateAuralAlerts), ex);
            return true;
        }
    }

    /// <summary>
    /// Shows the text of the alert in the warning and the emergency label items.
    /// </summary>
    /// <remarks>
    /// vatSys draws <c>alert.Type.ToString()</c>. The compiler makes this IL for it:
    /// <code>
    /// callvirt   AlertTypes Alert::get_Type()
    /// stloc.s    tmp
    /// ldloca.s   tmp
    /// constrained. AlertTypes
    /// callvirt   string Object::ToString()
    /// </code>
    /// The transpiler changes the first instruction to <c>call LabelText(alert)</c>, and the next four to <c>nop</c>.
    /// The other uses of <c>Alert.Type</c> in the method (the colour of the border) do not change.
    /// If the transpiler of another copy already changed the method, this one does not change it. When the patches of
    /// that copy are removed, Harmony runs the other transpilers again on the original method.
    /// </remarks>
    static IEnumerable<CodeInstruction> PaintLabelTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        if (code.Any(IsLabelTextCall))
            return code;

        var getType = AccessTools.PropertyGetter(AccessTools.TypeByName("vatsys.Alert"), "Type")
            ?? throw new MissingMemberException("Cannot find vatsys.Alert.Type. This version of vatSys is not supported.");
        var toString = AccessTools.Method(typeof(object), nameof(ToString));
        var labelText = AccessTools.Method(typeof(AlertsPatches), nameof(LabelText));

        var replacements = 0;
        for (var i = 0; i + 4 < code.Count; i++)
        {
            if (!code[i].Calls(getType)
                || !code[i + 1].IsStloc()
                || (code[i + 2].opcode != OpCodes.Ldloca && code[i + 2].opcode != OpCodes.Ldloca_S)
                || code[i + 3].opcode != OpCodes.Constrained
                || !code[i + 4].Calls(toString))
                continue;

            // A branch to one of the removed instructions would break the method
            if (code.Skip(i + 1).Take(4).Any(c => c.labels.Count > 0 || c.blocks.Count > 0))
                continue;

            code[i].opcode = OpCodes.Call;
            code[i].operand = labelText;
            for (var j = i + 1; j <= i + 4; j++)
            {
                code[j].opcode = OpCodes.Nop;
                code[j].operand = null;
            }

            replacements++;
        }

        // Another plugin can change the same instructions first (for example, the Custom Alerts Extension, which this
        // library replaces). Then the labels show the text of that plugin. Do not fail, because the other patches still
        // work, and Harmony runs this again on the original method when the patches of the method change.
        if (replacements != ExpectedLabelTextReplacements)
        {
            LogWarning(
                nameof(PaintLabelTranspiler),
                $"Found {replacements} alert texts in ASDControlDX.PaintLabel, and expected {ExpectedLabelTextReplacements}. " +
                "Another plugin changed the labels, or this version of vatSys is not supported. A label can show the alert type in place of the text of a plugin alert");
        }

        return code;
    }

    // A call to LabelText of any copy of the library
    static bool IsLabelTextCall(CodeInstruction instruction) =>
        instruction.operand is MethodInfo { Name: nameof(LabelText) } method
        && method.DeclaringType?.FullName == typeof(AlertsPatches).FullName;

    // Called by ASDControlDX.PaintLabel in place of alert.Type.ToString(). A plugin alert has its text as its name.
    static string LabelText(object alert)
    {
        try
        {
            var interop = VatSysAlertInterop.Shared;
            var name = interop.GetName(alert);
            return string.IsNullOrEmpty(name) ? interop.GetAlertType(alert).ToString() : name;
        }
        catch (Exception ex)
        {
            LogError(nameof(LabelText), ex);
            return "";
        }
    }

    // A copy of the list: a List<vatsys.Alert>, which the patched methods can return
    static IList Copy(IList list)
    {
        var copy = VatSysAlertInterop.Shared.NewAlertList();
        foreach (var item in list)
            copy.Add(item);

        return copy;
    }

    // The same sequence as vatSys: the alerts that are not inhibited first, then by priority. The sort is stable, so the
    // alerts of vatSys are before the alerts of the plugins with the same priority.
    static IList Sort(IList alerts)
    {
        var interop = VatSysAlertInterop.Shared;
        var sorted = interop.NewAlertList();
        foreach (var alert in alerts.Cast<object>().OrderBy(a => interop.IsInhibited(a) ? 1 : 0).ThenBy(interop.GetPriority))
            sorted.Add(alert);

        return sorted;
    }

    // 0 is no tone. P1 is the most urgent.
    static int MoreUrgent(int a, int b) => a == 0 ? b : b == 0 ? a : Math.Min(a, b);

    // A contributor can be in a different plugin. Its error must not stop vatSys or the other contributors.
    static IEnumerable<object> Ask(string owner, Func<IEnumerable<object>> ask) => Ask(owner, ask, []);

    static T Ask<T>(string owner, Func<T> ask, T fallback)
    {
        try
        {
            return ask();
        }
        catch (Exception ex)
        {
            LogError($"the alerts of {owner}", ex);
            return fallback;
        }
    }

    static void LogError(string place, Exception exception)
    {
        if (IsFirst(place))
            _logger?.LogError(exception, "Error in the alert patch of {Place}. vatSys used its own result", place);
    }

    static void LogWarning(string place, string message)
    {
        if (IsFirst(place))
            _logger?.LogWarning("{Message}", message);
    }

    static bool IsFirst(string place)
    {
        lock (LoggedErrors)
            return LoggedErrors.Add(place);
    }
}
