// The registry that all the copies of this library share. Use only types of mscorlib here.
//
// In .NET, the identity of a type includes the assembly that contains it. Each plugin merges its own copy of
// VatSysExtensions.Alerts into its assembly, thus a type that this library declares is a different type in each plugin.
// vatSys loads mscorlib one time for the process, thus all the plugins have the same Tuple, Func, and IEnumerable types.
// Do not use ValueTuple: on .NET Framework it can come from the System.ValueTuple package, and plugins can load
// different copies of that package.
using Contributor = System.Tuple<
    string,
    System.Func<string, System.Collections.Generic.IEnumerable<object>>,
    System.Func<System.Collections.Generic.IEnumerable<object>>,
    System.Func<int>>;

namespace VatSysExtensions.Alerts.Internal;

/// <summary>
/// The plugins that show alerts in vatSys. The patches of every copy of the library ask all of them for their alerts.
/// </summary>
/// <remarks>
/// <para>
/// A contributor is a <c>Tuple</c> of:
/// </para>
/// <list type="number">
/// <item>The owner name of the plugin.</item>
/// <item>The alerts of a callsign: <c>vatsys.Alert</c> objects, in the sequence of activation.</item>
/// <item>All the alerts of the plugin: <c>vatsys.Alert</c> objects.</item>
/// <item>The priority of the tone that the plugin wants (1 to 4), or 0 for no tone.</item>
/// </list>
/// <para>
/// This is the contract between the copies of the library: do not change the slot name or the types. If you must change
/// them, use a new slot name (for example, <c>v2</c>), and keep the old slot for the older copies.
/// </para>
/// </remarks>
sealed class AlertContributors
{
    public const string DefaultSlotName = "VatSysExtensions.Alerts.v1.Contributors";

    /// <summary>
    /// The contributors of the vatSys process.
    /// </summary>
    public static AlertContributors Default { get; } = new(DefaultSlotName);

    // Item 0 is the contributors. It is replaced, so that the patches can read it without a lock. The array is in the
    // AppDomain slot, so that all the copies have the same array, and use it as the lock.
    readonly Contributor[]?[] _holder;

    /// <param name="slotName">The name of the AppDomain slot. The tests use their own.</param>
    public AlertContributors(string slotName)
    {
        // All the copies get the same instance of an interned string. Thus, all the copies use the same lock.
        lock (string.Intern(slotName))
        {
            var value = AppDomain.CurrentDomain.GetData(slotName);
            if (value is null)
            {
                value = new Contributor[]?[] { [] };
                AppDomain.CurrentDomain.SetData(slotName, value);
            }

            _holder = value as Contributor[]?[] ?? throw new InvalidOperationException(
                $"The AppDomain slot {slotName} contains a {value.GetType()}. The expected type is {typeof(Contributor[][])}.");
        }
    }

    /// <summary>
    /// All the contributors, in the sequence that they were added.
    /// </summary>
    public Contributor[] All => Volatile.Read(ref _holder[0]) ?? [];

    /// <summary>
    /// Adds the contributor. A contributor with the same owner name is replaced (for example, a plugin that did not stop
    /// before it was loaded again).
    /// </summary>
    /// <returns>The contributor that was replaced, or null.</returns>
    public Contributor? Add(Contributor contributor)
    {
        lock (_holder)
        {
            var all = All;
            var replaced = all.FirstOrDefault(c => c.Item1 == contributor.Item1);
            Volatile.Write(ref _holder[0], [..all.Where(c => c != replaced), contributor]);
            return replaced;
        }
    }

    /// <summary>
    /// Removes the contributor. Does nothing if it was replaced.
    /// </summary>
    public void Remove(Contributor contributor)
    {
        lock (_holder)
            Volatile.Write(ref _holder[0], All.Where(c => !ReferenceEquals(c, contributor)).ToArray());
    }
}
