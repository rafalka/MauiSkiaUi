# Driving SkiaUi apps with DevFlow

[.NET MAUI DevFlow](https://github.com/dotnet/maui-labs) lets tools and AI agents inspect and drive a running MAUI app through an in-app agent. SkiaUi draws a page, or part of it, on one surface, and its drawn elements (`SkUi*` views and Core nodes) have no platform views. So DevFlow's own tree and taps don't work for them:

- **`SkUi*` views:** DevFlow lists them, but with frames relative to their parent, not to the window.
- **Core nodes:** listed (they are visual tree elements), but with no bounds or text.
- **Taps:** `ui tap` fails for both, since neither has a platform view to tap.

SkiaUi provides a DevFlow agent extension, `dev.skiaui`, built on [`SkUiDiagnostics`](controls/SkUiCore.md). It gives a tree of drawn elements with window bounds, taps delivered through the surface like a real touch, and hit-testing. It comes in the package [SkiaUi.Maui.DevFlow](https://www.nuget.org/packages/SkiaUi.Maui.DevFlow/).

For AI coding agents, the **[skiaui-devflow skill](../plugins/skiaui-devflow/README.md)** does the setup below and knows how to read the tools' results (Claude Code: `/plugin marketplace add rafalka/MauiSkiaUi`, then `/plugin install skiaui-devflow@skiaui`).

## Setup

Requires SkiaUi.Maui 1.11 or later, and DevFlow already set up in the app (`Microsoft.Maui.DevFlow.Agent` referenced and `builder.AddMauiDevFlowAgent()` called, e.g. by `maui devflow init`).

1. Reference the package next to the agent, with the agent's version ([Versions](#versions)), in the configuration that references the agent (Debug; DevFlow opens a port into the app, so never Release):
   ```xml
   <ItemGroup Condition="'$(Configuration)' == 'Debug'">
     <PackageReference Include="Microsoft.Maui.DevFlow.Agent" Version="0.1.0-preview.17.26612.1" />
     <PackageReference Include="SkiaUi.Maui.DevFlow" Version="0.1.0-preview.17.26612.1" />
   </ItemGroup>
   ```
2. Add the tools where the agent is added, in `MauiProgram.cs`, with `using MauiSkiaUi.DevFlow;`, under the condition the app has around its DevFlow code:
   ```csharp
   #if DEBUG
   builder.AddMauiDevFlowAgent(options => options.AddSkiaUi());
   #endif
   ```
   With an options callback of your own, call `options.AddSkiaUi()` in it.
3. Run the app in Debug and check it on a page with drawn controls: `maui devflow extensions call dev.skiaui tree`.

**An app with the copied file** (`SkiaUiDevFlowExtension.cs`, the setup up to SkiaUi 1.22): delete the file and its `SkiaUiDevFlowExtension.Register` call, then follow the steps above. With both, `dev.skiaui` is registered twice. The tools are the same.

### Versions

The package has the version of the DevFlow agent it is built against, and is released apart from SkiaUi. A number after it (`….26612.1.1`) is a later release for the same agent. Not every agent gets a package: with a newer agent, use the newest package that is not above it. That works until DevFlow, a preview, changes the API the tools use; a weekly check of the newest agent tells us when it does. Don't use a package above the app's agent: it brings a newer `Microsoft.Maui.DevFlow.Agent.Core` than the agent was built with.

## Tools

```bash
maui devflow extensions call dev.skiaui tree                                    # drawn elements: type, automationId, text, window bounds
maui devflow extensions call dev.skiaui tap '{"automationId":"AddObservation"}' # tap a drawn element at its center
maui devflow extensions call dev.skiaui tap '{"type":"SkUiCoreLabel","text":"Cell 1"}'
maui devflow extensions call dev.skiaui tapAt '{"x":201,"y":709}'               # tap the drawn content at a window point
maui devflow extensions call dev.skiaui hit '{"x":201,"y":709}'                 # deepest drawn element at a window point
maui devflow extensions call dev.skiaui drag '{"type":"SkUiCollectionView","dy":-200,"durationMs":800}'  # scroll a drawn list as a finger does
```

| Tool | Parameters | Returns |
| --- | --- | --- |
| `tree` | none | Drawn elements of the page on screen: `type`, `automationId`, `text`, `bounds` (window DIPs), `parent` |
| `tap` | `automationId`, `text` (exact `Text`), `type` (class name): filters, combined; `index` (the nth match, default 0); `force` | The matched element (`tapped`), the element actually hit (`hit`; it differs when something covers the center) and the tap result |
| `tapAt` | `x`, `y` (window DIPs); `force` | `hit` and the tap result |
| `hit` | `x`, `y` (window DIPs) | The deepest drawn element at the point |
| `drag` | Start: `automationId` / `text` / `type` / `index` (the match's center) or `x`, `y` (window DIPs); `dx`, `dy` (DIPs); `durationMs` (default 300); `steps` (default 12) | The element pressed, whether the surface handled the press, and the drag (always released; cancelled if it fails on the way). Moves are sent in real time, so a short fast drag flings; DevFlow's own `ui scroll` and `ui gesture` do not move drawn scrollers |

- **Coordinates:** window DIPs, the same as native elements in DevFlow's `ui tree`.
- **Scope:** every tool looks only at the page on screen (the top modal page, else the Shell's or navigation page's current page). Pages lower in the navigation stack, or in other Shell sections, keep their surfaces but are ignored.
- **Errors:** **404** when nothing matches. **422** when the element is clipped away or detached ("not on screen"). **409** always means DevFlow's mutation lease.
- **Covered elements:** a press that another element would take (drawn over the target, or at its center while the target is scrolled out of its scroller's viewport) is cancelled, even with `force`, and `coveredBy` names that element: scroll the target into view or tap the other element on purpose. Passive content drawn over the target (a label laid over a tappable border, an input-transparent overlay) lets the tap through, as for a finger.
- **Lease:** taps are mutations, so they wait for DevFlow's mutation lease. A lease taken by an earlier CLI call (e.g. `ui navigate`) expires after about 10 s.

## Tap results

A tap is a press delivered through the surface root (hit-testing, the gesture arena, press states, `Clicked` and commands), the same as a finger. The press is **released only when a drawn tap recognizer would take it**: a button, a toggle, a tap gesture, a slider or stepper tap, a text field, also one around a scroller, a pan or a swipe view (they give up a release that did not move). Otherwise it's cancelled, so a missed tap leaves no fling, no pressed state and no action. The result comes from `SkUiDiagnostics.SimulateTap(element, releaseOnlyIfTap)` / `SimulateTapAt` (`SkUiSimulatedTap`):

| Field | Meaning |
| --- | --- |
| `taken` | A drawn tap recognizer took the tap, and its action ran. Report an automated tap as done only when this is `true` |
| `winner`, `winnerOwner` | The recognizer that won the press (also when its action ended the press, e.g. it opened a popup or disabled its control; when it was cancelled, the one leading it: a scroller around a label) and its element; `null` when nothing drawn took part (a disabled control, plain text, a native view) |
| `released` | The press was released (`false`: cancelled) |
| `coveredBy` | `tap` only: the element that would have taken the press instead of the target (it was cancelled); `null` otherwise |
| `passedToNative` | On a device, a real touch would be left to native views around the surface: a MAUI `TapGestureRecognizer` on the surface's parent, or a native view hosted on the surface (`SkUiMauiContentView`, which is not pressed). On iOS and Mac Catalyst that is when no drawn tap is pending and no drawn gesture claimed the touch; on Android and Windows, only when the surface did not take the press at all (a scroller around a label or a disabled control take it without a tap). Use DevFlow's own tools (`ui tap`) for those |

`force: true` releases the press even when it isn't a tap, e.g. to check that a disabled control ignores taps.

## Making an app easy to drive

- Give drawn controls an `AutomationId` (`SkUi*` views: the property; Core nodes: `SetAutomationId`), so taps can find them without text or coordinates.
- When a tap reports `taken: false` on some text, the tappable element is usually around it (a row, a button). Find it in `tree` and tap that instead.
- UI-test frameworks that read the accessibility tree (Appium, Maestro) find drawn elements without this extension: see [Migration.md](Migration.md) (UI tests) and [Accessibility.md](design/Accessibility.md).

## In this repository

The demo (`MauiSkiaUiDemo`) and samples (`samples/MauiSkiaUiSamples`) apps reference the agent and the project of SkiaUi.Maui.DevFlow (`MauiSkiaUi.DevFlow`) in Debug, with the agent version pinned once as `MauiDevFlowAgentVersion` in `Directory.Build.props`; it is the package's version too ([Releasing.md](Releasing.md#skiauimauidevflow)). The benchmark and device-test apps don't reference it (they build Release by default): an agent would skew the timings and hold references the leak checks look for.

- **Ports:** the demo's agent listens on 9223 (DevFlow's default) and the samples app's on 9224 (`samples/MauiSkiaUiSamples/.mauidevflow`), so both run on one Mac (iOS simulators share the host's ports).
- **Android:** forward a free host port to the app's port and pass it to the CLI, e.g. `adb -s <serial> reverse tcp:19223 tcp:19223` (the broker), `adb -s <serial> forward tcp:9333 tcp:9223` (`tcp:9224` for the samples app), then `maui devflow --agent-host localhost --agent-port 9333 …`. A host port already used by another agent (a demo on an iOS simulator) answers for that app instead.
- **Drawn controls:** use `maui devflow extensions call dev.skiaui tree` / `tap`, not `ui tap`. DevFlow's `ui query` and `ui property` / `set-property` still work for `SkUi*` views by `AutomationId` (the demo's component pages name the preview `SkiaPreview` and each editor `Edit<Property>`).
- **One change per CLI run:** a command that changes the app takes a short lease for that CLI process, and the next process is refused ("Another DevFlow session is driving this app") for a few seconds. Send several `MAUI …` commands through one `maui devflow batch` (commands without the `ui` prefix), or wait.
- **Windows:** `maui devflow ui screenshot` leaves hardware-accelerated drawn surfaces ("HW on" on the demo's pages, a swap chain) blank: capture the window from the screen instead (`Graphics.CopyFromScreen` after bringing it to the front). The lease above lasts about 10 seconds there. Start the broker before the app (`maui devflow broker start`): an app started while none runs never registers with one started later, so `maui devflow wait` and `agent status` hang, while commands that reach the agent's own port still work (agent and CLI 0.1.0-preview.16, 2 December 2026). The demo's preview pane has a fixed height: drag `PreviewSplitter` (`dev.skiaui drag`) to see content below it.
