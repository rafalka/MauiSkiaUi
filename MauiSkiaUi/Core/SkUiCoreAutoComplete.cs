using System.Collections;
using MauiSkiaUi.Rendering;

namespace MauiSkiaUi.Core;

/// <summary>
/// An entry that suggests as the user types, on the Core layer (the twin of <see cref="SkUiAutoComplete"/>, on the same logic and
/// list): the items of <see cref="ItemsSource"/> that match the text (<see cref="FilterMode"/>), or what
/// <see cref="SuggestionsProvider"/> answers, in a drawn list under the field on its host's surface. A tap on a suggestion or Enter on
/// the highlighted one writes its text and sets <see cref="SelectedItem"/>. Fluent <c>Set*</c> setters and
/// <see cref="System.ComponentModel.INotifyPropertyChanged"/>.
/// </summary>
public class SkUiCoreAutoComplete : SkUiCoreEntry, ISkUiAutoCompleteControl
{
    private IEnumerable? _itemsSource;
    private Func<object?, string>? _itemDisplay;
    private SkUiAutoCompleteFilterMode _filterMode;
    private Func<object, string, bool>? _filter;
    private Func<string, CancellationToken, Task<IReadOnlyList<object>>>? _suggestionsProvider;
    private int _minimumPrefixLength = 1;
    private int _debounceMilliseconds = 150;
    private int _maxSuggestions = 8;
    private bool _highlightsMatch = true;
    private object? _selectedItem;
    private bool _allowsFreeText = true;
    private bool _isOpen;
    private ISkUiPopupPresenter? _popupPresenter;
    private SkUiAutoCompletePresentation _suggestionsPresentation;

    /// <summary>Creates an empty autocomplete.</summary>
    public SkUiCoreAutoComplete()
    {
        Controller = new SkUiAutoCompleteController(this);
        KeyPreview = OnPreviewKey;
        Unfocused += (_, _) => Controller.Unfocused();
        Focused += (_, _) => Controller.Focused();
    }

    /// <summary>The shared logic.</summary>
    internal SkUiAutoCompleteController Controller { get; }

    /// <summary>The sheet (tests).</summary>
    internal SkUiAutoCompleteSheet Sheet => Controller.Sheet;

    /// <summary>The list (tests).</summary>
    internal SkUiAutoCompleteDropdown Dropdown => Controller.Dropdown;

    #region Properties

    /// <summary>The items to suggest from (see <c>SkUiAutoComplete.ItemsSource</c>), each shown as its <see cref="ItemDisplay"/>, else <c>ToString()</c>.</summary>
    public IEnumerable? ItemsSource { get => _itemsSource; set => SetItemsSource(value); }

    /// <summary>The text of each item, matched and shown; <c>null</c> (default): <c>ToString()</c>.</summary>
    public Func<object?, string>? ItemDisplay { get => _itemDisplay; set => SetItemDisplay(value); }

    /// <summary>Which items match the text (default <see cref="SkUiAutoCompleteFilterMode.StartsWith"/>).</summary>
    public SkUiAutoCompleteFilterMode FilterMode { get => _filterMode; set => SetFilterMode(value); }

    /// <summary>For <see cref="SkUiAutoCompleteFilterMode.Custom"/>: whether an item (first argument) matches the text (second).</summary>
    public Func<object, string, bool>? Filter { get => _filter; set => SetFilter(value); }

    /// <summary>Answers the suggestions for a text, in place of filtering <see cref="ItemsSource"/> (see <c>SkUiAutoComplete.SuggestionsProvider</c>).</summary>
    public Func<string, CancellationToken, Task<IReadOnlyList<object>>>? SuggestionsProvider { get => _suggestionsProvider; set => SetSuggestionsProvider(value); }

    /// <summary>How long the text must be before typing suggests (default 1; 0: an empty field too). Down suggests at any length.</summary>
    public int MinimumPrefixLength { get => _minimumPrefixLength; set => SetMinimumPrefixLength(value); }

    /// <summary>How long after the last keystroke <see cref="SuggestionsProvider"/> is asked, in milliseconds (default 150).</summary>
    public int DebounceMilliseconds { get => _debounceMilliseconds; set => SetDebounceMilliseconds(value); }

    /// <summary>The most suggestions shown (default 8; at least 1).</summary>
    public int MaxSuggestions { get => _maxSuggestions; set => SetMaxSuggestions(value); }

    /// <summary>Whether rows draw the part of the text that matched bold (default <c>true</c>).</summary>
    public bool HighlightsMatch { get => _highlightsMatch; set => SetHighlightsMatch(value); }

    /// <summary>The chosen item: set by a choice, cleared once the user's typing no longer shows its text.</summary>
    public object? SelectedItem { get => _selectedItem; set => SetSelectedItem(value); }

    /// <summary>Whether the field keeps any typed text (default <c>true</c>; see <c>SkUiAutoComplete.AllowsFreeText</c>).</summary>
    public bool AllowsFreeText { get => _allowsFreeText; set => SetAllowsFreeText(value); }

    /// <summary>Whether the list shows, or waits for the provider: <c>true</c> suggests for the current text, <c>false</c> closes it.</summary>
    public bool IsOpen { get => _isOpen; set => SetIsOpen(value); }

    /// <summary>The presenter that shows the list (default <c>null</c>: drawn on the host's surface); it must leave keyboard focus with the field.</summary>
    public ISkUiPopupPresenter? PopupPresenter { get => _popupPresenter; set => SetPopupPresenter(value); }

    /// <summary>Where the suggestions show (default <see cref="SkUiAutoCompletePresentation.Dropdown"/>; see <see cref="SkUiAutoComplete.SuggestionsPresentation"/>).</summary>
    public SkUiAutoCompletePresentation SuggestionsPresentation { get => _suggestionsPresentation; set => SetSuggestionsPresentation(value); }

    /// <summary>Raised when the user chose a suggestion, after the text and <see cref="SelectedItem"/> took it.</summary>
    public event EventHandler<SkUiSuggestionChosenEventArgs>? SuggestionChosen;

    #endregion

    #region Setters

    /// <summary>Sets <see cref="ItemsSource"/>.</summary>
    public SkUiCoreAutoComplete SetItemsSource(IEnumerable? value)
    {
        if (SetProperty(ref _itemsSource, value, nameof(ItemsSource)))
            OnModelChanged(model => model.Items = value);
        return this;
    }

    /// <summary>Sets <see cref="ItemDisplay"/>.</summary>
    public SkUiCoreAutoComplete SetItemDisplay(Func<object?, string>? value)
    {
        if (SetProperty(ref _itemDisplay, value, nameof(ItemDisplay)))
        {
            OnModelChanged(model => model.Display = value is null ? SkUiAutoCompleteModel.DefaultDisplay : item => value(item) ?? string.Empty);
            Controller.DisplayChanged();
        }
        return this;
    }

    /// <summary>Sets <see cref="FilterMode"/>; throws for an undefined value.</summary>
    public SkUiCoreAutoComplete SetFilterMode(SkUiAutoCompleteFilterMode value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (SetProperty(ref _filterMode, value, nameof(FilterMode)))
            OnModelChanged(model => model.FilterMode = value);
        return this;
    }

    /// <summary>Sets <see cref="Filter"/>.</summary>
    public SkUiCoreAutoComplete SetFilter(Func<object, string, bool>? value)
    {
        if (SetProperty(ref _filter, value, nameof(Filter)))
            OnModelChanged(model => model.Filter = value);
        return this;
    }

    /// <summary>Sets <see cref="SuggestionsProvider"/>.</summary>
    public SkUiCoreAutoComplete SetSuggestionsProvider(Func<string, CancellationToken, Task<IReadOnlyList<object>>>? value)
    {
        if (SetProperty(ref _suggestionsProvider, value, nameof(SuggestionsProvider)))
            OnModelChanged(model => model.Provider = value);
        return this;
    }

    /// <summary>Sets <see cref="MinimumPrefixLength"/>; throws when negative.</summary>
    public SkUiCoreAutoComplete SetMinimumPrefixLength(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        if (SetProperty(ref _minimumPrefixLength, value, nameof(MinimumPrefixLength)))
        {
            Controller.Model.MinimumPrefixLength = value;
            Controller.MinimumPrefixLengthChanged();
        }
        return this;
    }

    /// <summary>Sets <see cref="DebounceMilliseconds"/>; throws when negative.</summary>
    public SkUiCoreAutoComplete SetDebounceMilliseconds(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        if (SetProperty(ref _debounceMilliseconds, value, nameof(DebounceMilliseconds)))
            Controller.Model.DebounceMilliseconds = value;
        return this;
    }

    /// <summary>Sets <see cref="MaxSuggestions"/>; throws when less than 1.</summary>
    public SkUiCoreAutoComplete SetMaxSuggestions(int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
        if (SetProperty(ref _maxSuggestions, value, nameof(MaxSuggestions)))
            OnModelChanged(model => model.MaxSuggestions = value);
        return this;
    }

    /// <summary>Sets <see cref="HighlightsMatch"/>.</summary>
    public SkUiCoreAutoComplete SetHighlightsMatch(bool value)
    {
        if (SetProperty(ref _highlightsMatch, value, nameof(HighlightsMatch)))
            Controller.Rebuild();
        return this;
    }

    /// <summary>Sets <see cref="SelectedItem"/>.</summary>
    public SkUiCoreAutoComplete SetSelectedItem(object? value)
    {
        if (SetProperty(ref _selectedItem, value, nameof(SelectedItem)))
            Controller.SelectedItemChanged(value);
        return this;
    }

    /// <summary>Sets <see cref="AllowsFreeText"/>.</summary>
    public SkUiCoreAutoComplete SetAllowsFreeText(bool value)
    {
        SetProperty(ref _allowsFreeText, value, nameof(AllowsFreeText));
        return this;
    }

    /// <summary>Sets <see cref="IsOpen"/> (opens or closes the list).</summary>
    public SkUiCoreAutoComplete SetIsOpen(bool value)
    {
        if (SetProperty(ref _isOpen, value, nameof(IsOpen)))
            Controller.IsOpenChanged(value);
        return this;
    }

    /// <summary>Sets <see cref="SuggestionsPresentation"/> (closes the list or sheet); throws for an undefined value.</summary>
    public SkUiCoreAutoComplete SetSuggestionsPresentation(SkUiAutoCompletePresentation value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        if (SetProperty(ref _suggestionsPresentation, value, nameof(SuggestionsPresentation)))
            Controller.Close();
        return this;
    }

    /// <summary>Sets <see cref="PopupPresenter"/>.</summary>
    public SkUiCoreAutoComplete SetPopupPresenter(ISkUiPopupPresenter? value)
    {
        SetProperty(ref _popupPresenter, value, nameof(PopupPresenter));
        return this;
    }

    #endregion

    private void OnModelChanged(Action<SkUiAutoCompleteModel> apply)
    {
        apply(Controller.Model);
        Controller.Refresh();
    }

    private bool OnPreviewKey(in SkUiKeyEvent key) => Controller.OnKeyDown(key);

    /// <inheritdoc />
    private protected override void OnTextEdited()
    {
        base.OnTextEdited();
        Controller.TextEdited();
    }

    /// <inheritdoc />
    private protected override void OnReturnPressed()
    {
        if (!Controller.Return())
            base.OnReturnPressed();
    }

    /// <inheritdoc />
    private protected override void ApplyReadOnly(bool value)
    {
        base.ApplyReadOnly(value);
        if (value)
            Controller.Close();
    }

    /// <inheritdoc />
    protected override void OnIsEnabledChanged()
    {
        base.OnIsEnabledChanged();
        if (!IsEnabled)
            Controller.Close();
    }

    /// <inheritdoc />
    protected override void OnIsVisibleChanged()
    {
        base.OnIsVisibleChanged();
        if (!IsVisible)
            Controller.Close();
    }

    /// <inheritdoc />
    protected override void OnAnimationRootChanged(bool subtreeDetached = false)
    {
        base.OnAnimationRootChanged(subtreeDetached);
        if (subtreeDetached || SkUiDiagnostics.GetSurfaceRoot(this) is null)
            Controller.Close();
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        info.IsExpanded = Controller.IsShown;
    }

    #region ISkUiAutoCompleteControl

    ISkUiRenderable ISkUiAutoCompleteOwner.Node => this;

    bool ISkUiAutoCompleteOwner.IsRightToLeft => IsRightToLeft;

    SkUiPickerRowStyle ISkUiAutoCompleteOwner.RowStyle => SkUiAutoCompleteController.RowStyleOf(Model);

    DataTemplate? ISkUiAutoCompleteOwner.ItemTemplate => null;

    void ISkUiAutoCompleteOwner.Choose(SkUiAutoCompleteSuggestion suggestion) => Controller.Choose(suggestion);

    void ISkUiAutoCompleteOwner.DropdownClosed() => Controller.DropdownClosed();

    bool ISkUiAutoCompleteControl.CanOpen => IsEnabled && IsVisible && !IsReadOnly && SkUiDiagnostics.GetSurfaceRoot(this) is not null;

    bool ISkUiAutoCompleteControl.HasFocus => ReferenceEquals(SkUiDiagnostics.GetSurfaceRoot(this)?.FocusManagerIfCreated?.Focused, this);

    void ISkUiAutoCompleteControl.WriteText(string text) => SetText(text);

    void ISkUiAutoCompleteControl.WriteSelectedItem(object? item) => SetSelectedItem(item);

    void ISkUiAutoCompleteControl.WriteIsOpen(bool open)
    {
        // The controller's own change: no call back into it.
        if (_isOpen != open)
            SetProperty(ref _isOpen, open, nameof(IsOpen));
    }

    SkUiTextFieldModel ISkUiAutoCompleteControl.Field => Model;

    void ISkUiAutoCompleteControl.ReleaseFocus() => Unfocus();

    void ISkUiAutoCompleteControl.RaiseSuggestionChosen(object item, string text) => SuggestionChosen?.Invoke(this, new SkUiSuggestionChosenEventArgs(item, text));

    void ISkUiAutoCompleteControl.Announce(string text, SkUiLiveRegion politeness) => SkUiAccessibility.Announce(this, text, politeness);

    void ISkUiAutoCompleteControl.InvalidateSemantics() => InvalidateSemantics();

    bool ISkUiExpandable.SetExpanded(bool expanded) => Controller.SetExpanded(expanded);

    #endregion
}
