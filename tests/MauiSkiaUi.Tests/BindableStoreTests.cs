using System.Reflection;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// CLR getters of drawn controls read the bindable store, as MAUI's do, so a drawn control works as a binding source:
/// MAUI raises <c>PropertyChanged</c> before a property's change callback, so a getter backed by a field that the
/// callback updates would read the old value. Direct <c>Set*</c> setters write the store too.
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class BindableStoreTests
{
    private static string Bound(BindableObject source, BindableProperty property, object value)
    {
        var target = new Label();
        target.SetBinding(Label.TextProperty, new Binding(property.PropertyName, source: source, stringFormat: "{0}"));
        source.SetValue(property, value);
        return target.Text;
    }

    [Fact]
    public void DrawnControlsAreBindingSourcesThatSeeNewValues()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        Assert.Equal("b", Bound(new SkUiLabel { Text = "a" }, SkUiLabel.TextProperty, "b"));
        Assert.Equal(Colors.Red.ToString(), Bound(new SkUiSwitch(), SkUiSwitch.OnColorProperty, Colors.Red));
        Assert.Equal("0.5", Bound(new SkUiSlider(), SkUiSlider.ValueProperty, 0.5).Replace(',', '.'));
        Assert.Equal("0.5", Bound(new SkUiRangeSlider(), SkUiRangeSlider.RangeEndProperty, 0.5).Replace(',', '.'));
        Assert.Equal("3", Bound(new SkUiRating(), SkUiRating.ValueProperty, 2.6)); // coerced to whole items
        Assert.Equal("1", Bound(new SkUiProgressBar(), SkUiProgressBar.ProgressProperty, 3d)); // coerced, as MAUI
        Assert.Equal("True", Bound(new SkUiCheckBox(), SkUiToggleControl.IsCheckedProperty, true));
        Assert.Equal("Horizontal", Bound(new SkUiScrollView(), SkUiScrollView.OrientationProperty, ScrollOrientation.Horizontal));
    }

    [Fact]
    public void DirectSettersAreTheMauiProperty()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var label = new SkUiLabel();
        var target = new Label();
        target.SetBinding(Label.TextProperty, new Binding(nameof(SkUiLabel.Text), source: label));
        label.SetText("fluent");
        Assert.Equal("fluent", target.Text);
        Assert.Equal("fluent", label.GetValue(SkUiLabel.TextProperty));

        var box = new SkUiCheckBox();
        box.SetCheckState(SkUiCheckState.Checked);
        Assert.True((bool)box.GetValue(SkUiToggleControl.IsCheckedProperty));
        var slider = new SkUiSlider().SetMaximum(10).SetSliderValue(20);
        Assert.Equal((10d, 10d), (slider.Maximum, slider.Value));
        slider.SetMaximum(30);
        Assert.Equal(20d, slider.Value); // the requested value comes back when the range widens
        var range = new SkUiRangeSlider().SetMaximum(10).SetRangeStart(4).SetRangeEnd(20);
        Assert.Equal((4d, 10d), ((double)range.GetValue(SkUiRangeSlider.RangeStartProperty), (double)range.GetValue(SkUiRangeSlider.RangeEndProperty)));
        range.SetMaximum(30);
        Assert.Equal(20d, range.RangeEnd);
        var rating = new SkUiRating().SetMaximum(3).SetRatingValue(5);
        Assert.Equal(3d, (double)rating.GetValue(SkUiRating.ValueProperty));
        Assert.Throws<ArgumentOutOfRangeException>(() => rating.SetRatingValue(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.SetFontSize(-1));
        Assert.Equal(label.FontSize, (double)label.GetValue(SkUiLabel.FontSizeProperty)); // an invalid value never reaches the store
    }

    [Fact]
    public void XReferenceBindingsAndTriggersFollowDrawnControls()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        const string xaml = """
            <ContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
              <sk:SkUiVerticalStackLayout>
                <sk:SkUiCheckBox x:Name="Agree" />
                <sk:SkUiButton x:Name="Submit" Text="Submit" IsEnabled="{Binding IsChecked, Source={x:Reference Agree}}" />
                <sk:SkUiLabel x:Name="Status" Text="{Binding Text, Source={x:Reference Submit}, StringFormat='Button: {0}'}" />
              </sk:SkUiVerticalStackLayout>
            </ContentView>
            """;
        var root = new ContentView();
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(root, xaml);
        var stack = (SkUiVerticalStackLayout)root.Content;
        var (agree, submit, status) = ((SkUiCheckBox)stack.Children[0], (SkUiButton)stack.Children[1], (SkUiLabel)stack.Children[2]);
        Assert.False(submit.IsEnabled);
        agree.IsChecked = true;
        Assert.True(submit.IsEnabled);
        submit.SetText("Send");
        Assert.Equal("Button: Send", status.Text);

        var trigger = new DataTrigger(typeof(SkUiLabel)) { Binding = new Binding(nameof(SkUiCheckBox.IsChecked), source: agree), Value = false };
        trigger.Setters.Add(new Setter { Property = SkUiLabel.TextColorProperty, Value = Colors.Gray });
        status.Triggers.Add(trigger);
        agree.SetIsChecked(false);
        Assert.Equal(Colors.Gray, status.TextColor);
    }

    [Fact]
    public void ADirectSetterIsALocalValueOverAStyle()
    {
        var style = new Style(typeof(SkUiLabel)) { Setters = { new Setter { Property = SkUiLabel.TextColorProperty, Value = Colors.Red } } };
        var label = new SkUiLabel { Style = style };
        label.SetTextColor(Colors.Red); // as the property setter: a local value, also when it repeats the style's
        label.Style = new Style(typeof(SkUiLabel)) { Setters = { new Setter { Property = SkUiLabel.TextColorProperty, Value = Colors.Blue } } };
        Assert.Equal(Colors.Red, label.TextColor);
        label.ClearValue(SkUiLabel.TextColorProperty);
        Assert.Equal(Colors.Blue, label.TextColor);
    }

    [Fact]
    public void InvalidValuesNeverReachTheControl()
    {
        var label = new SkUiLabel { FontSize = 20, BorderWidth = 2 };
        // Fluent setters throw first.
        Assert.Throws<ArgumentOutOfRangeException>(() => label.SetFontSize(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.SetBorderWidth(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.SetCornerRadii(new CornerRadius(-1, 0, 0, 0)));
        Assert.Throws<ArgumentNullException>(() => label.SetTextColor(null!));
        // Property setters, XAML, bindings and styles: MAUI ignores a value the property's validation rejects.
        label.FontSize = double.NaN;
        label.BorderWidth = -1;
        label.TextColor = null!;
        Assert.Equal((20d, 2d), (label.FontSize, label.BorderWidth));
        Assert.NotNull(label.TextColor);

        var grid = new SkUiGrid { RowSpacing = 4 };
        grid.SetValue(SkUiGrid.RowSpacingProperty, -3d);
        Assert.Equal(4d, grid.RowSpacing);
        var scroll = new SkUiScrollView();
        scroll.Orientation = (ScrollOrientation)42;
        Assert.Equal(ScrollOrientation.Vertical, scroll.Orientation);
        Assert.Throws<ArgumentOutOfRangeException>(() => scroll.SetOrientation((ScrollOrientation)42));

        var host = new SkUiMauiContentView();
        var entry = new Entry();
        _ = new ContentView { Content = entry }; // already parented
        Assert.Throws<InvalidOperationException>(() => host.SetContent(entry));
        host.Content = entry;
        Assert.Null(host.Content);
    }

    [Fact]
    public void NonFiniteSizesAreRejectedOnBothLayers()
    {
        var label = new SkUiLabel { BorderWidth = 2 };
        label.BorderWidth = double.NaN;
        label.CornerRadii = new CornerRadius(double.NaN, 0, 0, 0);
        label.CornerRadii = new CornerRadius(double.PositiveInfinity);
        Assert.Equal((2d, default(CornerRadius)), (label.BorderWidth, label.CornerRadii));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.SetBorderWidth(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => label.SetCornerRadii(new CornerRadius(double.NaN)));
        var grid = new SkUiGrid { RowSpacing = 4 };
        grid.RowSpacing = double.PositiveInfinity;
        Assert.Equal(4d, grid.RowSpacing);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetRowSpacing(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiVerticalStackLayout().SetSpacing(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkUiBorder().SetStrokeThickness(double.NaN));

        Assert.Throws<ArgumentOutOfRangeException>(() => new MauiSkiaUi.Core.SkUiCoreLabel().SetBorderWidth(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MauiSkiaUi.Core.SkUiCoreLabel().SetCornerRadii(new CornerRadius(double.PositiveInfinity)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MauiSkiaUi.Core.SkUiCoreVerticalStackLayout().SetSpacing(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MauiSkiaUi.Core.SkUiCoreLabel().SetMinimumWidth(double.NaN));
    }

    [Fact]
    public void CornerRadiusFollowsCornerRadiiInTheStore()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        foreach (var (view, radii, radius) in new (BindableObject, BindableProperty, BindableProperty)[]
                 {
                     (new SkUiLabel(), SkUiLabel.CornerRadiiProperty, SkUiLabel.CornerRadiusProperty),
                     (new SkUiButton(), SkUiLabel.CornerRadiiProperty, SkUiLabel.CornerRadiusProperty),
                     (new SkUiImageButton(), SkUiImageButton.CornerRadiiProperty, SkUiImageButton.CornerRadiusProperty),
                 })
        {
            var name = view.GetType().Name;
            // A binding on CornerRadius sees a CornerRadii change.
            var target = new Label();
            target.SetBinding(Label.TextProperty, new Binding(radius.PropertyName, source: view, stringFormat: "{0}"));
            view.SetValue(radii, new CornerRadius(8));
            Assert.Equal(("8", 8), (target.Text, (int)view.GetValue(radius)));
            // Fractional or per-corner radii stay as set; CornerRadius reads the top-left one, rounded.
            view.SetValue(radii, new CornerRadius(2.6, 10, 0, 4));
            Assert.Equal(new CornerRadius(2.6, 10, 0, 4), view.GetValue(radii));
            Assert.Equal(3, view.GetValue(radius));
            // And CornerRadius still sets all four.
            view.SetValue(radius, 5);
            Assert.True(new CornerRadius(5) == (CornerRadius)view.GetValue(radii), name);
        }
    }

    /// <summary>Painting and layout read private fields; after construction they must agree with the store on every control.</summary>
    [Fact]
    public void FieldsAgreeWithTheStoreOnEveryControl()
    {
        var mismatches = new List<string>();
        // Generic controls (SkUiStepper<T>) are checked closed over int.
        foreach (var type in typeof(SkUiView).Assembly.GetTypes()
                     .Where(type => type.IsPublic && !type.IsAbstract && typeof(SkUiView).IsAssignableFrom(type))
                     .Select(type => type.IsGenericTypeDefinition ? type.MakeGenericType(typeof(int)) : type)
                     .Where(type => type.GetConstructor(Type.EmptyTypes) is not null))
        {
            var view = (SkUiView)Activator.CreateInstance(type)!;
            for (var owner = type; owner is not null && owner.Assembly == type.Assembly; owner = owner.BaseType)
            {
                foreach (var declared in owner.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(f => f.FieldType == typeof(BindableProperty)))
                {
                    var property = (BindableProperty)declared.GetValue(null)!;
                    var name = "_" + char.ToLowerInvariant(property.PropertyName[0]) + property.PropertyName[1..];
                    FieldInfo? field = null;
                    for (var t = type; t is not null && field is null; t = t.BaseType)
                        field = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (field is null)
                        continue;
                    var (store, applied) = (view.GetValue(property), field.GetValue(view));
                    // An unset font size field is NaN: the look's DefaultFontSize, resolved when text is laid out (a subtree's look).
                    var lookFontSize = applied is double.NaN && Equals(store, SkUiLook.Current.DefaultFontSize);
                    if (!Equals(store, applied) && !(store is null && applied is "") && !lookFontSize)
                        mismatches.Add($"{type.Name}.{property.PropertyName}: store {store ?? "null"}, field {applied ?? "null"}");
                }
            }
            (view as IDisposable)?.Dispose();
        }
        Assert.Empty(mismatches.Distinct());
    }
}
