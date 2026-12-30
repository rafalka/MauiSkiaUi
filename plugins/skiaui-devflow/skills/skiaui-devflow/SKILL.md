---
name: skiaui-devflow
description: Adds SkiaUi support to .NET MAUI DevFlow in an app that uses SkiaUi (SkiaUi.Maui, SkUi* controls), so DevFlow and AI agents can find, tap and hit-test drawn controls, which have no platform views and are invisible or untappable through DevFlow's own tree. Adds the SkiaUi.Maui.DevFlow package (the dev.skiaui agent extension), registers it with AddMauiDevFlowAgent, builds and checks it with the maui devflow CLI. Also explains how to drive drawn UI with it (tree, tap, tapAt, hit) and how to read a tap's result. Use when asked to make a SkiaUi app controllable by DevFlow, when DevFlow cannot see or tap SkUi* controls, or when automating or debugging a SkiaUi app with DevFlow.
argument-hint: "[app project path]"
---

# Drive SkiaUi's drawn controls with DevFlow

SkiaUi draws a whole page (or a part of it) on one surface: `SkUi*` views and Core nodes have no platform views. DevFlow's own tree therefore reports them with parent-relative frames, has no bounds for Core nodes, and its tap reaches only the surface. The `dev.skiaui` extension (package `SkiaUi.Maui.DevFlow`) fixes that through `SkUiDiagnostics`: a tree of drawn elements with window bounds, taps delivered through the surface like a real touch, and hit-testing.

The extension is in the NuGet package `SkiaUi.Maui.DevFlow`, whose version is the version of the DevFlow agent it is built against. Up to SkiaUi 1.22 it was a file the app copied (`SkiaUiDevFlowExtension.cs`).

## Rules

1. **Debug only.** DevFlow opens a network port into the app. The agent package reference, the compile symbol and the registration stay limited to Debug (or whatever configuration the app already uses for DevFlow), never Release.
2. **Match the versions.** The package's version is the app's `Microsoft.Maui.DevFlow.Agent` version or, when there is no package for that one, the newest package below it. Never one above it. List them with `curl -s https://api.nuget.org/v3-flatcontainer/skiaui.maui.devflow/index.json`.
3. **Needs SkiaUi.Maui 1.11 or later.** On an older SkiaUi, upgrade it; don't rewrite the tools.

## Add it to the app

1. **Find the app project and check its references.** It references `SkiaUi.Maui` (or a project reference to `MauiSkiaUi`) and, for DevFlow, `Microsoft.Maui.DevFlow.Agent` with `builder.AddMauiDevFlowAgent(...)` in `MauiProgram.cs`. If DevFlow isn't set up yet, set it up first (`maui devflow init`, or DevFlow's onboarding skill), then come back. If every package is above the app's agent, upgrade the agent (ask first).
2. **Remove an old copy.** If the app has `SkiaUiDevFlowExtension.cs`, delete the file, its `using` and the `SkiaUiDevFlowExtension.Register` call. If the app changed the file (more than its namespace and `#if`), show the changes and ask first. With both, `dev.skiaui` is registered twice.
3. **Reference the package** in the same conditional group as the agent:
   ```xml
   <ItemGroup Condition="'$(Configuration)' == 'Debug'">
     <PackageReference Include="Microsoft.Maui.DevFlow.Agent" Version="<agent version>" />
     <PackageReference Include="SkiaUi.Maui.DevFlow" Version="<matching version>" />
   </ItemGroup>
   ```
   With central package management the versions go into `Directory.Packages.props`.
4. **Register the tools** where the agent is added, inside the app's own `#if` for DevFlow, with `using MauiSkiaUi.DevFlow;`:
   ```csharp
   builder.AddMauiDevFlowAgent(options => options.AddSkiaUi());
   ```
   If the app already passes an options callback, call `options.AddSkiaUi()` in it.
5. **Build** the app for one platform in Debug, e.g. `dotnet build <app>.csproj -f net10.0-android`, and once in Release, which must not contain DevFlow.
6. **Check it on a running app** (DevFlow's usual launch and connect flow), on a page with drawn controls:
   ```bash
   maui devflow extensions call dev.skiaui tree
   maui devflow extensions call dev.skiaui tap '{"automationId":"<an id from tree>"}'
   ```
   The tree lists `SkUi*` / `SkUiCore*` types with window bounds, and the tap response has `"taken": true` for a button or toggle.

## Tools

| Tool | Parameters | Returns |
| --- | --- | --- |
| `tree` | none | Drawn elements of the page on screen (top modal page, else the Shell's or navigation page's current page): `type`, `automationId`, `text`, `bounds` (window DIPs), `parent` |
| `tap` | `automationId`, `text`, `type` (all optional filters, combined), `index` (nth match, default 0), `force` | Taps the match's center; returns `tapped`, `hit`, `coveredBy` and the tap result below. 404 when nothing matches, 422 when the element is clipped or detached |
| `tapAt` | `x`, `y` (window DIPs), `force` | The same at a point (for elements without an id or text) |
| `hit` | `x`, `y` (window DIPs) | The deepest drawn element at the point |
| `drag` | Start at a match's center (`automationId`, `text`, `type`, `index`) or `x`, `y`; `dx`, `dy` (DIPs), `durationMs` (300), `steps` (12) | Drags as a finger does, in real time (a short fast one flings): scrolls drawn lists, which DevFlow's `ui scroll` / `ui gesture` cannot |

## Reading a tap's result

A tap is pressed through the surface, as a real touch. It is **released only when a drawn tap recognizer would take it** (a button, a toggle, a tap gesture, a slider or stepper tap, a text field; also one around a scroller, a pan or a swipe view, which give up a release that did not move). Otherwise it's cancelled, so a missed tap leaves no fling, no pressed state and no action.

- `taken: true`: a drawn tap recognizer took the tap and its action ran (`Clicked`, the command, the toggle). `winner` / `winnerOwner` name the recognizer and its element.
- `taken: false`: nothing drawn completes a tap there, e.g. a label inside a scroller, a disabled control, or plain text. `winner` is whatever led the press (a scroller's pan) or null. Look for the real target in `tree` (the row or button around the text) and tap that instead.
- `passedToNative: true`: a real touch would be left to native views around the surface: a MAUI `TapGestureRecognizer` on the surface's parent, or a native view hosted on the surface (`SkUiMauiContentView`, which is not pressed). On iOS and Mac Catalyst that is when no drawn tap is pending and no drawn gesture claimed the touch; on Android and Windows, only when the surface did not take the press at all (a scroller around a label or a disabled control take it without a tap). Drive those with DevFlow's own tools (`ui tap`), not this extension.
- `coveredBy` set: another element would have taken the press (drawn over the target, or the target is scrolled out of its scroller's viewport), so it was cancelled, also with `force`. Scroll the target into view (or pick the other element) and tap again.
- `force: true` releases the press even when it isn't a tap (e.g. to check that a disabled control ignores taps). Don't use it to make a failed tap look successful.

Report a tap to the user as done only when `taken` is true.

## Making apps easy to drive

- Give drawn controls an `AutomationId` (`SkUi*`: the property; Core nodes: `SetAutomationId`), so `tap` can match them without coordinates.
- `text` matches a control's `Text` property exactly. Combine it with `type` when several elements share a text.
- Elements on pages under the visible one aren't listed. Navigate first, then call `tree` again.
