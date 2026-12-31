using System.Collections.ObjectModel;
using System.ComponentModel;
using MauiSkiaUi.Rendering;

namespace MauiSkiaUi.Core;

/// <summary>
/// The Core twin of <see cref="SkUiSheet"/>: a drawn sheet that slides in from an edge (<see cref="Edge"/>) over the surface and rests on
/// <see cref="Detents"/>, or a centered card (<see cref="Presentation"/>), with an optional title, description and action row around
/// its <see cref="Content"/>. The user drags it between detents and away, flings it, taps the scrim, presses Back or Escape; the app
/// closes it with <see cref="Close"/> and <see cref="CloseAsync"/>. Its parts are Core nodes and it behaves as the SkUi sheet does (the
/// same engine): motions on the render thread, a modal sheet that dims the surface, traps keyboard focus, is a pane for screen readers
/// and freezes the hosted native views it covers.
/// </summary>
/// <remarks>
/// <para>
/// A Core sheet shows over the whole surface of a Core node (<see cref="ShowAsync{TResult}(SkUiCoreNode, CancellationToken)"/>, or the
/// static <see cref="ShowAsync{TResult}(SkUiCoreNode, SkUiCoreNode, Action{SkUiCoreSheet}?, CancellationToken)"/> that builds one), on
/// the surface's overlay layer above everything else in it, other sheets opened before included. It is not placed in a Core tree: one
/// added to a panel draws nothing.
/// </para>
/// <para>
/// A sheet is drawn inside its surface: it cannot draw over native chrome outside it (a Shell tab bar), and hosted native views it covers
/// are frozen as snapshots while it shows.
/// </para>
/// </remarks>
public partial class SkUiCoreSheet : SkUiCoreNode, ISkUiKeyHandler, ISkUiSheetOwner, ISkUiSheetPane
{
    /// <summary>Appended to the sheet's <see cref="SkUiCoreNode.AutomationId"/> for its scrim's.</summary>
    public const string ScrimAutomationIdSuffix = SkUiSheet.ScrimAutomationIdSuffix;

    /// <summary>Appended to the sheet's <see cref="SkUiCoreNode.AutomationId"/> for its grabber's.</summary>
    public const string GrabberAutomationIdSuffix = SkUiSheet.GrabberAutomationIdSuffix;

    private static readonly ReadOnlyCollection<SkUiSheetDetent> DefaultDetentList = new([SkUiSheetDetent.Fraction(0.5), SkUiSheetDetent.Fraction(1)]);

    private Track? _track;
    private Strip? _strip;
    private Panel? _panel;
    private Scrim? _scrim;
    private SkUiCoreSheetHost? _host;
    private TaskCompletionSource<SkUiSheetClosedEventArgs>? _shown;
    private SkUiCoreNode? _content;
    private SkUiSheetEdge _edge;
    private IReadOnlyList<SkUiSheetDetent> _detents = DefaultDetentList;
    private bool _detentsSet;
    private int _selectedDetentIndex;
    private bool _isOpen;
    private bool _isModal = true;
    private Color? _scrimColor;
    private bool _dismissOnScrimTap = true;
    private bool _isDragEnabled = true;
    private bool _hasGrabber = true;
    private double _cornerRadius = -1;
    private SkUiSheetPresentation _presentation;
    private string? _title;
    private string? _description;
    private SkUiCoreNode? _actions;

    /// <summary>Creates a closed sheet; <see cref="ShowAsync{TResult}(SkUiCoreNode, CancellationToken)"/> shows it.</summary>
    public SkUiCoreSheet()
    {
        ScrimView.AttachTo(this);
        TrackView.AttachTo(this);
        PropertyChanged += OnOwnPropertyChanged;
    }

    /// <summary>The sheet's behaviour, shared with <see cref="SkUiSheet"/>.</summary>
    private SkUiSheetController Sheet => field ??= new SkUiSheetController(this);

    #region Properties

    /// <summary>What the sheet shows below its header.</summary>
    public SkUiCoreNode? Content { get => _content; set => SetContent(value); }

    /// <summary>The edge the sheet comes from (default <see cref="SkUiSheetEdge.Bottom"/>; <c>Start</c> and <c>End</c> follow the flow direction).</summary>
    public SkUiSheetEdge Edge { get => _edge; set => SetEdge(value); }

    /// <summary>
    /// The heights the sheet rests at (default half and full; a side sheet that sets none is full), each measured along the sheet's axis
    /// (a side sheet's width).
    /// </summary>
    public IReadOnlyList<SkUiSheetDetent> Detents { get => _detents; set => SetDetents(value); }

    /// <summary>The detent the sheet rests at, an index into <see cref="Detents"/> (drags and flings set it); it opens there.</summary>
    public int SelectedDetentIndex { get => _selectedDetentIndex; set => SetSelectedDetentIndex(value); }

    /// <summary>
    /// Whether the sheet is open or opening (the user closes it). A sheet opens over a surface while
    /// <see cref="ShowAsync{TResult}(SkUiCoreNode, CancellationToken)"/> shows it; <c>false</c> closes it.
    /// </summary>
    public bool IsOpen { get => _isOpen; set => SetIsOpen(value); }

    /// <summary>Whether the sheet dims the surface with a scrim that takes its pointers, traps keyboard focus and hides the rest from screen readers (default <c>true</c>).</summary>
    public bool IsModal { get => _isModal; set => SetIsModal(value); }

    /// <summary>The scrim's color while the sheet is open (default <c>null</c>: the look's <see cref="SkUiLook.SheetScrimColor"/>).</summary>
    public Color? ScrimColor { get => _scrimColor; set => SetScrimColor(value); }

    /// <summary>Whether a tap on the scrim closes the sheet (default <c>true</c>); the scrim takes the tap either way.</summary>
    public bool DismissOnScrimTap { get => _dismissOnScrimTap; set => SetDismissOnScrimTap(value); }

    /// <summary>Whether the user can drag the sheet between its detents and away (default <c>true</c>).</summary>
    public bool IsDragEnabled { get => _isDragEnabled; set => SetIsDragEnabled(value); }

    /// <summary>Whether the sheet shows a grabber at its inner edge (default <c>true</c>; never on a dialog).</summary>
    public bool HasGrabber { get => _hasGrabber; set => SetHasGrabber(value); }

    /// <summary>The corner radius on the edge the sheet opens from, every corner of a dialog, in DIPs (default -1: the look's <see cref="SkUiLook.DefaultSheetCornerRadius"/>).</summary>
    public double CornerRadius { get => _cornerRadius; set => SetCornerRadius(value); }

    /// <summary>How the sheet shows: from its edge, as a centered dialog, or one by the surface's width (default <see cref="SkUiSheetPresentation.Sheet"/>).</summary>
    public SkUiSheetPresentation Presentation { get => _presentation; set => SetPresentation(value); }

    /// <summary>The title above the content, drawn as a picker popup's (a heading for screen readers); <c>null</c>: none.</summary>
    public string? Title { get => _title; set => SetTitle(value); }

    /// <summary>A line of text under the title, in the muted color; <c>null</c>: none.</summary>
    public string? Description { get => _description; set => SetDescription(value); }

    /// <summary>A row of the app's (buttons) below the content, padded as a picker popup's buttons; <c>null</c>: none.</summary>
    public SkUiCoreNode? Actions { get => _actions; set => SetActions(value); }

    /// <summary>Sets <see cref="Content"/>.</summary>
    public SkUiCoreSheet SetContent(SkUiCoreNode? value)
    {
        if (ReferenceEquals(_content, value))
            return this;
        ThrowIfHostedElsewhere(value);
        PanelView.SetContent(value); // throws when it already has a parent
        SetProperty(ref _content, value, nameof(Content));
        return this;
    }

    /// <summary>Sets <see cref="Edge"/>.</summary>
    public SkUiCoreSheet SetEdge(SkUiSheetEdge value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value), value, null);
        if (SetProperty(ref _edge, value, nameof(Edge)))
            Sheet.OnGeometryChanged();
        return this;
    }

    /// <summary>Sets <see cref="Detents"/> (a copy of <paramref name="value"/>).</summary>
    public SkUiCoreSheet SetDetents(params IEnumerable<SkUiSheetDetent> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _detentsSet = true;
        SetProperty(ref _detents, new ReadOnlyCollection<SkUiSheetDetent>([.. value]), nameof(Detents));
        Sheet.OnGeometryChanged();
        return this;
    }

    /// <summary>Sets <see cref="SelectedDetentIndex"/>.</summary>
    public SkUiCoreSheet SetSelectedDetentIndex(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        var oldValue = _selectedDetentIndex;
        if (SetProperty(ref _selectedDetentIndex, value, nameof(SelectedDetentIndex)))
        {
            Sheet.OnSelectedDetentIndexChanged(value);
            DetentChanged?.Invoke(this, new SkUiSelectedIndexChangedEventArgs(oldValue, value));
        }
        return this;
    }

    /// <summary>Sets <see cref="IsOpen"/>.</summary>
    public SkUiCoreSheet SetIsOpen(bool value)
    {
        if (SetProperty(ref _isOpen, value, nameof(IsOpen)))
            Sheet.OnIsOpenChanged(value);
        return this;
    }

    /// <summary>Sets <see cref="IsModal"/>.</summary>
    public SkUiCoreSheet SetIsModal(bool value)
    {
        if (SetProperty(ref _isModal, value, nameof(IsModal)))
            Sheet.OnIsModalChanged();
        return this;
    }

    /// <summary>Sets <see cref="ScrimColor"/>.</summary>
    public SkUiCoreSheet SetScrimColor(Color? value)
    {
        if (SetProperty(ref _scrimColor, value, nameof(ScrimColor)))
            ScrimView.InvalidatePaint();
        return this;
    }

    /// <summary>Sets <see cref="DismissOnScrimTap"/>.</summary>
    public SkUiCoreSheet SetDismissOnScrimTap(bool value)
    {
        SetProperty(ref _dismissOnScrimTap, value, nameof(DismissOnScrimTap));
        return this;
    }

    /// <summary>Sets <see cref="IsDragEnabled"/>.</summary>
    public SkUiCoreSheet SetIsDragEnabled(bool value)
    {
        if (!SetProperty(ref _isDragEnabled, value, nameof(IsDragEnabled)))
            return this;
        TrackView.Controller.IsUserScrollEnabled = value;
        if (!value)
            TrackView.CancelGestures();
        return this;
    }

    /// <summary>Sets <see cref="HasGrabber"/>.</summary>
    public SkUiCoreSheet SetHasGrabber(bool value)
    {
        if (SetProperty(ref _hasGrabber, value, nameof(HasGrabber)))
            Sheet.OnGeometryChanged();
        return this;
    }

    /// <summary>Sets <see cref="CornerRadius"/>: DIPs, or -1 for the look's.</summary>
    public SkUiCoreSheet SetCornerRadius(double value)
    {
        SkUiValidate.ThrowIfNotNonNegativeOrLook(value, nameof(value));
        if (SetProperty(ref _cornerRadius, value, nameof(CornerRadius)))
            PanelView.InvalidateShape();
        return this;
    }

    /// <summary>Sets <see cref="Presentation"/>.</summary>
    public SkUiCoreSheet SetPresentation(SkUiSheetPresentation value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value), value, null);
        if (SetProperty(ref _presentation, value, nameof(Presentation)))
            Sheet.OnGeometryChanged();
        return this;
    }

    /// <summary>Sets <see cref="Title"/>.</summary>
    public SkUiCoreSheet SetTitle(string? value)
    {
        if (SetProperty(ref _title, value, nameof(Title)))
            PanelView.SetTitle(value);
        return this;
    }

    /// <summary>Sets <see cref="Description"/>.</summary>
    public SkUiCoreSheet SetDescription(string? value)
    {
        if (SetProperty(ref _description, value, nameof(Description)))
            PanelView.SetDescription(value);
        return this;
    }

    /// <summary>Sets <see cref="Actions"/>.</summary>
    public SkUiCoreSheet SetActions(SkUiCoreNode? value)
    {
        if (ReferenceEquals(_actions, value))
            return this;
        ThrowIfHostedElsewhere(value);
        PanelView.SetActions(value); // throws when it already has a parent
        SetProperty(ref _actions, value, nameof(Actions));
        return this;
    }

    private void OnOwnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Background):
            case nameof(IsEnabled):
                PanelView.InvalidatePaint();
                break;
            case nameof(AutomationId):
                ScrimView.TakeAutomationId(AutomationId, ScrimAutomationIdSuffix);
                PanelView.Grabber.TakeAutomationId(AutomationId, GrabberAutomationIdSuffix);
                break;
            case nameof(IsVisible):
                OnVisibilityChanged();
                break;
        }
    }

    /// <summary>
    /// The sheet was hidden or shown again while open, as an <see cref="SkUiSheet"/> hidden with its layout: hidden, it stays open but is
    /// not the modal pane and covers nothing; shown again, it is both again.
    /// </summary>
    private void OnVisibilityChanged()
    {
        if (Sheet.IsClosed)
            return;
        if (IsHiddenNow)
            Sheet.LeaveModal();
        else
            Sheet.EnsureModal();
        Sheet.UpdateCoverage();
    }

    /// <summary>
    /// Whether the sheet, its host or a view around the host (the overlay layer, the surface root) is hidden: it shows nothing, traps
    /// nothing and covers nothing (as <see cref="SkUiSheet"/>, which looks at the views around it).
    /// </summary>
    private bool IsHiddenNow
    {
        get
        {
            if (!IsVisible)
                return true;
            for (SkUiView? view = _host; view is not null; view = view.SkiaParent)
            {
                if (!view.IsVisible)
                    return true;
            }
            return false;
        }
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

    /// <summary>
    /// Opens the sheet at <see cref="SelectedDetentIndex"/>; completes when it is open (at once when it already is). A sheet opens over a
    /// surface while <see cref="ShowAsync{TResult}(SkUiCoreNode, CancellationToken)"/> shows it (one closing there opens again).
    /// </summary>
    public Task OpenAsync() => Sheet.OpenAsync(() => SetIsOpen(true));

    /// <summary>Closes the sheet without a result (dismissed); completes when it is closed (at once when it already is).</summary>
    public Task CloseAsync() => Sheet.Close(null, hasResult: false);

    /// <summary>Closes the sheet with <paramref name="result"/>, which <see cref="Closed"/> and <see cref="ShowAsync{TResult}(SkUiCoreNode, CancellationToken)"/> report.</summary>
    public void Close(object? result) => _ = Sheet.Close(result, hasResult: true);

    /// <summary>The user closed the sheet (the scrim, Back, Escape): dismissed, unless it is already closing.</summary>
    internal void Dismiss() => Sheet.Dismiss();

    /// <summary>Moves to the next detent up (or down), wrapping round when <paramref name="wraps"/>; returns whether it moved.</summary>
    internal bool StepDetent(bool up, bool wraps) => Sheet.StepDetent(up, wraps);

    /// <summary>How much of the sheet shows along its axis now (0: closed).</summary>
    internal double Position => Sheet.Position;

    /// <summary>The resolved detents and geometry (tests).</summary>
    internal SkUiSheetEngine Engine => Sheet.Engine;

    /// <summary>Whether the sheet shows as a dialog now (tests).</summary>
    internal bool IsDialog => Sheet.IsDialog;

    /// <summary>The host on the overlay layer while the sheet shows (tests).</summary>
    internal SkUiCoreHost? Host => _host;

    /// <summary>
    /// The root of another host's Core tree has no parent, so the panel's own parent check lets it through: it would be in two trees at
    /// once, its host still owning it (as <see cref="SkUiCoreHost.SetContent"/> refuses such a root).
    /// </summary>
    private static void ThrowIfHostedElsewhere(SkUiCoreNode? value)
    {
        if (value?.HostOwner is not null)
            throw new InvalidOperationException("The node is the content of an SkUiCoreHost: remove it from that host first.");
    }

    /// <summary>Back was pressed while this sheet is the topmost modal pane: it closes; returns whether it took the press.</summary>
    internal bool OnBackPressed() => Sheet.OnBackPressed();

    #endregion

    #region Showing a sheet over a surface

    /// <summary>
    /// Shows this sheet over the whole surface of <paramref name="anchor"/> (on its root's overlay layer, above everything else in it,
    /// other sheets opened before included) and completes with the value given to <see cref="Close"/> when that is a
    /// <typeparamref name="TResult"/>, or <c>default</c> when the sheet is dismissed or <paramref name="cancellationToken"/> closes it.
    /// The sheet is taken off the surface when it closes, and can be shown again.
    /// </summary>
    /// <exception cref="InvalidOperationException"><paramref name="anchor"/> is not in a surface, or the sheet already shows.</exception>
    public async Task<TResult?> ShowAsync<TResult>(SkUiCoreNode anchor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        var root = SkUiDiagnostics.GetSurfaceRoot(anchor) ?? throw new InvalidOperationException("The anchor is not in a drawn surface.");
        if (_host is not null)
            throw new InvalidOperationException("The sheet already shows.");
        if (Parent is not null)
            throw new InvalidOperationException("A Core sheet is not placed in a Core tree: remove it from its parent first.");
        if (cancellationToken.IsCancellationRequested)
            return default;
        // Completed as the sheet closes, before Closed is raised: an app's Closed handler (one that shows the sheet again, or throws)
        // neither runs before the sheet is off the surface nor keeps this from completing.
        var shown = new TaskCompletionSource<SkUiSheetClosedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        _shown = shown;
        var host = new SkUiCoreSheetHost(this);
        _host = host;
        Sheet.OnShowing();
        root.SurfaceOverlay.Add(host);
        SetIsOpen(true); // set open before it showed: already opening, it starts once it is laid out on the surface
        // Registered once open: a token cancelled meanwhile closes it right here (a dismiss of a closed sheet would do nothing).
        var dispatcher = Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread();
        await using var registration = cancellationToken.Register(() =>
        {
            if (dispatcher?.IsDispatchRequired == true)
                dispatcher.Dispatch(Dismiss);
            else
                Dismiss();
        });
        var closed = await shown.Task.ConfigureAwait(true);
        return !closed.IsDismissed && closed.Result is TResult typed ? typed : default;
    }

    /// <summary>
    /// Takes the closed sheet off the surface it showed on (from the controller as it closes, before Closed is raised, as an
    /// <see cref="SkUiSheet"/> leaves the overlay layer then), so it can be shown again from a Closed handler.
    /// </summary>
    private void TakeOffSurface()
    {
        if (_host is not { } host)
            return;
        _host = null;
        if (host.Parent is SkUiSurfaceOverlay overlay)
            overlay.Remove(host);
        host.SetContent(null);
    }

    /// <summary>
    /// Opens a sheet showing <paramref name="content"/> over the whole surface of <paramref name="anchor"/> and completes with the value
    /// given to <see cref="Close"/> when that is a <typeparamref name="TResult"/>, or <c>default</c> when the sheet is dismissed or
    /// <paramref name="cancellationToken"/> closes it. <paramref name="configure"/> sets the sheet up before it opens (title, actions,
    /// detents, presentation); content that closes the sheet with a result keeps the sheet it is given there.
    /// </summary>
    /// <exception cref="InvalidOperationException"><paramref name="anchor"/> is not in a surface.</exception>
    public static Task<TResult?> ShowAsync<TResult>(SkUiCoreNode anchor, SkUiCoreNode content, Action<SkUiCoreSheet>? configure = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(content);
        if (SkUiDiagnostics.GetSurfaceRoot(anchor) is null)
            throw new InvalidOperationException("The anchor is not in a drawn surface.");
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult<TResult?>(default);
        var sheet = new SkUiCoreSheet().SetContent(content);
        configure?.Invoke(sheet);
        return sheet.ShowAsync<TResult>(anchor, cancellationToken);
    }

    /// <summary>
    /// The host's <see cref="SkUiView.IsShown"/> changed: hidden (its surface released), the sheet is no longer its modal pane, and stays
    /// open; shown again, it is again. On a surface that is gone nothing can close it any more: it closes dismissed at once.
    /// </summary>
    internal void OnHostShownChanged(bool isShown)
    {
        if (Sheet.IsClosed)
            return;
        if (isShown)
        {
            Sheet.EnsureModal();
            Sheet.UpdateCoverage();
            return;
        }
        Sheet.LeaveModal();
        if (SkUiDiagnostics.GetSurfaceRoot(this)?.HasLiveSurface != true)
            Dismiss();
        else
            Sheet.UpdateCoverage(); // hidden with a view around its host: it covers nothing meanwhile
    }

    /// <summary>What the sheet covers on its overlay layer, laid out at <paramref name="bounds"/> (root-relative).</summary>
    internal void AddOverlayCoverage(List<Rect> rects, Rect bounds)
    {
        if (!IsHiddenNow)
            Sheet.AddOverlayCoverage(rects, bounds);
    }

    #endregion

    #region Tree and layout

    /// <inheritdoc />
    internal override IReadOnlyList<IVisualTreeElement> VisualChildren => [ScrimView, TrackView];

    /// <inheritdoc />
    internal override void AddRenderChildren(List<ISkUiRenderable> children)
    {
        children.Add(ScrimView);
        children.Add(TrackView);
    }

    /// <inheritdoc />
    /// <remarks>The sheet itself takes no pointers: its scrim and its panel do; elsewhere they reach the surface.</remarks>
    internal override bool HitsSelfAt(Point local) => false;

    /// <inheritdoc />
    /// <remarks>The sheet's background is its panel's: the full-size sheet draws nothing itself.</remarks>
    protected override void OnPaintBackground(SkiaSharp.SKCanvas canvas) { }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        // Fills what it is given and asks for nothing.
        new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);

    /// <inheritdoc />
    protected override void ArrangeContent(Size size) => Sheet.Arrange(size);

    /// <inheritdoc />
    internal override void OnEffectiveFlowDirectionChanged()
    {
        base.OnEffectiveFlowDirectionChanged();
        Sheet.OnGeometryChanged();
    }

    /// <inheritdoc />
    bool ISkUiKeyHandler.OnKeyDown(in SkUiKeyEvent key) => Sheet.OnKeyDown(key);

    #endregion

    #region The shared behaviour's owner

    SkUiSheetController ISkUiSheetPane.SheetController => Sheet;

    ISkUiRenderable ISkUiSheetOwner.Node => this;

    SkUiScrollController ISkUiSheetOwner.TrackController => TrackView.Controller;

    ISkUiAnimationTarget ISkUiSheetOwner.PanelPart => PanelView;

    ISkUiAnimationTarget ISkUiSheetOwner.ScrimPart => ScrimView;

    ISkUiAccessibleNode? ISkUiSheetOwner.TitleNode => PanelView.TitleLabel;

    void ISkUiSheetOwner.WriteIsOpen(bool value) => SetIsOpen(value);

    void ISkUiSheetOwner.WriteSelectedDetentIndex(int value) => SetSelectedDetentIndex(value);

    bool ISkUiSheetOwner.IsRightToLeft => IsRightToLeft;

    IReadOnlyList<SkUiSheetDetent>? ISkUiSheetOwner.SetDetents => _detentsSet ? _detents : null;

    IReadOnlyList<SkUiSheetDetent> ISkUiSheetOwner.DefaultDetents => _detents;

    bool ISkUiSheetOwner.IsHidden => IsHiddenNow;

    SkUiSurfaceOverlay? ISkUiSheetOwner.Overlay => _host?.Parent as SkUiSurfaceOverlay;

    void ISkUiSheetOwner.SetScrimVisible(bool value) => ScrimView.SetIsVisible(value);

    void ISkUiSheetOwner.SetTrackVisible(bool value) => TrackView.SetIsVisible(value);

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
        ScrimView.Measure(size.Width, size.Height);
        ScrimView.Arrange(full);
        TrackView.Measure(size.Width, size.Height);
        TrackView.Arrange(full);
    }

    void ISkUiSheetOwner.InvalidatePanelShape() => PanelView.InvalidateShape();

    void ISkUiSheetOwner.ForgetScrimLinks() => ScrimView.ForgetLinks();

    void ISkUiSheetOwner.InvalidateLayout() => InvalidateMeasure();

    void ISkUiSheetOwner.OnOpening(bool wasClosed)
    {
        // Opened again while closing: back on top of every sheet opened before it.
        if (_host?.Parent is SkUiSurfaceOverlay overlay)
            overlay.UpdateOrder();
    }

    void ISkUiSheetOwner.OnClosed() => TakeOffSurface();

    void ISkUiSheetOwner.RaiseOpened() => Opened?.Invoke(this, EventArgs.Empty);

    void ISkUiSheetOwner.RaiseClosed(SkUiSheetClosedEventArgs args)
    {
        var shown = _shown;
        _shown = null;
        shown?.TrySetResult(args); // continues later (asynchronously): a handler below may show the sheet again meanwhile
        Closed?.Invoke(this, args);
    }

    #endregion
}

/// <summary>
/// Hosts a <see cref="SkUiCoreSheet"/> on a surface's overlay layer while it shows: it takes no pointers itself, reports what the sheet
/// covers, and is the sheet among the layer's sheets (open order, the topmost to close).
/// </summary>
internal sealed class SkUiCoreSheetHost : SkUiCoreHost, ISkUiSheetPane
{
    private readonly SkUiCoreSheet _sheet;

    public SkUiCoreSheetHost(SkUiCoreSheet sheet)
    {
        _sheet = sheet;
        SetContent(sheet);
        IsShownChanged += OnShownChanged;
    }

    public SkUiSheetController SheetController => ((ISkUiSheetPane)_sheet).SheetController;

    private void OnShownChanged(object? sender, EventArgs e) => _sheet.OnHostShownChanged(IsShown);

    /// <inheritdoc />
    internal override bool HitsSelfAt(Point local) => false;

    /// <inheritdoc />
    internal override void AddOverlayCoverage(List<Rect> rects) => _sheet.AddOverlayCoverage(rects, SkUiMauiContentView.RootRelativeFrame(this));
}
