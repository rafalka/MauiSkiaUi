using System.ComponentModel;
using System.Globalization;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.21 P1: <see cref="SkUiSelectionModeConverter"/> maps MAUI's <see cref="SelectionMode"/> to <see cref="SkUiSelectionMode"/>
/// and back (the values differ: a cast would make MAUI's Multiple a single-deselect list), in code, in bindings from a
/// MAUI-typed view model and in XAML through <c>x:Static</c>.
/// </summary>
[Collection(RuntimeXamlCollection.Name)]
public class SelectionModeConverterTests
{
    private sealed class Model : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public SelectionMode Mode
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Mode)));
            }
        } = SelectionMode.Multiple;

        public SelectionMode? OptionalMode { get; set; }
    }

    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData(SelectionMode.None, SkUiSelectionMode.None)]
    [InlineData(SelectionMode.Single, SkUiSelectionMode.Single)]
    [InlineData(SelectionMode.Multiple, SkUiSelectionMode.Multiple)]
    public void MauisValuesMapToTheDrawnOnesOfTheSameName(SelectionMode maui, SkUiSelectionMode drawn)
    {
        var converter = SkUiSelectionModeConverter.Instance;

        Assert.Equal(drawn, SkUiSelectionModeConverter.ToSkUi(maui));
        Assert.Equal(maui, SkUiSelectionModeConverter.ToMaui(drawn));
        Assert.Equal(drawn, converter.Convert(maui, typeof(SkUiSelectionMode), null, Culture));
        Assert.Equal(maui, converter.ConvertBack(drawn, typeof(SelectionMode), null, Culture));
        // The target type decides the direction: a drawn source bound to a MAUI-typed target converts too.
        Assert.Equal(maui, converter.Convert(drawn, typeof(SelectionMode), null, Culture));
        Assert.Equal(drawn, converter.ConvertBack(maui, typeof(SkUiSelectionMode), null, Culture));
        // A nullable view-model property asks for the enum under it.
        Assert.Equal(maui, converter.ConvertBack(drawn, typeof(SelectionMode?), null, Culture));
        // A value already of the asked type passes.
        Assert.Equal(drawn, converter.Convert(drawn, typeof(SkUiSelectionMode), null, Culture));
        Assert.Equal(maui, converter.ConvertBack(maui, typeof(SelectionMode), null, Culture));
    }

    [Fact]
    public void SingleDeselectGoesBackAsSingle()
    {
        Assert.Equal(SelectionMode.Single, SkUiSelectionModeConverter.ToMaui(SkUiSelectionMode.SingleDeselect));
        Assert.Equal(SelectionMode.Single,
            SkUiSelectionModeConverter.Instance.ConvertBack(SkUiSelectionMode.SingleDeselect, typeof(SelectionMode), null, Culture));
    }

    [Fact]
    public void ACastWouldBeWrong()
    {
        // The reason the converter exists: MAUI's Multiple has SingleDeselect's value.
        Assert.Equal(SkUiSelectionMode.SingleDeselect, (SkUiSelectionMode)(int)SelectionMode.Multiple);
        Assert.Equal(SkUiSelectionMode.Multiple, SkUiSelectionModeConverter.ToSkUi(SelectionMode.Multiple));
    }

    [Fact]
    public void AnythingElseLeavesTheTargetUnset()
    {
        var converter = SkUiSelectionModeConverter.Instance;

        Assert.Same(BindableProperty.UnsetValue, converter.Convert(null, typeof(SkUiSelectionMode), null, Culture));
        Assert.Same(BindableProperty.UnsetValue, converter.Convert("Multiple", typeof(SkUiSelectionMode), null, Culture));
        Assert.Same(BindableProperty.UnsetValue, converter.Convert((SelectionMode)7, typeof(SkUiSelectionMode), null, Culture));
        Assert.Same(BindableProperty.UnsetValue, converter.ConvertBack((SkUiSelectionMode)9, typeof(SelectionMode), null, Culture));
        Assert.Throws<ArgumentOutOfRangeException>(() => SkUiSelectionModeConverter.ToSkUi((SelectionMode)7));
        Assert.Throws<ArgumentOutOfRangeException>(() => SkUiSelectionModeConverter.ToMaui((SkUiSelectionMode)9));
    }

    [Fact]
    public void ABindingFromAMauiTypedViewModelSetsTheListAndThePicker()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var model = new Model();
        var list = new SkUiCollectionView { BindingContext = model };
        var picker = new SkUiPicker { BindingContext = model };
        list.SetBinding(SkUiCollectionView.SelectionModeProperty, new Binding(nameof(Model.Mode), converter: SkUiSelectionModeConverter.Instance));
        picker.SetBinding(SkUiPicker.SelectionModeProperty, new Binding(nameof(Model.Mode), converter: SkUiSelectionModeConverter.Instance));

        Assert.Equal(SkUiSelectionMode.Multiple, list.SelectionMode);
        Assert.Equal(SkUiSelectionMode.Multiple, picker.SelectionMode);

        model.Mode = SelectionMode.Single;
        Assert.Equal(SkUiSelectionMode.Single, list.SelectionMode);
        Assert.Equal(SkUiSelectionMode.Single, picker.SelectionMode);

        model.Mode = SelectionMode.None;
        Assert.Equal(SkUiSelectionMode.None, list.SelectionMode);
    }

    [Fact]
    public void WithoutTheConverterTheBindingFailsAndSelectionStaysOff()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var model = new Model();
        var list = new SkUiCollectionView { BindingContext = model };
        list.SetBinding(SkUiCollectionView.SelectionModeProperty, new Binding(nameof(Model.Mode)));

        // MAUI's binding cannot convert one enum to the other: the list keeps its default, silently.
        Assert.Equal(SkUiSelectionMode.None, list.SelectionMode);
    }

    [Fact]
    public void AOneWayToSourceBindingWritesMauisValueBack()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        var model = new Model();
        var list = new SkUiCollectionView { BindingContext = model, SelectionMode = SkUiSelectionMode.SingleDeselect };
        list.SetBinding(SkUiCollectionView.SelectionModeProperty,
            new Binding(nameof(Model.OptionalMode), BindingMode.OneWayToSource, SkUiSelectionModeConverter.Instance));

        Assert.Equal(SelectionMode.Single, model.OptionalMode);

        list.SelectionMode = SkUiSelectionMode.Multiple;
        Assert.Equal(SelectionMode.Multiple, model.OptionalMode);
    }

    [Fact]
    public void XamlReachesItThroughXStatic()
    {
        using var dispatcher = SkUiTestHelpers.UseTestDispatcher();
        const string xaml = """
            <VerticalStackLayout xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                                 xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
              <sk:SkUiCollectionView SelectionMode="{Binding Mode, Converter={x:Static sk:SkUiSelectionModeConverter.Instance}}" />
            </VerticalStackLayout>
            """;
        var model = new Model();
        var root = new VerticalStackLayout { BindingContext = model };
        Microsoft.Maui.Controls.Xaml.Extensions.LoadFromXaml(root, xaml);
        var list = Assert.IsType<SkUiCollectionView>(root.Children[0]);

        Assert.Equal(SkUiSelectionMode.Multiple, list.SelectionMode);
        model.Mode = SelectionMode.Single;
        Assert.Equal(SkUiSelectionMode.Single, list.SelectionMode);
    }
}
