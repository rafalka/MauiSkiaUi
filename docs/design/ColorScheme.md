# Color scheme (default palette)

The default palette of SkiaUi's controls (FR-19 in [Requirements.md](Requirements.md#functional-requirements)). Shapes and sizes are the look's: [ControlLook.md](ControlLook.md).

This is **not**:

- **Control look** ([ControlLook.md](ControlLook.md) / FR-18) — shapes, painters, default widths/heights
- **MAUI styles** (FR-12) — per-control `Style` / `VisualState` / resource setters on bindable properties
- MAUI `AppTheme` / `AppThemeBinding` as the SkiaUi API (apps may still sync a scheme from system light/dark if they want)

## Naming

| Term | Means |
| --- | --- |
| **Color scheme** (`SkUiColorScheme`) | Shared **default palette** for Core and MAUI-compatible SkiaUi controls (accent, backgrounds, muted/track/disabled, default text, …) |
| **Control look** | Geometry / drawing / default sizes |
| **MAUI styles** | Explicit property values on individual controls via `Style` / VSM |

Prefer **“color scheme”** or **“palette”** in public API and docs. Avoid calling schemes “themes” so they are not confused with MAUI theming or control look.

## Goal

One **extensible scheme object** supplies the default colors that both `SkUi*` and `SkUiCore*` use when a control property is not explicitly set. Apps can:

1. **Replace the entire scheme** — e.g. light pack, dark pack, brand pack.
2. **Change particular colors** — e.g. only `Accent`, or only `DefaultBackground` — via property setters on the scheme instance or subclass overrides.

`SkUiColors` reads tokens from the active scheme at paint time.

## API

```csharp
public class SkUiColorScheme
{
    public virtual Color Accent { get; set; }
    public virtual Color DefaultBackground { get; set; }
    public virtual Color DefaultForeground { get; set; }  // default text / icons
    public virtual Color Muted { get; set; }
    public virtual Color TrackOff { get; set; }
    public virtual Color Disabled { get; set; }
    public virtual Color Error { get; set; }  // invalid input: text fields' HasError chrome and message (D10)
    // Control tokens: until set, each follows the scheme's fallback (another token or a fixed color)
    public virtual Color ButtonBackground { get; set; }   // Accent; iOS / Mac: transparent; Windows: Fluent's control fill
    public virtual Color ButtonForeground { get; set; }   // white; iOS / Mac: Accent; Windows: DefaultForeground
    public virtual Color ButtonBorder { get; set; }       // transparent; Windows: Fluent's control stroke
    public virtual Color ActivityIndicator { get; set; }  // Muted (iOS's gray spinner); Android, Windows: Accent
    public virtual Color BadgeBackground { get; set; }    // Error (1.19: SkUiBadge, SkUiCoreBadge)
    public virtual Color BadgeForeground { get; set; }    // white, or black on a pale BadgeBackground (dark Material schemes)
    // … additional tokens as controls need them
}

// Built-in packs
public sealed class LightSkUiColorScheme : SkUiColorScheme { … }  // today’s SkUiColors values
public sealed class DarkSkUiColorScheme : SkUiColorScheme { … }

// App-wide current scheme.
SkUiColorScheme.Current = new DarkSkUiColorScheme();

// Partial change without a new pack:
SkUiColorScheme.Current.Accent = Color.FromArgb("#FF5722");

// Or subclass / copy:
var scheme = new LightSkUiColorScheme { Accent = Colors.Purple };
```

Controls resolve defaults from the **active** scheme when they draw:

```csharp
private Color? _onColor; // null until the app sets it

protected override void OnPaintContent(SKCanvas canvas) =>
    DrawSwitch(canvas, _onColor ?? SkUiColors.Accent, …); // SkUiColors reads SkUiColorScheme.Current
```

## Resolution

**For a given control color** (e.g. `SkUiButton.FillColor`):

1. A value **set** by the app (CLR setter, fluent `Set*`, XAML attribute, MAUI `Style` / visual state) wins.
2. Else the `ColorScheme` of the view or node, or of its nearest drawn ancestor that sets one ([per-tree schemes](#per-tree-schemes)).
3. Else the active scheme, `SkUiColorScheme.Current` (`LightSkUiColorScheme.Instance` by default).

Scheme defaults are resolved when painting, on both layers: a color property whose default is a scheme token stores "not set" (`null`) until the app sets it, and the control reads the token from `Current` each time it draws (`?? SkUiColors.Accent`). Getters keep their non-null types and return the current scheme's color while the property is not set; `GetValue` on an unset SkUi\* color returns `null`. Setting a color property to `null` (CLR setter, XAML `{x:Null}`, a binding) brings back the default; the fluent `SetX` setters still throw on `null`. Where platforms differ the default comes from the look (`SkUiLook.DefaultSliderThumbColor`: white on iOS and the Mac). Replacing `Current` raises `CurrentChanged`, and a token changed in place on the current scheme (`SkUiColorScheme.Current.Accent = …`) raises its instance `Changed`; on both, live surfaces re-measure and redraw their drawn trees, so trees made before a dark-mode switch follow it and keep the colors the app set. Links in HTML take the accent unless their markup colors them.

## Per-tree schemes

`SkUiView.ColorScheme` (bindable, so it works in XAML, styles and bindings) and `SkUiCoreNode.ColorScheme` / `SetColorScheme` give a view or node and its drawn descendants their own scheme: a light card in a dark page, a brand-colored panel, a preview of another scheme. The nearest view or node that sets one wins; `null` (the default) uses the ancestors' or the app's.

```xml
<sk:SkUiBorder ColorScheme="{x:Static sk:LightSkUiColorScheme.Instance}" BackgroundColor="White">
    <sk:SkUiButton Text="Light, in a dark page" />
</sk:SkUiBorder>
```

```csharp
card.SetColorScheme(new LightSkUiColorScheme { Accent = Colors.Purple }); // Core
```

- **Scoped as looks are** ([ControlLook.md](ControlLook.md#resolution)): while a node measures, records and builds its render properties (drawables, shadow outlines), `SkUiColorScheme.Current` returns its tree's scheme on that thread (`SkUiLookScope`), so stock controls, painters and custom drawing that read `SkUiColors` or `SkUiColorScheme.Current` take the subtree's colors. The node caches the resolved scheme with its look (`SkUiTreeLookCache`); until a node sets a look or a scheme, entering a scope costs two flag checks and two thread-static reads.
- **Changes:** setting, replacing or clearing a tree's scheme, and moving a node under a parent with another scheme, re-record the subtree. A token changed in place on a scheme a view or node uses (`card.ColorScheme.Accent = …`) redraws live surfaces, as for `Current`. Colors the app set on a control win over the tree's scheme.
- **Reading it:** `EffectiveColorScheme` (and `EffectiveLook`) on a view or Core node returns what it draws with, outside drawing too; override `OnEffectiveLookChanged` to rebuild child views or values made from it (Markdown rebuilds its blocks). It also runs when nothing changed for the node (a system text size change, a token change on another tree's scheme), so compare with what the work was done with first. Markdown also sizes formulas with the subtree look's `FontScale` (`SkUiFontScaling.ScaleFontSize(size, look)`).
- **Popups follow their opener** (1.22): a picker's or an autocomplete's popup opens in the scheme (and look) of the tree the field is in, with every presenter ([Popups.md](Popups.md#the-openers-look-and-color-scheme)).
- **Containers paint no scheme background:** a border or layout keeps the background the app gives it; take it from the scheme (`BackgroundColor = scheme.DefaultBackground`).
- **What stays the app's:** property getters outside drawing (`button.FillColor` while it is not set returns the app scheme's color, as `FontSize` getters return the app look's), and hosted native content (`SkUiMauiContentView`) with MAUI's own colors. `FollowSystemTheme` changes `Current` only: a tree with a fixed scheme of its own keeps it through a dark-mode switch ([next](#a-tree-that-follows-the-app-theme): one that follows it).

### A tree that follows the app theme

A tree's scheme can switch with MAUI's `Application.RequestedTheme` (the OS theme, or the app's `UserAppTheme`), with `FollowSystemTheme` on or off. Two ways:

```xml
<!-- A view, with two schemes you name: MAUI's binding -->
<sk:SkUiBorder ColorScheme="{AppThemeBinding Light={StaticResource BrandLight}, Dark={StaticResource BrandDark}}" />
<!-- The pair of the look the view draws with -->
<sk:SkUiBorder ColorScheme="{x:Static sk:SkUiThemeColorScheme.Instance}" />
```

```csharp
card.SetColorScheme(new SkUiThemeColorScheme(brandLight, brandDark)); // Core, or a view from code
```

`SkUiThemeColorScheme` (1.22) is for what the binding does not reach: Core nodes, the look's own pair, and open popups. MAUI updates an `AppThemeBinding` by setting the property, which needs a view in a window, and [an open popup keeps its scheme](Popups.md#the-openers-look-and-color-scheme) when the app replaces the opener's.

- **A pair, resolved where the tree's scheme is** (`SkUiTreeLookCache`): nodes cache the light or dark scheme, so `EffectiveColorScheme`, and `SkUiColorScheme.Current` while drawing, are never the pair, and a tree without one pays nothing. `Instance` is the pair of the look of the view or node that *sets* it (`DefaultSkUiLook.GetColorScheme`); descendants with another look keep those colors.
- **Redraws:** on a theme change only the trees that follow it re-record; the rest of the surface keeps its recordings. A token changed in place on the light or dark scheme redraws as on any tree's scheme. Surfaces walk their trees for pairs. A tree no surface showed meanwhile catches up when it comes back, as with [every app-wide change](ControlLook.md): all of it re-records then, not only the trees that follow the theme.
- **Reading and setting tokens:** read directly (`pair.Accent`), a token is the current theme's. Setting one throws: set it on the light or dark scheme. `Changed` is not raised by a theme change.
- **Backgrounds** of containers are the app's, as above. Take them again in an override of `OnEffectiveLookChanged` (`BackgroundColor = EffectiveColorScheme.DefaultBackground`), or with an `AppThemeBinding`.
- **Not app-wide:** `SkUiColorScheme.Current = pair` throws; `FollowSystemTheme` is that. **No system accent:** `UseSystemAccent` changes the app-wide scheme only.

## Following the app theme

`SkUiColorScheme.FollowSystemTheme = true` (or `UseSkiaUi(options => options.FollowSystemTheme = true)`, which applies it after `options.Look`) makes `Current` the app-wide look's `GetColorScheme(isDark)` for MAUI's `Application.RequestedTheme`: the OS theme, or the app's `UserAppTheme` when set. It applies the theme when turned on, again when the first surface connects if the `Application` did not exist yet (`UseSkiaUi` runs before the App is created), and whenever MAUI raises `RequestedThemeChanged` or `SkUiLook.Current` is replaced. One subtree: [above](#a-tree-that-follows-the-app-theme). Looks that do not derive from `DefaultSkUiLook` get `LightSkUiColorScheme` / `DarkSkUiColorScheme`. Default `false`: apps that decide the scheme themselves keep doing so.

- A scheme the app sets in `Current` while following stays until the next theme or look change (a change of the system accent or of the look's scheme leaves it); turn following off to keep one.
- Controls read the scheme when they draw (above), so trees made before a switch follow it and keep the colors the app set. `AppThemeBinding` on the app's own colors keeps working as in MAUI.
- Changing a token of a built-in scheme (`IosSkUiColorScheme.Dark.Accent = …`) changes it for every app-wide use; derive a scheme instead and pick it in a look's `GetColorScheme` override.

### The system accent

`SkUiColorScheme.UseSystemAccent = true` (or `options.UseSystemAccent = true`) gives the scheme `FollowSystemTheme` picks the accent the user chose in the OS, `SkUiPlatformColors.GetAccent(isDark)`, and follows the system's changes of it (`SkUiPlatformColors.Changed`). `Current` is then a copy of the look's scheme with the accent replaced (also when the accents match, so tokens set on `Current` leave the shared scheme as it is), so control tokens that follow the accent (iOS and Mac button text, Android's filled buttons and spinner) follow it too; a token changed later on the look's scheme is copied again. Without `FollowSystemTheme` it does nothing; where the platform has no accent the scheme keeps its own.

| Platform | `GetAccent(isDark)` | Changes noticed |
| --- | --- | --- |
| Android 12+ | The dynamic color palette: `system_accent1_600` (light), `system_accent1_200` (dark), Material 3's primary | Configuration changes (a new wallpaper palette) |
| Android 11 and earlier | The app theme's `colorPrimary` (MAUI's native controls take it) | – |
| Windows | `UISettings` accent: `AccentDark1` (light), `AccentLight2` (dark), as WinUI's accent fill | `ColorValuesChanged` |
| Mac Catalyst | The system tint, which Catalyst resolves to the accent chosen in System Settings | `NSSystemColorsDidChangeNotification`, app activation |
| iOS | `null`: no system accent | – |

Checked on devices (1 December 2026): Mac Catalyst on macOS 26 reads `#0088FF` / `#0091FF` (the default blue), an Android 37 emulator its wallpaper palette. Windows 11 (2 December 2026) reads the registry's `AccentDark1` / `AccentLight2`, and an accent change in Settings raises `Changed` on the UI thread; an OS light / dark switch moves the followed scheme both ways. Not yet checked: Android before 12, and the change notifications on Android and Mac Catalyst.

The demo's color schemes page switches the app theme under a card that follows it ("Dark app theme"), and has a "Follow system theme" switch that turns on `FollowSystemTheme` and `UseSystemAccent` while the page shows (the demo otherwise pins a light theme), for checking both on a device without code changes.

## Relationship to FR-12 and FR-18

```
SkUiColorScheme  →  default Color values (accent, bg, …)
SkUiLook         →  how those colors are painted + default W×H
MAUI Style/VSM   →  optional per-control property overrides (SkUi* only)
```

- Core has **no** MAUI styles; Core depends on **scheme + look** (+ explicit `Set*`) for appearance.
- MAUI-compatible controls use scheme/look for defaults, then FR-12 for XAML-friendly overrides.

## Built-in schemes

| Pack | Intent |
| --- | --- |
| `LightSkUiColorScheme` | The default |
| `DarkSkUiColorScheme` | Dark surfaces, adjusted accent / muted / disabled |
| Platform packs | `IosSkUiColorScheme`, `MacSkUiColorScheme`, `AndroidSkUiColorScheme`, `AndroidMaterial3SkUiColorScheme`, `WindowsSkUiColorScheme` (`DefaultSkUiLook.GetColorScheme(isDark)`) |
| App schemes | Brand palettes: subclass or copy a scheme |

**Control tokens.** `BadgeBackground` and `BadgeForeground` (1.19) color badges ([SkUiBadge.md](../controls/SkUiBadge.md)): the scheme's `Error` with white text, as the tab view's badge, which is red on the Apple schemes; on a pale error color (the dark Material and Windows schemes) the text turns black. `ButtonBackground`, `ButtonForeground`, `ButtonBorder` and `ActivityIndicator` give buttons (both layers) and activity indicators the colors MAUI's native controls have on each platform, measured with `SkUiLookComparisonPage`: iOS's (and Mac Catalyst's) system button has no fill and tinted text; Android's buttons fill with the accent and its spinner takes it; Windows' standard button is light (`#B3FFFFFF`, dark `#0FFFFFFF`) with the primary text color and a faint 1 epx border (`#0F000000`, dark `#18FFFFFF`; the look's `DefaultButtonBorderWidth` and `ButtonHasElevationBorder` draw it, darker along the bottom), and its progress ring takes the accent. Until set, a token follows its fallback, so `WithAccent` and later `Accent` changes carry into it; once set, it keeps its value. `CopyFrom` copies the colors they have. Like the other defaults, controls read them when they draw; explicit values win.

## Core

Core and MAUI-compatible controls **must** resolve the same scheme so dual-layer demos stay color-aligned. Scheme types live where both layers can reference them (with look).

## Non-goals

- Replacing MAUI `Style` for per-control customization (FR-12 remains).
- Implementing full Material / Cupertino token graphs.
- Mirroring the OS light / dark mode by default: it is opt-in ([above](#following-the-app-theme)); otherwise the app sets the scheme.
