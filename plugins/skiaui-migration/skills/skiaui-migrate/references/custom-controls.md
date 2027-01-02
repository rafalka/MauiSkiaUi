# Custom controls

Find every custom element the region uses (`local:`, `controls:` and other `clr-namespace` prefixes) and its base class. A custom control used on many pages is worth porting once; a one-off can be wrapped.

| The control is | Port it to |
| --- | --- |
| A `ContentView` (or layout) composing MAUI views, XAML or C# | A `SkUiContentView` subclass composing drawn views. Same bindable properties, same XAML with `sk:` controls |
| Drawn with `GraphicsView` / `IDrawable` / `SKCanvasView` | A `SkUiView` subclass (below) |
| A MAUI control with a custom handler, mapper changes (`AppendToMapping`), renderer or effect | Redraw it with drawn views, or keep it native in `SkUiMauiContentView` |
| A templated control (`ControlTemplate`, `TemplateBinding`) | A `SkUiContentView` subclass (or a style on `SkUiContentView`) with a `ControlTemplate` of drawn views and `sk:SkUiContentPresenter`; every `TemplateBinding` becomes a `RelativeSource AncestorType` binding ([below](#templated-control)) |
| A third-party control (signature pads, list views, radar or financial charts) | Native: `SkUiMauiContentView`, or outside the drawn region |
| A third-party line, area, bar, donut, pie or spark chart | `SkUiChart`, `SkUiDonutChart` or `SkUiSparkline` from the package `SkiaUi.Maui.Charts` (SkiaUi 1.23, preview): map its options with the guide's [Charts](https://github.com/rafalka/MauiSkiaUi/blob/master/docs/Migration.md#charts) section; with horizontal bars, zooming, a second y axis, labels on points, or a donut with labels or slices to choose, keep it native |
| A third-party data grid | `SkUiDataGrid` from the package `SkiaUi.Maui.DataGrid` (SkiaUi 1.24, preview), when it is there to read, sort, filter and select: map its columns and options with the guide's [Data grids](https://github.com/rafalka/MauiSkiaUi/blob/master/docs/Migration.md#data-grids) section. With editing in cells, groups, summaries, pinned rows, rows of different heights, trailing frozen columns, a filter menu, cell selection or export, keep it native |
| A third-party calendar (month view, range selection, special days) | `sk:SkUiCalendar` (SkiaUi 1.13): map its options with the guide's [Calendars](https://github.com/rafalka/MauiSkiaUi/blob/master/docs/Migration.md#calendars) section; special-day icons → `DayStyle` markers (image icons and avatars → `SkUiCalendarMarker.Image`, 1.15), day templates → `DayPainter`, several ranges → `SelectionMode="MultipleRanges"`, events listed in the days → `DayMarkerLayout="Lines"` (1.15). A dialog mode → `sk:SkUiDatePicker PopupStyle="Calendar"`, `sk:SkUiDateTimePicker PopupStyle="Calendar"` with time selection (1.15), or `sk:SkUiDateRangePicker` for a range. other calendar systems → `CalendarSystem` (1.15: Thai, Taiwan, Korean, Japanese, Hijri, Umm al-Qura, Persian, Hebrew). Ask before converting a scheduler (multi-day event bars, time slots) or a calendar on another system |
| Many small repeated parts where allocation matters (grid cells, chips, tiles) | Core nodes (`MauiSkiaUi.Core`, `SkUiCore*` fluent nodes) under a `SkUiCoreHost`: no `BindableObject` per node. `IsEnabled` → `SetIsEnabled` (cascades as MAUI's, also from the host), `InputTransparent` → `SetInputTransparent`, a tap command → `SetTappedCommand` / `SetTappedCommandParameter`; an `ImageSource` (or an image name / URL string) passes straight to the Core image setters (`SetSource`, `SetImageSource`: implicit conversion, MAUI's XAML rule for strings); no bindings, so update them from the view model's `PropertyChanged`, and set an image again when its MAUI source changes |

## Composite control

```xml
<!-- Before: <ContentView x:Class="App.Controls.InfoRow" ...> -->
<sk:SkUiContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                    xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi"
                    x:Class="App.Controls.InfoRow" x:Name="Root">
    <sk:SkUiGrid ColumnDefinitions="Auto,*" ColumnSpacing="12">
        <sk:SkUiImage Source="{Binding Icon, Source={x:Reference Root}}" WidthRequest="24" HeightRequest="24" />
        <sk:SkUiLabel Grid.Column="1" Text="{Binding Title, Source={x:Reference Root}}" />
    </sk:SkUiGrid>
</sk:SkUiContentView>
```

```csharp
public partial class InfoRow : SkUiContentView   // was ContentView
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(InfoRow));
    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    // … unchanged
    public InfoRow() => InitializeComponent();
}
```

A drawn custom control can only be placed inside drawn trees (or be a surface root itself). If native pages still use the old control, keep both until they are converted.

## Templated control

`SkUiContentView` (and content views built on it, such as `SkUiBorder`) and `SkUiRadioButton` take a `ControlTemplate` whose root is a drawn view; `ContentPresenter` → `sk:SkUiContentPresenter`. `{TemplateBinding X}` and `RelativeSource TemplatedParent` do not reach drawn controls (MAUI resolves them only for its own templated views): rewrite each one to an ancestor-type binding naming the templated control's type.

```xml
<!-- Before -->
<ControlTemplate x:Key="CardTemplate">
    <Border Padding="12">
        <VerticalStackLayout>
            <Label Text="{TemplateBinding Title}" TextColor="{TemplateBinding AccentColor}" />
            <ContentPresenter />
        </VerticalStackLayout>
    </Border>
</ControlTemplate>

<!-- After (CardView now derives from SkUiContentView) -->
<ControlTemplate x:Key="CardTemplate">
    <sk:SkUiBorder Padding="12">
        <sk:SkUiVerticalStackLayout>
            <sk:SkUiLabel Text="{Binding Title, Source={RelativeSource AncestorType={x:Type local:CardView}}}"
                          TextColor="{Binding AccentColor, Source={RelativeSource AncestorType={x:Type local:CardView}}}" />
            <sk:SkUiContentPresenter />
        </sk:SkUiVerticalStackLayout>
    </sk:SkUiBorder>
</ControlTemplate>
```

- Use the type that declares the property (the custom control, or `sk:SkUiRadioButton` in a radio button template). Keep `Mode`, `Converter`, `ConverterParameter`, `StringFormat`.
- Do not write a markup extension imitating `TemplateBinding`: the ancestor-type binding is compiled (XAML source generator; XamlC with `x:DataType` in scope), so it needs no reflection and is trimming / NativeAOT safe.
- The template root inherits the control's binding context (MAUI's does not): a `{Binding X}` meant for the view model needs no `Source`.
- Code-behind: `OnApplyTemplate()` and `GetTemplateChild(name)` work as in MAUI; `TemplateRoot` is the created root. The template is created when the content loads (with `ContentLoading="WhenShown"`, only once shown).

## Drawn-from-scratch control

```csharp
public sealed class Meter : SkUiView
{
    public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(double), typeof(Meter), 0.0,
        propertyChanged: (view, _, _) => ((Meter)view).InvalidatePaint());

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => new(120, 12);

    protected override void OnPaintContent(SKCanvas canvas)
    {
        using var paint = new SKPaint { Color = SKColors.SteelBlue, IsAntialias = true };
        canvas.DrawRect(0, 0, (float)(Width * Math.Clamp(Value, 0, 1)), (float)Height, paint);
    }
}
```

Coordinates are DIPs in the view's own space. Call `InvalidatePaint()` when a property changes the drawing and `InvalidateMeasure()` when it changes the size. Input: the gesture events (`Tapped`, `PanUpdated`, …) or a recognizer in `Gestures`.

If the control shows in a loading screen made from its content (a shimmer without `SkeletonContent`), it is one bone of its rectangle. To draw its parts as bones, override `AddSkeletonBones(SkUiSkeletonBuilder bones)`: `bones.AddShape(rect, radii)` per shape, `bones.Add(SkUiSkeletonPartKind.TextLine, lineBox)` per text line, in its own coordinates (`bones.Bounds`).

## Platform handler tweaks

Custom handlers and mapper changes registered for MAUI types (`Label`, `Button`, `Entry`, `ScrollView`, …) do not affect drawn controls. For each one that applied to converted controls, find what it changed (removed button padding or shadow, auto-fit text, disabled scroll bars, …) and set the drawn equivalent properties (`Padding`, `MaxLines` / `LineBreakMode`, `VerticalScrollBarVisibility`, …). Handlers for native islands (`Entry`, `Editor`, `WebView`) still apply inside `SkUiMauiContentView`.
