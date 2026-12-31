using System.Collections;
using System.Diagnostics.CodeAnalysis;
using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>
/// An entry that suggests as the user types: the items of <see cref="ItemsSource"/> that match the text
/// (<see cref="FilterMode"/>), or what <see cref="SuggestionsProvider"/> answers, in a drawn list under the field with the
/// matched part bold. A tap on a suggestion or Enter on the highlighted one writes its text and sets <see cref="SelectedItem"/>.
/// The list is not modal: the field keeps keyboard focus. Everything else is the entry's. The Core twin is
/// <see cref="Core.SkUiCoreAutoComplete"/>.
/// </summary>
/// <remarks>
/// The list is drawn on the field's surface (its overlay layer): under the field, or above it when there is more room there, kept
/// above the soft keyboard and following scrollers around the field. It closes on a choice, Escape, a press outside the field and
/// the list, when the field loses focus, is disabled, hidden or leaves the page, and when the window resizes. With
/// <see cref="PopupPresenter"/> it goes to that presenter instead (one that leaves keyboard focus with the field).
/// </remarks>
public class SkUiAutoComplete : SkUiEntry, ISkUiAutoCompleteControl
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiAutoComplete);

    private SkUiDisplayBinding _itemDisplay = SkUiDisplayBinding.ItemText;

    /// <summary>Creates an empty autocomplete.</summary>
    public SkUiAutoComplete() => KeyPreview = OnPreviewKey;

    /// <summary>The shared logic, created on first use (property callbacks can run before the constructor).</summary>
    internal SkUiAutoCompleteController Controller => field ??= new SkUiAutoCompleteController(this);

    #region Bindable properties

    /// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), BindableDeclaringType,
        propertyChanged: (view, _, value) => ((SkUiAutoComplete)view).OnModelChanged(model => model.Items = (IEnumerable?)value));

    /// <summary>Bindable property for <see cref="ItemTemplate"/>.</summary>
    public static readonly BindableProperty ItemTemplateProperty = BindableProperty.Create(nameof(ItemTemplate), typeof(DataTemplate), BindableDeclaringType,
        propertyChanged: (view, _, _) => ((SkUiAutoComplete)view).Controller.Rebuild());

    /// <summary>Bindable property for <see cref="FilterMode"/>.</summary>
    public static readonly BindableProperty FilterModeProperty = BindableProperty.Create(nameof(FilterMode), typeof(SkUiAutoCompleteFilterMode), BindableDeclaringType,
        SkUiAutoCompleteFilterMode.StartsWith, validateValue: SkUiValidate.Defined<SkUiAutoCompleteFilterMode>,
        propertyChanged: (view, _, value) => ((SkUiAutoComplete)view).OnModelChanged(model => model.FilterMode = (SkUiAutoCompleteFilterMode)value));

    /// <summary>Bindable property for <see cref="Filter"/>.</summary>
    public static readonly BindableProperty FilterProperty = BindableProperty.Create(nameof(Filter), typeof(Func<object, string, bool>), BindableDeclaringType,
        propertyChanged: (view, _, value) => ((SkUiAutoComplete)view).OnModelChanged(model => model.Filter = (Func<object, string, bool>?)value));

    /// <summary>Bindable property for <see cref="SuggestionsProvider"/>.</summary>
    public static readonly BindableProperty SuggestionsProviderProperty = BindableProperty.Create(nameof(SuggestionsProvider),
        typeof(Func<string, CancellationToken, Task<IReadOnlyList<object>>>), BindableDeclaringType,
        propertyChanged: (view, _, value) => ((SkUiAutoComplete)view).OnModelChanged(model => model.Provider = (Func<string, CancellationToken, Task<IReadOnlyList<object>>>?)value));

    /// <summary>Bindable property for <see cref="MinimumPrefixLength"/>.</summary>
    public static readonly BindableProperty MinimumPrefixLengthProperty = BindableProperty.Create(nameof(MinimumPrefixLength), typeof(int), BindableDeclaringType, 1,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) =>
        {
            var autoComplete = (SkUiAutoComplete)view;
            autoComplete.Controller.Model.MinimumPrefixLength = (int)value;
            autoComplete.Controller.MinimumPrefixLengthChanged();
        });

    /// <summary>Bindable property for <see cref="DebounceMilliseconds"/>.</summary>
    public static readonly BindableProperty DebounceMillisecondsProperty = BindableProperty.Create(nameof(DebounceMilliseconds), typeof(int), BindableDeclaringType, 150,
        validateValue: SkUiValidate.NonNegative,
        propertyChanged: (view, _, value) => ((SkUiAutoComplete)view).Controller.Model.DebounceMilliseconds = (int)value);

    /// <summary>Bindable property for <see cref="MaxSuggestions"/>.</summary>
    public static readonly BindableProperty MaxSuggestionsProperty = BindableProperty.Create(nameof(MaxSuggestions), typeof(int), BindableDeclaringType, 8,
        validateValue: SkUiValidate.PositiveNumber<int>,
        propertyChanged: (view, _, value) => ((SkUiAutoComplete)view).OnModelChanged(model => model.MaxSuggestions = (int)value));

    /// <summary>Bindable property for <see cref="HighlightsMatch"/>.</summary>
    public static readonly BindableProperty HighlightsMatchProperty = BindableProperty.Create(nameof(HighlightsMatch), typeof(bool), BindableDeclaringType, true,
        propertyChanged: (view, _, _) => ((SkUiAutoComplete)view).Controller.Rebuild());

    /// <summary>Bindable property for <see cref="SelectedItem"/>.</summary>
    public static readonly BindableProperty SelectedItemProperty = BindableProperty.Create(nameof(SelectedItem), typeof(object), BindableDeclaringType, null,
        BindingMode.TwoWay, propertyChanged: (view, _, value) => ((SkUiAutoComplete)view).Controller.SelectedItemChanged(value));

    /// <summary>Bindable property for <see cref="AllowsFreeText"/>.</summary>
    public static readonly BindableProperty AllowsFreeTextProperty = BindableProperty.Create(nameof(AllowsFreeText), typeof(bool), BindableDeclaringType, true);

    /// <summary>Bindable property for <see cref="IsOpen"/>.</summary>
    public static readonly BindableProperty IsOpenProperty = BindableProperty.Create(nameof(IsOpen), typeof(bool), BindableDeclaringType, false, BindingMode.TwoWay,
        propertyChanged: (view, _, value) => ((SkUiAutoComplete)view).Controller.IsOpenChanged((bool)value));

    /// <summary>Bindable property for <see cref="SuggestionsPresentation"/>.</summary>
    public static readonly BindableProperty SuggestionsPresentationProperty = BindableProperty.Create(nameof(SuggestionsPresentation),
        typeof(SkUiAutoCompletePresentation), BindableDeclaringType, SkUiAutoCompletePresentation.Dropdown,
        validateValue: SkUiValidate.Defined<SkUiAutoCompletePresentation>,
        propertyChanged: (view, _, _) => ((SkUiAutoComplete)view).Controller.Close());

    /// <summary>Bindable property for <see cref="PopupPresenter"/>.</summary>
    public static readonly BindableProperty PopupPresenterProperty = BindableProperty.Create(nameof(PopupPresenter), typeof(ISkUiPopupPresenter), BindableDeclaringType);

    #endregion

    #region Properties

    /// <summary>
    /// The items to suggest from (default <c>null</c>), each shown as its <see cref="ItemDisplayBinding"/> (else <c>ToString()</c>).
    /// Read at each keystroke, so a list that changes needs no notification. Unused while <see cref="SuggestionsProvider"/> is set.
    /// </summary>
    public IEnumerable? ItemsSource { get => (IEnumerable?)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }

    /// <summary>The binding that picks the text of each item, matched and shown (MAUI's, as a picker's; <c>null</c>: <c>ToString()</c>).</summary>
    public BindingBase? ItemDisplayBinding
    {
        get => _itemDisplay.Binding;
        set
        {
            if (ReferenceEquals(_itemDisplay.Binding, value))
                return;
            OnPropertyChanging();
            var display = _itemDisplay = value is null ? SkUiDisplayBinding.ItemText : new SkUiDisplayBinding(value);
            OnModelChanged(model => model.Display = value is null ? SkUiAutoCompleteModel.DefaultDisplay : display.GetText);
            Controller.DisplayChanged();
            OnPropertyChanged();
        }
    }

    /// <summary>The rows' template (SkUi* views; the binding context is the item); <c>null</c> (default): the display text, its match bold.</summary>
    public DataTemplate? ItemTemplate { get => (DataTemplate?)GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }

    /// <summary>Which items match the text (default <see cref="SkUiAutoCompleteFilterMode.StartsWith"/>).</summary>
    public SkUiAutoCompleteFilterMode FilterMode { get => (SkUiAutoCompleteFilterMode)GetValue(FilterModeProperty); set => SetValue(FilterModeProperty, value); }

    /// <summary>For <see cref="SkUiAutoCompleteFilterMode.Custom"/>: whether an item (first argument) matches the text (second).</summary>
    public Func<object, string, bool>? Filter { get => (Func<object, string, bool>?)GetValue(FilterProperty); set => SetValue(FilterProperty, value); }

    /// <summary>
    /// Answers the suggestions for a text, in place of filtering <see cref="ItemsSource"/>: asked <see cref="DebounceMilliseconds"/>
    /// after the last keystroke, its token cancelled by the next one; an answer to an older text is dropped.
    /// </summary>
    public Func<string, CancellationToken, Task<IReadOnlyList<object>>>? SuggestionsProvider
    {
        get => (Func<string, CancellationToken, Task<IReadOnlyList<object>>>?)GetValue(SuggestionsProviderProperty);
        set => SetValue(SuggestionsProviderProperty, value);
    }

    /// <summary>How long the text must be before typing suggests (default 1; 0: an empty field too). Down suggests at any length.</summary>
    public int MinimumPrefixLength { get => (int)GetValue(MinimumPrefixLengthProperty); set => SetValue(MinimumPrefixLengthProperty, value); }

    /// <summary>How long after the last keystroke <see cref="SuggestionsProvider"/> is asked, in milliseconds (default 150).</summary>
    public int DebounceMilliseconds { get => (int)GetValue(DebounceMillisecondsProperty); set => SetValue(DebounceMillisecondsProperty, value); }

    /// <summary>The most suggestions shown (default 8; at least 1).</summary>
    public int MaxSuggestions { get => (int)GetValue(MaxSuggestionsProperty); set => SetValue(MaxSuggestionsProperty, value); }

    /// <summary>Whether plain rows draw the part of the text that matched bold (default <c>true</c>).</summary>
    public bool HighlightsMatch { get => (bool)GetValue(HighlightsMatchProperty); set => SetValue(HighlightsMatchProperty, value); }

    /// <summary>The chosen item (two-way): set by a choice, cleared once the user's typing no longer shows its text.</summary>
    public object? SelectedItem { get => GetValue(SelectedItemProperty); set => SetValue(SelectedItemProperty, value); }

    /// <summary>
    /// Whether the field keeps any typed text (default <c>true</c>). <c>false</c>: when it loses focus, text that is an item's
    /// (ignoring case and accents) selects that item, and any other goes back to the item last chosen or set (which typing let go
    /// of), or empty.
    /// </summary>
    public bool AllowsFreeText { get => (bool)GetValue(AllowsFreeTextProperty); set => SetValue(AllowsFreeTextProperty, value); }

    /// <summary>Whether the list shows, or waits for the provider (two-way): <c>true</c> suggests for the current text, <c>false</c> closes it.</summary>
    public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

    /// <summary>
    /// The presenter that shows the list (default <c>null</c>: drawn on the field's surface). It must leave keyboard focus with
    /// the field; the app-wide <see cref="SkUiPopups.Presenter"/> is not used.
    /// </summary>
    public ISkUiPopupPresenter? PopupPresenter { get => (ISkUiPopupPresenter?)GetValue(PopupPresenterProperty); set => SetValue(PopupPresenterProperty, value); }

    /// <summary>
    /// Where the suggestions show (default <see cref="SkUiAutoCompletePresentation.Dropdown"/>):
    /// <see cref="SkUiAutoCompletePresentation.Sheet"/> opens a full-height sheet with a field of its own and the list when the
    /// field takes focus (a tap), so the keyboard never hides the list; <see cref="SkUiAutoCompletePresentation.Auto"/> does on
    /// phones. In the sheet, a choice writes its text and item back; closing it (the scrim, a drag, Back, Escape, the return key)
    /// keeps the typed text with <see cref="AllowsFreeText"/>, else only an item's text, and the field's text stays as it was.
    /// A <see cref="PopupPresenter"/> wins over it.
    /// </summary>
    public SkUiAutoCompletePresentation SuggestionsPresentation
    {
        get => (SkUiAutoCompletePresentation)GetValue(SuggestionsPresentationProperty);
        set => SetValue(SuggestionsPresentationProperty, value);
    }

    /// <summary>Raised when the user chose a suggestion, after the text and <see cref="SelectedItem"/> took it.</summary>
    public event EventHandler<SkUiSuggestionChosenEventArgs>? SuggestionChosen;

    #endregion

    #region Fluent setters

    /// <summary>Sets <see cref="ItemsSource"/> (same as the property setter).</summary>
    public SkUiAutoComplete SetItemsSource(IEnumerable? value) { ItemsSource = value; return this; }

    /// <summary>Sets <see cref="ItemDisplayBinding"/> (same as the property setter).</summary>
    public SkUiAutoComplete SetItemDisplayBinding(BindingBase? value) { ItemDisplayBinding = value; return this; }

    /// <summary>Sets <see cref="ItemTemplate"/> (same as the property setter).</summary>
    public SkUiAutoComplete SetItemTemplate(DataTemplate? value) { ItemTemplate = value; return this; }

    /// <summary>Sets <see cref="FilterMode"/>; throws for an undefined value.</summary>
    public SkUiAutoComplete SetFilterMode(SkUiAutoCompleteFilterMode value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        FilterMode = value;
        return this;
    }

    /// <summary>Sets <see cref="Filter"/> (same as the property setter).</summary>
    public SkUiAutoComplete SetFilter(Func<object, string, bool>? value) { Filter = value; return this; }

    /// <summary>Sets <see cref="SuggestionsProvider"/> (same as the property setter).</summary>
    public SkUiAutoComplete SetSuggestionsProvider(Func<string, CancellationToken, Task<IReadOnlyList<object>>>? value) { SuggestionsProvider = value; return this; }

    /// <summary>Sets <see cref="MinimumPrefixLength"/>; throws when negative.</summary>
    public SkUiAutoComplete SetMinimumPrefixLength(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        MinimumPrefixLength = value;
        return this;
    }

    /// <summary>Sets <see cref="DebounceMilliseconds"/>; throws when negative.</summary>
    public SkUiAutoComplete SetDebounceMilliseconds(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        DebounceMilliseconds = value;
        return this;
    }

    /// <summary>Sets <see cref="MaxSuggestions"/>; throws when less than 1.</summary>
    public SkUiAutoComplete SetMaxSuggestions(int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
        MaxSuggestions = value;
        return this;
    }

    /// <summary>Sets <see cref="HighlightsMatch"/> (same as the property setter).</summary>
    public SkUiAutoComplete SetHighlightsMatch(bool value) { HighlightsMatch = value; return this; }

    /// <summary>Sets <see cref="SelectedItem"/> (same as the property setter).</summary>
    public SkUiAutoComplete SetSelectedItem(object? value) { SelectedItem = value; return this; }

    /// <summary>Sets <see cref="AllowsFreeText"/> (same as the property setter).</summary>
    public SkUiAutoComplete SetAllowsFreeText(bool value) { AllowsFreeText = value; return this; }

    /// <summary>Sets <see cref="IsOpen"/> (same as the property setter).</summary>
    public SkUiAutoComplete SetIsOpen(bool value) { IsOpen = value; return this; }

    /// <summary>Sets <see cref="SuggestionsPresentation"/>; throws for an undefined value.</summary>
    public SkUiAutoComplete SetSuggestionsPresentation(SkUiAutoCompletePresentation value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        SuggestionsPresentation = value;
        return this;
    }

    /// <summary>Sets <see cref="PopupPresenter"/> (same as the property setter).</summary>
    public SkUiAutoComplete SetPopupPresenter(ISkUiPopupPresenter? value) { PopupPresenter = value; return this; }

    #endregion

    /// <summary>The list (tests).</summary>
    internal SkUiAutoCompleteDropdown Dropdown => Controller.Dropdown;

    /// <summary>The sheet (tests).</summary>
    internal SkUiAutoCompleteSheet Sheet => Controller.Sheet;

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
    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        switch (propertyName)
        {
            case nameof(IsFocused) when !IsFocused:
                Controller.Unfocused();
                break;
            case nameof(IsFocused):
                Controller.Focused();
                break;
            case nameof(IsEnabled) when !IsEnabled:
            case nameof(IsVisible) when !IsVisible:
            case nameof(IsReadOnly) when IsReadOnly:
                Controller.Close();
                break;
        }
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

    void ISkUiAutoCompleteOwner.Choose(SkUiAutoCompleteSuggestion suggestion) => Controller.Choose(suggestion);

    void ISkUiAutoCompleteOwner.DropdownClosed() => Controller.DropdownClosed();

    bool ISkUiAutoCompleteControl.CanOpen => IsEnabled && IsVisible && !IsReadOnly && SkUiDiagnostics.GetSurfaceRoot(this) is not null;

    bool ISkUiAutoCompleteControl.HasFocus => ReferenceEquals(SkUiDiagnostics.GetSurfaceRoot(this)?.FocusManagerIfCreated?.Focused, this);

    void ISkUiAutoCompleteControl.WriteText(string text) => WriteBack(TextProperty, text);

    void ISkUiAutoCompleteControl.WriteSelectedItem(object? item)
    {
        if (!Equals(SelectedItem, item))
            WriteBack(SelectedItemProperty, item);
    }

    void ISkUiAutoCompleteControl.WriteIsOpen(bool open) => WriteBack(IsOpenProperty, open);
    SkUiTextFieldModel ISkUiAutoCompleteControl.Field => Model;
    void ISkUiAutoCompleteControl.ReleaseFocus() => Unfocus();

    void ISkUiAutoCompleteControl.RaiseSuggestionChosen(object item, string text) => SuggestionChosen?.Invoke(this, new SkUiSuggestionChosenEventArgs(item, text));

    void ISkUiAutoCompleteControl.Announce(string text, SkUiLiveRegion politeness) => SkUiAccessibility.Announce(this, text, politeness);

    void ISkUiAutoCompleteControl.InvalidateSemantics() => InvalidateSemantics();

    bool ISkUiExpandable.SetExpanded(bool expanded) => Controller.SetExpanded(expanded);

    #endregion
}
