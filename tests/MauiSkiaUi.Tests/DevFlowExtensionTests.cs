using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;
using MauiSkiaUi.Core;
using MauiSkiaUi.DevFlow;
using MauiSkiaUi.Markdown;
using Microsoft.Maui.DevFlow.Agent.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// SkiaUi.Maui.DevFlow's tools on a page whose surfaces are placed at <see cref="Origin"/> in the window. <c>drag</c> needs a
/// main thread to run on: check it in an app. The DevFlow package workflow runs these with the newest agent every week.
/// </summary>
[Collection(GlobalStateCollection.Name)] // sets Application.Current
public sealed class DevFlowExtensionTests : IDisposable
{
    private const int Width = 200;
    private const int Height = 200;
    private static readonly Point Origin = new(10, 20);

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly Application? _previousApp = Application.Current;
    private readonly SkUiButton _save = new() { Text = "Save", AutomationId = "SaveButton", HeightRequest = 40 };
    private readonly SkUiButton _off = new() { Text = "Off", AutomationId = "OffButton", HeightRequest = 40, IsEnabled = false };
    private readonly SkUiLabel _label = new() { Text = "Save", AutomationId = "Title", HeightRequest = 40 };
    private readonly SkUiCoreButton _core = new() { Text = "Core" };
    private readonly ContentPage _page;
    private int _saved;

    public DevFlowExtensionTests()
    {
        _save.Clicked += (_, _) => _saved++;
        _core.SetAutomationId("CoreButton");
        SkUiDiagnostics.HeadlessWindowOrigin = _ => Origin;
        _page = Page(_label, _save, _off, new SkUiCoreHost { HeightRequest = 40 }.SetContent(_core));
        Show(_page);
    }

    public void Dispose()
    {
        SkUiDiagnostics.HeadlessWindowOrigin = null;
        Application.Current = _previousApp;
        _ui.Dispose();
    }

    /// <summary>An app whose window shows <paramref name="page"/>, opened as MAUI does, so it is in <c>Application.Windows</c>.</summary>
    private static void Show(Page page)
    {
        var app = new OneWindowApp(page);
        Application.Current = app;
        ((IApplication)app).CreateWindow(null);
    }

    private sealed class OneWindowApp(Page page) : Application
    {
        protected override Window CreateWindow(IActivationState? activationState) => new(page);
    }

    private static ContentPage Page(params View[] views)
    {
        var stack = new SkUiVerticalStackLayout();
        foreach (var view in views)
            stack.Add(view);
        var root = new SkUiContentView { Content = stack };
        root.Handler = new StubHandler(); // hit-testing a window looks at surfaces that have one
        SkUiTestHelpers.Arrange(root, Width, Height);
        return new ContentPage { Content = root };
    }

    private static Dictionary<string, string> With(params (string Name, string Value)[] parameters) =>
        parameters.ToDictionary(parameter => parameter.Name, parameter => parameter.Value, StringComparer.OrdinalIgnoreCase);

    private static JsonElement Body(HttpResponse response) => JsonDocument.Parse(response.Body!).RootElement;

    [Fact]
    public void AddSkiaUiRegistersTheExtensionAndReturnsTheOptions()
    {
        var options = new AgentOptions();

        Assert.Same(options, options.AddSkiaUi());

        Assert.Equal("dev.skiaui", Assert.Single(options.Extensions).Namespace);
    }

    /// <summary>
    /// Apple's Debug builds trim assemblies marked trimmable. The responses are anonymous types that only the JSON serializer reads,
    /// so a trimmed extension answered every call with "{}".
    /// </summary>
    [Fact]
    public void TheAssemblyIsNotTrimmedInApps()
    {
        var trimmable = typeof(SkUiDevFlowExtension).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(metadata => metadata.Key == "IsTrimmable" && string.Equals(metadata.Value, "True", StringComparison.OrdinalIgnoreCase));

        Assert.Empty(trimmable);
    }

    [Fact]
    public void TreeListsTheDrawnViewsOfThePage()
    {
        var elements = JsonSerializer.SerializeToElement(SkUiDevFlowExtension.Tree()).EnumerateArray().ToList();

        var save = Assert.Single(elements, element => element.GetProperty("automationId").GetString() == "SaveButton");
        Assert.Equal(nameof(SkUiButton), save.GetProperty("type").GetString());
        Assert.Equal("Save", save.GetProperty("text").GetString());
        Assert.Equal(nameof(SkUiVerticalStackLayout), save.GetProperty("parent").GetString());
        var bounds = save.GetProperty("bounds");
        Assert.Equal(Origin.X, bounds.GetProperty("x").GetDouble());
        Assert.Equal(Origin.Y + 40, bounds.GetProperty("y").GetDouble()); // under the label
        Assert.Equal(40, bounds.GetProperty("height").GetDouble());
        var core = Assert.Single(elements, element => element.GetProperty("automationId").GetString() == "CoreButton");
        Assert.Equal(nameof(SkUiCoreButton), core.GetProperty("type").GetString());
        Assert.Equal(Origin.Y + 120, core.GetProperty("bounds").GetProperty("y").GetDouble());
        Assert.DoesNotContain(elements, element => element.GetProperty("type").GetString() == nameof(ContentPage));
    }

    [Fact]
    public void ATapOnAButtonIsTaken()
    {
        var response = SkUiDevFlowExtension.Tap(With(("automationId", "SaveButton")));

        Assert.Equal(200, response.StatusCode);
        Assert.True(Body(response).GetProperty("taken").GetBoolean());
        Assert.Equal("SaveButton", Body(response).GetProperty("tapped").GetProperty("automationId").GetString());
        Assert.Equal(1, _saved);
    }

    [Fact]
    public void FiltersCombineAndTheIndexPicksAMatch()
    {
        // The label and the button both say "Save".
        Assert.False(Body(SkUiDevFlowExtension.Tap(With(("text", "Save")))).GetProperty("taken").GetBoolean());
        Assert.Equal(0, _saved);

        SkUiDevFlowExtension.Tap(With(("text", "Save"), ("type", nameof(SkUiButton))));
        Assert.Equal(1, _saved);

        SkUiDevFlowExtension.Tap(With(("text", "Save"), ("index", "1")));
        Assert.Equal(2, _saved);

        Assert.Equal(404, SkUiDevFlowExtension.Tap(With(("text", "Save"), ("index", "2"))).StatusCode);
    }

    [Fact]
    public void ATapNothingTakesIsCancelledAndReported()
    {
        var body = Body(SkUiDevFlowExtension.Tap(With(("automationId", "OffButton"))));

        Assert.False(body.GetProperty("taken").GetBoolean());
        Assert.False(body.GetProperty("released").GetBoolean());
    }

    [Fact]
    public void AModalPageHidesThePageUnderIt()
    {
        _page.Navigation.PushModalAsync(Page(new SkUiButton { Text = "Close", AutomationId = "CloseButton" }), animated: false);

        Assert.Equal(404, SkUiDevFlowExtension.Tap(With(("automationId", "SaveButton"))).StatusCode);
        Assert.Equal(200, SkUiDevFlowExtension.Tap(With(("automationId", "CloseButton"))).StatusCode);
    }

    [Fact]
    public void PointToolsNeedBothCoordinates()
    {
        Assert.Equal(400, SkUiDevFlowExtension.TapAt(With(("x", "10"))).StatusCode);
        Assert.Equal(400, SkUiDevFlowExtension.Hit(With(("y", "10"))).StatusCode);
    }

    /// <summary>The trimmer can keep a property and drop its getter: reading it threw, and <c>tree</c> closed the connection.</summary>
    [Fact]
    public void ATextPropertyWithoutAGetterReportsNoText()
    {
        Show(Page(new WriteOnlyText { AutomationId = "WriteOnly", HeightRequest = 40 }));

        var element = Assert.Single(JsonSerializer.SerializeToElement(SkUiDevFlowExtension.Tree()).EnumerateArray(),
            element => element.GetProperty("automationId").GetString() == "WriteOnly");
        Assert.Equal(JsonValueKind.Null, element.GetProperty("text").ValueKind);
    }

    /// <summary>
    /// The Markdown controls' text is read by reflection. The trimmer kept the view's getter (its bindable property roots it) and
    /// removed the Core one's, which its constructor now names.
    /// </summary>
    [Fact]
    public void MarkdownControlsReportTheirText()
    {
        Show(Page(new SkUiMarkdownView { Text = "# View", HeightRequest = 40 },
            new SkUiCoreHost { HeightRequest = 40 }.SetContent(new SkUiCoreMarkdown().SetText("# Core"))));

        var texts = JsonSerializer.SerializeToElement(SkUiDevFlowExtension.Tree()).EnumerateArray()
            .Select(element => (element.GetProperty("type").GetString(), element.GetProperty("text").GetString())).ToList();
        Assert.Contains((nameof(SkUiMarkdownView), "# View"), texts);
        Assert.Contains((nameof(SkUiCoreMarkdown), "# Core"), texts);

        var rooted = typeof(SkUiCoreMarkdown).GetConstructor([])!.GetCustomAttributes<DynamicDependencyAttribute>();
        Assert.Contains(rooted, dependency => dependency.MemberSignature == nameof(SkUiCoreMarkdown.Text));
    }

    private sealed class WriteOnlyText : SkUiGrid
    {
        // ReSharper disable once UnusedMember.Local : found by reflection
        public string Text { set => AutomationId = value; }
    }

    [Fact]
    public void PointToolsUseWindowCoordinates()
    {
        // The middle of the save button, in the window.
        var point = With(("x", "110"), ("y", "80"));

        Assert.Equal("SaveButton", Body(SkUiDevFlowExtension.Hit(point)).GetProperty("automationId").GetString());

        Assert.True(Body(SkUiDevFlowExtension.TapAt(point)).GetProperty("taken").GetBoolean());
        Assert.Equal(1, _saved);
        Assert.Equal(404, SkUiDevFlowExtension.Hit(With(("x", "5"), ("y", "5"))).StatusCode); // outside the surface
    }

    [Fact]
    public void AButtonOverTheTargetIsNamed()
    {
        var cover = new SkUiButton { Text = "Cover", AutomationId = "Cover" };
        var grid = new SkUiGrid { HeightRequest = 40 };
        grid.Add(new SkUiButton { Text = "Under", AutomationId = "Under" });
        grid.Add(cover);
        Show(Page(grid));

        var body = Body(SkUiDevFlowExtension.Tap(With(("automationId", "Under"))));

        Assert.False(body.GetProperty("released").GetBoolean());
        Assert.Equal("Cover", body.GetProperty("coveredBy").GetProperty("automationId").GetString());
    }

    /// <summary>What a surface root has on a device: a handler (it places and draws nothing here).</summary>
    private sealed class StubHandler : IViewHandler
    {
        public bool HasContainer { get; set; }
        public object? ContainerView => null;
        public object? PlatformView => null;
        public IView? VirtualView { get; private set; }
        IElement? IElementHandler.VirtualView => VirtualView;
        public IMauiContext? MauiContext => null;
        public Size GetDesiredSize(double widthConstraint, double heightConstraint) => Size.Zero;
        public void PlatformArrange(Rect frame) { }
        public void SetMauiContext(IMauiContext mauiContext) { }
        public void SetVirtualView(IElement view) => VirtualView = (IView)view;
        public void UpdateValue(string property) { }
        public void Invoke(string command, object? args = null) { }
        public void DisconnectHandler() { }
    }
}
