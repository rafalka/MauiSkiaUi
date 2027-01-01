using MauiSkiaUi.Core;

namespace MauiSkiaUi.Benchmarks;

/// <summary>
/// Scenario catalog. Add a scenario by subclassing <see cref="BenchScenario"/> and listing it in <see cref="All"/>;
/// both runners and <c>scripts/bench.sh</c> pick it up by <see cref="BenchScenario.Name"/>.
/// </summary>
public static class Scenarios
{
    public const int Count = 1000;
    private const double Row = 36;

    public static IReadOnlyList<BenchScenario> All { get; } =
    [
        new CoreLabels(),
        new MarkdownDocument(),
        new MarkdownAppend(),
        new CoreChart10K(),
        new SkUiSparklines(),
        new SkUiDataGrids(20),
        new SkUiDataGrids(40),
        new DataGridFling(isSideways: false),
        new DataGridFling(isSideways: true),
        new SkUiLabels(),
        new CoreButtons(),
        new SkUiButtons(),
        new SkUiStressButtons(),
        new CoreStressButtons(),
        new MixedScriptLabels(),
        new CoreLabelsSimpleMode(),
        new CoreLabelsUpdate(),
        new CoreDeepUpdate(),
        new ShapedCards(core: false, shaped: false),
        new ShapedCards(core: false, shaped: true),
        new ShapedCards(core: true, shaped: false),
        new ShapedCards(core: true, shaped: true),
        new SkUiLabelsUpdate(),
        new CoreLabelsFit(),
        new CoreLabelsFit(idle: true),
        new SkUiLabelsFit(),
        new CoreLabelsGrow(),
        new SkUiAvatars(),
        new SkUiBadgedButtons(),
        new ImageGrid(core: false, viewSized: false),
        new ImageGrid(core: false, viewSized: true),
        new ImageGrid(core: true, viewSized: false),
        new ImageGrid(core: true, viewSized: true),
        new IconGrid(core: false, IconKind.Svg),
        new IconGrid(core: false, IconKind.Png),
        new IconGrid(core: false, IconKind.Font),
        new IconGrid(core: false, IconKind.PngColor),
        new IconGrid(core: true, IconKind.Svg),
        new IconGrid(core: true, IconKind.Png),
        new IconGrid(core: true, IconKind.Font),
        new IconGrid(core: true, IconKind.PngColor),
        new IconLoad(IconKind.Svg, 200, first: false),
        new IconLoad(IconKind.Png, 200, first: false),
        new IconLoad(IconKind.Font, 200, first: false),
        new IconLoad(IconKind.Svg, 1, first: true),
        new IconLoad(IconKind.Png, 1, first: true),
        new IconLoad(IconKind.Font, 1, first: true),
        new CoreEntries(),
        new CoreEntriesUpdate(),
        new SkUiEntries(),
        new ShimmerSkeleton(perRow: false),
        new ShimmerSkeleton(perRow: true),
        new ShimmerBones(),
        new ShimmerContent(),
        new SkeletonCompare(SkeletonSource.Content, skui: false, loaded: true),
        new SkeletonCompare(SkeletonSource.Static, skui: false, loaded: true),
        new SkeletonCompare(SkeletonSource.Content, skui: true, loaded: true),
        new SkeletonCompare(SkeletonSource.Static, skui: true, loaded: true),
        new SkeletonCompare(SkeletonSource.Content, skui: false, loaded: false),
        new SkeletonCompare(SkeletonSource.Static, skui: false, loaded: false),
        new SkeletonCompare(SkeletonSource.Content, skui: true, loaded: false),
        new SkeletonCompare(SkeletonSource.Static, skui: true, loaded: false),
        new SkeletonCompare(SkeletonSource.Content, skui: true, loaded: false, mode: "Silhouette"),
        new SkeletonCompare(SkeletonSource.Static, skui: true, loaded: false, mode: "Silhouette"),
        new SkeletonTax(active: true, skui: false),
        new SkeletonTax(active: false, skui: false),
        new SkeletonTax(active: true, skui: true),
        new SkeletonTax(active: false, skui: true),
        new ScrollFling(),
        new HostedScroll(HostedScroll.Drawn),
        new HostedScroll(HostedScroll.Auto),
        new HostedScroll(HostedScroll.Live),
        new TextShadowScroll(shadows: true),
        new TextShadowScroll(shadows: false),
        new BackdropBlurScroll(),
        new CollectionFling(),
        new VirtualStackFling(),
        new VirtualHorizontalStackFling(),
        new CoreVirtualStackFling(),
        new CarouselSwipe(),
        new CoreCarouselSwipe(),
        new TabViewSwipe(core: false),
        new TabViewSwipe(core: true),
        new SegmentedControls(core: false),
        new SegmentedControls(core: true),
        new Carousels(),
        new CoreCarousels(),
        new SwipeRows(),
        new RefreshSpinning(),
        new ShimmerListScroll(),
        new VirtualListFling(),
        new CollectionSnapFling(),
        .. ScrollEffectsScenario.All(),
        new CollectionChanges(animated: false),
        new CollectionChanges(animated: true),
        new PickerWheels(),
        new Calendars(core: false),
        new Calendars(core: true),
        new CalendarSlide(),
        new Steppers(),
        new Spinners(),
        new ProgressRings(),
        new Chips(),
        new ToggleTransitions(),
        new ToggleTransitions(busy: true),
        new NativeLabels(),
        new NestedExpanders(),
        new NestedExpanders(scroll: true),
        new NestedExpanders(variant: "noshadow"),
        new NestedExpanders(variant: "square"),
        new NestedExpanders(variant: "plain"),
    ];

    public static BenchScenario? Find(string name) =>
        All.FirstOrDefault(scenario => string.Equals(scenario.Name, name, StringComparison.OrdinalIgnoreCase));

    internal static SkUiScrollView Scroll(ISkUiView content) => new() { Background = Colors.White, Content = content };

    internal static SkUiCoreGrid CoreGrid(int count)
    {
        var rows = new SkUiCoreRowDefinition[(count + 1) / 2];
        for (var r = 0; r < rows.Length; r++)
            rows[r] = new SkUiCoreRowDefinition(new SkUiCoreGridLength(Row));
        return new SkUiCoreGrid()
            .SetPadding(new Thickness(8)).SetRowSpacing(4).SetColumnSpacing(4)
            .SetColumnDefinitions([new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star), new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)])
            .SetRowDefinitions(rows);
    }

    internal static SkUiGrid SkUiGrid(int count)
    {
        var grid = new SkUiGrid { Padding = new Thickness(8), RowSpacing = 4, ColumnSpacing = 4 };
        grid.ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star));
        var rows = new RowDefinitionCollection();
        for (var r = 0; r < (count + 1) / 2; r++)
            rows.Add(new RowDefinition(new GridLength(Row)));
        grid.RowDefinitions = rows;
        return grid;
    }

    internal static SkUiCoreHost Host(SkUiCoreNode content)
    {
        var host = new SkUiCoreHost();
        host.SetContent(content);
        return host;
    }
}

/// <summary>
/// 1,000 images of eight 512 × 512 photos (PNG files) filling the cells of a two-column grid, on either layer, optionally
/// decoded to the view's size. The first iteration loads them into the memory cache; later ones are cache hits.
/// </summary>
public sealed class ImageGrid(bool core, bool viewSized) : BenchScenario
{
    private const int Photos = 8;
    private static readonly Lazy<string[]> Files = new(WriteFiles);
    private int _round;

    public override string Name => (core ? "core-images" : "skui-images") + (viewSized ? "-viewsized" : "");
    public override string Description =>
        $"1,000 {(core ? "SkUiCoreImage" : "SkUiImage")} (8 photos, 512 px, AspectFill) in a 2-column grid{(viewSized ? ", DownsampleToViewSize" : "")}; update = the next photo each";

    private static string[] WriteFiles()
    {
        var folder = Path.Combine(Path.GetTempPath(), "skiaui-bench-images");
        Directory.CreateDirectory(folder);
        var files = new string[Photos];
        for (var i = 0; i < Photos; i++)
        {
            files[i] = Path.Combine(folder, $"photo{i}.png");
            if (File.Exists(files[i]))
                continue;
            using var bitmap = new SkiaSharp.SKBitmap(512, 512);
            using (var canvas = new SkiaSharp.SKCanvas(bitmap))
            using (var paint = new SkiaSharp.SKPaint())
            {
                paint.Shader = SkiaSharp.SKShader.CreateLinearGradient(new SkiaSharp.SKPoint(0, 0), new SkiaSharp.SKPoint(512, 512),
                    [SkiaSharp.SKColor.FromHsl(i * 45f, 70, 50), SkiaSharp.SKColors.White], SkiaSharp.SKShaderTileMode.Clamp);
                canvas.DrawRect(0, 0, 512, 512, paint);
            }
            using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(files[i], data.ToArray());
        }
        return files;
    }

    private string Photo(int index) => Files.Value[(index + _round) % Photos];

    public override View Build()
    {
        if (core)
        {
            var coreGrid = Scenarios.CoreGrid(Scenarios.Count);
            coreGrid.StartUpdating();
            for (var i = 0; i < Scenarios.Count; i++)
            {
                var image = new SkUiCoreImage().SetAspect(Aspect.AspectFill);
                if (viewSized)
                    TrySet(image, "DownsampleToViewSize", true);
                image.SetSourceFile(Photo(i));
                coreGrid.Add(image, i / 2, i % 2);
            }
            coreGrid.EndUpdating();
            return Scenarios.Scroll(Scenarios.Host(coreGrid));
        }
        var grid = Scenarios.SkUiGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var image = new SkUiImage { Aspect = Aspect.AspectFill };
            if (viewSized)
                TrySet(image, "DownsampleToViewSize", true);
            image.Source = ImageSource.FromFile(Photo(i));
            Grid.SetRow(image, i / 2);
            Grid.SetColumn(image, i % 2);
            grid.Children.Add(image);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(grid);
    }

    public override Action<View>? Update => root =>
    {
        _round++;
        var index = 0;
        if (core)
        {
            foreach (var child in ((SkUiCoreGrid)((SkUiCoreHost)((SkUiScrollView)root).Content!).Content!).Children)
                ((SkUiCoreImage)child).SetSourceFile(Photo(index++));
            return;
        }
        var grid = (SkUiGrid)((SkUiScrollView)root).Content!;
        grid.StartUpdating();
        foreach (var child in grid.Children)
            ((SkUiImage)child).Source = ImageSource.FromFile(Photo(index++));
        grid.EndUpdating();
    };
}

/// <summary>1,000 plain Core labels in a two-column Core grid.</summary>
public sealed class CoreLabels : BenchScenario
{
    public override string Name => "core-labels";
    public override string Description => "1,000 SkUiCoreLabel (plain Latin text) in a 2-column SkUiCoreGrid";

    public override View Build()
    {
        var grid = Scenarios.CoreGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var label = new SkUiCoreLabel();
            label.SetText($"Label {i:0000}");
            label.SetFontSize(14);
            grid.Add(label, i / 2, i % 2);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(Scenarios.Host(grid));
    }
}

/// <summary>1,000 plain SkUiLabels in a two-column SkUiGrid.</summary>
public sealed class SkUiLabels : BenchScenario
{
    public override string Name => "skui-labels";
    public override string Description => "1,000 SkUiLabel (plain Latin text) in a 2-column SkUiGrid";

    public override View Build()
    {
        var grid = Scenarios.SkUiGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var label = new SkUiLabel { Text = $"Label {i:0000}", FontSize = 14 };
            Grid.SetRow(label, i / 2);
            Grid.SetColumn(label, i % 2);
            grid.Children.Add(label);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(grid);
    }
}

/// <summary>
/// C9: a loading screen of 60 placeholder rows (an avatar circle and two bars of Core bones each) under a wave shimmer: one
/// <c>SkUiCoreShimmer</c> around all rows (one layer, the recommended host), or a <c>SkUiShimmer</c> per row (a layer per row,
/// every row in phase); update = the rows' bones resized (re-layout and re-record of the bones, the effect unchanged); motion =
/// the wave on the render thread (device frame stats). Without the shimmer types (older libraries) the same bones stand still.
/// </summary>
public sealed class ShimmerSkeleton(bool perRow) : BenchScenario
{
    private const int Rows = 60;
    // Looked up by name: the scenario compiles against libraries from before the controls.
    private static readonly Type? CoreShimmerType = typeof(SkUiView).Assembly.GetType("MauiSkiaUi.Core.SkUiCoreShimmer");
    private static readonly Type? ShimmerType = typeof(SkUiView).Assembly.GetType("MauiSkiaUi.SkUiShimmer");
    private int _round;

    public override string Name => perRow ? "shimmer-rows" : "shimmer-page";
    public override string Description => perRow
        ? "60 placeholder rows of Core bones, a SkUiShimmer per row; update = bones resized; motion = the waves (frame stats)"
        : "60 placeholder rows of Core bones in one SkUiCoreShimmer; update = bones resized; motion = the wave (frame stats)";

    private static SkUiCoreHorizontalStackLayout Row()
    {
        var row = new SkUiCoreHorizontalStackLayout { Padding = new Thickness(12, 8), Spacing = 10 };
        row.Add(new SkUiCoreBox { Color = Colors.Black, CornerRadius = 16, Width = 32, Height = 32 });
        var lines = new SkUiCoreVerticalStackLayout { Spacing = 6, VerticalAlignment = LayoutAlignment.Center };
        lines.Add(new SkUiCoreBox { Color = Colors.Black, CornerRadius = 4, Width = 160, Height = 12 });
        lines.Add(new SkUiCoreBox { Color = Colors.Black, CornerRadius = 4, Width = 100, Height = 10 });
        row.Add(lines);
        return row;
    }

    // Release builds trim: keep the reflected shimmers's constructor and properties.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors
        | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, "MauiSkiaUi.Core.SkUiCoreShimmer", "MauiSkiaUi")]
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors
        | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, "MauiSkiaUi.SkUiShimmer", "MauiSkiaUi")]
    public override View Build()
    {
        if (perRow)
        {
            var stack = new SkUiVerticalStackLayout();
            for (var i = 0; i < Rows; i++)
            {
                var bones = new SkUiCoreHost().SetContent(Row());
                if (ShimmerType is not null)
                {
                    var shimmer = (SkUiView)Activator.CreateInstance(ShimmerType)!;
                    TrySet(shimmer, "SkeletonContent", bones);
                    stack.Children.Add(shimmer);
                }
                else
                {
                    stack.Children.Add(bones);
                }
            }
            return Scenarios.Scroll(stack);
        }
        var rows = new SkUiCoreVerticalStackLayout();
        for (var i = 0; i < Rows; i++)
            rows.Add(Row());
        SkUiCoreNode root = rows;
        if (CoreShimmerType is not null)
        {
            root = (SkUiCoreNode)Activator.CreateInstance(CoreShimmerType)!;
            TrySet(root, "SkeletonContent", rows);
        }
        return Scenarios.Scroll(new SkUiCoreHost().SetContent(root));
    }

    public override Action<View>? Update => root =>
    {
        _round++;
        var width = _round % 2 == 0 ? 160 : 150;
        foreach (var bar in Bars(((SkUiScrollView)root).Content!))
            bar.Width = width;
    };

    /// <summary>Every row's first bar.</summary>
    private static IEnumerable<SkUiCoreBox> Bars(ISkUiView content)
    {
        foreach (var host in content is SkUiVerticalStackLayout stack ? stack.Children.Select(Host) : [(SkUiCoreHost)content])
        {
            var node = host.Content;
            if (node is not null && node.GetType() == CoreShimmerType)
                node = (SkUiCoreNode?)CoreShimmerType!.GetProperty("SkeletonContent")!.GetValue(node);
            var rows = node is SkUiCoreVerticalStackLayout list ? list.Children.Cast<SkUiCoreNode>() : node is null ? [] : [node];
            foreach (var row in rows.OfType<SkUiCoreHorizontalStackLayout>())
                yield return (SkUiCoreBox)((SkUiCoreVerticalStackLayout)row.Children[1]).Children[0];
        }
    }

    private static SkUiCoreHost Host(IView child) =>
        child as SkUiCoreHost ?? (SkUiCoreHost)ShimmerType!.GetProperty("SkeletonContent")!.GetValue(child)!;

    public override Func<View, IDisposable?>? Motion => _ => null;
}

/// <summary>
/// C9: a loading screen of 60 placeholder cards (white, bordered: chrome that must not shimmer) with five Core bones each,
/// in one <c>SkUiCoreShimmer</c> with <c>Mode = Bones</c>: the bones draw themselves (no layer), the cards as they are;
/// update = the bones resized; motion = the wave (device frame stats). Libraries without bones build the same cards with
/// boxes under a silhouette shimmer (one layer; the cards turn into bones), so a comparison is bones against one layer.
/// </summary>
public sealed class ShimmerBones : BenchScenario
{
    private const int Cards = 60;
    // Looked up by name: the scenario compiles against libraries from before the controls.
    private static readonly Type? CoreShimmerType = typeof(SkUiView).Assembly.GetType("MauiSkiaUi.Core.SkUiCoreShimmer");
    private static readonly Type? BoneType = typeof(SkUiView).Assembly.GetType("MauiSkiaUi.Core.SkUiCoreShimmerBone");
    // Looked up once: 300 bones per build, and the reflection must not weigh on "generate".
    private static readonly System.Reflection.PropertyInfo? BoneCornerRadius = BoneType?.GetProperty("CornerRadius");
    private readonly List<SkUiCoreNode> _bars = [];
    private int _round;

    public override string Name => "shimmer-bones";
    public override string Description => "60 bordered cards with 5 Core bones each in one SkUiCoreShimmer (Mode = Bones); update = bones resized; motion = the wave (frame stats)";

    private SkUiCoreNode Bone(double width, double height, double radius, LayoutAlignment alignment = LayoutAlignment.Fill)
    {
        SkUiCoreNode bone;
        if (BoneType is not null)
        {
            bone = (SkUiCoreNode)Activator.CreateInstance(BoneType)!;
            BoneCornerRadius?.SetValue(bone, new CornerRadius(radius));
        }
        else
        {
            bone = new SkUiCoreBox { Color = Colors.Black, CornerRadius = radius };
        }
        bone.Width = width;
        bone.Height = height;
        bone.HorizontalAlignment = alignment;
        return bone;
    }

    private SkUiCoreBorder Card()
    {
        var name = new SkUiCoreVerticalStackLayout { Spacing = 4, VerticalAlignment = LayoutAlignment.Center };
        var bar = Bone(100, 18, 4, LayoutAlignment.Start);
        _bars.Add(bar);
        name.Add(bar);
        name.Add(Bone(80, 14, 4, LayoutAlignment.Start));
        var value = new SkUiCoreVerticalStackLayout { Spacing = 4, VerticalAlignment = LayoutAlignment.Center, HorizontalAlignment = LayoutAlignment.End };
        value.Add(Bone(60, 18, 4, LayoutAlignment.End));
        value.Add(Bone(40, 14, 4, LayoutAlignment.End));
        var row = new SkUiCoreHorizontalStackLayout { Spacing = 12 };
        row.Add(Bone(32, 32, 16));
        row.Add(name);
        row.Add(value);
        return new SkUiCoreBorder().SetBackgroundColor(Colors.White).SetStroke(Colors.LightGray).SetStrokeThickness(1).SetCornerRadius(8)
            .SetPadding(new Thickness(16)).SetContent(row);
    }

    // Release builds trim: keep the reflected types' constructors and properties.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors
        | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, "MauiSkiaUi.Core.SkUiCoreShimmer", "MauiSkiaUi")]
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors
        | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, "MauiSkiaUi.Core.SkUiCoreShimmerBone", "MauiSkiaUi")]
    public override View Build()
    {
        _bars.Clear();
        var cards = new SkUiCoreVerticalStackLayout { Spacing = 12, Padding = new Thickness(12) };
        for (var i = 0; i < Cards; i++)
            cards.Add(Card());
        SkUiCoreNode root = cards;
        if (CoreShimmerType is not null)
        {
            root = (SkUiCoreNode)Activator.CreateInstance(CoreShimmerType)!;
            TrySet(root, "Mode", "Bones");
            TrySet(root, "SkeletonContent", cards);
        }
        return Scenarios.Scroll(new SkUiCoreHost().SetContent(root));
    }

    public override Action<View>? Update => _ =>
    {
        _round++;
        var width = _round % 2 == 0 ? 100 : 90;
        foreach (var bar in _bars)
            bar.Width = width;
    };

    public override Func<View, IDisposable?>? Motion => _ => null;
}

/// <summary>
/// C9b: a loading screen made from its content: 60 real cards (white, bordered, an avatar circle, a name, a two-line
/// message, a value) in one <c>SkUiCoreShimmer</c> without a skeleton of its own, <c>Mode = Bones</c>: every label draws a
/// bar per line and the avatar its circle, the cards draw as they are; update = new texts (new line bars, nothing
/// recorded for the labels); motion = the wave (device frame stats). Libraries without it draw the cards themselves.
/// </summary>
public sealed class ShimmerContent : BenchScenario
{
    private const int Cards = 60;
    private static readonly string[] Messages =
    [
        "The quarterly numbers are in; the team beat its target by a wide margin.",
        "Shipped the release notes.",
        "Reviewing the profile page skeleton next, then the settings screen."
    ];
    // Looked up by name: the scenario compiles against libraries from before the skeleton from content.
    private static readonly Type? CoreShimmerType = typeof(SkUiView).Assembly.GetType("MauiSkiaUi.Core.SkUiCoreShimmer");
    private static readonly bool FromContent = CoreShimmerType?.GetProperty("ShowsContentAsSkeleton") is not null;
    private readonly List<SkUiCoreLabel> _messages = [];
    private int _round;

    public override string Name => "shimmer-content";
    public override string Description => "60 bordered cards (avatar, name, two-line message, value) as their own skeleton in one SkUiCoreShimmer (Mode = Bones; the cards themselves before C9b); update = new texts; motion = the wave (frame stats)";

    private SkUiCoreBorder Card(int index)
    {
        var message = new SkUiCoreLabel { Text = Messages[index % Messages.Length], FontSize = 13, MaxLines = 2 };
        _messages.Add(message);
        var text = new SkUiCoreVerticalStackLayout { Spacing = 4 }
            .Add(new SkUiCoreLabel { Text = $"Person {index}", FontSize = 15, FontAttributes = FontAttributes.Bold })
            .Add(message);
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto), new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto)])
            .SetColumnSpacing(12);
        grid.Add(new SkUiCoreBox { Color = Colors.SteelBlue, CornerRadius = 16, Width = 32, Height = 32, VerticalAlignment = LayoutAlignment.Start });
        grid.Add(text);
        grid.SetColumn(text, 1);
        var value = new SkUiCoreLabel { Text = $"{index * 7 % 100} pts", FontSize = 15 };
        grid.Add(value);
        grid.SetColumn(value, 2);
        return new SkUiCoreBorder().SetBackgroundColor(Colors.White).SetStroke(Colors.LightGray).SetStrokeThickness(1).SetCornerRadius(8)
            .SetPadding(new Thickness(16)).SetContent(grid);
    }

    // Release builds trim: keep the reflected shimmer's constructor and properties.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors
        | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, "MauiSkiaUi.Core.SkUiCoreShimmer", "MauiSkiaUi")]
    public override View Build()
    {
        _messages.Clear();
        var cards = new SkUiCoreVerticalStackLayout { Spacing = 12, Padding = new Thickness(12) };
        for (var i = 0; i < Cards; i++)
            cards.Add(Card(i));
        SkUiCoreNode root = cards;
        if (FromContent)
        {
            root = (SkUiCoreNode)Activator.CreateInstance(CoreShimmerType!)!;
            TrySet(root, "Mode", "Bones");
            TrySet(root, "Content", cards);
        }
        return Scenarios.Scroll(new SkUiCoreHost().SetContent(root));
    }

    public override Action<View>? Update => _ =>
    {
        _round++;
        for (var index = 0; index < _messages.Count; index++)
            _messages[index].Text = Messages[(index + _round) % Messages.Length];
    };

    public override Func<View, IDisposable?>? Motion => _ => null;
}

/// <summary>
/// C8: 1,000 avatars showing initials, colored by name, as in a contact list; update = new names (re-records the avatars,
/// no layout). Libraries without <c>SkUiAvatarView</c> build what an app composed instead (a round border around a
/// label), so a comparison with them is one drawn node against the composition.
/// </summary>
public sealed class SkUiAvatars : BenchScenario
{
    private const double Size = 32;
    private static readonly string[] FirstNames = ["Ada", "Grace", "Alan", "Edsger", "Barbara", "Donald", "Margaret"];
    private static readonly string[] LastNames = ["Lovelace", "Hopper", "Turing", "Dijkstra", "Liskov", "Knuth", "Hamilton", "Torvalds"];
    // Looked up by name: the scenario compiles against libraries from before the control.
    private static readonly Type? AvatarType = typeof(SkUiView).Assembly.GetType("MauiSkiaUi.SkUiAvatarView");
    private int _round;

    public override string Name => "skui-avatars";
    public override string Description => "1,000 SkUiAvatarView with initials colored by name (a bordered label without it); update = new names (re-record only)";

    private static string Person(int index) => $"{FirstNames[index % FirstNames.Length]} {LastNames[index / FirstNames.Length % LastNames.Length]}";

    // Release builds trim: keep the reflected avatar's constructor and properties.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors
        | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, "MauiSkiaUi.SkUiAvatarView", "MauiSkiaUi")]
    public override View Build()
    {
        var grid = Scenarios.SkUiGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var avatar = Create(Person(i));
            Grid.SetRow(avatar, i / 2);
            Grid.SetColumn(avatar, i % 2);
            grid.Children.Add(avatar);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(grid);
    }

    private static SkUiView Create(string name)
    {
        if (AvatarType is not null)
        {
            var avatar = (SkUiView)Activator.CreateInstance(AvatarType)!;
            avatar.WidthRequest = avatar.HeightRequest = Size;
            TrySetOption(avatar, "AvatarColorMode", "LightBackground");
            TrySetOption(avatar, "Initials", "FirstAndLastWord");
            TrySetOption(avatar, "Text", name);
            return avatar;
        }
        return new SkUiBorder
        {
            WidthRequest = Size, HeightRequest = Size, HorizontalOptions = LayoutOptions.Center, CornerRadius = Size / 2,
            Stroke = Colors.White, Background = Colors.LightSteelBlue,
            Content = new SkUiLabel { Text = Initials(name), FontSize = 13, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center }
        };
    }

    private static string Initials(string name) => string.Concat(name.Split(' ').Select(word => word[0]));

    public override Action<View>? Update => root =>
    {
        _round++;
        var grid = (SkUiGrid)((SkUiScrollView)root).Content!;
        grid.StartUpdating();
        var index = 0;
        foreach (var child in grid.Children)
        {
            var name = Person(index++ + _round);
            if (AvatarType is not null)
                TrySetOption(child, "Text", name);
            else
                ((SkUiLabel)((SkUiBorder)child).Content!).Text = Initials(name);
        }
        grid.EndUpdating();
    };
}

/// <summary>Stress-page equivalent: 1,000 Core buttons.</summary>
public sealed class CoreButtons : BenchScenario
{
    public override string Name => "core-buttons";
    public override string Description => "1,000 SkUiCoreButton in a 2-column SkUiCoreGrid (stress page, Core layer)";

    public override View Build()
    {
        var grid = Scenarios.CoreGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var button = new SkUiCoreButton();
            button.SetText($"Item {i:0000}");
            button.SetFontSize(14);
            button.SetPadding(new Thickness(6));
            grid.Add(button, i / 2, i % 2);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(Scenarios.Host(grid));
    }
}

/// <summary>Stress-page equivalent: 1,000 SkUi buttons.</summary>
public sealed class SkUiButtons : BenchScenario
{
    public override string Name => "skui-buttons";
    public override string Description => "1,000 SkUiButton in a 2-column SkUiGrid (stress page, SkUi* layer)";

    public override View Build()
    {
        var grid = Scenarios.SkUiGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var button = new SkUiButton { Text = $"Item {i:0000}", FontSize = 14, Padding = new Thickness(6) };
            Grid.SetRow(button, i / 2);
            Grid.SetColumn(button, i % 2);
            grid.Children.Add(button);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(grid);
    }
}

/// <summary>
/// 1.19 phase E: <see cref="SkUiButtons"/> with a count badge on each (an attached <c>SkUiBadge.Text</c>); update = new counts,
/// which record the badges alone (the adornment pass), not the buttons. Libraries without badges build the plain buttons and
/// change nothing on update, so <c>skui-buttons</c> is the comparison for buttons without badges.
/// </summary>
public sealed class SkUiBadgedButtons : BenchScenario
{
    // Looked up by name: the scenario compiles against libraries from before badges.
    private static readonly BindableProperty? BadgeText =
        typeof(SkUiView).Assembly.GetType("MauiSkiaUi.SkUiBadge")?.GetField("TextProperty")?.GetValue(null) as BindableProperty;
    private int _round;

    public override string Name => "skui-badged-buttons";
    public override string Description => "1,000 SkUiButton with a count badge each (SkUiBadge.Text); update = new counts (the badges re-record alone)";

    // Release builds trim: keep the reflected badge's fields.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicFields, "MauiSkiaUi.SkUiBadge", "MauiSkiaUi")]
    public override View Build()
    {
        var grid = Scenarios.SkUiGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var button = new SkUiButton { Text = $"Item {i:0000}", FontSize = 14, Padding = new Thickness(6), Margin = new Thickness(8) };
            if (BadgeText is not null)
                button.SetValue(BadgeText, Count(i));
            Grid.SetRow(button, i / 2);
            Grid.SetColumn(button, i % 2);
            grid.Children.Add(button);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(grid);
    }

    private static string Count(int value) => (value % 120).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public override Action<View>? Update => root =>
    {
        if (BadgeText is null)
            return;
        _round++;
        var grid = (SkUiGrid)((SkUiScrollView)root).Content!;
        var index = 0;
        foreach (var child in grid.Children)
            ((BindableObject)child).SetValue(BadgeText, Count(index++ + _round));
    };
}

/// <summary>The demo's Stress page exactly: <see cref="SkUiButtons"/> with the page's colors, border and a command each.</summary>
public sealed class SkUiStressButtons : BenchScenario
{
    private static readonly Color Ink = Color.FromArgb("#1F2933");
    private static readonly Color Alternate = Color.FromArgb("#F3F6FA");
    private static readonly Color Border = Color.FromArgb("#D9E2EC");

    public override string Name => "skui-stress-buttons";
    public override string Description => "1,000 SkUiButton as the demo's Stress page builds them (text color, fill, border, a command each)";

    public override View Build()
    {
        var grid = Scenarios.SkUiGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var button = new SkUiButton
            {
                Text = $"Item {i + 1:0000}", FontSize = 14, Padding = new Thickness(6), TextColor = Ink,
                FillColor = i % 4 < 2 ? Colors.White : Alternate, BorderColor = Border, BorderWidth = 1,
                Command = new Command(() => { })
            };
            Grid.SetRow(button, i / 2);
            Grid.SetColumn(button, i % 2);
            grid.Children.Add(button);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(grid);
    }
}

/// <summary>The demo's Stress page exactly, Core layer: <see cref="CoreButtons"/> with the page's colors, border and a click handler each.</summary>
public sealed class CoreStressButtons : BenchScenario
{
    private static readonly Color Ink = Color.FromArgb("#1F2933");
    private static readonly Color Alternate = Color.FromArgb("#F3F6FA");
    private static readonly Color Border = Color.FromArgb("#D9E2EC");

    public override string Name => "core-stress-buttons";
    public override string Description => "1,000 SkUiCoreButton as the demo's Stress page builds them (text color, fill, border, a click handler each)";

    public override View Build()
    {
        var grid = Scenarios.CoreGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var button = new SkUiCoreButton();
            button.SetText($"Item {i + 1:0000}");
            button.SetFontSize(14);
            button.SetPadding(new Thickness(6));
            button.SetTextColor(Ink);
            button.SetFillColor(i % 4 < 2 ? Colors.White : Alternate);
            button.SetBorderColor(Border);
            button.SetBorderWidth(1);
            button.SetClicked(() => { });
            grid.Add(button, i / 2, i % 2);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(Scenarios.Host(grid));
    }
}

/// <summary>Complex scripts, RTL and emoji: the HarfBuzz / bidi / fallback path.</summary>
public sealed class MixedScriptLabels : BenchScenario
{
    private static readonly string[] Samples =
    [
        "مرحبا بالعالم ١٢٣", "שלום עולם 42", "नमस्ते दुनिया", "Launch 🚀 ready 👍🏽", "Order #12 — הזמנה (שולם)", "地球は私たちの家です",
    ];

    public override string Name => "mixed-script-labels";
    public override string Description => "600 SkUiLabel with Arabic / Hebrew / Devanagari / emoji / CJK text (shaping path)";

    public override View Build()
    {
        var grid = Scenarios.SkUiGrid(600);
        grid.StartUpdating();
        for (var i = 0; i < 600; i++)
        {
            var label = new SkUiLabel { Text = Samples[i % Samples.Length], FontSize = 14 };
            Grid.SetRow(label, i / 2);
            Grid.SetColumn(label, i % 2);
            grid.Children.Add(label);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(grid);
    }
}

/// <summary>Dense plain text with the renderer forced to the simple (non-shaping) mode.</summary>
public sealed class CoreLabelsSimpleMode : BenchScenario
{
    public override string Name => "core-labels-simple";
    public override string Description => "1,000 SkUiCoreLabel with TextRendering = Simple (no-op on libraries without the option)";

    public override View Build()
    {
        var grid = Scenarios.CoreGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var label = new SkUiCoreLabel();
            label.SetText($"{i * 37 % 10000:0000}.{i % 100:00}");
            label.SetFontSize(14);
            TrySet(label, "TextRendering", "Simple");
            grid.Add(label, i / 2, i % 2);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(Scenarios.Host(grid));
    }
}

/// <summary>Steady-state: every Core label changes text after the first frame.</summary>
public sealed class CoreLabelsUpdate : BenchScenario
{
    private int _round;

    public override string Name => "core-labels-update";
    public override string Description => "1,000 SkUiCoreLabel; update = change every label's text (re-layout + re-record)";

    public override View Build() => new CoreLabels().Build();

    public override Action<View>? Update => root =>
    {
        _round++;
        var grid = (SkUiCoreGrid)((SkUiCoreHost)((SkUiScrollView)root).Content!).Content!;
        grid.StartUpdating();
        var index = 0;
        foreach (var child in grid.Children)
            ((SkUiCoreLabel)child).SetText($"Value {index++ + _round:0000}");
        grid.EndUpdating();
    };
}

/// <summary>
/// Steady-state: one label deep in each of 20 shadowed Core cards changes text. Measures what a child's measure change
/// costs its ancestors (1.9 R2): before it, every container up to the host re-recorded and each card's shadow was cast
/// again; after it, only the labels re-record.
/// </summary>
public sealed class CoreDeepUpdate : BenchScenario
{
    private const int Cards = 200;
    private const int LabelsPerCard = 4;
    private const int UpdatedEvery = 10;
    private readonly List<SkUiCoreLabel> _updated = [];
    private int _round;

    public override string Name => "core-deep-update";
    public override string Description =>
        $"{Cards} shadowed SkUiCoreBorder cards (border > stack > grid > {LabelsPerCard} labels); update = one label's text in every {UpdatedEvery}th card";

    public override View Build()
    {
        _updated.Clear();
        var list = new SkUiCoreVerticalStackLayout();
        list.SetPadding(new Thickness(8));
        list.SetSpacing(8);
        list.StartUpdating();
        for (var c = 0; c < Cards; c++)
        {
            var grid = new SkUiCoreGrid()
                .SetColumnSpacing(4)
                .SetColumnDefinitions([new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto), new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)]);
            grid.SetRowDefinitions([new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto), new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto)]);
            for (var i = 0; i < LabelsPerCard; i++)
            {
                var label = new SkUiCoreLabel();
                label.SetText(i % 2 == 0 ? $"Field {i}" : $"Value {c:000}.{i}");
                label.SetFontSize(14);
                grid.Add(label, i / 2, i % 2);
                if (i == 1 && c % UpdatedEvery == 0)
                    _updated.Add(label);
            }
            var title = new SkUiCoreLabel();
            title.SetText($"Card {c:000}");
            title.SetFontSize(16);
            var stack = new SkUiCoreVerticalStackLayout();
            stack.SetSpacing(4);
            stack.Add(title);
            stack.Add(grid);
            var card = new SkUiCoreBorder()
                .SetCornerRadius(12)
                .SetStroke(Colors.LightGray)
                .SetPadding(new Thickness(12))
                .SetContent(stack);
            card.SetBackground(Colors.White);
            card.SetShadow(new SkUiCoreShadow(Colors.Black, new Point(0, 2), 8, 0.25f));
            list.Add(card);
        }
        list.EndUpdating();
        return Scenarios.Scroll(Scenarios.Host(list));
    }

    public override Action<View>? Update => _ =>
    {
        _round++;
        foreach (var label in _updated)
            label.SetText($"Value {_round:0000}{(_round % 2 == 0 ? " (updated)" : "")}");
    };
}

/// <summary>
/// The demo's Effects stress page with one effect: 400 cards (avatar, title, subtitle), plain (a white rectangle with a
/// 1 DIP border) or ticket-shaped (a path with notches, a dashed gradient stroke). The first frame of the shaped cards
/// is what 1.9 R3 shares outlines and clips for.
/// </summary>
public sealed class ShapedCards(bool core, bool shaped) : BenchScenario
{
    private const int Cards = 400;
    private const double CardHeight = 72;
    private const double AvatarSize = 40;
    private const string Ticket = "M 0,8 A 8,8 0 0 0 8,0 L 192,0 A 8,8 0 0 0 200,8 L 200,26 A 10,10 0 0 0 200,46 L 200,64 " +
        "A 8,8 0 0 0 192,72 L 8,72 A 8,8 0 0 0 0,64 L 0,46 A 10,10 0 0 0 0,26 Z";
    private static readonly Color Ink = Color.FromArgb("#1F2937");
    private static readonly Color Caption = Color.FromArgb("#6B7280");
    private static readonly Color Border = Color.FromArgb("#D1D5DB");
    private static readonly Color[] AvatarColors = [Color.FromArgb("#0EA5E9"), Color.FromArgb("#22C55E"), Color.FromArgb("#0F766E"), Color.FromArgb("#B45309")];

    public override string Name => $"{(core ? "core" : "skui")}-{(shaped ? "shaped" : "plain")}-cards";
    public override string Description =>
        $"{Cards} {(core ? "Core" : "SkUi*")} cards as the Effects page's {(shaped ? "shaped border (ticket path, dashed gradient stroke)" : "baseline")}";

    private static readonly Brush ShapedStroke =
        new LinearGradientBrush([new GradientStop(Color.FromArgb("#0F766E"), 0), new GradientStop(Color.FromArgb("#6366F1"), 1)], new Point(0, 0), new Point(1, 0));

    public override View Build() => core ? BuildCore() : BuildSkUi();

    private View BuildSkUi()
    {
        var list = new SkUiVerticalStackLayout { Spacing = 10, Padding = new Thickness(16, 12, 16, 24) };
        list.StartUpdating();
        for (var index = 0; index < Cards; index++)
        {
            var row = new SkUiHorizontalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    new SkUiBox
                    {
                        Color = AvatarColors[index % AvatarColors.Length], WidthRequest = AvatarSize, HeightRequest = AvatarSize,
                        VerticalOptions = LayoutOptions.Center
                    },
                    new SkUiVerticalStackLayout
                    {
                        VerticalOptions = LayoutOptions.Center,
                        Children =
                        {
                            new SkUiLabel { Text = $"Order {index + 1:0000}", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Ink },
                            new SkUiLabel { Text = "Shipped · 3 items", FontSize = 13, TextColor = Caption }
                        }
                    }
                }
            };
            var card = new SkUiBorder
            {
                HeightRequest = CardHeight, Padding = new Thickness(14, 0), Background = Colors.White,
                Stroke = shaped ? ShapedStroke : new SolidColorBrush(Border), StrokeThickness = shaped ? 2 : 1, Content = row
            };
            if (shaped)
            {
                card.StrokeShape = new SkUiPath { Aspect = Stretch.Fill }.SetData(Ticket);
                card.StrokeDashArray = [4, 2];
            }
            list.Children.Add(card);
        }
        list.EndUpdating();
        return Scenarios.Scroll(list);
    }

    private View BuildCore()
    {
        Paint stroke = shaped ? ShapedStroke : new SolidColorBrush(Border);
        var list = new SkUiCoreVerticalStackLayout().SetSpacing(10).SetPadding(new Thickness(16, 12, 16, 24));
        list.StartUpdating();
        for (var index = 0; index < Cards; index++)
        {
            var title = new SkUiCoreLabel().SetText($"Order {index + 1:0000}").SetFontSize(16).SetFontAttributes(FontAttributes.Bold).SetTextColor(Ink);
            var avatar = new SkUiCoreBox().SetColor(AvatarColors[index % AvatarColors.Length]);
            avatar.SetWidth(AvatarSize).SetHeight(AvatarSize).SetVerticalAlignment(LayoutAlignment.Center);
            var text = new SkUiCoreVerticalStackLayout()
                .Add(title)
                .Add(new SkUiCoreLabel().SetText("Shipped · 3 items").SetFontSize(13).SetTextColor(Caption));
            text.SetVerticalAlignment(LayoutAlignment.Center);
            var row = new SkUiCoreHorizontalStackLayout().SetSpacing(12).Add(avatar).Add(text);
            var card = new SkUiCoreBorder()
                .SetStroke(stroke)
                .SetStrokeThickness(shaped ? 2 : 1)
                .SetPadding(new Thickness(14, 0))
                .SetContent(row);
            if (shaped)
                card.SetStrokeShape(new SkUiCorePath().SetData(TicketGeometry()).SetAspect(SkUiCoreStretch.Fill)).SetStrokeDashArray(4, 2);
            card.SetBackground(Colors.White).SetHeight(CardHeight);
            list.Add(card);
        }
        list.EndUpdating();
        return Scenarios.Scroll(Scenarios.Host(list));
    }

    private static PathF TicketGeometry()
    {
        var path = new PathF();
        ((Microsoft.Maui.Controls.Shapes.Geometry)new Microsoft.Maui.Controls.Shapes.PathGeometryConverter().ConvertFromInvariantString(Ticket)!).AppendPath(path);
        return path;
    }
}

/// <summary>1,000 drawn Core text fields (a spreadsheet-like page), against <see cref="CoreLabels"/>.</summary>
public sealed class CoreEntries : BenchScenario
{
    public override string Name => "core-entries";
    public override string Description => "1,000 SkUiCoreEntry (plain Latin text, no options) in a 2-column SkUiCoreGrid";

    public override View Build()
    {
        var grid = Scenarios.CoreGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var entry = new SkUiCoreEntry();
            entry.SetText($"Label {i:0000}");
            entry.SetFontSize(14);
            grid.Add(entry, i / 2, i % 2);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(Scenarios.Host(grid));
    }
}

/// <summary>Steady-state: every Core text field's text changes after the first frame (as a recalculated sheet).</summary>
public sealed class CoreEntriesUpdate : BenchScenario
{
    private int _round;

    public override string Name => "core-entries-update";
    public override string Description => "1,000 SkUiCoreEntry; update = change every field's text (re-layout + re-record)";

    public override View Build() => new CoreEntries().Build();

    public override Action<View>? Update => root =>
    {
        _round++;
        var grid = (SkUiCoreGrid)((SkUiCoreHost)((SkUiScrollView)root).Content!).Content!;
        grid.StartUpdating();
        var index = 0;
        foreach (var child in grid.Children)
            ((SkUiCoreEntry)child).SetText($"Value {index++ + _round:0000}");
        grid.EndUpdating();
    };
}

/// <summary>1,000 drawn SkUi text fields, against <see cref="SkUiLabels"/>.</summary>
public sealed class SkUiEntries : BenchScenario
{
    public override string Name => "skui-entries";
    public override string Description => "1,000 SkUiEntry (plain Latin text, no options) in a 2-column SkUiGrid";

    public override View Build()
    {
        var grid = Scenarios.SkUiGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var entry = new SkUiEntry { Text = $"Label {i:0000}", FontSize = 14 };
            Grid.SetRow(entry, i / 2);
            Grid.SetColumn(entry, i % 2);
            grid.Children.Add(entry);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(grid);
    }
}

/// <summary>Steady-state: every SkUi label changes text after the first frame.</summary>
public sealed class SkUiLabelsUpdate : BenchScenario
{
    private int _round;

    public override string Name => "skui-labels-update";
    public override string Description => "1,000 SkUiLabel; update = change every label's text (re-layout + re-record)";

    public override View Build() => new SkUiLabels().Build();

    public override Action<View>? Update => root =>
    {
        _round++;
        var grid = (SkUiGrid)((SkUiScrollView)root).Content!;
        grid.StartUpdating();
        var index = 0;
        foreach (var child in grid.Children)
            ((SkUiLabel)child).Text = $"Value {index++ + _round:0000}";
        grid.EndUpdating();
    };
}

/// <summary>
/// Text that fits its label (C3): shrink to fit with tightening on texts that fit, shrink a little, shrink a lot and do not
/// fit even at the minimum (about 190 DIPs a cell headless); update = new texts, fitted again. Libraries without the
/// options draw the same labels truncated, so a comparison with them is the cost of fitting.
/// </summary>
public static class FitTexts
{
    private static readonly string[] Tails = ["", " · express delivery", " · express delivery to Kraków, gate 4", " · express delivery to Kraków, gate 4, pick up before noon"];

    public static string Text(int index, int round, bool idle) => $"Order {(index + round) % 10000:0000}" + (idle ? "" : Tails[index % Tails.Length]);

    public static void Apply(object label)
    {
        BenchScenario.TrySetOption(label, "ShrinkToFit", true);
        BenchScenario.TrySetOption(label, "AllowsTightening", true);
    }
}

/// <summary>1,000 Core labels that shrink and tighten to fit (or, idle, already fit).</summary>
public sealed class CoreLabelsFit(bool idle = false) : BenchScenario
{
    private int _round;

    public override string Name => idle ? "core-labels-fit-idle" : "core-labels-fit";
    public override string Description => idle
        ? "1,000 SkUiCoreLabel with ShrinkToFit + AllowsTightening whose text fits; update = new texts (no-op without the options)"
        : "1,000 SkUiCoreLabel with ShrinkToFit + AllowsTightening, texts fitting to too long; update = new texts (no-op without the options)";

    public override View Build()
    {
        var grid = Scenarios.CoreGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var label = new SkUiCoreLabel();
            label.SetText(FitTexts.Text(i, 0, idle));
            label.SetFontSize(14);
            label.SetLineBreakMode(LineBreakMode.TailTruncation);
            FitTexts.Apply(label);
            grid.Add(label, i / 2, i % 2);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(Scenarios.Host(grid));
    }

    public override Action<View>? Update => root =>
    {
        _round++;
        var grid = (SkUiCoreGrid)((SkUiCoreHost)((SkUiScrollView)root).Content!).Content!;
        grid.StartUpdating();
        var index = 0;
        foreach (var child in grid.Children)
            ((SkUiCoreLabel)child).SetText(FitTexts.Text(index++, _round, idle));
        grid.EndUpdating();
    };
}

/// <summary>1,000 SkUi labels that shrink and tighten to fit.</summary>
public sealed class SkUiLabelsFit : BenchScenario
{
    private int _round;

    public override string Name => "skui-labels-fit";
    public override string Description => "1,000 SkUiLabel with ShrinkToFit + AllowsTightening, texts fitting to too long; update = new texts (no-op without the options)";

    public override View Build()
    {
        var grid = Scenarios.SkUiGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var label = new SkUiLabel { Text = FitTexts.Text(i, 0, idle: false), FontSize = 14, LineBreakMode = LineBreakMode.TailTruncation };
            FitTexts.Apply(label);
            Grid.SetRow(label, i / 2);
            Grid.SetColumn(label, i % 2);
            grid.Children.Add(label);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(grid);
    }

    public override Action<View>? Update => root =>
    {
        _round++;
        var grid = (SkUiGrid)((SkUiScrollView)root).Content!;
        grid.StartUpdating();
        var index = 0;
        foreach (var child in grid.Children)
            ((SkUiLabel)child).Text = FitTexts.Text(index++, _round, idle: false);
        grid.EndUpdating();
    };
}

/// <summary>1,000 Core labels whose numbers grow to fill their cells (36 DIPs high).</summary>
public sealed class CoreLabelsGrow : BenchScenario
{
    private int _round;

    public override string Name => "core-labels-grow";
    public override string Description => "1,000 SkUiCoreLabel with GrowToFill (up to 3x) filling their cells; update = new numbers (no-op without the options)";

    private static string Number(int index, int round) => $"{(index * 37 + round) % 100000:N0}";

    public override View Build()
    {
        var grid = Scenarios.CoreGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var label = new SkUiCoreLabel();
            label.SetText(Number(i, 0));
            label.SetFontSize(14);
            label.SetLineBreakMode(LineBreakMode.NoWrap);
            TrySetOption(label, "GrowToFill", true);
            TrySetOption(label, "MaximumFontScale", 3d);
            grid.Add(label, i / 2, i % 2);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(Scenarios.Host(grid));
    }

    public override Action<View>? Update => root =>
    {
        _round++;
        var grid = (SkUiCoreGrid)((SkUiCoreHost)((SkUiScrollView)root).Content!).Content!;
        grid.StartUpdating();
        var index = 0;
        foreach (var child in grid.Children)
            ((SkUiCoreLabel)child).SetText(Number(index++, _round));
        grid.EndUpdating();
    };
}

/// <summary>Render-thread scrolling of a long list.</summary>
public sealed class ScrollFling : BenchScenario
{
    public override string Name => "scroll-fling";
    public override string Description => "400 SkUiButton in a scroll view; motion = animated scroll towards the end (render-thread frame stats)";
    public override bool DeviceOnly => true;

    public override View Build()
    {
        var stack = new SkUiVerticalStackLayout { Spacing = 4, Padding = new Thickness(8) };
        for (var i = 0; i < 400; i++)
            stack.Children.Add(new SkUiButton { Text = $"Row {i:000}", HeightRequest = 44 });
        return Scenarios.Scroll(stack);
    }

    public override Func<View, IDisposable?>? Motion => root =>
    {
        var scroll = (SkUiScrollView)root;
        // Longer than MotionDuration so the whole sampling window is in motion. AnimateScrollTo (render-thread
        // animation) is looked up by reflection so older libraries fall back to the UI-thread ScrollToAsync.
        var duration = MotionDuration + TimeSpan.FromSeconds(0.5);
        var animate = typeof(SkUiScrollView).GetMethod("AnimateScrollTo", [typeof(double), typeof(double), typeof(TimeSpan)]);
        if (animate is not null)
            return animate.Invoke(scroll, [0d, scroll.ContentSize.Height, duration]) as IDisposable;
        _ = scroll.ScrollToAsync(0, scroll.ContentSize.Height, true);
        return null;
    };
}

/// <summary>
/// The Effects stress page's text-shadow row (1.14 B2): 400 cards whose bold title casts a shadow (black, offset 1, 2,
/// radius 3, 35 %), scrolled at the page's speed (the whole list in 6 s, about 67 cards per second); <c>-none</c> is the
/// same list without shadows, the reference. Device only: GPU surfaces draw text shadows from the glyphs.
/// </summary>
public sealed class TextShadowScroll(bool shadows) : BenchScenario
{
    private const int Cards = 400;
    private static readonly Color Ink = Color.FromArgb("#1F2937");
    private static readonly Color Caption = Color.FromArgb("#6B7280");
    private static readonly Color[] AvatarColors = [Color.FromArgb("#0EA5E9"), Color.FromArgb("#22C55E"), Color.FromArgb("#0F766E"), Color.FromArgb("#B45309")];

    public override string Name => shadows ? "text-shadow-scroll" : "text-shadow-scroll-none";
    public override string Description =>
        $"{Cards} cards (avatar, title, subtitle), {(shadows ? "a shadow on each title" : "no shadows (reference)")}; motion = the list scrolled at 67 cards per second";
    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(4);

    public override View Build() => Scenarios.Scroll(CardList(Cards, shadows));

    /// <summary>The cards (avatar, title, subtitle) in a stack, with or without a shadow on each title.</summary>
    internal static SkUiVerticalStackLayout CardList(int cards, bool shadows)
    {
        var list = new SkUiVerticalStackLayout { Spacing = 10, Padding = new Thickness(16, 12, 16, 24) };
        list.StartUpdating();
        for (var index = 0; index < cards; index++)
        {
            var title = new SkUiLabel { Text = $"Order {index + 1:0000}", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Ink };
            if (shadows)
                title.Shadow = new Shadow { Brush = Colors.Black, Offset = new Point(1, 2), Radius = 3, Opacity = 0.35f };
            list.Children.Add(new SkUiBorder
            {
                HeightRequest = 72, Padding = new Thickness(14, 0), Background = Colors.White, Stroke = Color.FromArgb("#D1D5DB"), StrokeThickness = 1,
                Content = new SkUiHorizontalStackLayout
                {
                    Spacing = 12,
                    Children =
                    {
                        new SkUiBox { Color = AvatarColors[index % AvatarColors.Length], WidthRequest = 40, HeightRequest = 40, VerticalOptions = LayoutOptions.Center },
                        new SkUiVerticalStackLayout
                        {
                            VerticalOptions = LayoutOptions.Center,
                            Children = { title, new SkUiLabel { Text = "Shipped · 3 items", FontSize = 13, TextColor = Caption } }
                        }
                    }
                }
            });
        }
        list.EndUpdating();
        return list;
    }

    public override Func<View, IDisposable?>? Motion => root => ScrollToEnd((SkUiScrollView)root);

    /// <summary>Scrolls <paramref name="scroll"/> to its end in 6 s on the render thread.</summary>
    internal static IDisposable? ScrollToEnd(SkUiScrollView scroll)
    {
        var target = Math.Max(0, scroll.ContentSize.Height - scroll.Height);
        var animate = typeof(SkUiScrollView).GetMethod("AnimateScrollTo", [typeof(double), typeof(double), typeof(TimeSpan)]);
        return animate?.Invoke(scroll, [0d, target, TimeSpan.FromSeconds(6)]) as IDisposable;
    }
}

/// <summary>
/// Backdrop blur (1.21 phase B): the text-shadow scenario's cards without shadows, scrolling under an 88 DIP bar that blurs them
/// (<c>BackdropBlurRadius</c> 20, a 55 % white tint, a title). Builds where the members are missing (a baseline before 1.21): the bar
/// is then a plain title over the cards, which is the reference.
/// </summary>
public sealed class BackdropBlurScroll : BenchScenario
{
    private const int Cards = 400;

    public override string Name => "backdrop-blur-scroll";
    public override string Description => $"{Cards} cards scrolling under a blurred bar (radius 20, translucent tint); motion = the list scrolled at 67 cards per second";
    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(4);

    public override View Build()
    {
        var bar = new SkUiBorder
        {
            HeightRequest = 88, VerticalOptions = LayoutOptions.Start, InputTransparent = true, StrokeThickness = 0, Padding = new Thickness(16, 0),
            Content = new SkUiLabel { Text = "Orders", FontSize = 20, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }
        };
        TrySet(bar, "BackdropBlurRadius", 20d);
        TrySet(bar, "BackdropTint", Color.FromRgba(255, 255, 255, 0.55));
        return new SkUiGrid { Children = { Scenarios.Scroll(TextShadowScroll.CardList(Cards, shadows: false)), bar } };
    }

    public override Func<View, IDisposable?>? Motion => root => TextShadowScroll.ScrollToEnd((SkUiScrollView)((SkUiGrid)root).Children[0]);
}

/// <summary>
/// Shared parts of the 1.14 B4 device checks (the verification backlog's "feel and frame time" of list controls): a card row
/// as an item template, and a motion that repeats a step on the UI thread.
/// </summary>
internal static class DeviceChecks
{
    private static readonly Color Ink = Color.FromArgb("#1F2937");
    private static readonly Color Caption = Color.FromArgb("#6B7280");
    private static readonly Color Line = Color.FromArgb("#D1D5DB");
    private static readonly Color[] Accents = [Color.FromArgb("#0EA5E9"), Color.FromArgb("#22C55E"), Color.FromArgb("#0F766E"), Color.FromArgb("#B45309")];

    /// <summary>A bordered card (accent box, title, subtitle) that shows its <c>int</c> binding context; 56 to 80 DIPs tall.</summary>
    public static SkUiView Card()
    {
        var accent = new SkUiBox { WidthRequest = 36, HeightRequest = 36, CornerRadius = 18, VerticalOptions = LayoutOptions.Center };
        var title = new SkUiLabel { FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Ink };
        var subtitle = new SkUiLabel { FontSize = 13, TextColor = Caption };
        var card = new SkUiBorder
        {
            Background = Colors.White, Stroke = Line, StrokeThickness = 1, Padding = new Thickness(12, 0), Margin = new Thickness(8, 2),
            Content = new SkUiHorizontalStackLayout
            {
                Spacing = 12,
                Children = { accent, new SkUiVerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { title, subtitle } } }
            }
        };
        card.BindingContextChanged += (_, _) =>
        {
            if (card.BindingContext is not int index)
                return;
            accent.Color = Accents[index % Accents.Length];
            title.Text = $"Item {index:00000}";
            subtitle.Text = index % 3 == 0 ? "Shipped · 3 items" : "Waiting for pickup";
            card.HeightRequest = 56 + index % 3 * 12;
        };
        return card;
    }

    /// <summary>Runs <paramref name="step"/> (with its count, from 0) every <paramref name="interval"/> until the handle is disposed.</summary>
    public static IDisposable Repeat(View root, TimeSpan interval, Action<int> step)
    {
        var count = 0;
        step(count++);
        var timer = root.Dispatcher.CreateTimer();
        timer.Interval = interval;
        timer.Tick += OnTick;
        timer.Start();
        return new Repeating(timer, OnTick);

        void OnTick(object? sender, EventArgs args) => step(count++);
    }

    /// <summary>Stops the timer and lets go of the step at once: until its next tick, a stopped timer on iOS would keep the scenario's root alive past its iteration.</summary>
    private sealed class Repeating(IDispatcherTimer timer, EventHandler tick) : IDisposable
    {
        public void Dispose()
        {
            timer.Stop();
            timer.Tick -= tick;
        }
    }
}

/// <summary>A collection view over 10,000 cards flung at the fastest fling (1.14 B4): frame time, allocations and the heap it keeps.</summary>
public sealed class CollectionFling : BenchScenario
{
    public override string Name => "collection-fling";
    public override string Description => "SkUiCollectionView over 10,000 cards (box, two labels; recycled); motion = a fling at the fastest velocity";
    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(3);

    // Release builds trim: keep the reflected scroll controller and its fling.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.NonPublicProperties, typeof(SkUiCollectionView))]
    [System.Diagnostics.CodeAnalysis.DynamicDependency("StartFling", "MauiSkiaUi.SkUiScrollController", "MauiSkiaUi")]
    public override View Build() => new SkUiCollectionView
    {
        Background = Colors.White,
        ItemsSource = Enumerable.Range(0, 10_000).ToList(),
        ItemTemplate = new DataTemplate(DeviceChecks.Card)
    };

    public override Func<View, IDisposable?>? Motion => root =>
    {
        // A fling, as a finger's; the scroll controller is internal, so it is reached by reflection.
        var list = (SkUiCollectionView)root;
        var controller = typeof(SkUiCollectionView).GetProperty("Controller", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(list);
        var fling = controller?.GetType().GetMethod("StartFling", [typeof(Point)]);
        if (fling is not null)
            fling.Invoke(controller, [new Point(0, SkUiGestureSettings.FlingMaximumVelocity)]);
        else
            _ = list.ScrollToAsync(10_000 * 60, animated: true);
        return null;
    };
}

/// <summary>A virtual stack layout in a scroll view over 10,000 cards, scrolled towards the end (1.14 B4).</summary>
public sealed class VirtualStackFling : BenchScenario
{
    public override string Name => "virtual-stack-fling";
    public override string Description => "SkUiVirtualVerticalStackLayout in an SkUiScrollView over 10,000 cards (recycled); motion = animated scroll towards the end";
    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(3);

    public override View Build() => Scenarios.Scroll(new SkUiVirtualVerticalStackLayout
    {
        ItemsSource = Enumerable.Range(0, 10_000).ToList(),
        ItemTemplate = new DataTemplate(DeviceChecks.Card)
    });

    public override Func<View, IDisposable?>? Motion => root =>
    {
        var scroll = (SkUiScrollView)root;
        return scroll.AnimateScrollTo(0, scroll.ContentSize.Height, MotionDuration + TimeSpan.FromSeconds(0.5));
    };
}

/// <summary>A carousel of 30 cards moved one card on every 400 ms with its animation (1.14 B4).</summary>
public sealed class CarouselSwipe : BenchScenario
{
    public override string Name => "carousel-swipe";
    public override string Description => "SkUiCarouselView of 30 cards (280 DIPs wide, peeking); motion = the next card every 400 ms, animated";
    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(3);

    public override View Build() => new SkUiCarouselView
    {
        Background = Colors.White, HeightRequest = 220, ItemExtent = 280,
        ItemsSource = Enumerable.Range(0, 30).ToList(),
        ItemTemplate = new DataTemplate(DeviceChecks.Card)
    };

    public override Func<View, IDisposable?>? Motion => root =>
        DeviceChecks.Repeat(root, TimeSpan.FromMilliseconds(400), step => ((SkUiCarouselView)root).ScrollTo((step + 1) % 30, animate: true));
}

/// <summary>
/// Carousels on a page, headless (1.17 C1): building, laying out and recording a dozen carousels, and moving each to its next
/// card, which realizes, recycles and rebinds item views and moves a looping strip. What the carousel engine costs.
/// </summary>
public sealed class Carousels : BenchScenario
{
    private const int Count = 12;
    private const int Items = 30;

    public override string Name => "carousels";
    public override string Description => $"{Count} SkUiCarouselViews of {Items} cards in a scroll view (filling and peeking, several in view, looping with cover flow); update = each moved to its next card, not animated";

    public override View Build()
    {
        var stack = new SkUiVerticalStackLayout { Spacing = 8 };
        for (var index = 0; index < Count; index++)
        {
            var carousel = new SkUiCarouselView
            {
                HeightRequest = 120, IsScrollAnimated = false, Loop = index % 2 == 0,
                ItemsSource = Enumerable.Range(0, Items).ToList(),
                ItemTemplate = new DataTemplate(DeviceChecks.Card)
            };
            switch (index % 3)
            {
                case 0:
                    carousel.PeekAreaInsets = new Thickness(40, 0);
                    carousel.ItemSpacing = 8;
                    break;
                case 1:
                    carousel.ItemExtent = 140;
                    carousel.SnapPointsAlignment = SnapPointsAlignment.Start;
                    break;
                default:
                    carousel.ItemExtent = 180;
                    carousel.ItemEffect = new SkUiCoverFlowEffect();
                    break;
            }
            stack.Children.Add(carousel);
        }
        return Scenarios.Scroll(stack);
    }

    public override Action<View>? Update => root =>
    {
        foreach (var child in ((SkUiVerticalStackLayout)((SkUiScrollView)root).Content!).Children)
            if (child is SkUiCarouselView carousel)
                carousel.Position = (carousel.Position + 1) % Items;
    };
}

/// <summary>
/// The carousels scenario on Core (1.17 C5): 12 SkUiCoreCarouselViews of 30 cards in one host. Built through reflection, so
/// a baseline commit without the Core carousel still compiles; there it builds an empty host and moves nothing.
/// </summary>
public sealed class CoreCarousels : BenchScenario
{
    private const int Count = 12;
    private const int Items = 30;
    private static readonly Type? CarouselType = Type.GetType("MauiSkiaUi.Core.SkUiCoreCarouselView, MauiSkiaUi");

    public override string Name => "core-carousels";
    public override string Description => $"{Count} SkUiCoreCarouselViews of {Items} cards in one host in a scroll view (as carousels); update = each moved to its next card, not animated";

    public override View Build()
    {
        var stack = new SkUiCoreVerticalStackLayout().SetSpacing(8);
        if (CarouselType is { } type)
        {
            var factory = type.GetMethod("SetItemFactory")!;
            Func<object?, SkUiCoreNode> create = static _ => Card();
            Action<SkUiCoreNode, object?> bind = static (node, item) => Bind(node, item);
            for (var index = 0; index < Count; index++)
            {
                var carousel = (SkUiCoreNode)Activator.CreateInstance(type)!;
                carousel.SetHeight(120);
                TrySet(carousel, "IsScrollAnimated", false);
                TrySet(carousel, "Loop", index % 2 == 0);
                TrySet(carousel, "ItemsSource", Enumerable.Range(0, Items).ToList());
                factory.Invoke(carousel, [create, bind, null]);
                switch (index % 3)
                {
                    case 0:
                        TrySet(carousel, "PeekAreaInsets", new Thickness(40, 0));
                        TrySet(carousel, "ItemSpacing", 8d);
                        break;
                    case 1:
                        TrySet(carousel, "ItemExtent", 140d);
                        TrySet(carousel, "SnapPointsAlignment", SnapPointsAlignment.Start);
                        break;
                    default:
                        TrySet(carousel, "ItemExtent", 180d);
                        TrySet(carousel, "ItemEffect", new SkUiCoverFlowEffect());
                        break;
                }
                stack.Add(carousel);
            }
        }
        return Scenarios.Scroll(new SkUiCoreHost().SetContent(stack));
    }

    internal static SkUiCoreNode Card()
    {
        var card = new SkUiCoreBorder().SetBackgroundColor(Colors.White).SetCornerRadius(8);
        card.SetMargin(new Thickness(8, 2));
        card.SetPadding(new Thickness(12, 0));
        var row = new SkUiCoreHorizontalStackLayout().SetSpacing(12);
        row.Add(new SkUiCoreBox().SetColor(Colors.SteelBlue).SetCornerRadius(18).SetWidth(36).SetHeight(36));
        row.Add(new SkUiCoreLabel().SetFontSize(15).SetVerticalTextAlignment(TextAlignment.Center));
        card.SetContent(row);
        return card;
    }

    internal static void Bind(SkUiCoreNode node, object? item)
    {
        if (node is SkUiCoreBorder { Content: SkUiCorePanel { Children: [_, SkUiCoreLabel label] } })
            label.SetText($"Card {item}");
    }

    public override Action<View>? Update => root =>
    {
        if (CarouselType is null)
        {
            ((SkUiScrollView)root).Content = new SkUiCoreHost().SetContent(new SkUiCoreVerticalStackLayout());
            return;
        }
        var stack = (SkUiCorePanel)((SkUiCoreHost)((SkUiScrollView)root).Content!).Content!;
        var position = CarouselType.GetProperty("Position")!;
        foreach (var child in stack.Children)
            position.SetValue(child, ((int)position.GetValue(child)! + 1) % Items);
    };
}

/// <summary>20 swipe view rows, one opened and the one before closed every 200 ms, alternating sides (1.14 B4).</summary>
public sealed class SwipeRows : BenchScenario
{
    private const int Rows = 20;

    public override string Name => "swipe-rows";
    public override string Description => $"{Rows} SkUiSwipeView card rows (two items per side) in a scroll view; motion = a row opened and the one before closed every 200 ms, animated";
    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(3);

    public override View Build()
    {
        var stack = new SkUiVerticalStackLayout();
        for (var index = 0; index < Rows; index++)
        {
            var card = DeviceChecks.Card();
            card.BindingContext = index;
            stack.Children.Add(new SkUiSwipeView
            {
                Content = card,
                LeftItems = [new SwipeItem { Text = "Pin", BackgroundColor = Colors.SteelBlue }, new SwipeItem { Text = "Read", BackgroundColor = Colors.SeaGreen }],
                RightItems = [new SwipeItem { Text = "Mute", BackgroundColor = Colors.Gray }, new SwipeItem { Text = "Delete", BackgroundColor = Colors.IndianRed }]
            });
        }
        return Scenarios.Scroll(stack);
    }

    public override Func<View, IDisposable?>? Motion => root =>
    {
        var rows = ((SkUiVerticalStackLayout)((SkUiScrollView)root).Content!).Children.Cast<SkUiSwipeView>().ToArray();
        return DeviceChecks.Repeat(root, TimeSpan.FromMilliseconds(200), step =>
        {
            // The rows on screen: the first eight.
            rows[(step + 7) % 8].Close();
            rows[step % 8].Open(step % 2 == 0 ? OpenSwipeItem.LeftItems : OpenSwipeItem.RightItems);
        });
    };
}

/// <summary>A refresh view refreshing over a list of 40 cards: the indicator spins while the window lasts (1.14 B4).</summary>
public sealed class RefreshSpinning : BenchScenario
{
    public override string Name => "refresh-spinning";
    public override string Description => "SkUiRefreshView over an SkUiScrollView of 40 cards; motion = IsRefreshing (the indicator spinning) for the window";
    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(3);

    public override View Build()
    {
        var stack = new SkUiVerticalStackLayout();
        for (var index = 0; index < 40; index++)
        {
            var card = DeviceChecks.Card();
            card.BindingContext = index;
            stack.Children.Add(card);
        }
        return new SkUiRefreshView { Background = Colors.White, Content = Scenarios.Scroll(stack) };
    }

    public override Func<View, IDisposable?>? Motion => root =>
    {
        var refresh = (SkUiRefreshView)root;
        refresh.IsRefreshing = true;
        return new Stop(refresh);
    };

    private sealed class Stop(SkUiRefreshView refresh) : IDisposable
    {
        public void Dispose() => refresh.IsRefreshing = false;
    }
}

/// <summary>A scrolling list of 120 rows, each its own shimmering skeleton (1.14 B4): the waves while the list moves.</summary>
public sealed class ShimmerListScroll : BenchScenario
{
    private const int Rows = 120;

    public override string Name => "shimmer-list-scroll";
    public override string Description => $"{Rows} rows in a scroll view, each an SkUiShimmer showing Core bones (avatar, two bars); motion = animated scroll towards the end";
    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(3);

    public override View Build()
    {
        var stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
        for (var index = 0; index < Rows; index++)
            stack.Children.Add(new SkUiShimmer
            {
                HeightRequest = 48,
                SkeletonContent = new SkUiCoreHost().SetContent(new SkUiCoreHorizontalStackLayout { Spacing = 10 }
                    .Add(new SkUiCoreBox { Color = Colors.Black, CornerRadius = 20, Width = 40, Height = 40 })
                    .Add(new SkUiCoreVerticalStackLayout { Spacing = 6, VerticalAlignment = LayoutAlignment.Center }
                        .Add(new SkUiCoreBox { Color = Colors.Black, CornerRadius = 4, Width = 160 + index % 3 * 30, Height = 12 })
                        .Add(new SkUiCoreBox { Color = Colors.Black, CornerRadius = 4, Width = 100, Height = 10 })))
            });
        return Scenarios.Scroll(stack);
    }

    public override Func<View, IDisposable?>? Motion => root =>
    {
        var scroll = (SkUiScrollView)root;
        return scroll.AnimateScrollTo(0, scroll.ContentSize.Height, MotionDuration + TimeSpan.FromSeconds(0.5));
    };
}

/// <summary>
/// 20 hosted native entries (<c>SkUiMauiContentView</c>) among 80 drawn rows in a scroll view, scrolled to the end: what
/// the overlay bookkeeping costs per frame while a drawn scroller moves (1.14 B3). <see cref="Drawn"/> puts a drawn box
/// of the same size where each native view is (the reference); <see cref="Auto"/> is the default mode (snapshots while
/// scrolling on Android and Windows, live on Apple), <see cref="Live"/> repositions the native views every frame.
/// </summary>
public sealed class HostedScroll(string mode) : BenchScenario
{
    public const string Drawn = "drawn";
    public const string Auto = "auto";
    public const string Live = "live";
    private const int Hosts = 20;
    private const int RowsPerHost = 4;

    public override string Name => "hosted-scroll-" + mode;
    public override string Description => mode == Drawn
        ? $"{Hosts} drawn boxes among {Hosts * RowsPerHost} SkUiButton rows in a scroll view (reference for hosted-scroll-*); motion = animated scroll to the end"
        : $"{Hosts} SkUiMauiContentView (native Entry, ScrollMode {(mode == Live ? "Live" : "Auto")}) among {Hosts * RowsPerHost} SkUiButton rows; motion = animated scroll to the end";
    public override bool DeviceOnly => true;

    public override View Build()
    {
        var stack = new SkUiVerticalStackLayout { Spacing = 4, Padding = new Thickness(8) };
        for (var host = 0; host < Hosts; host++)
        {
            for (var row = 0; row < RowsPerHost; row++)
                stack.Children.Add(new SkUiButton { Text = $"Row {host * RowsPerHost + row:000}", HeightRequest = 44 });
            if (mode == Drawn)
            {
                stack.Children.Add(new SkUiBox { HeightRequest = 44, Color = Colors.LightGray });
                continue;
            }
            var hosted = new SkUiMauiContentView { HeightRequest = 44, Content = new Entry { Text = $"Native {host:00}" } };
            if (mode == Live)
                TrySetOption(hosted, "ScrollMode", "Live");
            stack.Children.Add(hosted);
        }
        return Scenarios.Scroll(stack);
    }

    public override Func<View, IDisposable?>? Motion => root =>
    {
        var scroll = (SkUiScrollView)root;
        var duration = MotionDuration + TimeSpan.FromSeconds(0.5);
        var animate = typeof(SkUiScrollView).GetMethod("AnimateScrollTo", [typeof(double), typeof(double), typeof(TimeSpan)]);
        if (animate is not null)
            return animate.Invoke(scroll, [0d, scroll.ContentSize.Height, duration]) as IDisposable;
        _ = scroll.ScrollToAsync(0, scroll.ContentSize.Height, true);
        return null;
    };
}

/// <summary>A long virtualized list: only the rows near the viewport exist (FR-21).</summary>
public sealed class VirtualListFling : BenchScenario
{
    public override string Name => "virtual-fling";
    public override string Description => "SkUiVirtualScrollView over 10,000 rows of different heights (template SkUiButton, recycled); motion = animated scroll towards the end";

    // Release builds trim: keep the reflected list's constructor and properties.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors
        | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, "MauiSkiaUi.SkUiVirtualScrollView", "MauiSkiaUi")]
    public override View Build()
    {
        // Created by name: baseline commits without virtual lists build an empty scroll view instead.
        var type = typeof(SkUiScrollView).Assembly.GetType("MauiSkiaUi.SkUiVirtualScrollView");
        if (type is null)
            return Scenarios.Scroll(new SkUiVerticalStackLayout());
        var list = (SkUiScrollView)Activator.CreateInstance(type)!;
        list.Background = Colors.White;
        TrySet(list, "ItemsSource", Enumerable.Range(0, 10_000).ToList());
        TrySet(list, "ItemSpacing", 4d);
        TrySet(list, "Spacing", 4d); // the name before ItemSpacing, for baselines built from older commits
        TrySet(list, "ItemTemplate", new DataTemplate(() => new Row()));
        return list;
    }

    public override Func<View, IDisposable?>? Motion => root =>
    {
        var scroll = (SkUiScrollView)root;
        return scroll.AnimateScrollTo(0, scroll.ContentSize.Height, MotionDuration + TimeSpan.FromSeconds(0.5));
    };

    private sealed class Row : SkUiButton
    {
        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is not int index)
                return;
            Text = $"Row {index:00000}";
            HeightRequest = 40 + index % 3 * 12;
        }
    }
}

/// <summary>
/// A shown collection view changing its items (1.10 C4): with <c>AnimatesItemChanges</c> off the changes must cost what they
/// did before; on, the glides and fades run on the render thread, so the update's UI cost is what to watch.
/// </summary>
public sealed class CollectionChanges(bool animated) : BenchScenario
{
    public override string Name => animated ? "collection-changes-animated" : "collection-changes";
    public override string Description => animated
        ? "SkUiCollectionView over 1,000 rows with AnimatesItemChanges (none before 1.10); update = 10 inserts, 10 removes and a move in view, animated"
        : "SkUiCollectionView over 1,000 rows; update = 10 inserts, 10 removes and a move in view, not animated";

    public override View Build()
    {
        var list = new SkUiCollectionView
        {
            Background = Colors.White,
            ItemsSource = new System.Collections.ObjectModel.ObservableCollection<int>(Enumerable.Range(0, 1000)),
            ItemTemplate = new DataTemplate(() => new SkUiBox { HeightRequest = 44, Color = Colors.LightGray, Margin = new Thickness(0, 0, 0, 2) })
        };
        if (animated)
            TrySet(list, "AnimatesItemChanges", true);
        return list;
    }

    // Inserted values never repeat: equal items in one list would be a case of their own.
    private int _nextValue = 10_000;

    public override Action<View>? Update => root =>
    {
        var items = (System.Collections.ObjectModel.ObservableCollection<int>)((SkUiCollectionView)root).ItemsSource!;
        for (var index = 0; index < 10; index++)
        {
            items.Insert(2 + index, _nextValue++);
            items.RemoveAt(20);
        }
        items.Move(3, 12);
    };
}

/// <summary>A long collection view with MAUI's items layout and snap points (1.2: V1, V4); snapping must cost nothing while it scrolls.</summary>
public sealed class CollectionSnapFling : BenchScenario
{
    public override string Name => "collection-snap-fling";
    public override string Description => "SkUiCollectionView over 10,000 rows of different heights with a LinearItemsLayout snapping to rows (none before 1.2); motion = a fling that ends snapped to a row";

    // Release builds trim: keep the reflected scroll controller and its fling.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.NonPublicProperties, typeof(SkUiCollectionView))]
    [System.Diagnostics.CodeAnalysis.DynamicDependency("StartFling", "MauiSkiaUi.SkUiScrollController", "MauiSkiaUi")]
    public override View Build()
    {
        var list = new SkUiCollectionView
        {
            Background = Colors.White,
            ItemsSource = Enumerable.Range(0, 10_000).ToList(),
            ItemTemplate = new DataTemplate(() => new Row())
        };
        // Baselines without ItemsLayout (before 1.2) scroll the same list without snap points.
        TrySet(list, "ItemsLayout", new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
        {
            ItemSpacing = 4,
            SnapPointsType = SnapPointsType.Mandatory,
            SnapPointsAlignment = SnapPointsAlignment.Start
        });
        return list;
    }

    public override Func<View, IDisposable?>? Motion => root =>
    {
        // A fling, as a finger's: snap points apply to flings, drags and wheel steps, never to an animated ScrollToAsync.
        // The scroll controller is internal, so it is reached by reflection; a baseline without it scrolls instead.
        var list = (SkUiCollectionView)root;
        var controller = typeof(SkUiCollectionView).GetProperty("Controller", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(list);
        var fling = controller?.GetType().GetMethod("StartFling", [typeof(Point)]);
        if (fling is not null)
            fling.Invoke(controller, [new Point(0, SkUiGestureSettings.FlingMaximumVelocity)]);
        else
            _ = list.ScrollToAsync(10_000 * 50, animated: true);
        return null;
    };

    private sealed class Row : SkUiButton
    {
        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is not int index)
                return;
            Text = $"Row {index:00000}";
            HeightRequest = 40 + index % 3 * 12;
        }
    }
}

/// <summary>Many activity indicators spinning (content spin on the render thread).</summary>
public sealed class Spinners : BenchScenario
{
    public override string Name => "spinners";
    public override string Description => "120 SkUiActivityIndicator running; motion = sample their animation (render-thread frame stats)";
    public override bool DeviceOnly => true;

    public override View Build()
    {
        var grid = new SkUiGrid { Padding = new Thickness(8) };
        grid.ColumnDefinitions = new ColumnDefinitionCollection(Enumerable.Range(0, 6).Select(_ => new ColumnDefinition(GridLength.Star)).ToArray());
        grid.RowDefinitions = new RowDefinitionCollection(Enumerable.Range(0, 20).Select(_ => new RowDefinition(new GridLength(44))).ToArray());
        for (var i = 0; i < 120; i++)
        {
            var spinner = new SkUiActivityIndicator { IsRunning = true, WidthRequest = 32, HeightRequest = 32 };
            Grid.SetRow(spinner, i / 6);
            Grid.SetColumn(spinner, i % 6);
            grid.Children.Add(spinner);
        }
        return new SkUiContentView { Background = Colors.White, Content = grid };
    }

    public override Func<View, IDisposable?>? Motion => _ => null;
}

/// <summary>
/// 1,000 steppers in a two-column grid: look-drawn chrome (fill, pressed tints, outline, divider, glyphs). The update toggles
/// <c>IsEnabled</c>, so every stepper re-records its chrome (1.14 A4: shared scratch paints).
/// </summary>
public sealed class Steppers : BenchScenario
{
    public override string Name => "skui-steppers";
    public override string Description => "1,000 SkUiStepper in a 2-column grid; update = toggle IsEnabled (re-records the chrome)";

    public override View Build()
    {
        var grid = Scenarios.SkUiGrid(Scenarios.Count);
        grid.StartUpdating();
        for (var i = 0; i < Scenarios.Count; i++)
        {
            var stepper = new SkUiStepper { Value = i % 10, Maximum = 10 };
            Grid.SetRow(stepper, i / 2);
            Grid.SetColumn(stepper, i % 2);
            grid.Children.Add(stepper);
        }
        grid.EndUpdating();
        return Scenarios.Scroll(grid);
    }

    public override Action<View>? Update => root =>
    {
        var grid = (SkUiGrid)((SkUiScrollView)root).Content!;
        grid.StartUpdating();
        foreach (var child in grid.Children)
            ((SkUiStepper)child).IsEnabled = !((SkUiStepper)child).IsEnabled;
        grid.EndUpdating();
    };
}

/// <summary>Reference point: the same label grid with native MAUI controls.</summary>
public sealed class NativeLabels : BenchScenario
{
    public override string Name => "native-labels";
    public override string Description => "Reference: 1,000 native MAUI Label in a MAUI Grid + ScrollView";
    public override bool DeviceOnly => true;

    public override View Build()
    {
        var grid = new Grid { Padding = new Thickness(8), RowSpacing = 4, ColumnSpacing = 4 };
        grid.ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star));
        for (var r = 0; r < Scenarios.Count / 2; r++)
            grid.RowDefinitions.Add(new RowDefinition(new GridLength(36)));
        for (var i = 0; i < Scenarios.Count; i++)
            grid.Add(new Label { Text = $"Label {i:0000}", FontSize = 14 }, i % 2, i / 2);
        return new ScrollView { Content = grid };
    }
}

/// <summary>
/// State-change transitions (FR-26): switches and check boxes re-toggled every 120 ms, so transitions (UI-thread clock,
/// one re-recorded picture per animating control per frame) run through the whole sampling window. The busy variant
/// also blocks the UI thread for 25 ms every 100 ms, like an app doing work while the user taps.
/// </summary>
public sealed class ToggleTransitions(bool busy = false) : BenchScenario
{
    public override string Name => busy ? "toggle-transitions-busy" : "toggle-transitions";
    public override string Description => busy
        ? "48 SkUiSwitch + 48 SkUiCheckBox re-toggled every 120 ms while the UI thread is blocked 25 ms every 100 ms"
        : "48 SkUiSwitch + 48 SkUiCheckBox re-toggled every 120 ms; motion = their transitions (frame stats)";
    public override bool DeviceOnly => true;

    public override View Build()
    {
        var grid = new SkUiGrid { Padding = new Thickness(8), RowSpacing = 6, ColumnSpacing = 6 };
        grid.ColumnDefinitions = new ColumnDefinitionCollection(Enumerable.Range(0, 6).Select(_ => new ColumnDefinition(GridLength.Star)).ToArray());
        grid.RowDefinitions = new RowDefinitionCollection(Enumerable.Range(0, 16).Select(_ => new RowDefinition(new GridLength(36))).ToArray());
        for (var i = 0; i < 96; i++)
        {
            SkUiView toggle = i % 2 == 0 ? new SkUiSwitch() : new SkUiCheckBox();
            Grid.SetRow(toggle, i / 6);
            Grid.SetColumn(toggle, i % 6);
            grid.Children.Add(toggle);
        }
        return new SkUiContentView { Background = Colors.White, Content = grid };
    }

    public override Func<View, IDisposable?>? Motion => root =>
    {
        var toggles = root.GetVisualTreeDescendants().OfType<SkUiToggleControl>().ToList();
        void ToggleAll()
        {
            foreach (var toggle in toggles)
                toggle.IsChecked = !toggle.IsChecked;
        }
        ToggleAll();
        var toggleTimer = root.Dispatcher.CreateTimer();
        toggleTimer.Interval = TimeSpan.FromMilliseconds(120);
        toggleTimer.Tick += (_, _) => ToggleAll();
        toggleTimer.Start();
        IDispatcherTimer? busyTimer = null;
        if (busy)
        {
            busyTimer = root.Dispatcher.CreateTimer();
            busyTimer.Interval = TimeSpan.FromMilliseconds(100);
            busyTimer.Tick += (_, _) => Thread.Sleep(25);
            busyTimer.Start();
        }
        return new Stop(() =>
        {
            toggleTimer.Stop();
            busyTimer?.Stop();
        });
    };

    private sealed class Stop(Action stop) : IDisposable
    {
        public void Dispose() => stop();
    }
}

/// <summary>
/// Bordered expanders three levels deep (12 sections, controls in each level) in a scroll view, as on the demo's nested
/// expander page. Motion: three sections expand and collapse continuously (300 ms animation, the height of everything
/// below follows every frame), or with <c>scroll</c> everything is expanded and the view scrolls. <c>SkUiExpander</c> is
/// created by reflection so the catalog builds against libraries without it (they get plain stacks and no animation).
/// </summary>
/// Variants (cost breakdown): <c>noshadow</c> without card shadows, <c>square</c> with square corners (rectangular
/// clips), <c>plain</c> without borders.
public sealed class NestedExpanders(bool scroll = false, string? variant = null) : BenchScenario
{
    private static readonly Type? ExpanderType = typeof(SkUiView).Assembly.GetType("MauiSkiaUi.SkUiExpander");

    public override string Name => (scroll ? "expanders-scroll" : "expanders") + (variant is null ? "" : "-" + variant);
    public override string Description => scroll
        ? "36 nested SkUiExpander (12 bordered sections x 3 levels, controls inside) all expanded; motion = animated scroll"
        : "36 nested SkUiExpander (12 bordered sections x 3 levels, controls inside); motion = 3 sections expanding / collapsing (300 ms)";
    public override bool DeviceOnly => true;

    // Release builds trim: keep the reflected expander's constructor and properties.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors
        | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, "MauiSkiaUi.SkUiExpander", "MauiSkiaUi")]
    public override View Build()
    {
        var stack = new SkUiVerticalStackLayout { Spacing = 10, Padding = new Thickness(10) };
        for (var index = 0; index < 12; index++)
            stack.Children.Add(Section($"Section {index + 1}", 1));
        return Scenarios.Scroll(stack);
    }

    private SkUiView Section(string title, int level)
    {
        var content = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12, 4, 12, 12) };
        content.Children.Add(new SkUiLabel { Text = $"{title}: level {level} of 3. Everything below moves while this opens.", FontSize = 13, LineBreakMode = LineBreakMode.WordWrap });
        content.Children.Add(new SkUiSlider { Maximum = 1, Value = 0.4 });
        content.Children.Add(new SkUiProgressBar { Progress = 0.4 });
        content.Children.Add(new SkUiHorizontalStackLayout
        {
            Spacing = 8,
            Children = { new SkUiSwitch(), new SkUiLabel { Text = "Notifications" }, new SkUiCheckBox { IsChecked = true }, new SkUiLabel { Text = "Sync" } }
        });
        content.Children.Add(new SkUiButton { Text = $"Action ({title})", FontSize = 13, HorizontalOptions = LayoutOptions.Start });
        if (level < 3)
            content.Children.Add(Section($"{title}.{level + 1}", level + 1));
        var header = new SkUiLabel { Text = title, FontSize = 16, Padding = new Thickness(12, 10), Background = level == 1 ? Colors.LightSteelBlue : Colors.Transparent };
        ISkUiView body;
        if (ExpanderType is not null)
        {
            var expander = (SkUiView)Activator.CreateInstance(ExpanderType)!;
            TrySet(expander, "Header", header);
            TrySet(expander, "Content", content);
            TrySet(expander, "AnimationLength", 300u);
            TrySet(expander, "IsExpanded", scroll);
            body = expander;
        }
        else
            body = new SkUiVerticalStackLayout { Children = { header, content } };
        if (variant == "plain")
            return new SkUiContentView { Background = Colors.White, Content = body };
        var border = new SkUiBorder
        {
            Stroke = Colors.SteelBlue, StrokeThickness = 1, CornerRadius = variant == "square" ? 0 : 10, Background = Colors.White, Content = body
        };
        if (level == 1 && variant != "noshadow")
            border.Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.15f, Radius = 6, Offset = new Point(0, 2) };
        return border;
    }

    public override Func<View, IDisposable?>? Motion => root =>
    {
        var scrollView = (SkUiScrollView)root;
        if (scroll)
        {
            var duration = MotionDuration + TimeSpan.FromSeconds(0.5);
            var animate = typeof(SkUiScrollView).GetMethod("AnimateScrollTo", [typeof(double), typeof(double), typeof(TimeSpan)]);
            return animate?.Invoke(scrollView, [0d, scrollView.ContentSize.Height, duration]) as IDisposable;
        }
        // Sections 1, 4 and 7 (and their first nested level) toggle every 400 ms: an animation is always running.
        var sections = ((SkUiVerticalStackLayout)scrollView.Content!).Children.OfType<SkUiContentView>().Where((_, index) => index % 3 == 0).Take(3)
            .Select(border => border.Content as SkUiView).Where(view => view?.GetType() == ExpanderType).ToList();
        var expanded = false;
        void ToggleAll()
        {
            expanded = !expanded;
            foreach (var section in sections)
                TrySet(section!, "IsExpanded", expanded);
        }
        ToggleAll();
        var timer = root.Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(400);
        timer.Tick += (_, _) => ToggleAll();
        timer.Start();
        return new Stop(timer);
    };

    private sealed class Stop(IDispatcherTimer timer) : IDisposable
    {
        public void Dispose() => timer.Stop();
    }
}

/// <summary>
/// Inline picker wheels (1.12 W2): twelve <c>SkUiPickerWheels</c> of three columns (hours, minutes, AM / PM), each wheel a
/// virtualized carousel with the wheel effect. Baselines before 1.12 have no inline wheels and build an empty stack.
/// </summary>
public sealed class PickerWheels : BenchScenario
{
    private const int Count = 12;

    private static readonly string[] Hours = [.. Enumerable.Range(1, 12).Select(hour => hour.ToString("00", System.Globalization.CultureInfo.InvariantCulture))];
    private static readonly string[] Minutes = [.. Enumerable.Range(0, 60).Select(minute => minute.ToString("00", System.Globalization.CultureInfo.InvariantCulture))];
    private static readonly string[] DayParts = ["AM", "PM"];

    public override string Name => "skui-picker-wheels";
    public override string Description => "12 SkUiPickerWheels of 3 columns (12 / 60 / 2 items) in a scroll view (none before 1.12); update = every column chooses its next item";

    // Release builds trim: keep the reflected control's constructor and properties.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors
        | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, "MauiSkiaUi.SkUiPickerWheels", "MauiSkiaUi")]
    public override View Build()
    {
        var stack = new SkUiVerticalStackLayout { Spacing = 8 };
        // Created by name: baseline commits without inline wheels measure an empty stack.
        if (typeof(SkUiView).Assembly.GetType("MauiSkiaUi.SkUiPickerWheels") is { } type)
            for (var index = 0; index < Count; index++)
            {
                var wheels = (SkUiView)Activator.CreateInstance(type)!;
                if (type.GetProperty("Columns")?.GetValue(wheels) is IList<SkUiPickerColumn> columns)
                {
                    columns.Add(new SkUiPickerColumn { ItemsSource = Hours, SelectedIndex = index % Hours.Length, Loop = true });
                    columns.Add(new SkUiPickerColumn { ItemsSource = Minutes, SelectedIndex = index * 5 % Minutes.Length, Loop = true });
                    columns.Add(new SkUiPickerColumn { ItemsSource = DayParts, SelectedIndex = index % 2 });
                }
                stack.Children.Add(wheels);
            }
        return Scenarios.Scroll(stack);
    }

    public override Action<View>? Update => root =>
    {
        if (((SkUiScrollView)root).Content is not SkUiVerticalStackLayout stack)
            return;
        foreach (var child in stack.Children)
            if (child.GetType().GetProperty("Columns")?.GetValue(child) is IList<SkUiPickerColumn> columns)
                foreach (var column in columns)
                    column.SelectedIndex = (column.SelectedIndex + 1) % Math.Max(1, column.ItemsSource?.Count ?? 1);
    };
}

/// <summary>
/// A year of month calendars with an event style on every day (1.15 A2): the first frame lays out and records 12 calendars;
/// the update moves each to the next month (every calendar re-records with new day styles).
/// </summary>
public sealed class Calendars(bool core) : BenchScenario
{
    private const int Months = 12;
    private static readonly DateTime First = new(2026, 1, 1);
    private static readonly SkUiCalendarDayStyle Shift = new() { Markers = [SkUiCalendarMarker.Bar(Colors.SteelBlue)] };
    private static readonly SkUiCalendarDayStyle Meeting = new() { Markers = [SkUiCalendarMarker.Dot(Colors.OrangeRed), SkUiCalendarMarker.Dot(Colors.SeaGreen)] };
    private static readonly SkUiCalendarDayStyle Holiday = new() { TextColor = Colors.Red, Markers = [SkUiCalendarMarker.Caption("Holiday", Colors.Red)] };

    public override string Name => core ? "core-calendars" : "skui-calendars";
    public override string Description => $"{Months} {(core ? "SkUiCoreCalendar" : "SkUiCalendar")} month pages in a 2-column grid, a day style with markers on every day; update = each to its next month";

    private static SkUiCalendarDayStyle? Style(DateTime day) => (day.Day % 7) switch
    {
        0 => Holiday,
        1 or 2 or 3 => Shift,
        4 => null,
        _ => Meeting
    };

    public override View Build()
    {
        if (core)
        {
            var grid = Scenarios.CoreGrid(Months);
            grid.StartUpdating();
            for (var i = 0; i < Months; i++)
                grid.Add(new SkUiCoreCalendar().SetDisplayDate(First.AddMonths(i)).SetFirstDayOfWeek(DayOfWeek.Monday).SetDayStyle(Style), i / 2, i % 2);
            grid.EndUpdating();
            return Scenarios.Scroll(Scenarios.Host(grid));
        }
        var skui = Scenarios.SkUiGrid(Months);
        skui.StartUpdating();
        for (var i = 0; i < Months; i++)
        {
            var calendar = new SkUiCalendar { DisplayDate = First.AddMonths(i), FirstDayOfWeek = DayOfWeek.Monday, DayStyle = Style };
            Grid.SetRow(calendar, i / 2);
            Grid.SetColumn(calendar, i % 2);
            skui.Children.Add(calendar);
        }
        skui.EndUpdating();
        return Scenarios.Scroll(skui);
    }

    public override Action<View>? Update => root =>
    {
        foreach (var calendar in CalendarsUnder(root))
            calendar();
    };

    /// <summary>A "next month, not animated" action per calendar in the tree.</summary>
    private static IEnumerable<Action> CalendarsUnder(View root)
    {
        var content = ((SkUiScrollView)root).Content;
        if (content is SkUiCoreHost { Content: SkUiCoreGrid coreGrid })
        {
            foreach (var child in coreGrid.Children)
                if (child is SkUiCoreCalendar coreCalendar)
                    yield return () => coreCalendar.GoToNext(animated: false);
        }
        else if (content is SkUiGrid grid)
        {
            foreach (var child in grid.Children)
                if (child is SkUiCalendar calendar)
                    yield return () => calendar.GoToNext(animated: false);
        }
    }
}

/// <summary>One month calendar with markers on every day, sliding to the next month every 400 ms with the look's transition (1.15 A1, A2).</summary>
public sealed class CalendarSlide : BenchScenario
{
    private static readonly SkUiCalendarDayStyle Marked = new()
    {
        Markers = [SkUiCalendarMarker.Dot(Colors.OrangeRed), SkUiCalendarMarker.Bar(Colors.SteelBlue), SkUiCalendarMarker.Caption("Off", Colors.SeaGreen)]
    };

    public override string Name => "calendar-slide";
    public override string Description => "SkUiCalendar (420 tall, markers on every day, week numbers); motion = the next month every 400 ms, animated (re-records every frame)";
    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(4);

    public override View Build() => new SkUiCalendar
    {
        Background = Colors.White, HeightRequest = 420, DisplayDate = new DateTime(2026, 1, 1), AreWeekNumbersVisible = true,
        DayStyle = _ => Marked
    };

    public override Func<View, IDisposable?>? Motion => root =>
        DeviceChecks.Repeat(root, TimeSpan.FromMilliseconds(400), _ => ((SkUiCalendar)root).GoToNext(animated: true));
}

