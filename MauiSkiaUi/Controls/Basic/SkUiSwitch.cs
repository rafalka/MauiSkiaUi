using System.Diagnostics.CodeAnalysis;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>
/// A drawn on/off pill switch, similar to MAUI's Switch. <see cref="IsToggled"/> / <see cref="Toggled"/> are MAUI's names
/// for the two-state view of <see cref="SkUiToggleControl.CheckState"/>, the same as <see cref="SkUiToggleControl.IsChecked"/>
/// / <see cref="SkUiToggleControl.CheckedChanged"/>; all of them stay in step.
/// </summary>
public class SkUiSwitch : SkUiToggleControl
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiSwitch);

    private Color? _onColor;
    private Color? _offColor;
    private Color? _thumbColor;
    private bool _syncingIsToggled;

    /// <summary>Bindable <see cref="IsToggled"/> (two-way by default, as in MAUI).</summary>
    public static readonly BindableProperty IsToggledProperty = BindableProperty.Create(nameof(IsToggled), typeof(bool), BindableDeclaringType,
        false, BindingMode.TwoWay,
        propertyChanged: (view, _, value) => ((SkUiSwitch)view).OnIsToggledPropertyChanged((bool)value));

    /// <summary>Bindable track color while toggled on.</summary>
    public static readonly BindableProperty OnColorProperty = BindableProperty.Create(nameof(OnColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiSwitch)view).OnOnColorChanged((Color?)value));
    /// <summary>Bindable <see cref="OffColor"/>.</summary>
    public static readonly BindableProperty OffColorProperty = BindableProperty.Create(nameof(OffColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiSwitch)view).OnOffColorChanged((Color?)value));
    /// <summary>Bindable thumb color.</summary>
    public static readonly BindableProperty ThumbColorProperty = BindableProperty.Create(nameof(ThumbColor), typeof(Color), BindableDeclaringType, null,
        propertyChanged: (view, _, value) => ((SkUiSwitch)view).OnThumbColorChanged((Color?)value));

    /// <summary>
    /// Whether the switch is on (MAUI's name for <see cref="SkUiToggleControl.IsChecked"/>): <c>true</c> only for
    /// <see cref="SkUiCheckState.Checked"/>; setting <c>false</c> also clears Indeterminate.
    /// </summary>
    public bool IsToggled
    {
        get => (bool)GetValue(IsToggledProperty);
        set
        {
            // Indeterminate already reads false, so SetValue(false) would change nothing.
            if (!value && CheckState == SkUiCheckState.Indeterminate)
                CheckState = SkUiCheckState.Unchecked;
            else
                SetValue(IsToggledProperty, value);
        }
    }

    /// <summary>Raised when <see cref="IsToggled"/> changes, including from a tap, after <see cref="SkUiToggleControl.CheckedChanged"/>.</summary>
    public event EventHandler<ToggledEventArgs>? Toggled;

    /// <summary>Track color while toggled on.</summary>
    [AllowNull]
    public Color OnColor { get => (Color?)GetValue(OnColorProperty) ?? SkUiColors.Accent; set => SetValue(OnColorProperty, value); }
    /// <summary>
    /// Track color while toggled off (MAUI 10's <c>Switch.OffColor</c>); <c>null</c>, the default, uses the color scheme's
    /// off track (<see cref="SkUiColorScheme.TrackOff"/>). Looks that outline the off track (Material 3) draw the outline in it.
    /// </summary>
    public Color? OffColor { get => (Color?)GetValue(OffColorProperty); set => SetValue(OffColorProperty, value); }
    /// <summary>Thumb (knob) color.</summary>
    [AllowNull]
    public Color ThumbColor { get => (Color?)GetValue(ThumbColorProperty) ?? Colors.White; set => SetValue(ThumbColorProperty, value); }

    /// <summary>Sets <see cref="IsToggled"/>.</summary>
    public SkUiSwitch SetIsToggled(bool value) { IsToggled = value; return this; }
    /// <summary>Sets the on-color (same as the property setter).</summary>
    public SkUiSwitch SetOnColor(Color value) { ArgumentNullException.ThrowIfNull(value); OnColor = value; return this; }
    private void OnOnColorChanged(Color? value) { _onColor = value; InvalidatePaint(); }
    /// <summary>Sets <see cref="OffColor"/> (<c>null</c>: the color scheme's off track).</summary>
    public SkUiSwitch SetOffColor(Color? value) { OffColor = value; return this; }
    private void OnOffColorChanged(Color? value) { _offColor = value; InvalidatePaint(); }
    /// <summary>Sets the thumb color (same as the property setter).</summary>
    public SkUiSwitch SetThumbColor(Color value) { ArgumentNullException.ThrowIfNull(value); ThumbColor = value; return this; }
    private void OnThumbColorChanged(Color? value) { _thumbColor = value; InvalidatePaint(); }

    /// <summary>The visual state while on (MAUI's <c>Switch.SwitchOnVisualState</c>).</summary>
    public const string SwitchOnVisualState = "On";

    /// <summary>The visual state while off (MAUI's <c>Switch.SwitchOffVisualState</c>; also Indeterminate).</summary>
    public const string SwitchOffVisualState = "Off";

    /// <summary>As MAUI's Switch: the common states, then <c>On</c> / <c>Off</c> while enabled.</summary>
    protected override void ChangeVisualState()
    {
        base.ChangeVisualState();
        if (IsVisualStateEnabled)
            VisualStateManager.GoToState(this, IsToggled ? SwitchOnVisualState : SwitchOffVisualState);
    }

    private void OnIsToggledPropertyChanged(bool value)
    {
        if (!_syncingIsToggled)
            CommitState(SkUiCheckStates.FromIsChecked(value));
    }

    private protected override void SyncBindableState()
    {
        var isToggled = IsChecked;
        if ((bool)GetValue(IsToggledProperty) == isToggled)
            return;
        _syncingIsToggled = true;
        try
        {
            WriteBack(IsToggledProperty, isToggled);
        }
        finally
        {
            _syncingIsToggled = false;
        }
    }

    private protected override void RaiseCheckedChanged(bool isChecked)
    {
        base.RaiseCheckedChanged(isChecked);
        Toggled?.Invoke(this, new ToggledEventArgs(isChecked));
    }

    /// <inheritdoc />
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) =>
        SkUiLook.Current.MeasureSwitch(widthConstraint, heightConstraint);

    /// <inheritdoc />
    protected override SkUiTransitionKind TransitionKind => SkUiTransitionKind.Switch;

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas) =>
        SkUiToggleDrawing.DrawSwitch(canvas, (float)Width, (float)Height, IsRightToLeft, ToggleVisual, _onColor ?? SkUiColors.Accent, _offColor, _thumbColor ?? Colors.White, IsEnabled);

    /// <inheritdoc />
    protected internal override void AddSkeletonBones(SkUiSkeletonBuilder bones) => bones.Add(SkUiSkeletonPartKind.Switch, bones.Bounds);

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        info.Role = SkUiSemanticsRole.Switch;
    }
}
