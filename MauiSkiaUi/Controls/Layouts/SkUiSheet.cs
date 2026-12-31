using System.Collections.Specialized;
using System.ComponentModel;
using MauiSkiaUi.Rendering;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// A drawn sheet inside the surface: a panel that slides in from an edge (<see cref="Edge"/>) over the page and rests on
/// <see cref="Detents"/>, or a centered card (<see cref="Presentation"/>), with an optional title, description and action row around its
/// <see cref="Content"/>. The user drags it between detents and away (inner scrollers hand the drag over at their edge), flings it,
/// taps the scrim, presses Back or Escape; the app opens and closes it with <see cref="IsOpen"/>, <see cref="OpenAsync"/>,
/// <see cref="CloseAsync"/> and <see cref="Close"/>. Every motion runs on the render thread and the scrim follows the sheet's position
/// there. A modal sheet (<see cref="IsModal"/>) dims the page, traps keyboard focus and takes the page out of what screen readers read.
/// </summary>
/// <remarks>
/// <para>
/// Placed in XAML as the last child of a layout that fills the page (a grid's cell spanning it): it fills that space and draws nothing
/// while closed, and pointers pass through it. <see cref="ShowAsync{TResult}"/> opens one over the whole surface without placing it.
/// Several sheets can be open; the last opened is on top and the only modal pane.
/// </para>
/// <para>
/// A sheet is drawn inside its surface: it cannot cover hosted native views (<see cref="SkUiMauiContentView"/>) or native chrome outside
/// the surface (a Shell tab bar). Lower detents show part of the sheet, which keeps its full length: its bottom is off the surface.
/// </para>
/// </remarks>
[ContentProperty(nameof(Content))]
public partial class SkUiSheet : SkUiView, ISkUiKeyHandler, ISkUiSheetOwner, ISkUiSheetPane
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiSheet);

    /// <summary>Appended to the sheet's <c>AutomationId</c> for its scrim's.</summary>
    public const string ScrimAutomationIdSuffix = "_Scrim";

    /// <summary>Appended to the sheet's <c>AutomationId</c> for its grabber's.</summary>
    public const string GrabberAutomationIdSuffix = "_Grabber";

    private Track? _track;
    private Strip? _strip;
    private Panel? _panel;
    private Scrim? _scrim;
    private SkUiWeakListener<SkUiSheet>? _detentsListener;

    /// <summary>The sheet's behaviour, shared with <see cref="Core.SkUiCoreSheet"/> (created on first use: change callbacks can run before the constructor).</summary>
    private SkUiSheetController Sheet => field ??= new SkUiSheetController(this);

    /// <summary>Creates a closed sheet.</summary>
    public SkUiSheet()
    {
        AttachChild(ScrimView);
        AttachChild(TrackView);
    }

    #region Bindable properties

    /// <summary>Bindable property for <see cref="Content"/>.</summary>
    public static readonly BindableProperty ContentProperty = BindableProperty.Create(nameof(Content), typeof(View), BindableDeclaringType, null,
        validateValue: static (_, value) => value is null or ISkUiView,
        propertyChanged: (view, _, value) => ((SkUiSheet)view).PanelView.SetContent((View?)value));

    /// <summary>Bindable property for <see cref="Edge"/>.</summary>
    public static readonly BindableProperty EdgeProperty = BindableProperty.Create(nameof(Edge), typeof(SkUiSheetEdge), BindableDeclaringType, SkUiSheetEdge.Bottom,
        validateValue: static (_, value) => value is SkUiSheetEdge edge && Enum.IsDefined(edge),
        propertyChanged: (view, _, _) => ((SkUiSheet)view).Sheet.OnGeometryChanged());

    /// <summary>Bindable property for <see cref="Detents"/>.</summary>
    public static readonly BindableProperty DetentsProperty = BindableProperty.Create(nameof(Detents), typeof(IList<SkUiSheetDetent>), BindableDeclaringType, null,
        validateValue: SkUiValidate.NotNull,
        defaultValueCreator: _ => new List<SkUiSheetDetent> { SkUiSheetDetent.Fraction(0.5), SkUiSheetDetent.Fraction(1) },
        propertyChanged: (view, _, value) => ((SkUiSheet)view).OnDetentsChanged((IList<SkUiSheetDetent>)value));

    /// <summary>Bindable property for <see cref="SelectedDetentIndex"/> (two-way by default: drags and flings set it).</summary>
    public static readonly BindableProperty SelectedDetentIndexProperty = BindableProperty.Create(nameof(SelectedDetentIndex), typeof(int), BindableDeclaringType, 0,
        BindingMode.TwoWay, validateValue: static (_, value) => value is >= 0,
        propertyChanged: (view, oldValue, value) => ((SkUiSheet)view).OnSelectedDetentIndexChanged((int)oldValue, (int)value));

    /// <summary>Bindable property for <see cref="IsOpen"/> (two-way by default: the user closes it).</summary>
    public static readonly BindableProperty IsOpenProperty = BindableProperty.Create(nameof(IsOpen), typeof(bool), BindableDeclaringType, false,
        BindingMode.TwoWay, propertyChanged: (view, _, value) => ((SkUiSheet)view).Sheet.OnIsOpenChanged((bool)value));

    /// <summary>Bindable property for <see cref="IsModal"/>.</summary>
    public static readonly BindableProperty IsModalProperty = BindableProperty.Create(nameof(IsModal), typeof(bool), BindableDeclaringType, true,
        propertyChanged: (view, _, _) => ((SkUiSheet)view).Sheet.OnIsModalChanged());

    /// <summary>Bindable property for <see cref="ScrimColor"/>.</summary>
    public static readonly BindableProperty ScrimColorProperty = BindableProperty.Create(nameof(ScrimColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, _) => ((SkUiSheet)view).ScrimView.InvalidatePaint());

    /// <summary>Bindable property for <see cref="DismissOnScrimTap"/>.</summary>
    public static readonly BindableProperty DismissOnScrimTapProperty = BindableProperty.Create(nameof(DismissOnScrimTap), typeof(bool), BindableDeclaringType, true);

    /// <summary>Bindable property for <see cref="IsDragEnabled"/>.</summary>
    public static readonly BindableProperty IsDragEnabledProperty = BindableProperty.Create(nameof(IsDragEnabled), typeof(bool), BindableDeclaringType, true,
        propertyChanged: (view, _, _) => ((SkUiSheet)view).OnIsDragEnabledChanged());

    /// <summary>Bindable property for <see cref="HasGrabber"/>.</summary>
    public static readonly BindableProperty HasGrabberProperty = BindableProperty.Create(nameof(HasGrabber), typeof(bool), BindableDeclaringType, true,
        propertyChanged: (view, _, _) => ((SkUiSheet)view).Sheet.OnGeometryChanged());

    /// <summary>Bindable property for <see cref="CornerRadius"/>.</summary>
    public static readonly BindableProperty CornerRadiusProperty = BindableProperty.Create(nameof(CornerRadius), typeof(double), BindableDeclaringType, -1d,
        validateValue: SkUiValidate.NonNegativeOrLook,
        propertyChanged: (view, _, _) => ((SkUiSheet)view).PanelView.InvalidateShape());

    /// <summary>Bindable property for <see cref="Presentation"/>.</summary>
    public static readonly BindableProperty PresentationProperty = BindableProperty.Create(nameof(Presentation), typeof(SkUiSheetPresentation), BindableDeclaringType,
        SkUiSheetPresentation.Sheet, validateValue: static (_, value) => value is SkUiSheetPresentation presentation && Enum.IsDefined(presentation),
        propertyChanged: (view, _, _) => ((SkUiSheet)view).Sheet.OnGeometryChanged());

    /// <summary>Bindable property for <see cref="Title"/>.</summary>
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiSheet)view).PanelView.SetTitle((string?)value));

    /// <summary>Bindable property for <see cref="Description"/>.</summary>
    public static readonly BindableProperty DescriptionProperty = BindableProperty.Create(nameof(Description), typeof(string), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiSheet)view).PanelView.SetDescription((string?)value));

    /// <summary>Bindable property for <see cref="Actions"/>.</summary>
    public static readonly BindableProperty ActionsProperty = BindableProperty.Create(nameof(Actions), typeof(View), BindableDeclaringType, null,
        validateValue: static (_, value) => value is null or ISkUiView,
        propertyChanged: (view, _, value) => ((SkUiSheet)view).PanelView.SetActions((View?)value));

    /// <summary>What the sheet shows below its header (a drawn view; Core content through an <see cref="Core.SkUiCoreHost"/>).</summary>
    public View? Content { get => (View?)GetValue(ContentProperty); set => SetValue(ContentProperty, value); }

    /// <summary>The edge the sheet comes from (default <see cref="SkUiSheetEdge.Bottom"/>; <c>Start</c> and <c>End</c> follow the flow direction).</summary>
    public SkUiSheetEdge Edge { get => (SkUiSheetEdge)GetValue(EdgeProperty); set => SetValue(EdgeProperty, value); }

    /// <summary>
    /// The heights the sheet rests at (default half and full; a side sheet that sets none is full), each measured along the sheet's axis
    /// (a side sheet's width). In XAML: <c>"Fit, 50%, 100%"</c>. A list that raises collection changes is followed.
    /// </summary>
    [TypeConverter(typeof(SkUiSheetDetentsTypeConverter))]
    public IList<SkUiSheetDetent> Detents { get => (IList<SkUiSheetDetent>)GetValue(DetentsProperty); set => SetValue(DetentsProperty, value); }

    /// <summary>The detent the sheet rests at, an index into <see cref="Detents"/> (two-way: drags and flings set it); it opens there.</summary>
    public int SelectedDetentIndex { get => (int)GetValue(SelectedDetentIndexProperty); set => SetValue(SelectedDetentIndexProperty, value); }

    /// <summary>Whether the sheet is open or opening (two-way: the user closes it).</summary>
    public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

    /// <summary>Whether the sheet dims the page with a scrim that takes its pointers, traps keyboard focus and hides the page from screen readers (default <c>true</c>).</summary>
    public bool IsModal { get => (bool)GetValue(IsModalProperty); set => SetValue(IsModalProperty, value); }

    /// <summary>The scrim's color while the sheet is open (default <c>null</c>: the look's <see cref="SkUiLook.SheetScrimColor"/>).</summary>
    public Color? ScrimColor { get => (Color?)GetValue(ScrimColorProperty); set => SetValue(ScrimColorProperty, value); }

    /// <summary>Whether a tap on the scrim closes the sheet (default <c>true</c>); the scrim takes the tap either way.</summary>
    public bool DismissOnScrimTap { get => (bool)GetValue(DismissOnScrimTapProperty); set => SetValue(DismissOnScrimTapProperty, value); }

    /// <summary>Whether the user can drag the sheet between its detents and away (default <c>true</c>).</summary>
    public bool IsDragEnabled { get => (bool)GetValue(IsDragEnabledProperty); set => SetValue(IsDragEnabledProperty, value); }

    /// <summary>Whether the sheet shows a grabber at its inner edge (default <c>true</c>; never on a dialog).</summary>
    public bool HasGrabber { get => (bool)GetValue(HasGrabberProperty); set => SetValue(HasGrabberProperty, value); }

    /// <summary>The corner radius on the edge the sheet opens from, every corner of a dialog, in DIPs (default -1: the look's <see cref="SkUiLook.DefaultSheetCornerRadius"/>).</summary>
    public double CornerRadius { get => (double)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }

    /// <summary>How the sheet shows: from its edge, as a centered dialog, or one by the surface's width (default <see cref="SkUiSheetPresentation.Sheet"/>).</summary>
    public SkUiSheetPresentation Presentation { get => (SkUiSheetPresentation)GetValue(PresentationProperty); set => SetValue(PresentationProperty, value); }

    /// <summary>The title above the content, drawn as a picker popup's (a heading for screen readers); <c>null</c>: none.</summary>
    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>A line of text under the title, in the muted color; <c>null</c>: none.</summary>
    public string? Description { get => (string?)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    /// <summary>A row of the app's (buttons) below the content, padded as a picker popup's buttons; <c>null</c>: none.</summary>
    public View? Actions { get => (View?)GetValue(ActionsProperty); set => SetValue(ActionsProperty, value); }

    /// <summary>Sets <see cref="Content"/> (same as the property setter).</summary>
    public SkUiSheet SetContent(View? value) { ThrowIfNotDrawn(value, nameof(value)); Content = value; return this; }

    /// <summary>Sets <see cref="Edge"/>.</summary>
    public SkUiSheet SetEdge(SkUiSheetEdge value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value), value, null);
        Edge = value;
        return this;
    }

    /// <summary>Sets <see cref="Detents"/> (a copy of <paramref name="value"/>).</summary>
    public SkUiSheet SetDetents(params IEnumerable<SkUiSheetDetent> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Detents = [.. value];
        return this;
    }

    /// <summary>Sets <see cref="SelectedDetentIndex"/>.</summary>
    public SkUiSheet SetSelectedDetentIndex(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        SelectedDetentIndex = value;
        return this;
    }

    /// <summary>Sets <see cref="IsOpen"/> (same as the property setter).</summary>
    public SkUiSheet SetIsOpen(bool value) { IsOpen = value; return this; }

    /// <summary>Sets <see cref="IsModal"/> (same as the property setter).</summary>
    public SkUiSheet SetIsModal(bool value) { IsModal = value; return this; }

    /// <summary>Sets <see cref="ScrimColor"/> (same as the property setter).</summary>
    public SkUiSheet SetScrimColor(Color? value) { ScrimColor = value; return this; }

    /// <summary>Sets <see cref="DismissOnScrimTap"/> (same as the property setter).</summary>
    public SkUiSheet SetDismissOnScrimTap(bool value) { DismissOnScrimTap = value; return this; }

    /// <summary>Sets <see cref="IsDragEnabled"/> (same as the property setter).</summary>
    public SkUiSheet SetIsDragEnabled(bool value) { IsDragEnabled = value; return this; }

    /// <summary>Sets <see cref="HasGrabber"/> (same as the property setter).</summary>
    public SkUiSheet SetHasGrabber(bool value) { HasGrabber = value; return this; }

    /// <summary>Sets <see cref="CornerRadius"/>: DIPs, or -1 for the look's.</summary>
    public SkUiSheet SetCornerRadius(double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        CornerRadius = value;
        return this;
    }

    /// <summary>Sets <see cref="Presentation"/>.</summary>
    public SkUiSheet SetPresentation(SkUiSheetPresentation value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value), value, null);
        Presentation = value;
        return this;
    }

    /// <summary>Sets <see cref="Title"/> (same as the property setter).</summary>
    public SkUiSheet SetTitle(string? value) { Title = value; return this; }

    /// <summary>Sets <see cref="Description"/> (same as the property setter).</summary>
    public SkUiSheet SetDescription(string? value) { Description = value; return this; }

    /// <summary>Sets <see cref="Actions"/> (same as the property setter).</summary>
    public SkUiSheet SetActions(View? value) { ThrowIfNotDrawn(value, nameof(value)); Actions = value; return this; }

    private static void ThrowIfNotDrawn(View? value, string name)
    {
        if (value is not null and not ISkUiView)
            throw new ArgumentException("A sheet shows drawn views; host a native view in an SkUiMauiContentView.", name);
    }

    #endregion

    #region Events

    /// <summary>The sheet finished opening (its motion ended on a detent, or it showed at once).</summary>
    public event EventHandler? Opened;

    /// <summary>The sheet closed: with what <see cref="Close"/> was given, or dismissed.</summary>
    public event EventHandler<SkUiSheetClosedEventArgs>? Closed;

    /// <summary>The detent the sheet rests at changed (<see cref="SelectedDetentIndex"/>), by the user or the app.</summary>
    public event EventHandler<SkUiSelectedIndexChangedEventArgs>? DetentChanged;

    #endregion

    #region Opening and closing

    /// <summary>Opens the sheet at <see cref="SelectedDetentIndex"/>; completes when it is open (at once when it already is).</summary>
    public Task OpenAsync() => Sheet.OpenAsync(() => IsOpen = true);

    /// <summary>Closes the sheet without a result (dismissed); completes when it is closed (at once when it already is).</summary>
    public Task CloseAsync() => Sheet.Close(null, hasResult: false);

    /// <summary>Closes the sheet with <paramref name="result"/>, which <see cref="Closed"/> and <see cref="ShowAsync{TResult}"/> report.</summary>
    public void Close(object? result) => _ = Sheet.Close(result, hasResult: true);

    /// <summary>The user closed the sheet (the scrim, Back, Escape): dismissed, unless it is already closing.</summary>
    internal void Dismiss() => Sheet.Dismiss();

    #endregion

    #region Detents

    private void OnDetentsChanged(IList<SkUiSheetDetent> value)
    {
        // Weakly: a view model's list outlives the page.
        (_detentsListener ??= new SkUiWeakListener<SkUiSheet>(this, static (sheet, change) =>
        {
            if (change.Kind == SkUiChangeKind.Collection)
                sheet.Sheet.OnGeometryChanged();
        })).Listen(value as INotifyCollectionChanged);
        Sheet.OnGeometryChanged();
    }

    private void OnSelectedDetentIndexChanged(int oldValue, int value)
    {
        Sheet.OnSelectedDetentIndexChanged(value);
        DetentChanged?.Invoke(this, new SkUiSelectedIndexChangedEventArgs(oldValue, value));
    }

    /// <summary>Moves to the next detent up (or down), wrapping round from the tallest to the lowest when <paramref name="wraps"/>; returns whether it moved.</summary>
    internal bool StepDetent(bool up, bool wraps) => Sheet.StepDetent(up, wraps);

    #endregion

    #region Geometry

    /// <summary>How much of the sheet shows along its axis now (0: closed).</summary>
    internal double Position => Sheet.Position;

    /// <summary>The resolved detents and geometry (tests).</summary>
    internal SkUiSheetEngine Engine => Sheet.Engine;

    /// <summary>Whether the sheet shows as a dialog now (tests).</summary>
    internal bool IsDialog => Sheet.IsDialog;

    private void OnGeometryChanged() => Sheet.OnGeometryChanged();

    /// <inheritdoc />
    internal override void OnEffectiveFlowDirectionChanged()
    {
        base.OnEffectiveFlowDirectionChanged();
        OnGeometryChanged();
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        // Fills what it is given and asks for nothing: it never sizes the layout it covers.
        new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);

    /// <inheritdoc />
    protected override void ArrangeContent(Size size) => Sheet.Arrange(size);

    #endregion

    #region Drawn over the surface

    private SkUiSurfaceOverlay? _hoistedOn;

    /// <summary>When the sheet last opened (<see cref="SkUiSheetController.OpenedAt"/>).</summary>
    internal long OpenedAt => Sheet.OpenedAt;

    /// <inheritdoc />
    private protected override SkUiView? RenderHost => _hoistedOn;

    /// <summary>The overlay layer the sheet shows on: its own (<see cref="ShowAsync{TResult}"/>) or the one it is drawn on while open.</summary>
    private SkUiSurfaceOverlay? SurfaceOverlayShowing => _hoistedOn ?? Parent as SkUiSurfaceOverlay;

    /// <summary>
    /// An open sheet placed in a layout is drawn, hit and read on its surface root's overlay layer, on top of every sheet opened before
    /// it (one placed earlier in the page, one around its own place, one inside another sheet), while its layout keeps it as a child
    /// (bindings, look, measure, where it is arranged). Returns whether it was moved there now.
    /// </summary>
    private bool Hoist()
    {
        if (Sheet.IsClosed || Parent is SkUiSurfaceOverlay || SkiaParent is null
            || SkUiDiagnostics.GetSurfaceRoot(this) is not { } root || ReferenceEquals(root, this) || IsHidden)
            return false;
        // Only on a surface that draws: a layout around the sheet that is not in its page yet is not a root for good. Drawn on another
        // root's layer (its layout was moved, or joined a page after the sheet hoisted), it moves to this one's.
        if (!root.HasLiveSurface || _hoistedOn is not null && ReferenceEquals(_hoistedOn, root.OverlayIfAny))
            return false;
        Unhoist();
        var overlay = root.SurfaceOverlay;
        _hoistedOn = overlay; // first: what it marks from now on reaches the layer
        overlay.Hoist(this); // its look stays its layout's: drawn nodes resolve looks through logical parents
        return true;
    }

    /// <summary>The sheet or a layout around it is hidden (<see cref="VisualElement.IsVisible"/>): it shows nothing and traps nothing.</summary>
    private bool IsHidden
    {
        get
        {
            for (SkUiView? node = this; node is not null; node = node.SkiaParent)
                if (!node.IsVisible)
                    return true;
            return false;
        }
    }

    /// <summary>
    /// An open sheet's <see cref="SkUiView.IsShown"/> changed: hidden (a layout around it hidden, its surface released), it is no longer
    /// drawn over the surface nor its modal pane, and stays open; shown again, it is both again.
    /// </summary>
    private void OnShownChanged(object? sender, EventArgs e)
    {
        if (Sheet.IsClosed)
            return;
        if (IsShown)
        {
            Hoist();
            Sheet.EnsureModal();
        }
        else
        {
            Unhoist();
            Sheet.LeaveModal();
            // On an overlay layer whose surface is released (its page is gone): nothing can close it any more, so it closes dismissed at
            // once, and what awaits it (ShowAsync, a popup request) completes.
            if (Parent is SkUiSurfaceOverlay && SkUiDiagnostics.GetSurfaceRoot(this)?.HasLiveSurface != true)
                Dismiss();
        }
    }

    /// <summary>Draws the sheet in its layout again.</summary>
    private void Unhoist()
    {
        if (_hoistedOn is not { } overlay)
            return;
        _hoistedOn = null;
        overlay.Unhoist(this);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Drawn on the overlay layer, the sheet is placed where its layout arranged it, in the surface's coordinates: the layout's bounds
    /// in the surface (through its ancestors' offsets, transforms and scrolling) plus its own frame.
    /// </remarks>
    internal override void OnGetRenderProps(ref SkUiRenderProps props)
    {
        base.OnGetRenderProps(ref props);
        if (_hoistedOn is null || SkiaParent is not { } parent || SkUiDiagnostics.GetRootBounds(parent) is not { } bounds)
            return;
        props.X = (float)(bounds.X + Frame.X);
        props.Y = (float)(bounds.Y + Frame.Y);
    }

    #endregion

    #region Covered native views

    /// <inheritdoc />
    /// <remarks>See <see cref="SkUiSheetController.AddOverlayCoverage"/>: a closed sheet covers nothing.</remarks>
    internal override void AddOverlayCoverage(List<Rect> rects) => Sheet.AddOverlayCoverage(rects, SkUiMauiContentView.RootRelativeFrame(this));

    #endregion

    #region Modal behaviour

    private void OnIsDragEnabledChanged()
    {
        TrackView.Controller.IsUserScrollEnabled = IsDragEnabled;
        if (!IsDragEnabled)
            TrackView.CancelGestures();
    }

    /// <inheritdoc />
    bool ISkUiKeyHandler.OnKeyDown(in SkUiKeyEvent key) => Sheet.OnKeyDown(key);

    /// <summary>Back was pressed while this sheet is the topmost modal pane: it closes; returns whether it took the press.</summary>
    internal bool OnBackPressed() => Sheet.OnBackPressed();

    /// <inheritdoc />
    /// <remarks>Runs when the sheet or an ancestor joins or leaves a tree.</remarks>
    protected override void OnAnimationRootChanged(bool subtreeDetached = false)
    {
        base.OnAnimationRootChanged(subtreeDetached);
        if (Sheet.IsClosed)
            return;
        // Out of its surface while open (it or a layout around it was removed, or is being moved: MAUI moves a view by removing and
        // adding it): it lets go of the surface (the modal pane, Back) and stays open; back in a surface, it is that one's modal pane.
        if (subtreeDetached)
        {
            Unhoist();
            Sheet.LeaveModal();
        }
        else
        {
            Hoist();
            Sheet.EnsureModal();
        }
    }

    #endregion

    #region Tree

    /// <inheritdoc />
    internal override IEnumerable<ISkUiView> SkiaChildren
    {
        get
        {
            yield return ScrimView;
            yield return TrackView;
        }
    }

    /// <inheritdoc />
    /// <remarks>The sheet itself takes no pointers: its scrim and its panel do; elsewhere they reach the page.</remarks>
    internal override bool HitsSelfAt(Point local) => false;

    /// <inheritdoc />
    /// <remarks>The sheet's background is its panel's: the full-size sheet draws nothing itself.</remarks>
    protected override void OnPaintBackground(SkiaSharp.SKCanvas canvas) { }

    /// <inheritdoc />
    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        switch (propertyName)
        {
            case nameof(Background):
            case nameof(BackgroundColor):
            case nameof(IsEnabled):
                PanelView.InvalidatePaint();
                break;
            case nameof(AutomationId):
                ScrimView.TakeAutomationId(AutomationId, ScrimAutomationIdSuffix);
                PanelView.Grabber.TakeAutomationId(AutomationId, GrabberAutomationIdSuffix);
                break;
        }
    }

    #endregion

    #region Showing a sheet over a surface

    /// <summary>
    /// Opens a sheet showing <paramref name="content"/> over the whole surface of <paramref name="anchor"/> (on its root's overlay layer,
    /// above everything else in it, other sheets opened before included) and completes with the value given to <see cref="Close"/>
    /// when that is a <typeparamref name="TResult"/>, or <c>default</c> when the sheet is dismissed or <paramref name="cancellationToken"/>
    /// closes it. <paramref name="configure"/> sets the sheet up before it opens (title, actions, detents, presentation); content that
    /// closes the sheet with a result keeps the sheet it is given there.
    /// </summary>
    /// <exception cref="InvalidOperationException"><paramref name="anchor"/> is not in a surface.</exception>
    public static async Task<TResult?> ShowAsync<TResult>(SkUiView anchor, View content, Action<SkUiSheet>? configure = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(content);
        ThrowIfNotDrawn(content, nameof(content));
        var root = SkUiDiagnostics.GetSurfaceRoot(anchor) ?? throw new InvalidOperationException("The anchor is not in a drawn surface.");
        if (cancellationToken.IsCancellationRequested)
            return default;
        var sheet = new SkUiSheet { Content = content };
        configure?.Invoke(sheet);
        TResult? result = default;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sheet.Closed += (_, args) =>
        {
            if (!args.IsDismissed && args.Result is TResult typed)
                result = typed;
            root.SurfaceOverlay.Remove(sheet);
            done.TrySetResult();
        };
        sheet.Sheet.OnShowing(); // configure may have set it open
        root.SurfaceOverlay.Add(sheet);
        sheet.IsOpen = true;
        // Registered once open: a token cancelled meanwhile closes it right here (a dismiss of a closed sheet would do nothing).
        var dispatcher = Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread();
        await using var registration = cancellationToken.Register(() =>
        {
            if (dispatcher?.IsDispatchRequired == true)
                dispatcher.Dispatch(sheet.Dismiss);
            else
                sheet.Dismiss();
        });
        await done.Task.ConfigureAwait(true);
        return result;
    }

    #endregion

    #region The shared behaviour's owner

    SkUiSheetController ISkUiSheetPane.SheetController => Sheet;

    ISkUiRenderable ISkUiSheetOwner.Node => this;

    SkUiScrollController ISkUiSheetOwner.TrackController => TrackView.Controller;

    ISkUiAnimationTarget ISkUiSheetOwner.PanelPart => PanelView;

    ISkUiAnimationTarget ISkUiSheetOwner.ScrimPart => ScrimView;

    ISkUiAccessibleNode? ISkUiSheetOwner.TitleNode => PanelView.TitleLabel;

    void ISkUiSheetOwner.WriteIsOpen(bool value) => this.WriteBack(IsOpenProperty, value);

    void ISkUiSheetOwner.WriteSelectedDetentIndex(int value) => this.WriteBack(SelectedDetentIndexProperty, value);

    bool ISkUiSheetOwner.IsRightToLeft => IsRightToLeft;

    IReadOnlyList<SkUiSheetDetent>? ISkUiSheetOwner.SetDetents => IsSet(DetentsProperty) ? ReadOnly(Detents) : null;

    IReadOnlyList<SkUiSheetDetent> ISkUiSheetOwner.DefaultDetents => ReadOnly(Detents);

    private static IReadOnlyList<SkUiSheetDetent> ReadOnly(IList<SkUiSheetDetent> detents) => detents as IReadOnlyList<SkUiSheetDetent> ?? [.. detents];

    SkUiSurfaceOverlay? ISkUiSheetOwner.Overlay => SurfaceOverlayShowing;

    bool ISkUiSheetOwner.IsHidden => IsHidden;

    void ISkUiSheetOwner.SetScrimVisible(bool value) => ScrimView.IsVisible = value;

    void ISkUiSheetOwner.SetTrackVisible(bool value) => TrackView.IsVisible = value;

    double ISkUiSheetOwner.FitPanel(double cross, Thickness padding, bool horizontal) => PanelView.Fit(cross, padding, horizontal);

    void ISkUiSheetOwner.LayoutPanel(Rect frame, Thickness padding, double grabberBand) => PanelView.Layout(frame, padding, grabberBand);

    void ISkUiSheetOwner.SetTrackGeometry(ScrollOrientation orientation, Size extent)
    {
        TrackView.Orientation = orientation;
        StripView.Extent = extent;
    }

    void ISkUiSheetOwner.ArrangeParts(Size size)
    {
        var full = new Rect(0, 0, size.Width, size.Height);
        ((IView)ScrimView).Measure(size.Width, size.Height);
        ((IView)ScrimView).Arrange(full);
        ((IView)TrackView).Measure(size.Width, size.Height);
        ((IView)TrackView).Arrange(full);
    }

    void ISkUiSheetOwner.InvalidatePanelShape() => PanelView.InvalidateShape();

    void ISkUiSheetOwner.ForgetScrimLinks() => ScrimView.ForgetLinks();

    void ISkUiSheetOwner.InvalidateLayout() => InvalidateMeasureOverride();

    void ISkUiSheetOwner.OnOpening(bool wasClosed)
    {
        if (wasClosed)
            IsShownChanged += OnShownChanged;
        // Over every sheet opened before it, wherever it is placed (opened again while closing: back on top).
        if (!Hoist() && SurfaceOverlayShowing is { } overlay)
            overlay.UpdateOrder();
    }

    void ISkUiSheetOwner.OnClosed()
    {
        IsShownChanged -= OnShownChanged;
        Unhoist();
    }

    void ISkUiSheetOwner.RaiseOpened() => Opened?.Invoke(this, EventArgs.Empty);

    void ISkUiSheetOwner.RaiseClosed(SkUiSheetClosedEventArgs args) => Closed?.Invoke(this, args);

    #endregion
}
