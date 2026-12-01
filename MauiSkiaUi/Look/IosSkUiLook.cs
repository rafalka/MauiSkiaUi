using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>
/// A look that mimics MAUI's iOS controls on iOS 26: <see cref="DefaultSkUiLook"/> with iOS's choices where it has them. It
/// draws the same on every platform; <see cref="DefaultSkUiLook.ForCurrentPlatform"/> picks it on iPhones and iPads, and
/// <see cref="MacSkUiLook"/> derives from it.
/// </summary>
/// <remarks>
/// iOS 26's switch (63 × 28 with a capsule thumb) and slider (a 6 pt track under a 37 × 24 capsule thumb), MAUI's round
/// 18 pt check box and 21 pt radio button, 20 pt spoke activity indicators, square button corners (a native button's
/// corners are square unless it sets a radius), outlined fields with 5 pt corners (a rounded text field's), bounce
/// overscroll, an inline pull-to-refresh indicator, 14 pt text (MAUI's default size) and, on phones, pickers docked at the bottom
/// of the window (<see cref="SkUiPopupPlacement.BottomPane"/> by default, with a wheel to choose one item from; a
/// <see cref="SkUiPopupPlacement.Window"/> popup is a dialog centered in the window, as on every look).
/// </remarks>
public class IosSkUiLook : DefaultSkUiLook
{
    /// <summary>A shared instance (set it as <see cref="SkUiLook.Current"/>).</summary>
    public new static IosSkUiLook Instance { get; } = new();

    /// <inheritdoc />
    /// <remarks>
    /// On phones a <see cref="SkUiPopupPlacement.BottomPane"/>, as iOS's picker (a wheel docked at the bottom of the window);
    /// elsewhere the device's (<see cref="DefaultSkUiLook.DevicePopupPlacement"/>). <see cref="DefaultSkUiLook.PopupPlacement"/>
    /// still chooses another.
    /// </remarks>
    public override SkUiPopupPlacement DefaultPopupPlacement =>
        PopupPlacement == SkUiPopupPlacement.Default && IsPhone ? SkUiPopupPlacement.BottomPane : base.DefaultPopupPlacement;

    /// <inheritdoc />
    /// <remarks>A wheel, as iOS's picker (<c>UIPickerView</c>).</remarks>
    public override bool PickerPaneShowsWheel => true;

    /// <inheritdoc />
    /// <remarks>iOS: 10.</remarks>
    public override double DefaultSheetCornerRadius => 10;

    /// <inheritdoc />
    /// <remarks>iOS: the page shows 10 below the status bar behind a full sheet.</remarks>
    public override double SheetTopMargin => 10;

    /// <inheritdoc />
    /// <remarks>iOS's grabber: 36 × 5.</remarks>
    public override Size SheetGrabberSize => new(36, 5);

    /// <inheritdoc />
    /// <remarks>iOS: the grabber 5 below the top.</remarks>
    public override double SheetGrabberBandHeight => 15;

    /// <inheritdoc />
    /// <remarks>Apple's rubber-band bounce.</remarks>
    public override SkUiOverscrollMode BaseOverscroll => SkUiOverscrollMode.Bounce;

    /// <inheritdoc />
    /// <remarks>An inline indicator above the content (UIRefreshControl).</remarks>
    public override SkUiRefreshStyle BaseRefreshStyle => SkUiRefreshStyle.Inline;

    /// <inheritdoc />
    /// <remarks>iOS's spring-like curve.</remarks>
    protected override SkUiTransition GetTransitionCore(SkUiTransitionKind kind) => kind switch
    {
        SkUiTransitionKind.Switch => SkUiTransition.FromMilliseconds(300, SkUiEasings.IosStandard),
        SkUiTransitionKind.IndicatorPosition => SkUiTransition.FromMilliseconds(300, SkUiEasings.IosStandard),
        SkUiTransitionKind.PickerOpen => SkUiTransition.FromMilliseconds(350, SkUiEasings.IosStandard),
        SkUiTransitionKind.Release => SkUiTransition.FromMilliseconds(250, Easing.CubicOut),
        // UITableView's row animations: about 0.3 s, fades and moves together.
        SkUiTransitionKind.ItemInsert or SkUiTransitionKind.ItemRemove => SkUiTransition.FromMilliseconds(300, Easing.CubicInOut),
        SkUiTransitionKind.ItemMove => SkUiTransition.FromMilliseconds(300, SkUiEasings.IosStandard),
        SkUiTransitionKind.SegmentSelection => SkUiTransition.FromMilliseconds(300, SkUiEasings.IosStandard),
        _ => base.GetTransitionCore(kind)
    };

    /// <inheritdoc />
    /// <remarks>iOS 26's switch: 63 × 28 with a 37 × 24 capsule thumb.</remarks>
    public override Size DefaultSwitchSize => new(63, 28);

    /// <inheritdoc />
    public override float SwitchThumbWidth => 37;

    /// <inheritdoc />
    /// <remarks>iOS has no check box; MAUI draws an 18 pt circle with a check mark.</remarks>
    public override Size DefaultCheckBoxSize => new(18, 18);

    /// <inheritdoc />
    public override float GetCheckBoxCornerRadius(float size) => size / 2;

    /// <inheritdoc />
    public override float CheckBoxBorderWidth => 1.5f;

    /// <inheritdoc />
    /// <remarks>MAUI's radio button template: a 21 pt ring 2 pt wide around an 11 pt dot, 6 pt from the content.</remarks>
    public override Size DefaultRadioButtonSize => new(21, 21);

    /// <inheritdoc />
    public override float RadioRingFraction => 2f / 21;

    /// <inheritdoc />
    public override float RadioDotRadiusFraction => 5.5f / 21;

    /// <inheritdoc />
    public override double DefaultRadioButtonContentSpacing => 6;

    /// <inheritdoc />
    /// <remarks>
    /// 7 pt on every side: MAUI's template lays out 41 pt around its text (the 21 pt circle, 6 pt to the text, 7 pt on
    /// each side), measured on iOS 26 against a label of the same text.
    /// </remarks>
    public override Thickness RadioButtonPadding => new(7);

    /// <inheritdoc />
    /// <remarks>A native button's corners are square unless it sets <c>CornerRadius</c>.</remarks>
    public override double DefaultButtonCornerRadius => 0;

    /// <inheritdoc />
    /// <remarks>A system button: 36 pt, 13.5 pt from the text on each side.</remarks>
    public override double DefaultButtonMinimumHeight => 36;

    /// <inheritdoc />
    public override Thickness DefaultButtonPadding => new(13.5, 7);

    /// <inheritdoc />
    /// <remarks>iOS 26's slider: a white 37 × 24 capsule thumb with a soft shadow over a 6 pt track as long as the slider.</remarks>
    public override float SliderThumbRadius => 12;

    /// <inheritdoc />
    public override Color DefaultSliderThumbColor => Colors.White;

    /// <inheritdoc />
    public override float SliderThumbWidth => 37;

    /// <inheritdoc />
    public override float SliderThumbTravelInset => 18.5f;

    /// <inheritdoc />
    public override float SliderTrackInset => 0;

    /// <inheritdoc />
    public override float SliderTrackHeight => 6;

    /// <inheritdoc />
    public override bool SliderThumbHasShadow => true;

    /// <inheritdoc />
    public override double DefaultSliderThickness => 34;

    /// <inheritdoc />
    /// <remarks>A rounded text field's 5 pt corners.</remarks>
    public override float FieldCornerRadius => 5;

    /// <inheritdoc />
    /// <remarks>A rounded text field, 34 pt high; MAUI's picker has no arrow.</remarks>
    public override double DefaultTextFieldMinimumHeight => 34;

    /// <inheritdoc />
    public override Thickness TextFieldPadding => new(7, 6);

    /// <inheritdoc />
    public override double DefaultPickerMinimumHeight => 34;

    /// <inheritdoc />
    public override Thickness PickerFieldPadding => new(14, 6);

    /// <inheritdoc />
    /// <remarks>MAUI's picker has no arrow; a picker's <c>IsChevronVisible</c> shows one in the base look's 32.</remarks>
    public override double PickerChevronWidth => 0;

    /// <inheritdoc />
    public override SkUiActivityIndicatorStyle ActivityIndicatorStyle => SkUiActivityIndicatorStyle.Spokes;

    /// <inheritdoc />
    /// <remarks>MAUI's activity indicator is UIKit's medium one: 20 pt, 8 spokes.</remarks>
    public override Size DefaultActivityIndicatorSize => new(20, 20);

    /// <inheritdoc />
    public override int ActivityIndicatorSpokeCount => 8;

    /// <inheritdoc />
    /// <remarks>Thin indicators that do not grow.</remarks>
    public override double ScrollBarThickness => 3;

    /// <inheritdoc />
    public override double ScrollBarExpandedThickness => 3;

    /// <inheritdoc />
    /// <remarks>CoreText tracks text by the font's <c>trak</c> table.</remarks>
    public override bool AppliesFontTracking => true;

    /// <inheritdoc />
    /// <remarks>CoreText draws the system font at the optical size of its point size.</remarks>
    public override bool AppliesOpticalSize => true;

    /// <inheritdoc />
    /// <remarks>
    /// 14 pt in the system font (SF), as MAUI's native controls with no font size (<c>UIFont.SystemFontSize</c>), not UIKit's
    /// 17 pt body text style. The Mac look inherits it, drawn at 77% by Mac Catalyst's iPad idiom as MAUI's labels are.
    /// </remarks>
    public override double DefaultFontSize => 14;

    /// <inheritdoc />
    public override SkUiColorScheme GetColorScheme(bool isDark) => isDark ? IosSkUiColorScheme.Dark : IosSkUiColorScheme.Light;

    // Calendars (1.15): UIKit's calendar view. Today is its number in the accent (no ring); the selected day a light tint of the
    // accent with the number in the accent; plain accent chevrons (the default drawing without a background).

    /// <inheritdoc />
    public override SkUiCalendarTodayStyle CalendarTodayStyle => SkUiCalendarTodayStyle.Text;

    /// <inheritdoc />
    /// <remarks>UIKit's selected day: the accent at about an eighth.</remarks>
    public override SKColor CalendarSelectionColor(SKColor accent) => accent.WithAlpha((byte)Math.Round(accent.Alpha * 0.14));

    /// <inheritdoc />
    /// <remarks>On the light tint, the number in the selection's own color; on a solid selection (the app's), white or near black.</remarks>
    public override SKColor CalendarSelectedTextColor(SKColor selection, SKColor baseColor, SKColor text) =>
        selection.Alpha < 128 ? baseColor : CalendarContrast(selection);

    /// <inheritdoc />
    public override double CalendarDayNameFontSize => 13;

    /// <inheritdoc />
    public override double CalendarFontSize => 20;

    /// <inheritdoc />
    /// <remarks>iOS 26's segmented control: a capsule track with a raised thumb that slides.</remarks>
    public override SkUiSegmentedStyle SegmentedStyle => SkUiSegmentedStyle.Thumb;

    /// <inheritdoc />
    /// <remarks>UISegmentedControl's 32 pt height, a capsule (the radius is half of it), the thumb 2 pt inside the track.</remarks>
    public override SkUiSegmentedMetrics SegmentedMetrics => new(32, 2, 0, 12, 16, 18, 6, 0);
}
