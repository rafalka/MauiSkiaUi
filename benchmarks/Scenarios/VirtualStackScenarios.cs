using System.Diagnostics.CodeAnalysis;
using MauiSkiaUi;
using MauiSkiaUi.Core;

namespace MauiSkiaUi.Benchmarks;

/// <summary>
/// 1.20 L5's device check: a horizontal virtual stack over 10,000 cards, scrolled towards its end, on the engine the SkUi and
/// Core stacks share since L5 (the horizontal layout shipped in L1, so a baseline from before L5 runs it too).
/// </summary>
public sealed class VirtualHorizontalStackFling : BenchScenario
{
    public override string Name => "virtual-horizontal-fling";
    public override string Description => "SkUiVirtualHorizontalStackLayout in a horizontal SkUiScrollView over 10,000 cards (recycled, measured widths); motion = animated scroll towards the end";
    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(3);

    public override View Build() => new SkUiScrollView
    {
        Background = Colors.White, Orientation = ScrollOrientation.Horizontal, HeightRequest = 120,
        Content = new SkUiVirtualHorizontalStackLayout
        {
            ItemsSource = Enumerable.Range(0, 10_000).ToList(),
            ItemTemplate = new DataTemplate(DeviceChecks.Card)
        }
    };

    public override Func<View, IDisposable?>? Motion => root =>
    {
        var scroll = (SkUiScrollView)root;
        return scroll.AnimateScrollTo(scroll.ContentSize.Width, 0, MotionDuration + TimeSpan.FromSeconds(0.5));
    };
}

/// <summary>
/// <c>virtual-stack-fling</c> on Core (1.20 L5): an <c>SkUiCoreVirtualStackLayout</c> in an <see cref="SkUiCoreScrollView"/> over
/// 10,000 cards made by a factory and recycled, scrolled towards the end. Reached by name, so a baseline without the type
/// still compiles; there the scenario draws an empty page.
/// </summary>
public sealed class CoreVirtualStackFling : BenchScenario
{
    private const string StackType = "MauiSkiaUi.Core.SkUiCoreVirtualStackLayout";

    public override string Name => "core-virtual-stack-fling";
    public override string Description => "SkUiCoreVirtualStackLayout in an SkUiCoreScrollView over 10,000 Core cards (factory, recycled); motion = animated scroll towards the end";
    public override bool DeviceOnly => true;
    public override TimeSpan MotionDuration => TimeSpan.FromSeconds(3);

    public override View Build()
    {
        if (Create() is not SkUiCoreNode stack)
            return new SkUiContentView { Background = Colors.White };
        TrySet(stack, "ItemsSource", Enumerable.Range(0, 10_000).ToList());
        Factory(stack).Invoke(stack, [(Func<object?, SkUiCoreNode>)(static _ => CoreCarousels.Card()), (Action<SkUiCoreNode, object?>)CoreCarousels.Bind, null]);
        var scroller = new SkUiCoreScrollView();
        scroller.SetContent(stack);
        return new SkUiCoreHost { Background = Colors.White, HwAccelerated = true }.SetContent(scroller);
    }

    public override Func<View, IDisposable?>? Motion => root =>
        root is SkUiCoreHost { Content: SkUiCoreScrollView scroll }
            ? scroll.AnimateScrollTo(0, scroll.ContentSize.Height, MotionDuration + TimeSpan.FromSeconds(0.5))
            : null;

    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicMethods,
        StackType, "MauiSkiaUi")]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The type is kept by the dynamic dependency.")]
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "The type is kept by the dynamic dependency.")]
    private static object? Create() => typeof(SkUiView).Assembly.GetType(StackType) is { } type ? Activator.CreateInstance(type) : null;

    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The type is kept by the dynamic dependency.")]
    private static System.Reflection.MethodInfo Factory(object stack) =>
        stack.GetType().GetMethod("SetItemFactory", [typeof(Func<object?, SkUiCoreNode>), typeof(Action<SkUiCoreNode, object?>), typeof(Func<object?, object>)])!;
}
