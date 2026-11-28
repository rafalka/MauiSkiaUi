using System.Windows.Input;
using MauiSkiaUi.Core;

namespace MauiSkiaUi;

/// <summary>
/// The fluent setters of <see cref="SkUiCoreNode"/> that are extension members so far: the pilot moved <c>SetMinimumHeight</c> (a
/// virtual method before); the others are still instance methods returning <see cref="SkUiCoreNode"/>. Each one here returns the
/// receiver's own type, so <c>new SkUiCoreButton().SetMinimumHeight(40).SetText("OK")</c> chains.
/// </summary>
/// <remarks>
/// A setter assigns the property, which validates (an invalid value throws, as the property setter does) and invalidates.
/// Pilot of the 1.19 decision D13 (proposed; see <c>docs/design/ImplementationPlan-1.19.md</c>).
/// </remarks>
public static class SkUiCoreNodeExtensions
{
    /// <param name="node">The node to set the property on; it is returned.</param>
    /// <typeparam name="T">The node's type, returned for chaining.</typeparam>
    extension<T>(T node) where T : SkUiCoreNode
    {
        /// <summary>
        /// Sets <see cref="SkUiCoreNode.MinimumHeight"/> in DIPs (finite, not negative). Set, also to 0, it replaces a control's
        /// default minimum height (buttons, text fields and pickers have the look's).
        /// </summary>
        public T SetMinimumHeight(double value)
        {
            node.MinimumHeight = value;
            return node;
        }
    }
}

/// <summary>
/// The fluent setters of <see cref="SkUiCoreLabel"/>, for it and the types derived from it (buttons, chips). Each one is an
/// extension member generic in the receiver, so it returns the receiver's own type:
/// <c>new SkUiCoreChip().SetText("Tag").SetIsSelected(true)</c> chains, and so does an app's subclass.
/// </summary>
/// <remarks>
/// A setter assigns the property, which validates (an invalid value throws, as the property setter does) and invalidates.
/// Pilot of the 1.19 decision D13 (proposed; see <c>docs/design/ImplementationPlan-1.19.md</c>).
/// </remarks>
public static class SkUiCoreLabelExtensions
{
    /// <param name="label">The label to set the property on; it is returned.</param>
    /// <typeparam name="T">The label's type, returned for chaining.</typeparam>
    extension<T>(T label) where T : SkUiCoreLabel
    {
        /// <summary>Sets <see cref="SkUiCoreLabel.TextRendering"/>.</summary>
        public T SetTextRendering(SkUiTextRendering value)
        {
            label.TextRendering = value;
            return label;
        }

        /// <summary>Sets <see cref="SkUiCoreLabel.TextDirection"/>.</summary>
        public T SetTextDirection(SkUiTextDirection value)
        {
            label.TextDirection = value;
            return label;
        }

        /// <summary>
        /// Sets <see cref="SkUiCoreLabel.Text"/> (<c>null</c>: empty). Clears <see cref="SkUiCoreLabel.Spans"/> (text replaces
        /// formatted text, as on MAUI's Label).
        /// </summary>
        public T SetText(string? value)
        {
            label.Text = value;
            return label;
        }

        /// <summary>Sets <see cref="SkUiCoreLabel.TextType"/>.</summary>
        public T SetTextType(TextType value)
        {
            label.TextType = value;
            return label;
        }

        /// <summary>Sets bold and italic flags.</summary>
        public T SetFontAttributes(FontAttributes value)
        {
            label.FontAttributes = value;
            return label;
        }

        /// <summary>Sets the maximum number of lines (-1, 0 or less: no limit).</summary>
        public T SetMaxLines(int value)
        {
            label.MaxLines = value;
            return label;
        }

        /// <summary>Sets the line height multiplier (-1, 0 or less: the font's).</summary>
        public T SetLineHeight(double value)
        {
            label.LineHeight = value;
            return label;
        }

        /// <summary>Sets the spacing between characters in DIPs.</summary>
        public T SetCharacterSpacing(double value)
        {
            label.CharacterSpacing = value;
            return label;
        }

        /// <summary>Sets <see cref="SkUiCoreLabel.FontFeatures"/>.</summary>
        public T SetFontFeatures(SkUiFontFeatures? value)
        {
            label.FontFeatures = value;
            return label;
        }

        /// <summary>Sets underline / strikethrough.</summary>
        public T SetTextDecorations(TextDecorations value)
        {
            label.TextDecorations = value;
            return label;
        }

        /// <summary>Sets the case transform of the displayed text.</summary>
        public T SetTextTransform(TextTransform value)
        {
            label.TextTransform = value;
            return label;
        }

        /// <summary>Sets <see cref="SkUiCoreLabel.ShrinkToFit"/>.</summary>
        public T SetShrinkToFit(bool value)
        {
            label.ShrinkToFit = value;
            return label;
        }

        /// <summary>Sets <see cref="SkUiCoreLabel.MinimumFontScale"/> (more than 0, at most 1).</summary>
        public T SetMinimumFontScale(double value)
        {
            label.MinimumFontScale = value;
            return label;
        }

        /// <summary>Sets <see cref="SkUiCoreLabel.GrowToFill"/>.</summary>
        public T SetGrowToFill(bool value)
        {
            label.GrowToFill = value;
            return label;
        }

        /// <summary>Sets <see cref="SkUiCoreLabel.MaximumFontScale"/> (finite, at least 1).</summary>
        public T SetMaximumFontScale(double value)
        {
            label.MaximumFontScale = value;
            return label;
        }

        /// <summary>Sets <see cref="SkUiCoreLabel.AllowsTightening"/>.</summary>
        public T SetAllowsTightening(bool value)
        {
            label.AllowsTightening = value;
            return label;
        }

        /// <summary>Sets foreground color.</summary>
        public T SetTextColor(Color value)
        {
            label.TextColor = value;
            return label;
        }

        /// <summary>Sets font size in DIPs.</summary>
        public T SetFontSize(double value)
        {
            label.FontSize = value;
            return label;
        }

        /// <summary>Sets <see cref="SkUiCoreLabel.FontAutoScalingEnabled"/>.</summary>
        public T SetFontAutoScalingEnabled(bool value)
        {
            label.FontAutoScalingEnabled = value;
            return label;
        }

        /// <summary>Sets font family (registry or system name).</summary>
        public T SetFontFamily(string? value)
        {
            label.FontFamily = value;
            return label;
        }

        /// <summary>Sets the chrome fill color.</summary>
        public T SetFillColor(Color value)
        {
            label.FillColor = value;
            return label;
        }

        /// <summary>Sets border color.</summary>
        public T SetBorderColor(Color value)
        {
            label.BorderColor = value;
            return label;
        }

        /// <summary>Sets border width in DIPs.</summary>
        public T SetBorderWidth(double value)
        {
            label.BorderWidth = value;
            return label;
        }

        /// <summary>Sets the per-corner radii in DIPs (marks them as app-explicit so look swaps do not replace them).</summary>
        public T SetCornerRadii(Microsoft.Maui.CornerRadius value)
        {
            label.CornerRadii = value;
            return label;
        }

        /// <summary>Sets text inset in DIPs.</summary>
        public T SetPadding(Thickness value)
        {
            label.Padding = value;
            return label;
        }

        /// <summary>Sets horizontal text alignment within the arranged slot.</summary>
        public T SetHorizontalTextAlignment(TextAlignment value)
        {
            label.HorizontalTextAlignment = value;
            return label;
        }

        /// <summary>Sets vertical text alignment within the arranged slot.</summary>
        public T SetVerticalTextAlignment(TextAlignment value)
        {
            label.VerticalTextAlignment = value;
            return label;
        }

        /// <summary>Sets wrapping / truncation (same semantics as <see cref="SkUiLabel.LineBreakMode"/>).</summary>
        public T SetLineBreakMode(Microsoft.Maui.LineBreakMode value)
        {
            label.LineBreakMode = value;
            return label;
        }

        /// <summary>Sets the custom line breaker (<c>null</c>: <see cref="SkUiCoreLabel.LineBreakMode"/>).</summary>
        public T SetLineBreaker(SkUiTextLineBreaker? value)
        {
            label.LineBreaker = value;
            return label;
        }

        /// <summary>
        /// Shows <paramref name="spans"/> instead of <see cref="SkUiCoreLabel.Text"/>, which is cleared (as on MAUI's Label);
        /// <c>null</c> or none: back to <see cref="SkUiCoreLabel.Text"/>. A span belongs to one label at a time.
        /// </summary>
        /// <exception cref="InvalidOperationException">A span is shown by another label, or appears twice.</exception>
        public T SetSpans(params IEnumerable<SkUiCoreSpan>? spans)
        {
            label.ReplaceSpans(spans);
            return label;
        }

        /// <summary>
        /// Sets all four <see cref="SkUiCoreLabel.CornerRadii"/> to <paramref name="value"/> DIPs (app-explicit, so look swaps do
        /// not replace them).
        /// </summary>
        public T SetCornerRadius(double value)
        {
            if (!double.IsFinite(value) || value < 0)
                throw new ArgumentOutOfRangeException(nameof(value), value, "The corner radius must be finite and non-negative.");
            label.CornerRadii = new Microsoft.Maui.CornerRadius(value);
            return label;
        }
    }
}

/// <summary>
/// The fluent setters of <see cref="SkUiCoreButton"/>, for it and the types derived from it (chips). Each one is an extension
/// member generic in the receiver, so it returns the receiver's own type:
/// <c>new SkUiCoreChip().SetText("Tag").SetIsSelected(true)</c> chains, and so does an app's subclass.
/// </summary>
/// <remarks>
/// A setter assigns the property, which validates (an invalid value throws, as the property setter does) and invalidates.
/// Pilot of the 1.19 decision D13 (proposed; see <c>docs/design/ImplementationPlan-1.19.md</c>).
/// </remarks>
public static class SkUiCoreButtonExtensions
{
    /// <param name="button">The button to set the property on; it is returned.</param>
    /// <typeparam name="T">The button's type, returned for chaining.</typeparam>
    extension<T>(T button) where T : SkUiCoreButton
    {
        /// <summary>Sets <see cref="SkUiCoreButton.ImageSource"/> (<c>null</c>: no image).</summary>
        public T SetImageSource(SkUiImageSource? value)
        {
            button.ImageSource = value;
            return button;
        }

        /// <summary>Sets <see cref="SkUiCoreButton.ContentLayout"/>.</summary>
        public T SetContentLayout(Button.ButtonContentLayout value)
        {
            button.ContentLayout = value;
            return button;
        }

        /// <summary>Sets <see cref="SkUiCoreButton.DisabledFillColor"/> (<c>null</c>: the default rule).</summary>
        public T SetDisabledFillColor(Color? value)
        {
            button.DisabledFillColor = value;
            return button;
        }

        /// <summary>Sets the tap <see cref="SkUiCoreButton.Command"/>.</summary>
        public T SetCommand(ICommand? value)
        {
            button.Command = value;
            return button;
        }

        /// <summary>Sets the command parameter.</summary>
        public T SetCommandParameter(object? value)
        {
            button.CommandParameter = value;
            return button;
        }

        /// <summary>
        /// Convenience: assigns a <see cref="SkUiCoreCommand"/> that invokes <paramref name="execute"/> (<c>null</c>: no command).
        /// Prefer <c>SetCommand</c> when the caller already owns an <see cref="ICommand"/>.
        /// </summary>
        public T SetClicked(Action? execute)
        {
            button.Command = execute is null ? null : new SkUiCoreCommand(execute);
            return button;
        }
    }
}

/// <summary>
/// The fluent setters of <see cref="SkUiCoreChip"/>. Each one is an extension member generic in
/// the receiver, so it returns the receiver's own type: <c>new SkUiCoreChip().SetText("Tag").SetIsSelected(true)</c> chains,
/// and so does an app's subclass.
/// </summary>
/// <remarks>
/// A setter assigns the property, which validates (an invalid value throws, as the property setter does) and invalidates.
/// Pilot of the 1.19 decision D13 (proposed; see <c>docs/design/ImplementationPlan-1.19.md</c>).
/// </remarks>
public static class SkUiCoreChipExtensions
{
    /// <param name="chip">The chip to set the property on; it is returned.</param>
    /// <typeparam name="T">The chip's type, returned for chaining.</typeparam>
    extension<T>(T chip) where T : SkUiCoreChip
    {
        /// <summary>Sets <see cref="SkUiCoreChip.Kind"/>.</summary>
        public T SetKind(SkUiChipKind value)
        {
            chip.Kind = value;
            return chip;
        }

        /// <summary>Sets <see cref="SkUiCoreChip.IsSelected"/>.</summary>
        public T SetIsSelected(bool value)
        {
            chip.IsSelected = value;
            return chip;
        }

        /// <summary>Sets <see cref="SkUiCoreChip.ShowsRemoveButton"/>.</summary>
        public T SetShowsRemoveButton(bool value)
        {
            chip.ShowsRemoveButton = value;
            return chip;
        }

        /// <summary>Sets <see cref="SkUiCoreChip.BadgeText"/>.</summary>
        public T SetBadgeText(string? value)
        {
            chip.BadgeText = value;
            return chip;
        }

        /// <summary>Sets <see cref="SkUiCoreChip.BadgeColor"/>.</summary>
        public T SetBadgeColor(Color? value)
        {
            chip.BadgeColor = value;
            return chip;
        }

        /// <summary>Sets <see cref="SkUiCoreChip.BadgeTextColor"/>.</summary>
        public T SetBadgeTextColor(Color? value)
        {
            chip.BadgeTextColor = value;
            return chip;
        }

        /// <summary>Sets <see cref="SkUiCoreChip.BadgeFontSize"/>: DIPs, or -1 for the look's.</summary>
        public T SetBadgeFontSize(double value)
        {
            chip.BadgeFontSize = value;
            return chip;
        }

        /// <summary>Sets <see cref="SkUiCoreChip.BadgeFontFamily"/>.</summary>
        public T SetBadgeFontFamily(string? value)
        {
            chip.BadgeFontFamily = value;
            return chip;
        }

        /// <summary>Sets <see cref="SkUiCoreChip.BadgeFontAttributes"/>.</summary>
        public T SetBadgeFontAttributes(FontAttributes value)
        {
            chip.BadgeFontAttributes = value;
            return chip;
        }

        /// <summary>Sets <see cref="SkUiCoreChip.SelectedColor"/>.</summary>
        public T SetSelectedColor(Color? value)
        {
            chip.SelectedColor = value;
            return chip;
        }

        /// <summary>Sets <see cref="SkUiCoreChip.StrokeColor"/>.</summary>
        public T SetStrokeColor(Color? value)
        {
            chip.StrokeColor = value;
            return chip;
        }

        /// <summary>Sets <see cref="SkUiCoreChip.RemoveCommand"/>.</summary>
        public T SetRemoveCommand(ICommand? value)
        {
            chip.RemoveCommand = value;
            return chip;
        }
    }
}
