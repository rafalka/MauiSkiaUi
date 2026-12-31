using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The drawn entry (D3): MAUI's <c>Entry</c> API on <see cref="SkUiEntry"/> and <see cref="SkUiCoreEntry"/>, keys, pointer
/// selection, the caret, the clipboard, and the text input proxy contract (attach on focus, no echo of the platform's own
/// edits). In the global collection: the clipboard and the keyboard / pointer mode are process-wide.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class EntryTests
{
    /// <summary>A text input proxy that records what the field asked of it.</summary>
    private sealed class TestProxy(bool receivesCharacters = false) : ISkUiTextInputProxy
    {
        public readonly List<string> Calls = [];
        public ISkUiTextInputClient? Client;

        public bool ReceivesCharacters { get; } = receivesCharacters;

        public void Attach(ISkUiTextInputClient client)
        {
            Client = client;
            client.InputAttached(this);
            Calls.Add("attach");
        }

        public void Detach(ISkUiTextInputClient client)
        {
            client.InputAttached(null);
            Client = null;
            Calls.Add("detach");
        }

        public void ShowKeyboard(ISkUiTextInputClient client) => Calls.Add("show");
        public void HideKeyboard(ISkUiTextInputClient client) => Calls.Add("hide");
        public void StateChanged(ISkUiTextInputClient client, bool textChanged) => Calls.Add(textChanged ? "text" : "selection");
        public void OptionsChanged(ISkUiTextInputClient client) => Calls.Add("options");
        public void GeometryChanged(ISkUiTextInputClient client) => Calls.Add("geometry");
        public void ShowEditMenu(ISkUiTextInputClient client, Rect anchor, bool byTouch) => Calls.Add("menu");
        public void HideEditMenu(ISkUiTextInputClient client) => Calls.Add("hide menu");
        public void ShowMagnifier(ISkUiTextInputClient client, Rect caret) => Calls.Add("magnifier");
        public void HideMagnifier(ISkUiTextInputClient client) => Calls.Add("hide magnifier");
    }

    /// <summary>The default look with Android's insertion handle (the tests' host decides the default).</summary>
    private sealed class HandleLook(bool handle) : DefaultSkUiLook
    {
        public override bool ShowsTextInsertionHandle => handle;
    }

    private static (SkUiVerticalStackLayout Root, SkUiEntry Entry) Field(SkUiEntry? entry = null, TestProxy? proxy = null)
    {
        entry ??= new SkUiEntry();
        entry.FontFamily = SkUiTestHelpers.BundledFontFamily;
        var root = new SkUiVerticalStackLayout { Children = { entry } };
        SkUiTestHelpers.Arrange(root, 300, 200);
        if (proxy is not null)
            root.FocusManager.TextInput = proxy;
        return (root, entry);
    }

    private static void Type(SkUiView root, string text)
    {
        foreach (var character in text)
            root.FocusManager.KeyDown(character == ' ' ? SkUiKey.Space : SkUiKey.Character, character: character);
    }

    private static void Key(SkUiView root, SkUiKey key, SkUiKeyModifiers modifiers = SkUiKeyModifiers.None) => root.FocusManager.KeyDown(key, modifiers);

    [Fact]
    public void TypingSetsTextRaisesTextChangedAndMovesTheCursor()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field();
        var changes = new List<string?>();
        entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);
        Assert.True(entry.Focus());
        Type(root, "hi");
        Assert.Equal("hi", entry.Text);
        Assert.Equal(["h", "hi"], changes);
        Assert.Equal(2, entry.CursorPosition);
        Key(root, SkUiKey.Left, SkUiKeyModifiers.Shift);
        Assert.Equal((1, 1), (entry.CursorPosition, entry.SelectionLength));
        Type(root, "o");
        Assert.Equal("ho", entry.Text);
        Key(root, SkUiKey.Backspace);
        Assert.Equal("h", entry.Text);
    }

    [Fact]
    public void AppTextPutsTheCaretAtTheEndAndCursorPropertiesSelect()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (_, entry) = Field(new SkUiEntry { Text = "hello world" });
        Assert.Equal(11, entry.Model.Editor.Caret);
        entry.CursorPosition = 6;
        entry.SelectionLength = 5;
        Assert.Equal("world", entry.Model.Editor.SelectedText);
        entry.Text = "changed";
        Assert.Equal(7, entry.Model.Editor.Caret);
    }

    [Fact]
    public void ReturnCompletesAndRunsTheReturnCommand()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var order = new List<string>();
        var entry = new SkUiEntry { ReturnCommand = new Command<string>(p => order.Add($"command {p}")), ReturnCommandParameter = "x" };
        entry.Completed += (_, _) => order.Add("completed");
        var (root, _) = Field(entry);
        entry.Focus();
        Key(root, SkUiKey.Enter);
        Assert.Equal(["completed", "command x"], order);
    }

    [Fact]
    public void MaxLengthCutsTypingAndAppText()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { MaxLength = 3 });
        entry.Focus();
        Type(root, "abcd");
        Assert.Equal("abc", entry.Text);
        entry.Text = "123456";
        Assert.Equal("123", entry.Text);
        entry.MaxLength = 2;
        Assert.Equal("12", entry.Text);
    }

    [Fact]
    public void TextTransformAppliesToTheTextAlreadyThere()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var source = new TextSource { Value = "Hello" };
        var entry = new SkUiEntry { BindingContext = source };
        entry.SetBinding(SkUiInputView.TextProperty, nameof(TextSource.Value));
        var (root, _) = Field(entry);
        entry.Focus();
        entry.CursorPosition = 2;
        var changes = new List<string?>();
        entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);
        entry.TextTransform = TextTransform.Uppercase;
        // The field and Text show the transformed text (as MAUI's fields), the binding gets it, the caret stays.
        Assert.Equal("HELLO", entry.Model.Editor.Text);
        Assert.Equal("HELLO", entry.Text);
        Assert.Equal("HELLO", source.Value);
        Assert.Equal(2, entry.CursorPosition);
        Assert.Equal(["HELLO"], changes);
        Type(root, "x");
        Assert.Equal("HEXLLO", entry.Text);
        // Text set by the app is transformed too; its change is raised first, then the shown text's.
        entry.Text = "abc";
        Assert.Equal("ABC", entry.Text);
        Assert.Equal(["HELLO", "HEXLLO", "abc", "ABC"], changes);
        entry.TextTransform = TextTransform.Lowercase;
        Assert.Equal("abc", entry.Text);
        // Default keeps the text as it is.
        entry.TextTransform = TextTransform.Default;
        Assert.Equal("abc", entry.Text);

        var core = new SkUiCoreEntry().SetText("Hello").SetTextTransform(TextTransform.Uppercase);
        Assert.Equal("HELLO", core.Text);
        Assert.Equal("HELLO", core.Model.Editor.Text);
        core.SetText("abc");
        Assert.Equal("ABC", core.Text);
    }

    private sealed class TextSource : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public string? Value
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Value)));
            }
        }
    }

    [Fact]
    public void FocusAttachesTheProxyAndItsEditsAreNotEchoed()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var proxy = new TestProxy(receivesCharacters: true);
        var (root, entry) = Field(proxy: proxy);
        Assert.True(entry.Focus());
        Assert.Same(entry.Model, proxy.Client);
        proxy.Calls.Clear();

        // Characters come through the input method: character keys are ignored.
        Type(root, "x");
        Assert.Null(entry.Text);
        proxy.Client!.InsertText("abc");
        Assert.Equal("abc", entry.Text);
        Assert.DoesNotContain("text", proxy.Calls);

        // Keys and the app edit behind the input method's back: it hears of it.
        Key(root, SkUiKey.Backspace);
        Assert.Equal("ab", entry.Text);
        Assert.Contains("text", proxy.Calls);
        proxy.Calls.Clear();
        entry.Text = "new";
        Assert.Contains("text", proxy.Calls);

        entry.Unfocus();
        Assert.Contains("detach", proxy.Calls);
        Assert.Null(entry.Model.Proxy);
    }

    [Fact]
    public void CompositionFromTheInputMethodIsOneEdit()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var proxy = new TestProxy(receivesCharacters: true);
        var (_, entry) = Field(proxy: proxy);
        entry.Focus();
        var client = proxy.Client!;
        client.BeginInputBatch();
        client.SetComposingText("ni");
        client.EndInputBatch();
        Assert.True(entry.Model.Editor.HasComposition);
        client.SetComposingText("nihao");
        client.InsertText("你好");
        Assert.Equal("你好", entry.Text);
        Assert.False(entry.Model.Editor.HasComposition);
        entry.Model.Editor.Undo();
        Assert.Equal("", entry.Text);
    }

    [Fact]
    public void OptionsFollowTheProperties()
    {
        var entry = new SkUiEntry { Keyboard = Keyboard.Email, ReturnType = ReturnType.Go, IsPassword = true };
        var options = ((ISkUiTextInputClient)entry.Model).Options;
        Assert.Same(Keyboard.Email, options.Keyboard);
        Assert.Equal(ReturnType.Go, options.ReturnType);
        Assert.True(options.IsPassword);
        Assert.False(options.IsTextPredictionEnabled);
        Assert.Equal(SkUiAutofillHints.Password, options.AutofillHint);
    }

    [Fact]
    public void OptionChangesWhileFocusedRestartTheInput()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var proxy = new TestProxy();
        var (_, entry) = Field(proxy: proxy);
        entry.Focus();
        proxy.Calls.Clear();
        entry.Keyboard = Keyboard.Numeric;
        Assert.Contains("options", proxy.Calls);
    }

    [Fact]
    public void TextFieldsTakeFocusWithAccessibilityOffAndWithoutATabStop()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { IsTabStop = false });
        Assert.Empty(root.FocusManager.GetTabOrder());
        SkUiAccessibility.IsEnabled = false;
        try
        {
            Assert.True(entry.Focus());
            Type(root, "ok");
            Assert.Equal("ok", entry.Text);
        }
        finally
        {
            SkUiAccessibility.IsEnabled = true;
        }
    }

    [Fact]
    public void ATapFocusesAndPlacesTheCaret()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = "abcdef" });
        var box = entry.Model.Layout;
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, new Point(5, 5), TimeSpan.Zero));
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, new Point(5, 5), TimeSpan.FromMilliseconds(50)));
        Assert.True(entry.IsFocused);
        var padding = SkUiLook.Current.TextFieldPadding.Left;
        var advance = box.Width / 6;
        var x = padding + advance * 3.2;
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, new Point(x, 20), TimeSpan.FromSeconds(1)));
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Released, new Point(x, 20), TimeSpan.FromSeconds(1.05)));
        Assert.Equal(3, entry.CursorPosition);
    }

    [Fact]
    public void MouseDragsSelectAndDoubleClicksSelectWords()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = "one two three" });
        var padding = SkUiLook.Current.TextFieldPadding.Left;
        entry.Model.Measure(300, 200);
        var advance = entry.Model.Layout.Width / 13;
        Point At(double character) => new(padding + advance * character, 20);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, At(4), TimeSpan.Zero, Device: SkUiPointerDevice.Mouse));
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Moved, At(7), TimeSpan.FromMilliseconds(20), Device: SkUiPointerDevice.Mouse));
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, At(7), TimeSpan.FromMilliseconds(40), Device: SkUiPointerDevice.Mouse));
        Assert.True(entry.IsFocused);
        Assert.Equal("two", entry.Model.Editor.SelectedText);

        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, At(9.5), TimeSpan.FromSeconds(2), Device: SkUiPointerDevice.Mouse));
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Released, At(9.5), TimeSpan.FromSeconds(2.05), Device: SkUiPointerDevice.Mouse));
        root.Touch(new SkUiTouchEvent(3, SkUiTouchAction.Pressed, At(9.5), TimeSpan.FromSeconds(2.1), Device: SkUiPointerDevice.Mouse));
        root.Touch(new SkUiTouchEvent(3, SkUiTouchAction.Released, At(9.5), TimeSpan.FromSeconds(2.15), Device: SkUiPointerDevice.Mouse));
        Assert.Equal("three", entry.Model.Editor.SelectedText);
    }

    [Fact]
    public void ClipboardShortcutsCutCopyPasteAndUndo()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var ui = TestUiContext.Install();
        string? clipboard = null;
        var (setText, getText, hasText) = (SkUiTextClipboard.SetText, SkUiTextClipboard.GetText, SkUiTextClipboard.HasText);
        SkUiTextClipboard.SetText = text => { clipboard = text; return Task.CompletedTask; };
        SkUiTextClipboard.GetText = () => Task.FromResult(clipboard);
        SkUiTextClipboard.HasText = () => clipboard is not null;
        try
        {
            var (root, entry) = Field(new SkUiEntry { Text = "copy me" });
            entry.Focus();
            root.FocusManager.KeyDown(SkUiKey.Character, SkUiKeyModifiers.Control, character: 'a');
            Assert.Equal("copy me", entry.Model.Editor.SelectedText);
            root.FocusManager.KeyDown(SkUiKey.Character, SkUiKeyModifiers.Control, character: 'x');
            ui.RunPending();
            Assert.Equal("copy me", clipboard);
            Assert.Equal("", entry.Text);
            root.FocusManager.KeyDown(SkUiKey.Character, SkUiKeyModifiers.Control, character: 'v');
            root.FocusManager.KeyDown(SkUiKey.Character, SkUiKeyModifiers.Control, character: 'v');
            ui.RunPending();
            Assert.Equal("copy mecopy me", entry.Text);
            root.FocusManager.KeyDown(SkUiKey.Character, SkUiKeyModifiers.Control, character: 'z');
            Assert.Equal("copy me", entry.Text);
        }
        finally
        {
            (SkUiTextClipboard.SetText, SkUiTextClipboard.GetText, SkUiTextClipboard.HasText) = (setText, getText, hasText);
        }
    }

    [Fact]
    public void PasswordsShowBulletsAndCannotBeCopied()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (_, entry) = Field(new SkUiEntry { Text = "pa👍s", IsPassword = true });
        entry.Focus();
        entry.Model.Measure(300, 200);
        Assert.Equal("••••", entry.Model.Layout.Text);
        entry.Model.Editor.SelectAll();
        Assert.False(entry.Model.CanPerformEditAction(SkUiTextEditAction.Copy));
        var info = new SkUiSemanticsInfo();
        ((ISkUiAccessibleNode)entry).GetSemantics(info);
        Assert.Equal(SkUiSemanticsRole.TextField, info.Role);
        Assert.Equal("••••", info.Value);
    }

    [Fact]
    public void TheCaretIsAComposedDrawableThatBlinksWithoutRecording()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var entry = new SkUiEntry { Text = "abc", FontFamily = SkUiTestHelpers.BundledFontFamily };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = entry }, 300, 60);
        surface.Frame();
        Assert.Null(entry.RenderState.Committed.Drawable);
        entry.Focus();
        surface.Frame();
        var caret = Assert.IsType<SkUiCaretDrawable>(entry.RenderState.Committed.Drawable);
        Assert.True(caret.Rect.Height > 10);
        var recorded = surface.RecordedPictures;
        TestDispatcherProvider.RunDelayed();
        surface.Frame();
        Assert.False(entry.Model.IsCaretShown);
        Assert.Null(entry.RenderState.Committed.Drawable);
        Assert.Equal(recorded, surface.RecordedPictures);
        TestDispatcherProvider.RunDelayed();
        surface.Frame();
        Assert.NotNull(entry.RenderState.Committed.Drawable);
        entry.Unfocus();
        surface.Frame();
        Assert.Null(entry.RenderState.Committed.Drawable);
    }

    [Fact]
    public void LongTextScrollsToKeepTheCaretInView()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var entry = new SkUiEntry { Text = new string('w', 80), FontFamily = SkUiTestHelpers.BundledFontFamily, WidthRequest = 120 };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = entry }, 300, 60);
        entry.Focus();
        surface.Frame();
        var caret = Assert.IsType<SkUiCaretDrawable>(entry.RenderState.Committed.Drawable);
        Assert.InRange(caret.Rect.Right, 0, entry.Width);
        entry.Model.Editor.Select(0, 0);
        surface.Frame();
        caret = Assert.IsType<SkUiCaretDrawable>(entry.RenderState.Committed.Drawable);
        Assert.InRange(caret.Rect.Left, 0, SkUiLook.Current.TextFieldPadding.Left + 2);
    }

    [Fact]
    public void MeasuresItsTextWithTheLooksMinimumHeight()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var entry = new SkUiEntry { FontFamily = SkUiTestHelpers.BundledFontFamily };
        var empty = ((IView)entry).Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.Equal(SkUiLook.Current.DefaultTextFieldMinimumHeight, empty.Height);
        entry.Text = "some longer text";
        var filled = ((IView)entry).Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.True(filled.Width > empty.Width + 50);
        entry.Placeholder = "a placeholder that is longer still";
        entry.Text = null;
        Assert.True(((IView)entry).Measure(double.PositiveInfinity, double.PositiveInfinity).Width > filled.Width);
    }

    [Fact]
    public void DrawsTheTextTheSelectionAndThePlaceholder()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var entry = new SkUiEntry { Placeholder = "Name", PlaceholderColor = Colors.Red, FontFamily = SkUiTestHelpers.BundledFontFamily };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = entry, Background = Colors.White }, 300, 60);
        var bitmap = surface.Frame();
        Assert.True(Count(bitmap, c => c.Red > 200 && c.Green < 80) > 10, "placeholder in red");
        entry.Text = "Text";
        entry.TextColor = Colors.Blue;
        bitmap = surface.Frame();
        Assert.Equal(0, Count(bitmap, c => c.Red > 200 && c.Green < 80));
        Assert.True(Count(bitmap, c => c.Blue > 200 && c.Red < 80) > 10, "text in blue");
        entry.SelectionColor = Colors.Lime;
        entry.Focus();
        entry.Model.Editor.SelectAll();
        bitmap = surface.Frame();
        Assert.True(Count(bitmap, c => c.Green > 200 && c.Red < 80 && c.Blue < 80) > 50, "selection in lime");
    }

    private static int Count(SKBitmap bitmap, Func<SKColor, bool> match)
    {
        var count = 0;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                if (match(bitmap.GetPixel(x, y)))
                    count++;
        return count;
    }

    [Fact]
    public void CoreEntryEditsLikeTheSkUiEntry()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var core = new SkUiCoreEntry().SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetPlaceholder("Core");
        var root = new SkUiVerticalStackLayout { Children = { new SkUiCoreHost().SetContent(core) } };
        SkUiTestHelpers.Arrange(root, 300, 200);
        var changes = 0;
        core.TextChanged += (_, _) => changes++;
        Assert.True(core.Focus());
        Type(root, "core text");
        Assert.Equal("core text", core.Text);
        Assert.Equal(9, core.CursorPosition);
        Assert.Equal(9, changes);
        Key(root, SkUiKey.Left, SkUiKeyModifiers.Control | SkUiKeyModifiers.Shift);
        Assert.Equal((5, 4), (core.CursorPosition, core.SelectionLength));
        core.SetText("set");
        Assert.Equal(3, core.Model.Editor.Caret);
    }

    [Fact]
    public void ReadOnlyEntriesSelectButDoNotEdit()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = "fixed", IsReadOnly = true });
        Assert.True(entry.Focus());
        Type(root, "x");
        Key(root, SkUiKey.Backspace);
        Assert.Equal("fixed", entry.Text);
        Key(root, SkUiKey.Home, SkUiKeyModifiers.Shift);
        Assert.Equal(5, entry.SelectionLength);
    }

    [Fact]
    public void TheClearButtonClearsAndKeepsFocus()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = "clear me", ClearButtonVisibility = ClearButtonVisibility.WhileEditing });
        entry.Focus();
        Assert.True(entry.Model.ClearButtonShown);
        var x = entry.Width - SkUiLook.Current.TextFieldPadding.Right - SkUiLook.Current.TextFieldClearButtonWidth / 2;
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, new Point(x, entry.Height / 2), TimeSpan.Zero));
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, new Point(x, entry.Height / 2), TimeSpan.FromMilliseconds(40)));
        Assert.Equal("", entry.Text);
        Assert.True(entry.IsFocused);
        Assert.False(entry.Model.ClearButtonShown);
    }

    [Fact]
    public void ReturnTypeNextMovesFocusToTheNextField()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var first = new SkUiEntry { ReturnType = ReturnType.Next };
        var second = new SkUiEntry();
        var root = new SkUiVerticalStackLayout { Children = { first, second } };
        SkUiTestHelpers.Arrange(root, 300, 200);
        first.Focus();
        Key(root, SkUiKey.Enter);
        Assert.True(second.IsFocused);
    }

    [Fact]
    public void AFocusedFieldIsKeptAboveTheKeyboardInItsScroller()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var column = new SkUiVerticalStackLayout();
        for (var index = 0; index < 8; index++)
            column.Children.Add(new SkUiBox { HeightRequest = 60 });
        var field = new SkUiEntry { FontFamily = SkUiTestHelpers.BundledFontFamily };
        column.Children.Add(field);
        var scroller = new SkUiScrollView { Content = column };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = scroller }, 300, 600);
        var root = surface.Root;
        surface.Frame();
        Assert.True(field.Focus());
        // The keyboard covers the surface's bottom half: the field (at y 480) scrolls above it.
        root.FocusManager.SetKeyboardTop(300);
        for (var time = 0; time <= 1000; time += 50)
            surface.Frame(time);
        Assert.Equal(300, scroller.KeyboardInset, 1);
        var bounds = SkUiDiagnostics.GetRootBounds(field)!.Value;
        Assert.True(bounds.Bottom <= 300.5, $"field bottom {bounds.Bottom}");
        // The keyboard goes: the scroller gives the room back.
        root.FocusManager.SetKeyboardTop(double.PositiveInfinity);
        Assert.Equal(0, scroller.KeyboardInset);
    }

    [Fact]
    public void AScrollerGivesItsKeyboardRoomBackWhenTheSurfaceShrinksToEndAtTheKeyboard()
    {
        // Issue #120: the app shrinks its page to end at the keyboard's top after the keyboard reported its frame.
        using var _ = SkUiTestHelpers.UseBundledFont();
        var column = new SkUiVerticalStackLayout();
        for (var index = 0; index < 10; index++)
            column.Children.Add(new SkUiBox { HeightRequest = 60 });
        var field = new SkUiEntry { FontFamily = SkUiTestHelpers.BundledFontFamily };
        column.Children.Add(field);
        var scroller = new SkUiScrollView { Content = column };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = scroller }, 300, 612);
        var root = surface.Root;
        surface.Frame();
        Assert.True(field.Focus());
        root.FocusManager.SetKeyboardTop(411);
        for (var time = 0; time <= 1000; time += 50)
            surface.Frame(time);
        Assert.Equal(201, scroller.KeyboardInset, 1);
        // The surface now ends at the keyboard's top, and the keyboard top it reported is not reported again.
        SkUiTestHelpers.Arrange(root, 300, 411);
        for (var time = 1000; time <= 2000; time += 50)
            surface.Frame(time);
        Assert.Equal(0, scroller.KeyboardInset);
        // The offset stays within the content's own range, and the field is still shown.
        Assert.InRange(scroller.ScrollY, 0, column.Height - scroller.Height + 0.5);
        Assert.True(column.Height - scroller.Height > 1, "the content still scrolls");
        var bounds = SkUiDiagnostics.GetRootBounds(field)!.Value;
        Assert.True(bounds.Bottom <= 411.5, $"field bottom {bounds.Bottom}");
    }

    [Fact]
    public void ASurfaceThatShrinksUnderTheKeyboardRevealsTheFieldOnce()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var column = new SkUiVerticalStackLayout();
        for (var index = 0; index < 10; index++)
            column.Children.Add(new SkUiBox { HeightRequest = 60 });
        var field = new SkUiEntry { FontFamily = SkUiTestHelpers.BundledFontFamily };
        column.Children.Add(field);
        var scroller = new SkUiScrollView { Content = column };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = scroller }, 300, 612);
        var root = surface.Root;
        surface.Frame();
        Assert.True(field.Focus());
        root.FocusManager.SetKeyboardTop(300);
        for (var time = 0; time <= 1000; time += 50)
            surface.Frame(time);
        var reveals = root.FocusManager.RevealCount;
        // The platform places the keyboard again for the new frame, which reveals: the resized root does not reveal again.
        SkUiView.PlatformArrangedOverride = arranged => arranged.FocusManager.SetKeyboardTop(280);
        try
        {
            SkUiTestHelpers.Arrange(root, 300, 500);
        }
        finally
        {
            SkUiView.PlatformArrangedOverride = null;
        }
        Assert.Equal(reveals + 1, root.FocusManager.RevealCount);
        Assert.Equal(220, scroller.KeyboardInset, 1);
        // Resized with the keyboard where it was: the root reveals, once.
        SkUiTestHelpers.Arrange(root, 300, 450);
        Assert.Equal(reveals + 2, root.FocusManager.RevealCount);
        Assert.Equal(170, scroller.KeyboardInset, 1);
        // The same size again: nothing to measure again.
        SkUiTestHelpers.Arrange(root, 300, 450);
        Assert.Equal(reveals + 2, root.FocusManager.RevealCount);
    }

    [Fact]
    public void AScrollerGivesItsKeyboardRoomBackWhenTheKeyboardNoLongerCoversTheResizedSurface()
    {
        // As on iOS: the surface ends at the keyboard's top, and the keyboard placed again for it covers nothing.
        using var _ = SkUiTestHelpers.UseBundledFont();
        var column = new SkUiVerticalStackLayout();
        for (var index = 0; index < 10; index++)
            column.Children.Add(new SkUiBox { HeightRequest = 60 });
        var field = new SkUiEntry { FontFamily = SkUiTestHelpers.BundledFontFamily };
        column.Children.Add(field);
        var scroller = new SkUiScrollView { Content = column };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = scroller }, 300, 612);
        var root = surface.Root;
        surface.Frame();
        Assert.True(field.Focus());
        root.FocusManager.SetKeyboardTop(411);
        for (var time = 0; time <= 1000; time += 50)
            surface.Frame(time);
        SkUiTestHelpers.Arrange(root, 300, 411);
        root.FocusManager.SetKeyboardTop(SkUiFocusManager.KeyboardTopInSurface(411, 336, 411));
        for (var time = 1000; time <= 2000; time += 50)
            surface.Frame(time);
        Assert.Equal(0, scroller.KeyboardInset);
        Assert.InRange(scroller.ScrollY, 0, column.Height - scroller.Height + 0.5);
    }

    [Theory]
    [InlineData(300, 336, 612, 300)]
    // The surface ends at the keyboard's top, also off by a conversion's rounding.
    [InlineData(411, 336, 411, double.PositiveInfinity)]
    [InlineData(410.9999, 336, 411, double.PositiveInfinity)]
    // Below the surface (hidden, a hardware keyboard's bar), or no height.
    [InlineData(700, 44, 612, double.PositiveInfinity)]
    [InlineData(300, 0, 612, double.PositiveInfinity)]
    public void TheKeyboardTopInASurfaceCoversOnlyAboveItsBottom(double top, double height, double surfaceHeight, double expected) =>
        Assert.Equal(expected, SkUiFocusManager.KeyboardTopInSurface(top, height, surfaceHeight));

    [Fact]
    public void ACoreFieldIsKeptAboveTheKeyboardInItsCoreScroller()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var stack = new SkUiCoreVerticalStackLayout();
        for (var index = 0; index < 8; index++)
            stack.Add(new SkUiCoreBox().SetHeight(60));
        var field = new SkUiCoreEntry().SetFontFamily(SkUiTestHelpers.BundledFontFamily);
        stack.Add(field);
        var scroller = new SkUiCoreScrollView();
        scroller.SetContent(stack);
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = new SkUiCoreHost().SetContent(scroller) }, 300, 600);
        var root = surface.Root;
        surface.Frame();
        Assert.True(field.Focus());
        // No SkUi scroller: the Core one makes room and scrolls the field (at y 480) above the keyboard.
        root.FocusManager.SetKeyboardTop(300);
        for (var time = 0; time <= 1000; time += 50)
            surface.Frame(time);
        Assert.Equal(300, scroller.KeyboardInset, 1);
        var bounds = SkUiDiagnostics.GetRootBounds(field)!.Value;
        Assert.True(bounds.Bottom <= 300.5, $"field bottom {bounds.Bottom}");
        root.FocusManager.SetKeyboardTop(double.PositiveInfinity);
        Assert.Equal(0, scroller.KeyboardInset);
    }

    [Fact]
    public void AFieldInAShortScrollerUnderTheKeyboardIsShownByTheScrollerAroundIt()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var field = new SkUiEntry { FontFamily = SkUiTestHelpers.BundledFontFamily };
        var inner = new SkUiScrollView { HeightRequest = 150, Content = new SkUiVerticalStackLayout { Children = { new SkUiBox { HeightRequest = 100 }, field } } };
        var column = new SkUiVerticalStackLayout();
        for (var index = 0; index < 7; index++)
            column.Children.Add(new SkUiBox { HeightRequest = 60 });
        column.Children.Add(inner);
        var outer = new SkUiScrollView { Content = column };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = outer }, 300, 600);
        var root = surface.Root;
        surface.Frame();
        Assert.True(field.Focus());
        // The outer scroller moves in a continuation of the inner one's scroll: on the test thread between frames, as in the
        // app. On a pool thread it can start too late for the frames below.
        using var ui = TestUiContext.Install();
        // The keyboard covers the whole inner scroller (y 420 to 570): only the outer one can bring the field above it.
        root.FocusManager.SetKeyboardTop(300);
        for (var time = 0; time <= 2000; time += 50)
        {
            surface.Frame(time);
            ui.RunPending();
        }
        Assert.Equal(150, inner.KeyboardInset, 1);
        Assert.Equal(300, outer.KeyboardInset, 1);
        var bounds = SkUiDiagnostics.GetRootBounds(field)!.Value;
        Assert.True(bounds.Bottom <= 300.5, $"field bottom {bounds.Bottom}");
        root.FocusManager.SetKeyboardTop(double.PositiveInfinity);
        Assert.Equal(0, inner.KeyboardInset);
        Assert.Equal(0, outer.KeyboardInset);
    }

    [Fact]
    public void TheInputMethodFollowsAScrolledField()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var proxy = new TestProxy();
        var column = new SkUiVerticalStackLayout { Children = { new SkUiEntry { FontFamily = SkUiTestHelpers.BundledFontFamily }, new SkUiBox { HeightRequest = 2000 } } };
        var scroller = new SkUiScrollView { Content = column };
        using var surface = new SkUiTestSurface(new SkUiContentView { Content = scroller }, 300, 400);
        surface.Root.FocusManager.TextInput = proxy;
        var entry = (SkUiEntry)column.Children[0];
        entry.Focus();
        surface.Frame();
        proxy.Calls.Clear();
        surface.Frame();
        Assert.DoesNotContain("geometry", proxy.Calls);
        scroller.ScrollToAsync(0, 50, animated: false);
        surface.Frame();
        Assert.Contains("geometry", proxy.Calls);
    }

    [Fact]
    public void ScreenReadersReadSelectAndSetTheText()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = "hello", Placeholder = "Name" });
        entry.Focus();
        entry.CursorPosition = 1;
        entry.SelectionLength = 3;
        var owner = new SkUiSemanticsOwner(root);
        var node = owner.Tree.Flatten().Single(n => n.Role == SkUiSemanticsRole.TextField);
        Assert.Equal("Name", node.Label);
        Assert.Equal("hello", node.Value);
        Assert.Equal(new SkUiSemanticsTextField(1, 4, false, false, false), node.TextField);
        Assert.True(owner.SetText(node.Id, "world"));
        Assert.Equal("world", entry.Text);
        Assert.True(owner.SetSelection(node.Id, 0, 2));
        Assert.Equal((0, 2), (entry.CursorPosition, entry.SelectionLength));
        entry.IsReadOnly = true;
        owner.Invalidate();
        node = owner.Tree.Flatten().Single(n => n.Role == SkUiSemanticsRole.TextField);
        Assert.False(owner.SetText(node.Id, "nope"));
        Assert.Equal("world", entry.Text);
    }

    [Fact]
    public void TouchSelectionShowsHandlesAndTheEditMenu()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var proxy = new TestProxy(receivesCharacters: true);
        var (root, entry) = Field(new SkUiEntry { Text = "one two three" }, proxy);
        entry.Model.Measure(300, 200);
        var padding = SkUiLook.Current.TextFieldPadding.Left;
        var advance = entry.Model.Layout.Width / 13;
        Point At(double character) => new(padding + advance * character, entry.Height / 2);
        // A long press selects the word and, when the finger lifts, the menu opens at it.
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, At(5), TimeSpan.Zero));
        TestDispatcherProvider.RunDelayed();
        Assert.Equal("two", entry.Model.Editor.SelectedText);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, At(5), TimeSpan.FromSeconds(1)));
        Assert.True(entry.Model.IsEditMenuShown);
        Assert.Contains("menu", proxy.Calls);
        // The end handle drags the selection's end; the menu hides while dragging and comes back after.
        var end = At(7);
        Assert.Equal(1, entry.Model.HandleAt(end));
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, end, TimeSpan.FromSeconds(2)));
        Assert.False(entry.Model.IsEditMenuShown);
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Moved, At(10.6), TimeSpan.FromSeconds(2.1)));
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Released, At(10.6), TimeSpan.FromSeconds(2.2)));
        Assert.Equal("two thr", entry.Model.Editor.SelectedText);
        Assert.True(entry.Model.IsEditMenuShown);
        // Typing ends the touch selection: no handles, no menu.
        proxy.Client!.InsertText("x");
        Assert.False(entry.Model.IsEditMenuShown);
        Assert.Equal(0, entry.Model.HandleAt(At(5)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhereTheCaretFollowsAHeldFingerPressAndHoldPlacesAndMovesIt(bool focusedBefore)
    {
        // As a native field on iOS (1.22 device pass); elsewhere it selects the word (TouchSelectionShowsHandlesAndTheEditMenu).
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var proxy = new TestProxy(receivesCharacters: true);
        var (root, entry) = Field(new SkUiEntry { Text = "one two three" }, proxy);
        var model = entry.Model;
        model.LongPressMovesCaret = true;
        model.Measure(300, 200);
        var padding = SkUiLook.Current.TextFieldPadding.Left;
        var advance = model.Layout.Width / 13;
        Point At(double character) => new(padding + advance * character, entry.Height / 2);
        if (focusedBefore)
            entry.Focus();
        proxy.Calls.Clear();

        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, At(5.1), TimeSpan.Zero));
        TestDispatcherProvider.RunDelayed();
        Assert.True(entry.IsFocused);
        Assert.Equal((5, 5), (model.Editor.SelectionStart, model.Editor.SelectionEnd));
        Assert.Contains("magnifier", proxy.Calls);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Moved, At(9.1), TimeSpan.FromSeconds(1)));
        Assert.Equal((9, 9), (model.Editor.SelectionStart, model.Editor.SelectionEnd));
        Assert.DoesNotContain("menu", proxy.Calls);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, At(9.1), TimeSpan.FromSeconds(1.1)));
        Assert.Contains("hide magnifier", proxy.Calls);
        Assert.True(model.IsEditMenuShown);
        Assert.False(model.Editor.HasSelection);

        // Cancelled by the system: the caret stays, no menu.
        proxy.Calls.Clear();
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, At(2.1), TimeSpan.FromSeconds(3)));
        TestDispatcherProvider.RunDelayed();
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Cancelled, At(2.1), TimeSpan.FromSeconds(4)));
        Assert.Equal((2, 2), (model.Editor.SelectionStart, model.Editor.SelectionEnd));
        Assert.Contains("hide magnifier", proxy.Calls);
        Assert.DoesNotContain("menu", proxy.Calls);

        // Nothing to place in a read-only field: the word, as before.
        entry.IsReadOnly = true;
        root.Touch(new SkUiTouchEvent(3, SkUiTouchAction.Pressed, At(5.1), TimeSpan.FromSeconds(6)));
        TestDispatcherProvider.RunDelayed();
        root.Touch(new SkUiTouchEvent(3, SkUiTouchAction.Released, At(5.1), TimeSpan.FromSeconds(7)));
        Assert.Equal("two", model.Editor.SelectedText);
    }

    [Theory]
    [InlineData(8.6, "three")] // after the selected word, by its end handle
    [InlineData(2.4, "one")] // before it, by its start handle
    public void ADoubleTapOnAWordBesideASelectionHandleSelectsThatWord(double character, string expected)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var proxy = new TestProxy(receivesCharacters: true);
        var (root, entry) = Field(new SkUiEntry { Text = "one two three" }, proxy);
        entry.Model.Measure(300, 200);
        var padding = SkUiLook.Current.TextFieldPadding.Left;
        var advance = entry.Model.Layout.Width / 13;
        Point At(double at) => new(padding + advance * at, entry.Height / 2);
        void Tap(int id, double from, double to)
        {
            root.Touch(new SkUiTouchEvent(id, SkUiTouchAction.Pressed, At(character), TimeSpan.FromSeconds(from)));
            root.Touch(new SkUiTouchEvent(id, SkUiTouchAction.Released, At(character), TimeSpan.FromSeconds(to)));
        }
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, At(5), TimeSpan.Zero));
        TestDispatcherProvider.RunDelayed();
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, At(5), TimeSpan.FromSeconds(1)));
        Assert.Equal("two", entry.Model.Editor.SelectedText);
        Assert.NotEqual(0, entry.Model.HandleAt(At(character)));
        // One tap by the handle is the handle's: the selection stays, and its menu comes back.
        Tap(2, 5, 5.05);
        Assert.Equal("two", entry.Model.Editor.SelectedText);
        Assert.True(entry.Model.IsEditMenuShown);
        // A finger resting on the handle is no first tap of a double tap.
        Tap(3, 10, 11);
        Tap(4, 11.1, 11.15);
        Assert.Equal("two", entry.Model.Editor.SelectedText);
        // The second of two quick taps selects the word under it, with the menu at it.
        Tap(5, 20, 20.05);
        Tap(6, 20.15, 20.2);
        Assert.Equal(expected, entry.Model.Editor.SelectedText);
        Assert.True(entry.Model.IsEditMenuShown);
    }

    [Fact]
    public void FocusMovingOnHidesThePlatformsEditMenu()
    {
        // The focus manager detaches the field before the field hears it lost focus: the menu must still go (on Android it is an
        // action mode that holds the field, and with it the page).
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var proxy = new TestProxy(receivesCharacters: true);
        var entry = new SkUiEntry { Text = "one two three", FontFamily = SkUiTestHelpers.BundledFontFamily };
        var other = new SkUiEntry { FontFamily = SkUiTestHelpers.BundledFontFamily };
        var root = new SkUiVerticalStackLayout { Children = { entry, other } };
        SkUiTestHelpers.Arrange(root, 300, 200);
        root.FocusManager.TextInput = proxy;
        entry.Model.Measure(300, 200);
        var at = new Point(SkUiLook.Current.TextFieldPadding.Left + entry.Model.Layout.Width / 13 * 5, entry.Height / 2);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, at, TimeSpan.Zero));
        TestDispatcherProvider.RunDelayed();
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(1)));
        Assert.True(entry.Model.IsEditMenuShown);
        proxy.Calls.Clear();

        Assert.True(other.Focus());

        Assert.False(entry.Model.IsEditMenuShown);
        Assert.Equal(["hide menu", "detach", "attach"], proxy.Calls.Where(call => call is "hide menu" or "detach" or "attach"));
        Assert.Same(other.Model, proxy.Client);
    }

    [Fact]
    public void AFingersDoubleTapSelectsTheWord()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var proxy = new TestProxy(receivesCharacters: true);
        var (root, entry) = Field(new SkUiEntry { Text = "one two three" }, proxy);
        entry.Model.Measure(300, 200);
        var padding = SkUiLook.Current.TextFieldPadding.Left;
        var advance = entry.Model.Layout.Width / 13;
        var at = new Point(padding + advance * 5, entry.Height / 2);
        void Tap(int id, double pressMs, double releaseMs, Point point)
        {
            root.Touch(new SkUiTouchEvent(id, SkUiTouchAction.Pressed, point, TimeSpan.FromMilliseconds(pressMs)));
            root.Touch(new SkUiTouchEvent(id, SkUiTouchAction.Released, point, TimeSpan.FromMilliseconds(releaseMs)));
        }
        // Each tap held 120 ms with 150 ms between them: 270 ms from press to press would also pass, 390 ms (a slower finger) must too.
        Tap(1, 0, 120, at);
        Tap(2, 390, 510, new Point(at.X + 3, at.Y + 2));
        Assert.Equal("two", entry.Model.Editor.SelectedText);
        Assert.True(entry.Model.IsEditMenuShown);
        // Too long after the release: single taps (the caret), away from the selection's handles.
        var far = new Point(padding + advance * 12, at.Y);
        Tap(3, 2000, 2100, far);
        Tap(4, 2500, 2600, far);
        Assert.False(entry.Model.Editor.HasSelection);
    }

    [Fact]
    public void WhereAPressFocusesTheFieldFocusesOnTheTapWithoutTheEditMenu()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var proxy = new TestProxy(receivesCharacters: true);
        var (root, entry) = Field(new SkUiEntry(), proxy);
        // Windows: a press focuses the control it hits, but a text field focuses itself, so the first tap on an empty field is
        // not taken for a tap on the caret of a focused one (which opens the edit menu).
        root.FocusManager.PointerPressFocuses = true;
        var at = new Point(20, entry.Height / 2);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, at, TimeSpan.Zero));
        Assert.False(entry.IsFocused);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, at, TimeSpan.FromMilliseconds(100)));
        Assert.True(entry.IsFocused);
        Assert.False(entry.Model.IsEditMenuShown);
        // A later tap on the caret of the focused field opens it.
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, at, TimeSpan.FromSeconds(2)));
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Released, at, TimeSpan.FromSeconds(2.1)));
        Assert.True(entry.Model.IsEditMenuShown);
    }

    [Fact]
    public void ATapShowsTheInsertionHandleBelowTheFieldAndDraggingItMovesTheCaret()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var previous = SkUiLook.Current;
        SkUiLook.Current = new HandleLook(handle: true);
        try
        {
            var proxy = new TestProxy(receivesCharacters: true);
            var (root, entry) = Field(new SkUiEntry { Text = "one two three" }, proxy);
            entry.Model.Measure(300, 200);
            var padding = SkUiLook.Current.TextFieldPadding.Left;
            var advance = entry.Model.Layout.Width / 13;
            Point At(double character) => new(padding + advance * character, entry.Height / 2);
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, At(2), TimeSpan.Zero));
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, At(2), TimeSpan.FromMilliseconds(50)));
            Assert.Equal(2, entry.CursorPosition);
            // The handle hangs below the field: the node draws past its bounds, unclipped.
            var props = SkUiRenderProps.Default;
            ((ISkUiRenderable)entry).GetRenderProps(ref props);
            Assert.False(props.ClipToBounds);
            Assert.True(props.Overflow.Bottom > 0);
            // A press on the handle, outside the field's rectangle, reaches the field; dragging it moves the caret with the magnifier.
            var handle = new Point(At(2).X, entry.Height + 6);
            Assert.Equal(SkUiTextFieldModel.CaretHandle, entry.Model.HandleAt(handle));
            proxy.Calls.Clear();
            root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, handle, TimeSpan.FromSeconds(1)));
            root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Moved, new Point(At(9).X, handle.Y), TimeSpan.FromSeconds(1.1)));
            Assert.Equal(9, entry.CursorPosition);
            Assert.Contains("magnifier", proxy.Calls);
            root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Released, new Point(At(9).X, handle.Y), TimeSpan.FromSeconds(1.2)));
            Assert.Equal("hide magnifier", proxy.Calls[^1]);
            Assert.Equal(SkUiTextFieldModel.CaretHandle, entry.Model.HandleAt(new Point(At(9).X, entry.Height + 6)));
            // It goes after its timeout, and when typing.
            TestDispatcherProvider.RunDelayed();
            Assert.Equal(0, entry.Model.HandleAt(new Point(At(9).X, entry.Height + 6)));
            props = SkUiRenderProps.Default;
            ((ISkUiRenderable)entry).GetRenderProps(ref props);
            Assert.True(props.ClipToBounds);
            root.Touch(new SkUiTouchEvent(3, SkUiTouchAction.Pressed, At(4), TimeSpan.FromSeconds(5)));
            root.Touch(new SkUiTouchEvent(3, SkUiTouchAction.Released, At(4), TimeSpan.FromSeconds(5.05)));
            Assert.NotEqual(0, entry.Model.HandleAt(new Point(At(4).X, entry.Height + 6)));
            proxy.Client!.InsertText("x");
            Assert.Equal(0, entry.Model.HandleAt(new Point(At(5).X, entry.Height + 6)));
        }
        finally
        {
            SkUiLook.Current = previous;
        }
    }

    [Fact]
    public void AHandleHiddenByAnAncestorsClipIsNotGrabbedThere()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var previous = SkUiLook.Current;
        SkUiLook.Current = new HandleLook(handle: true);
        try
        {
            var proxy = new TestProxy(receivesCharacters: true);
            var entry = new SkUiEntry { Text = "one two three", FontFamily = SkUiTestHelpers.BundledFontFamily };
            // The field fills a box that clips to its bounds (as a scroller's viewport): the handle under the caret hangs out of it.
            var box = new SkUiContentView { Content = entry, ClipToBounds = true, VerticalOptions = LayoutOptions.Start };
            var below = new SkUiButton { Text = "Below" };
            var tapped = 0;
            below.Clicked += (_, _) => tapped++;
            var root = new SkUiVerticalStackLayout { Children = { box, below } };
            SkUiTestHelpers.Arrange(root, 300, 300);
            root.FocusManager.TextInput = proxy;
            var padding = SkUiLook.Current.TextFieldPadding.Left;
            var advance = entry.Model.Layout.Width / 13;
            var at = new Point(padding + advance * 2, entry.Height / 2);
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, at, TimeSpan.Zero));
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, at, TimeSpan.FromMilliseconds(50)));
            var handle = new Point(at.X, entry.Height + 6);
            Assert.Equal(SkUiTextFieldModel.CaretHandle, entry.Model.HandleAt(handle));

            // The press lands where the handle is not drawn: it goes to what is drawn there, and the caret stays.
            root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, handle, TimeSpan.FromSeconds(1)));
            root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Released, handle, TimeSpan.FromSeconds(1.05)));
            Assert.Equal(1, tapped);
            Assert.Equal(2, entry.CursorPosition);
        }
        finally
        {
            SkUiLook.Current = previous;
        }
    }

    [Fact]
    public void ADoubleTapSelectsTheWordAlsoNextToTheInsertionHandle()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var previous = SkUiLook.Current;
        SkUiLook.Current = new HandleLook(handle: true);
        try
        {
            var proxy = new TestProxy(receivesCharacters: true);
            var (root, entry) = Field(new SkUiEntry { Text = "one two three" }, proxy);
            entry.Model.Measure(300, 200);
            var padding = SkUiLook.Current.TextFieldPadding.Left;
            var advance = entry.Model.Layout.Width / 13;
            var at = new Point(padding + advance * 5, entry.Height / 2);
            // The first tap shows the handle under the caret; the second lands within its reach and still counts as a tap.
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, at, TimeSpan.Zero));
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, at, TimeSpan.FromMilliseconds(100)));
            Assert.NotEqual(0, entry.Model.HandleAt(new Point(at.X, at.Y + 12)));
            root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, new Point(at.X, at.Y + 4), TimeSpan.FromMilliseconds(250)));
            root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Released, new Point(at.X, at.Y + 4), TimeSpan.FromMilliseconds(350)));
            Assert.Equal("two", entry.Model.Editor.SelectedText);
            Assert.True(entry.Model.IsEditMenuShown);
        }
        finally
        {
            SkUiLook.Current = previous;
        }
    }

    [Fact]
    public void WithoutAHandleTheCaretItselfIsDragged()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var previous = SkUiLook.Current;
        SkUiLook.Current = new HandleLook(handle: false);
        try
        {
            var proxy = new TestProxy(receivesCharacters: true);
            var (root, entry) = Field(new SkUiEntry { Text = "one two three" }, proxy);
            entry.Model.Measure(300, 200);
            var padding = SkUiLook.Current.TextFieldPadding.Left;
            var advance = entry.Model.Layout.Width / 13;
            Point At(double character) => new(padding + advance * character, entry.Height / 2);
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, At(2), TimeSpan.Zero));
            root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, At(2), TimeSpan.FromMilliseconds(50)));
            Assert.Equal(0, entry.Model.HandleAt(new Point(At(2).X, entry.Height + 6)));
            // A finger on the caret that moves drags it (with the magnifier), as on iOS.
            proxy.Calls.Clear();
            root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, At(2), TimeSpan.FromSeconds(1)));
            root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Moved, At(10), TimeSpan.FromSeconds(1.1)));
            Assert.Equal(10, entry.CursorPosition);
            root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Released, At(10), TimeSpan.FromSeconds(1.2)));
            Assert.Contains("magnifier", proxy.Calls);
            Assert.Equal("hide magnifier", proxy.Calls[^1]);
            Assert.False(entry.Model.Editor.HasSelection);
        }
        finally
        {
            SkUiLook.Current = previous;
        }
    }

    [Fact]
    public void DraggingASelectionHandleShowsTheMagnifier()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var proxy = new TestProxy(receivesCharacters: true);
        var (root, entry) = Field(new SkUiEntry { Text = "one two three" }, proxy);
        entry.Model.Measure(300, 200);
        var padding = SkUiLook.Current.TextFieldPadding.Left;
        var advance = entry.Model.Layout.Width / 13;
        Point At(double character) => new(padding + advance * character, entry.Height / 2);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, At(5), TimeSpan.Zero));
        TestDispatcherProvider.RunDelayed();
        Assert.Contains("magnifier", proxy.Calls);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, At(5), TimeSpan.FromSeconds(1)));
        Assert.Contains("hide magnifier", proxy.Calls);
        proxy.Calls.Clear();
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, At(7), TimeSpan.FromSeconds(2)));
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Moved, At(10.6), TimeSpan.FromSeconds(2.1)));
        Assert.Contains("magnifier", proxy.Calls);
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Released, At(10.6), TimeSpan.FromSeconds(2.2)));
        Assert.Contains("hide magnifier", proxy.Calls);
        Assert.Equal("two thr", entry.Model.Editor.SelectedText);
    }

    [Fact]
    public void ACancelledHandleDragHidesTheMagnifier()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var proxy = new TestProxy(receivesCharacters: true);
        var (root, entry) = Field(new SkUiEntry { Text = "one two three" }, proxy);
        entry.Model.Measure(300, 200);
        var padding = SkUiLook.Current.TextFieldPadding.Left;
        var advance = entry.Model.Layout.Width / 13;
        Point At(double character) => new(padding + advance * character, entry.Height / 2);
        // A long press cancelled by the system: the magnifier goes, no menu.
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, At(5), TimeSpan.Zero));
        TestDispatcherProvider.RunDelayed();
        Assert.Contains("magnifier", proxy.Calls);
        proxy.Calls.Clear();
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Cancelled, At(5), TimeSpan.FromSeconds(1)));
        Assert.Contains("hide magnifier", proxy.Calls);
        Assert.DoesNotContain("menu", proxy.Calls);
        // A selection handle's drag cancelled: the magnifier goes, the menu comes back.
        proxy.Calls.Clear();
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, At(7), TimeSpan.FromSeconds(2)));
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Moved, At(10.6), TimeSpan.FromSeconds(2.1)));
        Assert.Contains("magnifier", proxy.Calls);
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Cancelled, At(10.6), TimeSpan.FromSeconds(2.2)));
        Assert.Contains("hide magnifier", proxy.Calls);
        Assert.True(entry.Model.IsEditMenuShown);
    }

    [Fact]
    public void AppTextCutByMaxLengthKeepsSurrogatePairsWhole()
    {
        var entry = new SkUiEntry { MaxLength = 3, Text = "ab\U0001F600" };
        Assert.Equal("ab", entry.Text);
        Assert.Equal("ab", entry.Model.Editor.Text);
    }

    [Fact]
    public void PasswordBulletsFollowAnEditBeforeTheNextLayout()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (_, entry) = Field(new SkUiEntry { Text = "abcd", IsPassword = true });
        entry.Focus();
        entry.Model.Measure(300, 200);
        // Typed, and asked by a screen reader before a frame lays the field out again.
        entry.Model.Editor.InsertText("e");
        var info = new SkUiSemanticsInfo();
        ((ISkUiAccessibleNode)entry).GetSemantics(info);
        Assert.Equal("•••••", info.Value);
        var field = info.TextField!.Value;
        Assert.Equal((5, 5), (field.SelectionStart, field.SelectionEnd));
        ((ISkUiTextInputClient)entry.Model).SelectFromAssistant(5, 5);
        Assert.Equal(5, entry.Model.Editor.Caret);
    }

    [Fact]
    public void ARightClickOpensTheMenuAtThePoint()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var proxy = new TestProxy(receivesCharacters: true);
        var (root, entry) = Field(new SkUiEntry { Text = "abc" }, proxy);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, new Point(20, 20), TimeSpan.Zero, Device: SkUiPointerDevice.Mouse) { Buttons = SkUiPointerButtons.Secondary });
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, new Point(20, 20), TimeSpan.FromMilliseconds(50), Device: SkUiPointerDevice.Mouse) { Buttons = SkUiPointerButtons.Secondary });
        Assert.True(entry.IsFocused);
        Assert.True(entry.Model.IsEditMenuShown);
    }

    [Fact]
    public void ARightClickNeverChangesTheSelection()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (_, entry) = Field(new SkUiEntry { Text = "hello world" }, new TestProxy(receivesCharacters: true));
        var editor = entry.Model.Editor;
        var onWord = new Point(20, 20);
        var pastText = new Point(280, 20);
        // Nothing selected: only the caret moves, on a word and past the text.
        entry.Model.SecondaryClick(onWord);
        Assert.False(editor.HasSelection);
        Assert.InRange(editor.SelectionStart, 0, 5);
        Assert.True(entry.Model.IsEditMenuShown);
        entry.Model.SecondaryClick(pastText);
        Assert.Equal((11, 11), (editor.SelectionStart, editor.SelectionEnd));
        // A selection stays, clicked on or beside.
        editor.Select(0, 5);
        entry.Model.SecondaryClick(onWord);
        Assert.Equal((0, 5), (editor.SelectionStart, editor.SelectionEnd));
        entry.Model.SecondaryClick(pastText);
        Assert.Equal((0, 5), (editor.SelectionStart, editor.SelectionEnd));
    }

    [Fact]
    public void AControlClickOnTheMacKeepsTheSelectionItsMenuIsFor()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = "hello world" }, new TestProxy(receivesCharacters: true));
        using var renderer = new SkUiFrameRenderer(root, _ => { }, () => { }, () => { });
        entry.Focus();
        var editor = entry.Model.Editor;
        editor.Select(0, 11);
        void Click(long id, SkUiKeyModifiers modifiers)
        {
            var press = new SkUiTouchEvent(id, SkUiTouchAction.Pressed, new Point(20, 20), SkUiGestureSettings.Now + TimeSpan.FromSeconds(id), Device: SkUiPointerDevice.Mouse) { Modifiers = modifiers };
            renderer.TouchDips(press);
            renderer.TouchDips(press with { Action = SkUiTouchAction.Released });
        }
        // macOS reports the right click it makes of a Ctrl+click, then the click itself.
        renderer.SecondaryClickDips(new Point(20, 20));
        Click(1, SkUiKeyModifiers.Control);
        Assert.Equal((0, 11), (editor.SelectionStart, editor.SelectionEnd));
        // A plain right click is followed by a release alone; the next click is an ordinary one.
        renderer.SecondaryClickDips(new Point(20, 20));
        renderer.TouchDips(new SkUiTouchEvent(2, SkUiTouchAction.Released, new Point(20, 20), Device: SkUiPointerDevice.Mouse));
        Click(3, SkUiKeyModifiers.Control);
        Assert.False(editor.HasSelection);
    }

    [Fact]
    public void AskingForTheFieldUnderARightClickChangesNothing()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var entry = new SkUiEntry { Text = "hello world", HeightRequest = 50 };
        var button = new SkUiButton { Text = "Go", HeightRequest = 50 };
        var disabled = new SkUiEntry { Text = "off", HeightRequest = 50, IsEnabled = false };
        var root = new SkUiVerticalStackLayout { Children = { entry, button, disabled } };
        SkUiTestHelpers.Arrange(root, 300, 200);
        entry.Model.Editor.Select(2, 5);
        Assert.True(root.Router.HitsTextField(new Point(20, 25)));
        Assert.False(entry.IsFocused);
        Assert.False(entry.Model.IsEditMenuShown);
        Assert.Equal((2, 5), (entry.Model.Editor.SelectionStart, entry.Model.Editor.SelectionEnd));
        Assert.False(root.Router.HasActiveArenas);
        Assert.False(root.Router.HitsTextField(new Point(20, 75)));
        Assert.False(root.Router.HitsTextField(new Point(20, 125)));
        Assert.False(root.Router.HitsTextField(new Point(20, 190)));
    }

    [Fact]
    public void AControlClickAfterARightClickHandedToTheTextInputIsAnOrdinaryOne()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = "hello world" }, new TestProxy(receivesCharacters: true));
        using var renderer = new SkUiFrameRenderer(root, _ => { }, () => { }, () => { });
        entry.Focus();
        entry.Model.Editor.Select(0, 11);
        Assert.True(renderer.HitsTextFieldDips(new Point(20, 20)));
        renderer.SecondaryClickDips(new Point(20, 20));
        renderer.SecondaryClickHandedOver();
        var press = new SkUiTouchEvent(1, SkUiTouchAction.Pressed, new Point(20, 20), SkUiGestureSettings.Now + TimeSpan.FromSeconds(1), Device: SkUiPointerDevice.Mouse) { Modifiers = SkUiKeyModifiers.Control };
        renderer.TouchDips(press);
        renderer.TouchDips(press with { Action = SkUiTouchAction.Released });
        Assert.False(entry.Model.Editor.HasSelection);
    }

    private static void Mouse(SkUiView root, int id, SkUiTouchAction action, Point point, double ms) =>
        root.Touch(new SkUiTouchEvent(id, action, point, TimeSpan.FromMilliseconds(ms), Device: SkUiPointerDevice.Mouse));

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 13)]
    public void SelectsAllOnFocusSelectsTheTextWhenFocusedFromCode(bool selects, int selected)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = "one two three", SelectsAllOnFocus = selects });
        Assert.True(entry.Focus());
        Assert.Equal(selected, entry.SelectionLength);
        if (!selects)
            return;
        // Typing replaces it, and what is typed next is added.
        Type(root, "no");
        Assert.Equal("no", entry.Text);
        // Focused again: again everything.
        entry.Unfocus();
        Assert.True(entry.Focus());
        Assert.Equal("no", entry.Model.Editor.SelectedText);
    }

    [Fact]
    public void SelectsAllOnFocusFollowsTab()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var first = new SkUiEntry { Text = "first", FontFamily = SkUiTestHelpers.BundledFontFamily };
        var second = new SkUiSearchBar { Text = "second", FontFamily = SkUiTestHelpers.BundledFontFamily, SelectsAllOnFocus = true };
        var root = new SkUiVerticalStackLayout { Children = { first, second } };
        SkUiTestHelpers.Arrange(root, 300, 200);
        Assert.True(first.Focus());
        Assert.False(first.Model.Editor.HasSelection);
        Key(root, SkUiKey.Tab);
        Assert.True(second.IsFocused);
        Assert.Equal("second", second.Model.Editor.SelectedText);
    }

    [Fact]
    public void TheTapThatFocusesKeepsEverythingSelectedAndTheNextPlacesTheCaret()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = "one two three", SelectsAllOnFocus = true });
        var point = new Point(SkUiLook.Current.TextFieldPadding.Left + 30, 20);
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, point, TimeSpan.Zero));
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, point, TimeSpan.FromMilliseconds(50)));
        Assert.True(entry.IsFocused);
        Assert.Equal("one two three", entry.Model.Editor.SelectedText);
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Pressed, point, TimeSpan.FromSeconds(2)));
        root.Touch(new SkUiTouchEvent(2, SkUiTouchAction.Released, point, TimeSpan.FromSeconds(2.05)));
        Assert.False(entry.Model.Editor.HasSelection);
    }

    [Fact]
    public void TheClickThatFocusesKeepsEverythingSelectedUnlessItDrags()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = "one two three", SelectsAllOnFocus = true });
        entry.Model.Measure(300, 200);
        var advance = entry.Model.Layout.Width / 13;
        Point At(double character) => new(SkUiLook.Current.TextFieldPadding.Left + advance * character, 20);
        Mouse(root, 1, SkUiTouchAction.Pressed, At(4.6), 0);
        // A hand's tremble is no drag, also over the middle of a character, where the caret's position changes.
        Mouse(root, 1, SkUiTouchAction.Moved, At(4.4), 20);
        Mouse(root, 1, SkUiTouchAction.Released, At(4.4), 40);
        Assert.Equal("one two three", entry.Model.Editor.SelectedText);
        // Focused: a click places the caret.
        Mouse(root, 2, SkUiTouchAction.Pressed, At(4), 2000);
        Mouse(root, 2, SkUiTouchAction.Released, At(4), 2050);
        Assert.Equal((4, 0), (entry.CursorPosition, entry.SelectionLength));
        // A press that focuses and then drags selects from where it started, also back over its start.
        entry.Unfocus();
        Mouse(root, 3, SkUiTouchAction.Pressed, At(4), 4000);
        Mouse(root, 3, SkUiTouchAction.Moved, At(7), 4020);
        Assert.Equal("two", entry.Model.Editor.SelectedText);
        Mouse(root, 3, SkUiTouchAction.Moved, At(4), 4040);
        Assert.False(entry.Model.Editor.HasSelection);
        Mouse(root, 3, SkUiTouchAction.Released, At(4), 4060);
    }

    [Fact]
    public void FocusingLongTextSelectsAllWithoutScrollingItUnderThePointer()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = LongText + LongText, CursorPosition = 0, SelectsAllOnFocus = true });
        var start = entry.Model.GetCaretBounds(0);
        var advance = entry.Model.Layout.Width / 80;
        Point At(double character) => new(start.X + advance * character, 20);
        Mouse(root, 1, SkUiTouchAction.Pressed, At(4), 0);
        // A frame between the press and the drag.
        Assert.Equal(start.X, entry.Model.GetCaretBounds(0).X, 3);
        Assert.Equal(80, entry.SelectionLength);
        Mouse(root, 1, SkUiTouchAction.Moved, At(7), 20);
        Mouse(root, 1, SkUiTouchAction.Released, At(7), 40);
        Assert.Equal((4, 3), (entry.CursorPosition, entry.SelectionLength));
        // Once the caret moves, it is kept in view again.
        Key(root, SkUiKey.End);
        Assert.True(entry.Model.GetCaretBounds(80).Right <= entry.Model.GetTextBounds().Right + 0.01);
    }

    [Fact]
    public void FocusingATallEditorSelectsAllWithoutScrollingToItsEnd()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var text = string.Join('\n', Enumerable.Range(1, 30).Select(line => $"Line {line}"));
        var editor = new SkUiEditor
        {
            Text = text, CursorPosition = 0, SelectsAllOnFocus = true, HeightRequest = 80, FontFamily = SkUiTestHelpers.BundledFontFamily
        };
        var core = new SkUiCoreEditor().SetText(text).SetSelectsAllOnFocus(true).SetFontFamily(SkUiTestHelpers.BundledFontFamily);
        core.SetHeight(80);
        core.SetCursorPosition(0);
        var root = new SkUiVerticalStackLayout { Children = { editor, new SkUiCoreHost().SetContent(core) } };
        SkUiTestHelpers.Arrange(root, 300, 400);
        foreach (var (model, focus) in new (SkUiTextFieldModel, Func<bool>)[] { (editor.Model, editor.Focus), (core.Model, () => core.Focus()) })
        {
            var top = model.GetCaretBounds(0).Y;
            Assert.True(focus());
            Assert.Equal(text, model.Editor.SelectedText);
            Assert.Equal(top, model.GetCaretBounds(0).Y, 3);
            // Once the caret moves, it is kept in view again.
            Key(root, SkUiKey.Right);
            Assert.InRange(model.GetCaretBounds(text.Length).Bottom, model.GetTextBounds().Top, model.GetTextBounds().Bottom + 0.01);
        }
    }

    [Fact]
    public void ADoubleClickThatFocusesSelectsTheWord()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = "one two three", SelectsAllOnFocus = true });
        entry.Model.Measure(300, 200);
        var point = new Point(SkUiLook.Current.TextFieldPadding.Left + entry.Model.Layout.Width / 13 * 5.5, 20);
        Mouse(root, 1, SkUiTouchAction.Pressed, point, 0);
        Mouse(root, 1, SkUiTouchAction.Released, point, 50);
        Mouse(root, 2, SkUiTouchAction.Pressed, point, 150);
        Mouse(root, 2, SkUiTouchAction.Released, point, 200);
        Assert.Equal("two", entry.Model.Editor.SelectedText);
    }

    private const string LongText = "0123456789012345678901234567890123456789"; // 40 characters, wider than the 300 of Field

    /// <summary>The laid-out font size, read from the line's height (the font's box scales with the size).</summary>
    private static double Scale(SkUiTextFieldModel model, double natural) => model.Layout.Lines[0].Height / natural;

    /// <summary>Lays the text out in the arranged field, as a frame does, and returns its box.</summary>
    private static Rect LayOut(SkUiTextFieldModel model)
    {
        model.GetCaretBounds(0);
        return model.GetTextBounds();
    }

    [Fact]
    public void ShrinkToFitMakesTheTextSmallerKeepsTheFieldAndFollowsTyping()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, plain) = Field(new SkUiEntry { Text = LongText });
        SkUiTestHelpers.Arrange(root, 300, 200);
        LayOut(plain.Model);
        var (natural, height) = (plain.Model.Layout.Lines[0].Height, plain.Height);

        var (shrinkRoot, entry) = Field(new SkUiEntry { Text = LongText, ShrinkToFit = true });
        Assert.Equal(height, entry.Height, 3);
        var box = LayOut(entry.Model);
        var width = entry.Model.Layout.Width;
        Assert.InRange(Scale(entry.Model, natural), 0.5, 0.99);
        // As large as fits: within two steps of the font size of the room, caret included.
        Assert.InRange(width + SkUiLook.Current.CaretWidth, box.Width * 0.94, box.Width + 0.01);

        // Short text has its own size again.
        Assert.True(entry.Focus());
        entry.Model.Editor.SelectAll();
        Type(shrinkRoot, "abc");
        SkUiTestHelpers.Arrange(shrinkRoot, 300, 200);
        LayOut(entry.Model);
        Assert.Equal(1, Scale(entry.Model, natural), 3);
    }

    [Fact]
    public void ShrinkToFitStopsAtTheMinimumScaleAndScrollsThere()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (_, plain) = Field(new SkUiEntry { Text = "0" });
        LayOut(plain.Model);
        var natural = plain.Model.Layout.Lines[0].Height;
        var (root, entry) = Field(new SkUiEntry { Text = LongText + LongText, ShrinkToFit = true, MinimumFontScale = 0.75 });
        var box = LayOut(entry.Model);
        Assert.Equal(0.75, Scale(entry.Model, natural), 2);
        Assert.True(entry.Model.Layout.Width > box.Width);
        Assert.True(entry.Focus());
        Key(root, SkUiKey.End);
        var caret = entry.Model.GetCaretBounds(entry.CursorPosition);
        Assert.InRange(caret.Right, box.Left, box.Right + 0.01);
        // Changing the minimum lays it out again.
        entry.MinimumFontScale = 0.6;
        LayOut(entry.Model);
        Assert.Equal(0.6, Scale(entry.Model, natural), 2);
        entry.ShrinkToFit = false;
        LayOut(entry.Model);
        Assert.Equal(1, Scale(entry.Model, natural), 3);
    }

    [Fact]
    public void ClicksFindTheirCharacterInShrunkText()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = LongText, ShrinkToFit = true });
        var box = LayOut(entry.Model);
        var advance = entry.Model.Layout.Width / LongText.Length;
        Mouse(root, 1, SkUiTouchAction.Pressed, new Point(box.Left + advance * 30, 20), 0);
        Mouse(root, 1, SkUiTouchAction.Released, new Point(box.Left + advance * 30, 20), 50);
        Assert.Equal(30, entry.CursorPosition);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheFocusingPressFindsItsCharacterBeforeAClearButtonShows(bool touch)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var (root, entry) = Field(new SkUiEntry { Text = LongText[..35], ShrinkToFit = true, ClearButtonVisibility = ClearButtonVisibility.WhileEditing });
        var box = LayOut(entry.Model);
        var point = new Point(box.Left + entry.Model.Layout.Width / 35 * 25, 20);
        var device = touch ? SkUiPointerDevice.Touch : SkUiPointerDevice.Mouse;
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Pressed, point, TimeSpan.Zero, Device: device));
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Moved, new Point(point.X + 1, point.Y), TimeSpan.FromMilliseconds(20), Device: device));
        root.Touch(new SkUiTouchEvent(1, SkUiTouchAction.Released, point, TimeSpan.FromMilliseconds(50), Device: device));
        Assert.Equal((25, 0), (entry.CursorPosition, entry.SelectionLength));
    }

    [Fact]
    public void ShrinkToFitKeepsTextThatFitsAFieldSizedToIt()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        // Fractional paddings and centering: the arranged box is the measured one up to rounding.
        foreach (var padding in (double[])[3.3, 4.1, 7.7])
            for (var length = 1; length <= 30; length++)
            {
                SkUiEntry Create(bool shrinks) => new()
                {
                    Text = new string('a', length), FontFamily = SkUiTestHelpers.BundledFontFamily, FontSize = 14, ShrinkToFit = shrinks,
                    TextPadding = new Thickness(padding, 4), HorizontalOptions = LayoutOptions.Center
                };
                var (plain, entry) = (Create(false), Create(true));
                SkUiTestHelpers.Arrange(new SkUiGrid { Children = { plain, entry } }, 800, 200);
                LayOut(plain.Model);
                LayOut(entry.Model);
                Assert.Equal(plain.Model.Layout.Width, entry.Model.Layout.Width);
            }
    }

    [Fact]
    public void ShrinkToFitAsksForTheTextsOwnWidth()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var plain = new SkUiEntry { Text = LongText, FontFamily = SkUiTestHelpers.BundledFontFamily };
        var shrinks = new SkUiEntry { Text = LongText, FontFamily = SkUiTestHelpers.BundledFontFamily, ShrinkToFit = true };
        // Narrow first: the natural size is what it asks for, not the shrunk one.
        shrinks.Model.Measure(200, 200);
        Assert.Equal(plain.Model.Measure(1000, 200), shrinks.Model.Measure(1000, 200));
        Assert.Equal(plain.Model.Measure(double.PositiveInfinity, 200), shrinks.Model.Measure(double.PositiveInfinity, 200));
    }

    [Theory]
    [InlineData(LongText)]
    [InlineData("abc")]
    [InlineData("")]
    public void TurningShrinkToFitOnOrOffKeepsTheArrangedFieldsMeasuredSize(string text)
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        // Why the setters only repaint: the field asks for the same size either way, in a wide and in a narrow parent.
        foreach (var width in (double[])[800, 120])
        {
            var entry = new SkUiEntry { Text = text, Placeholder = "Hint", FontFamily = SkUiTestHelpers.BundledFontFamily };
            var core = new SkUiCoreEntry().SetText(text).SetPlaceholder("Hint").SetFontFamily(SkUiTestHelpers.BundledFontFamily);
            SkUiTestHelpers.Arrange(new SkUiVerticalStackLayout { Children = { entry, new SkUiCoreHost().SetContent(core) } }, width, 200);
            Size Measured(SkUiTextFieldModel model)
            {
                LayOut(model);
                return model.Measure(width, double.PositiveInfinity);
            }
            var (size, coreSize) = (Measured(entry.Model), Measured(core.Model));
            entry.ShrinkToFit = true;
            core.ShrinkToFit = true;
            Assert.Equal((size, coreSize), (Measured(entry.Model), Measured(core.Model)));
            entry.MinimumFontScale = 0.9;
            core.MinimumFontScale = 0.9;
            Assert.Equal((size, coreSize), (Measured(entry.Model), Measured(core.Model)));
            entry.ShrinkToFit = false;
            core.ShrinkToFit = false;
            Assert.Equal((size, coreSize), (Measured(entry.Model), Measured(core.Model)));
        }
    }

    [Fact]
    public void TheCoreEntryHasTheSameFocusAndFitOptions()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        var field = new SkUiCoreEntry().SetFontFamily(SkUiTestHelpers.BundledFontFamily).SetText(LongText).SetSelectsAllOnFocus(true).SetShrinkToFit(true);
        SkUiTestHelpers.Arrange(new SkUiCoreHost().SetContent(field), 300, 200);
        var box = LayOut(field.Model);
        Assert.InRange(field.Model.Layout.Width, 1, box.Width);
        Assert.True(field.Focus());
        Assert.Equal(LongText, field.Model.Editor.SelectedText);
        Assert.Equal(0.5, field.MinimumFontScale);
        Assert.Throws<ArgumentOutOfRangeException>(() => field.SetMinimumFontScale(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiEntry().SetMinimumFontScale(1.5));
    }
}
