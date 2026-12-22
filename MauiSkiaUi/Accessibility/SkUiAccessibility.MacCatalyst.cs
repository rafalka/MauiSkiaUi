#if MACCATALYST
using System.Runtime.InteropServices;
using CoreFoundation;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace MauiSkiaUi;

/// <summary>
/// What VoiceOver on the Mac needs beyond iOS. There it follows the app's focused element
/// (<c>AXFocusedUIElement</c>), which UIKit answers from the first responder: the surface's container, or the focused field's hidden text
/// input view. Neither is an element, so macOS was told the window, and VoiceOver began again at its first element (the back button).
/// A UIKit layout change reaches macOS without the element to go to, so the reader is sent through the focused element as well.
/// </summary>
internal sealed partial class SkUiAccessibilityBridge
{
    /// <summary>The element the reader was sent to, reported as the focused one until keyboard focus moves, the reader acts on another one or the element goes.</summary>
    private int? _readerTarget;

    /// <summary>
    /// The element VoiceOver was last known to be on: it acted on it, or was sent there, also by the keyboard focus. Used where UIKit does not say where it is.
    /// </summary>
    private int? _lastReader;

    /// <summary>Whether the surface can be first responder without a focusable node: for the element the reader is sent to.</summary>
    internal bool HasReaderTarget => _readerTarget is not null;

    /// <summary>
    /// The element that is the focused one while this surface is first responder: the one the reader was sent to (an opened sheet's
    /// title), else the focused node's (its focused link's); <c>null</c>: UIKit's own answer.
    /// </summary>
    internal NSObject? FocusedElement
    {
        get
        {
            var focus = _root.FocusManagerIfCreated;
            if (_readerTarget is null && focus?.Focused is null)
                return null;
            _ = Elements();
            if (_readerTarget is { } target)
            {
                if (_elements.TryGetValue(target, out var asked))
                    return asked;
                _readerTarget = null;
            }
            return focus?.Focused is { } node && Tree.FindFocused(node, focus.FocusedPart) is { } found
                ? _elements.GetValueOrDefault(found.Id)
                : null;
        }
    }

    private void AttachFocus() => _root.FocusManager.FocusChanged += OnKeyboardFocusChanged;

    private void DetachFocus()
    {
        _root.FocusManager.FocusChanged -= OnKeyboardFocusChanged;
        _readerTarget = null;
        // The reader was in a surface that goes (a popup's list): it goes on from the element with keyboard focus (its field).
        if (AskReaderFocus() is not null)
            SkUiMacAccessibility.PostFocusChanged();
        _leavingReader = _lastReader = null;
        _leaves++;
    }

    /// <summary>
    /// <paramref name="view"/> (the container, or the field's text input view) becomes first responder through <paramref name="become"/>.
    /// UIKit reports that a moment later as the container's first element, whatever has the focus (Tab to the third button would read the
    /// first, an opened sheet its drag handle, not its title), but not for a view whose elements are hidden as it happens: hidden for just
    /// that long, and reported here.
    /// </summary>
    internal bool TakeFirstResponder(UIView view, Func<bool> become)
    {
        if (!SkUiScreenReader.IsRunning)
            return become();
        var hidden = view.AccessibilityElementsHidden;
        view.AccessibilityElementsHidden = true;
        try
        {
            return become();
        }
        finally
        {
            view.AccessibilityElementsHidden = hidden;
            if (!_root.FocusManager.IsQuiet)
                SkUiMacAccessibility.PostFocusChanged();
        }
    }

    /// <summary>
    /// The drawn keyboard focus moved: the reader follows, also between nodes of one surface, where the first responder stays the same.
    /// Not for a quiet change (<see cref="SkUiFocusManager.IsQuiet"/>): the reader is sent elsewhere then.
    /// </summary>
    private void OnKeyboardFocusChanged(ISkUiAccessibleNode? node)
    {
        if (node is null || _root.FocusManager.IsQuiet)
            return;
        _readerTarget = _lastReader = null;
        if (!SkUiScreenReader.IsRunning || FocusedElement is not { } focused)
            return;
        _lastReader = (focused as SkUiAccessibilityElement)?.Id; // it follows
        SkUiMacAccessibility.PostFocusChanged();
    }

    /// <summary>
    /// The caret or the selection of the focused field moved: the reader reads what it passed. A changed text needs no report: UIKit makes
    /// one of the text input view's own.
    /// </summary>
    internal void OnFieldSelectionChanged()
    {
        // Not the field's selection as it takes focus: the reader reads the field then, or a sheet's title (quiet).
        if (!SkUiScreenReader.IsRunning || _root.FocusManager.IsQuiet || SkUiMacAccessibility.IsFocusReportPending)
            return;
        _readerTarget = null;
        if (FocusedElement is not null)
            SkUiMacAccessibility.PostSelectedTextChanged();
    }

    /// <summary>
    /// UIKit typed into the focused field, which it reports itself. The reader may still be on the title of the sheet that focused the field
    /// quietly: it goes to the field.
    /// </summary>
    internal void OnFieldTyped()
    {
        if (_readerTarget is null)
            return;
        _readerTarget = _lastReader = null;
        if (!SkUiScreenReader.IsRunning || FocusedElement is not { } focused)
            return;
        _lastReader = (focused as SkUiAccessibilityElement)?.Id;
        SkUiMacAccessibility.PostFocusChanged();
    }

    /// <summary>The reader acts on element <paramref name="id"/>: it is there, no longer where it was sent before (a sheet's title).</summary>
    private void OnReaderActs(int id)
    {
        _lastReader = id;
        // Without keyboard focus the surface may be first responder only for the target: some element has to stay the focused one.
        if (_readerTarget is not null && _readerTarget != id)
            _readerTarget = _root.FocusManagerIfCreated?.Focused is null ? id : null;
    }

    /// <summary>Sends the reader to <paramref name="id"/>: it becomes the app's focused element, for which the surface has to be first responder.</summary>
    private void MoveReaderTo(int id)
    {
        _readerTarget = _lastReader = id;
        if (_leavingReader is { } leaving && leaving != id)
            LetReaderElementGo(leaving);
        if (!_container.IsFirstResponder && !_container.TextInputHasFocus)
            _container.BecomeFirstResponder();
        SkUiMacAccessibility.PostFocusChanged();
    }

    /// <summary>How many times UIKit's focus moved to the container a moment ago (<see cref="OnContainerFocused"/>).</summary>
    private int _entries;

    /// <summary>How long that lasts: UIKit's report comes some milliseconds after the move.</summary>
    private static readonly TimeSpan EntryReport = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// UIKit's focus moved to the container (Tab from a native view). UIKit reports that too, whether its elements are hidden or not, and as
    /// its first element: until then the focused one is the first (<see cref="ElementsInFocusOrder"/>), else VoiceOver goes to a heading above it.
    /// </summary>
    internal void OnContainerFocused()
    {
        if (!SkUiScreenReader.IsRunning)
            return;
        _entries++;
        After(EntryReport, () => _entries--);
    }

    /// <summary><see cref="Elements"/>, with the focused one first while UIKit reports that focus came to the container.</summary>
    internal NSArray ElementsInFocusOrder()
    {
        var elements = Elements();
        if (_entries == 0 || FocusedElement is not { } focused)
            return elements;
        var items = new List<NSObject> { focused };
        for (nuint index = 0; index < elements.Count; index++)
            if (elements.GetItem<NSObject>(index) is { } item && !ReferenceEquals(item, focused))
                items.Add(item);
        return NSArray.FromNSObjects(items.ToArray());
    }

    private static void After(TimeSpan delay, Action action) => SkUiMacAccessibility.After(delay, action);

    /// <summary>
    /// The element the reader was on as it left the tree, still in the container's list until the reader has moved on
    /// (<see cref="KeepReaderElement"/>).
    /// </summary>
    private int? _leavingReader;

    /// <summary>Raised as an element is kept and as it goes or returns: the same one can leave again before the timers of its last time ran.</summary>
    private int _leaves;

    /// <summary>How long that element is the focused one: 150 ms from its report, long enough for VoiceOver to see the focus move from it.</summary>
    private static readonly TimeSpan LeavingFocus = SkUiMacAccessibility.ReportDelay + TimeSpan.FromMilliseconds(150);

    /// <summary>When it goes if the reader does not say that it moved on.</summary>
    private static readonly TimeSpan LeavingTimeout = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// The element the reader is on when it is no longer in the <paramref name="tree"/> (a chosen suggestion, a clear button) and another
    /// one has the keyboard focus: the reader goes there. VoiceOver loses its place with an element that is gone, passes over a focus
    /// change to the element it took for the focused one all along, and goes to the window's first element some 2 s later. So the element
    /// stays for a moment, is reported as the focused one, and then the one with the keyboard focus is. Not while a node is focused
    /// quietly (as a sheet opens): the reader is sent to another element then.
    /// </summary>
    private SkUiAccessibilityElement? KeepReaderElement(SkUiSemanticsTree tree, HashSet<int> live)
    {
        if (_leavingReader is { } leaving)
        {
            if (!live.Contains(leaving))
                return _elements.GetValueOrDefault(leaving);
            _leaves++;
            _leavingReader = null; // back in the tree (a clear button, as text is typed again)
            if (_readerTarget == leaving)
            {
                _readerTarget = null;
                SkUiMacAccessibility.PostFocusChanged();
            }
            return null;
        }
        // Sent elsewhere already, or about to be (a sheet's title, a closed one's opener): the reader goes there.
        if (_root.FocusManager.IsQuiet)
            return null;
        if (_readerTarget is { } target && live.Contains(target))
            return null;
        if (!_container.IsFirstResponder && !_container.TextInputHasFocus)
            return null;
        if (AskReaderFocus() is not { } reader || live.Contains(reader) || !_elements.TryGetValue(reader, out var element)
            || _root.FocusManagerIfCreated is not { Focused: { } node } focus || tree.FindFocused(node, focus.FocusedPart) is not { } focused
            || !live.Contains(focused.Id))
            return null;
        _leavingReader = _readerTarget = reader;
        var leave = ++_leaves;
        SkUiMacAccessibility.PostFocusChanged();
        After(LeavingFocus, () =>
        {
            if (_leaves != leave || _readerTarget != reader)
                return;
            _readerTarget = null;
            SkUiMacAccessibility.PostFocusChanged();
        });
        After(LeavingTimeout, () =>
        {
            if (_leaves == leave)
                LetReaderElementGo(reader);
        });
        return element;
    }

    /// <summary>The reader moved on from element <paramref name="id"/>, which left the tree before, or had its time to.</summary>
    private void LetReaderElementGo(int id)
    {
        if (_leavingReader != id)
            return;
        _leaves++;
        _leavingReader = null;
        _elements.Remove(id); // else it would be kept again while the reader stays on it
        if (_lastReader == id)
            _lastReader = null;
        if (_readerTarget == id)
            _readerTarget = null;
        _array = null;
        UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, null);
    }
}

/// <summary>
/// AppKit's accessibility notifications (its public API) for the app's focused element, from a Mac Catalyst app. UIKit has none for
/// them, and a <see cref="UIAccessibility"/> notification reaches macOS without the element it was posted with.
/// </summary>
internal static class SkUiMacAccessibility
{
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";

    // AppKit's NSAccessibility…Notification constants.
    private static readonly NSString FocusedElementChanged = new("AXFocusedUIElementChanged");
    private static readonly NSString SelectedTextChanged = new("AXSelectedTextChanged");

    private static readonly IntPtr SharedApplication = Selector.GetHandle("sharedApplication");
    private static readonly IntPtr FocusedUIElement = Selector.GetHandle("accessibilityFocusedUIElement");

    [DllImport(AppKit)]
    private static extern void NSAccessibilityPostNotification(IntPtr element, IntPtr notification);

    [DllImport(Constants.ObjectiveCLibrary)]
    private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);

    /// <summary>Whether <see cref="PostFocusChanged"/> was called and macOS is not told yet.</summary>
    public static bool IsFocusReportPending { get; private set; }

    /// <summary>
    /// How long a focus change waits for its report. After a click macOS reports the window's content some milliseconds after the drawn focus
    /// moved, and VoiceOver may then stay where it is: ours has to be the last one. It is also one report for the several steps of a move
    /// (the drawn focus, the first responder, a sheet's title), of which VoiceOver would read each.
    /// </summary>
    internal static readonly TimeSpan ReportDelay = TimeSpan.FromMilliseconds(100);

    /// <summary>The app's focused element is another one now: VoiceOver goes there.</summary>
    public static void PostFocusChanged()
    {
        if (IsFocusReportPending)
            return;
        IsFocusReportPending = true;
        After(ReportDelay, static () =>
        {
            IsFocusReportPending = false;
            Post(FocusedElementChanged);
        });
    }

    internal static void After(TimeSpan delay, Action action) =>
        DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, delay), action);

    /// <summary>The caret or the selection of the focused field moved.</summary>
    public static void PostSelectedTextChanged() => Post(SelectedTextChanged);

    private static void Post(NSString notification)
    {
        // The Mac side of the element UIKit answers with: AppKit asks it as VoiceOver does.
        var application = objc_msgSend(Class.GetHandle("NSApplication"), SharedApplication);
        if (application != IntPtr.Zero && objc_msgSend(application, FocusedUIElement) is var element && element != IntPtr.Zero)
            NSAccessibilityPostNotification(element, notification.Handle);
    }
}
#endif
