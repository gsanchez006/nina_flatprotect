using System;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Plugin.FlatPanelProtect.Devices;
using NINA.Plugin.FlatPanelProtect.Guard;

namespace NINA.Plugin.FlatPanelProtect.Nina;

/// <summary>The live signals the plugin wires between the zenith gate, the guarded telescope and NINA.</summary>
internal static class GuardSignals {
    /// <summary>
    /// "Swing in progress": the gate is moving the panel, or (guard on) the flat panel reports its cover moving.
    /// The cover part keeps the telescope blocked after the gate's flag clears on a throw or cancel.
    /// NINA has no CoverState.Moving: ASCOM's CoverStatus.Moving maps to <see cref="CoverState.NeitherOpenNorClosed"/>.
    /// </summary>
    public static bool SwingInProgress(ZenithGate gate, IGuardSettings settings, IFlatDeviceMediator flat)
        => gate.PanelMoveInProgress || (settings.GuardEnabled && CoverReportsMoving(flat));

    /// <summary>Exceptions count as "not moving": the gate's flag is the primary signal.</summary>
    internal static bool CoverReportsMoving(IFlatDeviceMediator flat) {
        try {
            var device = flat.GetDevice() as IFlatDevice;
            if (device is GuardedFlatDevice guarded) {
                device = guarded.Inner;
            }
            if (device != null) {
                return device.Connected && device.SupportsOpenClose && device.CoverState == CoverState.NeitherOpenNorClosed;
            }
            var info = flat.GetInfo();
            return info != null && info.Connected && info.SupportsOpenClose && info.CoverState == CoverState.NeitherOpenNorClosed;
        } catch {
            return false;
        }
    }

    /// <summary>True while a motion runs through the installed guarded telescope. False if none; fails closed on exceptions.</summary>
    public static bool TelescopeMotionInFlight(ITelescopeMediator telescope) {
        try {
            return telescope.GetDevice() is GuardedTelescope guarded && guarded.MotionInFlight;
        } catch {
            return true;
        }
    }

    /// <summary>Fails closed while the installer does not exist yet (or failed to construct).</summary>
    public static bool TelescopeGuardMissing(GuardInstaller? installer) => installer?.TelescopeGuardMissing ?? true;
}
