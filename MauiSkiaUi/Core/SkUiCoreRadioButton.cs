using SkiaSharp;

namespace MauiSkiaUi.Core;

/// <summary>
/// Drawn radio button (Core analogue of <c>SkUiRadioButton</c>): a circle that a tap checks (never unchecks). It does not
/// group itself: checking it leaves other radio buttons alone. Group radio buttons with
/// <see cref="SkUiCoreRadioButtons.Group"/>, or uncheck them with <see cref="SkUiCoreRadioButtons.Uncheck"/> /
/// <see cref="SkUiCoreRadioButtons.UncheckRadioButtons"/>.
/// </summary>
public class SkUiCoreRadioButton : SkUiCoreToggleControl, ISkUiFocusGroupMember, ISkUiKeyHandler
{
    private Color? _color;

    /// <summary>The <see cref="SkUiCoreRadioButtons.Group"/> it is in, the latest one (its subscription sets and clears it); <c>null</c>: none.</summary>
    internal object? Group
    {
        get;
        set
        {
            field = value;
            InvalidateSemantics(); // its place in the group is read, and nothing is drawn again
        }
    }

    SkUiFocusGroupKey? ISkUiFocusGroupMember.FocusGroup => Group is { } group ? new SkUiFocusGroupKey(group, null) : null;

    bool ISkUiFocusGroupMember.IsChosen => IsChecked;

    /// <summary>The arrow keys move the focus inside the group and check the radio button reached.</summary>
    bool ISkUiKeyHandler.OnKeyDown(in SkUiKeyEvent key) => SkUiSemantics.RootOf(this)?.FocusManager.MoveInRadioGroup(this, key, IsRightToLeft) == true;

    /// <summary>Ring/dot color while checked.</summary>
    public Color Color
    {
        get => _color ?? SkUiColors.Accent;
        set => SetColor(value);
    }

    /// <summary>Sets the ring/dot color.</summary>
    public SkUiCoreRadioButton SetColor(Color value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!SetProperty(ref _color, value, nameof(Color))) return this;
        InvalidatePaint();
        return this;
    }

    /// <summary>A tap only selects (never unchecks), matching MAUI RadioButton.</summary>
    protected override void OnToggled() => SetCheckState(SkUiCheckState.Checked);

    /// <inheritdoc />
    /// <remarks>
    /// At least the look's <see cref="SkUiLook.DefaultRadioButtonMinimumWidth"/> wide unless the radio button sets a
    /// <see cref="SkUiCoreNode.MinimumWidth"/> (0 too), as <see cref="SkUiRadioButton"/>.
    /// </remarks>
    protected override Size MeasureContent(double widthConstraint, double heightConstraint)
    {
        var look = SkUiLook.Current;
        var size = look.MeasureRadioButton(widthConstraint, heightConstraint);
        return HasMinimumWidth ? size : new Size(Math.Max(size.Width, look.DefaultRadioButtonMinimumWidth), size.Height);
    }

    /// <inheritdoc />
    protected override SkUiTransitionKind TransitionKind => SkUiTransitionKind.RadioButton;

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas) =>
        SkUiToggleDrawing.DrawRadioButton(canvas, (float)Frame.Width, (float)Frame.Height, IsRightToLeft, ToggleVisual, _color ?? SkUiColors.Accent, IsEnabled);

    /// <summary>The circle: as large as the control's smaller side, at its start, from the top.</summary>
    protected internal override void AddSkeletonBones(SkUiSkeletonBuilder bones)
    {
        var size = Math.Min(bones.Width, bones.Height);
        bones.Add(SkUiSkeletonPartKind.RadioButton, SKRect.Create(IsRightToLeft ? bones.Width - size : 0, 0, size, size));
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        info.Role = SkUiSemanticsRole.RadioButton;
    }
}
