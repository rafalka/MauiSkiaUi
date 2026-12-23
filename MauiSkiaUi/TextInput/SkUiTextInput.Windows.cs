#if WINDOWS
using Microsoft.UI.Xaml.Input;
using Windows.System;
using FocusState = Microsoft.UI.Xaml.FocusState;
using RoutedEventArgs = Microsoft.UI.Xaml.RoutedEventArgs;
using UIElement = Microsoft.UI.Xaml.UIElement;
using XamlThickness = Microsoft.UI.Xaml.Thickness;
using XamlVisibility = Microsoft.UI.Xaml.Visibility;

namespace MauiSkiaUi;

/// <summary>
/// The text input of one surface on Windows (<see cref="ISkUiTextInputProxy"/>): while a drawn field is focused, a transparent WinUI
/// <see cref="Microsoft.UI.Xaml.Controls.TextBox"/> over the field's text has keyboard focus. It brings the input methods (TSF composition), the touch keyboard,
/// dictation and input scopes; the field stays the source of truth: navigation, deletion and shortcut keys go to the field, and the
/// box's text changes (typed characters, the input method's text) reach the field as one diff each, its composition as the field's
/// composition. The field's changes from keys and the app are copied back into the box.
/// </summary>
/// <remarks>
/// CoreTextEditContext (the protocol on the surface itself) needs <c>CoreTextServicesManager.GetForCurrentView()</c>, which depends
/// on a CoreWindow WinUI 3 desktop apps do not have; a hidden text box works in every host (see docs/design/TextInput.md).
/// </remarks>
internal sealed partial class SkUiWindowsTextInput : ISkUiTextInputProxy
{
    /// <summary>What a password field's box holds for each UTF-16 unit of its text (as MAUI's password text box).</summary>
    private const char MaskCharacter = '\u25CF';

    private readonly SkUiOverlayContainer _container;
    private readonly InputBox _box;
    private ISkUiTextInputClient? _client;
    private int _pushing;
    private bool _composing;
    private readonly HashSet<VirtualKey> _handledKeys = [];

    public SkUiWindowsTextInput(SkUiOverlayContainer container)
    {
        _container = container;
        _box = new InputBox
        {
            Opacity = 0,
            // Not IsHitTestVisible = false: WinUI then raises neither TextChanged nor SelectionChanged (only TextChanging). An
            // empty clip leaves nothing to hit (clicks reach the surface), and the box keeps its place for the input method.
            Clip = new Microsoft.UI.Xaml.Media.RectangleGeometry(),
            MinWidth = 0,
            MinHeight = 0,
            Padding = new XamlThickness(0),
            BorderThickness = new XamlThickness(0),
            UseSystemFocusVisuals = false,
            AllowFocusOnInteraction = false,
            Visibility = XamlVisibility.Collapsed
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(_box, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        _box.TextChanged += OnBoxTextChanged;
        _box.SelectionChanged += OnBoxSelectionChanged;
        _box.TextCompositionStarted += (_, _) => _composing = true;
        _box.TextCompositionChanged += OnCompositionChanged;
        _box.TextCompositionEnded += OnCompositionEnded;
        _box.PreviewKeyDown += OnBoxPreviewKeyDown;
        _box.KeyUp += OnBoxKeyUp;
        _box.LosingFocus += OnBoxLosingFocus;
        container.Children.Add(_box);
    }

    /// <summary>Typed characters arrive through the text box (its text changes), not as key events.</summary>
    public bool ReceivesCharacters => true;

    /// <summary>Whether the text box has keyboard focus (the surface has it through the box).</summary>
    internal bool HasFocus => _box.FocusState != FocusState.Unfocused;

    /// <summary>Whether <paramref name="element"/> is the text box (the container's own focus checks).</summary>
    internal bool IsTextBox(object? element) => ReferenceEquals(element, _box);

    public void Attach(ISkUiTextInputClient client)
    {
        _client = client;
        client.InputAttached(this);
        Configure(client);
        Copy(client);
        UpdateBounds(client);
        SpeakFor(_container.Accessibility?.FocusedPeer());
        _box.Visibility = XamlVisibility.Visible;
        if (!HasFocus)
            _box.Focus(FocusState.Programmatic);
    }

    public void Detach(ISkUiTextInputClient client)
    {
        client.InputAttached(null);
        if (!ReferenceEquals(_client, client))
            return;
        _client = null;
        _composing = false;
        SpeakFor(null);
        // Another field taking focus keeps the box (and the touch keyboard); another drawn node gives focus to the container.
        var next = _container.KeyboardFocus?.Focused;
        if (next is ISkUiTextInputNode { WantsTextInput: true })
            return;
        if (next is not null && HasFocus)
            _container.Focus(FocusState.Programmatic);
        // Not now: the field may be detached during a focus change (the box losing focus), and WinUI moves focus off an element
        // it collapses, which it does not allow then. A box keeping focus gives it to the container (keys go on to the surface).
        _container.DispatcherQueue.TryEnqueue(() =>
        {
            if (_client is not null)
                return;
            if (HasFocus)
                _container.Focus(FocusState.Programmatic);
            _box.Visibility = XamlVisibility.Collapsed;
        });
    }

    /// <summary>
    /// Screen readers hear the drawn field, not the box: WinUI reports focus on the box (UI Automation's focused element, the box's
    /// focus events) as its peer's <c>EventsSource</c>, the field's element. Without it the box, kept out of the control view, took
    /// focus silently: Narrator said nothing on entering a field.
    /// </summary>
    private void SpeakFor(Microsoft.UI.Xaml.Automation.Peers.AutomationPeer? field)
    {
        var peer = field is null
            ? Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(_box)
            : Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(_box);
        if (peer is not null)
            peer.EventsSource = field;
    }

    public void ShowKeyboard(ISkUiTextInputClient client)
    {
        if (ReferenceEquals(_client, client) && !HasFocus)
            _box.Focus(FocusState.Programmatic);
    }

    public void HideKeyboard(ISkUiTextInputClient client)
    {
        // The touch keyboard hides with focus on the container; the field stays focused.
        if (ReferenceEquals(_client, client) && HasFocus)
        {
            _pushing++;
            try
            {
                _container.Focus(FocusState.Programmatic);
            }
            finally
            {
                _pushing--;
            }
        }
    }

    public void StateChanged(ISkUiTextInputClient client, bool textChanged)
    {
        if (ReferenceEquals(_client, client) && !_composing)
            Copy(client);
    }

    public void OptionsChanged(ISkUiTextInputClient client)
    {
        if (!ReferenceEquals(_client, client))
            return;
        var masked = _box.IsPassword;
        Configure(client);
        // Shown or hidden password: the box takes the text or its mask.
        if (_box.IsPassword != masked && !_composing)
            Copy(client);
    }

    public void GeometryChanged(ISkUiTextInputClient client)
    {
        if (ReferenceEquals(_client, client))
            UpdateBounds(client);
    }

    private Microsoft.UI.Xaml.Controls.CommandBarFlyout? _menu;

    /// <summary>
    /// The actions the field can run now (texts from <see cref="SkUiStrings"/>) at <paramref name="anchor"/>, as a native text box's
    /// command bar: cut, copy and paste as icons, select all under "more". From touch it opens above the selection without taking
    /// focus (as a text box's selection flyout), so the touch keyboard stays up; from a right click it opens at the point and
    /// takes focus (keyboard navigation), as its context flyout.
    /// </summary>
    public void ShowEditMenu(ISkUiTextInputClient client, Rect anchor, bool byTouch)
    {
        if (!ReferenceEquals(_client, client))
            return;
        _menu?.Hide();
        var strings = SkUiStrings.Current;
        var menu = new Microsoft.UI.Xaml.Controls.CommandBarFlyout { AllowFocusOnInteraction = !byTouch };
        var keyboardShown = byTouch && InputPane() is { Visible: true };
        Microsoft.UI.Xaml.Controls.AppBarButton? Button(SkUiTextEditAction action, string text, Microsoft.UI.Xaml.Controls.Symbol? symbol)
        {
            // As a text box's bar: only what can run now.
            if (!client.CanPerformEditAction(action))
                return null;
            var button = new Microsoft.UI.Xaml.Controls.AppBarButton { Label = text, AllowFocusOnInteraction = !byTouch };
            if (symbol is { } icon)
            {
                button.Icon = new Microsoft.UI.Xaml.Controls.SymbolIcon(icon);
                Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(button, text);
            }
            button.Click += (_, _) =>
            {
                menu.Hide();
                client.PerformEditAction(action);
                // The touch keyboard hides on a tap outside the text box (a text box's own bar is exempt, ours is not): it comes back,
                // as it stays up over a text box's bar.
                if (keyboardShown && ReferenceEquals(_client, client))
                    _container.DispatcherQueue.TryEnqueue(() =>
                    {
                        if (ReferenceEquals(_client, client) && HasFocus)
                            InputPane()?.TryShow();
                    });
            };
            return button;
        }
        foreach (var (action, text, symbol) in new[]
                 {
                     (SkUiTextEditAction.Cut, strings.CutText, Microsoft.UI.Xaml.Controls.Symbol.Cut),
                     (SkUiTextEditAction.Copy, strings.CopyText, Microsoft.UI.Xaml.Controls.Symbol.Copy),
                     (SkUiTextEditAction.Paste, strings.PasteText, Microsoft.UI.Xaml.Controls.Symbol.Paste)
                 })
            if (Button(action, text, symbol) is { } button)
                menu.PrimaryCommands.Add(button);
        if (Button(SkUiTextEditAction.SelectAll, strings.SelectAllText, null) is { } selectAll)
            menu.SecondaryCommands.Add(selectAll);
        if (menu.PrimaryCommands.Count == 0 && menu.SecondaryCommands.Count == 0)
            return;
        // Set before it opens: a right click's menu takes focus from the box (see OnBoxLosingFocus) and gives it back when it closes.
        _menu = menu;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_menu, menu))
                _menu = null;
            // Dismissed by a click outside (which the menu takes) or hidden by the field, WinUI does not give focus back to the
            // box but to some other control; the box takes it back after that settles, as a native text box keeps focus when its
            // context menu closes. A menu replacing this one keeps it.
            _container.DispatcherQueue.TryEnqueue(() =>
            {
                if (_client is not null && _menu is null && !HasFocus)
                    _box.Focus(FocusState.Programmatic);
            });
        };
        menu.ShowAt(_container, byTouch
            ? new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions
            {
                Position = new Windows.Foundation.Point(anchor.Center.X, anchor.Top),
                Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Top,
                ShowMode = Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowMode.Transient
            }
            : new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions
            {
                Position = new Windows.Foundation.Point(anchor.X, anchor.Bottom),
                ShowMode = Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowMode.Standard
            });
    }

    /// <summary>The touch keyboard of the box's window (desktop apps reach it through the window handle).</summary>
    private Windows.UI.ViewManagement.InputPane? InputPane()
    {
        if (_container.XamlRoot?.ContentIslandEnvironment is not { } environment)
            return null;
        var window = Microsoft.UI.Win32Interop.GetWindowFromWindowId(environment.AppWindowId);
        return window == IntPtr.Zero ? null : Windows.UI.ViewManagement.InputPaneInterop.GetForWindow(window);
    }

    public void HideEditMenu(ISkUiTextInputClient client)
    {
        _menu?.Hide();
        _menu = null;
    }

    private void UpdateBounds(ISkUiTextInputClient client)
    {
        // Over the field's text (container coordinates are surface DIPs): the input method places its candidates there.
        var bounds = client.GetTextBounds();
        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(_box, bounds.X);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(_box, bounds.Y);
        _box.Width = Math.Max(1, bounds.Width);
        _box.Height = Math.Max(1, bounds.Height);
    }

    private void Configure(ISkUiTextInputClient client)
    {
        var options = client.Options;
        _box.IsPassword = options.IsPassword;
        _box.AcceptsReturn = options.IsMultiline;
        _box.TextWrapping = options.IsMultiline ? Microsoft.UI.Xaml.TextWrapping.Wrap : Microsoft.UI.Xaml.TextWrapping.NoWrap;
        _box.IsSpellCheckEnabled = options.IsSpellCheckEnabled && !options.IsPassword;
        _box.IsTextPredictionEnabled = options.IsTextPredictionEnabled && !options.IsPassword;
        _box.IsReadOnly = options.IsReadOnly;
        _box.CharacterCasing = options.TextTransform switch
        {
            TextTransform.Uppercase => Microsoft.UI.Xaml.Controls.CharacterCasing.Upper,
            TextTransform.Lowercase => Microsoft.UI.Xaml.Controls.CharacterCasing.Lower,
            _ => Microsoft.UI.Xaml.Controls.CharacterCasing.Normal
        };
        var scope = options.IsPassword ? InputScopeNameValue.Password
            : options.IsNumeric || options.IsNumber ? InputScopeNameValue.Number
            : options.IsTelephone ? InputScopeNameValue.TelephoneNumber
            : options.IsEmail ? InputScopeNameValue.EmailSmtpAddress
            : options.IsUrl ? InputScopeNameValue.Url
            : options.IsChat ? InputScopeNameValue.Chat
            : options.IsSearch ? InputScopeNameValue.Search
            : InputScopeNameValue.Default;
        var inputScope = new InputScope();
        // As MAUI's entry: a search Return key comes from the Search scope, put before the keyboard's (WinUI uses the first name).
        if (options.ReturnType == ReturnType.Search && !options.IsMultiline && !options.IsPassword && scope != InputScopeNameValue.Search)
            inputScope.Names.Add(new InputScopeName(InputScopeNameValue.Search));
        inputScope.Names.Add(new InputScopeName(scope));
        _box.InputScope = inputScope;
    }

    /// <summary>The field's text and selection into the box (not reported back).</summary>
    private void Copy(ISkUiTextInputClient client)
    {
        var editor = client.Editor;
        _pushing++;
        try
        {
            var text = ToBox(editor);
            if (_box.Text != text)
                _box.Text = text;
            if (_box.SelectionStart != editor.SelectionStart || _box.SelectionLength != editor.SelectionLength)
                _box.Select(editor.SelectionStart, editor.SelectionLength);
        }
        finally
        {
            _pushing--;
        }
    }

    /// <summary>Typed characters or the input method changed the box: the field takes the change as one edit.</summary>
    private void OnBoxTextChanged(object sender, Microsoft.UI.Xaml.Controls.TextChangedEventArgs args)
    {
        if (_pushing > 0 || _client is not { } client)
            return;
        var text = _box.Text ?? string.Empty;
        var old = ToBox(client.Editor);
        // WinUI raises TextChanged after the change, so the field's own changes copied into the box come back here too: they
        // match the field, and must not end its undo step or turn a backward selection around.
        if (text == old && !SelectionDiffers(client))
            return;
        client.BeginInputBatch();
        try
        {
            if (text != old)
            {
                var (start, end, inserted) = _box.IsPassword ? MaskedEdit(client.Editor, old, text) : SkUiTextEditor.Diff(old, text);
                client.ReplaceText(start, end, FromBox(inserted));
            }
            if (SelectionDiffers(client))
                client.SetSelection(_box.SelectionStart, _box.SelectionStart + _box.SelectionLength);
        }
        finally
        {
            client.EndInputBatch();
        }
        // The field changed the edit (a max length, a transform, an input formatter, which may also move the caret): the box follows it.
        if (!_composing && (ToBox(client.Editor) != text || SelectionDiffers(client)))
            Copy(client);
    }

    private void OnBoxSelectionChanged(object sender, RoutedEventArgs args)
    {
        // Raised after the change, as TextChanged: the field's own selection copied into the box comes back here too.
        if (_pushing > 0 || _client is not { } client || _box.Text != ToBox(client.Editor) || !SelectionDiffers(client))
            return;
        client.SetSelection(_box.SelectionStart, _box.SelectionStart + _box.SelectionLength);
    }

    /// <summary>
    /// The field's text as the box holds it, one character for one (the indexes match): WinUI's text box keeps a line break as
    /// <c>\r</c>, so the field's <c>\n</c> copied in comes back as another text, which copied out again would never settle. A
    /// single line shows breaks the app set as spaces. A password is masked: UI Automation reads the box's text (through its
    /// RichEdit, whatever the peer reports), as it reads a <c>PasswordBox</c>'s bullets.
    /// </summary>
    private string ToBox(SkUiTextEditor editor)
    {
        var text = editor.Text;
        if (_box.IsPassword)
            return new string(MaskCharacter, text.Length);
        if (text.AsSpan().IndexOfAny('\r', '\n') < 0)
            return text;
        return editor.IsMultiline ? text.Replace('\n', '\r') : text.Replace('\r', ' ').Replace('\n', ' ');
    }

    /// <summary>
    /// Text typed into the box as the field takes it: a line break as <c>\n</c>, one for <c>\r\n</c> too should a paste or an input
    /// method ever bring one (the box keeps <c>\r</c>).
    /// </summary>
    private static string FromBox(string text) => SkUiTextEditor.NormalizeLineBreaks(text);

    /// <summary>
    /// A masked box's edit, placed by the field's selection and the box's caret: a diff cannot place it, since the mask is one
    /// character repeated. Text typed over the selection ends at the caret; a deletion (Backspace and Delete are the field's own
    /// keys, so only from the input method) ends or starts at the caret. Another shape falls back to the diff.
    /// </summary>
    private (int Start, int End, string Inserted) MaskedEdit(SkUiTextEditor editor, string old, string text)
    {
        var start = editor.SelectionStart;
        var end = start + editor.SelectionLength;
        var caret = _box.SelectionStart;
        if (_box.SelectionLength == 0)
        {
            var typed = text.Length - old.Length + editor.SelectionLength;
            if (typed >= 0 && caret == start + typed)
                return (start, end, text.Substring(start, typed));
            var deleted = old.Length - text.Length;
            if (deleted > 0 && editor.SelectionLength == 0 && (caret + deleted == start || caret == start))
                return (caret, caret + deleted, string.Empty);
        }
        return SkUiTextEditor.Diff(old, text);
    }

    /// <summary>Whether the box's selection is another range than the field's (the box's has no direction).</summary>
    private bool SelectionDiffers(ISkUiTextInputClient client) =>
        _box.SelectionStart != client.Editor.SelectionStart || _box.SelectionLength != client.Editor.SelectionLength;

    private void OnCompositionChanged(Microsoft.UI.Xaml.Controls.TextBox sender, Microsoft.UI.Xaml.Controls.TextCompositionChangedEventArgs args)
    {
        _composing = true;
        if (_pushing == 0 && _client is { } client && args.Length > 0)
            client.SetComposingRegion(args.StartIndex, args.StartIndex + args.Length);
    }

    private void OnCompositionEnded(Microsoft.UI.Xaml.Controls.TextBox sender, Microsoft.UI.Xaml.Controls.TextCompositionEndedEventArgs args)
    {
        _composing = false;
        if (_pushing == 0 && _client is { } client)
        {
            client.FinishComposing();
            Copy(client);
        }
    }

    /// <summary>
    /// Navigation, deletion, Return, Tab, Escape and shortcut keys go to the drawn tree (the field, then the focus manager); typed
    /// characters stay with the box. While the input method composes, every key is its own.
    /// </summary>
    private void OnBoxPreviewKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (_composing || _client is null || _container.KeyboardFocus is not { } focus)
            return;
        var modifiers = SkUiWindowsKeys.Modifiers();
        var key = SkUiWindowsKeys.Map(args.Key);
        var character = '\0';
        if (key == SkUiKey.None && (modifiers & SkUiKeyModifiers.Control) != 0 && args.Key is >= VirtualKey.A and <= VirtualKey.Z)
        {
            key = SkUiKey.Character;
            character = (char)('a' + (args.Key - VirtualKey.A));
        }
        // Space types into the box.
        if (key is SkUiKey.None or SkUiKey.Space)
            return;
        if (focus.KeyDown(key, modifiers, isRepeat: args.KeyStatus.WasKeyDown, character))
        {
            _handledKeys.Add(args.Key);
            args.Handled = true;
        }
        else if (key == SkUiKey.Tab && modifiers == SkUiKeyModifiers.Shift)
        {
            SkipContainerOnce();
        }
    }

    /// <summary>
    /// Shift+Tab leaves the surface. The box is inside the container, a tab stop of its own, so WinUI would stop there first: the field
    /// would still look focused, but typing would be lost, until a second Shift+Tab. WinUI moves focus once this key event has bubbled;
    /// the container is a stop again after that.
    /// </summary>
    private void SkipContainerOnce()
    {
        if (!_container.IsTabStop)
            return;
        _container.IsTabStop = false;
        // Focus may have had nowhere else to go: the field needs the container then, also with accessibility off.
        _container.DispatcherQueue.TryEnqueue(() => _container.IsTabStop = HasFocus || _container.Accessibility is not null);
    }

    private void OnBoxKeyUp(object sender, KeyRoutedEventArgs args)
    {
        if (_handledKeys.Remove(args.Key))
            args.Handled = true;
    }

    /// <summary>
    /// Focus leaving the box for something else than the container or the field's edit menu (a native control): the drawn field
    /// loses focus.
    /// </summary>
    private void OnBoxLosingFocus(UIElement sender, LosingFocusEventArgs args)
    {
        if (_client is not { } client || _menu is not null || ReferenceEquals(args.NewFocusedElement, _container)
            || ReferenceEquals(args.NewFocusedElement, _box))
            return;
        // After the focus change: unfocusing raises the field's Unfocused, whose handlers may move focus, and WinUI fails fast on a
        // focus change inside LosingFocus (0x802B0020). Focus back on the box or the container by then keeps the field focused.
        _container.DispatcherQueue.TryEnqueue(() =>
        {
            if (ReferenceEquals(_client, client) && !HasFocus && _container.FocusState == FocusState.Unfocused)
                _container.KeyboardFocus?.OnNativeFocusChanged(false);
        });
    }

    /// <summary>The text box, whose automation peer is a password's (as a <c>PasswordBox</c>'s) while a password field is attached.</summary>
    private sealed partial class InputBox : Microsoft.UI.Xaml.Controls.TextBox
    {
        /// <summary>Whether the attached field is a password: the box holds its mask (see <see cref="ToBox"/>).</summary>
        public bool IsPassword { get; set; }

        protected override Microsoft.UI.Xaml.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new InputBoxPeer(this);
    }

    /// <summary>A text box's peer (the touch keyboard and the input method rely on it) that tells UI Automation a password is a password.</summary>
    private sealed partial class InputBoxPeer(InputBox owner) : Microsoft.UI.Xaml.Automation.Peers.TextBoxAutomationPeer(owner)
    {
        protected override bool IsPasswordCore() => owner.IsPassword;
    }
}
#endif
