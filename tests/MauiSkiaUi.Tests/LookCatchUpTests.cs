using MauiSkiaUi.Core;
using MauiSkiaUi.Rendering;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// A page no surface shows (a Shell page navigated away from: its handler is disconnected) while the app's look, color scheme, text
/// size or text options change takes the change when it is shown again. Its handler calls <see cref="SkUiView.CatchUpWithLook"/>.
/// Views taken off a page that stays on screen take it when they are added back.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class LookCatchUpTests : IDisposable
{
    private const int Width = 240;
    private const int Height = 200;

    private readonly IDisposable _font = SkUiTestHelpers.UseBundledFont();
    private readonly SkUiLook _previousLook = SkUiLook.Current;
    private readonly SkUiColorScheme _previousScheme = SkUiColorScheme.Current;
    private readonly SkUiTextRendering _previousRendering = SkUiTextOptions.DefaultRendering;
    private readonly RoomyLook _look = new();

    public LookCatchUpTests()
    {
        SkUiLook.Current = _look;
        SkUiColorScheme.Current = new LightSkUiColorScheme();
    }

    public void Dispose()
    {
        SkUiFontScaling.Factor = null;
        SkUiTextOptions.DefaultRendering = _previousRendering;
        SkUiColorScheme.Current = _previousScheme;
        SkUiLook.Current = _previousLook;
        _font.Dispose();
    }

    public enum Change { LookInPlace, Look, Scheme, SchemeToken, TextSize, TextOptions }

    public static TheoryData<Change, bool> Changes()
    {
        var data = new TheoryData<Change, bool>();
        foreach (var change in Enum.GetValues<Change>())
        {
            data.Add(change, false);
            data.Add(change, true);
        }
        return data;
    }

    private void Make(Change change)
    {
        switch (change)
        {
            case Change.LookInPlace:
                _look.IsRoomy = true;
                SkUiLook.NotifyChanged();
                break;
            case Change.Look: SkUiLook.Current = new RoomyLook { IsRoomy = true }; break;
            case Change.Scheme: SkUiColorScheme.Current = new DarkSkUiColorScheme(); break;
            case Change.SchemeToken: SkUiColorScheme.Current.Accent = Colors.Orange; break;
            case Change.TextSize: SkUiFontScaling.Factor = 1.5; break;
            case Change.TextOptions:
                SkUiTextOptions.DefaultRendering = _previousRendering == SkUiTextRendering.Simple ? SkUiTextRendering.Shaped : SkUiTextRendering.Simple;
                break;
        }
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public void APageShownAgainTakesTheChangeItMissed(Change change, bool core)
    {
        var page = new Page(core);
        page.Show();

        Make(change);
        var shown = page.Show();

        Assert.Equal(1, page.Told);
        Assert.Equal(new Page(core).Show(), shown);

        page.Show(); // nothing new
        Assert.Equal(1, page.Told);
    }

    /// <summary>A page that is made but not shown yet misses the change too: what its controls built from the look when they were made is old.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APageFirstShownAfterTheChangeTakesIt(bool core)
    {
        var page = new Page(core);

        Make(Change.LookInPlace);

        Assert.Equal(new Page(core).Show(), page.Show());
        Assert.Equal(1, page.Told);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APageToldOfTheChangeWhileItWasShownIsNotToldAgain(bool core)
    {
        var page = new Page(core);
        page.Show();
        Assert.Equal(0, page.Told); // missed nothing

        Make(Change.LookInPlace);
        page.Root.AppLookChanged(); // its handler is connected

        page.Show();
        Assert.Equal(1, page.Told);
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public void ViewsAddedBackToAShownPageTakeTheChangeTheyMissed(Change change, bool core)
    {
        var page = new Page(core);
        page.Show();

        page.Remove();
        Make(change);
        page.Root.AppLookChanged(); // its handler is connected
        page.Show();
        Assert.Equal(0, page.Told);

        page.AddBack();
        Assert.Equal(1, page.Told);
        Assert.Equal(new Page(core).Show(), page.Show());

        page.Remove(); // missed nothing since
        page.AddBack();
        page.Show();
        Assert.Equal(1, page.Told);
    }

    /// <summary>A Core tree taken off its host, which is its drawn parent instead of a Core node.</summary>
    [Fact]
    public void ACoreTreeHostedAgainTakesTheChangeItMissed()
    {
        var button = new SkUiCoreButton().SetText("Button").SetFontFamily(SkUiTestHelpers.BundledFontFamily);
        var host = new SkUiCoreHost().SetContent(button);
        var root = new SkUiContentView { Content = new SkUiVerticalStackLayout { Children = { host } } };
        SkUiTestHelpers.Arrange(root, Width, Height);
        var height = button.Frame.Height;

        host.SetContent(null);
        Make(Change.LookInPlace);
        root.AppLookChanged();
        host.SetContent(button);
        SkUiTestHelpers.Arrange(root, Width, Height);

        Assert.True(button.Frame.Height > height);
    }

    /// <summary>Views that leave a page before it is told of the change have not taken it either.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ViewsRemovedFromAPageThatMissedTheChangeTakeItWhenAddedBack(bool core)
    {
        var page = new Page(core);
        page.Show();

        Make(Change.LookInPlace);
        page.Remove();
        Assert.Equal(0, page.Told); // leaving is no reason to redo them
        page.Show();
        page.AddBack();

        Assert.Equal(1, page.Told);
        Assert.Equal(new Page(core).Show(), page.Show());
    }

    /// <summary>Views made after the change have nothing to catch up with.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ViewsMadeAfterTheChangeAreNotTold(bool core)
    {
        Make(Change.LookInPlace);

        var page = new Page(core);
        page.Show();

        Assert.Equal(0, page.Told);
    }

    /// <summary>A page with an unset button and a label on one of the layers.</summary>
    private sealed class Page
    {
        private readonly Probe _probe = new();
        private readonly CoreProbe _coreProbe = new();
        private readonly bool _core;
        private readonly SkUiVerticalStackLayout _page = new();
        private readonly SkUiVerticalStackLayout _views = new();
        private readonly SkUiCoreVerticalStackLayout _corePage = new();
        private readonly SkUiCoreVerticalStackLayout _coreViews = new();

        public Page(bool core)
        {
            _core = core;
            if (core)
                _coreViews
                    .Add(new SkUiCoreButton().SetText("Button").SetFontFamily(SkUiTestHelpers.BundledFontFamily))
                    .Add(new SkUiCoreLabel().SetText("Label").SetFontFamily(SkUiTestHelpers.BundledFontFamily))
                    .Add(_coreProbe);
            else
            {
                _views.Children.Add(new SkUiButton { Text = "Button", FontFamily = SkUiTestHelpers.BundledFontFamily });
                _views.Children.Add(new SkUiLabel { Text = "Label", FontFamily = SkUiTestHelpers.BundledFontFamily });
                _views.Children.Add(_probe);
            }
            AddBack();
            Root = new SkUiContentView { Content = core ? new SkUiCoreHost().SetContent(_corePage) : _page };
        }

        /// <summary>Takes the views off the page.</summary>
        public void Remove()
        {
            if (_core)
                _corePage.Remove(_coreViews);
            else
                _page.Children.Remove(_views);
        }

        public void AddBack()
        {
            if (_core)
                _corePage.Add(_coreViews);
            else
                _page.Children.Add(_views);
        }

        public SkUiView Root { get; }

        /// <summary>How often a view in the page was told that the look or color scheme may have changed.</summary>
        public int Told => _core ? _coreProbe.Told : _probe.Told;

        /// <summary>Connects the page to a surface as its handler does, draws it, disconnects it again and returns the pixels.</summary>
        public string Show()
        {
            Root.CatchUpWithLook();
            using var surface = new SkUiTestSurface(Root, Width, Height);
            SkUiTestHelpers.Arrange(Root, Width, Height);
            surface.Frame(16);
            surface.Frame(32);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(surface.Bitmap.Bytes));
        }
    }

    private sealed class Probe : SkUiView
    {
        public int Told { get; private set; }

        protected override void OnEffectiveLookChanged() => Told++;
    }

    private sealed class CoreProbe : SkUiCoreNode
    {
        public int Told { get; private set; }

        protected override void OnEffectiveLookChanged() => Told++;
    }

    private sealed class RoomyLook : DefaultSkUiLook
    {
        public bool IsRoomy { get; set; }
        public override Thickness DefaultButtonPadding => IsRoomy ? new(30, 20) : base.DefaultButtonPadding;
        public override double DefaultButtonCornerRadius => IsRoomy ? 16 : 2;
    }
}
