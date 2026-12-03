# Flat Panel Protect Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a NINA 3.2 plugin that lets the flat panel open or close only while the telescope is at zenith. As an
option, the plugin slews to zenith itself, moves the panel and returns the scope.

**Architecture:** When a device connects, the plugin uses reflection to replace NINA's `FlatDeviceVM.FlatDevice` and
`TelescopeVM.Telescope` with wrapper objects (`GuardedFlatDevice`, `GuardedTelescope`).

- Every cover open/close in NINA goes through `GuardedFlatDevice.Open`/`Close`. Those calls go to `ZenithGate`, which
  checks the scope through a narrow `IObservatory` interface, and runs the auto-zenith sequence when that option is on.
- `GuardedTelescope` blocks slews while the gate reports a panel move in progress.
- All NINA mediator access is isolated in `MediatorObservatory`, so the gate is unit-testable with a fake.

**Tech Stack:** C# / .NET 8 (`net8.0-windows`, WPF), the `NINA.Plugin` 3.2.0.9001 NuGet package and MEF. Tests use
xUnit 2.9.2 and NSubstitute 5.3.0 (test project only).

**Spec:** `docs/superpowers/specs/2026-12-02-flat-panel-zenith-guard-design.md`. Read it first; this plan does not
repeat its rationale.

**Reference sources:** NINA source at `../nina` (commit `8e53588ec`); sibling plugin to mirror at `../canon_nina`.

## Global Constraints

- `TargetFramework` `net8.0-windows`; `UseWPF` true; `Nullable` enable; `PackageReference NINA.Plugin` `3.2.0.9001`;
  `RestorePackagesWithLockFile` true.
- `[assembly: AssemblyMetadata("MinimumApplicationVersion", "3.2.0.0")]`.
- No runtime dependency beyond `NINA.Plugin`. No Harmony. NSubstitute is allowed in the test project only.
- Root namespace and assembly name `NINA.Plugin.FlatPanelProtect`.
- `AssemblyTitle` `"Flat Panel Protect"`, so the options template key is `"Flat Panel Protect_Options"`.
- The license is MIT, mirroring `canon_nina`.
- Settings are stored per profile via `PluginOptionsAccessor(profileService, pluginGuid)`.

| Setting key | Default |
|---|---|
| `GuardEnabled` | `true` |
| `ZenithToleranceDegrees` | `1.0`, clamped to [0.1, 10] |
| `AutoZenithEnabled` | `false` |
| `RequiredPierSide` | `Either` |
| `AllowRawCommands` | `false` |

- **Fail closed.** Any refusal shows `Notification.ShowError` (lives 24 h), logs via `Logger.Error`, and throws
  `GuardRefusedException`. A failed wrapper install also shows `Notification.ShowError`.
- User-visible strings are English literals, not localized (`canon_nina` does the same).

## Review Focus

1. **Southern-hemisphere site, or local sidereal time near 0h/24h.** The zenith target has a negative Dec, and RA
   wraps into [0, 24). Test in Task 2.
2. **Open and Close requested at the same moment.** NINA's `FlatDeviceVM` uses separate semaphores for open and close,
   so both can reach the wrapper. The second must wait for the first; two swings must never overlap. Test in Task 3.
3. **The scope was moved by a hand controller or another app since NINA's last poll.** The gate must read the live
   device, not NINA's cached `TelescopeInfo`. Test in Task 7.
4. **The telescope disconnects or a slew fails during auto-zenith.** Refuse, and never move the panel. Test in Task 4.
5. **"Required pier side" is East or West, but an alt-az or fork mount reports `pierUnknown`.** The guard refuses with
   a clear reason, and auto-zenith refuses because no candidate lands on the required side. Tests in Tasks 3 and 4.

---

## File Structure

```
flat_panel_protect/
  NINA.Plugin.FlatPanelProtect.csproj      project (mirrors canon_nina csproj, incl. DeployToNina target)
  FlatPanelProtect.sln
  Properties/AssemblyInfo.cs               manifest metadata, InternalsVisibleTo tests
  FlatPanelProtectPlugin.cs                MEF plugin manifest; composition root; exposes Settings + Installer to UI
  Options.xaml / Options.xaml.cs           "Flat Panel Protect_Options" settings page
  DeviceTemplates.xaml / .xaml.cs          *_FlatDeviceSettings / *_TelescopeSettings pass-through templates
  Guard/GuardTypes.cs                      RequiredPierSide, CoverMove, ScopeState, GuardRefusedException
  Guard/IGuardSettings.cs                  settings contract read by gate and wrappers
  Guard/GuardSettings.cs                   IPluginOptionsAccessor-backed settings, INotifyPropertyChanged
  Guard/ZenithMath.cs                      pure zenith / pier-side / target maths
  Guard/IObservatory.cs                    narrow observatory contract the gate uses
  Guard/IGuardNotifier.cs                  Error(message) contract + NinaGuardNotifier (Notification + Logger)
  Guard/ZenithGate.cs                      guard check + auto-zenith flow + move lock
  Devices/GuardedFlatDevice.cs             IFlatDevice decorator
  Devices/GuardedTelescope.cs              ITelescope decorator
  Nina/MediatorObservatory.cs              IObservatory over NINA mediators (live device reads)
  Nina/DeviceSwapper.cs                    reflection: private-setter swap, mediator handler lookup
  Nina/GuardInstaller.cs                   connect/disconnect handling, install state
  tests/NINA.Plugin.FlatPanelProtect.Tests/ xUnit project, one *Tests.cs per production file
  build.ps1, build.bat                     Release build -> flatpanelprotect.zip (FlatPanelProtect\*.dll)
  README.md, CHANGELOG.md, LICENSE
  docs/manual-test-checklist.md
```

---

### Task 1: Project scaffold and NINA internals canary

**Files:**
- Create: `NINA.Plugin.FlatPanelProtect.csproj`, `FlatPanelProtect.sln`, `Properties/AssemblyInfo.cs`, `.gitignore`
  (bin/, obj/, *.zip, .vs/), `LICENSE` (MIT, copy `../canon_nina/LICENSE` and update the year to 2026)
- Create: `tests/NINA.Plugin.FlatPanelProtect.Tests/NINA.Plugin.FlatPanelProtect.Tests.csproj`
- Test: `tests/NINA.Plugin.FlatPanelProtect.Tests/NinaInternalsTests.cs`

**Interfaces:**
- Produces: a buildable plugin assembly `NINA.Plugin.FlatPanelProtect`, and a test project that references it plus
  `NSubstitute` 5.3.0.

- [ ] **Step 1: Initialize the repository.** Run `git init` in the project root. The folder is not a repository yet.
- [ ] **Step 2: Create the csproj, AssemblyInfo and test csproj.**
  - Copy `../canon_nina/NINA.Plugin.CanonAstroImage.csproj` and rename it. Drop the `CanonSensors.json` embedded
    resource. Set `NinaPluginDir` to `$(LOCALAPPDATA)\NINA\Plugins\3.0.0\FlatPanelProtect`. Exclude `tests\**` from
    the globs.
  - AssemblyInfo:
    - mirror canon_nina's attributes;
    - Title/Product `Flat Panel Protect`;
    - a newly generated `Guid`;
    - version `1.0.0.0`;
    - Description `"Only lets the flat panel open or close while the telescope is at zenith, with optional automatic slew to zenith and back."`;
    - `InternalsVisibleTo("NINA.Plugin.FlatPanelProtect.Tests")`;
    - omit Homepage, LicenseURL and ChangelogURL until a remote repo exists.
  - Test csproj: mirror the canon_nina test csproj and add `NSubstitute` `5.3.0`.
- [ ] **Step 3: Write the canary tests.** They fail the build if a NINA update removes what the swap depends on.

```csharp
public class NinaInternalsTests {
    [Fact] public void FlatDeviceVM_FlatDevice_has_nonpublic_setter() {
        var p = typeof(NINA.WPF.Base.ViewModel.Equipment.FlatDevice.FlatDeviceVM).GetProperty("FlatDevice", BindingFlags.Public | BindingFlags.Instance);
        Assert.NotNull(p); Assert.Equal(typeof(IFlatDevice), p!.PropertyType); Assert.NotNull(p.GetSetMethod(nonPublic: true));
    }
    [Fact] public void TelescopeVM_Telescope_has_nonpublic_setter() { /* same for TelescopeVM.Telescope : ITelescope */ }
    [Fact] public void DeviceMediator_has_protected_handler_field() {
        Assert.NotNull(typeof(NINA.WPF.Base.Mediator.DeviceMediator<,,>).GetField("handler", BindingFlags.NonPublic | BindingFlags.Instance));
    }
}
```

- [ ] **Step 4: Build and run.**
  Run: `dotnet test tests/NINA.Plugin.FlatPanelProtect.Tests`
  Expected: build succeeds; 3 passed. If restore fails, compare with `../canon_nina/packages.lock.json`.
- [ ] **Step 5: Commit.** `git add -A && git commit -m "chore: scaffold Flat Panel Protect plugin with NINA internals canary tests"`

---

### Task 2: Shared types, settings contract and zenith maths

**Files:**
- Create: `Guard/GuardTypes.cs`, `Guard/IGuardSettings.cs`, `Guard/ZenithMath.cs`
- Test: `tests/.../ZenithMathTests.cs`

**Interfaces:**
- Produces (namespace `NINA.Plugin.FlatPanelProtect.Guard`):
  - `public enum RequiredPierSide { Either, East, West }`
  - `public enum CoverMove { Open, Close }`
  - `public sealed record ScopeState(bool Connected, bool Slewing, bool AtPark, bool Tracking, double AltitudeDeg,
    double AzimuthDeg, PierSide SideOfPier, Coordinates? Position, double SiteLatitudeDeg, double SiteLongitudeDeg)`,
    plus `public static ScopeState Disconnected { get; }`
  - `public sealed class GuardRefusedException : Exception { public GuardRefusedException(string message) }`
  - `public interface IGuardSettings { bool GuardEnabled { get; } double ZenithToleranceDegrees { get; }
    bool AutoZenithEnabled { get; } RequiredPierSide RequiredPierSide { get; } bool AllowRawCommands { get; } }`
  - `public static class ZenithMath`:
    - `const double MinTolerance = 0.1, MaxTolerance = 10.0, DefaultTolerance = 1.0`
    - `static double ClampTolerance(double deg)`
    - `static bool IsAltitudeAtZenith(double altitudeDeg, double toleranceDeg)`: altitude ≥ 90 − tolerance
    - `static bool PierSideMatches(RequiredPierSide required, PierSide actual)`: Either → true; East ↔ `pierEast`;
      West ↔ `pierWest`; `pierUnknown` never matches East or West
    - `static double NormalizeHours(double h)`: into [0, 24)
    - `static IReadOnlyList<Coordinates> ZenithCandidates(double lstHours, double latitudeDeg, RequiredPierSide
      required, double toleranceDeg)`:
      - Either → one target: RA = LST, Dec = latitude;
      - East/West → two targets at hour angle −h and +h (RA = LST + h, then RA = LST − h), with
        h = toleranceDeg / 2 / 15 hours;
      - all targets use `Epoch.JNOW` and `new Coordinates(Angle.ByHours(ra), Angle.ByDegree(dec), Epoch.JNOW)`.

- [ ] **Step 1: Write the failing tests.**

```csharp
[Theory] [InlineData(89.0, 1.0, true)] [InlineData(88.99, 1.0, false)] [InlineData(90.0, 0.1, true)] [InlineData(85.0, 10.0, true)]
public void IsAltitudeAtZenith_uses_90_minus_tolerance(double alt, double tol, bool expected) => Assert.Equal(expected, ZenithMath.IsAltitudeAtZenith(alt, tol));

[Theory] [InlineData(0.01, 0.1)] [InlineData(25, 10)] [InlineData(1.0, 1.0)]
public void ClampTolerance_limits_to_range(double input, double expected) => Assert.Equal(expected, ZenithMath.ClampTolerance(input));

[Theory]
[InlineData(RequiredPierSide.Either, PierSide.pierUnknown, true)] [InlineData(RequiredPierSide.East, PierSide.pierEast, true)]
[InlineData(RequiredPierSide.East, PierSide.pierWest, false)]     [InlineData(RequiredPierSide.West, PierSide.pierUnknown, false)]
public void PierSideMatches_maps_required_to_ascom(RequiredPierSide r, PierSide a, bool expected) => Assert.Equal(expected, ZenithMath.PierSideMatches(r, a));

[Fact] public void Either_gives_single_target_on_meridian() {
    var c = Assert.Single(ZenithMath.ZenithCandidates(5.5, 40.0, RequiredPierSide.Either, 1.0));
    Assert.Equal(5.5, c.RA, 6); Assert.Equal(40.0, c.Dec, 6); Assert.Equal(Epoch.JNOW, c.Epoch);
}
[Fact] public void East_or_West_gives_two_targets_offset_by_half_tolerance() {
    var cs = ZenithMath.ZenithCandidates(5.5, 40.0, RequiredPierSide.East, 1.0);
    Assert.Equal(2, cs.Count); Assert.Equal(5.5 + 0.5 / 15, cs[0].RA, 6); Assert.Equal(5.5 - 0.5 / 15, cs[1].RA, 6);
}
[Fact] public void Southern_site_and_LST_wrap_are_normalized() {   // Review Focus 1
    var cs = ZenithMath.ZenithCandidates(0.01, -33.9, RequiredPierSide.West, 1.0);
    Assert.All(cs, c => Assert.InRange(c.RA, 0, 24)); Assert.All(cs, c => Assert.Equal(-33.9, c.Dec, 6));
    Assert.Equal(ZenithMath.NormalizeHours(0.01 - 0.5 / 15), cs[1].RA, 6);
}
```

- [ ] **Step 2: Run the tests and confirm they fail.**
  Run: `dotnet test tests/NINA.Plugin.FlatPanelProtect.Tests --filter FullyQualifiedName~ZenithMathTests`
  Expected: FAIL, with compile errors that `ZenithMath` and `RequiredPierSide` are not defined.
- [ ] **Step 3: Implement** the types and `ZenithMath` listed above.
- [ ] **Step 4: Run the tests and confirm they pass.** Same command; all pass.
- [ ] **Step 5: Commit.** `git commit -am "feat: zenith maths, guard types and settings contract"`
  (`git add` the new files first.)

---

### Task 3: ZenithGate guard check (auto-zenith off)

**Files:**
- Create: `Guard/IObservatory.cs`, `Guard/IGuardNotifier.cs`, `Guard/ZenithGate.cs`
- Test: `tests/.../ZenithGateGuardTests.cs`, `tests/.../Fakes/FakeObservatory.cs`, `tests/.../Fakes/FakeSettings.cs`,
  `tests/.../Fakes/RecordingNotifier.cs`

**Interfaces:**
- Consumes: Task 2 types.
- Produces:

```csharp
public interface IObservatory {
    ScopeState GetScopeState();                 // live read; ScopeState.Disconnected when no telescope
    ShutterState? GetShutterState();            // null when no dome connected
    bool? GetIsSafe();                          // null when no safety monitor connected
    bool IsGuiding { get; }
    double LocalSiderealTimeHours();
    PierSide DestinationSideOfPier(Coordinates target);
    Task<bool> UnparkAsync(CancellationToken token);
    Task<bool> ParkAsync(CancellationToken token);
    Task<bool> SlewToCoordinatesAsync(Coordinates target, CancellationToken token);
    Task<bool> SlewToAltAzAsync(double altitudeDeg, double azimuthDeg, CancellationToken token);
    bool SetTracking(bool enabled);
    Task<bool> StopGuidingAsync(CancellationToken token);
    Task<bool> StartGuidingAsync(CancellationToken token);
}
public interface IGuardNotifier { void Error(string message); void Info(string message); }
public sealed class NinaGuardNotifier : IGuardNotifier   // Error: Logger.Error + Notification.ShowError; Info: Logger.Info

public sealed class ZenithGate {
    public ZenithGate(IGuardSettings settings, IObservatory observatory, Func<bool> telescopeGuardMissing, IGuardNotifier notifier);
    public bool PanelMoveInProgress { get; }    // true only while panelMove delegate runs
    public Task<bool> RunAsync(CoverMove move, Func<CancellationToken, Task<bool>> panelMove, Func<CoverState> coverState, CancellationToken token);
    internal string? CheckAtZenith(CoverMove move, ScopeState s);   // refusal reason or null
}
```

`RunAsync` behavior:
- Guard off: call `panelMove(token)` directly. No lock, no flag.
- Guard on: take a `SemaphoreSlim(1,1)` move lock (respects `token`) for the whole call.
  - If `telescopeGuardMissing()`, refuse.
  - Otherwise run `CheckAtZenith` on `GetScopeState()`. On a pass, run the move with `PanelMoveInProgress = true` in
    a try/finally. On a failure with auto-zenith off, refuse.
  - The auto-zenith branch is Task 4. In this task, when auto-zenith is on and the check fails, refuse exactly as if
    it were off.
- "Refuse" means `notifier.Error(msg)` then `throw new GuardRefusedException(msg)`.

Refusal copy (exact; `{op}` is `open` or `close`; numbers use invariant culture with `F1`):
- `Flat panel {op} refused: no telescope connected`
- `Flat panel {op} refused: telescope is slewing`
- `Flat panel {op} refused: telescope altitude {alt}°, zenith requires ≥ {90-tol}°`
- `Flat panel {op} refused: telescope is on side of pier {actual}, {East|West} required`
- `Flat panel {op} refused: telescope guard is not installed, so the scope could move during the swing`

Check order in `CheckAtZenith`: connected, slewing, altitude, pier side. `telescopeGuardMissing` is checked before
all of them.

- [ ] **Step 1: Write the failing tests.**

  The fakes are plain classes:
  - `FakeObservatory` has settable `State`, `Shutter`, `IsSafe` and `Guiding`; records calls in a `List<string> Calls`
    (`"unpark"`, `"slew:eq"`, `"slew:altaz"`, `"park"`, `"tracking:false"`, `"guide:stop"`, `"guide:start"`); and has
    settable result functions for each async method.
  - `FakeSettings` implements `IGuardSettings` with settable properties.
  - `RecordingNotifier` keeps a `List<string> Errors`.

```csharp
[Fact] public async Task Allows_move_at_zenith_and_flags_in_progress_only_during_move() {
    // State alt 89.5, tol 1 -> panelMove runs; inside delegate gate.PanelMoveInProgress == true; after -> false; returns delegate result
}
[Theory]
[InlineData(false, false, 89.5, "no telescope connected")]
[InlineData(true,  true,  89.5, "telescope is slewing")]
[InlineData(true,  false, 42.3, "telescope altitude 42.3°, zenith requires ≥ 89.0°")]
public async Task Refuses_with_reason_and_never_moves_panel(bool connected, bool slewing, double alt, string reasonFragment) {
    // await Assert.ThrowsAsync<GuardRefusedException>(...); panelMove never invoked; notifier.Errors single, contains "Flat panel open refused: " + reasonFragment
}
[Fact] public async Task Refuses_when_required_pier_side_not_matched_including_unknown() {   // Review Focus 5
    // RequiredPierSide.East, SideOfPier pierUnknown, alt 89.9 -> refused, message contains "East required"
}
[Fact] public async Task Refuses_when_telescope_guard_missing_even_at_zenith() { /* telescopeGuardMissing: () => true */ }
[Fact] public async Task Guard_disabled_passes_through_without_checks() { /* GuardEnabled false, disconnected scope -> panelMove invoked */ }
[Fact] public async Task Concurrent_open_and_close_never_overlap() {               // Review Focus 2
    // first panelMove awaits a TaskCompletionSource; start close concurrently; assert close delegate not entered until first completes
}
```

- [ ] **Step 2: Run the tests and confirm they fail.**
  Run: `dotnet test tests/NINA.Plugin.FlatPanelProtect.Tests --filter FullyQualifiedName~ZenithGateGuardTests`
  Expected: FAIL (compile errors: `ZenithGate` not defined).
- [ ] **Step 3: Implement** `IObservatory`, `IGuardNotifier`, `NinaGuardNotifier` and `ZenithGate` as specified.
- [ ] **Step 4: Run the tests and confirm they pass.** Same command; all pass.
- [ ] **Step 5: Commit.** `git commit -m "feat: zenith gate refuses cover moves away from zenith"`

---

### Task 4: ZenithGate auto-zenith flow

**Files:**
- Modify: `Guard/ZenithGate.cs`
- Test: `tests/.../ZenithGateAutoZenithTests.cs`

**Interfaces:**
- Consumes: Task 3 `IObservatory` and fakes.
- Produces: no new public members. `RunAsync` gains the auto-zenith branch.

Flow when guard is on, auto-zenith is on, and `CheckAtZenith` fails (spec §3). Every step runs inside the move lock.

1. **Roof and safety.** If `GetShutterState()` is non-null and not `ShutterOpen`, refuse with
   `Auto-zenith refused: roof shutter is {state}`. If `GetIsSafe() == false`, refuse with
   `Auto-zenith refused: safety monitor reports unsafe`. A connected-scope check comes first, using the existing
   message.
2. **Record** `ScopeState before = GetScopeState()` and `bool wasGuiding = IsGuiding`.
3. **Unpark** if `before.AtPark`: if `UnparkAsync` is false, refuse with `Auto-zenith refused: unpark failed`.
4. **Pick the target.**
   - Candidates come from `ZenithCandidates(LocalSiderealTimeHours(), before.SiteLatitudeDeg, required, tol)`.
   - Either → use the single candidate.
   - East/West → use the first candidate whose `DestinationSideOfPier` matches. If none matches, refuse with
     `Auto-zenith refused: no zenith target lands on the {East|West} side of pier`.
5. **Stop guiding** if `wasGuiding`: call `StopGuidingAsync`.
6. **Slew.** Re-check the roof and safety (step 1), then call `SlewToCoordinatesAsync(target)`. If it returns false,
   refuse with `Auto-zenith refused: slew to zenith failed`.
7. **Re-check** with `CheckAtZenith(GetScopeState())`. If it fails, refuse with
   `Auto-zenith refused: scope not at zenith after slew ({reason})`, where `{reason}` is the CheckAtZenith reason text
   after the colon.
8. **Stop tracking** with `SetTracking(false)`. If it returns false, call `notifier.Info` and continue.
9. **Move the panel** with `PanelMoveInProgress = true` → `bool result = await panelMove(token)`.
10. **Check the cover.** If `coverState()` is not `Open` (for an open) or `Closed` (for a close), call
    `notifier.Error("Flat panel {op} did not complete (cover state {state}); telescope left at zenith")` and return
    `result`. Do not move the scope.
11. **Return the scope.** Re-check the roof and safety; a failure here is reported as a return failure.
    - `before.AtPark` → `ParkAsync`.
    - else `before.Tracking && before.Position != null` → `SlewToCoordinatesAsync(before.Position)`.
    - else → `SlewToAltAzAsync(before.AltitudeDeg, before.AzimuthDeg)`.
12. **If the return fails**, call `notifier.Error("Flat panel {op} done, but returning the telescope failed: {park|slew back|roof closed|unsafe}")`.
    Otherwise, if `wasGuiding && !before.AtPark`, call `StartGuidingAsync`.
13. **Return** `result`.

On `OperationCanceledException`, rethrow without moving anything further. Never call `panelMove` after the token is
cancelled.

- [ ] **Step 1: Write the failing tests.** Use `FakeObservatory.Calls` to assert the exact order.

```csharp
[Fact] public async Task Tracking_scope_goes_to_zenith_moves_panel_and_returns_to_same_RA_Dec() {
    // before: Tracking, alt 40, Position (3h, 20°); after slew fake sets alt 89.8
    // Calls == ["slew:eq", "tracking:false", "slew:eq"]; second slew target equals before.Position
}
[Fact] public async Task Parked_scope_is_unparked_then_reparked() { /* Calls == ["unpark","slew:eq","tracking:false","park"] */ }
[Fact] public async Task Stationary_scope_returns_by_alt_az() { /* Tracking false, AtPark false -> last call "slew:altaz" with recorded alt/az */ }
[Fact] public async Task Closed_roof_refuses_before_any_motion() { /* Shutter ShutterClosed -> GuardRefusedException, Calls empty, message "roof shutter is ShutterClosed" */ }
[Fact] public async Task Unsafe_refuses_before_any_motion() { }
[Fact] public async Task Missing_dome_and_safety_monitor_are_not_checked() { /* Shutter null, IsSafe null -> proceeds */ }
[Fact] public async Task Failed_slew_refuses_and_never_moves_panel() { }                              // Review Focus 4
[Fact] public async Task Telescope_disconnect_after_slew_refuses_and_never_moves_panel() {           // Review Focus 4
    // slew returns true but next GetScopeState() is ScopeState.Disconnected -> refuse "scope not at zenith after slew (no telescope connected)"
}
[Fact] public async Task Partial_panel_move_leaves_scope_at_zenith() { /* coverState returns NeitherOpenNorClosed -> no return slew; Errors contains "telescope left at zenith" */ }
[Fact] public async Task Required_pier_side_picks_matching_candidate() { /* DestinationSideOfPier returns pierWest for RA>LST... assert chosen target */ }
[Fact] public async Task Required_pier_side_with_no_match_refuses() { /* DestinationSideOfPier always pierUnknown -> refuse; Calls empty */ } // Review Focus 5
[Fact] public async Task Guiding_is_stopped_and_restarted_unless_reparked() { }
[Fact] public async Task Cancellation_before_panel_move_never_moves_panel() { /* cancel token inside slew fake -> OperationCanceledException; panelMove not invoked */ }
[Fact] public async Task Already_at_zenith_moves_without_slewing() { /* Calls empty */ }
```

- [ ] **Step 2: Run the tests and confirm they fail.**
  Run: `dotnet test tests/NINA.Plugin.FlatPanelProtect.Tests --filter FullyQualifiedName~ZenithGateAutoZenithTests`
  Expected: FAIL (refusals are thrown where a slew was expected).
- [ ] **Step 3: Implement** the flow above in `ZenithGate`.
- [ ] **Step 4: Run all tests.** Run `dotnet test tests/NINA.Plugin.FlatPanelProtect.Tests`; all pass, including
  Task 3's.
- [ ] **Step 5: Commit.** `git commit -am "feat: auto-zenith slew, move and return in zenith gate"`

---

### Task 5: GuardedFlatDevice

**Files:**
- Create: `Devices/GuardedFlatDevice.cs`
- Test: `tests/.../GuardedFlatDeviceTests.cs`

**Interfaces:**
- Consumes: `ZenithGate.RunAsync`, `IGuardSettings`, `IGuardNotifier`.
- Produces:
  `public sealed class GuardedFlatDevice : IFlatDevice { public GuardedFlatDevice(IFlatDevice inner, ZenithGate gate, IGuardSettings settings, IGuardNotifier notifier); public IFlatDevice Inner { get; } }`
  in namespace `NINA.Plugin.FlatPanelProtect.Devices`. Task 9's template key depends on the full name
  `NINA.Plugin.FlatPanelProtect.Devices.GuardedFlatDevice`.

Behavior:
- Forward every `IFlatDevice` and `IDevice` member to `Inner`, including setters.
- Subscribe to `Inner.PropertyChanged` and re-raise it with `this` as the sender and the same property name.
- `Open(ct, delay)` → `gate.RunAsync(CoverMove.Open, t => Inner.Open(t, delay), () => Inner.CoverState, ct)`.
  `Close` is the same with `CoverMove.Close`.
- `Action`, `SendCommandString`, `SendCommandBool` and `SendCommandBlind` are blocked when
  `settings.GuardEnabled && !settings.AllowRawCommands`. Blocked means
  `notifier.Error("Raw driver command blocked by Flat Panel Protect: {name or command}")` and throw
  `GuardRefusedException`. Otherwise they forward.
- `SupportedActions` always forwards.

- [ ] **Step 1: Write the failing tests.** Use an NSubstitute `IFlatDevice` for the inner device and a real
  `ZenithGate` over `FakeObservatory`.

```csharp
[Fact] public async Task Open_away_from_zenith_never_reaches_inner() { /* alt 30 -> ThrowsAsync<GuardRefusedException>; inner.DidNotReceive().Open(...) */ }
[Fact] public async Task Open_at_zenith_reaches_inner_with_same_delay() { /* inner.Received(1).Open(Arg.Any<CancellationToken>(), 500) */ }
[Fact] public void Brightness_and_LightOn_forward_both_ways() { }
[Fact] public void PropertyChanged_is_relayed_with_wrapper_as_sender() { }
[Theory] [InlineData("Action")] [InlineData("SendCommandString")] [InlineData("SendCommandBool")] [InlineData("SendCommandBlind")]
public void Raw_commands_blocked_by_default(string member) { }
[Fact] public void Raw_commands_forward_when_allowed_or_guard_off() { }
```

- [ ] **Step 2: Run the tests and confirm they fail.**
  Run: `dotnet test ... --filter FullyQualifiedName~GuardedFlatDeviceTests`. Expected: FAIL (type not defined).
- [ ] **Step 3: Implement** `GuardedFlatDevice`.
- [ ] **Step 4: Run the tests and confirm they pass.** Same command; all pass.
- [ ] **Step 5: Commit.** `git commit -m "feat: guarded flat device wrapper"`

---

### Task 6: GuardedTelescope

**Files:**
- Create: `Devices/GuardedTelescope.cs`
- Test: `tests/.../GuardedTelescopeTests.cs`

**Interfaces:**
- Produces:
  `public sealed class GuardedTelescope : ITelescope { public GuardedTelescope(ITelescope inner, Func<bool> panelMoveInProgress, IGuardNotifier notifier); public ITelescope Inner { get; } }`
  Its full name is `NINA.Plugin.FlatPanelProtect.Devices.GuardedTelescope`.

Behavior:
- Forward every `ITelescope` and `IDevice` member, about 78 of them, and relay `PropertyChanged` as in Task 5.
- While `panelMoveInProgress()` is true, these members throw `GuardRefusedException` after
  `notifier.Error("Telescope {member} blocked: flat panel is moving")`:
  - `SlewToCoordinates` and `SlewToAltAz`;
  - `Park`, `Unpark` and `FindHome`;
  - `MeridianFlip`;
  - `MoveAxis` with a non-zero rate.
- Always allowed: `MoveAxis(axis, 0)`, `StopSlew`, `PulseGuide`, `Sync`, tracking setters and all reads.

- [ ] **Step 1: Write the failing tests.**

```csharp
[Theory] [MemberData(nameof(BlockedCalls))]     // SlewToCoordinates, SlewToAltAz, Park, Unpark, FindHome, MeridianFlip, MoveAxis(rate 1.0)
public async Task Motion_is_blocked_while_panel_moves(Func<ITelescope, Task> call) { /* inner received none */ }
[Theory] [MemberData(nameof(BlockedCalls))]
public async Task Motion_forwards_when_panel_idle(Func<ITelescope, Task> call) { }
[Fact] public void Stop_pulse_guide_and_zero_rate_move_axis_always_forward() { }
[Fact] public void Reads_forward_live_values() { /* Altitude, AtPark, SideOfPier from inner */ }
```

- [ ] **Step 2: Run the tests and confirm they fail.**
  Run: `dotnet test ... --filter FullyQualifiedName~GuardedTelescopeTests`. Expected: FAIL (type not defined).
- [ ] **Step 3: Implement** `GuardedTelescope`.
- [ ] **Step 4: Run the tests and confirm they pass.** Same command; all pass.
- [ ] **Step 5: Commit.** `git commit -m "feat: guarded telescope blocks motion during panel swing"`

---

### Task 7: MediatorObservatory

**Files:**
- Create: `Nina/MediatorObservatory.cs`
- Test: `tests/.../MediatorObservatoryTests.cs`

**Interfaces:**
- Consumes: `IObservatory` (Task 3), `GuardedTelescope.Inner` (Task 6).
- Produces:
  `public sealed class MediatorObservatory : IObservatory, IDisposable { public MediatorObservatory(ITelescopeMediator telescope, IDomeMediator dome, ISafetyMonitorMediator safety, IGuiderMediator guider); }`

Behavior:
- **`GetScopeState`** reads the **live device**: `telescope.GetDevice() as ITelescope`, unwrapped to
  `GuardedTelescope.Inner` when wrapped. It does not use `GetInfo()`.
  - If the device is null or `!Connected`, return `ScopeState.Disconnected`.
  - Otherwise map `Altitude`, `Azimuth`, `Slewing`, `AtPark`, `TrackingEnabled`, `SideOfPier`, `Coordinates`,
    `SiteLatitude` and `SiteLongitude`.
- **`GetShutterState`:** `dome.GetInfo()` → null unless `Connected`, else `ShutterStatus`.
- **`GetIsSafe`:** `safety.GetInfo()` → null unless `Connected`, else `IsSafe`.
- **`IsGuiding`:** a field set by the `guider.GuidingStarted` and `GuidingStopped` events. Unsubscribe in `Dispose`.
  `GuiderInfo` has no guiding flag.
- **`LocalSiderealTimeHours`:** `AstroUtil.GetLocalSiderealTimeNow(longitude)`.
- **Slews and park:**
  - `SlewToCoordinatesAsync` → `telescope.SlewToCoordinatesAsync`.
  - `SlewToAltAzAsync` → `telescope.SlewToTopocentricCoordinates(new TopocentricCoordinates(Angle.ByDegree(az),
    Angle.ByDegree(alt), Angle.ByDegree(lat), Angle.ByDegree(lon)), token)`.
  - `ParkAsync` / `UnparkAsync` → `ParkTelescope(null, token)` / `UnparkTelescope(null, token)`.
- **Tracking and pier side:** `SetTracking` → `telescope.SetTrackingEnabled`; `DestinationSideOfPier` →
  `telescope.DestinationSideOfPier`.
- **Guiding:** `StopGuidingAsync` → `guider.StopGuiding(token)`; `StartGuidingAsync` →
  `guider.StartGuiding(false, null, token)`.

- [ ] **Step 1: Write the failing tests.** Use NSubstitute mediators.

```csharp
[Fact] public void Scope_state_reads_live_device_not_cached_info() {                    // Review Focus 3
    // GetInfo() returns TelescopeInfo with Altitude 10; GetDevice() returns GuardedTelescope over substitute with Altitude 89.7 -> state.AltitudeDeg == 89.7
}
[Fact] public void Disconnected_or_missing_telescope_gives_Disconnected_state() { }
[Fact] public void Shutter_and_safety_are_null_when_devices_not_connected() { }
[Fact] public async Task Guiding_flag_follows_guider_events() { /* raise GuidingStarted -> true; GuidingStopped -> false */ }
```

- [ ] **Step 2: Run the tests and confirm they fail.**
  Run: `dotnet test ... --filter FullyQualifiedName~MediatorObservatoryTests`. Expected: FAIL (type not defined).
- [ ] **Step 3: Implement** `MediatorObservatory`.
- [ ] **Step 4: Run the tests and confirm they pass.** Same command; all pass.
- [ ] **Step 5: Commit.** `git commit -m "feat: observatory adapter over NINA mediators with live telescope reads"`

---

### Task 8: DeviceSwapper and GuardInstaller

**Files:**
- Create: `Nina/DeviceSwapper.cs`, `Nina/GuardInstaller.cs`
- Test: `tests/.../DeviceSwapperTests.cs`, `tests/.../GuardInstallerTests.cs`

**Interfaces:**
- Produces:

```csharp
public enum GuardInstallState { NotConnected, Installed, Failed }
internal static class DeviceSwapper {
    // Reads public instance property `propertyName` of type T on viewModel; if null -> false, error "no device";
    // if isWrapped(current) -> true (no-op); else sets wrap(current) via GetSetMethod(nonPublic: true). Any missing member/exception -> false with error text.
    public static bool TrySwap<T>(object viewModel, string propertyName, Func<T, T> wrap, Func<T, bool> isWrapped, out string? error) where T : class;
    // Walks base types of mediator for NonPublic instance field "handler"; returns its value or null.
    public static object? FindRegisteredHandler(object mediator);
}
public sealed class GuardInstaller : INotifyPropertyChanged, IDisposable {
    public GuardInstaller(IFlatDeviceMediator flat, ITelescopeMediator telescope,
                          Func<IFlatDevice, IFlatDevice> wrapFlat, Func<ITelescope, ITelescope> wrapTelescope, IGuardNotifier notifier);
    public GuardInstallState PanelState { get; }
    public GuardInstallState TelescopeState { get; }
    public bool TelescopeGuardMissing { get; }   // TelescopeState == Failed
    public void InstallOnAlreadyConnected();     // called once by the plugin after construction
}
```

`GuardInstaller` behavior:
- Subscribe to `flat.Connected/Disconnected` and `telescope.Connected/Disconnected`.
- **Panel connects:** `TrySwap<IFlatDevice>(sender, "FlatDevice", wrapFlat, d => d is GuardedFlatDevice, …)`.
- **Telescope connects:** the same with `"Telescope"` and `GuardedTelescope`.
- **Swap result:** success → `Installed`. Failure → `Failed` plus
  `notifier.Error("Flat Panel Protect: guard NOT active on the {flat panel|telescope}: {error}")`.
- **Disconnect** → `NotConnected`.
- **`InstallOnAlreadyConnected`:** for each mediator whose `GetInfo().Connected` is true, swap on
  `FindRegisteredHandler(mediator)`.
- Raise `PropertyChanged` for the state properties. Unsubscribe in `Dispose`.

- [ ] **Step 1: Write the failing tests.**
  - The swap tests use a private test class `FakeVm { public IFlatDevice? FlatDevice { get; private set; } }`.
  - The handler test uses a real `new NINA.WPF.Base.Mediator.FlatDeviceMediator()` with an NSubstitute
    `IFlatDeviceVM` passed to `RegisterHandler`.

```csharp
[Fact] public void TrySwap_replaces_private_setter_property_with_wrapper() { }
[Fact] public void TrySwap_is_noop_when_already_wrapped() { /* wrap delegate not called */ }
[Fact] public void TrySwap_fails_with_message_when_property_missing() { /* object without property -> false, error non-empty */ }
[Fact] public void FindRegisteredHandler_returns_registered_vm() { }
[Fact] public async Task Connected_event_installs_and_sets_state() { /* raise flat.Connected with FakeVm sender -> PanelState Installed */ }
[Fact] public async Task Failed_install_sets_Failed_and_notifies() { /* sender without property -> Failed; notifier Errors contains "guard NOT active on the flat panel" */ }
[Fact] public async Task Telescope_failure_sets_TelescopeGuardMissing() { }
[Fact] public async Task Disconnect_resets_state() { }
```

- [ ] **Step 2: Run the tests and confirm they fail.**
  Run: `dotnet test ... --filter "FullyQualifiedName~DeviceSwapperTests|FullyQualifiedName~GuardInstallerTests"`.
  Expected: FAIL (types not defined).
- [ ] **Step 3: Implement** `DeviceSwapper` and `GuardInstaller`.
- [ ] **Step 4: Run the tests and confirm they pass.** Same command; all pass.
- [ ] **Step 5: Commit.** `git commit -m "feat: install device wrappers on connect with loud failure"`

---

### Task 9: Plugin manifest, settings, options page and device templates

**Files:**
- Create: `Guard/GuardSettings.cs`, `FlatPanelProtectPlugin.cs`, `Options.xaml`, `Options.xaml.cs`,
  `DeviceTemplates.xaml`, `DeviceTemplates.xaml.cs`
- Test: `tests/.../GuardSettingsTests.cs`, `tests/.../DeviceTemplatesTests.cs`

**Interfaces:**
- Consumes: everything above.
- Produces:
  - `public sealed class GuardSettings : IGuardSettings, INotifyPropertyChanged`
    - `public GuardSettings(IPluginOptionsAccessor accessor)`.
    - Get and set properties for all five settings. They persist under the keys in Global Constraints;
      `RequiredPierSide` uses `GetValueEnum`/`SetValueEnum`. The tolerance setter stores
      `ZenithMath.ClampTolerance(value)`.
    - `bool AutoZenithEditable => GuardEnabled`, with `PropertyChanged` raised when `GuardEnabled` changes.
  - `[Export(typeof(IPluginManifest))] public sealed class FlatPanelProtectPlugin : PluginBase`
    - `[ImportingConstructor]` takes `IProfileService`, `IFlatDeviceMediator`, `ITelescopeMediator`, `IDomeMediator`,
      `ISafetyMonitorMediator` and `IGuiderMediator`.
    - It builds `GuardSettings` → `MediatorObservatory` → `ZenithGate` → `GuardInstaller`, wiring
      `telescopeGuardMissing` to `() => installer.TelescopeGuardMissing`. Then it calls
      `installer.InstallOnAlreadyConnected()`.
    - The wrap delegates passed to `GuardInstaller` are:
      - `d => new GuardedFlatDevice(d, gate, settings, notifier)`;
      - `t => new GuardedTelescope(t, () => gate.PanelMoveInProgress, notifier)`.
    - The notifier is a single `NinaGuardNotifier`.
    - It exposes `Settings` and `Installer` for binding.
    - `Teardown` disposes the installer and the observatory.

**UI:**
- **`Options.xaml`:** a `ResourceDictionary` exported like `../canon_nina/Options.xaml.cs`, with a DataTemplate keyed
  `Flat Panel Protect_Options` that binds to:
  - `Settings.GuardEnabled` (checkbox);
  - `Settings.ZenithToleranceDegrees` (numeric text box);
  - `Settings.AutoZenithEnabled` (checkbox, `IsEnabled="{Binding Settings.AutoZenithEditable}"`);
  - `Settings.RequiredPierSide` (ComboBox over Either/East/West);
  - `Settings.AllowRawCommands` (checkbox);
  - read-only `Installer.PanelState` and `Installer.TelescopeState`. Show `Failed` in red, using
    `NotificationErrorBrush` or `Red`.

  Each control gets a one-sentence tooltip paraphrasing the spec's settings table.
- **`DeviceTemplates.xaml`:** an exported `ResourceDictionary` with two DataTemplates.
  - Keys: `NINA.Plugin.FlatPanelProtect.Devices.GuardedFlatDevice_FlatDeviceSettings` and
    `NINA.Plugin.FlatPanelProtect.Devices.GuardedTelescope_TelescopeSettings`.
  - Each contains
    `<ContentControl Content="{Binding Inner}" ContentTemplateSelector="{StaticResource …}"/>`, using NINA's own
    `NINA.WPF.Base.Utility.GenericTemplateSelector` with `Postfix` `_FlatDeviceSettings` / `_TelescopeSettings`, and
    `Default` and `FailedToLoadTemplate` set to an empty `<Grid/>` template.

- [ ] **Step 1: Write the failing tests.**

```csharp
[Fact] public void Defaults_match_spec() { /* substitute IPluginOptionsAccessor returning passed defaults -> true, 1.0, false, Either, false */ }
[Theory] [InlineData(0.0, 0.1)] [InlineData(12.0, 10.0)]
public void Tolerance_is_clamped_on_save(double input, double stored) { /* accessor.Received().SetValueDouble("ZenithToleranceDegrees", stored) */ }
[Fact] public void AutoZenithEditable_follows_GuardEnabled_and_raises_PropertyChanged() { }
[Fact] public void Device_template_keys_match_wrapper_full_names() {
    var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "DeviceTemplates.xaml"));
    Assert.Contains($"x:Key=\"{typeof(GuardedFlatDevice).FullName}_FlatDeviceSettings\"", xaml);
    Assert.Contains($"x:Key=\"{typeof(GuardedTelescope).FullName}_TelescopeSettings\"", xaml);
}
```

  `RepoRoot()` walks up from `AppContext.BaseDirectory` until it finds `NINA.Plugin.FlatPanelProtect.csproj`.
- [ ] **Step 2: Run the tests and confirm they fail.**
  Run: `dotnet test ... --filter "FullyQualifiedName~GuardSettingsTests|FullyQualifiedName~DeviceTemplatesTests"`.
  Expected: FAIL.
- [ ] **Step 3: Implement** `GuardSettings`, the plugin class, `Options.xaml` and `DeviceTemplates.xaml`.
- [ ] **Step 4: Run the full suite and a Release build.**
  Run: `dotnet test tests/NINA.Plugin.FlatPanelProtect.Tests && dotnet build NINA.Plugin.FlatPanelProtect.csproj -c Release`.
  Expected: all tests pass; the build has 0 errors.
- [ ] **Step 5: Commit.** `git commit -m "feat: plugin manifest, settings page and device settings pass-through"`

---

### Task 10: Packaging, docs and manual verification

**Files:**
- Create: `build.ps1`, `build.bat` (mirror `../canon_nina`; output `flatpanelprotect.zip` containing
  `FlatPanelProtect\NINA.Plugin.FlatPanelProtect.dll`), `README.md`, `CHANGELOG.md` (`## 1.0.0`),
  `docs/manual-test-checklist.md`

**Interfaces:**
- Consumes: the built plugin.

- [ ] **Step 1: Write the build scripts.** Run `.\build.ps1`. Expected: it prints the zip path, size and SHA256, and
  the zip contains `FlatPanelProtect/NINA.Plugin.FlatPanelProtect.dll`.
- [ ] **Step 2: Write the README.**
  - What the plugin does; the settings table from the spec.
  - Known limits:
    - software outside NINA is not guarded;
    - slews are blocked only during the swing;
    - guiding started outside NINA is not detected.
  - Install steps as in canon_nina.
- [ ] **Step 3: Write `docs/manual-test-checklist.md`.** Use NINA's telescope simulator and the ASCOM CoverCalibrator
  simulator.
  - For each route, with auto-zenith off and then on, starting parked, tracking and stationary:
    - Equipment tab Open/Close buttons;
    - sequencer Open Cover / Close Cover;
    - Auto Exposure Flat;
    - Trained Flat;
    - Flat Wizard.
  - Also:
    - a manual slew during the swing is blocked;
    - Required pier side West on a simulated German equatorial mount;
    - the simulated dome shutter closed blocks auto-zenith;
    - a raw `Action` sent from the Advanced API is blocked;
    - the options page shows Installed and NotConnected states.
- [ ] **Step 4: Run the checklist in NINA.**
  Run: `dotnet build NINA.Plugin.FlatPanelProtect.csproj -c Release -p:DeployToNina=true`, restart NINA, and work
  through the checklist. Expected: every item behaves as written. Record any failure as a bug before release.
- [ ] **Step 5: Commit.** `git add -A && git commit -m "chore: packaging, README, changelog and manual test checklist"`
