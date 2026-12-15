using System.Windows.Input;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// A multiline text field drawn by SkiaUi (MAUI's <c>Editor</c>): wrapped lines, Return inserts a line break, the text scrolls inside
/// the field to keep the caret in view (and by wheel or drag, handing what it cannot scroll to the scrollers around it), and
/// <see cref="AutoSize"/> grows the field with its text. MAUI's <c>Editor</c> API by name; <see cref="Completed"/>, then
/// <see cref="ReturnCommand"/>, run when it loses focus, as MAUI's. The Core twin is <see cref="Core.SkUiCoreEditor"/>.
/// </summary>
public class SkUiEditor : SkUiInputView
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiEditor);

    /// <summary>Creates an empty editor.</summary>
    public SkUiEditor()
    {
    }

    private protected override bool IsMultiline => true;

    /// <summary>Bindable property for <see cref="AutoSize"/>.</summary>
    public static readonly BindableProperty AutoSizeProperty = BindableProperty.Create(nameof(AutoSize), typeof(EditorAutoSizeOption), BindableDeclaringType,
        EditorAutoSizeOption.Disabled,
        validateValue: (_, value) => Enum.IsDefined((EditorAutoSizeOption)value),
        propertyChanged: (view, _, value) => ((SkUiEditor)view).OnAutoSizeChanged((EditorAutoSizeOption)value));

    /// <summary>
    /// Whether the editor's measured height follows its text (<see cref="EditorAutoSizeOption.TextChanges"/>: it grows and shrinks as
    /// lines are typed) or stays as first measured (<see cref="EditorAutoSizeOption.Disabled"/>, default: the text scrolls inside it).
    /// </summary>
    public EditorAutoSizeOption AutoSize { get => (EditorAutoSizeOption)GetValue(AutoSizeProperty); set => SetValue(AutoSizeProperty, value); }

    /// <summary>Bindable property for <see cref="Label"/>.</summary>
    public static readonly BindableProperty LabelProperty = BindableProperty.Create(nameof(Label), typeof(string), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiEditor)view).ApplyLabel(model => model.Label = (string?)value));

    /// <summary>Bindable property for <see cref="LabelMode"/>.</summary>
    public static readonly BindableProperty LabelModeProperty = BindableProperty.Create(nameof(LabelMode), typeof(SkUiFieldLabelMode), BindableDeclaringType, SkUiFieldLabelMode.Auto,
        validateValue: SkUiValidate.Defined<SkUiFieldLabelMode>,
        propertyChanged: (view, _, value) => ((SkUiEditor)view).ApplyLabel(model => model.LabelMode = (SkUiFieldLabelMode)value));

    /// <summary>Bindable property for <see cref="LabelColor"/>.</summary>
    public static readonly BindableProperty LabelColorProperty = BindableProperty.Create(nameof(LabelColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiEditor)view).Apply(model => model.LabelColor = (Color?)value));

    /// <summary>Bindable property for <see cref="ShowsCharacterCount"/>.</summary>
    public static readonly BindableProperty ShowsCharacterCountProperty = BindableProperty.Create(nameof(ShowsCharacterCount), typeof(bool), BindableDeclaringType, false,
        propertyChanged: (view, _, value) => ((SkUiEditor)view).ApplyMessage(model => model.ShowsCharacterCount = (bool)value));

    /// <summary>
    /// The field's name, drawn in it (SkiaUi, 1.22; Material's floating label): in the value's place while the field is empty and not
    /// focused, else smaller above the value (on the top border of an outlined field). <see cref="SkUiInputView.Placeholder"/> shows
    /// once the label has moved up. The field keeps its height as the label moves; screen readers read it as the field's name.
    /// <c>null</c> (default) or empty: none.
    /// </summary>
    public string? Label { get => (string?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <summary>When <see cref="Label"/> is raised (SkiaUi): while focused or with text (<see cref="SkUiFieldLabelMode.Auto"/>, default), or always.</summary>
    public SkUiFieldLabelMode LabelMode { get => (SkUiFieldLabelMode)GetValue(LabelModeProperty); set => SetValue(LabelModeProperty, value); }

    /// <summary>
    /// The color of <see cref="Label"/> (SkiaUi); <c>null</c> (default): the color scheme's muted color, its accent color while
    /// focused. An invalid field's label has the error color.
    /// </summary>
    public Color? LabelColor { get => (Color?)GetValue(LabelColorProperty); set => SetValue(LabelColorProperty, value); }

    /// <summary>
    /// Whether the number of characters is drawn under the field at its end (SkiaUi; default <c>false</c>), beside its message:
    /// "12", or "12 / 100" with a <see cref="SkUiInputView.MaxLength"/>. It counts what the limit counts, UTF-16 units (an emoji is
    /// two or more).
    /// </summary>
    public bool ShowsCharacterCount { get => (bool)GetValue(ShowsCharacterCountProperty); set => SetValue(ShowsCharacterCountProperty, value); }

    /// <summary>Bindable property for <see cref="ReturnCommand"/>.</summary>
    public static readonly BindableProperty ReturnCommandProperty = BindableProperty.Create(nameof(ReturnCommand), typeof(ICommand), BindableDeclaringType);

    /// <summary>Bindable property for <see cref="ReturnCommandParameter"/>.</summary>
    public static readonly BindableProperty ReturnCommandParameterProperty = BindableProperty.Create(nameof(ReturnCommandParameter), typeof(object), BindableDeclaringType);

    /// <summary>
    /// Runs when the editor completes (after <see cref="Completed"/>, when it loses focus) and can execute, as MAUI 11's
    /// <c>Editor.ReturnCommand</c>: Return itself inserts a line break.
    /// </summary>
    public ICommand? ReturnCommand { get => (ICommand?)GetValue(ReturnCommandProperty); set => SetValue(ReturnCommandProperty, value); }

    /// <summary>The parameter of <see cref="ReturnCommand"/>.</summary>
    public object? ReturnCommandParameter { get => GetValue(ReturnCommandParameterProperty); set => SetValue(ReturnCommandParameterProperty, value); }

    /// <summary>Raised when the editor loses focus after the user was in it (MAUI's <c>Editor.Completed</c>), before <see cref="ReturnCommand"/>.</summary>
    public event EventHandler? Completed;

    /// <summary>Sets <see cref="Label"/>.</summary>
    public SkUiEditor SetLabel(string? value) { Label = value; return this; }

    /// <summary>Sets <see cref="LabelMode"/>.</summary>
    public SkUiEditor SetLabelMode(SkUiFieldLabelMode value) { SkUiValidate.ThrowIfNotDefined(value, nameof(value)); LabelMode = value; return this; }

    /// <summary>Sets <see cref="LabelColor"/>.</summary>
    public SkUiEditor SetLabelColor(Color? value) { LabelColor = value; return this; }

    /// <summary>Sets <see cref="ShowsCharacterCount"/>.</summary>
    public SkUiEditor SetShowsCharacterCount(bool value) { ShowsCharacterCount = value; return this; }

    /// <summary>Sets <see cref="AutoSize"/>.</summary>
    public SkUiEditor SetAutoSize(EditorAutoSizeOption value) { ThrowIfUndefined(value); AutoSize = value; return this; }

    /// <summary>Sets <see cref="ReturnCommand"/>.</summary>
    public SkUiEditor SetReturnCommand(ICommand? value) { ReturnCommand = value; return this; }

    /// <summary>Sets <see cref="ReturnCommandParameter"/>.</summary>
    public SkUiEditor SetReturnCommandParameter(object? value) { ReturnCommandParameter = value; return this; }

    /// <inheritdoc cref="SkUiInputView.SetText" />
    public new SkUiEditor SetText(string? value) { base.SetText(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetPlaceholder" />
    public new SkUiEditor SetPlaceholder(string? value) { base.SetPlaceholder(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetPlaceholderColor" />
    public new SkUiEditor SetPlaceholderColor(Color? value) { base.SetPlaceholderColor(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetPlaceholderFontFamily" />
    public new SkUiEditor SetPlaceholderFontFamily(string? value) { base.SetPlaceholderFontFamily(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetPlaceholderFontAttributes" />
    public new SkUiEditor SetPlaceholderFontAttributes(FontAttributes? value) { base.SetPlaceholderFontAttributes(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetTextColor" />
    public new SkUiEditor SetTextColor(Color? value) { base.SetTextColor(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetCharacterSpacing" />
    public new SkUiEditor SetCharacterSpacing(double value) { base.SetCharacterSpacing(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetFontFeatures" />
    public new SkUiEditor SetFontFeatures(SkUiFontFeatures? value) { base.SetFontFeatures(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetTextTransform" />
    public new SkUiEditor SetTextTransform(TextTransform value) { base.SetTextTransform(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetFontFamily" />
    public new SkUiEditor SetFontFamily(string? value) { base.SetFontFamily(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetFontSize" />
    public new SkUiEditor SetFontSize(double value) { base.SetFontSize(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetFontAttributes" />
    public new SkUiEditor SetFontAttributes(FontAttributes value) { base.SetFontAttributes(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetFontAutoScalingEnabled" />
    public new SkUiEditor SetFontAutoScalingEnabled(bool value) { base.SetFontAutoScalingEnabled(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetHorizontalTextAlignment" />
    public new SkUiEditor SetHorizontalTextAlignment(TextAlignment value) { base.SetHorizontalTextAlignment(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetVerticalTextAlignment" />
    public new SkUiEditor SetVerticalTextAlignment(TextAlignment value) { base.SetVerticalTextAlignment(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetMaxLength" />
    public new SkUiEditor SetMaxLength(int value) { base.SetMaxLength(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetIsReadOnly" />
    public new SkUiEditor SetIsReadOnly(bool value) { base.SetIsReadOnly(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetKeyboard" />
    public new SkUiEditor SetKeyboard(Keyboard value) { base.SetKeyboard(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetIsSpellCheckEnabled" />
    public new SkUiEditor SetIsSpellCheckEnabled(bool value) { base.SetIsSpellCheckEnabled(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetIsTextPredictionEnabled" />
    public new SkUiEditor SetIsTextPredictionEnabled(bool value) { base.SetIsTextPredictionEnabled(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetCursorPosition" />
    public new SkUiEditor SetCursorPosition(int value) { base.SetCursorPosition(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetSelectionLength" />
    public new SkUiEditor SetSelectionLength(int value) { base.SetSelectionLength(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetCaretColor" />
    public new SkUiEditor SetCaretColor(Color? value) { base.SetCaretColor(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetSelectionColor" />
    public new SkUiEditor SetSelectionColor(Color? value) { base.SetSelectionColor(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetAutofillHint" />
    public new SkUiEditor SetAutofillHint(string? value) { base.SetAutofillHint(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetInputFormatters" />
    public new SkUiEditor SetInputFormatters(params IEnumerable<SkUiTextInputFormatter> formatters) { base.SetInputFormatters(formatters); return this; }

    /// <inheritdoc cref="SkUiInputView.SetSelectsAllOnFocus" />
    public new SkUiEditor SetSelectsAllOnFocus(bool value) { base.SetSelectsAllOnFocus(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetFormatsAssignedText" />
    public new SkUiEditor SetFormatsAssignedText(bool value) { base.SetFormatsAssignedText(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetLeadingView" />
    public new SkUiEditor SetLeadingView(ISkUiView? value) { base.SetLeadingView(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetTrailingView" />
    public new SkUiEditor SetTrailingView(ISkUiView? value) { base.SetTrailingView(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetHasError" />
    public new SkUiEditor SetHasError(bool value) { base.SetHasError(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetErrorText" />
    public new SkUiEditor SetErrorText(string? value) { base.SetErrorText(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetHelperText" />
    public new SkUiEditor SetHelperText(string? value) { base.SetHelperText(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetErrorColor" />
    public new SkUiEditor SetErrorColor(Color? value) { base.SetErrorColor(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetFieldStyle" />
    public new SkUiEditor SetFieldStyle(SkUiTextFieldStyle value) { base.SetFieldStyle(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetTextPadding" />
    public new SkUiEditor SetTextPadding(Thickness? value) { base.SetTextPadding(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetFillColor" />
    public new SkUiEditor SetFillColor(Color? value) { base.SetFillColor(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetBorderColor" />
    public new SkUiEditor SetBorderColor(Color? value) { base.SetBorderColor(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetBorderWidth" />
    public new SkUiEditor SetBorderWidth(double? value) { base.SetBorderWidth(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetCornerRadii" />
    public new SkUiEditor SetCornerRadii(CornerRadius? value) { base.SetCornerRadii(value); return this; }

    /// <inheritdoc cref="SkUiInputView.SetCornerRadius" />
    public new SkUiEditor SetCornerRadius(int? value) { base.SetCornerRadius(value); return this; }

    private void OnAutoSizeChanged(EditorAutoSizeOption value)
    {
        Model.AutoSize = value == EditorAutoSizeOption.TextChanges;
        InvalidateMeasureOverride();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(IsFocused) && !IsFocused && IsEnabled)
            OnCompleted();
    }

    /// <summary>MAUI's <c>Editor.SendCompleted</c>: <see cref="Completed"/>, then <see cref="ReturnCommand"/> when it can execute.</summary>
    private void OnCompleted()
    {
        Completed?.Invoke(this, EventArgs.Empty);
        if (ReturnCommand is { } command && command.CanExecute(ReturnCommandParameter))
            command.Execute(ReturnCommandParameter);
    }
}
