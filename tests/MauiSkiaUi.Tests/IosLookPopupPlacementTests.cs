using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// Where the iOS look opens picker popups on phones: <see cref="SkUiPopupPlacement.Window"/> is a centered dialog, as on every
/// look, and pickers that keep the default placement get iOS's <see cref="SkUiPopupPlacement.BottomPane"/>.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class IosLookPopupPlacementTests : IDisposable
{
    private static readonly string[] Fruits = ["Apple", "Pear", "Plum", "Fig"];

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly RecordingPopupPresenter _presenter = new();
    private readonly ISkUiPopupPresenter? _previousPresenter = SkUiPopups.Presenter;
    private readonly SkUiLook _previousLook = SkUiLook.Current;

    public IosLookPopupPlacementTests() => SkUiPopups.Presenter = _presenter;

    public void Dispose()
    {
        DefaultSkUiLook.PhoneOverride.Value = null;
        SkUiLook.Current = _previousLook;
        SkUiPopups.Presenter = _previousPresenter;
        _ui.Dispose();
    }

    [Fact]
    public void OnPhonesWindowPopupsAreCenteredAndTheDefaultIsTheBottomPane()
    {
        DefaultSkUiLook.PhoneOverride.Value = true;
        var ios = new IosSkUiLook();
        Assert.Equal(LayoutOptions.Center, ios.PopupHorizontalOptions);
        Assert.Equal(LayoutOptions.Center, ios.PopupVerticalOptions);
        Assert.Equal(SkUiPopupPlacement.BottomPane, ios.DefaultPopupPlacement);
        // The look's own placement still wins.
        ios.PopupPlacement = SkUiPopupPlacement.Window;
        Assert.Equal(SkUiPopupPlacement.Window, ios.DefaultPopupPlacement);
        ios.PopupPlacement = SkUiPopupPlacement.Anchored;
        Assert.Equal(SkUiPopupPlacement.Anchored, ios.DefaultPopupPlacement);
        // The other looks keep the device's: a dialog in the window on phones.
        Assert.Equal(SkUiPopupPlacement.Window, new DefaultSkUiLook().DefaultPopupPlacement);
        Assert.Equal(SkUiPopupPlacement.Window, new AndroidSkUiLook().DefaultPopupPlacement);
    }

    [Fact]
    public void OffPhonesTheIosLookKeepsTheDevicesPlacement()
    {
        DefaultSkUiLook.PhoneOverride.Value = false;
        var ios = new IosSkUiLook();
        Assert.Equal(SkUiPopupPlacement.Anchored, ios.DefaultPopupPlacement);
        Assert.Equal(SkUiPopupPlacement.Anchored, new MacSkUiLook().DefaultPopupPlacement);
        Assert.Equal(LayoutOptions.Center, ios.PopupVerticalOptions);
    }

    [Fact]
    public void AWindowPopupOnAnIPhoneIsADialogInTheMiddleOfTheWindow()
    {
        DefaultSkUiLook.PhoneOverride.Value = true;
        SkUiLook.Current = new IosSkUiLook();
        var picker = new SkUiPicker { ItemsSource = Fruits, Title = "Fruit", PopupPlacement = SkUiPopupPlacement.Window };
        Open(picker);

        var request = _presenter.Current!;
        Assert.Equal(SkUiPopupPlacement.Window, request.Placement);
        Assert.Equal(200, request.Bounds.Center.X, 3);
        Assert.Equal(400, request.Bounds.Center.Y, 3);
        Assert.Equal(SkUiLook.Current.PopupPreferredWidth, request.Bounds.Width, 3);
    }

    [Fact]
    public void ADefaultPickerOnAnIPhoneIsDockedAtTheBottom()
    {
        DefaultSkUiLook.PhoneOverride.Value = true;
        SkUiLook.Current = new IosSkUiLook();
        var picker = new SkUiPicker { ItemsSource = Fruits, Title = "Fruit" };
        Open(picker);

        var request = _presenter.Current!;
        Assert.Equal(SkUiPopupPlacement.BottomPane, request.Placement);
        Assert.Equal(400, request.Bounds.Width, 3);
        Assert.Equal(800, request.Bounds.Bottom, 3);
        // The list shows as iOS's wheel.
        Assert.IsType<SkUiColumnsPopup>(request.Content);
    }

    [Fact]
    public void EveryKindOfPickerKeepingTheDefaultIsDockedAtTheBottomOnAnIPhone()
    {
        DefaultSkUiLook.PhoneOverride.Value = true;
        SkUiLook.Current = new IosSkUiLook();
        SkUiPickerBase[] pickers =
        [
            new SkUiDatePicker(),
            new SkUiTimePicker(),
            new SkUiMultiColumnPicker().AddColumn(new SkUiPickerColumn { ItemsSource = Fruits })
        ];
        for (var index = 0; index < pickers.Length; index++)
        {
            var picker = pickers[index];
            Open(picker);
            // A request of this picker's, not the previous one's.
            Assert.Equal(index + 1, _presenter.Requests.Count);
            Assert.Equal(SkUiPopupPlacement.BottomPane, _presenter.Current!.Placement);
            picker.IsOpen = false;
        }
    }

    private static void Open(SkUiPickerBase picker)
    {
        var stack = new SkUiVerticalStackLayout { Padding = new Thickness(10, 20) };
        stack.Children.Add(picker);
        _ = new Window(new ContentPage { Content = new SkUiContentView { Content = stack } });
        ((IWindow)stack.Window!).FrameChanged(new Rect(0, 0, 400, 800));
        SkUiTestHelpers.Arrange(stack, 400, 800);
        picker.IsOpen = true;
    }
}
