using System;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Plugin.FlatPanelProtect.Nina;
using NSubstitute;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class DeviceSwapperTests {
    private sealed class FakeVm {
        public IFlatDevice? FlatDevice { get; private set; }
        public void Set(IFlatDevice? d) => FlatDevice = d;
    }

    [Fact]
    public void TrySwap_replaces_private_setter_property_with_wrapper() {
        var vm = new FakeVm();
        var inner = Substitute.For<IFlatDevice>();
        var wrapper = Substitute.For<IFlatDevice>();
        vm.Set(inner);

        var ok = DeviceSwapper.TrySwap<IFlatDevice>(vm, "FlatDevice", d => wrapper, d => false, out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.Same(wrapper, vm.FlatDevice);
    }

    [Fact]
    public void TrySwap_is_noop_when_already_wrapped() {
        var vm = new FakeVm();
        var current = Substitute.For<IFlatDevice>();
        vm.Set(current);
        var called = false;

        var ok = DeviceSwapper.TrySwap<IFlatDevice>(vm, "FlatDevice", d => { called = true; return d; }, d => true, out _);

        Assert.True(ok);
        Assert.False(called);
        Assert.Same(current, vm.FlatDevice);
    }

    [Fact]
    public void TrySwap_fails_with_message_when_property_missing() {
        var ok = DeviceSwapper.TrySwap<IFlatDevice>(new object(), "FlatDevice", d => d, d => false, out var error);

        Assert.False(ok);
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void TrySwap_fails_with_no_device_when_property_null() {
        var ok = DeviceSwapper.TrySwap<IFlatDevice>(new FakeVm(), "FlatDevice", d => d, d => false, out var error);

        Assert.False(ok);
        Assert.Equal("no device", error);
    }

    [Fact]
    public void TrySwap_fails_when_wrap_throws() {
        var vm = new FakeVm();
        vm.Set(Substitute.For<IFlatDevice>());

        var ok = DeviceSwapper.TrySwap<IFlatDevice>(vm, "FlatDevice", d => throw new InvalidOperationException("boom"), d => false, out var error);

        Assert.False(ok);
        Assert.Contains("boom", error);
    }

    [Fact]
    public void FindRegisteredHandler_returns_registered_vm() {
        var mediator = new NINA.WPF.Base.Mediator.FlatDeviceMediator();
        var vm = Substitute.For<IFlatDeviceVM>();
        mediator.RegisterHandler(vm);

        Assert.Same(vm, DeviceSwapper.FindRegisteredHandler(mediator));
    }

    [Fact]
    public void FindRegisteredHandler_returns_null_without_handler_field() {
        Assert.Null(DeviceSwapper.FindRegisteredHandler(new object()));
    }
}
