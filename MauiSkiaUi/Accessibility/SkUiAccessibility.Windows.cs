#if WINDOWS
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
// WinUI's, not MAUI's XAML IValueProvider (both namespaces are imported).
using IValueProvider = Microsoft.UI.Xaml.Automation.Provider.IValueProvider;
using WinPoint = Windows.Foundation.Point;
using WinRect = Windows.Foundation.Rect;

namespace MauiSkiaUi;

/// <summary>
/// Narrator (and every UI Automation client) over a drawn surface: the surface container's automation peer has one peer per
/// semantics element, with the Invoke, Toggle, SelectionItem and RangeValue patterns, hit-testing and keyboard focus.
/// Hosted native views keep their own peers, placed where they are in the semantics tree. The tree is built when a client first asks.
/// </summary>
internal sealed class SkUiAccessibilityBridge
{
    private readonly FrameworkElement _container;
    private readonly SkUiView _root;
    private readonly Dictionary<int, SkUiElementAutomationPeer> _peers = [];
    private SkUiSemanticsOwner? _owner;
    private bool _listening;

    public SkUiAccessibilityBridge(FrameworkElement container, SkUiView root)
    {
        _container = container;
        _root = root;
        root.SemanticFocusRequested = RequestAccessibilityFocus;
        root.FocusManager.FocusChanged += OnKeyboardFocusChanged;
    }

    internal SkUiView Root => _root;

    private bool _detached;

    /// <summary>The tree; empty once the bridge is detached (clients may still hold peers of it).</summary>
    internal SkUiSemanticsTree Tree => _detached ? SkUiSemanticsTree.Empty : EnsureOwner().Tree;

    private SkUiSemanticsOwner EnsureOwner()
    {
        if (_owner is null)
        {
            _owner = new SkUiSemanticsOwner(_root);
            _owner.Announcement += OnAnnouncement;
        }
        return _owner;
    }

    /// <summary>
    /// A live element's settled text (its peer's <c>LiveSetting</c> says how; Narrator reads its name), or an app's announcement
    /// (a notification event of the surface's peer).
    /// </summary>
    private void OnAnnouncement(SkUiSemanticsNode? node, string text, SkUiLiveRegion politeness)
    {
        if (node is not null)
        {
            var peer = PeerOf(node.Id);
            peer.RaiseChanges(node);
            // Narrator reads a live region's name: when the text has more (a value), the whole text as the element's notification.
            if (text == node.Label)
            {
                if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                    peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            else
                peer.RaiseNotificationEvent(AutomationNotificationKind.Other, Processing(politeness), text, "SkUiLiveRegion");
            return;
        }
        if (FrameworkElementAutomationPeer.FromElement(_container) is { } surface)
            surface.RaiseNotificationEvent(AutomationNotificationKind.Other, Processing(politeness), text, "SkUiAnnouncement");
    }

    private static AutomationNotificationProcessing Processing(SkUiLiveRegion politeness) =>
        politeness == SkUiLiveRegion.Assertive ? AutomationNotificationProcessing.ImportantMostRecent : AutomationNotificationProcessing.All;

    /// <summary>A client reads the surface's children: report changes from now on while it listens.</summary>
    internal void UpdateListening()
    {
        if (_detached)
            return;
        EnsureOwner();
        Listen(HasListeners);
    }

    /// <summary>Whether a UI Automation client listens for the events the bridge raises.</summary>
    private static bool HasListeners =>
        AutomationPeer.ListenerExists(AutomationEvents.StructureChanged) || AutomationPeer.ListenerExists(AutomationEvents.PropertyChanged);

    /// <summary>Change reports (rebuilds while the drawn tree changes) only while a client listens; queries always see the current tree.</summary>
    private void Listen(bool listen)
    {
        if (_owner is null || listen == _listening)
            return;
        _listening = listen;
        if (listen)
            _owner.Changed += OnSemanticsChanged;
        else
            _owner.Changed -= OnSemanticsChanged;
    }

    internal SkUiSemanticsOwner? Owner => _owner;


    /// <summary>Stops keeping the tree (the handler disconnects).</summary>
    public void Detach()
    {
        _root.FocusManager.FocusChanged -= OnKeyboardFocusChanged;
        if (ReferenceEquals(_root.SemanticFocusRequested?.Target, this))
            _root.SemanticFocusRequested = null;
        Listen(false);
        _detached = true;
        _owner?.Detach();
        _owner = null;
        _peers.Clear();
    }

    /// <summary>The peer of element <paramref name="id"/> (one per element while it exists).</summary>
    internal SkUiElementAutomationPeer PeerOf(int id)
    {
        if (!_peers.TryGetValue(id, out var peer))
            _peers[id] = peer = new SkUiElementAutomationPeer(this, id);
        return peer;
    }

    /// <summary>The peers of <paramref name="node"/>'s child elements in tree order, hosted native views' own peers among them.</summary>
    internal List<AutomationPeer> ChildPeers(SkUiSemanticsNode node)
    {
        var peers = new List<AutomationPeer>(node.Children.Count);
        foreach (var child in node.Children)
            if (!child.IsNative)
                peers.Add(PeerOf(child.Id));
            else if (NativePeer(child) is { } native)
                peers.Add(native);
        return peers;
    }

    /// <summary>The native peers <see cref="ChildPeers"/> places (anywhere in the tree).</summary>
    internal HashSet<AutomationPeer> PlacedNativePeers()
    {
        var placed = new HashSet<AutomationPeer>();
        foreach (var node in Tree.Flatten())
            if (node.IsNative && NativePeer(node) is { } native)
                placed.Add(native);
        return placed;
    }

    /// <summary>The automation peer of the native view a hosted-content element stands for (none for a plain panel).</summary>
    private static AutomationPeer? NativePeer(SkUiSemanticsNode node) =>
        (node.Source as SkUiMauiContentView)?.Content?.Handler?.PlatformView is UIElement native
            ? FrameworkElementAutomationPeer.CreatePeerForElement(native)
            : null;

    /// <summary>
    /// A surface rectangle in the window's client pixels: WinUI only offsets a custom peer's rectangle to the screen, so a peer reports
    /// physical pixels (DIPs times the rasterization scale; DIPs put drawn elements short of their place on a scaled display).
    /// </summary>
    internal WinRect ToWindow(Rect bounds)
    {
        if (_container.XamlRoot is not { } root)
            return default;
        var scale = root.RasterizationScale;
        var origin = _container.TransformToVisual(null).TransformPoint(new WinPoint(bounds.X, bounds.Y));
        return new WinRect(origin.X * scale, origin.Y * scale, bounds.Width * scale, bounds.Height * scale);
    }

    /// <summary>Surface DIPs of a window point in client pixels (the inverse of <see cref="ToWindow"/>).</summary>
    internal Point FromWindow(WinPoint point)
    {
        var scale = _container.XamlRoot?.RasterizationScale ?? 1;
        var origin = _container.TransformToVisual(null).TransformPoint(new WinPoint(0, 0));
        return new Point(point.X / scale - origin.X, point.Y / scale - origin.Y);
    }

    private void OnSemanticsChanged(bool structureChanged, IReadOnlyList<int> changed)
    {
        if (!HasListeners)
        {
            Listen(false);
            return;
        }
        var tree = Tree;
        foreach (var id in _peers.Keys.Where(id => tree.Find(id) is null).ToList())
            _peers.Remove(id);
        if (structureChanged)
            if (FrameworkElementAutomationPeer.FromElement(_container) is { } surface)
                surface.RaiseStructureChangedEvent(AutomationStructureChangeType.ChildrenInvalidated, surface);
        foreach (var id in changed)
            if (_peers.TryGetValue(id, out var peer) && tree.Find(id) is { } node)
                // A live element's new text waits to be read once it settles (OnAnnouncement raises its changes then), so clients
                // watching its name do not hear each step either.
                if (_owner?.IsLivePending(id) != true)
                    peer.RaiseChanges(node);
    }

    /// <summary>The peer of the drawn element with keyboard focus (the field the hidden text box types into), while a client listens.</summary>
    internal AutomationPeer? FocusedPeer() =>
        AutomationPeer.ListenerExists(AutomationEvents.AutomationFocusChanged) && _root.FocusManagerIfCreated is { Focused: { } focused } focus
            && Tree.FindFocused(focused, focus.FocusedPart) is { } element
            ? PeerOf(element.Id)
            : null;

    private void OnKeyboardFocusChanged(ISkUiAccessibleNode? node)
    {
        if (node is not null && AutomationPeer.ListenerExists(AutomationEvents.AutomationFocusChanged)
            && Tree.FindFocused(node, _root.FocusManager.FocusedPart) is { } element)
            PeerOf(element.Id).RaiseAutomationEvent(AutomationEvents.AutomationFocusChanged);
    }

    private void RequestAccessibilityFocus(int id)
    {
        if (Tree.Find(id) is not null)
            PeerOf(id).RaiseAutomationEvent(AutomationEvents.AutomationFocusChanged);
    }
}

/// <summary>
/// The surface container's peer: the drawn elements and hosted native views in tree order, then native peers the tree does
/// not place (a hosted panel without a peer of its own: its children's peers). WinUI creates it once per
/// container, so it asks the container for its current bridge each time: without one (accessibility switched off for the
/// surface) it is a plain container peer.
/// </summary>
internal sealed partial class SkUiSurfaceAutomationPeer(FrameworkElement owner, Func<SkUiAccessibilityBridge?> bridge) : FrameworkElementAutomationPeer(owner)
{
    /// <inheritdoc />
    protected override IList<AutomationPeer> GetChildrenCore()
    {
        if (bridge() is not { } current)
            return base.GetChildrenCore();
        current.UpdateListening();
        var children = current.ChildPeers(current.Tree.Root);
        if (base.GetChildrenCore() is { Count: > 0 } native)
        {
            var placed = current.PlacedNativePeers();
            foreach (var peer in native)
                if (!placed.Contains(peer))
                    children.Add(peer);
        }
        return children;
    }

    /// <inheritdoc />
    protected override AutomationPeer GetPeerFromPointCore(WinPoint point)
    {
        if (bridge() is { } current && current.Tree.HitTest(current.FromWindow(point)) is { IsNative: false } node)
            return current.PeerOf(node.Id);
        return base.GetPeerFromPointCore(point);
    }

    /// <inheritdoc />
    protected override object GetFocusedElementCore()
    {
        if (bridge() is { } current && current.Root.FocusManagerIfCreated?.Focused is { } focused && current.Tree.Find(focused) is { } node)
            return current.PeerOf(node.Id);
        return base.GetFocusedElementCore();
    }

    /// <inheritdoc />
    protected override string GetClassNameCore() => "SkUiSurface";
}

/// <summary>One drawn element as UI Automation sees it.</summary>
internal sealed partial class SkUiElementAutomationPeer(SkUiAccessibilityBridge bridge, int id)
    : AutomationPeer, IInvokeProvider, IToggleProvider, IRangeValueProvider, ISelectionItemProvider, IExpandCollapseProvider, IValueProvider
{
    private string _name = string.Empty;
    private ToggleState _toggle;
    private double _value;
    private ExpandCollapseState _expandCollapse = ExpandCollapseState.LeafNode;
    private string _text = string.Empty;

    private SkUiSemanticsNode? Node => bridge.Tree.Find(id);

    /// <summary>Raises property changes a client may be watching (name, toggle state, range value).</summary>
    internal void RaiseChanges(SkUiSemanticsNode node)
    {
        var name = NameOf(node);
        if (name != _name)
            RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, _name, name);
        _name = name;
        var toggle = ToToggleState(node.CheckState);
        if (node.CheckState is not null && toggle != _toggle)
            RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, _toggle, toggle);
        _toggle = toggle;
        if (node.Range is { } range && range.Value != _value)
        {
            RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, _value, range.Value);
            _value = range.Value;
        }
        var expandCollapse = ToExpandCollapseState(node.IsExpanded);
        if (expandCollapse != _expandCollapse)
            RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, _expandCollapse, expandCollapse);
        _expandCollapse = expandCollapse;
        var text = HasValueText(node) ? node.Value ?? string.Empty : string.Empty;
        if (text != _text)
            RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, _text, text);
        _text = text;
    }

    private static ExpandCollapseState ToExpandCollapseState(bool? expanded) => expanded switch
    {
        true => ExpandCollapseState.Expanded,
        false => ExpandCollapseState.Collapsed,
        _ => ExpandCollapseState.LeafNode
    };

    private static ToggleState ToToggleState(SkUiCheckState? state) => state switch
    {
        SkUiCheckState.Checked => ToggleState.On,
        SkUiCheckState.Indeterminate => ToggleState.Indeterminate,
        _ => ToggleState.Off
    };

    private bool Perform(SkUiSemanticsActions action) => bridge.Owner?.Perform(id, action) == true;

    /// <inheritdoc />
    protected override IList<AutomationPeer> GetChildrenCore() => Node is { } node ? bridge.ChildPeers(node) : [];

    /// <inheritdoc />
    protected override string GetNameCore() => _name = Node is { } node ? NameOf(node) : string.Empty;

    /// <summary>What Narrator reads as the name: the label, else a pane's title (an open sheet's).</summary>
    private static string NameOf(SkUiSemanticsNode node) => node.Label ?? node.Pane?.Title ?? string.Empty;

    /// <inheritdoc />
    /// <remarks>A modal pane (a modal sheet) is a dialog: Narrator reads it as one.</remarks>
    protected override bool IsDialogCore() => Node?.Pane is { IsModal: true };

    /// <inheritdoc />
    /// <remarks>A pane is a landmark of its own kind ("Sheet", "Dialog"), so Narrator's landmark navigation reaches it.</remarks>
    protected override AutomationLandmarkType GetLandmarkTypeCore() => Node?.Pane is not null ? AutomationLandmarkType.Custom : AutomationLandmarkType.None;

    /// <inheritdoc />
    protected override string GetLocalizedLandmarkTypeCore() => Node?.Pane?.Kind ?? string.Empty;

    /// <inheritdoc />
    protected override string GetHelpTextCore() => Node?.Hint ?? string.Empty;

    /// <inheritdoc />
    protected override AutomationLiveSetting GetLiveSettingCore() => Node?.LiveRegion switch
    {
        SkUiLiveRegion.Polite => AutomationLiveSetting.Polite,
        SkUiLiveRegion.Assertive => AutomationLiveSetting.Assertive,
        _ => AutomationLiveSetting.Off
    };

    /// <inheritdoc />
    protected override string GetAutomationIdCore() => Node?.AutomationId ?? string.Empty;

    /// <inheritdoc />
    protected override string GetClassNameCore() => Node is { PartIndex: >= 0 } part ? part.Role.ToString() : Node?.Source?.GetType().Name ?? string.Empty;

    /// <inheritdoc />
    protected override AutomationControlType GetAutomationControlTypeCore() => Node?.Role switch
    {
        SkUiSemanticsRole.Text => AutomationControlType.Text,
        SkUiSemanticsRole.Image => AutomationControlType.Image,
        SkUiSemanticsRole.Button => AutomationControlType.Button,
        SkUiSemanticsRole.Link => AutomationControlType.Hyperlink,
        SkUiSemanticsRole.CheckBox => AutomationControlType.CheckBox,
        SkUiSemanticsRole.Switch => AutomationControlType.Button, // WinUI's ToggleSwitch: a button with the Toggle pattern
        SkUiSemanticsRole.RadioButton => AutomationControlType.RadioButton,
        SkUiSemanticsRole.Slider => AutomationControlType.Slider,
        SkUiSemanticsRole.ProgressBar => AutomationControlType.ProgressBar,
        SkUiSemanticsRole.ScrollView => AutomationControlType.Pane,
        SkUiSemanticsRole.ComboBox => AutomationControlType.ComboBox,
        SkUiSemanticsRole.TextField => AutomationControlType.Edit,
        _ => Node is { Pane: not null } ? AutomationControlType.Pane
            : Node is { Actions: var actions } && (actions & SkUiSemanticsActions.Activate) != 0 ? AutomationControlType.Button : AutomationControlType.Group
    };

    /// <inheritdoc />
    protected override WinRect GetBoundingRectangleCore() => Node is { } node ? bridge.ToWindow(node.Bounds) : default;

    /// <inheritdoc />
    protected override WinPoint GetClickablePointCore()
    {
        // A wrapped link's middle may be the text beside it: its first line's is the link.
        var bounds = Node is { Lines: [var line, ..] } ? bridge.ToWindow(line) : GetBoundingRectangleCore();
        return new WinPoint(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
    }

    /// <inheritdoc />
    protected override bool IsContentElementCore() => Node?.IsIdOnly != true; // id-only elements are for UI tests, not content

    /// <inheritdoc />
    protected override bool IsControlElementCore() => true;

    /// <inheritdoc />
    protected override bool IsEnabledCore() => Node?.IsEnabled == true;

    /// <inheritdoc />
    protected override bool IsKeyboardFocusableCore() => Node?.IsFocusable == true;

    /// <inheritdoc />
    protected override bool HasKeyboardFocusCore() => Node?.IsFocused == true;

    /// <inheritdoc />
    protected override bool IsPasswordCore() => Node?.TextField?.IsPassword == true;

    /// <inheritdoc />
    protected override bool IsOffscreenCore() => Node is null;

    /// <inheritdoc />
    protected override void SetFocusCore()
    {
        // An item of a list focuses the list, the item current; a link focuses its label, the link focused.
        if (Node is { Source: { } source } node)
            bridge.Root.FocusManager.FocusElement(source, node.PartIndex);
    }

    /// <inheritdoc />
    protected override AutomationHeadingLevel GetHeadingLevelCore() => (int)(Node?.HeadingLevel ?? SemanticHeadingLevel.None) switch
    {
        >= 1 and <= 9 and var level => (AutomationHeadingLevel)level,
        _ => AutomationHeadingLevel.None
    };

    /// <inheritdoc />
    /// <remarks>A radio button's place in its group ("2 of 4"); -1, the base's answer, for what has none.</remarks>
    protected override int GetPositionInSetCore() => Node?.Position?.Place ?? base.GetPositionInSetCore();

    /// <inheritdoc />
    protected override int GetSizeOfSetCore() => Node?.Position?.Count ?? base.GetSizeOfSetCore();

    /// <inheritdoc />
    protected override AutomationPeer GetPeerFromPointCore(WinPoint point)
    {
        if (Node is { } node && bridge.Tree.HitTest(bridge.FromWindow(point)) is { IsNative: false } hit)
            for (var current = hit; current is not null; current = current.Parent)
                if (current.Id == node.Id)
                    return bridge.PeerOf(hit.Id);
        return this;
    }

    /// <inheritdoc />
    protected override object? GetPatternCore(PatternInterface patternInterface)
    {
        if (Node is not { } node)
            return null;
        var actions = node.Actions;
        return patternInterface switch
        {
            PatternInterface.Toggle when node.CheckState is not null && node.Role != SkUiSemanticsRole.RadioButton => this,
            PatternInterface.SelectionItem when node.Role == SkUiSemanticsRole.RadioButton => this,
            PatternInterface.RangeValue when node.Range is not null => this,
            // A combo box opens through ExpandCollapse (as WinUI's), not Invoke; an expander's header is a button, so it has both.
            PatternInterface.ExpandCollapse when node.IsExpanded is not null => this,
            PatternInterface.Value when node.Role == SkUiSemanticsRole.TextField || HasValueText(node) => this,
            PatternInterface.Invoke when node.CheckState is null && node.Role != SkUiSemanticsRole.ComboBox && node.TextField is null
                                         && (actions & SkUiSemanticsActions.Activate) != 0 => this,
            _ => null
        };
    }

    // Invoke
    public void Invoke() => Perform(SkUiSemanticsActions.Activate);

    // Toggle
    // Cached as read, so the next change raises the value the client saw (as the name).
    public ToggleState ToggleState => _toggle = ToToggleState(Node?.CheckState);

    public void Toggle() => Perform(SkUiSemanticsActions.Activate);

    // RangeValue
    public double Value => _value = Node?.Range?.Value ?? 0;

    public double Minimum => Node?.Range?.Minimum ?? 0;

    public double Maximum => Node?.Range?.Maximum ?? 0;

    public double SmallChange => Node?.Range is { } range ? SkUiSemantics.RangeStep(range.Minimum, range.Maximum) : 0;

    public double LargeChange => SmallChange * 2;

    public bool IsReadOnly => Node is not { Role: SkUiSemanticsRole.Slider, IsEnabled: true };

    public void SetValue(double value) => bridge.Owner?.SetValue(id, value);

    // SelectionItem
    public bool IsSelected => Node?.CheckState == SkUiCheckState.Checked;

    public IRawElementProviderSimple SelectionContainer => null!;

    public void Select()
    {
        if (!IsSelected)
            Perform(SkUiSemanticsActions.Activate);
    }

    public void AddToSelection() => Select();

    public void RemoveFromSelection() { }

    // ExpandCollapse
    public ExpandCollapseState ExpandCollapseState => _expandCollapse = ToExpandCollapseState(Node?.IsExpanded);

    public void Expand() => bridge.Owner?.SetExpanded(id, true);

    public void Collapse() => bridge.Owner?.SetExpanded(id, false);

    /// <summary>
    /// Whether the element reads a value text through the (read-only) Value pattern: a combo box's selection, and a slider's own
    /// text for its value (a stepper's number, a picker wheel's item), which Narrator reads instead of the range's number.
    /// </summary>
    private static bool HasValueText(SkUiSemanticsNode node) =>
        node.Role == SkUiSemanticsRole.ComboBox || node is { Role: SkUiSemanticsRole.Slider, Value: not null };

    // Value: a combo box's selected text (read-only, as WinUI's non-editable ComboBox), a slider's value text; a text field's text
    // (Narrator edits it, as a TextBox's).
    string IValueProvider.Value =>
        _text = Node is { } node && (node.Role == SkUiSemanticsRole.TextField || HasValueText(node)) ? node.Value ?? string.Empty : string.Empty;

    bool IValueProvider.IsReadOnly => Node is not { TextField.IsReadOnly: false, IsEnabled: true };

    void IValueProvider.SetValue(string value)
    {
        if (Node is { TextField: not null })
            bridge.Owner?.SetText(id, value ?? string.Empty);
    }
}

/// <summary>WinUI key events of a focused surface container as <see cref="SkUiKey"/>s.</summary>
internal static class SkUiWindowsKeys
{
    /// <summary>
    /// The key as a <see cref="SkUiKey"/>; a letter or digit key (without Control) as <see cref="SkUiKey.Character"/> with its
    /// character (type-ahead compares letters ignoring case, so the keyboard layout's shift state does not matter).
    /// </summary>
    public static SkUiKey Map(Windows.System.VirtualKey key, out char character)
    {
        character = '\0';
        var mapped = Map(key);
        if (mapped != SkUiKey.None)
            return mapped;
        if ((Modifiers() & SkUiKeyModifiers.Control) != 0)
        {
            // Control with a letter: a shortcut by its lowercase letter (select all), as on Android.
            if (key is not (>= Windows.System.VirtualKey.A and <= Windows.System.VirtualKey.Z))
                return SkUiKey.None;
            character = (char)('a' + (key - Windows.System.VirtualKey.A));
            return SkUiKey.Character;
        }
        if (key is >= Windows.System.VirtualKey.A and <= Windows.System.VirtualKey.Z or >= Windows.System.VirtualKey.Number0 and <= Windows.System.VirtualKey.Number9)
        {
            character = (char)key;
            return SkUiKey.Character;
        }
        return SkUiKey.None;
    }

    public static SkUiKey Map(Windows.System.VirtualKey key) => key switch
    {
        Windows.System.VirtualKey.Tab => SkUiKey.Tab,
        Windows.System.VirtualKey.Enter => SkUiKey.Enter,
        Windows.System.VirtualKey.Space => SkUiKey.Space,
        Windows.System.VirtualKey.Escape => SkUiKey.Escape,
        Windows.System.VirtualKey.Left => SkUiKey.Left,
        Windows.System.VirtualKey.Up => SkUiKey.Up,
        Windows.System.VirtualKey.Right => SkUiKey.Right,
        Windows.System.VirtualKey.Down => SkUiKey.Down,
        Windows.System.VirtualKey.PageUp => SkUiKey.PageUp,
        Windows.System.VirtualKey.PageDown => SkUiKey.PageDown,
        Windows.System.VirtualKey.Home => SkUiKey.Home,
        Windows.System.VirtualKey.End => SkUiKey.End,
        Windows.System.VirtualKey.Back => SkUiKey.Backspace,
        Windows.System.VirtualKey.Delete => SkUiKey.Delete,
        Windows.System.VirtualKey.Insert => SkUiKey.Insert,
        _ => SkUiKey.None
    };

    public static SkUiKeyModifiers Modifiers()
    {
        static bool Down(Windows.System.VirtualKey key) =>
            Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        return (Down(Windows.System.VirtualKey.Shift) ? SkUiKeyModifiers.Shift : 0)
            | (Down(Windows.System.VirtualKey.Control) ? SkUiKeyModifiers.Control : 0)
            | (Down(Windows.System.VirtualKey.Menu) ? SkUiKeyModifiers.Alt : 0);
    }
}
#endif
