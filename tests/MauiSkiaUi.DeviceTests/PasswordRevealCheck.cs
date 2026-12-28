using System.Diagnostics;
using MauiSkiaUi.LeakTests;

namespace MauiSkiaUi.DeviceTests;

/// <summary>
/// Password reveal (1.9 E1) with the platform's real text input: a focused password field revealed by a tap on its drawn button
/// stays a password field for the platform (Android: the same input connection, so the keyboard was not restarted, and a
/// password input type; iOS: the same first-responder input view, still <c>secureTextEntry</c>), keeps the keyboard and the
/// focus, never allows copying, is read as text by screen readers only while revealed (iOS: VoiceOver's element), and is masked
/// again when the focus leaves. On iOS the check comes to the field from a user name field, with the keyboard up, by the
/// keyboard's Next key and by taps: each field must be a first responder of its own, else Passwords fills one field's value into the other.
/// On the Mac also where UIKit sends right clicks: over a field's text to its input view, whose text interaction opens the system's menu,
/// with the selection kept; elsewhere to the surface.
/// </summary>
internal static class PasswordRevealCheck
{
    private const string Secret = "Ab3 secret";
    private const string Placeholder = "Password";
    private const string FieldId = "RevealCheck";
    private const string UserFieldId = "RevealCheckUser";

    public static async Task<LeakResult> RunAsync()
    {
        var navigation = Shell.Current?.Navigation ?? Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation;
        if (navigation is null)
            return new LeakResult("PasswordReveal", LeakStatus.Fail, "No navigation to host the check page.");
        var watch = Stopwatch.StartNew();
        var problems = new List<string>();
        var notes = new List<string>();
        ContentPage? page = null;
        try
        {
            var entry = new SkUiEntry
            {
                Text = Secret, Placeholder = Placeholder, IsPassword = true, ShowsPasswordRevealButton = true, AutomationId = FieldId
            };
            var user = new SkUiEntry
            {
                Placeholder = "User name", AutofillHint = SkUiAutofillHints.Username, ReturnType = ReturnType.Next, AutomationId = UserFieldId
            };
            entry.AutofillHint = SkUiAutofillHints.Password;
            var root = new SkUiContentView { Content = new SkUiVerticalStackLayout { Padding = new Thickness(20), Spacing = 20, Children = { user, entry } } };
            page = new ContentPage { Title = "Password reveal", BackgroundColor = Colors.White, Content = root };
            await navigation.PushAsync(page, animated: false);
            await Task.Delay(500);
            if (root.Handler?.PlatformView is not SkUiOverlayContainer container)
                return new LeakResult("PasswordReveal", LeakStatus.Fail, "The root has no overlay container.");

            await CheckMovingBetweenFields(container, root, user, entry, watch, problems);
            if (!entry.IsFocused && !entry.Focus())
                problems.Add("the field did not take focus");
            await Task.Delay(1000); // the keyboard comes up
            var masked = Platform(container);
            if (masked.Problem is { } maskedProblem)
                problems.Add("masked: " + maskedProblem);
            notes.Add("masked " + masked.Description);
            CheckSemantics("masked", root, revealed: false, problems);

            // Reveal with a tap on the drawn button, through the surface's touch routing.
            var button = SkUiSemanticsTree.Build(root).Flatten().FirstOrDefault(node => node.AutomationId == FieldId + SkUiAccessibility.PasswordRevealButtonAutomationIdSuffix);
            if (button is null)
            {
                problems.Add("no reveal button element");
            }
            else
            {
                Tap(root, button.Bounds.Center, watch.Elapsed);
                await Task.Delay(600);
            }
            if (!entry.IsPasswordRevealed)
                problems.Add("a tap on the button did not reveal");
            if (!entry.IsFocused)
                problems.Add("revealing took the focus away");
            var revealed = Platform(container);
            if (revealed.Problem is { } revealedProblem)
                problems.Add("revealed: " + revealedProblem);
            notes.Add("revealed " + revealed.Description);
            if (!ReferenceEquals(masked.Session, revealed.Session) || masked.Session is null)
                problems.Add("the platform's input session changed (the keyboard restarted)");
            if (masked.InputKind != revealed.InputKind)
                problems.Add($"the keyboard's input type changed ({masked.InputKind} → {revealed.InputKind})");
            CheckSemantics("revealed", root, revealed: true, problems);
            CheckPlatformAccessibility(container, revealed: true, problems, notes);
            CheckHitTest(container, root, "revealed", problems, notes);
            entry.Model.Editor.SelectAll();
            if (entry.Model.CanPerformEditAction(SkUiTextEditAction.Copy) || entry.Model.CanPerformEditAction(SkUiTextEditAction.Cut))
                problems.Add("a revealed password can be copied");

            // Hidden again by the button, then shown and masked by the focus leaving.
            if (button is not null)
            {
                Tap(root, button.Bounds.Center, watch.Elapsed);
                await Task.Delay(400);
                if (entry.IsPasswordRevealed)
                    problems.Add("a second tap did not mask");
                CheckPlatformAccessibility(container, revealed: false, problems, notes);
                CheckHitTest(container, root, "masked", problems, notes);
            }
            entry.IsPasswordRevealed = true;
            entry.Unfocus();
            await Task.Delay(800);
            if (entry.IsPasswordRevealed)
                problems.Add("the text stayed revealed after the focus left");
        }
        catch (Exception exception)
        {
            problems.Add($"{exception.GetType().Name}: {exception.Message}");
        }
        finally
        {
            if (page is not null)
                await navigation.PopAsync(animated: false);
        }
        return new LeakResult("PasswordReveal", problems.Count == 0 ? LeakStatus.Pass : LeakStatus.Fail,
            problems.Count == 0 ? string.Join("; ", notes) : string.Join(" · ", problems.Take(8)), watch.Elapsed.TotalSeconds);
    }

    private static int _pointer = 7_000;

    private static void Tap(SkUiView root, Point at, TimeSpan now)
    {
        var id = ++_pointer;
        root.Touch(new SkUiTouchEvent(id, SkUiTouchAction.Pressed, at, now));
        root.Touch(new SkUiTouchEvent(id, SkUiTouchAction.Released, at, now + TimeSpan.FromMilliseconds(40)));
    }

    private static void CheckSemantics(string step, SkUiView root, bool revealed, List<string> problems)
    {
        var field = SkUiSemanticsTree.Build(root).Flatten().FirstOrDefault(node => node.AutomationId == FieldId);
        if (field?.TextField is not { } text)
        {
            problems.Add($"{step}: no text field element");
            return;
        }
        if (text.IsPassword == revealed)
            problems.Add($"{step}: the element's password flag is {text.IsPassword}");
        if ((field.Value == Secret) != revealed)
            problems.Add($"{step}: the element's value is \"{field.Value}\"");
    }

    /// <summary>What the platform's input holds for the focused field.</summary>
    private readonly record struct PlatformInput(object? Session, string InputKind, string Description, string? Problem);

#if ANDROID
    private static PlatformInput Platform(SkUiOverlayContainer container)
    {
        if (container.TextInput is not { Client: not null } input)
            return new PlatformInput(null, "", "no attached field", "no field attached to the input");
        // The connection the input method holds: a restart (restartInput) asks the container for a new one.
        var session = typeof(SkUiAndroidTextInput).GetField("_connection", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.GetValue(input);
        var type = InputTypeOf(input.Client);
        var imm = container.Context?.GetSystemService(Android.Content.Context.InputMethodService) as Android.Views.InputMethods.InputMethodManager;
        var active = imm is { IsActive: true, IsAcceptingText: true };
        var variation = type & Android.Text.InputTypes.MaskVariation;
        var password = variation is Android.Text.InputTypes.TextVariationPassword or Android.Text.InputTypes.TextVariationWebPassword
            or Android.Text.InputTypes.TextVariationVisiblePassword;
        string? problem = null;
        if (session is null)
            problem = "the input method holds no connection";
        else if (!password)
            problem = $"input type 0x{(int)type:x} is not a password";
        else if (!active)
            problem = "the input method is not active or does not accept text";
        return new PlatformInput(session, $"0x{(int)type:x}", $"(input type 0x{(int)type:x}, input method active {active})", problem);
    }

    private static Android.Text.InputTypes InputTypeOf(ISkUiTextInputClient client)
    {
        var info = new Android.Views.InputMethods.EditorInfo();
        typeof(SkUiAndroidTextInput).GetMethod("Configure", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(null, [info, client]);
        return info.InputType;
    }

    private static void CheckPlatformAccessibility(SkUiOverlayContainer container, bool revealed, List<string> problems, List<string> notes)
    {
        // TalkBack's nodes are built only while an accessibility service runs (checked with uiautomator, which is one).
    }

    private static Task CheckMovingBetweenFields(SkUiOverlayContainer container, SkUiView root, SkUiEntry user, SkUiEntry password,
        Stopwatch watch, List<string> problems) =>
        Task.CompletedTask; // Android fills each field by its virtual id

    private static void CheckHitTest(SkUiOverlayContainer container, SkUiView root, string step, List<string> problems, List<string> notes)
    {
        // TalkBack hit-tests the virtual view tree (SkUiSemanticsTree.HitTest), covered headless.
    }
#elif IOS || MACCATALYST
    /// <summary>From the user name to the password with the keyboard's Next key, back with a tap, and on with a tap: another first responder each time, and no keyboard going.</summary>
    private static async Task CheckMovingBetweenFields(SkUiOverlayContainer container, SkUiView root, SkUiEntry user, SkUiEntry password,
        Stopwatch watch, List<string> problems)
    {
#if MACCATALYST
        await Task.CompletedTask; // one view for all fields there (VoiceOver follows it)
        CheckRightClicks(container, root, user, password, problems);
#else
        var hides = 0;
        // Only a keyboard that was on the screen counts: with a hardware keyboard, an iPad reports a hide at each move, from below the screen.
        var bottom = container.Window?.Screen.Bounds.Height ?? 0;
        using var observer = UIKit.UIKeyboard.Notifications.ObserveWillHide((_, keyboard) =>
        {
            if (keyboard.FrameBegin.Height > 0 && keyboard.FrameBegin.Y < bottom)
                hides++;
        });
        SkUiTextInputView? last = null;
        foreach (var (field, move, way) in new (SkUiEntry, Action, string)[]
                 {
                     (user, () => user.Focus(), "Focus()"),
                     (password, () => container.TextInput?.View?.InsertText("\n"), "the Next key"), // what the keyboard sends for its return key
                     (user, () => TapField(UserFieldId), "a tap"),
                     (password, () => TapField(FieldId), "a tap")
                 })
        {
            move();
            await Task.Delay(last is null ? 1000 : 400);
            var view = container.TextInput?.View;
            var step = $"moving to \"{field.Placeholder}\" with {way}";
            if (view is not { IsFirstResponder: true } || !field.IsFocused)
                problems.Add($"{step}: the field has no first responder");
            else if (ReferenceEquals(view, last))
                problems.Add($"{step}: the first responder stayed the field's before (Passwords fills that one's value)");
            else if (view.TextContentType != (ReferenceEquals(field, user) ? UIKit.UITextContentType.Username : UIKit.UITextContentType.Password))
                problems.Add($"{step}: the content type is {view.TextContentType}");
            if (last is null)
                hides = 0; // a hardware keyboard: UIKit reports a hide as the first field takes focus
            last = view;
        }
        if (hides > 0)
            problems.Add($"the keyboard went {hides} times while moving between fields");

        void TapField(string automationId)
        {
            if (SkUiSemanticsTree.Build(root).Flatten().FirstOrDefault(node => node.AutomationId == automationId) is { } element)
                Tap(root, new Point(element.Bounds.X + 30, element.Bounds.Center.Y), watch.Elapsed); // at the text, not at the reveal button
        }
#endif
    }

#if MACCATALYST
    /// <summary>A touch as UIKit hit-tests it (it has no public way to make one).</summary>
    private sealed class HitEvent(double time, UIKit.UIEventButtonMask buttons, UIKit.UIKeyModifierFlags modifiers = 0) : UIKit.UIEvent
    {
        public override UIKit.UIEventType Type => UIKit.UIEventType.Touches;
        public override double Timestamp => time;
        public override UIKit.UIEventButtonMask ButtonMask => buttons;
        public override UIKit.UIKeyModifierFlags ModifierFlags => modifiers;
    }

    private static void CheckRightClicks(SkUiOverlayContainer container, SkUiView root, SkUiEntry user, SkUiEntry password, List<string> problems)
    {
        var nodes = SkUiSemanticsTree.Build(root).Flatten().ToList();
        Point Text(string id) => nodes.First(node => node.AutomationId == id).Bounds is var bounds ? new Point(bounds.X + 30, bounds.Center.Y) : default;
        var button = nodes.First(node => node.AutomationId == FieldId + SkUiAccessibility.PasswordRevealButtonAutomationIdSuffix).Bounds.Center;
        var time = 0.0;
        bool GoesToTheInput(Point at, UIKit.UIEventButtonMask buttons, UIKit.UIKeyModifierFlags modifiers = 0)
        {
            var point = new CoreGraphics.CGPoint(at.X, at.Y);
            using var hit = new HitEvent(++time, buttons, modifiers);
            var view = container.HitTest(point, hit);
            if (!ReferenceEquals(container.HitTest(point, hit), view))
                problems.Add("right click: a second hit test of one event finds another view");
            return view is SkUiTextInputView;
        }

        password.Focus();
        user.Text = "someone@example.com";
        if (!GoesToTheInput(Text(UserFieldId), UIKit.UIEventButtonMask.Secondary) || !user.IsFocused)
            problems.Add("right click: a field without the focus does not get it with the system's menu");
        if (container.TextInput?.View is not { } input)
        {
            problems.Add("right click: no text input view");
            return;
        }
        if (!input.Interactions.Any(interaction => ObjCRuntime.Runtime.GetNSObject(interaction.Handle) is UIKit.UITextInteraction))
            problems.Add("right click: nothing on the input view opens a menu");

        // What UIKit's text interaction does first: it selects what is under the pointer.
        var editor = user.Model.Editor;
        editor.Select(2, 5);
        var opened = GoesToTheInput(Text(UserFieldId), UIKit.UIEventButtonMask.Secondary);
        input.SelectedTextRange = new SkUiTextRange(0, 19);
        if (!opened || (editor.SelectionStart, editor.SelectionEnd) != (2, 5))
            problems.Add($"right click: the selection became {editor.SelectionStart}..{editor.SelectionEnd}");
        if (!GoesToTheInput(Text(UserFieldId), UIKit.UIEventButtonMask.Primary, UIKit.UIKeyModifierFlags.Control))
            problems.Add("right click: a Ctrl+click does not open the menu");
        if (GoesToTheInput(Text(UserFieldId), (UIKit.UIEventButtonMask)4, UIKit.UIKeyModifierFlags.Control)) // the middle button
            problems.Add("right click: Ctrl with the middle button counts as one");

        // A click UIKit takes without building a menu: its selections are ignored for that click only.
        GoesToTheInput(Text(UserFieldId), UIKit.UIEventButtonMask.Secondary);
        password.Focus();
        input.SelectedTextRange = new SkUiTextRange(0, 3);
        if ((password.Model.Editor.SelectionStart, password.Model.Editor.SelectionEnd) != (0, 3))
            problems.Add("right click: UIKit cannot select in the field focused after it");
        foreach (var (what, act) in new (string, Action)[]
                 {
                     ("text was typed", () => input.InsertText("x")),
                     ("an input method composed", () =>
                     {
                         input.SetMarkedText("y", new Foundation.NSRange(1, 0));
                         input.UnmarkText();
                     }),
                     ("a key was pressed", () => input.PressesBegan(new Foundation.NSSet<UIKit.UIPress>(), new UIKit.UIPressesEvent()))
                 })
        {
            GoesToTheInput(Text(UserFieldId), UIKit.UIEventButtonMask.Secondary);
            act();
            editor.Select(5, 5);
            input.SelectedTextRange = new SkUiTextRange(0, 3);
            if ((editor.SelectionStart, editor.SelectionEnd) != (0, 3))
                problems.Add($"right click: UIKit cannot select after {what}");
        }
        using (var click = new HitEvent(++time, UIKit.UIEventButtonMask.Secondary))
        {
            var at = new CoreGraphics.CGPoint(Text(UserFieldId).X, Text(UserFieldId).Y);
            container.HitTest(at, click);
            input.KeepsSelection = false; // as once the menu is built
            container.HitTest(at, click);
            if (input.KeepsSelection)
                problems.Add("right click: a second hit test of the click keeps the selection again after the menu was built");
        }

        // Any other touch goes to the surface, and UIKit selects again (dictation, input methods).
        if (GoesToTheInput(Text(UserFieldId), UIKit.UIEventButtonMask.Primary))
            problems.Add("right click: a plain click does not reach the surface");
        input.SelectedTextRange = new SkUiTextRange(0, 3);
        if ((editor.SelectionStart, editor.SelectionEnd) != (0, 3))
            problems.Add("right click: UIKit cannot select after it");

        if (GoesToTheInput(button, UIKit.UIEventButtonMask.Secondary) || password.IsFocused || password.IsPasswordRevealed)
            problems.Add("right click: the reveal button took it");
        if (GoesToTheInput(new Point(4, 4), UIKit.UIEventButtonMask.Secondary)) // the column's padding
            problems.Add("right click: a field's menu opens beside the fields");
        user.Text = string.Empty;
    }
#endif

    private static PlatformInput Platform(SkUiOverlayContainer container)
    {
        if (container.TextInput?.View is not { } view)
            return new PlatformInput(null, "", "no input view", "no text input view");
        var secure = view.IsSecureTextEntry;
        var first = view.IsFirstResponder;
        string? problem = !first ? "the input view is not first responder" : !secure ? "the input view is not secureTextEntry" : null;
        return new PlatformInput(view, $"{view.KeyboardType}/secure={secure}", $"(secureTextEntry {secure}, first responder {first}, keyboard {view.KeyboardType})", problem);
    }

    private static void CheckPlatformAccessibility(SkUiOverlayContainer container, bool revealed, List<string> problems, List<string> notes)
    {
        var elements = container.DrawnAccessibilityElements();
        if (elements is null)
        {
            problems.Add("no VoiceOver elements (accessibility off?)");
            return;
        }
        UIKit.UIAccessibilityElement? field = null;
        for (nuint index = 0; index < elements.Count; index++)
            if (elements.GetItem<Foundation.NSObject>(index) is UIKit.UIAccessibilityElement element && element.AccessibilityLabel == Placeholder)
                field = element;
        if (field is null)
        {
            problems.Add("no VoiceOver element for the field");
            return;
        }
        var navigates = field is SkUiTextFieldAccessibilityElement;
        if ((field.AccessibilityValue == Secret) != revealed)
            problems.Add($"VoiceOver's value is \"{field.AccessibilityValue}\" ({(revealed ? "revealed" : "masked")})");
        if (navigates != revealed)
            problems.Add($"VoiceOver's element {(navigates ? "navigates" : "does not navigate")} the text ({(revealed ? "revealed" : "masked")})");
        if (revealed && field is SkUiTextFieldAccessibilityElement text)
        {
            var read = text.TextInRange(text.GetTextRange(text.BeginningOfDocument, text.EndOfDocument));
            notes.Add($"VoiceOver reads \"{read}\"");
            if (read != Secret)
                problems.Add($"VoiceOver's text navigation reads \"{read}\"");
        }
    }

    [System.Runtime.InteropServices.DllImport(ObjCRuntime.Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendHitTest(IntPtr receiver, IntPtr selector, CoreGraphics.CGPoint point, IntPtr uiEvent);

    /// <summary>
    /// VoiceOver's explore by touch: the element UIKit finds at the reveal button is the button, at the text the field (UIKit
    /// alone picks the top-left of overlapping frames, the field). Asked from the window when UIKit's accessibility runtime is
    /// loaded (an accessibility client ran), and from the field's element, which answers for the surface, when the window does
    /// not or finds nothing; either finding both passes, and a failure reports what each found.
    /// </summary>
    private static void CheckHitTest(SkUiOverlayContainer container, SkUiView root, string step, List<string> problems, List<string> notes)
    {
        var nodes = SkUiSemanticsTree.Build(root).Flatten().ToList();
        var button = nodes.FirstOrDefault(node => node.AutomationId == FieldId + SkUiAccessibility.PasswordRevealButtonAutomationIdSuffix);
        var field = nodes.FirstOrDefault(node => node.AutomationId == FieldId);
        if (button is null || field is null || container.Window is not { } window || container.DrawnAccessibilityElements() is not { } elements)
        {
            problems.Add($"{step} hit test: no button, field, window or elements");
            return;
        }
        UIKit.UIAccessibilityElement? fieldElement = null;
        for (nuint index = 0; index < elements.Count; index++)
            if (elements.GetItem<Foundation.NSObject>(index) is UIKit.UIAccessibilityElement element && element.AccessibilityLabel == Placeholder)
                fieldElement = element;
        var selector = new ObjCRuntime.Selector("_accessibilityHitTest:withEvent:");
        // The window answers while UIKit's accessibility runtime is loaded (an accessibility client ran); its walk asks the
        // container. Where it finds nothing (a runner where no client explores), the field's element is asked: it answers for
        // the surface the same way.
        var asksWindow = window.RespondsToSelector(selector);
        if (!asksWindow && fieldElement is null)
        {
            problems.Add($"{step} hit test: no field element");
            return;
        }
        // Accessibility's conversion gives nothing where no accessibility server runs (CI): then UIKit's screen space, as the elements do.
        var screenBounds = UIKit.UIAccessibility.ConvertFrameToScreenCoordinates(container.Bounds, container);
        var accessibilityConverts = screenBounds.Width > 0 && screenBounds.Height > 0;
        CoreGraphics.CGPoint ToScreen(Point at) => accessibilityConverts
            ? UIKit.UIAccessibility.ConvertFrameToScreenCoordinates(new CoreGraphics.CGRect(at.X, at.Y, 0, 0), container).Location
            : container.ConvertPointToCoordinateSpace(new CoreGraphics.CGPoint(at.X, at.Y), window.Screen.CoordinateSpace);
        string LabelAt(bool fromWindow, Point at)
        {
            // UIView's hit test takes its own coordinates, an element's the screen's.
            var point = fromWindow ? container.ConvertPointToView(new CoreGraphics.CGPoint(at.X, at.Y), window) : ToScreen(at);
            var hit = ObjCRuntime.Runtime.GetNSObject(SendHitTest(fromWindow ? window.Handle : fieldElement!.Handle, selector.Handle, point, IntPtr.Zero));
            return hit switch
            {
                UIKit.UIAccessibilityElement element => element.AccessibilityLabel ?? $"{element.GetType().Name} without a label",
                null => "nothing",
                _ => hit.GetType().Name
            };
        }
        var textPoint = new Point(field.Bounds.Left + 24, field.Bounds.Center.Y);
        var tried = new List<string>();
        foreach (var fromWindow in new[] { true, false })
        {
            if (fromWindow ? !asksWindow : fieldElement is null)
                continue;
            var atButton = LabelAt(fromWindow, button.Bounds.Center);
            var atText = LabelAt(fromWindow, textPoint);
            var via = fromWindow ? "window" : accessibilityConverts ? "field element" : "field element, UIKit screen space";
            tried.Add($"from the {via}: button \"{atButton}\", text \"{atText}\"");
            if (atButton == button.Label && atText == Placeholder)
            {
                notes.Add($"{step} hit test {string.Join("; ", tried)}");
                return;
            }
        }
        // Where it went wrong: what each receiver found, the container in screen coordinates and the probe's point.
        problems.Add($"{step}: VoiceOver's hit test finds neither \"{button.Label}\" at the reveal button nor \"{Placeholder}\" at the text: "
            + $"{string.Join("; ", tried)} (container {container.Bounds} on screen {screenBounds}, button at {ToScreen(button.Bounds.Center)})");
    }
#else
    private static PlatformInput Platform(SkUiOverlayContainer container) => new(container, "", "(not checked on this platform)", null);

    private static void CheckPlatformAccessibility(SkUiOverlayContainer container, bool revealed, List<string> problems, List<string> notes)
    {
    }

    private static void CheckHitTest(SkUiOverlayContainer container, SkUiView root, string step, List<string> problems, List<string> notes)
    {
    }
#endif
}
