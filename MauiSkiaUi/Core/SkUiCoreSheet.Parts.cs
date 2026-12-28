using MauiSkiaUi.Rendering;
using SkiaSharp;

namespace MauiSkiaUi.Core;

public partial class SkUiCoreSheet
{
    private Track TrackView => _track ??= new Track(this);

    /// <summary>The scroller whose offset is the sheet's position (tests drive wheel input through it).</summary>
    internal SkUiScrollController TrackController => TrackView.Controller;

    private Strip StripView => _strip ??= new Strip(this);

    private Panel PanelView => _panel ??= new Panel(this);

    private Scrim ScrimView => _scrim ??= new Scrim(this);

    /// <summary>The panel's color: the sheet's solid <see cref="SkUiCoreNode.Background"/>, else the default background.</summary>
    private Color PanelColor => Background is SolidPaint { Color: { } color } ? color : SkUiColors.DefaultBackground;

    /// <summary>
    /// The sheet's moving part, as <see cref="SkUiSheet"/>'s: a scroller over the whole sheet whose offset is how much of the sheet shows,
    /// so drags, flings, the springs to detents and the nested-scroll hand-off are the scroll views'. Its content is the
    /// <see cref="Strip"/>. It takes pointers only over the sheet's panel.
    /// </summary>
    private sealed class Track : SkUiCoreScrollView, ISkUiScrollStepper
    {
        private readonly SkUiCoreSheet _owner;
        private SkUiTapGestureRecognizer? _blocker;

        public Track(SkUiCoreSheet owner)
        {
            _owner = owner;
            SetIsVisible(false);
            SetFlowDirection(FlowDirection.LeftToRight); // offsets are physical: the sheet resolves its edge itself
            SetVerticalScrollBarVisibility(ScrollBarVisibility.Never);
            SetHorizontalScrollBarVisibility(ScrollBarVisibility.Never);
            SetOverscroll(SkUiOverscrollMode.None);
            SetSnapPointsType(SnapPointsType.Mandatory);
            SetContent(owner.StripView);
            var controller = Controller;
            controller.SnapTargetResolver = owner.Sheet.SnapTarget;
            controller.MovingChanged += owner.Sheet.OnTrackMovingChanged;
            controller.SnapStarted += owner.Sheet.OnTrackSnapStarted;
            controller.CameToRest += owner.Sheet.OnTrackCameToRest; // also wheel / trackpad scrolling, which never moves
            controller.Scrolled += owner.Sheet.OnTrackScrolled;
            controller.Stepper = this; // arrow and page keys never move the sheet
        }

        public SkUiScrollController Controller => ((ISkUiScrollHost)this).Scroller;

        /// <summary>The panel's rectangle in the track's coordinates now.</summary>
        private Rect PanelBounds
        {
            get
            {
                var frame = _owner.PanelView.Frame;
                return new Rect(frame.X - Controller.X, frame.Y - Controller.Y, frame.Width, frame.Height);
            }
        }

        internal override bool HitsSelfAt(Point local) => PanelBounds.Contains(local);

        protected override void ArrangeContent(Size size)
        {
            base.ArrangeContent(size);
            _owner.Sheet.OnTrackArranged();
        }

        internal override void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
        {
            base.CollectGestureRecognizers(recognizers);
            // A sheet that is not dragged still takes the presses on it, which would otherwise reach the scrim.
            if (!Controller.IsUserScrollEnabled || Orientation == ScrollOrientation.Neither)
                recognizers.Add(_blocker ??= new SkUiTapGestureRecognizer());
        }

        /// <summary>Not a scroll view to screen readers: the sheet's parts are read as they are.</summary>
        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            info.Role = SkUiSemanticsRole.None;
            info.Actions = SkUiSemanticsActions.None;
        }

        protected override bool OnSemanticsAction(SkUiSemanticsActions action) => false;

        bool ISkUiScrollStepper.CanStep(bool forward) => false;

        bool ISkUiScrollStepper.Step(bool forward, bool page) => false;

        bool ISkUiScrollStepper.StepToEdge(bool end) => false;
    }

    /// <summary>The track's content: a viewport of nothing and the sheet's length, with the panel at the end the sheet comes from.</summary>
    private sealed class Strip : SkUiCoreNode
    {
        private readonly SkUiCoreSheet _owner;

        public Strip(SkUiCoreSheet owner)
        {
            _owner = owner;
            owner.PanelView.AttachTo(this);
        }

        /// <summary>The strip's size, set by the sheet before it lays the track out.</summary>
        public Size Extent
        {
            get;
            set
            {
                if (field == value) // exact: the same size measures the same
                    return;
                field = value;
                LayOutAgain();
            }
        }

        /// <summary>
        /// The strip and the track lay the panel out again when the sheet arranges them next. A Core node skips an arrange at the same
        /// bounds, so a panel moved within a strip of the same size (a side sheet switched from one edge to the other) needs it too.
        /// </summary>
        public void LayOutAgain()
        {
            ForgetMeasure();
            _owner._track?.ForgetMeasure();
        }

        internal override IReadOnlyList<IVisualTreeElement> VisualChildren => [_owner.PanelView];

        internal override void AddRenderChildren(List<ISkUiRenderable> children) => children.Add(_owner.PanelView);

        internal override bool HitsSelfAt(Point local) => false;

        protected override void OnPaintBackground(SKCanvas canvas) { }

        protected override Size MeasureContent(double widthConstraint, double heightConstraint) => Extent;

        protected override void ArrangeContent(Size size)
        {
            var panel = _owner.PanelView;
            var frame = panel.PlannedFrame;
            panel.Measure(frame.Width, frame.Height);
            panel.Arrange(frame);
        }
    }

    /// <summary>
    /// The sheet's surface, drawn by the look: the grabber, the header (title and description), the content and the actions, in a column
    /// inside the padding that keeps them clear of the window's insets.
    /// </summary>
    private sealed class Panel : SkUiCoreNode
    {
        private readonly SkUiCoreSheet _owner;
        private readonly SkUiCoreGrid _column;
        private SkUiCoreVerticalStackLayout? _header;
        private SkUiCoreLabel? _title;
        private SkUiCoreLabel? _description;
        private SkUiCoreContentView? _actions;
        private SkUiCoreNode? _content;
        private Thickness _padding;
        private double _grabberBand;
        private bool? _shadowForDialog;
        private SKPath? _childrenClip;
        private (float Width, float Height, CornerRadius Corners, SkUiLook Look) _childrenClipKey;

        public Panel(SkUiCoreSheet owner)
        {
            _owner = owner;
            SetClipToBounds(true);
            _column = new SkUiCoreGrid().SetRowDefinitions([
                new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto), new SkUiCoreRowDefinition(SkUiCoreGridLength.Star),
                new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto)
            ]);
            Grabber = new GrabberNode(owner);
            _column.AttachTo(this);
            Grabber.AttachTo(this);
        }

        public GrabberNode Grabber { get; }

        /// <summary>The title's label (screen readers move to it when a modal sheet opens), or <c>null</c>.</summary>
        public SkUiCoreLabel? TitleLabel => _title;

        /// <summary>Where the strip places the panel.</summary>
        public Rect PlannedFrame { get; private set; }

        private protected override void ForgetLookDefaults()
        {
            base.ForgetLookDefaults();
            _description?.SetTextColor(SkUiLookScope.ResolveScheme(this).Muted);
        }

        public void SetContent(SkUiCoreNode? content)
        {
            if (ReferenceEquals(_content, content))
                return;
            if (content is not null)
            {
                // Throws when it has a parent: before the old content leaves.
                _column.Insert(ContentIndex, content);
                _column.SetPlacement(content, 1, 0);
            }
            if (_content is not null)
                _column.Remove(_content);
            _content = content;
            _owner.Sheet.OnGeometryChanged();
        }

        public void SetTitle(string? title)
        {
            if (title is null)
            {
                RemoveHeaderPart(ref _title);
                return;
            }
            if (_title is null)
            {
                // The picker popups' title (SkUiPopupParts.Title).
                var padding = SkUiLook.Current.PopupItemPadding;
                _title = new SkUiCoreLabel()
                    .SetFontAttributes(FontAttributes.Bold)
                    .SetPadding(new Thickness(padding.Left, 16, padding.Right, 8))
                    .SetLineBreakMode(LineBreakMode.TailTruncation)
                    .SetMaxLines(2);
                _title.SetSemanticHeadingLevel(SemanticHeadingLevel.Level1);
                Header.Insert(0, _title);
            }
            _title.SetText(title);
            _owner.Sheet.OnGeometryChanged();
        }

        public void SetDescription(string? description)
        {
            if (description is null)
            {
                RemoveHeaderPart(ref _description);
                return;
            }
            if (_description is null)
            {
                var padding = SkUiLook.Current.PopupItemPadding;
                _description = new SkUiCoreLabel()
                    .SetTextColor(SkUiLookScope.ResolveScheme(this).Muted)
                    .SetPadding(new Thickness(padding.Left, 0, padding.Right, 8));
                Header.Add(_description);
            }
            _description.SetText(description);
            _owner.Sheet.OnGeometryChanged();
        }

        public void SetActions(SkUiCoreNode? actions)
        {
            if (actions is null)
            {
                if (_actions is not null)
                {
                    _column.Remove(_actions);
                    _actions.SetContent(null);
                    _actions = null;
                }
                _owner.Sheet.OnGeometryChanged();
                return;
            }
            if (_actions is null)
            {
                var padding = SkUiLook.Current.PopupItemPadding;
                // The picker popups' button row: the same padding around the app's row.
                _actions = new SkUiCoreContentView().SetPadding(new Thickness(padding.Left, 8, padding.Right, 12));
                _column.Add(_actions, 2, 0);
            }
            _actions.SetContent(actions);
            _owner.Sheet.OnGeometryChanged();
        }

        /// <summary>
        /// Where the content goes in the column. Its children stay in reading order (header, content, actions) whatever order the
        /// properties are set in: screen readers and Tab follow it, and later ones are painted over earlier ones.
        /// </summary>
        private int ContentIndex => _header is null ? 0 : 1;

        private SkUiCoreVerticalStackLayout Header
        {
            get
            {
                if (_header is not null)
                    return _header;
                _header = new SkUiCoreVerticalStackLayout();
                _column.Insert(0, _header); // row 0
                return _header;
            }
        }

        private void RemoveHeaderPart(ref SkUiCoreLabel? part)
        {
            if (part is null || _header is null)
                return;
            _header.Remove(part);
            part = null;
            if (_header.Children.Count == 0)
            {
                _column.Remove(_header);
                _header = null;
            }
            _owner.Sheet.OnGeometryChanged();
        }

        /// <summary>
        /// The panel's length along its axis that holds its column with <paramref name="padding"/>, at <paramref name="cross"/> DIPs across:
        /// the height of a bottom sheet or dialog, the width of a side sheet (<paramref name="horizontal"/>).
        /// </summary>
        public double Fit(double cross, Thickness padding, bool horizontal)
        {
            if (horizontal)
                return _column.Measure(double.PositiveInfinity, Math.Max(0, cross - padding.VerticalThickness)).Width + padding.HorizontalThickness;
            return _column.Measure(Math.Max(0, cross - padding.HorizontalThickness), double.PositiveInfinity).Height + padding.VerticalThickness;
        }

        /// <summary>The sheet laid itself out: the panel goes to <paramref name="frame"/> (in the strip) with <paramref name="padding"/> around its column.</summary>
        public void Layout(Rect frame, Thickness padding, double grabberBand)
        {
            var paddingChanged = padding != _padding || Math.Abs(grabberBand - _grabberBand) >= SkUiSheetEngine.Tolerance;
            if (PlannedFrame != frame) // exact: a new frame is laid out again
            {
                PlannedFrame = frame;
                _owner._strip?.LayOutAgain();
            }
            _padding = padding;
            _grabberBand = grabberBand;
            Grabber.SetIsVisible(grabberBand > 0);
            if (paddingChanged)
                ForgetMeasure();
            var dialog = _owner.Sheet.IsDialog;
            if (_shadowForDialog != dialog)
            {
                _shadowForDialog = dialog;
                SetShadow(SkUiLook.Current.GetSheetShadow(dialog));
            }
        }

        internal override IReadOnlyList<IVisualTreeElement> VisualChildren => [Grabber, _column];

        internal override void AddRenderChildren(List<ISkUiRenderable> children)
        {
            children.Add(Grabber);
            children.Add(_column);
        }

        /// <summary>
        /// A pane for screen readers: read by the sheet's title (else "Sheet" or "Dialog") when it appears, modal while the sheet is its
        /// surface's modal pane, and closed by their escape (VoiceOver's scrub, TalkBack's dismiss) as by Escape and Back.
        /// </summary>
        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            base.OnPopulateSemantics(info);
            var strings = SkUiStrings.Current;
            var sheet = _owner.Sheet;
            var kind = sheet.IsDialog ? strings.DialogPaneText : strings.SheetPaneText;
            var title = _owner.Title;
            var hasTitle = !string.IsNullOrWhiteSpace(title);
            info.Pane = new SkUiSemanticsPane(hasTitle ? title!.Trim() : kind, sheet.IsModalPane, kind, hasTitle);
            if (sheet.IsOpenOrOpening)
                info.Actions |= SkUiSemanticsActions.Dismiss;
        }

        protected override bool OnSemanticsAction(SkUiSemanticsActions action)
        {
            if (action != SkUiSemanticsActions.Dismiss)
                return base.OnSemanticsAction(action);
            if (!_owner.Sheet.IsOpenOrOpening)
                return false;
            _owner.Sheet.DismissTopmost();
            return true;
        }

        protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
            new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);

        protected override void ArrangeContent(Size size)
        {
            var inner = new Rect(_padding.Left, _padding.Top, Math.Max(0, size.Width - _padding.HorizontalThickness),
                Math.Max(0, size.Height - _padding.VerticalThickness));
            _column.Measure(inner.Width, inner.Height);
            _column.Arrange(inner);
            var band = _grabberBand;
            var grabber = _owner.Sheet.Physical switch
            {
                _ when _owner.Sheet.IsDialog => Rect.Zero,
                SkUiSheetEdgePhysical.Left => new Rect(size.Width - band, 0, band, size.Height),
                SkUiSheetEdgePhysical.Right => new Rect(0, 0, band, size.Height),
                _ => new Rect(0, 0, size.Width, band)
            };
            Grabber.Measure(grabber.Width, grabber.Height);
            Grabber.Arrange(grabber);
        }

        /// <summary>The panel's rounded corners: every corner of a dialog, the inner edge's of a sheet.</summary>
        private CornerRadius Corners(SkUiLook look)
        {
            var radius = _owner.CornerRadius < 0 ? look.DefaultSheetCornerRadius : _owner.CornerRadius;
            return _owner.Sheet.IsDialog ? new CornerRadius(radius) : _owner.Sheet.Physical switch
            {
                SkUiSheetEdgePhysical.Left => new CornerRadius(0, radius, 0, radius),
                SkUiSheetEdgePhysical.Right => new CornerRadius(radius, 0, radius, 0),
                _ => new CornerRadius(radius, radius, 0, 0)
            };
        }

        /// <summary>The corners, the presentation or the edge changed: the panel is drawn again and its children clipped anew.</summary>
        public void InvalidateShape()
        {
            InvalidatePaint();
            InvalidateRender(SkUiRenderDirty.Props);
        }

        protected override void OnPaintBackground(SKCanvas canvas)
        {
            var look = SkUiLook.Current;
            look.DrawSheet(canvas, new SkUiSheetPaint(new SKRect(0, 0, (float)Frame.Width, (float)Frame.Height), ToSkColor(_owner.PanelColor),
                Corners(look), _owner.Sheet.IsDialog, _owner.IsEnabled));
        }

        /// <summary>
        /// Clips the children to the panel's rounded shape (applied by the compositor), so opaque content follows the corners instead of
        /// covering them. The path is kept while the size, the corners and the look stay; the compositor disposes a replaced one.
        /// </summary>
        internal override void OnGetRenderProps(ref SkUiRenderProps props)
        {
            var look = SkUiLook.Current;
            var corners = Corners(look);
            if (!SkUiCornerRadii.HasAny(corners))
            {
                _childrenClip = null;
                return;
            }
            var key = (props.Width, props.Height, corners, look);
            if (_childrenClip is null || key != _childrenClipKey)
            {
                _childrenClipKey = key;
                _childrenClip = look.CreateRoundRectPath(new SKRect(0, 0, props.Width, props.Height), corners);
            }
            props.ChildrenClipPath = _childrenClip;
        }

        internal override void ReleaseDrawingResources()
        {
            base.ReleaseDrawingResources();
            _childrenClip = null; // committed: the compositor owns and disposes it
        }

        /// <summary>The panel's shape for its shadow: the drawn corners.</summary>
        internal override CornerRadius PressEffectCornerRadii
        {
            get
            {
                var radius = _owner.CornerRadius < 0 ? SkUiLook.Current.DefaultSheetCornerRadius : _owner.CornerRadius;
                return _owner.Sheet.IsDialog ? new CornerRadius(radius) : default;
            }
        }
    }

    /// <summary>
    /// The handle at the sheet's inner edge, drawn by the look: a button for screen readers that moves the sheet to its next detent
    /// (round from the tallest to the lowest), with increment and decrement for the next detent up or down. A tap does the same.
    /// </summary>
    internal sealed class GrabberNode : SkUiCoreNode
    {
        private readonly SkUiCoreSheet _owner;

        public GrabberNode(SkUiCoreSheet owner)
        {
            _owner = owner;
            SetIsTabStop(false); // keyboard users have the content first, and Escape; screen readers still reach it
        }

        internal override bool HasIntrinsicTap => true;

        internal override void OnIntrinsicTap(SkUiTappedEventArgs args) => _owner.Sheet.StepDetent(up: true, wraps: true);

        protected override void OnPressedChanged() => InvalidatePaint();

        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            base.OnPopulateSemantics(info);
            info.Role = SkUiSemanticsRole.Button;
            info.Text = SkUiStrings.Current.SheetGrabberText;
            info.Actions |= SkUiSemanticsActions.Activate | SkUiSemanticsActions.Increment | SkUiSemanticsActions.Decrement;
        }

        protected override bool OnSemanticsAction(SkUiSemanticsActions action) => action switch
        {
            SkUiSemanticsActions.Activate => _owner.Sheet.StepDetent(up: true, wraps: true),
            SkUiSemanticsActions.Increment => _owner.Sheet.StepDetent(up: true, wraps: false),
            SkUiSemanticsActions.Decrement => _owner.Sheet.StepDetent(up: false, wraps: false),
            _ => base.OnSemanticsAction(action)
        };

        public void TakeAutomationId(string? id, string suffix)
        {
            if (AutomationId is null && !string.IsNullOrEmpty(id))
                SetAutomationId(id + suffix);
        }

        protected override void OnPaintContent(SKCanvas canvas) =>
            SkUiLook.Current.DrawSheetGrabber(canvas, new SkUiSheetGrabberPaint(new SKRect(0, 0, (float)Frame.Width, (float)Frame.Height),
                ToSkColor(SkUiColors.Muted.WithAlpha(0.4f)), _owner.Sheet.Physical != SkUiSheetEdgePhysical.Bottom, IsPressed));
    }

    /// <summary>
    /// The scrim over the surface behind a modal sheet: it takes every pointer there (a tap closes the sheet with
    /// <see cref="DismissOnScrimTap"/>), and its opacity follows how far the sheet shows, up to the lowest detent, on the render thread.
    /// </summary>
    private sealed class Scrim : SkUiCoreNode
    {
        private readonly SkUiCoreSheet _owner;
        private SkUiRenderLink[]? _links;
        private (SkUiRenderNode? Source, double Closed, double Lowest, bool Horizontal) _linked;

        public Scrim(SkUiCoreSheet owner)
        {
            _owner = owner;
            SetIsVisible(false);
            SetIsTabStop(false);
            SetIsInAccessibleTree(false);
        }

        internal override bool HasIntrinsicTap => true;

        internal override void OnIntrinsicTap(SkUiTappedEventArgs args)
        {
            if (_owner.DismissOnScrimTap)
                _owner.Dismiss();
        }

        public void TakeAutomationId(string? id, string suffix)
        {
            if (AutomationId is null && !string.IsNullOrEmpty(id))
                SetAutomationId(id + suffix);
        }

        /// <summary>The geometry changed: the channel is built again for it.</summary>
        public void ForgetLinks()
        {
            _links = null;
            InvalidateRender(SkUiRenderDirty.Props);
        }

        internal override void ReleaseDrawingResources()
        {
            base.ReleaseDrawingResources();
            _links = null; // linked to the track's render node, which is new after a reset
        }

        internal override void OnGetRenderProps(ref SkUiRenderProps props)
        {
            var sheet = _owner.Sheet;
            if (sheet.IsDialog || !sheet.Engine.HasGeometry || _owner._track is not { } track)
                return;
            var source = ((ISkUiRenderable)track).RenderState.Node;
            var key = (source, sheet.OffsetFor(0), sheet.OffsetFor(sheet.Engine.LowestHeight), sheet.Horizontal);
            if (_links is not { } links || _linked != key)
            {
                links = _links = [new SkUiRenderLink(source, key.Item4, SkUiRenderLinkTarget.Opacity, (float)key.Item2, (float)key.Item3, 0, 1)];
                _linked = key;
            }
            props.Links = links;
            var input = track.Controller.LinkInput;
            props.LinkValues = SkUiRenderLinkValues.Evaluate(links, input.X, input.Y);
        }

        protected override void OnPaintBackground(SKCanvas canvas)
        {
            var color = _owner.ScrimColor ?? SkUiLook.Current.SheetScrimColor;
            if (color.Alpha <= 0)
                return;
            using var paint = SkUiScratchPaint.Rent(ToSkColor(color));
            canvas.DrawRect(new SKRect(0, 0, (float)Frame.Width, (float)Frame.Height), paint.Paint);
        }
    }
}
