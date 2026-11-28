using System.Reflection;
using System.Windows.Input;
using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The pilot of decision D13 (plan 1.19, proposed): the fluent setters of <see cref="SkUiCoreLabel"/>,
/// <see cref="SkUiCoreButton"/> and <see cref="SkUiCoreChip"/>, and <see cref="SkUiCoreNode"/>'s <c>SetMinimumHeight</c>, are
/// generic extension members that return the receiver's own type. Most checks here are compile-time: a test that builds
/// shows the call resolved to the type it names.
/// </summary>
public class FluentExtensionSetterTests
{
    /// <summary>
    /// An app's subclass: it gets the library's setters with its own return type, and adds its own the same way. Not sealed:
    /// a sealed type cannot be a constraint (CS0701), so a sealed type's own setters would be plain <c>this BrandButton</c> ones.
    /// </summary>
    internal class BrandButton : SkUiCoreButton
    {
        public string? Brand { get; set; }
    }

    /// <summary>A type outside the label family with a property named as a label's.</summary>
    internal class Swatch
    {
        public Color TextColor { get; set; } = Colors.Black;
    }

    [Fact]
    public void ABaseSetterThenADerivedSetterChainsOnTheDerivedType()
    {
        // Label's SetText, node's SetMinimumHeight, button's SetCommand, chip's SetKind: each returns SkUiCoreChip.
        var command = new SkUiCoreCommand(() => { });
        SkUiCoreChip chip = new SkUiCoreChip().SetText("Tag").SetMinimumHeight(40).SetCommand(command).SetKind(SkUiChipKind.Filter)
            .SetCornerRadius(4);
        Assert.Equal("Tag", chip.Text);
        Assert.Equal(40, chip.MinimumHeight);
        Assert.Same(command, chip.Command);
        Assert.Equal(SkUiChipKind.Filter, chip.Kind);
        Assert.Equal(new CornerRadius(4), chip.CornerRadii);

        // Before the pilot SetFillColor came from a `new` wrapper on the button; the label's own now serves both.
        SkUiCoreButton button = new SkUiCoreButton().SetFillColor(Colors.Red).SetBorderWidth(2).SetClicked(() => { });
        Assert.Equal(Colors.Red, button.FillColor);
        Assert.Equal(2, button.BorderWidth);
        Assert.NotNull(button.Command);
    }

    [Fact]
    public void AnAppSubclassKeepsItsTypeThroughTheChain()
    {
        BrandButton button = new BrandButton().SetText("Buy").SetTextColor(Colors.White).SetImageSource(null).SetBrand("house");
        Assert.Equal("Buy", button.Text);
        Assert.Equal("house", button.Brand);
    }

    [Fact]
    public void SameNamedExtensionsOnUnrelatedTypesResolveByConstraint()
    {
        // SkUiCoreLabelExtensions.SetTextColor (T : SkUiCoreLabel) and SwatchExtensions.SetTextColor (T : Swatch) are both
        // candidates at each call; the one whose constraint fails is dropped (C# 7.3+), so neither call is ambiguous.
        SkUiCoreLabel label = new SkUiCoreLabel().SetTextColor(Colors.Red);
        Swatch swatch = new Swatch().SetTextColor(Colors.Blue);
        Assert.Equal(Colors.Red, label.TextColor);
        Assert.Equal(Colors.Blue, swatch.TextColor);

        // An instance method wins over an applicable extension: a subclass's own SetTextColor shadows the label's, and the
        // chain continues from the type that method returns (a leftover `new` wrapper does the same to a migration).
        var shadowing = new ShadowingLabel();
        SkUiCoreLabel returned = shadowing.SetTextColor(Colors.Green);
        Assert.True(shadowing.OwnSetterCalled);
        Assert.Equal(typeof(SkUiCoreLabel), typeof(ShadowingLabel).GetMethod(nameof(ShadowingLabel.SetTextColor))!.ReturnType);
        Assert.Same(shadowing, returned);
    }

    /// <summary>A subclass with an instance <c>SetTextColor</c> returning the base type, as a leftover wrapper would.</summary>
    private sealed class ShadowingLabel : SkUiCoreLabel
    {
        public bool OwnSetterCalled { get; private set; }

        public SkUiCoreLabel SetTextColor(Color value)
        {
            OwnSetterCalled = true;
            TextColor = value;
            return this;
        }
    }

    [Fact]
    public void TheClassicStaticFormAndMethodGroupsWork()
    {
        var button = new SkUiCoreButton();
        SkUiCoreButton viaStatic = SkUiCoreLabelExtensions.SetText(button, "a");
        Assert.Same(button, viaStatic);
        Func<string?, SkUiCoreButton> setText = button.SetText;
        Assert.Same(button, setText("b"));
        Assert.Equal("b", button.Text);
    }

    [Fact]
    public void SettersValidateAsThePropertyDoesAndKeepTheValue()
    {
        var label = new SkUiCoreButton().SetFontSize(12);
        Assert.Throws<ArgumentOutOfRangeException>(() => label.SetFontSize(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.FontSize = double.NaN);
        Assert.Throws<ArgumentOutOfRangeException>(() => label.SetCornerRadius(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.SetMinimumHeight(double.PositiveInfinity));
        Assert.Throws<ArgumentNullException>(() => label.SetTextColor(null!));
        Assert.Equal(12, label.FontSize);
        Assert.Equal(0, label.MinimumHeight);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiCoreChip().SetBadgeFontSize(-2));
        Assert.Throws<InvalidOperationException>(() =>
        {
            var span = new SkUiCoreSpan();
            new SkUiCoreLabel().SetSpans(span);
            new SkUiCoreLabel().SetSpans(span); // a span belongs to one label
        });
    }

    [Fact]
    public void SettingTextToNullStoresEmpty()
    {
        var label = new SkUiCoreLabel().SetText("a").SetText(null);
        Assert.Equal(string.Empty, label.Text);
        label.Text = null;
        Assert.Equal(string.Empty, label.Text);
    }

    /// <summary>
    /// <c>SetMinimumHeight</c> was virtual: the button, the text fields and the pickers overrode it to note an explicit
    /// minimum. The node notes it now, on every path (property or setter), also for 0.
    /// </summary>
    [Fact]
    public void AnExplicitMinimumHeightReplacesTheControlsDefaultOnEveryPath()
    {
        using var _ = SkUiTestHelpers.UseBundledFont();
        const string Family = SkUiTestHelpers.BundledFontFamily;
        foreach (var make in (Func<SkUiCoreNode>[])[
                     // Small text, so the control's default minimum is what gives the height.
                     () => new SkUiCoreButton().SetText("Save").SetFontFamily(Family).SetFontSize(4).SetPadding(new Thickness(1)),
                     () => new SkUiCoreEntry().SetText("Save").SetFontFamily(Family).SetFontSize(4),
                     () => new SkUiCorePicker().SetFontFamily(Family).SetFontSize(4),
                 ])
        {
            var byDefault = Height(make());
            var viaSetter = make().SetMinimumHeight(0);
            var viaProperty = make();
            viaProperty.MinimumHeight = 0;
            var name = make().GetType().Name;
            Assert.True(Height(viaSetter) < byDefault, $"{name}: {Height(viaSetter)} < {byDefault}");
            Assert.Equal(Height(viaSetter), Height(viaProperty), 3);

            // Measured first, then set to the value it already has (0): the default goes, so it measures again.
            var measured = make();
            Assert.Equal(byDefault, Height(measured), 3);
            measured.SetMinimumHeight(0);
            Assert.Equal(Height(viaSetter), Height(measured), 3);

            // An invalid value throws and leaves the default in place.
            var rejected = make();
            Assert.Throws<ArgumentOutOfRangeException>(() => rejected.SetMinimumHeight(double.NaN));
            Assert.Equal(byDefault, Height(rejected), 3);
        }

        static double Height(SkUiCoreNode node)
        {
            node.Measure(300, double.PositiveInfinity);
            return node.DesiredSize.Height;
        }
    }

    /// <summary>
    /// An instance <c>SetX</c> left on a type, or added to a derived one, would win over the generic extension and give the
    /// chain its own return type again. The pilot types declare none; their setters are generic extension methods.
    /// </summary>
    [Fact]
    public void PilotTypesDeclareNoInstanceSetters()
    {
        Type[] pilot = [typeof(SkUiCoreLabel), typeof(SkUiCoreButton), typeof(SkUiCoreChip)];
        var leftovers = pilot.SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.Name.StartsWith("Set", StringComparison.Ordinal) && !m.IsSpecialName)
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}");
        Assert.Empty(leftovers);
        Assert.DoesNotContain(typeof(SkUiCoreNode).GetMethods(), m => m.Name == "SetMinimumHeight");

        foreach (var type in pilot)
        {
            var setters = FluentSetter.Of(type, declaredOnly: true).ToList();
            Assert.NotEmpty(setters);
            Assert.All(setters, s => Assert.True(s.IsExtension && s.ReturnType == type, $"{type.Name}.{s.Name}"));
        }
        Assert.Contains(FluentSetter.Of(typeof(SkUiCoreChip)), s => s.Name == "SetText" && s.ReturnType == typeof(SkUiCoreChip));
    }
}

/// <summary>A same-named extension for an unrelated type, in its own static class (two in one class would clash, CS0111).</summary>
internal static class SwatchExtensions
{
    extension<T>(T swatch) where T : FluentExtensionSetterTests.Swatch
    {
        public T SetTextColor(Color value)
        {
            swatch.TextColor = value;
            return swatch;
        }
    }
}

/// <summary>The app's own setter for its subclass, written the library's way.</summary>
internal static class BrandButtonExtensions
{
    public static T SetBrand<T>(this T button, string? value) where T : FluentExtensionSetterTests.BrandButton
    {
        button.Brand = value;
        return button;
    }
}
