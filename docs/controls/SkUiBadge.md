# SkUiBadge

A dot, a count, a short text or an icon at a corner or edge of any drawn view: a button, an image button, a label, an avatar, a card. `SkUiBadge` is a set of attached properties for the SkUi layer. On the Core layer, `SkUiCoreBadge` is an object set on a node, and it draws the same pixels.

**Counterpart:** none in .NET MAUI. Apps usually stack a second view (a `Border` with a `Label`) over the control in a `Grid`, or use a vendor badge view. Both patterns map onto `sk:SkUiBadge.Text` on the control itself. Requested in [issue #162](https://github.com/rafalka/MauiSkiaUi/issues/162). Design: [Badges.md](../design/Badges.md).

## How it works

- **No extra views:** a badge is part of its view. It has no layout of its own: it is drawn over the view, after the view's content and children, and never measured.
- **Outside the view's clips:** the badge is drawn in its own pass (the adornment pass, [RenderingPipeline.md](../design/RenderingPipeline.md#adornments)). That pass is outside the view's `ClipToBounds` and `Clip`, but inside its transform, opacity and press scale. A pill can therefore stick out of a button's corner, or out of an avatar clipped to a circle.
- **A parent's clips still apply.** A badge that sticks out needs room around its view when the parent clips (a `Margin`, or `ClipToBounds="False"` on the parent).
- **Cheap to change:** a new count records the badge again, not the control: no text shaping or image drawing for the button itself, and no layout. Views without a badge pay nothing, because the badge's state is made the first time one of its properties is set.
- **Motion:** a badge grows in when it appears, shrinks away when it goes, and bumps when its text changes. The render thread scales the badge's picture, so a frame of it records nothing. See [Motion](#motion).
- **Not in the shadow, not hit:** the view's shadow and press veil leave the badge out. A tap on the part of a badge outside the view goes to whatever is under it.
- **Colors from the scheme:** the fill and the text follow the color scheme's `BadgeBackground` (its `Error` color by default) and `BadgeForeground` (white, or black on a pale fill). They are read when painting, so a theme switch repaints badges. The look draws the shape (`SkUiLook.DrawBadge`, replaceable with `BadgePainter`); the text is drawn by the shared text engine.

## How to use

```xml
<!-- A count on a toolbar button's icon -->
<sk:SkUiButton SemanticProperties.Description="Messages"
               sk:SkUiBadge.Count="{Binding UnreadCount}"
               sk:SkUiBadge.Anchor="Image">
    <sk:SkUiButton.ImageSource>
        <sk:SkUiVectorImageSource Source="icons/mail.svg" Color="#33383F" Size="18" />
    </sk:SkUiButton.ImageSource>
</sk:SkUiButton>

<!-- Just after the text of a wide button -->
<sk:SkUiButton Text="Messages" WidthRequest="260" sk:SkUiBadge.Text="5"
               sk:SkUiBadge.Anchor="Text" sk:SkUiBadge.Alignment="End"
               sk:SkUiBadge.Overhang="1" sk:SkUiBadge.Offset="6,0" />

<!-- A dot: an empty text -->
<sk:SkUiImageButton Source="bell.png" sk:SkUiBadge.Text=""
                    sk:SkUiBadge.SemanticDescription="new notifications" />

<!-- An icon, alone in a round badge or before the text -->
<sk:SkUiAvatarView Text="Ada" sk:SkUiBadge.Icon="muted.png" sk:SkUiBadge.Alignment="BottomEnd"
                   sk:SkUiBadge.SemanticDescription="muted" />

<!-- Set by a style -->
<Style TargetType="sk:SkUiButton" x:Key="Toolbar">
    <Setter Property="sk:SkUiBadge.Color" Value="{StaticResource Danger}" />
    <Setter Property="sk:SkUiBadge.Overhang" Value="0" />
</Style>
```

```csharp
SkUiBadge.SetCount(inbox, count); // "99+" past 99, nothing at 0

// Core
var bell = new SkUiCoreImageButton()
    .SetBadge(new SkUiCoreBadge().SetCount(3).SetAnchor(SkUiBadgeAnchor.Image));
inbox.SetBadgeCount(count);   // makes the badge on first use; returns the node
inbox.SetBadgeText("new");    // the same for a text
```

`Count` takes a binding to an `int` or an `int?`.

## Properties

The same on both layers: `SkUiBadge.XProperty` with `SkUiBadge.SetX(view, value)` / `GetX(view)`, and `SkUiCoreBadge.X` with `SetX(value)`. Invalid values are ignored with a warning on the SkUi layer; the static and fluent setters throw.

| Property | Default | Notes |
| --- | --- | --- |
| `Text` | `null` | `null`: no badge. `""`: a dot. Anything else: the text in a pill |
| `Count` | `null` | A number to show. `0` and below show no badge; `Text` wins when both are set (set it back to `null` to show the count) |
| `MaxCount` | `99` | A larger `Count` shows this with a "+": "99+". At least 1 |
| `Icon` | `null` | An `ImageSource` (vector, font or bitmap) before the text, or alone in a round badge. Drawn in the text color |
| `IconSize` | `-1` | `-1`: the look's `BadgeIconSize` (12). Follows the system text size as the text does |
| `IsVisible` | `true` | Hides the badge without losing its text |
| `Color` | `null` | The fill. `null`: the scheme's `BadgeBackground` |
| `TextColor` | `null` | The text and the icon. `null`: the scheme's `BadgeForeground` |
| `BorderColor` | `null` | A ring that sets the badge off from what is under it. `null`: the scheme's background, once the ring has a width |
| `BorderWidth` | `-1` | The ring's width, inside the badge. `-1`: the look's `BadgeBorderWidth` (none) |
| `FontFamily` / `FontSize` / `FontAttributes` | `null` / `-1` / `Bold` | `-1`: the look's `BadgeFontSize` (11) |
| `FontAutoScalingEnabled` | `true` | The text, and so the pill, follows the system text size |
| `Padding` | `SkUiBadge.LookPadding` | Around the text inside the pill. `LookPadding` (all `-1`): the look's `BadgePadding` (4 by 1) |
| `DotSize` | `-1` | A dot's diameter. `-1`: the look's `BadgeDotSize` (8) |
| `MinHeight` | `-1` | A pill's minimum height. `-1`: the look's `BadgeMinHeight` (16). A pill is at least as wide as it is tall |
| `CornerRadius` | `-1` | `-1`: half the height (a pill or a circle). `0`: square corners |
| `Alignment` | `TopEnd` | `TopStart`, `Top`, `TopEnd`, `Start`, `Center`, `End`, `BottomStart`, `Bottom`, `BottomEnd`. Start and end are mirrored right to left |
| `Overhang` | `-1` | How far the badge sits outside the anchor's edges, in badge heights: `0` inside, `0.5` centered on the edge, `1` outside. `-1`: the look's `BadgeOverhang` (0.5) |
| `Offset` | `0,0` | A shift in DIPs, toward the end and down. x is mirrored right to left |
| `Anchor` | `Bounds` | What the badge is placed against: `Bounds`, `Content` (inside the padding), `Image` (the control's image; else `Content`) or `Text` (the control's drawn text; else `Content`) |
| `Painter` | `null` | `Action<SKCanvas, SkUiBadgePaint>`: draws this badge's shape instead of the look. The icon and the text are drawn over it |
| `AnimatesChanges` | `true` | Whether the badge moves as it appears, goes and changes ([Motion](#motion)) |
| `SemanticDescription` | `null` | What screen readers hear after the view's name. `null`: the text. A dot or an icon alone is read only when this is set |

### Icons

The icon is loaded by the library's image loader and cache. Its shape is filled with the text color, so a one-color glyph with a transparent background works best; a photo shows as a solid block. Right to left, the icon sits after the text. A badge that has only an icon shows once the icon is loaded.

### Motion

| Change | Look transition | `DefaultSkUiLook` |
| --- | --- | --- |
| The badge appears (a text, a count above 0, `IsVisible`, a loaded icon) | `SkUiTransitionKind.BadgeAppear` | Grows from nothing in 200 ms |
| It goes | `BadgeDisappear` | Shrinks to nothing in 150 ms |
| Its text changes ("3" to "4") | `BadgeChange` | Grows to `BadgeChangeScale` (1.2) and back in 250 ms |

- Nothing moves before the view was first drawn, so a page opens with its badges in place, and rows of a collection view bound to other items while scrolling show theirs at once.
- "100" to "101" both show "99+": no bump.
- With the system's reduced motion, and with `AnimatesChanges` off, badges change at once. For a whole app, return `SkUiTransition.None` for the three kinds from the look's `TransitionProvider` or `GetTransitionCore`.
- Taking a Core badge off its node (`Badge = null`) removes it at once; its `Text`, `Count` or `IsVisible` animates.

### A painter

```csharp
SkUiBadge.SetPainter(offer, (canvas, paint) =>
{
    using var fill = new SKPaint { IsAntialias = true, Color = paint.Fill };
    canvas.DrawRoundRect(paint.Bounds, 3, 3, fill); // a tag instead of a pill
});
```

It is called while the badge is recorded on the UI thread, not on every frame. `BadgePainter` on the look does the same for every badge, the tab view's and the chip's included.

### Placement

On an edge, the badge's inner edge sits (1 − `Overhang`) badge heights inside the anchor. So a dot and a "99+" pill start at the same point, and a longer count grows away from the icon instead of over it. Below an overhang of 0.5, a pill grows inward too, so at 0 it stays inside the anchor. Centered alignments center the badge. `Offset` is added last. A look can place badges its own way by overriding `SkUiLook.GetBadgeBounds(SkUiBadgeLayout)`.

### Anchors

`Text` is the rectangle around the drawn lines of a label's, button's or chip's text. On a wide button with centered text, `Anchor="Text"` with `Alignment="End"` and `Overhang="1"` puts the badge just after the text instead of at the button's far edge (add an `Offset` x for a gap); `TopEnd` puts it at the text's top end, as a superscript.

`Image` is the drawn image's rectangle on buttons and chips (beside the text, as the content layout puts it), and on image buttons and images (fitted with `Aspect`, cut to the area inside the padding). `Content` is inside the text padding on labels (mirrored in right-to-left layouts) and buttons (not mirrored), and where layouts, content views, borders, scroll views and radio buttons arrange their content: inside `Padding`, a border's stroke, a scroll view's `ViewportInsets`, and a surface root's safe area. Your own control places badges against its own parts by overriding `protected virtual Rect GetBadgeAnchor(SkUiBadgeAnchor anchor)` (on `SkUiView` and `SkUiCoreNode`).

## Screen readers

While a badge shows, screen readers hear its `SemanticDescription`, or else its text, after the view's name: "Messages, 3". A count past its maximum is heard as it is shown ("99+"). A dot or an icon alone is silent unless it has a `SemanticDescription` ("Messages, new"). A change of the badge updates the name. The badge is read with an element: a view with a name or an action (a button, a label with text, a view with `SemanticProperties.Description`), or a group that reads its children (a tappable card). On a view that is none of these (an image without a description, a plain container on the page) it is not read, and on a view hidden from screen readers (`AutomationProperties.IsInAccessibleTree="False"`) neither. To announce changes, use a live region ([Accessibility.md](../design/Accessibility.md)).

## Limits

- **Clipping parents:** a scroll viewport, a border with `ClipToBounds`, or the first row of a list cut what sticks out. Give the view a margin.
- **Native views:** a hosted native view (`SkUiMauiContentView`) covers badges under it.
- **Surface roots:** a badge on the surface root can't draw outside the native view, as with shadows.
- **One badge per view.**
- **Digits:** counts are written with Western digits and "+" in every language. Set `Text` for another format.
- **Existing badges:** the tab view (`SkUiTabItem.BadgeText`), the chip (`SkUiChip.BadgeText`, inside the chip's layout) and the avatar (`BadgeColor`) keep their own properties. The tab view's and the chip's are drawn by the look's `DrawBadge`, so a `BadgePainter` shapes them too; they do not move.

## Demo

The component gallery's **SkUiView: badges on any view** page (`BadgesDemoPage`): icon buttons with a count, a dot, a long count and an icon anchored to their images, a badge with an icon and a text, one with its own painter, a wide button with the badge after its text, tab-like labels, an avatar with a ringed badge, Core buttons, and editors for every badge's visibility, color and sizes, the count and its maximum, the motion, the icon buttons' alignment, overhang, anchor and ring, and the direction.
