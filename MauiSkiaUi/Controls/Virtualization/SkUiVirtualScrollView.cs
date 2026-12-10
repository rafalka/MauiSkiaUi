using System.Collections;
using System.Windows.Input;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// An <see cref="SkUiScrollView"/> showing one <see cref="SkUiVirtualVerticalStackLayout"/>: the convenience control for
/// a plain virtualized list. The layout is <see cref="Items"/> (and the scroll view's <see cref="SkUiContentView.Content"/>,
/// which must not be replaced); the list members (<see cref="ISkUiVirtualList"/>) are forwarded to it, and its bindable
/// properties are declared from the layout's (same names, types, defaults and validation). In XAML the element's content
/// is the <see cref="ItemTemplate"/>.
/// </summary>
/// <remarks>
/// Vertical by default. <see cref="SkUiScrollView.Orientation"/> sets the list's axis too:
/// <see cref="ScrollOrientation.Horizontal"/> lays the items out from left to right (from right to left in right-to-left
/// layouts), as <see cref="SkUiVirtualHorizontalStackLayout"/> does; <see cref="ScrollOrientation.Vertical"/>,
/// <see cref="ScrollOrientation.Both"/> (items wider than the view pan sideways) and <see cref="ScrollOrientation.Neither"/>
/// stack them vertically. Changing it forgets the measured item sizes.
/// </remarks>
[ContentProperty(nameof(ItemTemplate))]
public class SkUiVirtualScrollView : SkUiScrollView, ISkUiVirtualList
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiVirtualScrollView);

    /// <summary>Creates a vertical scroll view with an empty virtual stack.</summary>
    public SkUiVirtualScrollView()
    {
        Items.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(FirstVisibleIndex) or nameof(LastVisibleIndex))
                OnPropertyChanged(args.PropertyName);
            // The layout sets it when it loads more: this view's two-way bindings get it.
            else if (args.PropertyName == nameof(IsLoadMoreActive))
                WriteBack(IsLoadMoreActiveProperty, Items.IsLoadMoreActive);
        };
        Content = Items;
    }

    /// <summary>The virtual stack this view scrolls (horizontal while <see cref="SkUiScrollView.Orientation"/> is <see cref="ScrollOrientation.Horizontal"/>).</summary>
    // An initializer: the forwarded properties' callbacks can run before the constructor (MAUI applies app-level implicit styles inside its base constructor).
    public SkUiVirtualVerticalStackLayout Items { get; } = new();

    private const string ContentIsItems = $"The content of {nameof(SkUiVirtualScrollView)} is its {nameof(Items)} layout and cannot be replaced; " +
        $"put an {nameof(SkUiVirtualVerticalStackLayout)} in an {nameof(SkUiScrollView)} for other content around the list.";

    /// <summary>The scrolled content: always <see cref="Items"/>.</summary>
    /// <exception cref="InvalidOperationException">Another view is set (nothing changes).</exception>
    public new ISkUiView? Content
    {
        get => base.Content;
        set
        {
            if (!ReferenceEquals(value, Items))
                throw new InvalidOperationException(ContentIsItems);
            base.Content = value;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Content set past <see cref="Content"/>'s check (<c>SetValue</c>, a binding, a style): <see cref="Items"/> is put back and
    /// the change reported as a <c>SkiaUi:</c> trace line. Not thrown: MAUI applies the restore after this change completes, and an
    /// exception from a property callback would leave the property in a broken state.
    /// </remarks>
    protected override void OnContentChanged()
    {
        base.OnContentChanged();
        if (ReferenceEquals(base.Content, Items))
            return;
        System.Diagnostics.Trace.WriteLine($"SkiaUi: {ContentIsItems} The {nameof(Items)} layout was put back.");
        SetValue(ContentProperty, Items);
    }

    /// <inheritdoc />
    private protected override void OnOrientationApplied(ScrollOrientation value) => Items.IsHorizontal = value == ScrollOrientation.Horizontal;

    /// <summary>
    /// A bindable property of this view for one of <see cref="Items"/>' (its name, type and default), whose changes are set on
    /// <see cref="Items"/>. Validated as the layout's, so a value the layout refuses is refused here too.
    /// </summary>
    private static BindableProperty Forwarded(BindableProperty itemsProperty, BindableProperty.ValidateValueDelegate? validate = null) =>
        BindableProperty.Create(itemsProperty.PropertyName, itemsProperty.ReturnType, BindableDeclaringType, itemsProperty.DefaultValue,
            validateValue: validate,
            propertyChanged: (view, _, value) => ((SkUiVirtualScrollView)view).Items.SetValue(itemsProperty, value));

    /// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
    public static readonly BindableProperty ItemsSourceProperty = Forwarded(SkUiVirtualVerticalStackLayout.ItemsSourceProperty);

    /// <summary>Bindable property for <see cref="ItemTemplate"/>.</summary>
    public static readonly BindableProperty ItemTemplateProperty = Forwarded(SkUiVirtualVerticalStackLayout.ItemTemplateProperty);

    /// <summary>Bindable property for <see cref="ItemSpacing"/>.</summary>
    public static readonly BindableProperty ItemSpacingProperty = Forwarded(SkUiVirtualVerticalStackLayout.ItemSpacingProperty, SkUiValidate.NonNegative);

    /// <summary>Bindable property for <see cref="ItemExtent"/>.</summary>
    public static readonly BindableProperty ItemExtentProperty = Forwarded(SkUiVirtualVerticalStackLayout.ItemExtentProperty, SkUiValidate.NonNegative);

    /// <summary>Bindable property for <see cref="EstimatedItemSize"/>.</summary>
    public static readonly BindableProperty EstimatedItemSizeProperty = Forwarded(SkUiVirtualVerticalStackLayout.EstimatedItemSizeProperty, SkUiValidate.NonNegative);

    /// <summary>Bindable property for <see cref="PrefetchFactor"/>.</summary>
    public static readonly BindableProperty PrefetchFactorProperty = Forwarded(SkUiVirtualVerticalStackLayout.PrefetchFactorProperty, SkUiValidate.NonNegative);

    /// <summary>Bindable property for <see cref="PrefetchDistance"/>.</summary>
    public static readonly BindableProperty PrefetchDistanceProperty = Forwarded(SkUiVirtualVerticalStackLayout.PrefetchDistanceProperty, SkUiVirtualVerticalStackLayout.IsValidPrefetchDistance);

    /// <summary>Bindable property for <see cref="PrefetchBehindFactor"/>.</summary>
    public static readonly BindableProperty PrefetchBehindFactorProperty = Forwarded(SkUiVirtualVerticalStackLayout.PrefetchBehindFactorProperty, SkUiValidate.NonNegative);

    /// <summary>Bindable property for <see cref="ReleaseFactor"/>.</summary>
    public static readonly BindableProperty ReleaseFactorProperty = Forwarded(SkUiVirtualVerticalStackLayout.ReleaseFactorProperty, SkUiVirtualVerticalStackLayout.IsValidReleaseFactor);

    /// <summary>Bindable property for <see cref="PrefetchBudget"/>.</summary>
    public static readonly BindableProperty PrefetchBudgetProperty = Forwarded(SkUiVirtualVerticalStackLayout.PrefetchBudgetProperty, SkUiVirtualVerticalStackLayout.IsValidPrefetchBudget);

    /// <summary>Bindable property for <see cref="RemainingItemsThreshold"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdProperty = Forwarded(SkUiVirtualVerticalStackLayout.RemainingItemsThresholdProperty, SkUiVirtualVerticalStackLayout.IsValidThreshold);

    /// <summary>Bindable property for <see cref="RemainingItemsThresholdReachedCommand"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdReachedCommandProperty = Forwarded(SkUiVirtualVerticalStackLayout.RemainingItemsThresholdReachedCommandProperty);

    /// <summary>Bindable property for <see cref="RemainingItemsThresholdReachedCommandParameter"/>.</summary>
    public static readonly BindableProperty RemainingItemsThresholdReachedCommandParameterProperty = Forwarded(SkUiVirtualVerticalStackLayout.RemainingItemsThresholdReachedCommandParameterProperty);

    /// <summary>Bindable property for <see cref="LoadMoreMode"/>.</summary>
    public static readonly BindableProperty LoadMoreModeProperty = Forwarded(SkUiVirtualVerticalStackLayout.LoadMoreModeProperty, SkUiValidate.Defined<SkUiLoadMoreMode>);

    /// <summary>Bindable property for <see cref="LoadMorePosition"/>.</summary>
    public static readonly BindableProperty LoadMorePositionProperty = Forwarded(SkUiVirtualVerticalStackLayout.LoadMorePositionProperty, SkUiValidate.Defined<SkUiLoadMorePosition>);

    /// <summary>Bindable property for <see cref="LoadMoreCommand"/>.</summary>
    public static readonly BindableProperty LoadMoreCommandProperty = Forwarded(SkUiVirtualVerticalStackLayout.LoadMoreCommandProperty);

    /// <summary>Bindable property for <see cref="LoadMoreCommandParameter"/>.</summary>
    public static readonly BindableProperty LoadMoreCommandParameterProperty = Forwarded(SkUiVirtualVerticalStackLayout.LoadMoreCommandParameterProperty);

    /// <summary>Bindable property for <see cref="LoadMoreTemplate"/>.</summary>
    public static readonly BindableProperty LoadMoreTemplateProperty = Forwarded(SkUiVirtualVerticalStackLayout.LoadMoreTemplateProperty);

    /// <summary>Bindable property for <see cref="VirtualScrollMode"/>.</summary>
    public static readonly BindableProperty VirtualScrollModeProperty = Forwarded(SkUiVirtualVerticalStackLayout.VirtualScrollModeProperty, SkUiValidate.Defined<SkUiVirtualScrollMode>);

    /// <summary>Bindable property for <see cref="IsLoadMoreActive"/> (two-way by default: the list sets it when it loads more).</summary>
    public static readonly BindableProperty IsLoadMoreActiveProperty = BindableProperty.Create(nameof(IsLoadMoreActive), typeof(bool), BindableDeclaringType, false,
        BindingMode.TwoWay,
        propertyChanged: (view, _, value) => ((SkUiVirtualScrollView)view).OnIsLoadMoreActiveChanged((bool)value));

    /// <summary>Sets the value on <see cref="Items"/>, unless it is the value the layout just wrote back here.</summary>
    private void OnIsLoadMoreActiveChanged(bool value)
    {
        if (Items.IsLoadMoreActive != value)
            Items.SetValue(SkUiVirtualVerticalStackLayout.IsLoadMoreActiveProperty, value);
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayout.ItemsSource" />
    public IEnumerable? ItemsSource { get => (IEnumerable?)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayout.ItemTemplate" />
    public DataTemplate? ItemTemplate { get => (DataTemplate?)GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.ItemSpacing" />
    public double ItemSpacing { get => (double)GetValue(ItemSpacingProperty); set => SetValue(ItemSpacingProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.ItemExtent" />
    public double ItemExtent { get => (double)GetValue(ItemExtentProperty); set => SetValue(ItemExtentProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.EstimatedItemSize" />
    public double EstimatedItemSize { get => (double)GetValue(EstimatedItemSizeProperty); set => SetValue(EstimatedItemSizeProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchFactor" />
    public double PrefetchFactor { get => (double)GetValue(PrefetchFactorProperty); set => SetValue(PrefetchFactorProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchDistance" />
    public double PrefetchDistance { get => (double)GetValue(PrefetchDistanceProperty); set => SetValue(PrefetchDistanceProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchBehindFactor" />
    public double PrefetchBehindFactor { get => (double)GetValue(PrefetchBehindFactorProperty); set => SetValue(PrefetchBehindFactorProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.ReleaseFactor" />
    public double ReleaseFactor { get => (double)GetValue(ReleaseFactorProperty); set => SetValue(ReleaseFactorProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.PrefetchBudget" />
    public TimeSpan? PrefetchBudget { get => (TimeSpan?)GetValue(PrefetchBudgetProperty); set => SetValue(PrefetchBudgetProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.RemainingItemsThreshold" />
    public int RemainingItemsThreshold { get => (int)GetValue(RemainingItemsThresholdProperty); set => SetValue(RemainingItemsThresholdProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.RemainingItemsThresholdReachedCommand" />
    public ICommand? RemainingItemsThresholdReachedCommand
    {
        get => (ICommand?)GetValue(RemainingItemsThresholdReachedCommandProperty);
        set => SetValue(RemainingItemsThresholdReachedCommandProperty, value);
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.RemainingItemsThresholdReachedCommandParameter" />
    public object? RemainingItemsThresholdReachedCommandParameter
    {
        get => GetValue(RemainingItemsThresholdReachedCommandParameterProperty);
        set => SetValue(RemainingItemsThresholdReachedCommandParameterProperty, value);
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.VirtualScrollMode" />
    public SkUiVirtualScrollMode VirtualScrollMode { get => (SkUiVirtualScrollMode)GetValue(VirtualScrollModeProperty); set => SetValue(VirtualScrollModeProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.LoadMoreMode" />
    public SkUiLoadMoreMode LoadMoreMode { get => (SkUiLoadMoreMode)GetValue(LoadMoreModeProperty); set => SetValue(LoadMoreModeProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.LoadMorePosition" />
    public SkUiLoadMorePosition LoadMorePosition { get => (SkUiLoadMorePosition)GetValue(LoadMorePositionProperty); set => SetValue(LoadMorePositionProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.LoadMoreCommand" />
    public ICommand? LoadMoreCommand { get => (ICommand?)GetValue(LoadMoreCommandProperty); set => SetValue(LoadMoreCommandProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.LoadMoreCommandParameter" />
    public object? LoadMoreCommandParameter { get => GetValue(LoadMoreCommandParameterProperty); set => SetValue(LoadMoreCommandParameterProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.LoadMoreTemplate" />
    public DataTemplate? LoadMoreTemplate { get => (DataTemplate?)GetValue(LoadMoreTemplateProperty); set => SetValue(LoadMoreTemplateProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.IsLoadMoreActive" />
    public bool IsLoadMoreActive { get => (bool)GetValue(IsLoadMoreActiveProperty); set => SetValue(IsLoadMoreActiveProperty, value); }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayout.ItemFactory" />
    public Func<int, ISkUiView?>? ItemFactory { get => Items.ItemFactory; set => Items.ItemFactory = value; }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayout.ItemFactoryCount" />
    public int? ItemFactoryCount { get => Items.ItemFactoryCount; set => Items.ItemFactoryCount = value; }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.QueryItemSize" />
    public Func<int, object?, double>? QueryItemSize { get => Items.QueryItemSize; set => Items.QueryItemSize = value; }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.ItemCount" />
    public int ItemCount => Items.ItemCount;

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.FirstVisibleIndex" />
    public int FirstVisibleIndex => Items.FirstVisibleIndex;

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.LastVisibleIndex" />
    public int LastVisibleIndex => Items.LastVisibleIndex;

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.ItemRealized" />
    public event EventHandler<SkUiVirtualItemEventArgs>? ItemRealized { add => Items.ItemRealized += value; remove => Items.ItemRealized -= value; }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.ItemReleased" />
    public event EventHandler<SkUiVirtualItemEventArgs>? ItemReleased { add => Items.ItemReleased += value; remove => Items.ItemReleased -= value; }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.VisibleRangeChanged" />
    public event EventHandler<SkUiVisibleRangeChangedEventArgs>? VisibleRangeChanged { add => Items.VisibleRangeChanged += value; remove => Items.VisibleRangeChanged -= value; }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.RemainingItemsThresholdReached" />
    public event EventHandler? RemainingItemsThresholdReached { add => Items.RemainingItemsThresholdReached += value; remove => Items.RemainingItemsThresholdReached -= value; }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.LoadingMore" />
    /// <remarks>Raised by <see cref="Items"/>, which is the sender.</remarks>
    public event EventHandler? LoadingMore { add => Items.LoadingMore += value; remove => Items.LoadingMore -= value; }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.ScrollToIndex" />
    public Task ScrollToIndex(int index, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animated = true) =>
        Items.ScrollToIndex(index, position, animated);

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayout.ScrollToItem" />
    public Task ScrollToItem(object? item, ScrollToPosition position = ScrollToPosition.MakeVisible, bool animated = true) =>
        Items.ScrollToItem(item, position, animated);

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.GetRealizedView" />
    public ISkUiView? GetRealizedView(int index) => Items.GetRealizedView(index);

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.RemeasureItem" />
    public void RemeasureItem(int index) => Items.RemeasureItem(index);

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayout.SetItemFactory" />
    public SkUiVirtualScrollView SetItemFactory(Func<int, ISkUiView?>? factory, int? count = null)
    {
        Items.SetItemFactory(factory, count);
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.SetPrefetchDistance" />
    public SkUiVirtualScrollView SetPrefetchDistance(double value)
    {
        SkUiVirtualVerticalStackLayoutBase.ThrowIfNotPrefetchDistance(value, nameof(value));
        PrefetchDistance = value;
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.SetLoadMoreMode" />
    public SkUiVirtualScrollView SetLoadMoreMode(SkUiLoadMoreMode value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        LoadMoreMode = value;
        return this;
    }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.SetLoadMorePosition" />
    public SkUiVirtualScrollView SetLoadMorePosition(SkUiLoadMorePosition value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        LoadMorePosition = value;
        return this;
    }

    /// <summary>Sets <see cref="LoadMoreCommand"/> (same as the property setter).</summary>
    public SkUiVirtualScrollView SetLoadMoreCommand(ICommand? value) { LoadMoreCommand = value; return this; }

    /// <summary>Sets <see cref="LoadMoreCommandParameter"/> (same as the property setter).</summary>
    public SkUiVirtualScrollView SetLoadMoreCommandParameter(object? value) { LoadMoreCommandParameter = value; return this; }

    /// <summary>Sets <see cref="LoadMoreTemplate"/> (same as the property setter).</summary>
    public SkUiVirtualScrollView SetLoadMoreTemplate(DataTemplate? value) { LoadMoreTemplate = value; return this; }

    /// <inheritdoc cref="SkUiVirtualVerticalStackLayoutBase.SetVirtualScrollMode" />
    public SkUiVirtualScrollView SetVirtualScrollMode(SkUiVirtualScrollMode value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        VirtualScrollMode = value;
        return this;
    }

    /// <summary>Sets <see cref="QueryItemSize"/> (same as the property setter).</summary>
    public SkUiVirtualScrollView SetQueryItemSize(Func<int, object?, double>? value) { QueryItemSize = value; return this; }

    /// <summary>Sets <see cref="ItemsSource"/> (same as the property setter).</summary>
    public SkUiVirtualScrollView SetItemsSource(IEnumerable? value) { ItemsSource = value; return this; }

    /// <summary>Sets <see cref="ItemTemplate"/> (same as the property setter).</summary>
    public SkUiVirtualScrollView SetItemTemplate(DataTemplate? value) { ItemTemplate = value; return this; }
}
