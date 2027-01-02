using MauiSkiaUi.Rendering;
using SkiaSharp;

namespace MauiSkiaUi;

public partial class SkUiCollectionView
{
    /// <summary>The recycle key of items without a template (a default label).</summary>
    private static readonly object DefaultItemKey = new();

    /// <summary>The recycle key of grid rows (their cells are recycled per template on their own).</summary>
    private static readonly object GridRowKey = new();

    /// <summary>The recycle key of a group header or footer made by a template.</summary>
    private sealed record KindKey(RowKind Kind, DataTemplate Template);

    private readonly Dictionary<(RowKind, DataTemplate), KindKey> _kindKeys = [];

    /// <summary>Grid cells waiting for reuse, per item template (a grid row whose items need other templates swaps cells).</summary>
    private readonly Dictionary<object, Stack<ItemHost>> _cellPool = [];

    private bool _clipItems = true;

    /// <summary>Bindable property for <see cref="ClipItemsToBounds"/>.</summary>
    public static readonly BindableProperty ClipItemsToBoundsProperty = BindableProperty.Create(nameof(ClipItemsToBounds), typeof(bool),
        BindableDeclaringType, true, propertyChanged: (view, _, value) => ((SkUiCollectionView)view).OnClipItemsToBoundsChanged((bool)value));

    /// <summary>
    /// Whether each item and group header shows only what fits its slot (default <c>true</c>, as Android's list cells): content
    /// larger than the slot does not cover the neighbors, and native views hosted in items are clipped too. <c>false</c>
    /// lets an item draw past its edges (a shadow into <see cref="ItemsLayout"/>'s spacing, a part that overlaps the next row,
    /// content scaled up on press); items are drawn in order, so a later one covers what an earlier one drew past its edge.
    /// </summary>
    public bool ClipItemsToBounds { get => (bool)GetValue(ClipItemsToBoundsProperty); set => SetValue(ClipItemsToBoundsProperty, value); }

    /// <summary>Sets <see cref="ClipItemsToBounds"/> (same as the property setter).</summary>
    public SkUiCollectionView SetClipItemsToBounds(bool value)
    {
        ClipItemsToBounds = value;
        return this;
    }

    private void OnClipItemsToBoundsChanged(bool value)
    {
        // The containers that exist (shown, pooled, fading out) are set, while their default is still the old value: setting
        // the default itself is no change, and would not redraw them.
        foreach (var view in ItemsHost.RealizedViews.Concat(ItemsHost.RecycledViews))
            if (view is GridRowPart row)
                foreach (var cell in row.Cells)
                    cell.ClipToBounds = value;
            else if (view is ItemHost or GroupHeaderHost)
                ((SkUiView)view).ClipToBounds = value;
        foreach (var cell in _cellPool.Values.SelectMany(static cells => cells))
            cell.ClipToBounds = value;
        foreach (var ghost in _removedViews is { } pending ? _ghosts.Concat(pending) : _ghosts)
            ghost.View.ClipToBounds = value;
        if (_stickyGroupHeader is { } sticky)
            sticky.ClipToBounds = value;
        _clipItems = value; // the default of containers made from now on
    }

    #region Rows

    private DataTemplate? SelectTemplate(DataTemplate? template, object? item) =>
        template is DataTemplateSelector selector ? selector.SelectTemplate(item, this) : template;

    private static ISkUiView CreateFromTemplate(DataTemplate template, string property) =>
        template.CreateContent() as ISkUiView
        ?? throw new InvalidOperationException($"{property} of {nameof(SkUiCollectionView)} must create drawn (SkUi*) views; put native views inside an SkUiMauiContentView.");

    /// <summary>
    /// The recycle key of an item: the selected item template's choice for a selected item, else its (selector-chosen)
    /// item template, or one key for default labels.
    /// </summary>
    private object ItemKey(object? item) => (object?)SelectedTemplateOf(item) ?? (object?)SelectTemplate(_itemTemplate, item) ?? DefaultItemKey;

    private KindKey KindKeyOf(RowKind kind, DataTemplate template)
    {
        if (!_kindKeys.TryGetValue((kind, template), out var key))
            _kindKeys[(kind, template)] = key = new KindKey(kind, template);
        return key;
    }

    private object? RecycleKeyOf(int rowIndex)
    {
        var row = Model.RowAt(rowIndex);
        return row.Kind switch
        {
            RowKind.Items => Model.Span > 1 ? GridRowKey : ItemKey(Model.ItemAt(row.Group, row.Start)),
            RowKind.GroupHeader => SelectTemplate(GroupHeaderTemplate, Model.Groups[row.Group].Value) is { } header ? KindKeyOf(RowKind.GroupHeader, header) : null,
            _ => SelectTemplate(GroupFooterTemplate, Model.Groups[row.Group].Value) is { } footer ? KindKeyOf(RowKind.GroupFooter, footer) : null
        };
    }

    private ISkUiView CreateRowView(int rowIndex, object? key) => key switch
    {
        _ when ReferenceEquals(key, GridRowKey) => new GridRowPart(this),
        KindKey { Kind: RowKind.GroupHeader } header => new GroupHeaderHost(this) { Content = CreateFromTemplate(header.Template, nameof(GroupHeaderTemplate)) },
        KindKey footer => CreateFromTemplate(footer.Template, nameof(GroupFooterTemplate)),
        null => CreateGroupRowWithoutTemplate(rowIndex),
        _ => CreateCell(key)
    };

    /// <summary>A header or footer whose selector chose no template: an empty view (not recycled).</summary>
    private ISkUiView CreateGroupRowWithoutTemplate(int rowIndex) =>
        Model.RowAt(rowIndex).Kind == RowKind.GroupHeader ? new GroupHeaderHost(this) : new SkUiContentView();

    /// <summary>An item container with the view of <paramref name="key"/>'s template (or a default label).</summary>
    private ItemHost CreateCell(object key)
    {
        var content = key is DataTemplate template ? CreateFromTemplate(template, nameof(ItemTemplate)) : new SkUiLabel();
        return new ItemHost(this, key) { Content = content, ShowsPressEffect = ShowsItemPressEffect };
    }

    /// <summary>A grid cell for <paramref name="key"/>: a pooled one, or a new one.</summary>
    private ItemHost TakeCell(object key) =>
        _cellPool.TryGetValue(key, out var pooled) && pooled.TryPop(out var cell) ? cell : CreateCell(key);

    private void ReturnCell(ItemHost cell)
    {
        RingAfterUnbind(cell);
        if (!_cellPool.TryGetValue(cell.TemplateKey, out var pooled))
            _cellPool[cell.TemplateKey] = pooled = new Stack<ItemHost>();
        if (pooled.Count < 64)
            pooled.Push(cell);
    }

    private void BindRow(int rowIndex, ISkUiView view, object? key)
    {
        var row = Model.RowAt(rowIndex);
        switch (view)
        {
            case GridRowPart grid:
                grid.Bind(row);
                break;
            case ItemHost host:
                BindItemHost(host, Model.ItemAt(row.Group, row.Start));
                break;
            case GroupHeaderHost header:
                header.StickyGroup = -1;
                StopItemMotion(header, Model.Groups[row.Group].Value);
                header.BindingContext = Model.Groups[row.Group].Value;
                header.SetExpanded(Model.Groups[row.Group].Expanded);
                break;
            default:
                if (view is SkUiView footer)
                    StopItemMotion(footer, Model.Groups[row.Group].Value);
                ((BindableObject)view).BindingContext = Model.Groups[row.Group].Value;
                break;
        }
    }

    /// <summary>Shows an item in its container: binding context, default label text, selected state.</summary>
    private void BindItemHost(ItemHost host, object? item)
    {
        StopItemMotion(host, item);
        ((BindableObject)host).BindingContext = item;
        if (ReferenceEquals(host.TemplateKey, DefaultItemKey) && host.Content is SkUiLabel label)
            label.Text = item?.ToString() ?? string.Empty;
        host.IsSelected = ShowsSelection(item);
    }

    private object? RowItem(int rowIndex)
    {
        var row = Model.RowAt(rowIndex);
        return row.Kind == RowKind.Items ? Model.ItemAt(row.Group, row.Start) : Model.Groups[row.Group].Value;
    }

    #endregion

    /// <summary>The rows: an engine whose items are the model's rows.</summary>
    private sealed class ItemsPart(SkUiCollectionView owner) : SkUiVirtualVerticalStackLayoutBase
    {
        public void Reset(int count) => ResetItems(count);

        /// <summary>Whether inserted and replaced rows are new parts (<c>false</c> while grid rows only reflow their items).</summary>
        public bool NotesInsertedRows { get; set; } = true;

        // Each change notes what the item animations need first (AnimatesItemChanges): where the items show, what was inserted,
        // the views of removed items to fade out.
        public void InsertRows(int row, int count)
        {
            owner.BeforeRowsChange();
            InsertItems(row, count);
            if (NotesInsertedRows)
                owner.NoteInsertedRows(row, count);
        }

        public void RemoveRows(int row, int count)
        {
            owner.BeforeRowsChange();
            TakesReleasedView = owner.FadesRemovedRows ? owner.TakeRemovedView : null;
            try
            {
                RemoveItems(row, count);
            }
            finally
            {
                TakesReleasedView = null;
            }
        }

        public void ReplaceRows(int row, int count)
        {
            owner.BeforeRowsChange();
            ReplaceItems(row, count);
            if (NotesInsertedRows)
                owner.NoteInsertedRows(row, count);
        }

        public void MoveRows(int row, int count, int newRow)
        {
            owner.BeforeRowsChange();
            MoveItems(row, count, newRow);
        }

        public void DropRecycled() => ClearRecycledViews();

        protected override object? GetRecycleKey(int index) => owner.RecycleKeyOf(index);

        protected override ISkUiView? CreateItemView(int index, object? recycleKey) => owner.CreateRowView(index, recycleKey);

        protected override void BindItemView(int index, ISkUiView view, object? recycleKey)
        {
            owner.BindRow(index, view, recycleKey);
            owner.OnRowBound(index, view);
            owner.RingAfterBind(index, view);
        }

        protected override void UnbindItemView(int index, ISkUiView view)
        {
            owner.OnRowUnbound(view);
            owner.RingAfterUnbind(view);
        }

        protected override object? GetItem(int index) => owner.RowItem(index);

        // The reorder gesture is the rows' own, not an item's: the item's container may be released (scrolled out) while it
        // is dragged, and a detached element's gestures are cancelled.
        internal override void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
        {
            base.CollectGestureRecognizers(recognizers);
            if (owner._canReorderItems)
                recognizers.Add(owner._reorderGesture ??= new ReorderGesture(owner));
        }

        internal override void CancelGestures()
        {
            base.CancelGestures();
            owner._reorderGesture?.Cancel();
        }
    }

    /// <summary>
    /// Hosts a sticky part over the list (header, footer, the current group's header). A drag on it scrolls the list (it has
    /// its own drag recognizer for the list's scroller), a press stops a fling, the wheel scrolls the list, and a tap does not
    /// reach the items behind it; views inside it keep their taps.
    /// </summary>
    private sealed class StickyHost(SkUiScrollController scroller) : SkUiContentView, ISkUiWheelProxy
    {
        private SkUiScrollGestureRecognizer? _drag;

        SkUiScrollController ISkUiWheelProxy.WheelScroller => scroller;

        internal override void CollectGestureRecognizers(List<SkUiGestureRecognizer> recognizers)
        {
            base.CollectGestureRecognizers(recognizers);
            if (Content is not null && scroller.Orientation != ScrollOrientation.Neither)
                recognizers.Add(_drag ??= new SkUiScrollGestureRecognizer(scroller));
        }

        internal override void CancelGestures()
        {
            base.CancelGestures();
            _drag?.Cancel();
        }
    }

    /// <summary>
    /// Hosts an item's view: takes its taps, draws the selection background, puts its root in the <c>Selected</c> state, and
    /// offers its moves to screen readers (<see cref="CanReorderItems"/>).
    /// </summary>
    private sealed class ItemHost(SkUiCollectionView owner, object templateKey) : SkUiContentView
    {
        private bool _selected;

        /// <summary>The template (or default-label key) its view comes from.</summary>
        public object TemplateKey { get; } = templateKey;

        // A row or grid cell shows only what fits it (ClipItemsToBounds): content wider or taller than its slot does not
        // spill over the neighbors, which are drawn after it.
        private protected override bool DefaultClipToBounds => owner._clipItems;

        internal override Color? DrawnPressEffectColor => owner.ItemPressEffectColor;

        public bool IsSelected
        {
            get => _selected;
            set
            {
                if (_selected == value)
                    return;
                _selected = value;
                if (Content is SkUiView root)
                    root.IsSelectedItem = value;
                InvalidatePaint();
                InvalidateSemantics();
            }
        }

        protected override bool HandlesTap => owner.WantsItemTaps;

        // The list is one tab stop; arrow keys move its current item (SkUiCollectionView.Keyboard).
        protected internal override bool TakesKeyboardFocus => false;

        protected override bool OnSemanticsCustomAction(int index) => owner.PerformReorderAction(this, index);

        /// <summary>What screen readers read for the item changed (its moves).</summary>
        public void RefreshSemantics() => InvalidateSemantics();

        protected override void OnTapped(SkUiTappedEventArgs args)
        {
            RaiseTapped(args);
            owner.OnItemHostTapped(this, args);
        }

        protected override void OnPaintBackground(SKCanvas canvas)
        {
            base.OnPaintBackground(canvas);
            if (!_selected)
                return;
            var rect = new SKRect(0, 0, (float)Width, (float)Height);
            if (owner._selectionBackground is { } brush)
                SkUiShapePainter.FillRect(canvas, rect, (Paint?)brush);
            else
                SkUiShapePainter.FillRect(canvas, rect, SkUiFill.From(SkUiColors.Accent.WithAlpha(0.12f)));
        }

        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            base.OnPopulateSemantics(info);
            // Read as one element with its item: it carries the item root's AutomationId (the app cannot set one on the host).
            info.AutomationIdRoot = Content as ISkUiRenderable;
            if (_selected)
                info.Value = SkUiStrings.Current.SelectedStateText;
            owner.AddReorderActions(this, info);
        }
    }

    /// <summary>
    /// A grid row: up to <see cref="Span"/> item containers side by side (stacked in a horizontal list), as long as its longest
    /// item. Recycled as a whole; its cells are kept while their template fits the item they show next, else swapped with
    /// the list's cell pool.
    /// </summary>
    private sealed class GridRowPart : SkUiView
    {
        private readonly SkUiCollectionView _owner;
        private readonly List<ItemHost> _cells = [];

        public GridRowPart(SkUiCollectionView owner)
        {
            _owner = owner;
            ClipToBounds = false;
        }

        public IReadOnlyList<ItemHost> Cells => _cells;

        public int IndexOf(ItemHost cell) => _cells.IndexOf(cell);

        public ItemHost? CellAt(int slot) => (uint)slot < (uint)_cells.Count ? _cells[slot] : null;

        /// <summary>Shows the items of <paramref name="row"/>.</summary>
        public void Bind(Row row)
        {
            for (var slot = 0; slot < row.Count; slot++)
            {
                var item = _owner.Model.ItemAt(row.Group, row.Start + slot);
                var key = _owner.ItemKey(item);
                if (slot == _cells.Count)
                {
                    var cell = _owner.TakeCell(key);
                    _cells.Add(cell);
                    AttachChild(cell);
                }
                else if (!Equals(_cells[slot].TemplateKey, key))
                {
                    // Another template: the cell goes back to the pool, one of the right template takes its place.
                    var old = _cells[slot];
                    DetachChild(old);
                    _owner.ReturnCell(old);
                    var cell = _owner.TakeCell(key);
                    _cells[slot] = cell;
                    AttachChild(cell);
                }
                _owner.BindItemHost(_cells[slot], item);
            }
            while (_cells.Count > row.Count)
                Release(_cells.Count - 1);
        }

        private void Release(int slot)
        {
            var cell = _cells[slot];
            _cells.RemoveAt(slot);
            DetachChild(cell);
            _owner.ReturnCell(cell);
        }

        internal override IEnumerable<ISkUiView> SkiaChildren => _cells;

        /// <summary>The size of a cell across the row, and the gap between cells.</summary>
        private (double Cell, double Gap) CellSize(double across)
        {
            var span = _owner.Model.Span;
            var gap = _owner._spanSpacing;
            return (Math.Max(0, (across - (span - 1) * gap) / span), gap);
        }

        protected override Size MeasureContent(double widthConstraint, double heightConstraint)
        {
            var horizontal = _owner._horizontal;
            var (cell, _) = CellSize(horizontal ? heightConstraint : widthConstraint);
            var length = 0d;
            foreach (var host in _cells)
            {
                var size = horizontal ? ((IView)host).Measure(widthConstraint, cell) : ((IView)host).Measure(cell, heightConstraint);
                length = Math.Max(length, horizontal ? size.Width : size.Height);
            }
            return horizontal ? new Size(length, heightConstraint) : new Size(widthConstraint, length);
        }

        protected override void ArrangeContent(Size size)
        {
            var horizontal = _owner._horizontal;
            var (cell, gap) = CellSize(horizontal ? size.Height : size.Width);
            for (var slot = 0; slot < _cells.Count; slot++)
            {
                var at = slot * (cell + gap);
                ((IView)_cells[slot]).Arrange(horizontal ? new Rect(0, at, size.Width, cell) : new Rect(at, 0, cell, size.Height));
            }
        }
    }

    /// <summary>
    /// Hosts a group's header (in the list, or over it for <see cref="IsStickyGroupHeader"/>): a tap expands or collapses the
    /// group (<see cref="AllowGroupExpandCollapse"/>); its root goes to the <c>Expanded</c> / <c>Collapsed</c> visual state;
    /// screen readers read it as a button with that state.
    /// </summary>
    private sealed class GroupHeaderHost(SkUiCollectionView owner) : SkUiContentView
    {
        private bool _expanded = true;

        /// <summary>The group the sticky header shows, or -1 (a header in the list, found by its row).</summary>
        public int StickyGroup { get; set; } = -1;

        private protected override bool DefaultClipToBounds => owner._clipItems; // as the item rows

        public void SetExpanded(bool expanded)
        {
            _expanded = expanded;
            if (Content is VisualElement root)
                VisualStateManager.GoToState(root, expanded ? "Expanded" : "Collapsed");
            InvalidateSemantics();
        }

        protected override void OnContentChanged()
        {
            base.OnContentChanged();
            SetExpanded(_expanded);
        }

        protected override bool HandlesTap => owner.AllowGroupExpandCollapse && Content is not null;

        protected internal override bool TakesKeyboardFocus => false; // a stop of the list's arrow keys, not a tab stop

        protected override void OnTapped(SkUiTappedEventArgs args)
        {
            RaiseTapped(args);
            owner.OnGroupHeaderTapped(this);
        }

        protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
        {
            base.OnPopulateSemantics(info);
            info.AutomationIdRoot = Content as ISkUiRenderable;
            if (!owner.AllowGroupExpandCollapse || Content is null)
                return;
            info.Role = SkUiSemanticsRole.Button;
            info.IsExpanded = _expanded;
        }
    }

    /// <summary>The content of the scroller along the list's axis: the header, the load-more row at the start, the items (or the empty view), the load-more row at the end, the footer.</summary>
    private sealed class BodyPart : SkUiView, ISkUiSnapPointSource
    {
        /// <summary>How much longer than its content (DIPs) the body is before it counts as filling the scroller's viewport.</summary>
        private const double FillTolerance = 0.5;

        /// <summary>How far past a start row's place (DIPs) the uncovered viewport starts before the row counts as scrolled away.</summary>
        private const double ScrolledAwayTolerance = 0.01;

        private readonly SkUiCollectionView _owner;
        private bool _loadMoreAtStart;

        // The load-more row's length as the last measure took it (0 while hidden) and the part of it before the items (0 at the
        // end); both at the last arrange, with the scrolled header's length; the length of the parts then (NaN before it), and
        // the correction of the offset made since then: see KeepWhatShows.
        private double _rowLength;
        private double _startRowLength;
        private double _arrangedRowLength;
        private double _arrangedStartRowLength;
        private double _arrangedHeaderLength;
        private double _arrangedLength = double.NaN;
        private double _pendingCorrection;

        public BodyPart(SkUiCollectionView owner)
        {
            _owner = owner;
            ClipToBounds = false; // items may draw past their slots (shadows, press scale)
            EmptyHost.IsVisible = false;
            AttachChild(owner.ItemsHost);
            AttachChild(EmptyHost);
        }

        /// <summary>The scrolled header's host, created the first time it shows a header (<see cref="Adopt"/>).</summary>
        public SkUiContentView? HeaderHost;

        /// <summary>The scrolled footer's host, created on demand as <see cref="HeaderHost"/>.</summary>
        public SkUiContentView? FooterHost;

        /// <summary>The load-more row's host, created the first time it shows.</summary>
        public SkUiView? LoadMoreHost;

        public SkUiContentView EmptyHost { get; } = new();

        /// <summary>The placeholder items of an empty list in a skeleton made from content, created the first time they show.</summary>
        public PlaceholderPart? PlaceholderHost;

        /// <summary>Removed items fading out, under the items (created the first time an item fades out).</summary>
        public GhostPart? GhostHost;

        public bool LoadMoreAtStart
        {
            get => _loadMoreAtStart;
            set
            {
                if (_loadMoreAtStart == value)
                    return;
                _loadMoreAtStart = value;
                InvalidateBody();
            }
        }

        /// <summary>Attaches a host created on demand.</summary>
        public T Adopt<T>(T host) where T : SkUiView
        {
            AttachChild(host);
            return host;
        }

        public void InvalidateBody() => InvalidateMeasure();

        /// <summary>
        /// The items layout's snap points: each row lined up by its alignment, and the two ends of the list, so a header or
        /// footer can still be scrolled into view.
        /// </summary>
        void ISkUiSnapPointSource.GetSnapOffsets(bool horizontal, double from, double to, List<double> points)
        {
            if (horizontal != _owner._horizontal)
                return;
            var controller = _owner.Controller;
            points.Add(0);
            points.Add(horizontal ? controller.MaxX : controller.MaxY);
            if (_owner.ItemsHost.IsVisible)
                _owner.ItemsHost.AddSnapOffsets(_owner.Scroller, controller.SnapPointsAlignment, from, to, points);
        }

        internal override IEnumerable<ISkUiView> SkiaChildren
        {
            get
            {
                if (GhostHost is not null)
                    yield return GhostHost; // first: drawn under the items moving over it
                if (HeaderHost is not null)
                    yield return HeaderHost;
                if (LoadMoreHost is not null && _loadMoreAtStart)
                    yield return LoadMoreHost;
                yield return _owner.ItemsHost;
                yield return EmptyHost;
                if (PlaceholderHost is not null)
                    yield return PlaceholderHost;
                if (LoadMoreHost is not null && !_loadMoreAtStart)
                    yield return LoadMoreHost;
                if (FooterHost is not null)
                    yield return FooterHost;
            }
        }

        protected override Size MeasureContent(double widthConstraint, double heightConstraint)
        {
            var (along, across) = (0d, 0d);
            var row = 0d;
            ((IView?)GhostHost)?.Measure(widthConstraint, heightConstraint);
            foreach (var part in SkiaChildren)
            {
                if (part is not SkUiView { IsVisible: true } view || part is GhostPart)
                    continue;
                var size = _owner.MeasurePart(view, widthConstraint, heightConstraint);
                if (ReferenceEquals(view, LoadMoreHost))
                    row = _owner.Along(size);
                along += _owner.Along(size);
                across = Math.Max(across, _owner.Across(size));
            }
            // A start row's place: after the scrolled header as the last arrange placed it (the window is read as of then too;
            // also when the row moves to the end now, or the header changes in the same layout).
            KeepWhatShows(row, _loadMoreAtStart ? row : 0, _arrangedHeaderLength, along);
            return _owner._horizontal ? new Size(along, across) : new Size(across, along);
        }

        /// <summary>
        /// The load-more row took <paramref name="length"/>, <paramref name="startLength"/> of it before the items (a start row
        /// is at <paramref name="position"/>; the parts are <paramref name="bodyLength"/> long): the scroll offset follows a change of
        /// it so what shows stays in place, as the virtual stack's own row does. A start row that grows or shrinks while the
        /// start of the content is scrolled away (past the parts before the row) moves the offset with it; at the start it
        /// pushes the items, so a spinner appearing there shows. Right to left (horizontal) the offset counts from the left
        /// edge: it also follows the change of the width the content is mirrored in, which the end row changes too (it is left
        /// of the items). Run after the items measured (their pass anchors at the offset it found), before the scroller is
        /// arranged.
        /// </summary>
        private void KeepWhatShows(double length, double startLength, double position, double bodyLength)
        {
            _rowLength = length;
            _startRowLength = startLength;
            // Against the last arrange: a measure that did not reach it (a probe at another width) is corrected as a whole.
            var startDelta = startLength - _arrangedStartRowLength;
            var delta = length - _arrangedRowLength;
            // Exact: whether the row changed at all since the last arrange, or a correction since then is to be undone.
            if (startDelta == 0 && delta == 0 && _pendingCorrection == 0)
                return;
            var horizontal = _owner._horizontal;
            var frameLength = horizontal ? Frame.Width : Frame.Height;
            // Not laid out yet: nothing shows to keep in place.
            if (double.IsNaN(_arrangedLength) || frameLength <= 0 || SkiaParent is not SkUiScrollView scroller)
                return;
            // The window in the body as the last arrange placed it (physical, then logical: mirrored right to left), before the
            // change: the correction made since then waits for the arrange as the frame does. What a sticky header or a bar
            // covers does not show: the window starts where the cover ends.
            var (offset, viewport) = horizontal ? scroller.HorizontalWindow : scroller.VerticalWindow;
            var arrangedOffset = offset - _pendingCorrection;
            var start = arrangedOffset - ((horizontal ? Frame.X : Frame.Y) + scroller.PendingCoverShift(horizontal));
            var cover = scroller.CoverAlong(horizontal);
            var mirrored = horizontal && IsRightToLeft;
            var logicalStart = mirrored ? frameLength - (start + viewport) + cover.After : start + cover.Before;
            // How far the start of the window moves in the content: with the start row while the start is scrolled away.
            var logicalShift = logicalStart > position + ScrolledAwayTolerance ? startDelta : 0;
            var total = mirrored ? MirrorLength(bodyLength) - MirrorLength(bodyLength - delta) - logicalShift : logicalShift;
            // Not before the start of the scroll range (a row hiding while scrolled into it).
            total = Math.Max(total, -arrangedOffset);
            var correction = total - _pendingCorrection;
            // Exact: nothing more to correct.
            if (correction == 0)
                return;
            _pendingCorrection = total;
            // The items move as much with the coming arrange: they do not realize for the offset meanwhile (their frame is
            // still the old one), and the list neither asks for more nor rebinds its sticky group header inside its layout
            // (what shows did not change).
            _owner._correctingForLoadMoreRow = true;
            try
            {
                _owner.ItemsHost.CorrectScrollForMove(scroller, horizontal ? correction : 0, horizontal ? 0 : correction);
            }
            finally
            {
                _owner._correctingForLoadMoreRow = false;
            }
            return;

            // The length the content is mirrored in for parts this long: the frame's, followed by the change of the parts since
            // the last arrange; longer than that (the scroller makes short content fill its viewport), it stays so until the
            // parts are longer.
            double MirrorLength(double parts) => frameLength > _arrangedLength + FillTolerance
                ? Math.Max(frameLength, parts)
                : frameLength + parts - _arrangedLength;
        }

        protected override void ArrangeContent(Size size)
        {
            // The empty view fills what the viewport has left besides the other parts.
            var others = 0d;
            foreach (var part in SkiaChildren)
                if (!ReferenceEquals(part, EmptyHost) && part is not GhostPart)
                    others += _owner.AlongOf((SkUiView)part);
            var position = 0d;
            foreach (var part in SkiaChildren)
            {
                if (part is GhostPart)
                    continue;
                var view = (SkUiView)part;
                var length = ReferenceEquals(view, EmptyHost) && view.IsVisible
                    ? Math.Max(_owner.AlongOf(view), _owner.Along(size) - others)
                    : _owner.AlongOf(view);
                ((IView)view).Arrange(_owner.Slot(position, length, new Rect(Point.Zero, size)));
                position += length;
            }
            _arrangedLength = others + _owner.AlongOf(EmptyHost);
            _arrangedRowLength = _rowLength;
            _arrangedStartRowLength = _startRowLength;
            _arrangedHeaderLength = _owner.AlongOf(HeaderHost);
            _pendingCorrection = 0;
            // Over the items' own place: the fading views keep the places they had in it.
            ((IView?)GhostHost)?.Arrange(_owner.ItemsHost.Frame);
        }
    }
}
