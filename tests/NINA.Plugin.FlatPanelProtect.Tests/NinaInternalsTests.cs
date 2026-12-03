using System.Reflection;
using NINA.Equipment.Interfaces;
using NINA.WPF.Base.ViewModel.Equipment.FlatDevice;
using NINA.WPF.Base.ViewModel.Equipment.Telescope;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

// Canary tests: fail the build if a NINA update removes the internals the device swap depends on.
public class NinaInternalsTests {
    [Fact]
    public void FlatDeviceVM_FlatDevice_has_nonpublic_setter() {
        var p = typeof(FlatDeviceVM).GetProperty("FlatDevice", BindingFlags.Public | BindingFlags.Instance);
        Assert.NotNull(p);
        Assert.Equal(typeof(IFlatDevice), p!.PropertyType);
        Assert.NotNull(p.GetSetMethod(nonPublic: true));
    }

    [Fact]
    public void TelescopeVM_Telescope_has_nonpublic_setter() {
        var p = typeof(TelescopeVM).GetProperty("Telescope", BindingFlags.Public | BindingFlags.Instance);
        Assert.NotNull(p);
        Assert.Equal(typeof(ITelescope), p!.PropertyType);
        Assert.NotNull(p.GetSetMethod(nonPublic: true));
    }

    [Fact]
    public void DeviceMediator_has_protected_handler_field() {
        Assert.NotNull(typeof(NINA.WPF.Base.Mediator.DeviceMediator<,,>).GetField("handler", BindingFlags.NonPublic | BindingFlags.Instance));
    }
}
