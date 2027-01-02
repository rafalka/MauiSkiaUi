using MauiSkiaUi;

namespace MauiSkiaUiSamples.Samples.Controls.Inventory;

/// <summary>The content of a column's popup; what it does is in <see cref="ColumnMenuModel"/>.</summary>
public sealed partial class ColumnMenu : SkUiVerticalStackLayout
{
    public ColumnMenu(ColumnMenuModel model)
    {
        InitializeComponent();
        BindingContext = model;
    }

    /// <summary>A tap beside the check box counts as one on it.</summary>
    private void OnChoiceTapped(object? sender, SkUiTappedEventArgs args)
    {
        if (sender is BindableObject { BindingContext: FilterChoice choice })
            choice.IsChecked = !choice.IsChecked;
    }
}
