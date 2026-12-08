using MauiSkiaUi.Flex;
using Microsoft.Maui.Layouts;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// A drawn flex layout with MAUI's <see cref="FlexLayout"/> API, laid out by MAUI's <see cref="FlexLayoutManager"/>.
/// Children use MAUI's attached properties (<c>FlexLayout.Grow</c>, <c>Shrink</c>, <c>Basis</c>, <c>Order</c>,
/// <c>AlignSelf</c>), also reachable through this type. MAUI's flex engine is internal, so a port of it
/// (<see cref="SkUiFlexItem"/>) computes the frames.
/// </summary>
public class SkUiFlexLayout : SkUiLayout, IFlexLayout
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiFlexLayout);

    private readonly FlexLayoutManager _manager;
    private readonly SkUiFlexItem _root = new();
    private Dictionary<ISkUiView, SkUiFlexItem> _items = [];
    private Dictionary<ISkUiView, SkUiFlexItem> _spareItems = [];
    private bool _itemsDirty;
    private bool _inMeasureMode;
    private FlexDirection _direction = FlexDirection.Row;
    private FlexWrap _wrap = FlexWrap.NoWrap;
    private FlexJustify _justifyContent = FlexJustify.Start;
    private FlexAlignItems _alignItems = FlexAlignItems.Stretch;
    private FlexAlignContent _alignContent = FlexAlignContent.Stretch;
    private FlexPosition _position = FlexPosition.Relative;

    /// <summary>Bindable main-axis direction.</summary>
    public static readonly BindableProperty DirectionProperty = BindableProperty.Create(
        nameof(Direction), typeof(FlexDirection), BindableDeclaringType, FlexDirection.Row,
        validateValue: SkUiValidate.Defined<FlexDirection>,
        propertyChanged: (view, _, value) => ((SkUiFlexLayout)view).OnDirectionChanged((FlexDirection)value));
    /// <summary>Bindable wrapping mode.</summary>
    public static readonly BindableProperty WrapProperty = BindableProperty.Create(
        nameof(Wrap), typeof(FlexWrap), BindableDeclaringType, FlexWrap.NoWrap,
        validateValue: SkUiValidate.Defined<FlexWrap>,
        propertyChanged: (view, _, value) => ((SkUiFlexLayout)view).OnWrapChanged((FlexWrap)value));
    /// <summary>Bindable main-axis distribution of free space.</summary>
    public static readonly BindableProperty JustifyContentProperty = BindableProperty.Create(
        nameof(JustifyContent), typeof(FlexJustify), BindableDeclaringType, FlexJustify.Start,
        validateValue: SkUiValidate.Defined<FlexJustify>,
        propertyChanged: (view, _, value) => ((SkUiFlexLayout)view).OnJustifyContentChanged((FlexJustify)value));
    /// <summary>Bindable cross-axis alignment of the children within a line.</summary>
    public static readonly BindableProperty AlignItemsProperty = BindableProperty.Create(
        nameof(AlignItems), typeof(FlexAlignItems), BindableDeclaringType, FlexAlignItems.Stretch,
        validateValue: SkUiValidate.Defined<FlexAlignItems>,
        propertyChanged: (view, _, value) => ((SkUiFlexLayout)view).OnAlignItemsChanged((FlexAlignItems)value));
    /// <summary>Bindable cross-axis distribution of the lines when wrapping.</summary>
    public static readonly BindableProperty AlignContentProperty = BindableProperty.Create(
        nameof(AlignContent), typeof(FlexAlignContent), BindableDeclaringType, FlexAlignContent.Stretch,
        validateValue: SkUiValidate.Defined<FlexAlignContent>,
        propertyChanged: (view, _, value) => ((SkUiFlexLayout)view).OnAlignContentChanged((FlexAlignContent)value));
    /// <summary>Bindable <see cref="IFlexLayout.Position"/>; kept for MAUI API parity, it does not affect the layout (as in MAUI).</summary>
    public static readonly BindableProperty PositionProperty = BindableProperty.Create(
        nameof(Position), typeof(FlexPosition), BindableDeclaringType, FlexPosition.Relative,
        validateValue: SkUiValidate.Defined<FlexPosition>,
        propertyChanged: (view, _, value) => ((SkUiFlexLayout)view).OnPositionChanged((FlexPosition)value));

    /// <summary>MAUI's attached <c>FlexLayout.Order</c> (visual order; stable for equal values).</summary>
    public static readonly BindableProperty OrderProperty = FlexLayout.OrderProperty;
    /// <summary>MAUI's attached <c>FlexLayout.Grow</c> (share of free main-axis space; ≥ 0).</summary>
    public static readonly BindableProperty GrowProperty = FlexLayout.GrowProperty;
    /// <summary>MAUI's attached <c>FlexLayout.Shrink</c> (share of the overflow to give up; ≥ 0, default 1).</summary>
    public static readonly BindableProperty ShrinkProperty = FlexLayout.ShrinkProperty;
    /// <summary>MAUI's attached <c>FlexLayout.AlignSelf</c> (overrides <see cref="AlignItems"/> for one child).</summary>
    public static readonly BindableProperty AlignSelfProperty = FlexLayout.AlignSelfProperty;
    /// <summary>MAUI's attached <c>FlexLayout.Basis</c> (initial main-axis size: auto, absolute or relative).</summary>
    public static readonly BindableProperty BasisProperty = FlexLayout.BasisProperty;

    /// <summary>Creates a flex layout with MAUI layout management.</summary>
    public SkUiFlexLayout() => _manager = new FlexLayoutManager(this);

    /// <summary>Main-axis direction; default <see cref="FlexDirection.Row"/>.</summary>
    public FlexDirection Direction { get => (FlexDirection)GetValue(DirectionProperty); set => SetValue(DirectionProperty, value); }
    /// <summary>Whether children wrap onto new lines; default <see cref="FlexWrap.NoWrap"/>.</summary>
    public FlexWrap Wrap { get => (FlexWrap)GetValue(WrapProperty); set => SetValue(WrapProperty, value); }
    /// <summary>Main-axis distribution of free space; default <see cref="FlexJustify.Start"/>.</summary>
    public FlexJustify JustifyContent { get => (FlexJustify)GetValue(JustifyContentProperty); set => SetValue(JustifyContentProperty, value); }
    /// <summary>Cross-axis alignment within a line; default <see cref="FlexAlignItems.Stretch"/>.</summary>
    public FlexAlignItems AlignItems { get => (FlexAlignItems)GetValue(AlignItemsProperty); set => SetValue(AlignItemsProperty, value); }
    /// <summary>Distribution of wrapped lines on the cross axis; default <see cref="FlexAlignContent.Stretch"/>.</summary>
    public FlexAlignContent AlignContent { get => (FlexAlignContent)GetValue(AlignContentProperty); set => SetValue(AlignContentProperty, value); }
    /// <summary>MAUI API parity; does not affect the layout (as in MAUI).</summary>
    public FlexPosition Position { get => (FlexPosition)GetValue(PositionProperty); set => SetValue(PositionProperty, value); }

    /// <summary>Sets <see cref="Direction"/> (same as the property setter).</summary>
    public SkUiFlexLayout SetDirection(FlexDirection value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); Direction = value; return this; }
    private void OnDirectionChanged(FlexDirection value) { _direction = value; InvalidateMeasureOverride(); }
    /// <summary>Sets <see cref="Wrap"/> (same as the property setter).</summary>
    public SkUiFlexLayout SetWrap(FlexWrap value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); Wrap = value; return this; }
    private void OnWrapChanged(FlexWrap value) { _wrap = value; InvalidateMeasureOverride(); }
    /// <summary>Sets <see cref="JustifyContent"/> (same as the property setter).</summary>
    public SkUiFlexLayout SetJustifyContent(FlexJustify value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); JustifyContent = value; return this; }
    private void OnJustifyContentChanged(FlexJustify value) { _justifyContent = value; InvalidateMeasureOverride(); }
    /// <summary>Sets <see cref="AlignItems"/> (same as the property setter).</summary>
    public SkUiFlexLayout SetAlignItems(FlexAlignItems value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); AlignItems = value; return this; }
    private void OnAlignItemsChanged(FlexAlignItems value) { _alignItems = value; InvalidateMeasureOverride(); }
    /// <summary>Sets <see cref="AlignContent"/> (same as the property setter).</summary>
    public SkUiFlexLayout SetAlignContent(FlexAlignContent value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); AlignContent = value; return this; }
    private void OnAlignContentChanged(FlexAlignContent value) { _alignContent = value; InvalidateMeasureOverride(); }
    /// <summary>Sets <see cref="Position"/> (same as the property setter).</summary>
    public SkUiFlexLayout SetPosition(FlexPosition value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); Position = value; return this; }
    private void OnPositionChanged(FlexPosition value) { _position = value; }

    /// <summary>Gets a child's visual order.</summary>
    public static int GetOrder(BindableObject view) => FlexLayout.GetOrder(view);
    /// <summary>Sets a child's visual order.</summary>
    public static void SetOrder(BindableObject view, int value) => FlexLayout.SetOrder(view, value);
    /// <summary>Gets a child's grow factor.</summary>
    public static float GetGrow(BindableObject view) => FlexLayout.GetGrow(view);
    /// <summary>Sets a child's grow factor (≥ 0).</summary>
    public static void SetGrow(BindableObject view, float value) => FlexLayout.SetGrow(view, value);
    /// <summary>Gets a child's shrink factor.</summary>
    public static float GetShrink(BindableObject view) => FlexLayout.GetShrink(view);
    /// <summary>Sets a child's shrink factor (≥ 0).</summary>
    public static void SetShrink(BindableObject view, float value) => FlexLayout.SetShrink(view, value);
    /// <summary>Gets a child's cross-axis alignment override.</summary>
    public static FlexAlignSelf GetAlignSelf(BindableObject view) => FlexLayout.GetAlignSelf(view);
    /// <summary>Sets a child's cross-axis alignment override; throws on an undefined value (MAUI's property takes it, and layout reads it as <see cref="FlexAlignSelf.Auto"/>).</summary>
    public static void SetAlignSelf(BindableObject view, FlexAlignSelf value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        FlexLayout.SetAlignSelf(view, value);
    }
    /// <summary>Gets a child's initial main-axis size.</summary>
    public static FlexBasis GetBasis(BindableObject view) => FlexLayout.GetBasis(view);
    /// <summary>Sets a child's initial main-axis size.</summary>
    public static void SetBasis(BindableObject view, FlexBasis value) => FlexLayout.SetBasis(view, value);

    /// <summary>A child's <c>AlignSelf</c>, <see cref="FlexAlignSelf.Auto"/> for an undefined value MAUI's property took (the engine has no case for it).</summary>
    private static FlexAlignSelf AlignSelfOf(BindableObject view) => FlexLayout.GetAlignSelf(view) is var value && Enum.IsDefined(value) ? value : FlexAlignSelf.Auto;

    int IFlexLayout.GetOrder(IView view) => FlexLayout.GetOrder((BindableObject)view);
    float IFlexLayout.GetGrow(IView view) => FlexLayout.GetGrow((BindableObject)view);
    float IFlexLayout.GetShrink(IView view) => FlexLayout.GetShrink((BindableObject)view);
    FlexAlignSelf IFlexLayout.GetAlignSelf(IView view) => AlignSelfOf((BindableObject)view);
    FlexBasis IFlexLayout.GetBasis(IView view) => FlexLayout.GetBasis((BindableObject)view);

    /// <summary>
    /// A child's frame including its margins: the rectangle <see cref="FlexLayoutManager"/> arranges it in (the child
    /// takes its margins off) and measures the content from. MAUI returns the engine frame, which excludes the margins,
    /// so a child with an explicit size or stretched lost its margins twice and the last line's margin was not measured
    /// (issue #184).
    /// </summary>
    public Rect GetFlexFrame(IView view)
    {
        if (!_items.TryGetValue((ISkUiView)view, out var item))
            return Rect.Zero;
        var frame = item.GetFrame();
        return new Rect(frame.X - item.MarginLeft, frame.Y - item.MarginTop,
            frame.Width + item.MarginLeft + item.MarginRight, frame.Height + item.MarginTop + item.MarginBottom);
    }

    /// <summary>Runs the flex engine for the content area (padding already removed by <see cref="FlexLayoutManager"/>).</summary>
    public void Layout(double width, double height)
    {
        EnsureItems();
        _root.Direction = _direction;
        _root.Wrap = _wrap;
        _root.JustifyContent = _justifyContent;
        _root.AlignItems = _alignItems;
        _root.AlignContent = _alignContent;
        var children = Children;
        for (var index = 0; index < children.Count; index++)
            InitItemProperties(children[index], _items[children[index]]);

        // MAUI's FlexLayout also has an infinite-constraint "measure hack" (shrink 0, align-self Start), but in
        // 10.0.101–10.0.110 it runs before the item properties are refreshed, which overwrite it, so it has no effect.
        // The engine already skips shrinking and stretching on an axis of size 0 (unconstrained).
        _root.Width = !double.IsPositiveInfinity(width) ? (float)width : 0;
        _root.Height = !double.IsPositiveInfinity(height) ? (float)height : 0;
        _root.Layout(_inMeasureMode);
    }

    /// <inheritdoc />
    protected override bool AffectsChildLayout(string? propertyName) =>
        propertyName == FlexLayout.OrderProperty.PropertyName || propertyName == FlexLayout.GrowProperty.PropertyName
        || propertyName == FlexLayout.ShrinkProperty.PropertyName || propertyName == FlexLayout.AlignSelfProperty.PropertyName
        || propertyName == FlexLayout.BasisProperty.PropertyName;

    /// <inheritdoc />
    protected override void OnChildrenChanged() => _itemsDirty = true;

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        // The engine's self-sizing measures children only in measure mode; arrange reuses their desired sizes.
        _inMeasureMode = true;
        try
        {
            return _manager.Measure(widthConstraint, heightConstraint);
        }
        finally
        {
            _inMeasureMode = false;
        }
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size) => _manager.ArrangeChildren(new Rect(Point.Zero, size));

    /// <summary>Rebuilds the root's items in child order after children changed, reusing each child's item.</summary>
    private void EnsureItems()
    {
        if (!_itemsDirty && _items.Count == Children.Count)
            return;
        _itemsDirty = false;
        _root.Clear();
        foreach (var child in Children)
        {
            if (!_items.Remove(child, out var item))
                item = CreateItem(child);
            _spareItems[child] = item;
            _root.Add(item);
        }
        // Whatever is left belongs to removed children; drop it so they are not kept alive.
        _items.Clear();
        (_items, _spareItems) = (_spareItems, _items);
    }

    private SkUiFlexItem CreateItem(ISkUiView child)
    {
        var item = new SkUiFlexItem();
        item.SelfSizing = (SkUiFlexItem it, ref float w, ref float h, bool inMeasureMode) =>
        {
            Size request;
            if (inMeasureMode)
            {
                var constraints = it.GetConstraints();
                if (constraints.Width == 0)
                    constraints.Width = double.PositiveInfinity;
                if (constraints.Height == 0)
                    constraints.Height = double.PositiveInfinity;

                // dotnet/maui#27520: an item's margin box is never arranged larger than the container, and once
                // the engine has fixed the cross-axis size (stretch or an explicit request), measure with exactly
                // that. Constraints include the margins (the child removes them); the engine's sizes exclude them.
                // Only the cross axis is safe to clamp: the main axis is still the pre-flex basis here.
                var marginWidth = it.MarginLeft + it.MarginRight;
                var marginHeight = it.MarginTop + it.MarginBottom;
                var mainAxisIsHorizontal = _direction is FlexDirection.Row or FlexDirection.RowReverse;
                if (!mainAxisIsHorizontal && !float.IsNaN(w) && w > 0 && w + marginWidth < constraints.Width)
                    constraints.Width = w + marginWidth;
                if (mainAxisIsHorizontal && !float.IsNaN(h) && h > 0 && h + marginHeight < constraints.Height)
                    constraints.Height = h + marginHeight;

                // As MAUI does for Image: measure unconstrained for the intrinsic size.
                if (child is SkUiImage)
                    constraints = new Size(double.PositiveInfinity, double.PositiveInfinity);

                request = child.Measure(constraints.Width, constraints.Height);
            }
            else
            {
                // Arrange pass: never measure. With an explicit size request the item already has it; NaN keeps it.
                request = child.DesiredSize;
            }
            // The engine's sizes exclude the margins (it adds them around each item); a desired size includes them.
            // MAUI passes the desired size as is, which counts a self-sized child's margins twice.
            w = !inMeasureMode && !float.IsNaN(it.Width) ? float.NaN : (float)Math.Max(0, request.Width - (it.MarginLeft + it.MarginRight));
            h = !inMeasureMode && !float.IsNaN(it.Height) ? float.NaN : (float)Math.Max(0, request.Height - (it.MarginTop + it.MarginBottom));
        };
        return item;
    }

    private static void InitItemProperties(ISkUiView child, SkUiFlexItem item)
    {
        var bindable = (BindableObject)child;
        item.Order = FlexLayout.GetOrder(bindable);
        item.Grow = FlexLayout.GetGrow(bindable);
        item.Shrink = FlexLayout.GetShrink(bindable);
        item.Basis = SkUiFlexBasis.From(FlexLayout.GetBasis(bindable));
        item.AlignSelf = AlignSelfOf(bindable);
        var margin = child.Margin;
        item.MarginLeft = (float)margin.Left;
        item.MarginTop = (float)margin.Top;
        item.MarginRight = (float)margin.Right;
        item.MarginBottom = (float)margin.Bottom;
        var width = child.Width;
        item.Width = double.IsNaN(width) || width < 0 ? float.NaN : (float)width;
        var height = child.Height;
        item.Height = double.IsNaN(height) || height < 0 ? float.NaN : (float)height;
        item.IsVisible = child.Visibility != Visibility.Collapsed;
    }
}
