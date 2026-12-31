#if IOS || MACCATALYST
using System.Globalization;
using CoreGraphics;
using Foundation;
using UIKit;

namespace MauiSkiaUi;

/// <summary>
/// VoiceOver (and every UIKit accessibility client: Switch Control, Voice Control, UI tests) over a drawn surface: the
/// surface container's accessibility elements are the semantics tree's elements in reading order, with hosted native
/// views in their place. Built when a client first asks, then kept up to date (layout-changed notifications).
/// </summary>
internal sealed partial class SkUiAccessibilityBridge
{
    private static UIAccessibilityTrait? _switchTraits;
    private static ulong? _textFieldTraits;
    private readonly SkUiOverlayContainer _container;
    private readonly SkUiView _root;
    private readonly Dictionary<int, SkUiAccessibilityElement> _elements = [];
    private SkUiSemanticsOwner? _owner;
    private NSArray? _array;
    private bool _listening;
    private bool _watchingModal;
    private SkUiTextInputView? _idleTextInput;

    public SkUiAccessibilityBridge(SkUiOverlayContainer container, SkUiView root)
    {
        _container = container;
        _root = root;
        root.SemanticFocusRequested = RequestAccessibilityFocus;
        root.SemanticFocusAsked = AskReaderFocus;
#if MACCATALYST
        AttachFocus();
#endif
    }

    private SkUiSemanticsTree Tree => Owner.Tree;

    private SkUiSemanticsOwner Owner
    {
        get
        {
            if (_owner is null)
            {
                _owner = new SkUiSemanticsOwner(_root);
                _owner.Announcement += OnAnnouncement;
            }
            return _owner;
        }
    }

    /// <summary>
    /// A live element's settled text, or an app's announcement: VoiceOver has no live regions, so both are announcements, queued
    /// after what it is reading when polite.
    /// </summary>
    private static void OnAnnouncement(SkUiSemanticsNode? node, string text, SkUiLiveRegion politeness)
    {
        if (!UIAccessibility.IsVoiceOverRunning)
            return;
        NSObject announcement = politeness == SkUiLiveRegion.Polite
            ? new NSAttributedString(text, new NSDictionary(UIApplication.SpeechAttributeQueueAnnouncement, NSNumber.FromBoolean(true)))
            : new NSString(text);
        UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, announcement);
    }

    /// <summary>Built and not detached: an element VoiceOver still holds after <see cref="Detach"/> must not build the tree again.</summary>
    internal bool IsAttached => _owner is not null;

    /// <summary>
    /// Change reports (rebuilds while the drawn tree changes) only while VoiceOver runs, to tell it about new layouts; other
    /// clients (Switch Control, UI tests) get an up-to-date array whenever they ask.
    /// </summary>
    private void Listen(bool listen)
    {
        if (_owner is null || listen == _listening)
            return;
        _listening = listen;
        if (listen)
        {
            _owner.Changed += OnSemanticsChanged;
            _owner.PaneChanged += OnPaneChanged;
        }
        else
        {
            _owner.Changed -= OnSemanticsChanged;
            _owner.PaneChanged -= OnPaneChanged;
        }
    }

    /// <summary>
    /// A pane without a title of its own (an untitled sheet) appeared: VoiceOver moves to its first element, and UIKit has no pane
    /// title, so what it is ("Sheet", "Dialog") is announced after that element. A titled pane is read by its title element.
    /// </summary>
    private static void OnPaneChanged(SkUiSemanticsNode node, SkUiPaneChange change)
    {
        if (change == SkUiPaneChange.Appeared && node.Pane is { HasTitle: false } pane)
            OnAnnouncement(node, pane.Title, SkUiLiveRegion.Polite);
    }

    /// <summary>
    /// While a modal pane shows (a modal sheet), the surface's container is accessibility-modal: VoiceOver leaves out the views beside it
    /// (the drawn page behind the pane already left the tree). While the flag is set, changes are watched whether VoiceOver runs or not,
    /// so it goes when the pane does (other clients, and VoiceOver started later, must not find a stale modal surface).
    /// </summary>
    private void ApplyModal(SkUiSemanticsTree tree)
    {
        var modal = tree.HasModalPane;
        if (_container.AccessibilityViewIsModal != modal)
            _container.AccessibilityViewIsModal = modal;
        WatchModal(modal);
    }

    private void WatchModal(bool watch)
    {
        if (_owner is null || watch == _watchingModal)
            return;
        _watchingModal = watch;
        if (watch)
            _owner.Changed += OnModalChanged;
        else
            _owner.Changed -= OnModalChanged;
    }

    private void OnModalChanged(bool structureChanged, IReadOnlyList<int> changed) => ApplyModal(Tree);

    /// <summary>VoiceOver's escape (two-finger scrub) on element <paramref name="id"/> or the surface (<c>null</c>): closes an open suggestion list, else the pane around it.</summary>
    public bool Escape(int? id) => _owner?.Escape(id) == true;

    /// <summary>Stops keeping the tree (the handler disconnects).</summary>
    public void Detach()
    {
        _container.AccessibilityViewIsModal = false;
#if MACCATALYST
        DetachFocus();
#endif
        if (ReferenceEquals(_root.SemanticFocusRequested?.Target, this))
            _root.SemanticFocusRequested = null;
        if (ReferenceEquals(_root.SemanticFocusAsked?.Target, this))
            _root.SemanticFocusAsked = null;
        Listen(false);
        WatchModal(false);
        _owner?.Detach();
        _owner = null;
        _elements.Clear();
        _array = null;
        _idleTextInput?.RemoveFromSuperview();
        _idleTextInput = null;
    }

    /// <summary>The container's accessibility elements (<c>accessibilityElements</c>).</summary>
    public NSArray Elements()
    {
        var tree = Tree;
        var voiceOver = UIAccessibility.IsVoiceOverRunning;
        Listen(voiceOver);
        if (_array is { } array && _builtVersion == _owner!.Version && _builtForVoiceOver == voiceOver)
            return array;
        var items = new List<NSObject>();
        var live = new HashSet<int>();
        foreach (var node in tree.Flatten())
        {
            if (node.IsNative)
            {
                if ((node.Source as SkUiMauiContentView)?.Content?.Handler?.PlatformView is UIView native)
                    items.Add(native);
                continue;
            }
            // Id-only elements are for UI tests (ExposeAutomationIds): VoiceOver would stop on them.
            if (node.IsIdOnly && voiceOver)
                continue;
            // A scroller without a name is only a container: its children are the elements (they scroll it). One with an id
            // stays for UI tests (ExposeAutomationIds) while VoiceOver is off.
            if (node.Role == SkUiSemanticsRole.ScrollView && node.Label is null
                && (voiceOver || node.AutomationId is null || !SkUiAccessibility.ExposeAutomationIds))
                continue;
            // A pane (an open sheet's panel) is only a container: VoiceOver moves to its title when it opens, and the surface is
            // accessibility-modal while a modal pane shows.
            if (node.Pane is not null && node.Label is null)
                continue;
            if (!_elements.TryGetValue(node.Id, out var element) || element is SkUiTextFieldAccessibilityElement != NavigatesText(node))
                _elements[node.Id] = element = NavigatesText(node)
                    ? new SkUiTextFieldAccessibilityElement(_container, this, node.Id)
                    : new SkUiAccessibilityElement(_container, this, node.Id);
            Apply(element, node);
            items.Add(element);
            live.Add(node.Id);
        }
#if MACCATALYST
        if (KeepReaderElement(tree, live) is { } leaving)
        {
            items.Add(leaving);
            live.Add(leaving.Id);
        }
#endif
        foreach (var id in _elements.Keys.Where(id => !live.Contains(id)).ToList())
            _elements.Remove(id);
        ApplyModal(tree);
        ReleaseIdleTextInput();
        _builtVersion = _owner!.Version;
        _builtForVoiceOver = voiceOver;
        return _array = NSArray.FromNSObjects(items.ToArray());
    }

    /// <summary>The tree version the element array was built from (not the tree: it would keep its nodes alive).</summary>
    private int _builtVersion = -1;

    /// <summary>Whether the element array was built while VoiceOver ran (without id-only elements).</summary>
    private bool _builtForVoiceOver;

    private void OnSemanticsChanged(bool structureChanged, IReadOnlyList<int> changed)
    {
        var tree = Tree;
        // Before the VoiceOver check: a pane that went (or became modal) while VoiceOver stopped must not leave the flag behind.
        ApplyModal(tree);
        if (!UIAccessibility.IsVoiceOverRunning)
        {
            Listen(false);
            return;
        }
        // A field became or stopped being a password: its element changes kind, as when the structure changes.
        if (!structureChanged)
            foreach (var id in changed)
                if (_elements.TryGetValue(id, out var element) && tree.Find(id) is { } node
                    && element is SkUiTextFieldAccessibilityElement != NavigatesText(node))
                    structureChanged = true;
        if (structureChanged)
        {
            _array = null;
            ReleaseIdleTextInput();
#if MACCATALYST
            _ = Elements(); // the element the reader is on may be gone: kept for now
#endif
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, null);
            return;
        }
        // Values and states: update the elements in place (VoiceOver reads them when it next asks).
        foreach (var id in changed)
            if (_elements.TryGetValue(id, out var element) && tree.Find(id) is { } node)
                Apply(element, node);
        _builtVersion = _owner!.Version;
    }

    private void Apply(SkUiAccessibilityElement element, SkUiSemanticsNode node)
    {
        element.AccessibilityLabel = node.Label;
        element.AccessibilityHint = node.Hint;
        element.AccessibilityIdentifier = node.AutomationId;
        var bounds = node.Bounds;
        element.AccessibilityFrameInContainerSpace = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        element.Lines = node.Lines;
        var traits = UIAccessibilityTrait.None;
        string? value = node.DisplayValue;
        // Expanded or collapsed in VoiceOver's own words since iOS 18, else in ours. Not a combo box, read as UIKit's pop-up button.
        if (OperatingSystem.IsIOSVersionAtLeast(18) || OperatingSystem.IsMacCatalystVersionAtLeast(18))
            element.SetExpanded(node.ExpansionText is null ? null : node.IsExpanded);
        else
            value = node.ValueWithExpansion;
        switch (node.Role)
        {
            case SkUiSemanticsRole.Text:
                traits |= UIAccessibilityTrait.StaticText;
                break;
            case SkUiSemanticsRole.Image:
                traits |= UIAccessibilityTrait.Image;
                break;
            case SkUiSemanticsRole.Button:
                traits |= UIAccessibilityTrait.Button;
                break;
            case SkUiSemanticsRole.Link:
                traits |= UIAccessibilityTrait.Link;
                break;
            case SkUiSemanticsRole.CheckBox or SkUiSemanticsRole.Switch:
                // As MAUI's check box: UISwitch's traits (VoiceOver reads "switch button, on / off") and its 1 / 0 value.
                traits |= SwitchTraits | UIAccessibilityTrait.Button;
                // A mixed state has no switch value: "mixed", as AppKit reads a mixed check box (a control's own value wins).
                value = node.CheckState switch
                {
                    SkUiCheckState.Checked => "1",
                    SkUiCheckState.Indeterminate => node.Value ?? "mixed",
                    _ => "0"
                };
                break;
            case SkUiSemanticsRole.RadioButton:
                traits |= UIAccessibilityTrait.Button;
                if (node.CheckState == SkUiCheckState.Checked)
                    traits |= UIAccessibilityTrait.Selected;
                // UIKit has no place in a set: said as a segment's is.
                if (node.Position is { } position)
                {
                    var place = string.Format(CultureInfo.CurrentCulture, SkUiStrings.Current.ItemPositionFormat, position.Place, position.Count);
                    value = string.IsNullOrEmpty(value) ? place : $"{value}, {place}";
                }
                break;
            case SkUiSemanticsRole.Slider:
                traits |= UIAccessibilityTrait.Adjustable;
                break;
            case SkUiSemanticsRole.ProgressBar:
                traits |= UIAccessibilityTrait.UpdatesFrequently;
                break;
            case SkUiSemanticsRole.ComboBox:
                // As UIKit's pop-up button (UIButton with a menu): a button read with its selection as the value.
                traits |= UIAccessibilityTrait.Button;
                break;
            case SkUiSemanticsRole.TextField:
                // As a UITextField: its traits (read as a text field), the text as the value (the placeholder, as the label, while
                // empty); activating focuses it. The element navigates the text itself (SkUiTextFieldAccessibilityElement).
                value = string.IsNullOrEmpty(node.Value) ? null : node.Value;
                if (element is SkUiTextFieldAccessibilityElement field)
                    field.Field = (node.Source as ISkUiTextInputNode)?.TextInputClient;
                traits |= (UIAccessibilityTrait)TextFieldTraits;
                ApplyError(element, node);
                break;
            default:
                if ((node.Actions & SkUiSemanticsActions.Activate) != 0)
                    traits |= UIAccessibilityTrait.Button;
                break;
        }
        if (node.UpdatesFrequently)
            traits |= UIAccessibilityTrait.UpdatesFrequently;
        if (node.HeadingLevel != SemanticHeadingLevel.None)
            traits |= UIAccessibilityTrait.Header;
        if (!node.IsEnabled)
            traits |= UIAccessibilityTrait.NotEnabled;
        element.AccessibilityTraits = (ulong)traits;
        element.AccessibilityValue = value;
        element.ApplyCustomActions(node.EnabledCustomActions);
    }

    /// <summary>
    /// A text field's error (<c>HasError</c> with an error text): UIKit has no invalid state, and a hint is not read by users who turn
    /// hints off, so the error joins the label (and leaves the hint), and it is announced when it appears on the field VoiceOver is on.
    /// </summary>
    private static void ApplyError(SkUiAccessibilityElement element, SkUiSemanticsNode node)
    {
        if (node.TextField is not { HasError: true, Message: { } message } || string.IsNullOrWhiteSpace(message))
        {
            element.AnnouncedError = null;
            return;
        }
        var error = message.Trim();
        element.AccessibilityLabel = node.Label is { } label ? $"{label}, {error}" : error;
        // The tree's hint reads the message first ("error, app's hint"): only the app's hint stays.
        var hint = node.Hint;
        element.AccessibilityHint = hint == error ? null : hint?.StartsWith(error + ", ", StringComparison.Ordinal) == true ? hint[(error.Length + 2)..] : hint;
        if (element.AnnouncedError != error && element.AccessibilityElementIsFocused())
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(error));
        element.AnnouncedError = error;
    }

    /// <summary>UISwitch's traits (a private switch trait among them); <c>None</c> until VoiceOver has run once, as in MAUI.</summary>
    private static UIAccessibilityTrait SwitchTraits
    {
        get
        {
            if (_switchTraits is { } traits && traits != UIAccessibilityTrait.None)
                return traits;
            using var probe = new UISwitch();
            _switchTraits = probe.AccessibilityTraits;
            return _switchTraits.Value;
        }
    }

    /// <summary>UITextField's traits (private ones: VoiceOver reads "text field"); <c>0</c> until an accessibility client has run, as <see cref="SwitchTraits"/>.</summary>
    private static ulong TextFieldTraits
    {
        get
        {
            if (_textFieldTraits is { } traits && traits != 0)
                return traits;
            using var probe = new UITextField();
            _textFieldTraits = (ulong)probe.AccessibilityTraits;
            return _textFieldTraits.Value;
        }
    }

    /// <summary>
    /// Whether the element of <paramref name="node"/> navigates its text (<see cref="SkUiTextFieldAccessibilityElement"/>): an
    /// editable field, not a password.
    /// </summary>
    private static bool NavigatesText(SkUiSemanticsNode node) =>
        node is { Role: SkUiSemanticsRole.TextField, TextField.IsPassword: false, Source: ISkUiTextInputNode };

    /// <summary>The focused field's text input view when <paramref name="field"/> is that field (VoiceOver edits through it).</summary>
    internal SkUiTextInputView? FocusedTextInput(ISkUiTextInputClient field) =>
        _container.TextInput?.View is { } view && ReferenceEquals(view.Client, field) ? view : null;

    /// <summary>
    /// The view answering VoiceOver's text questions about <paramref name="field"/>: the focused field's text input view, else an
    /// idle one of the same kind (never first responder, at the container's origin: its coordinates are the surface's) set to the
    /// field until the next field asks or the elements are rebuilt.
    /// </summary>
    internal SkUiTextInputView TextInputFor(ISkUiTextInputClient field)
    {
        if (FocusedTextInput(field) is { } focused)
            return focused;
        if (_idleTextInput is null)
        {
            _idleTextInput = new SkUiTextInputView(_container) { Frame = new CGRect(0, 0, 1, 1) };
            _container.AddSubview(_idleTextInput);
        }
        _idleTextInput.Client = field;
        return _idleTextInput;
    }

    /// <summary>The idle view lets its field go (it would keep a removed field alive).</summary>
    internal void ReleaseIdleTextInput()
    {
        if (_idleTextInput is { } idle)
            idle.Client = null;
    }

    /// <summary>VoiceOver moves the caret or selects in field <paramref name="id"/>.</summary>
    public bool SetSelection(int id, int start, int end)
    {
#if MACCATALYST
        OnReaderActs(id);
#endif
        return _owner?.SetSelection(id, start, end) == true;
    }

    /// <summary>
    /// VoiceOver performs <paramref name="action"/> on element <paramref name="id"/>. A step's new value is on the element when this
    /// returns: VoiceOver reads it right then, as a native slider's (the tree's changes are reported a moment later).
    /// </summary>
    public bool Perform(int id, SkUiSemanticsActions action)
    {
        if (_owner is not { } owner)
            return false;
#if MACCATALYST
        OnReaderActs(id);
#endif
        if (!owner.Perform(id, action))
            return false;
        if (action is SkUiSemanticsActions.Increment or SkUiSemanticsActions.Decrement
            && _elements.TryGetValue(id, out var element) && owner.Tree.Find(id) is { } node)
            Apply(element, node);
        return true;
    }

    /// <summary>VoiceOver performs element <paramref name="id"/>'s named action <paramref name="key"/> (its actions rotor).</summary>
    public bool PerformCustom(int id, SkUiCustomActionKey key)
    {
#if MACCATALYST
        OnReaderActs(id);
#endif
        return _owner?.PerformCustom(id, key) == true;
    }

    /// <summary>VoiceOver's three-finger scroll on an element: pages its innermost scrollable ancestor.</summary>
    public bool Scroll(int id, UIAccessibilityScrollDirection direction)
    {
        if (_owner is not { } owner)
            return false;
        // Vertical directions are the scroll bar's (Down shows what is below: forward); horizontal ones the finger's (Left
        // shows what is on the right: forward), as UIKit's scroll views read them.
        var (forward, horizontal) = direction switch
        {
            UIAccessibilityScrollDirection.Down => (true, false),
            UIAccessibilityScrollDirection.Up => (false, false),
            UIAccessibilityScrollDirection.Left => (true, true),
            UIAccessibilityScrollDirection.Right => (false, true),
            UIAccessibilityScrollDirection.Next => (true, (bool?)null),
            _ => (false, (bool?)null)
        };
        var action = forward ? SkUiSemanticsActions.ScrollForward : SkUiSemanticsActions.ScrollBackward;
        for (var node = owner.Tree.Find(id); node is not null; node = node.Parent)
        {
            if (node.Role != SkUiSemanticsRole.ScrollView || (horizontal is { } axis && axis != node.IsHorizontal)
                || (node.EnabledActions & action) == 0)
                continue;
            if (!owner.Perform(node.Id, action))
                return false;
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.PageScrolled, null);
            return true;
        }
        return false;
    }

    /// <summary>VoiceOver moved to an element: a partly scrolled-out element scrolls into view, as in native lists.</summary>
    public void OnFocused(int id)
    {
#if MACCATALYST
        _lastReader = id;
        if (_leavingReader is { } leaving && leaving != id)
            LetReaderElementGo(leaving);
#endif
        if (_owner?.Tree.Find(id)?.Source is { } source)
            SkUiSemantics.BringIntoView(source);
    }

    /// <summary>
    /// The drawn element at <paramref name="local"/> (the container's coordinates) for VoiceOver's explore by touch: the front-most,
    /// innermost one (<see cref="SkUiSemanticsTree.HitTest(Point)"/>), as on the other platforms. UIKit itself picks among the elements
    /// whose frames hold the point (the top-left one on iOS 16+), so a part inside its control (a field's clear or reveal button)
    /// or an action inside a described group would never be found. <c>null</c> over a hosted native view or nothing: UIKit's own
    /// search answers.
    /// </summary>
    internal NSObject? HitTest(CGPoint local)
    {
        _ = Elements();
        var point = new Point(local.X, local.Y);
        // Not every node is an element (a scroller without a name, id-only nodes while VoiceOver runs): its element ancestor is.
        for (var node = Tree.HitTest(point); node is not null; node = node.Parent)
        {
            if (node.IsNative)
                return null;
            if (_elements.TryGetValue(node.Id, out var element))
                return element;
        }
        return null;
    }

    private void RequestAccessibilityFocus(int id)
    {
        _ = Elements();
        if (!_elements.TryGetValue(id, out var element))
            return;
#if MACCATALYST
        if (SkUiScreenReader.IsRunning)
        {
            MoveReaderTo(id);
            return;
        }
#endif
        UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, element);
    }

    /// <summary>The element VoiceOver is on, when it is one of this surface's.</summary>
    private int? AskReaderFocus()
    {
        if (!UIAccessibility.IsVoiceOverRunning)
            return null;
        var focused = UIAccessibility.FocusedElement(UIView.NotificationVoiceOverIdentifier);
#if MACCATALYST
        if (focused is null)
            return _lastReader;
#endif
        // Not by its container: UIKit clears that of an element that left the list, and the reader may be on one still (a closed sheet's button).
        return focused is SkUiAccessibilityElement element && ReferenceEquals(element.Bridge, this) ? element.Id : null;
    }
}

/// <summary>One drawn element as VoiceOver sees it.</summary>
internal class SkUiAccessibilityElement : UIAccessibilityElement
{
    private readonly WeakReference<SkUiAccessibilityBridge> _bridge;

    public SkUiAccessibilityElement(NSObject container, SkUiAccessibilityBridge bridge, int id) : base(container)
    {
        _bridge = new WeakReference<SkUiAccessibilityBridge>(bridge);
        Id = id;
        IsAccessibilityElement = true;
    }

    public int Id { get; }

    /// <summary>A text field's error as last applied (announced once when it appears while VoiceOver is on the field).</summary>
    internal string? AnnouncedError { get; set; }

    /// <summary>The boxes of an element over several lines (a wrapped link), in the container's coordinates; <c>null</c>: its frame.</summary>
    internal IReadOnlyList<Rect>? Lines { get; set; }

    /// <summary>
    /// What VoiceOver outlines instead of the frame, in screen coordinates: a wrapped link's box on each line, as the frame around them is
    /// almost the whole label. Asked for each time, as the surface can move on the screen.
    /// </summary>
    [Export("accessibilityPath")]
    public UIBezierPath? AccessibilityOutline()
    {
        if (Lines is not { Count: > 1 } lines || AccessibilityContainer is not UIView container)
            return null;
        var path = new UIBezierPath();
        foreach (var line in lines)
            path.AppendPath(UIBezierPath.FromRect(new CGRect(line.X, line.Y, line.Width, line.Height)));
        return UIAccessibility.ConvertPathToScreenCoordinates(path, container);
    }

    /// <summary>
    /// Tells UIKit (iOS and Mac Catalyst 18 and later) that the element is expanded or collapsed; <c>null</c>: neither. With the setter of
    /// <c>accessibilityExpandedStatus</c>, which the bindings have only on UIKit's own views: the Mac's accessibility does not ask an
    /// overridden getter.
    /// </summary>
    internal void SetExpanded(bool? isExpanded)
    {
        if (isExpanded == _isExpanded)
            return;
        _isExpanded = isExpanded;
        objc_msgSend(Handle, SetExpandedStatus, isExpanded switch
        {
            null => 0, // UIAccessibilityExpandedStatusUnsupported, …Expanded, …Collapsed
            true => 1,
            false => 2
        });
    }

    private bool? _isExpanded;
    private static readonly IntPtr SetExpandedStatus = ObjCRuntime.Selector.GetHandle("setAccessibilityExpandedStatus:");

    [System.Runtime.InteropServices.DllImport(ObjCRuntime.Constants.ObjectiveCLibrary)]
    private static extern void objc_msgSend(IntPtr receiver, IntPtr selector, nint argument);

    /// <summary>The bridge, while the surface is there.</summary>
    internal SkUiAccessibilityBridge? Bridge => _bridge.TryGetTarget(out var bridge) ? bridge : null;

    private bool Perform(SkUiSemanticsActions action) => Bridge?.Perform(Id, action) == true;

    /// <summary>VoiceOver's double tap (an informal-protocol method: exported, not overridden).</summary>
    [Export("accessibilityActivate")]
    public bool AccessibilityActivate() => Perform(SkUiSemanticsActions.Activate);

    public override void AccessibilityIncrement() => Perform(SkUiSemanticsActions.Increment);

    public override void AccessibilityDecrement() => Perform(SkUiSemanticsActions.Decrement);

    public override bool AccessibilityScroll(UIAccessibilityScrollDirection direction) => Bridge?.Scroll(Id, direction) == true;

    public override void AccessibilityElementDidBecomeFocused() => Bridge?.OnFocused(Id);

    /// <summary>VoiceOver's escape (two-finger scrub): an open suggestion list, else the pane around the element (an open sheet) closes, as with Escape and Back.</summary>
    public override bool AccessibilityPerformEscape() => Bridge?.Escape(Id) == true;

    /// <summary>
    /// An element asked for the element at a screen point (UIKit's private hit test, as Flutter's iOS engine overrides it): the
    /// front-most, innermost drawn element there (<see cref="SkUiAccessibilityBridge.HitTest"/>). UIKit's search from the window
    /// asks the container (<c>SkUiOverlayContainer</c>), which answers the same way.
    /// </summary>
    [Export("_accessibilityHitTest:withEvent:")]
    public NSObject? AccessibilityHitTest(CGPoint point, UIEvent? uiEvent)
    {
        // A stale element (its bridge detached with the page's handler) answers nothing: building the tree again would subscribe
        // the detached root and keep the old platform view alive.
        if (AccessibilityContainer is not UIView container || Bridge is not { IsAttached: true } bridge)
            return null;
        return ScreenToLocal(container, point) is { } local ? bridge.HitTest(local) : null;
    }

    /// <summary>
    /// A point in screen coordinates (as accessibility frames are) in <paramref name="view"/>'s coordinates. Accessibility's own
    /// conversion first (it knows Mac Catalyst's scaling); where it gives nothing (no accessibility server runs: an element asked
    /// directly) UIKit's screen coordinate space; <c>null</c> off screen.
    /// </summary>
    internal static CGPoint? ScreenToLocal(UIView view, CGPoint point)
    {
        var bounds = view.Bounds;
        var screen = UIAccessibility.ConvertFrameToScreenCoordinates(bounds, view);
        if (screen.Width > 0 && screen.Height > 0)
            return new CGPoint((point.X - screen.X) * bounds.Width / screen.Width, (point.Y - screen.Y) * bounds.Height / screen.Height);
        return view.Window?.Screen is { } display ? view.ConvertPointFromCoordinateSpace(point, display.CoordinateSpace) : null;
    }

    private string[]? _customActions;

    /// <summary>Offers the element's named actions in VoiceOver's actions rotor (kept while their names are the same).</summary>
    internal void ApplyCustomActions(string[]? names)
    {
        if (ReferenceEquals(names, _customActions)
            || (names is not null && _customActions is not null && names.AsSpan().SequenceEqual(_customActions)))
            return;
        _customActions = names;
        if (names is null)
        {
            AccessibilityCustomActions = null;
            return;
        }
        // The handlers must not capture this: a block keeps its delegate alive until the block goes, so
        // element → actions → block → delegate → element would never be collected.
        var weakBridge = _bridge;
        var id = Id;
        var actions = new UIAccessibilityCustomAction[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            var key = SkUiCustomActionKey.Of(names, index);
            actions[index] = new UIAccessibilityCustomAction(names[index],
                (Func<UIAccessibilityCustomAction, bool>)(_ => weakBridge.TryGetTarget(out var bridge) && bridge.PerformCustom(id, key)));
        }
        AccessibilityCustomActions = actions;
    }
}

/// <summary>Hardware keyboard presses of a focused surface container as <see cref="SkUiKey"/>s.</summary>
internal static class SkUiAppleKeys
{
    /// <summary>
    /// The key as a <see cref="SkUiKey"/>; a printable character (without Command or Control) as <see cref="SkUiKey.Character"/>;
    /// Command or Control with a letter as <see cref="SkUiKey.Character"/> with the lowercase letter (a shortcut: select all).
    /// </summary>
    public static SkUiKey Map(UIKey key, out char character)
    {
        character = '\0';
        var mapped = Map(key);
        if (mapped != SkUiKey.None)
            return mapped;
        if ((key.ModifierFlags & (UIKeyModifierFlags.Command | UIKeyModifierFlags.Control)) != 0)
        {
            var lower = key.CharactersIgnoringModifiers is { Length: 1 } letter ? char.ToLowerInvariant(letter[0]) : '\0';
            if (lower is not (>= 'a' and <= 'z'))
                return SkUiKey.None;
            character = lower;
            return SkUiKey.Character;
        }
        if (key.Characters is { Length: 1 } text && text[0] > ' ' && !char.IsControl(text[0]))
        {
            character = text[0];
            return SkUiKey.Character;
        }
        return SkUiKey.None;
    }

    public static SkUiKey Map(UIKey key) => key.KeyCode switch
    {
        UIKeyboardHidUsage.KeyboardTab => SkUiKey.Tab,
        UIKeyboardHidUsage.KeyboardReturnOrEnter or UIKeyboardHidUsage.KeypadEnter => SkUiKey.Enter,
        UIKeyboardHidUsage.KeyboardSpacebar => SkUiKey.Space,
        UIKeyboardHidUsage.KeyboardEscape => SkUiKey.Escape,
        UIKeyboardHidUsage.KeyboardLeftArrow => SkUiKey.Left,
        UIKeyboardHidUsage.KeyboardUpArrow => SkUiKey.Up,
        UIKeyboardHidUsage.KeyboardRightArrow => SkUiKey.Right,
        UIKeyboardHidUsage.KeyboardDownArrow => SkUiKey.Down,
        UIKeyboardHidUsage.KeyboardPageUp => SkUiKey.PageUp,
        UIKeyboardHidUsage.KeyboardPageDown => SkUiKey.PageDown,
        UIKeyboardHidUsage.KeyboardHome => SkUiKey.Home,
        UIKeyboardHidUsage.KeyboardEnd => SkUiKey.End,
        UIKeyboardHidUsage.KeyboardDeleteOrBackspace => SkUiKey.Backspace,
        UIKeyboardHidUsage.KeyboardDeleteForward => SkUiKey.Delete,
        UIKeyboardHidUsage.KeyboardInsert => SkUiKey.Insert,
        _ => SkUiKey.None
    };

    public static SkUiKeyModifiers Modifiers(UIKey key)
    {
        var flags = key.ModifierFlags;
        return (flags.HasFlag(UIKeyModifierFlags.Shift) ? SkUiKeyModifiers.Shift : 0)
            | (flags.HasFlag(UIKeyModifierFlags.Control) ? SkUiKeyModifiers.Control : 0)
            | (flags.HasFlag(UIKeyModifierFlags.Alternate) ? SkUiKeyModifiers.Alt : 0)
            | (flags.HasFlag(UIKeyModifierFlags.Command) ? SkUiKeyModifiers.Command : 0);
    }
}
#endif
