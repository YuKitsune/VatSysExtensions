using System.Collections;
using Shouldly;
using VatSysExtensions.Alerts.Internal;
using Contributor = System.Tuple<
    string,
    System.Func<string, System.Collections.Generic.IEnumerable<object>>,
    System.Func<System.Collections.Generic.IEnumerable<object>>,
    System.Func<int>>;

namespace VatSysExtensions.Alerts.Tests;

public class AlertContributorsTests
{
    // Each test has its own AppDomain slot
    readonly string _slotName = $"VatSysExtensions.Alerts.Tests.{Guid.NewGuid():N}";

    static Contributor NewContributor(string owner, int tone = 0) =>
        Tuple.Create<string, Func<string, IEnumerable<object>>, Func<IEnumerable<object>>, Func<int>>(
            owner, _ => [], () => [], () => tone);

    [Fact]
    public void TwoInstancesOnTheSameSlot_ShareTheContributors()
    {
        var contributor = NewContributor("dev.example.a");

        new AlertContributors(_slotName).Add(contributor);

        new AlertContributors(_slotName).All.ShouldBe([contributor]);
    }

    [Fact]
    public void Add_KeepsTheSequence()
    {
        var contributors = new AlertContributors(_slotName);
        var a = NewContributor("dev.example.a");
        var b = NewContributor("dev.example.b");

        contributors.Add(a).ShouldBeNull();
        contributors.Add(b).ShouldBeNull();

        contributors.All.ShouldBe([a, b]);
    }

    [Fact]
    public void Add_WithTheOwnerNameOfAnotherContributor_ReplacesIt()
    {
        var contributors = new AlertContributors(_slotName);
        var old = NewContributor("dev.example.a");
        var reloaded = NewContributor("dev.example.a");
        contributors.Add(old);

        contributors.Add(reloaded).ShouldBeSameAs(old);

        contributors.All.ShouldBe([reloaded]);
    }

    [Fact]
    public void Remove_OfAReplacedContributor_DoesNotRemoveTheNewOne()
    {
        var contributors = new AlertContributors(_slotName);
        var old = NewContributor("dev.example.a");
        var reloaded = NewContributor("dev.example.a");
        contributors.Add(old);
        contributors.Add(reloaded);

        contributors.Remove(old);

        contributors.All.ShouldBe([reloaded]);
    }

    [Fact]
    public void TheSlot_ContainsOnlyTypesOfMscorlib()
    {
        // Each plugin has its own copy of this library. The other copies can read only the types of mscorlib.
        new AlertContributors(_slotName).Add(NewContributor("dev.example.a"));

        var mscorlib = typeof(object).Assembly;
        void Check(Type type)
        {
            type.Assembly.ShouldBe(mscorlib, $"{type} is not in mscorlib");
            foreach (var argument in type.GetGenericArguments())
                Check(argument);

            if (type.IsArray)
                Check(type.GetElementType()!);
        }

        var value = AppDomain.CurrentDomain.GetData(_slotName)!;
        Check(value.GetType());
        foreach (var contributors in (IEnumerable)value)
            Check(contributors.GetType());
    }
}
