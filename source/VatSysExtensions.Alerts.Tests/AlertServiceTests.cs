using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using VatSysExtensions.Alerts.Internal;

namespace VatSysExtensions.Alerts.Tests;

public class AlertServiceTests
{
    // The store that the service gave the bridge, and what the bridge did
    AlertStore? _store;
    readonly List<string> _bridgeEvents = [];

    AlertService NewService(string owner = "dev.example.a", bool canShow = true) =>
        new(owner, NullLogger.Instance, (store, name, _) =>
        {
            if (!canShow)
                throw new MissingMemberException("This version of vatSys is not supported.");

            _store = store;
            _bridgeEvents.Add($"start {name}");
            return new Bridge(() => _bridgeEvents.Add($"stop {name}"));
        });

    static CustomAlert Alert(string id = "1", string callsign = "QFA1", string text = "ETO") =>
        new(id, callsign, text, AlertPriority.P3);

    [Fact]
    public void Start_StartsTheBridge()
    {
        using var service = NewService();

        service.Start();
        service.Start();

        _bridgeEvents.ShouldBe(["start dev.example.a"]);
    }

    [Fact]
    public void Activate_AddsTheAlertToTheStoreOfTheBridge()
    {
        using var service = NewService();
        service.Start();

        service.Activate(Alert(" 1 ", " QFA1 ", " ETO ") with { Style = AlertStyle.Emergency, CanCancel = true });

        _store!.Alerts.Single().ShouldSatisfyAllConditions(
            a => a.Key.ShouldBe(new AlertKey("dev.example.a", "1")),
            a => a.Callsign.ShouldBe("QFA1"),
            a => a.Text.ShouldBe("ETO"),
            a => a.Priority.ShouldBe(AlertPriority.P3),
            a => a.Style.ShouldBe(AlertStyle.Emergency),
            a => a.CanCancel.ShouldBeTrue());
    }

    [Theory]
    [InlineData("", "QFA1", "ETO")]
    [InlineData("1", " ", "ETO")]
    [InlineData("1", "QFA1", "")]
    public void Activate_WithoutIdCallsignOrText_Throws(string id, string callsign, string text)
    {
        using var service = NewService();
        service.Start();

        Should.Throw<ArgumentException>(() => service.Activate(Alert(id, callsign, text)));
    }

    [Fact]
    public void Activate_WithAPriorityOrStyleThatIsNotValid_Throws()
    {
        using var service = NewService();
        service.Start();

        Should.Throw<ArgumentException>(() => service.Activate(Alert() with { Priority = (AlertPriority)7 }));
        Should.Throw<ArgumentException>(() => service.Activate(Alert() with { Style = (AlertStyle)7 }));
    }

    [Fact]
    public void Activate_BeforeStart_Throws()
    {
        using var service = NewService();

        Should.Throw<InvalidOperationException>(() => service.Activate(Alert()));
    }

    [Fact]
    public void TheOwnerName_CannotBeEmpty()
    {
        Should.Throw<ArgumentException>(() => NewService(" "));
    }

    [Fact]
    public void Deactivate_RemovesTheAlert()
    {
        using var service = NewService();
        service.Start();
        service.Activate(Alert("1"));
        service.Activate(Alert("2"));

        service.Deactivate("1").ShouldBeTrue();
        service.Deactivate("1").ShouldBeFalse();

        _store!.Alerts.Single().Key.Id.ShouldBe("2");
    }

    [Fact]
    public void DeactivateAll_RemovesAllTheAlerts()
    {
        using var service = NewService();
        service.Start();
        service.Activate(Alert("1"));
        service.Activate(Alert("2"));

        service.DeactivateAll();

        _store!.Alerts.ShouldBeEmpty();
    }

    [Fact]
    public void StateChanged_IsRaised_WhenTheControllerChangesTheAlert()
    {
        using var service = NewService();
        service.Start();
        var events = new List<AlertStateChangedEventArgs>();
        service.StateChanged += (_, e) => events.Add(e);
        service.Activate(Alert());

        // The bridge changes the store when the controller clicks the alert in the label
        _store!.SetState(new AlertKey("dev.example.a", "1"), inhibited: true, cancelled: false);
        _store.SetState(new AlertKey("dev.example.a", "1"), inhibited: true, cancelled: true);

        events.Select(e => (e.Id, e.State)).ShouldBe([
            ("1", new AlertState(Inhibited: true, Cancelled: false)),
            ("1", new AlertState(Inhibited: true, Cancelled: true)),
        ]);
        service.GetState("1").ShouldBe(new AlertState(Inhibited: true, Cancelled: true));
    }

    [Fact]
    public void StateChanged_IsNotRaised_ForANewAlert_OrAChangeOfTheContent()
    {
        using var service = NewService();
        service.Start();
        var events = 0;
        service.StateChanged += (_, _) => events++;

        service.Activate(Alert());
        service.Activate(Alert(text: "NEW"));
        service.Deactivate("1");
        service.Activate(Alert());

        events.ShouldBe(0);
    }

    [Fact]
    public void AHandlerOfStateChangedThatThrows_DoesNotStopTheController()
    {
        using var service = NewService();
        service.Start();
        service.StateChanged += (_, _) => throw new InvalidOperationException("broken");
        service.Activate(Alert());

        Should.NotThrow(() => _store!.SetState(new AlertKey("dev.example.a", "1"), inhibited: true, cancelled: false));
    }

    [Fact]
    public void GetState_OfAnAlertThatIsNotActive_IsNull()
    {
        using var service = NewService();
        service.Start();

        service.GetState("1").ShouldBeNull();
    }

    [Fact]
    public void WhenVatSysCannotShowTheAlerts_TheServiceStillWorks()
    {
        using var service = NewService(canShow: false);

        service.Start();
        service.Activate(Alert());

        service.GetState("1").ShouldBe(new AlertState(Inhibited: false, Cancelled: false));
    }

    [Fact]
    public void Dispose_DeactivatesTheAlerts_AndStopsTheBridge()
    {
        var service = NewService();
        service.Start();
        service.Activate(Alert());
        var store = _store!;

        service.Dispose();
        service.Dispose();

        store.Alerts.ShouldBeEmpty();
        _bridgeEvents.ShouldBe(["start dev.example.a", "stop dev.example.a"]);
        Should.Throw<ObjectDisposedException>(() => service.Activate(Alert()));
    }

    sealed class Bridge(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}
