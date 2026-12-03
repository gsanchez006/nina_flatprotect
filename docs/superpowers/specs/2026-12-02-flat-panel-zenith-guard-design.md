# Flat Panel Protect: NINA plugin design

Date: 2026-12-02
Status: draft, awaiting approval

## Intent

Some observatories are so tight that a motorized flat panel's arm can only swing open or closed safely when the
telescope points at zenith. At any other angle the arm can strike a wall, roof or other equipment.

This NINA plugin makes that rule something NINA enforces. NINA must never open or close the flat panel unless the
scope is at zenith. As an option, the plugin moves the scope to zenith itself, moves the panel, then puts the scope
back.

## Goals

1. **Guard.** No route inside NINA can open or close the panel unless the scope is at zenith. That includes:
   - the Equipment > Flat Device buttons;
   - the sequencer's Open Cover and Close Cover steps;
   - the cover moves inside the built-in flats steps (Auto Exposure Flat, Auto Brightness Flat, Trained Flat, Trained
     Dark Flat);
   - the Flat Wizard;
   - other plugins and the Advanced API.

   A refused move tells the user why, and a sequence step that depended on it fails.

   The guard also covers:
   - **Raw driver commands.** `Action` and `SendCommand*` on the panel are blocked while the guard is on, because on
     many panels a raw command can open or close the cover. A setting can allow them.
   - **Scope movement during the swing.** While the panel is opening or closing, nothing in NINA may slew, park,
     unpark, home or move-axis the telescope.
   - **Pier side (optional).** "At zenith" can also require a chosen side of the pier on a German equatorial mount.
2. **Auto-zenith (optional, off by default).** When it is on, an open or close that the guard would refuse does this
   instead:
   1. Record the scope's state.
   2. Slew to zenith.
   3. Confirm the scope is at zenith.
   4. Open or close the panel.
   5. Put the scope back where it was.

   **Parked scope.** Unpark, slew to zenith, open or close, park again.

   Auto-zenith never slews unless the roof or dome shutter is open and the safety monitor reports safe. Each check
   applies only when that device is connected.

## Non-goals

- Guarding the panel against software outside NINA, such as the driver's own setup dialog or another ASCOM client.
- Blocking telescope slews while the panel sits open or closed. Slews are blocked only during the swing itself.
- Light on/off and brightness. Those are never guarded.
- Any change to how NINA's flats routines work, beyond the cover moves being guarded.

## Anti-goals (failure even if it "works")

- **A guard that fails open.** If the plugin cannot see the scope's position, cannot install itself, or hits an
  error, the panel must not move. Losing the guard without a loud notification is the worst outcome.
- **Moving the scope while the panel is part-way through a move.** This happens if the panel reports a failed or
  partial move and the scope slews back anyway.
- **Slewing the scope without the user turning auto-zenith on.**
- **Slewing the scope into a closed roof**, or while the safety monitor reports unsafe.

## Constraints

- Target NINA 3.2.x. Package `NINA.Plugin` 3.2.0.9001, `net8.0-windows`, WPF, MEF `[Export(typeof(IPluginManifest))]`,
  and `MinimumApplicationVersion` 3.2.0.0. This is the same stack as `canon_nina`. Mirror its layout: csproj,
  `Properties/AssemblyInfo.cs`, `Options.xaml` DataTemplate keyed `<AssemblyTitle>_Options`, `build.ps1`/`build.bat`
  producing a zip, opt-in `DeployToNina`, and an xUnit test project under `tests/`.
- No third-party runtime-patching library (no Harmony).
- Settings are stored per profile through `PluginOptionsAccessor`, as in `canon_nina`.
- The reference NINA source is at `../nina`, commit `8e53588ec`. Line references below are to that commit.

## Decisions log

These were settled with the user after the builder check:
1. Auto-zenith checks the roof or dome shutter and the safety monitor before slewing.
2. Raw driver commands are blocked while the guard is on, with a setting to allow them.
3. Slews are blocked during the panel swing.
4. Required pier side is an optional setting, default Either.

## Approaches considered

**A. Wrap the panel object on connect (chosen).** Every route listed under Goals ends in `FlatDeviceVM.OpenCover` /
`CloseCover` (`NINA.WPF.Base/ViewModel/Equipment/FlatDevice/FlatDeviceVM.cs:306,335`). Those call
`FlatDevice.Open(token)` / `FlatDevice.Close(token)` on the VM's `IFlatDevice FlatDevice` property, which has a
private setter (line 365).

The VM raises its `Connected` event only after it has assigned `FlatDevice`, filled `FlatDeviceInfo` and started the
update timer (lines 207–240). It raises the event with itself as `sender`. The plugin handles that event and uses
reflection to replace `FlatDevice` with a `GuardedFlatDevice` wrapper around the real device. Nothing in NINA casts
`FlatDevice` to a concrete type.

- Pros: covers every route in one place, with no extra libraries.
- Cons: it depends on one private setter. A NINA update could break that, so the plugin must detect a failed swap and
  say so loudly.

**B. Runtime-patch `FlatDeviceVM.OpenCover`/`CloseCover` with Harmony.** It hooks public interface methods, so it is
slightly more stable across NINA versions. It adds a third-party patching dependency, is more invasive, and can
conflict with other plugins patching the same methods. Not chosen.

**Ruled out:**
- Sequencer-only "Safe Open/Close Cover" steps: they miss the manual buttons and the Flat Wizard.
- Replacing the handler behind `IFlatDeviceMediator`: the Equipment tab buttons call the VM's commands directly and
  never touch the mediator.
- An external ASCOM/Alpaca guard driver in front of the panel: that is not a NINA plugin, and it would need its own
  telescope connection.

## Design

### 1. Installing the wrapper

- In the plugin constructor, subscribe to `IFlatDeviceMediator.Connected`. `canon_nina` subscribes to
  `ICameraMediator.Connected` in its constructor the same way, so the handler is already registered by then.
  Unsubscribe in `Teardown`.
- On `Connected`, take `sender` as the VM and do the following:
  1. Read its `FlatDevice` property.
  2. If it is already a `GuardedFlatDevice`, do nothing.
  3. Otherwise set `FlatDevice` to `new GuardedFlatDevice(inner, gate)` through the property's non-public setter.
     The setter raises `PropertyChanged`, which is fine.
- **The panel is already connected when the plugin loads.** This happens if NINA connected equipment before plugin
  construction finished. The plugin must still wrap the panel. One way is to reach the VM through the mediator's
  protected `handler` field (`DeviceMediator.cs:35`). The builder decides how, but this case must be covered.
- **Failed swap.** If the swap fails because the property is missing, the setter is gone, or the sender is not the
  expected type, then:
  - log an error;
  - show a persistent `Notification.ShowError` that says the flat panel guard is NOT active;
  - show the same status on the plugin's options page.

  The guard cannot block what it never wrapped, so the notification is the safety net.
- On reconnect, NINA creates or assigns the raw device again and raises `Connected` again, so the wrapper is applied
  again. Disconnect needs nothing; the wrapper forwards `Disconnect()`.

### 1b. Installing the telescope wrapper

The same technique is applied to the telescope. `TelescopeVM.Telescope` has a private setter
(`NINA.WPF.Base/ViewModel/Equipment/Telescope/TelescopeVM.cs:361`). It is assigned before `Connected` fires
(lines 407 and 534).

On `ITelescopeMediator.Connected`, the plugin replaces it with `GuardedTelescope : ITelescope`. The wrapper forwards
every member, about 78 of them, and relays `PropertyChanged`. The already-connected-at-load case and the loud
failed-swap notification are handled exactly as for the panel.

While a panel move is in progress (a flag the gate sets around `inner.Open`/`inner.Close`), `GuardedTelescope` throws
on these:
- `SlewToCoordinates*` and `SlewToAltAz*`;
- `Park`, `Unpark` and `FindHome`;
- `MoveAxis` with a non-zero rate.

`MoveAxis` with rate 0 is allowed so a stop always gets through. So are `PulseGuide` and tracking changes, because
guide pulses move the scope by arcseconds.

The plugin's own auto-zenith slews happen before and after the panel moves, never during, so they need no exemption.

**Fail closed (my call).** If a telescope is connected but `GuardedTelescope` could not be installed, the gate
refuses every panel move, because it cannot promise the scope stays still. The error notification names the cause.

### 2. `GuardedFlatDevice : IFlatDevice`

- It forwards every `IFlatDevice` and `IDevice` member to the inner device, including the property setters
  (`LightOn`, `Brightness`, `PortName`), and it relays the inner device's `PropertyChanged`.
- `Open(ct, delay)` and `Close(ct, delay)` first run the gate (section 3) for the requested move, and only call
  `inner.Open`/`inner.Close` if the gate allows it.
- **Raw commands.** `Action`, `SendCommandString`, `SendCommandBool` and `SendCommandBlind` throw "blocked by Flat
  Panel Protect" while the guard is on, unless the "Allow raw driver commands" setting is on.
  - NINA's `FlatDeviceVM` returns these results to callers such as other plugins and the Advanced API (lines ~436–452).
  - `SupportedActions` is still forwarded.
  - NINA's light and brightness controls use the `LightOn`/`Brightness` properties (`FlatDeviceVM.cs:155,424`), not
    these members, so they keep working.
- When the guard setting is off, `Open`/`Close` and the raw commands pass straight through.
- **Device setup views.** NINA's device-specific views (Alnitak, Pegasus, Artesky) only bind `PortName`/`PortNames`.
  They cannot move the cover.
- **Device settings panels (my call).** The Equipment tab shows a plugin device's settings panel by looking up the
  resource `<device type FullName>_FlatDeviceSettings`, or `_TelescopeSettings` for the telescope, against the
  connected device object (`FlatDeviceView.xaml:311-320`, `GenericTemplateSelector`). Wrapping would hide it.

  The plugin registers `…GuardedFlatDevice_FlatDeviceSettings` and `…GuardedTelescope_TelescopeSettings` templates.
  Each one does the same lookup for the inner device, so its own panel still appears.

  NINA's Alnitak, Pegasus and Artesky setup views bind the device chooser's `SelectedDevice`, which is the raw device,
  so the wrapper does not affect them.

### 3. The gate

**"At zenith"** means:
- a telescope is connected;
- it is not slewing;
- its reported altitude is at least `90° − tolerance`;
- if "Required pier side" is set to East or West, `TelescopeInfo.SideOfPier` equals it. A mount reporting
  `pierUnknown` fails this check.

The tolerance comes from settings, default 1.0°. "Required pier side" defaults to Either, which means no pier-side
check.

The gate also refuses if a telescope is connected but `GuardedTelescope` is not installed (section 1b).

**Auto-zenith off:**
- If the scope is at zenith, the move proceeds.
- Otherwise the plugin refuses. It throws an exception whose message gives the reason, for example *"Flat panel open
  refused: telescope altitude 42.3°, zenith requires ≥ 89.0°"* or *"…no telescope connected"*. It logs the reason and
  shows `Notification.ShowError`.

NINA's VM catches the exception, logs it and returns `false`. The sequencer's Open/Close Cover steps then see the cover
state unchanged and fail with `SequenceEntityFailedException` (`NINA.Sequencer/SequenceItem/FlatDevice/OpenCover.cs`).
That is the intended outcome.

**Auto-zenith on**, when the scope is not already at zenith:

0. **Roof and safety check** before anything moves:
   - If a dome or roof is connected (`IDomeMediator`), its shutter must read Open.
   - If a safety monitor is connected (`ISafetyMonitorMediator`), it must read safe.

   Otherwise refuse with the reason, for example *"Auto-zenith refused: roof shutter is Closed"*. A device that is not
   connected is not checked. Re-check both just before each slew (zenith and return).
1. **Record:** `AtPark`, `AtHome`, `TrackingEnabled`, `AlignmentMode`, side of pier, current RA/Dec, current
   altitude/azimuth, and the local sidereal time.
2. **If parked:** call `UnparkTelescope`. If that fails, refuse.
3. **Slew to zenith:** use equatorial coordinates RA = local sidereal time and Dec = site latitude, through
   `ITelescopeMediator.SlewToCoordinatesAsync`, so NINA's dome sync and settle time apply.
   - **Required pier side set.** Choose the target slightly east or west of the meridian: RA = LST ± an hour-angle
     offset of half the tolerance. Use whichever candidate `ITelescopeMediator.DestinationSideOfPier()` says lands on
     the required side. If neither does, refuse.
   - If the slew fails, refuse and leave the scope where it ended up.
4. **Re-check "at zenith"** after the slew settles. If the check fails, refuse and leave the scope where it ended up,
   even if it was unparked in step 2 (my call: same as a failed slew).
5. **Stop tracking** while at zenith (`SetTrackingEnabled(false)`), so the scope does not drift off zenith during a
   long panel move. *Builder's call to confirm on hardware; if a mount rejects it, continue with tracking on.*
6. **Move the panel:** call `inner.Open`/`inner.Close`.
7. **Return** only if the panel reached the requested state (`CoverState` Open or Closed):
   - was parked → `ParkTelescope`;
   - was tracking → `SlewToCoordinatesAsync` to the recorded RA/Dec, so the scope returns to its target even though
     time has passed, and tracking resumes;
   - was at home → `FindHome`. Home is a mechanical position that coordinates cannot restore;
   - was neither, equatorial mount → `SlewToCoordinatesAsync` to the same hour angle and Dec (recorded RA plus the
     sidereal time that has passed, same epoch), then `SetTrackingEnabled(false)`. If `DestinationSideOfPier` says the
     slew would end on the other side of the pier, do not slew: report the error and leave the scope at zenith;
   - was neither, alt-az mount → `SlewToTopocentricCoordinates` to the recorded altitude/azimuth, tracking off.

   *Changed in 1.0.1 after a hardware test.* 1.0.0 returned every stationary scope by altitude/azimuth. A German
   equatorial mount at its home position points at the pole, where altitude/azimuth does not fix the RA axis angle:
   GSServer came back pointing at the pole with the RA axis turned 90° and the pier side flipped.

   After any return, read the telescope and check it is back: `AtPark`, `AtHome`, or within 1° of the recorded
   position (and on the recorded side of pier for the hour-angle return). NINA's `SlewAsyncInternal` returns `true`
   even when the driver's slew threw (`AscomTelescope.SlewToAltAz` logs the error and returns `false`, which the
   view model ignores), so the mediator's result alone does not show a refused slew.
8. **If the panel did not reach the requested state**, do not move the scope. The arm may be part-way through its
   swing. Report the error and return `false`.
9. **If the return slew or park fails**, report the error. The panel move itself succeeded, so `Open`/`Close` still
   returns the device's result.

Other rules for auto-zenith:
- **No mount park support.** NINA's `ParkTelescope` already handles mounts that cannot park by slewing to the pole and
  stopping tracking (`TelescopeVM.cs:152`). A scope in that state has `AtPark = false` and tracking off, so it returns
  as a stationary scope (same hour angle on an equatorial mount).
- **Cancellation.** The caller's token is passed to every slew. Manual buttons pass `CancellationToken.None`. If
  cancelled mid-flow, stop and leave the scope where it is. Never move the panel after a cancellation.
- **Guiding (my call).** If NINA's guider is guiding when auto-zenith starts, stop guiding before the zenith slew and
  restart it after the return slew. Do not restart it if the scope was re-parked.
- **One move at a time.** Only one auto-zenith flow runs at a time. A second open/close request waits for the first
  to finish.

### 4. Settings (Options > Plugins)

| Setting | Default | Notes |
|---|---|---|
| Guard enabled | on | Off = panel commands pass straight through. |
| Zenith tolerance (°) | 1.0 | Allowed range 0.1–10. |
| Auto-zenith | off | Disabled in the UI while the guard is off. |
| Required pier side | Either | Either / East / West. Applies to the gate and to the auto-zenith target. |
| Allow raw driver commands | off | On = `Action`/`SendCommand*` reach the panel even while the guard is on. |

The options page also shows, separately for the panel and the telescope, whether the guard is currently installed:
installed, not connected, or **failed to install**.

### 5. Testing

**Unit tests** (xUnit, as in `canon_nina`). The gate and the auto-zenith flow run against fake telescope and
flat-device mediators. Cover:
- refusal for each reason, including roof closed, unsafe, wrong pier side and telescope guard missing;
- every return path: parked, tracking, stationary;
- no scope movement after a failed or partial panel move;
- cancellation at each step;
- pier-side target selection;
- `GuardedTelescope` blocking slew, park, unpark, home and move-axis during a panel move, and allowing them otherwise;
- raw commands blocked or allowed by the setting.

A test also checks that `FlatDeviceVM` and `TelescopeVM` still expose the non-public `FlatDevice` and `Telescope`
setters the swaps depend on, so a NINA package bump that breaks them fails CI.

**Manual checklist** with NINA's simulator telescope and an ASCOM CoverCalibrator simulator. Exercise every route from
Goals with auto-zenith off, then on, starting from these states: parked, tracking a target, stationary. Also:
- try a manual slew while the panel is moving;
- turn on "Required pier side" with the simulator mount set to German equatorial;
- run auto-zenith with the simulated dome's shutter closed.

## Left to the builder

- Plugin GUID, assembly metadata and the icon.
- How the already-connected case reaches the VM (section 1).
- Fake and mock structure in tests.
- The exact wording of messages, within the tone above.
