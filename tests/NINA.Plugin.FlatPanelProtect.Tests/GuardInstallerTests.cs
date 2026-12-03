using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NINA.Equipment.Equipment.MyFlatDevice;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Plugin.FlatPanelProtect.Devices;
using NINA.Plugin.FlatPanelProtect.Guard;
using NINA.Plugin.FlatPanelProtect.Nina;
using NINA.Plugin.FlatPanelProtect.Tests.Fakes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class GuardInstallerTests {
    private sealed class FakeFlatVm {
        public IFlatDevice? FlatDevice { get; private set; }
        public void Set(IFlatDevice? d) => FlatDevice = d;
    }

    private sealed class FakeTelescopeVm {
        public ITelescope? Telescope { get; private set; }
        public void Set(ITelescope? d) => Telescope = d;
    }

    public abstract class HandlerHolder {
        protected object? handler;
        public void SetHandler(object h) => handler = h;
    }

    private readonly IFlatDeviceMediator _flat = Substitute.For<IFlatDeviceMediator>();
    private readonly ITelescopeMediator _telescope = Substitute.For<ITelescopeMediator>();
    private readonly RecordingNotifier _notifier = new();
    private readonly FakeSettings _settings = new();
    private readonly FakeObservatory _observatory = new();
    private int _flatWraps;

    private GuardInstaller Create() {
        var gate = new ZenithGate(_settings, _observatory, () => false, () => false, _notifier);
        return new GuardInstaller(_flat, _telescope,
            d => { _flatWraps++; return new GuardedFlatDevice(d, gate, _settings, _notifier); },
            t => new GuardedTelescope(t, () => false, _notifier),
            _notifier);
    }

    private Task RaiseFlatConnected(object sender) {
        _flat.Connected += Raise.Event<Func<object, EventArgs, Task>>(sender, EventArgs.Empty);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Connected_event_installs_and_sets_state() {
        using var sut = Create();
        var vm = new FakeFlatVm();
        var inner = Substitute.For<IFlatDevice>();
        vm.Set(inner);
        var changed = new List<string?>();
        sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await RaiseFlatConnected(vm);

        Assert.Equal(GuardInstallState.Installed, sut.PanelState);
        var wrapper = Assert.IsType<GuardedFlatDevice>(vm.FlatDevice);
        Assert.Same(inner, wrapper.Inner);
        Assert.Contains(nameof(GuardInstaller.PanelState), changed);
        Assert.Empty(_notifier.Errors);
    }

    [Fact]
    public async Task Failed_install_sets_Failed_and_notifies() {
        using var sut = Create();

        await RaiseFlatConnected(new object());

        Assert.Equal(GuardInstallState.Failed, sut.PanelState);
        Assert.Contains(_notifier.Errors, e => e.Contains("guard NOT active on the flat panel"));
    }

    [Fact]
    public async Task Telescope_failure_sets_TelescopeGuardMissing() {
        using var sut = Create();
        var changed = new List<string?>();
        sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _telescope.Connected += Raise.Event<Func<object, EventArgs, Task>>(new object(), EventArgs.Empty);

        Assert.Equal(GuardInstallState.Failed, sut.TelescopeState);
        Assert.True(sut.TelescopeGuardMissing);
        Assert.Contains(nameof(GuardInstaller.TelescopeGuardMissing), changed);
        Assert.Contains(_notifier.Errors, e => e.Contains("guard NOT active on the telescope"));
    }

    [Fact]
    public void Telescope_connect_installs_wrapper() {
        using var sut = Create();
        var vm = new FakeTelescopeVm();
        vm.Set(Substitute.For<ITelescope>());

        _telescope.Connected += Raise.Event<Func<object, EventArgs, Task>>(vm, EventArgs.Empty);

        Assert.Equal(GuardInstallState.Installed, sut.TelescopeState);
        Assert.False(sut.TelescopeGuardMissing);
        Assert.IsType<GuardedTelescope>(vm.Telescope);
    }

    [Fact]
    public async Task Disconnect_resets_state() {
        using var sut = Create();
        var vm = new FakeFlatVm();
        vm.Set(Substitute.For<IFlatDevice>());
        await RaiseFlatConnected(vm);
        Assert.Equal(GuardInstallState.Installed, sut.PanelState);

        _flat.Disconnected += Raise.Event<Func<object, EventArgs, Task>>(vm, EventArgs.Empty);

        Assert.Equal(GuardInstallState.NotConnected, sut.PanelState);
    }

    [Fact]
    public async Task Reconnect_with_same_inner_device_wraps_only_once() {
        using var sut = Create();
        var vm = new FakeFlatVm();
        var inner = Substitute.For<IFlatDevice>();
        vm.Set(inner);

        await RaiseFlatConnected(vm);
        var first = vm.FlatDevice;
        _flat.Disconnected += Raise.Event<Func<object, EventArgs, Task>>(vm, EventArgs.Empty);
        vm.Set(inner); // NINA reassigns the raw device on reconnect
        await RaiseFlatConnected(vm);

        Assert.Equal(1, _flatWraps);
        Assert.Same(first, vm.FlatDevice);
        Assert.Equal(GuardInstallState.Installed, sut.PanelState);
    }

    [Fact]
    public void InstallOnAlreadyConnected_fails_loudly_when_handler_not_found() {
        // A substitute mediator has no "handler" field.
        _flat.GetInfo().Returns(new FlatDeviceInfo { Connected = true });
        _telescope.GetInfo().Returns(new TelescopeInfo { Connected = false });
        using var sut = Create();

        sut.InstallOnAlreadyConnected();

        Assert.Equal(GuardInstallState.Failed, sut.PanelState);
        Assert.Contains(_notifier.Errors, e => e.Contains("guard NOT active on the flat panel"));
        Assert.Equal(GuardInstallState.NotConnected, sut.TelescopeState);
    }

    [Fact]
    public void InstallOnAlreadyConnected_installs_on_registered_handlers() {
        var flat = Substitute.For<IFlatDeviceMediator, HandlerHolder>();
        var telescope = Substitute.For<ITelescopeMediator, HandlerHolder>();
        var flatVm = new FakeFlatVm();
        flatVm.Set(Substitute.For<IFlatDevice>());
        var scopeVm = new FakeTelescopeVm();
        scopeVm.Set(Substitute.For<ITelescope>());
        ((HandlerHolder)flat).SetHandler(flatVm);
        ((HandlerHolder)telescope).SetHandler(scopeVm);
        flat.GetInfo().Returns(new FlatDeviceInfo { Connected = true });
        telescope.GetInfo().Returns(new TelescopeInfo { Connected = true });
        var gate = new ZenithGate(_settings, _observatory, () => false, () => false, _notifier);
        using var sut = new GuardInstaller(flat, telescope,
            d => new GuardedFlatDevice(d, gate, _settings, _notifier),
            t => new GuardedTelescope(t, () => false, _notifier), _notifier);

        sut.InstallOnAlreadyConnected();

        Assert.Equal(GuardInstallState.Installed, sut.PanelState);
        Assert.IsType<GuardedFlatDevice>(flatVm.FlatDevice);
        Assert.Equal(GuardInstallState.Installed, sut.TelescopeState);
        Assert.IsType<GuardedTelescope>(scopeVm.Telescope);
        Assert.False(sut.TelescopeGuardMissing);
        Assert.Empty(_notifier.Errors);
    }

    [Fact]
    public void TelescopeGuardMissing_true_when_not_installed_but_telescope_reports_connected() {
        _telescope.GetInfo().Returns(new TelescopeInfo { Connected = true });
        using var sut = Create();

        Assert.Equal(GuardInstallState.NotConnected, sut.TelescopeState);
        Assert.True(sut.TelescopeGuardMissing);
    }

    [Fact]
    public void TelescopeGuardMissing_false_when_not_installed_and_not_connected() {
        _telescope.GetInfo().Returns(new TelescopeInfo { Connected = false });
        using var sut = Create();

        Assert.False(sut.TelescopeGuardMissing);
    }

    [Fact]
    public void TelescopeGuardMissing_true_when_GetInfo_throws() {
        _telescope.GetInfo().Throws(new InvalidOperationException("x"));
        using var sut = Create();

        Assert.True(sut.TelescopeGuardMissing);
    }

    [Fact]
    public void TelescopeGuardMissing_false_when_installed() {
        _telescope.GetInfo().Returns(new TelescopeInfo { Connected = true });
        using var sut = Create();
        var vm = new FakeTelescopeVm();
        vm.Set(Substitute.For<ITelescope>());

        _telescope.Connected += Raise.Event<Func<object, EventArgs, Task>>(vm, EventArgs.Empty);

        Assert.Equal(GuardInstallState.Installed, sut.TelescopeState);
        Assert.False(sut.TelescopeGuardMissing);
    }

    [Fact]
    public void InstallOnAlreadyConnected_fails_loudly_when_GetInfo_throws() {
        _flat.GetInfo().Throws(new InvalidOperationException("nope"));
        using var sut = Create();

        sut.InstallOnAlreadyConnected();

        Assert.Equal(GuardInstallState.Failed, sut.PanelState);
        Assert.Contains(_notifier.Errors, e => e.Contains("nope"));
    }

    [Fact]
    public void Dispose_unsubscribes() {
        var sut = Create();
        sut.Dispose();

        _flat.Connected += Raise.Event<Func<object, EventArgs, Task>>(new object(), EventArgs.Empty);

        Assert.Equal(GuardInstallState.NotConnected, sut.PanelState);
    }

    private GuardInstaller InstalledTelescope() {
        var sut = Create();
        var vm = new FakeTelescopeVm();
        vm.Set(Substitute.For<ITelescope>());
        _telescope.Connected += Raise.Event<Func<object, EventArgs, Task>>(vm, EventArgs.Empty);
        Assert.Equal(GuardInstallState.Installed, sut.TelescopeState);
        return sut;
    }

    [Fact]
    public void TelescopeGuardMissing_true_when_live_device_is_a_connected_unguarded_telescope() {
        // M1: NINA swapped in a raw device after our install (state still says Installed).
        using var sut = InstalledTelescope();
        var raw = Substitute.For<ITelescope>();
        raw.Connected.Returns(true);
        _telescope.GetDevice().Returns(raw);

        Assert.True(sut.TelescopeGuardMissing);
    }

    [Fact]
    public void TelescopeGuardMissing_false_when_live_device_is_the_guarded_telescope() {
        using var sut = InstalledTelescope();
        var inner = Substitute.For<ITelescope>();
        inner.Connected.Returns(true);
        var guarded = new GuardedTelescope(inner, () => false, _notifier); // build before Returns (NSubstitute)
        _telescope.GetDevice().Returns(guarded);

        Assert.False(sut.TelescopeGuardMissing);
    }

    [Fact]
    public void TelescopeGuardMissing_false_when_live_unguarded_device_is_not_connected() {
        using var sut = InstalledTelescope();
        var raw = Substitute.For<ITelescope>();
        raw.Connected.Returns(false);
        _telescope.GetDevice().Returns(raw);

        Assert.False(sut.TelescopeGuardMissing);
    }

    [Fact]
    public void TelescopeGuardMissing_true_when_GetDevice_throws() {
        using var sut = InstalledTelescope();
        _telescope.GetDevice().Throws(new InvalidOperationException("x"));

        Assert.True(sut.TelescopeGuardMissing);
    }
}
