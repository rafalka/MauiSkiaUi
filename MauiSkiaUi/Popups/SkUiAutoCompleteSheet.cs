namespace MauiSkiaUi;

/// <summary>
/// An autocomplete's sheet presentation (<see cref="SkUiAutoCompletePresentation.Sheet"/>): a modal <see cref="SkUiSheet"/> at full
/// height on the field's surface overlay, with a field of its own at its top (the control's text, placeholder, keyboard, fonts and
/// colors; focused) and the suggestion list under it, which ends above the soft keyboard. Both layers use it: the list is the dropdown's drawn list. The control's field keeps its text while the sheet shows; the controller writes back on a
/// choice or when the sheet is dismissed.
/// </summary>
/// <param name="owner">The control.</param>
/// <param name="edited">The user edited the sheet's field (its text).</param>
/// <param name="returned">The return key in the sheet's field.</param>
/// <param name="dismissed">The user closed the sheet without a choice (the scrim, a drag, Back, Escape), with the field's text.</param>
/// <param name="highlightMoved">The keys moved the highlight, to this suggestion (<c>null</c>: to none).</param>
internal sealed class SkUiAutoCompleteSheet(
    ISkUiAutoCompleteOwner owner, Action<string> edited, Action returned, Action<string> dismissed, Action<SkUiAutoCompleteSuggestion?> highlightMoved)
{
    private SkUiSheet? _sheet;
    private SkUiEntry? _field;
    private SkUiAutoCompletePopup? _list;
    private SkUiView? _root;
    private SkUiGrid? _content;
    private SkUiFocusManager? _focus;

    /// <summary>Whether the sheet shows (or opens).</summary>
    public bool IsShown => _sheet is not null;

    /// <summary>The sheet while it shows (tests).</summary>
    internal SkUiSheet? View => _sheet;

    /// <summary>The sheet's field while it shows (tests).</summary>
    internal SkUiEntry? Field => _field;

    /// <summary>The list while the sheet shows (tests).</summary>
    internal SkUiAutoCompletePopup? List => _list;

    /// <summary>The sheet's field's text while it shows.</summary>
    public string? Text => _field?.Text;

    /// <summary>The highlighted suggestion, if any.</summary>
    public SkUiAutoCompleteSuggestion? HighlightedSuggestion => _list?.HighlightedSuggestion;

    /// <summary>
    /// Opens the sheet with <paramref name="text"/> in its field, styled as <paramref name="style"/> (the control's field), and focuses
    /// that field. Returns whether it shows (not on a surface: it cannot; nor when an app's focus handler closed it meanwhile).
    /// </summary>
    /// <param name="text">The control's text.</param>
    /// <param name="style">The control's field.</param>
    /// <param name="fromFocus">The control had the focus and let go of it for the sheet: it goes back to nothing as the sheet closes.</param>
    public bool Open(string? text, SkUiTextFieldModel style, bool fromFocus)
    {
        if (_sheet is not null)
            return true;
        if (SkUiDiagnostics.GetSurfaceRoot(owner.Node) is not { } root)
            return false;
        _root = root;
        SkUiSheet sheet;
        using (SkUiPopupParts.EnterOpener(owner.Node))
            sheet = _sheet = Build(text, style);
        var controller = ((ISkUiSheetPane)sheet).SheetController;
        controller.Leaving = OnLeaving;
        controller.ReturnsNoFocus = fromFocus;
        root.SurfaceOverlay.Add(sheet);
        sheet.IsOpen = true;
        _focus = root.FocusManager;
        _focus.KeyboardTopChanged += KeepAboveKeyboard;
        root.SizeChanged += OnRootSizeChanged;
        KeepAboveKeyboard();
        // The modal pane now, not only once it is laid out: in a control that is inside another modal sheet, that one would keep the focus
        // from this one's field until then.
        controller.EnsureModal(_field);
        // What had the focus lost it: the app's handler may have closed the sheet (its IsOpen, the control disabled).
        return ReferenceEquals(_sheet, sheet);
    }

    private void OnRootSizeChanged(object? sender, EventArgs args) => KeepAboveKeyboard();

    /// <summary>
    /// Ends the list where the soft keyboard begins: the full-height sheet reaches the surface's bottom, its content the window's
    /// inset there (the sheet keeps that clear itself).
    /// </summary>
    private void KeepAboveKeyboard()
    {
        if (_content is not { } content || _root is not { } root || _focus is not { } focus)
            return;
        var covered = Math.Max(0, root.Height - focus.CoveringKeyboardTop - root.SurfaceWindowInsets.Bottom);
        // Exact: the same cover keeps the layout.
        if (content.Padding.Bottom != covered)
            content.Padding = new Thickness(0, 0, 0, covered);
    }

    /// <summary>The sheet with its field and list, in the look and color scheme of the field it opens for (the scope it runs in).</summary>
    private SkUiSheet Build(string? text, SkUiTextFieldModel style)
    {
        var field = _field = new SkUiEntry
        {
            Text = text ?? string.Empty,
            Placeholder = style.Placeholder,
            Label = style.Label,
            LabelMode = style.LabelMode,
            LabelColor = style.LabelColor,
            ShowsCharacterCount = style.ShowsCharacterCount,
            Keyboard = style.Keyboard,
            FontAttributes = style.FontAttributes,
            FontAutoScalingEnabled = style.FontAutoScalingEnabled,
            CharacterSpacing = style.CharacterSpacing,
            IsSpellCheckEnabled = style.IsSpellCheckEnabled,
            IsTextPredictionEnabled = style.IsTextPredictionEnabled,
            ReturnType = style.ReturnType,
            HorizontalTextAlignment = style.HorizontalTextAlignment,
            VerticalTextAlignment = style.VerticalTextAlignment,
            PlaceholderFontFamily = style.PlaceholderFontFamily,
            PlaceholderFontAttributes = style.PlaceholderFontAttributes,
            CaretColor = style.CaretColor,
            SelectionColor = style.SelectionColor,
            FontFeatures = style.FontFeatures,
            SelectsAllOnFocus = style.SelectsAllOnFocus,
            ShrinkToFit = style.ShrinkToFit,
            MinimumFontScale = style.MinimumFontScale,
            // What limits input: the sheet's text becomes the control's, which would cut it.
            MaxLength = style.Editor.MaxLength,
            FlowDirection = owner.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            Margin = new Thickness(16, 0, 16, 8)
        };
        if (style.FontFamily is { } family)
            field.FontFamily = family;
        if (!double.IsNaN(style.FontSize))
            field.FontSize = style.FontSize;
        if (style.TextColor is { } textColor)
            field.TextColor = textColor;
        if (style.PlaceholderColor is { } placeholderColor)
            field.PlaceholderColor = placeholderColor;
        if (style.Editor.Formatters is { Count: > 0 } formatters)
            field.SetInputFormatters(formatters);
        field.CursorPosition = field.Text.Length;
        field.TextChanged += OnTextChanged;
        field.Completed += OnCompleted;
        field.KeyPreview = OnPreviewKey;
        var list = _list = NewList();
        var content = _content = new SkUiGrid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }
        };
        content.Add(field, 0, 0);
        content.Add(list, 0, 1);
        var sheet = new SkUiSheet
        {
            Content = content,
            Detents = [SkUiSheetDetent.Fraction(1)],
            AutomationId = "SkUiAutoCompleteSheet"
        };
        SkUiPopupParts.TakeOpenersLook(sheet);
        return sheet;
    }

    private SkUiAutoCompletePopup NewList() =>
        new(owner.RowStyle, owner.ItemTemplate, owner.HighlightsMatch, owner.IsRightToLeft, owner.Choose, inSheet: true);

    /// <summary>Shows <paramref name="suggestions"/> in the list (none: an empty list; the sheet stays).</summary>
    public void Show(IReadOnlyList<SkUiAutoCompleteSuggestion> suggestions) => _list?.Show(suggestions);

    /// <summary>The rows' look changed (template, highlight): a new list with the same suggestions.</summary>
    public void Rebuild(IReadOnlyList<SkUiAutoCompleteSuggestion> suggestions)
    {
        if (_list is not { } old || old.Parent is not SkUiGrid content)
            return;
        SkUiAutoCompletePopup list;
        using (SkUiPopupParts.EnterOpener(content)) // what the sheet opened with
            list = _list = NewList();
        content.Remove(old);
        old.Release();
        content.Add(list, 0, 1);
        list.Show(suggestions);
    }

    /// <summary>Closes the sheet (the control's call: a choice, the control's <c>IsOpen</c>, disabled, detached); reports nothing.</summary>
    public void Close()
    {
        if (_sheet is not { } sheet)
            return;
        var closing = Forget(sheet);
        if (closing.Root.HasLiveSurface && sheet.IsOpen)
        {
            // It leaves the overlay once its closing motion ends; a sheet opened meanwhile is another one, with its own parts.
            sheet.Closed += closing.Remove;
            sheet.IsOpen = false;
        }
        else
            closing.Remove(sheet, EventArgs.Empty);
    }

    /// <summary>The user closed the sheet: the controller decides what the field keeps, before the focus goes back to what had it.</summary>
    private void OnLeaving()
    {
        if (_sheet is not { } sheet)
            return;
        var text = _field?.Text ?? string.Empty;
        sheet.Closed += Forget(sheet).Remove;
        dismissed(text);
    }

    /// <summary>
    /// The user closed the sheet and it is still on its way out: that counts as done now, so what the field keeps is settled before it
    /// opens a new one. The closing sheet leaves by itself.
    /// </summary>
    public void EndDismissal()
    {
        if (_sheet is not ISkUiSheetPane { SheetController.IsClosing: true })
            return;
        var sheet = _sheet;
        var text = _field?.Text ?? string.Empty;
        sheet.Closed += Forget(sheet).Remove;
        sheet.IsOpen = false; // flung away, it could still come back, with nothing left that holds it
        dismissed(text);
    }

    /// <summary>Lets go of the sheet's field and events; returns what takes the closed sheet off its overlay and releases its list.</summary>
    private Closing Forget(SkUiSheet sheet)
    {
        ((ISkUiSheetPane)sheet).SheetController.Leaving = null;
        if (_field is { } field)
        {
            field.TextChanged -= OnTextChanged;
            field.Completed -= OnCompleted;
            field.KeyPreview = null;
            _focus?.Unfocus(field); // not field.Unfocus(): MAUI skips that while the field is only about to be told of its focus
        }
        if (_focus is not null)
            _focus.KeyboardTopChanged -= KeepAboveKeyboard;
        _root!.SizeChanged -= OnRootSizeChanged;
        var closing = new Closing(_root, _list);
        _sheet = null;
        _field = null;
        _list = null;
        _root = null;
        _content = null;
        _focus = null;
        return closing;
    }

    /// <summary>A closed (or closing) sheet's surface and list: each sheet leaves with its own, whatever opened since.</summary>
    private sealed class Closing(SkUiView root, SkUiAutoCompletePopup? list)
    {
        public SkUiView Root => root;

        public void Remove(object? sender, EventArgs args)
        {
            if (sender is not SkUiSheet sheet)
                return;
            sheet.Closed -= Remove;
            root.SurfaceOverlay.Remove(sheet);
            list?.Release();
        }
    }

    private void OnTextChanged(object? sender, TextChangedEventArgs args)
    {
        if (ReferenceEquals(sender, _field))
            edited(args.NewTextValue ?? string.Empty);
    }

    private void OnCompleted(object? sender, EventArgs args) => returned();

    /// <summary>The list's keys on the sheet's field: Down, Up, Page Down and Page Up move the highlight.</summary>
    private bool OnPreviewKey(in SkUiKeyEvent key)
    {
        if (key.Modifiers != SkUiKeyModifiers.None || _list is not { Count: > 0 } list)
            return false;
        var rows = key.Key switch
        {
            SkUiKey.Down => 1,
            SkUiKey.Up => -1,
            SkUiKey.PageDown => PageRows(list),
            SkUiKey.PageUp => -PageRows(list),
            _ => 0
        };
        if (rows == 0)
            return false;
        var from = list.Highlighted;
        list.Highlight(Math.Clamp(from < 0 && rows > 0 ? rows - 1 : from + rows, -1, list.Count - 1));
        if (list.Highlighted != from)
            highlightMoved(list.HighlightedSuggestion);
        return true;
    }

    private static int PageRows(SkUiAutoCompletePopup list) =>
        list.Height > 0 ? Math.Max(1, (int)(list.Height / list.EffectiveLook.PopupItemHeight) - 1) : 1;
}
