using SkiaSharp;

namespace MauiSkiaUi.Core;

/// <summary>
/// Drawn on/off pill switch (Core analogue of <c>SkUiSwitch</c>). <see cref="IsToggled"/> / <see cref="Toggled"/> are
/// MAUI's names for <see cref="SkUiCoreToggleControl.IsChecked"/> / <see cref="SkUiCoreToggleControl.CheckedChanged"/>.
/// </summary>
public class SkUiCoreSwitch : SkUiCoreToggleControl
{
    private Color? _onColor;
    private Color? _offColor;
    private Color? _thumbColor;

    /// <summary>Whether the switch is on (MAUI's name for <see cref="SkUiCoreToggleControl.IsChecked"/>).</summary>
    public bool IsToggled
    {
        get => IsChecked;
        set => SetIsToggled(value);
    }

    /// <summary>Raised when <see cref="IsToggled"/> changes, including from a tap, after <see cref="SkUiCoreToggleControl.CheckedChanged"/>.</summary>
    public event EventHandler<ToggledEventArgs>? Toggled;

    /// <summary>Track color while toggled on.</summary>
    public Color OnColor
    {
        get => _onColor ?? SkUiColors.Accent;
        set => SetOnColor(value);
    }

    /// <summary>
    /// Track color while toggled off (MAUI 10's <c>Switch.OffColor</c>); <c>null</c>, the default, uses the color scheme's
    /// off track (<see cref="SkUiColorScheme.TrackOff"/>).
    /// </summary>
    public Color? OffColor
    {
        get => _offColor;
        set => SetOffColor(value);
    }

    /// <summary>Thumb (knob) color.</summary>
    public Color ThumbColor
    {
        get => _thumbColor ?? Colors.White;
        set => SetThumbColor(value);
    }

    /// <summary>Sets <see cref="IsToggled"/> (Checked or Unchecked).</summary>
    public SkUiCoreSwitch SetIsToggled(bool value)
    {
        SetIsChecked(value);
        return this;
    }

    /// <summary>Sets the on-track color.</summary>
    public SkUiCoreSwitch SetOnColor(Color value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!SetProperty(ref _onColor, value, nameof(OnColor))) return this;
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets <see cref="OffColor"/> (<c>null</c>: the color scheme's off track).</summary>
    public SkUiCoreSwitch SetOffColor(Color? value)
    {
        if (!SetProperty(ref _offColor, value, nameof(OffColor))) return this;
        InvalidatePaint();
        return this;
    }

    /// <summary>Sets the thumb color.</summary>
    public SkUiCoreSwitch SetThumbColor(Color value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!SetProperty(ref _thumbColor, value, nameof(ThumbColor))) return this;
        InvalidatePaint();
        return this;
    }

    private protected override void OnCheckStateApplied(SkUiCheckState oldState, SkUiCheckState newState)
    {
        if (SkUiCheckStates.IsChecked(oldState) != SkUiCheckStates.IsChecked(newState))
            OnPropertyChanged(nameof(IsToggled));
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
        SkUiToggleDrawing.DrawSwitch(canvas, (float)Frame.Width, (float)Frame.Height, IsRightToLeft, ToggleVisual, _onColor ?? SkUiColors.Accent, _offColor, _thumbColor ?? Colors.White, IsEnabled);

    /// <inheritdoc />
    protected internal override void AddSkeletonBones(SkUiSkeletonBuilder bones) => bones.Add(SkUiSkeletonPartKind.Switch, bones.Bounds);

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        info.Role = SkUiSemanticsRole.Switch;
    }
}
