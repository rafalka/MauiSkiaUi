using System.Globalization;

namespace MauiSkiaUi;

/// <summary>What the shared autocomplete logic (<see cref="SkUiAutoCompleteController"/>) needs from its control, on either layer.</summary>
internal interface ISkUiAutoCompleteControl : ISkUiAutoCompleteOwner, ISkUiExpandable
{
    /// <summary>The field's text.</summary>
    string? Text { get; }

    /// <summary>The chosen item.</summary>
    object? SelectedItem { get; }

    /// <summary>The control's <c>IsOpen</c>.</summary>
    bool IsOpen { get; }

    /// <summary>Whether a typed text that is no item's stays when the field loses focus.</summary>
    bool AllowsFreeText { get; }

    /// <summary>Whether the list may show: enabled, visible, editable, on a surface.</summary>
    bool CanOpen { get; }

    /// <summary>Whether the control has its surface's keyboard focus now (<c>IsFocused</c> still says so inside its own change after a handler moved the focus on).</summary>
    bool HasFocus { get; }

    /// <summary>Where the suggestions show: the dropdown or a sheet.</summary>
    SkUiAutoCompletePresentation SuggestionsPresentation { get; }

    /// <summary>The field's text input state: what the sheet's own field copies (placeholder, keyboard, fonts, colors).</summary>
    SkUiTextFieldModel Field { get; }

    /// <summary>Gives up keyboard focus (the sheet's field takes it).</summary>
    void ReleaseFocus();

    /// <summary>Writes the chosen text into the field, caret at the end (not as the user's edit: it asks for no suggestions).</summary>
    void WriteText(string text);

    /// <summary>Writes <c>SelectedItem</c> (as a handler value: one-way bindings keep applying).</summary>
    void WriteSelectedItem(object? item);

    /// <summary>Writes <c>IsOpen</c> (as a handler value).</summary>
    void WriteIsOpen(bool open);

    /// <summary>Raises <c>SuggestionChosen</c>.</summary>
    void RaiseSuggestionChosen(object item, string text);

    /// <summary>Asks screen readers to read <paramref name="text"/>.</summary>
    void Announce(string text, SkUiLiveRegion politeness);

    /// <summary>What screen readers read changed (expanded or collapsed).</summary>
    void InvalidateSemantics();
}

/// <summary>
/// An autocomplete's behavior on either layer: the user's typing asks the model for suggestions and the dropdown shows them (or,
/// in the sheet presentation, focusing the field opens a sheet whose own field is typed in);
/// Down, Up, Page Up / Down, Enter and Escape drive the list from the field; a choice writes the text and the item; leaving the
/// field closes the list and, without free text, keeps only an item's text. <c>IsOpen</c> follows whether the list shows (or is
/// asked to and waits for a provider).
/// </summary>
internal sealed class SkUiAutoCompleteController
{
    private readonly ISkUiAutoCompleteControl _control;
    // Writing IsOpen ourselves: its change callback is ours, not the app's.
    private bool _writingIsOpen;
    // The count last announced while the list shows (-1: none yet).
    private int _announced = -1;
    // The item the field goes back to without free text: the last one chosen or set, kept while the user's typing clears SelectedItem.
    private object? _lastItem;
    // The user's typing is clearing SelectedItem.
    private bool _clearingByEdit;
    // The user is typing in the field (since the list last closed): a changed MinimumPrefixLength applies to the text at once.
    private bool _typing;
    // The list was opened whatever the text's length (Down, the app's IsOpen): MinimumPrefixLength does not close it.
    private bool _forced;
    // The field is giving its focus up to the sheet's field: that is no leaving.
    private bool _openingSheet;

    public SkUiAutoCompleteController(ISkUiAutoCompleteControl control, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _control = control;
        Model = new SkUiAutoCompleteModel(OnSuggestions, delay);
        Dropdown = new SkUiAutoCompleteDropdown(control);
        Sheet = new SkUiAutoCompleteSheet(control, SheetTextEdited, SheetReturn, SheetDismissed, AnnounceHighlighted);
    }

    /// <summary>How the list's plain rows draw their text: the field's font and text color.</summary>
    public static SkUiPickerRowStyle RowStyleOf(SkUiTextFieldModel field) =>
        new(field.FontFamily, field.EffectiveFontSize, field.FontAttributes, field.FontAutoScalingEnabled, field.CharacterSpacing, field.TextColor);

    /// <summary>
    /// Whether suggestions that arrive show (the user typed, Down, the app opened the list); a close forgets it. The list's place among the
    /// sheets is from when it turns true.
    /// </summary>
    private bool WantsOpen
    {
        get;
        set
        {
            if (value && !field)
                Dropdown.OpenedAfter = SkUiSheetController.LastOpenedAt;
            field = value;
        }
    }

    /// <summary>What is suggested (the control copies its properties into it).</summary>
    public SkUiAutoCompleteModel Model { get; }

    /// <summary>The list.</summary>
    public SkUiAutoCompleteDropdown Dropdown { get; }

    /// <summary>The sheet presentation's sheet.</summary>
    public SkUiAutoCompleteSheet Sheet { get; }

    /// <summary>Whether the suggestions show: the dropdown, or the sheet.</summary>
    public bool IsShown => Dropdown.IsShown || Sheet.IsShown;

    /// <summary>
    /// Whether the suggestions go to a sheet: <see cref="SkUiAutoCompletePresentation.Sheet"/>, or <see cref="SkUiAutoCompletePresentation.Auto"/>
    /// on a phone; never with the control's own presenter.
    /// </summary>
    private bool UsesSheet => _control.PopupPresenter is null && _control.SuggestionsPresentation switch
    {
        SkUiAutoCompletePresentation.Sheet => true,
        SkUiAutoCompletePresentation.Auto => DefaultSkUiLook.IsPhoneDevice,
        _ => false
    };

    /// <summary>The text suggestions are for: the sheet's field while it shows, else the control's.</summary>
    private string? QueryText => Sheet.IsShown ? Sheet.Text : _control.Text;

    /// <summary>The field took keyboard focus: in the sheet presentation, the sheet opens with the field's text.</summary>
    public void Focused()
    {
        if (!UsesSheet || !_control.CanOpen)
            return;
        Sheet.EndDismissal();
        // Asked again: settling the dismissal writes the text and the item, and the app's handlers may have disabled the field
        // or moved the focus on.
        if (!Sheet.IsShown && _control is { CanOpen: true, HasFocus: true })
            OpenSheet(force: false);
    }

    /// <summary>
    /// Opens the sheet: the field gives up its focus first (so the sheet does not hand it back when it closes, which would open it
    /// again), and the sheet's field takes it; suggestions show for the text as typing would (<paramref name="force"/>: at any length).
    /// </summary>
    private void OpenSheet(bool force)
    {
        var hadFocus = _control.HasFocus;
        _openingSheet = true;
        try
        {
            _control.ReleaseFocus();
        }
        finally
        {
            _openingSheet = false;
        }
        if (!Sheet.Open(_control.Text, _control.Field, fromFocus: hadFocus))
            return;
        WantsOpen = true;
        _typing = !force;
        _forced = force;
        SetIsOpen(true);
        Model.Query(Sheet.Text, force);
    }

    /// <summary>The user edited the sheet's field: suggestions for its text.</summary>
    private void SheetTextEdited(string text)
    {
        _typing = true;
        _forced = false;
        WantsOpen = true;
        Model.Query(text);
    }

    /// <summary>The sheet's return key: chooses the highlighted suggestion, else closes the sheet as a dismissal does.</summary>
    private void SheetReturn()
    {
        if (Sheet.HighlightedSuggestion is { } highlighted)
            Choose(highlighted);
        else
            SheetDismissed(Sheet.Text ?? string.Empty);
    }

    /// <summary>
    /// The sheet closed without a choice (the scrim, a drag, Back, Escape, the return key) with <paramref name="text"/> in its field:
    /// with free text the field takes it (and lets go of an item that is not its); without, only an item's text, else the field
    /// keeps the text it had.
    /// </summary>
    private void SheetDismissed(string text)
    {
        var suggestions = Model.Suggestions;
        Close();
        if (text == (_control.Text ?? string.Empty))
            return;
        if (_control.AllowsFreeText)
        {
            _control.WriteText(text);
            if (_control.SelectedItem is { } selected && Model.Display(selected) != text)
                LetGoOfSelectedItem();
            return;
        }
        if ((SkUiAutoCompleteModel.ItemWithText(Model.Items, text, Model.Display)
                ?? SkUiAutoCompleteModel.ItemWithText(suggestions.Select(static suggestion => suggestion.Item), text, Model.Display)) is { } item)
        {
            _control.WriteText(Model.Display(item));
            _control.WriteSelectedItem(item);
        }
    }

    /// <summary>Clears <c>SelectedItem</c> as the user's typing does: the item stays the one the field goes back to without free text.</summary>
    private void LetGoOfSelectedItem()
    {
        _clearingByEdit = true;
        try
        {
            _control.WriteSelectedItem(null);
        }
        finally
        {
            _clearingByEdit = false;
        }
    }

    /// <summary>The user edited the text: a chosen item the text no longer shows is let go of, and suggestions are asked for.</summary>
    public void TextEdited()
    {
        if (_control.SelectedItem is { } selected && Model.Display(selected) != (_control.Text ?? string.Empty))
            LetGoOfSelectedItem();
        if (!_control.CanOpen)
            return;
        if (UsesSheet)
        {
            // The field was typed in without the sheet (it had focus when the presentation changed): the sheet takes over.
            if (!Sheet.IsShown)
                OpenSheet(force: false);
            return;
        }
        _typing = true;
        _forced = false;
        QueryTyped();
    }

    /// <summary>
    /// <c>MinimumPrefixLength</c> changed: while the user types (or the list shows for what they typed), the text is asked for again, so
    /// a raised minimum closes the list and a lowered one opens it.
    /// </summary>
    public void MinimumPrefixLengthChanged()
    {
        if (_forced || !(_typing || WantsOpen) || !_control.CanOpen)
            return;
        QueryTyped();
    }

    /// <summary>
    /// Suggests for the typed text; <c>IsOpen</c> turns true at once while a provider is asked (as <see cref="Open"/> does), so the app
    /// sees the list as open while its answer is awaited, and setting <c>IsOpen</c> false cancels it.
    /// </summary>
    private void QueryTyped()
    {
        WantsOpen = true;
        Dropdown.FollowSheets();
        Model.Query(QueryText);
        if (WantsOpen && Model.IsQuerying)
            SetIsOpen(true);
    }

    /// <summary>Opens the list for the current text, whatever its length (Down, the app's <c>IsOpen</c>).</summary>
    public void Open()
    {
        if (!_control.CanOpen)
        {
            SetIsOpen(false);
            return;
        }
        if (UsesSheet)
        {
            if (Sheet.IsShown)
                Model.Query(Sheet.Text, force: true);
            else
                OpenSheet(force: true);
            return;
        }
        WantsOpen = true;
        _forced = true;
        Dropdown.FollowSheets();
        SetIsOpen(true);
        Model.Query(_control.Text, force: true);
    }

    /// <summary>
    /// A screen reader's expand or collapse: the field takes the focus (the list closes as it loses it) and the list opens as with Down,
    /// or it closes, also while a provider is still asked; returns whether it was done (not with nothing to suggest, or when it is so already).
    /// </summary>
    public bool SetExpanded(bool expanded)
    {
        if (expanded == (WantsOpen || IsShown))
            return false;
        if (!expanded)
        {
            Close();
            return true;
        }
        if (!_control.CanOpen)
            return false;
        _control.Field.Activate();
        // The app may have moved the focus on: the list closes as the field loses it, so it does not open without it (a sheet took it itself).
        if (!_control.HasFocus && !Sheet.IsShown)
            return false;
        Open();
        return _control.IsOpen;
    }

    /// <summary>Closes the list and drops a pending answer.</summary>
    public void Close()
    {
        WantsOpen = false;
        _typing = false;
        _forced = false;
        _announced = -1;
        Model.Clear();
        Dropdown.Close();
        Sheet.Close();
        SetIsOpen(false);
    }

    /// <summary>The control's <c>IsOpen</c> changed: the app's change opens or closes the list.</summary>
    public void IsOpenChanged(bool open)
    {
        if (_writingIsOpen || open == (WantsOpen || IsShown))
            return;
        if (open)
            Open();
        else
            Close();
    }

    /// <summary>The list's options changed while it shows (the items, the filter): the current text is asked for again.</summary>
    public void Refresh()
    {
        if (WantsOpen)
            Model.Query(QueryText, force: true);
    }

    /// <summary>The list's look changed while it shows (template, highlight): it opens again with the same suggestions.</summary>
    public void Rebuild()
    {
        if (Sheet.IsShown)
        {
            Sheet.Rebuild(Model.Suggestions);
            return;
        }
        if (!Dropdown.IsShown)
            return;
        Dropdown.Close();
        Show(Model.Suggestions);
    }

    /// <summary>
    /// <c>SelectedItem</c> changed: an item is what the field goes back to without free text, and the field shows it (an item the app
    /// or a binding set; the control's own writes set the text first); <c>null</c> set by the app (not typing) forgets it and leaves
    /// the text.
    /// </summary>
    public void SelectedItemChanged(object? item)
    {
        if (item is not null || !_clearingByEdit)
            _lastItem = item;
        ShowSelectedItem();
    }

    /// <summary>How items show changed: the field shows the selected item's new text.</summary>
    public void DisplayChanged() => ShowSelectedItem();

    private void ShowSelectedItem()
    {
        if (_control.SelectedItem is { } item && Model.Display(item) is var text && text != (_control.Text ?? string.Empty))
            _control.WriteText(text);
    }

    /// <summary>The field lost focus: the list closes and, without free text, only an item's text stays.</summary>
    public void Unfocused()
    {
        // Giving focus to the sheet's field, or the sheet shows: leaving is closing the sheet.
        if (_openingSheet || Sheet.IsShown)
            return;
        // A provider's items are not in Items: an exact match among the last suggestions (a provider's answer) counts too.
        var suggestions = Model.Suggestions;
        Close();
        if (_control.AllowsFreeText)
            return;
        var text = _control.Text ?? string.Empty;
        var selected = _control.SelectedItem ?? _lastItem;
        if (selected is not null && Model.Display(selected) == text)
        {
            _control.WriteSelectedItem(selected);
            return;
        }
        if ((SkUiAutoCompleteModel.ItemWithText(Model.Items, text, Model.Display)
                ?? SkUiAutoCompleteModel.ItemWithText(suggestions.Select(static suggestion => suggestion.Item), text, Model.Display)) is { } item)
        {
            _control.WriteText(Model.Display(item));
            _control.WriteSelectedItem(item);
        }
        else
        {
            _control.WriteText(selected is null ? string.Empty : Model.Display(selected));
            _control.WriteSelectedItem(selected);
        }
    }

    /// <summary>The user chose <paramref name="suggestion"/>: the field takes its text, <c>SelectedItem</c> its item; the list closes.</summary>
    public void Choose(SkUiAutoCompleteSuggestion suggestion)
    {
        Close();
        _control.WriteText(suggestion.Text);
        _control.WriteSelectedItem(suggestion.Item);
        _control.RaiseSuggestionChosen(suggestion.Item, suggestion.Text);
    }

    /// <summary>The list went away without the control (a press outside it, a presenter's dismissal).</summary>
    public void DropdownClosed() => Close();

    /// <summary>The field's return key: chooses the highlighted suggestion (<c>true</c>: used, not the entry's <c>Completed</c>), else closes the list.</summary>
    public bool Return()
    {
        if (Dropdown.HighlightedSuggestion is { } highlighted)
        {
            Choose(highlighted);
            return true;
        }
        if (WantsOpen || Dropdown.IsShown)
            Close();
        return false;
    }

    /// <summary>A key on the focused field, before the field: the list's keys; <c>true</c>: used.</summary>
    public bool OnKeyDown(in SkUiKeyEvent key)
    {
        if (key.Modifiers != SkUiKeyModifiers.None)
            return false;
        switch (key.Key)
        {
            case SkUiKey.Down when !Dropdown.IsShown:
                Open();
                return true;
            case SkUiKey.Down:
                return MoveHighlight(1);
            case SkUiKey.Up:
                return MoveHighlight(-1);
            case SkUiKey.PageDown:
                return MoveHighlight(Dropdown.PageRows);
            case SkUiKey.PageUp:
                return MoveHighlight(-Dropdown.PageRows);
            case SkUiKey.Escape when WantsOpen || Dropdown.IsShown:
                Close();
                return true;
            default:
                return false;
        }
    }

    private bool MoveHighlight(int rows)
    {
        var from = Dropdown.Highlighted;
        if (!Dropdown.MoveHighlight(rows))
            return false;
        if (Dropdown.Highlighted != from)
            AnnounceHighlighted(Dropdown.HighlightedSuggestion);
        return true;
    }

    /// <summary>
    /// The keys moved the highlight to <paramref name="suggestion"/> (<c>null</c>: to none): screen readers hear it, as the field keeps the
    /// focus they follow. At once, not after the one before it: the arrows can be faster than the reading.
    /// </summary>
    private void AnnounceHighlighted(SkUiAutoCompleteSuggestion? suggestion)
    {
        if (suggestion is { Text: { Length: > 0 } text })
            _control.Announce(text, SkUiLiveRegion.Assertive);
    }

    private void OnSuggestions()
    {
        if (Sheet.IsShown)
        {
            // The sheet stays open with no suggestions (the field is still typed in).
            Sheet.Show(Model.Suggestions);
            Announce(Model.Suggestions.Count);
            return;
        }
        if (WantsOpen)
            Show(Model.Suggestions);
    }

    private void Show(IReadOnlyList<SkUiAutoCompleteSuggestion> suggestions)
    {
        var shown = suggestions.Count > 0 && _control.CanOpen && Dropdown.Show(suggestions);
        if (!shown)
        {
            Dropdown.Close();
            WantsOpen = false;
            _announced = -1;
            SetIsOpen(false);
            return;
        }
        SetIsOpen(true);
        Announce(suggestions.Count);
    }

    /// <summary>Screen readers hear how many suggestions show, once per count.</summary>
    private void Announce(int count)
    {
        if (count == _announced)
            return;
        _announced = count;
        if (count == 0)
            return;
        var strings = SkUiStrings.Current;
        _control.Announce(count == 1 ? strings.OneSuggestionText : string.Format(CultureInfo.CurrentCulture, strings.SuggestionsCountFormat, count), SkUiLiveRegion.Polite);
    }

    private void SetIsOpen(bool open)
    {
        if (_control.IsOpen != open)
        {
            _writingIsOpen = true;
            try
            {
                _control.WriteIsOpen(open);
            }
            finally
            {
                _writingIsOpen = false;
            }
        }
        _control.InvalidateSemantics();
    }
}
