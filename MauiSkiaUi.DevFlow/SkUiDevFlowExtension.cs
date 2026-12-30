using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using MauiSkiaUi.Core;
using Microsoft.Maui;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DevFlow.Agent.Core;
using Microsoft.Maui.Graphics;

namespace MauiSkiaUi.DevFlow;

/// <summary>
/// The DevFlow agent extension <c>dev.skiaui</c>, for Debug builds. Drawn elements (<c>SkUi*</c> views and Core nodes) have no
/// platform views, so the agent's own tree reports parent-relative frames for them, has no bounds for Core nodes and
/// cannot tap them; the extension's tools use <see cref="SkUiDiagnostics"/> instead:
/// <code>
/// maui devflow extensions call dev.skiaui tree
/// maui devflow extensions call dev.skiaui tap '{"automationId":"SaveButton"}'
/// maui devflow extensions call dev.skiaui tap '{"text":"Label 2","type":"SkUiCoreLabel"}'
/// maui devflow extensions call dev.skiaui tapAt '{"x":120,"y":300}'
/// maui devflow extensions call dev.skiaui hit '{"x":120,"y":300}'
/// maui devflow extensions call dev.skiaui drag '{"automationId":"List","dy":-200,"durationMs":600}'
/// </code>
/// A tap is released only when a drawn tap recognizer takes it (a button, a toggle, a tap gesture, a text field); otherwise
/// it is cancelled, so a missed tap has no side effects, and the response says what happened (<c>taken</c>, <c>winner</c>,
/// <c>passedToNative</c>). Pass <c>"force": true</c> to release it anyway.
/// </summary>
public static class SkUiDevFlowExtension
{
    private const string ExtensionId = "dev.skiaui";

    /// <summary>Pointer ids of drags, apart from the platform's and SkUiDiagnostics' synthetic taps.</summary>
    private static long _dragId = 1L << 40;

    /// <summary>
    /// Adds SkiaUi's tools to the DevFlow agent:
    /// <c>builder.AddMauiDevFlowAgent(options =&gt; options.AddSkiaUi())</c>. Call it once, in Debug builds only: the agent
    /// opens a port into the app.
    /// </summary>
    /// <returns>The same options, for chaining.</returns>
    public static AgentOptions AddSkiaUi(this AgentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var extension = options.RegisterExtension(ExtensionId, "SkiaUi drawn elements (SkUi* and Core): tree with window bounds, tap, drag, hit-test");
        extension.MapTool("tree", "Drawn SkiaUi elements of the page on screen with window bounds (DIPs), text and automationId.",
            "GET", "/tree", request => OnUi(() => HttpResponse.Json(Tree())));
        extension.MapTool("tap", "Tap a drawn element at its center. Released only when a drawn tap recognizer takes it, else cancelled (force: true releases anyway). "
                + "Reports taken, winner, passedToNative, released. Parameters: automationId, text, type, index (nth match), force.",
            "POST", "/tap", request => OnUi(() => Tap(Parameters(request))));
        extension.MapTool("tapAt", "Tap the drawn content at a window point, as tap does. Parameters: x, y (DIPs), force.",
            "POST", "/tapAt", request => OnUi(() => TapAt(Parameters(request))));
        extension.MapTool("hit", "Deepest drawn element at a window point. Parameters: x, y (DIPs).",
            "GET", "/hit", request => OnUi(() => Hit(Parameters(request))));
        extension.MapTool("drag", "Drag on the drawn content as a finger does: press at a drawn element's center (automationId, text, type, index) or a window "
                + "point (x, y), move by dx, dy (DIPs) over durationMs (default 300) in steps (default 12), then release. "
                + "A short fast drag flings a scroller. Reports the element pressed.",
            "POST", "/drag", request => Drag(Parameters(request)));
        return options;
    }

    internal static List<object> Tree() => DrawnElements().Select(Describe).ToList();

    internal static HttpResponse Tap(Dictionary<string, string> parameters)
    {
        var matches = DrawnElements().Where(element => Matches(element, parameters)).ToList();
        var index = parameters.TryGetValue("index", out var value) && int.TryParse(value, out var parsed) ? parsed : 0;
        if (index < 0 || index >= matches.Count)
            return HttpResponse.NotFound($"No drawn element matches ({matches.Count} candidates).");
        var target = matches[index];
        // A press another element's tap would take (drawn over the target, or at its center while it is scrolled out of view)
        // is cancelled by SimulateTap, even with force; the response names that element (coveredBy).
        var result = SkUiDiagnostics.SimulateTap(target, releaseOnlyIfTap: !Force(parameters));
        return result.Hit is null
            // 422, not 409: the DevFlow CLI shows only the status code, and 409 is also its mutation-lease conflict.
            ? HttpResponse.Error("Element is not on screen (clipped or detached).", 422)
            : TapResponse(target, result);
    }

    internal static HttpResponse TapAt(Dictionary<string, string> parameters)
    {
        if (!TryPoint(parameters, out var point))
            return HttpResponse.Error("x and y are required.");
        if (VisiblePage() is not { } page
            || SkUiDiagnostics.HitTestWindow(page, point) is not { } hit
            || SkUiDiagnostics.GetSurfaceRoot(hit) is not { } root
            || SkUiDiagnostics.GetWindowBounds(root) is not { } rootBounds)
            return HttpResponse.NotFound("No drawn element at that point.");
        var result = SkUiDiagnostics.SimulateTapAt(root, new Point(point.X - rootBounds.X, point.Y - rootBounds.Y), releaseOnlyIfTap: !Force(parameters));
        return TapResponse(target: null, result);
    }

    private static async Task<HttpResponse> Drag(Dictionary<string, string> parameters)
    {
        var dx = Number(parameters, "dx", 0);
        var dy = Number(parameters, "dy", 0);
        var duration = Math.Max(0, Number(parameters, "durationMs", 300));
        var steps = Math.Max(1, (int)Number(parameters, "steps", 12));
        // The press: on the UI thread, at the element's center or the point, in the surface root's coordinates.
        var start = await MainThread.InvokeOnMainThreadAsync(() =>
        {
            Point point;
            if (parameters.ContainsKey("x") || parameters.ContainsKey("y"))
            {
                if (!TryPoint(parameters, out point))
                    return default((SkUiView Root, Point At, object Pressed)?);
            }
            else
            {
                var matches = DrawnElements().Where(element => Matches(element, parameters)).ToList();
                var index = parameters.TryGetValue("index", out var value) && int.TryParse(value, out var parsed) ? parsed : 0;
                if (index < 0 || index >= matches.Count || SkUiDiagnostics.GetWindowBounds(matches[index]) is not { } bounds)
                    return null;
                point = bounds.Center;
            }
            if (VisiblePage() is not { } page
                || SkUiDiagnostics.HitTestWindow(page, point) is not { } hit
                || SkUiDiagnostics.GetSurfaceRoot(hit) is not { } root
                || SkUiDiagnostics.GetWindowBounds(root) is not { } rootBounds)
                return null;
            // Described here: window bounds read the platform views, on the UI thread only.
            return (root, new Point(point.X - rootBounds.X, point.Y - rootBounds.Y), Describe(hit));
        });
        if (start is not { } press)
            return HttpResponse.NotFound("No drawn element at the start of the drag.");
        var id = Interlocked.Increment(ref _dragId);
        var clock = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var handled = await MainThread.InvokeOnMainThreadAsync(() => press.Root.Touch(new SkUiTouchEvent(id, SkUiTouchAction.Pressed, press.At, clock)));
        // The moves in real time, so velocity trackers see the drag's speed (a fling at the end of a fast one).
        var stepDelay = TimeSpan.FromMilliseconds(duration / steps);
        var at = press.At;
        var released = false;
        try
        {
            for (var step = 1; step <= steps; step++)
            {
                await Task.Delay(stepDelay);
                at = new Point(press.At.X + dx * step / steps, press.At.Y + dy * step / steps);
                var time = TimeSpan.FromMilliseconds(Environment.TickCount64);
                var point = at;
                await MainThread.InvokeOnMainThreadAsync(() => press.Root.Touch(new SkUiTouchEvent(id, SkUiTouchAction.Moved, point, time)));
            }
            var end = TimeSpan.FromMilliseconds(Environment.TickCount64);
            await MainThread.InvokeOnMainThreadAsync(() => press.Root.Touch(new SkUiTouchEvent(id, SkUiTouchAction.Released, at, end)));
            released = true;
        }
        finally
        {
            // A failure on the way never leaves the pointer down (the next gesture would see two fingers).
            if (!released)
            {
                var last = at;
                await MainThread.InvokeOnMainThreadAsync(() => press.Root.Touch(new SkUiTouchEvent(id, SkUiTouchAction.Cancelled, last, TimeSpan.FromMilliseconds(Environment.TickCount64))));
            }
        }
        return HttpResponse.Json(new { pressed = press.Pressed, handled, dx, dy, durationMs = duration, steps });
    }

    private static double Number(Dictionary<string, string> parameters, string name, double fallback) =>
        parameters.TryGetValue(name, out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private static HttpResponse TapResponse(IVisualTreeElement? target, SkUiSimulatedTap result) =>
        HttpResponse.Json(new
        {
            tapped = target is null ? null : Describe(target),
            hit = result.Hit is { } hit ? Describe(hit) : null,
            // A drawn tap recognizer took it: its action (Clicked, a command, a toggle) ran, or runs when released.
            taken = result.IsTap,
            winner = result.Winner?.GetType().Name,
            winnerOwner = result.Winner?.Owner is IVisualTreeElement owner ? Describe(owner) : null,
            // Another element took the press (drawn over the target, or at its center while the target is scrolled out of view):
            // it was cancelled.
            coveredBy = target is not null && !result.Released && result.Winner?.Owner is IVisualTreeElement other
                && !IsInChainOf(other, target) ? Describe(other) : null,
            released = result.Released,
            // Nothing drawn took it: a real touch would reach native views around the surface instead.
            passedToNative = result.PassedToNative
        });

    internal static HttpResponse Hit(Dictionary<string, string> parameters)
    {
        if (!TryPoint(parameters, out var point))
            return HttpResponse.Error("x and y are required.");
        return VisiblePage() is { } page && SkUiDiagnostics.HitTestWindow(page, point) is { } hit
            ? HttpResponse.Json(Describe(hit))
            : HttpResponse.NotFound("No drawn element at that point.");
    }

    /// <summary>Whether <paramref name="element"/> is <paramref name="target"/>, a descendant of it or an ancestor of it.</summary>
    private static bool IsInChainOf(IVisualTreeElement element, IVisualTreeElement target)
    {
        for (var current = element; current is not null; current = current.GetVisualParent())
            if (ReferenceEquals(current, target))
                return true;
        for (var current = target.GetVisualParent(); current is not null; current = current.GetVisualParent())
            if (ReferenceEquals(current, element))
                return true;
        return false;
    }

    private static bool TryPoint(Dictionary<string, string> parameters, out Point point)
    {
        var ok = double.TryParse(parameters.GetValueOrDefault("x"), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            & double.TryParse(parameters.GetValueOrDefault("y"), NumberStyles.Float, CultureInfo.InvariantCulture, out var y);
        point = new Point(x, y);
        return ok;
    }

    private static bool Force(Dictionary<string, string> parameters) =>
        parameters.TryGetValue("force", out var value) && bool.TryParse(value, out var force) && force;

    private static bool Matches(IVisualTreeElement element, Dictionary<string, string> parameters) =>
        (!parameters.TryGetValue("automationId", out var id) || AutomationId(element) == id)
        && (!parameters.TryGetValue("text", out var text) || Text(element) == text)
        && (!parameters.TryGetValue("type", out var type) || element.GetType().Name == type);

    /// <summary>
    /// Drawn elements (under a connected surface root) of the page on screen, in tree order. Pages below it in the
    /// navigation stack or in other Shell sections keep their surfaces, so the whole window would also list (and tap)
    /// elements the user cannot see.
    /// </summary>
    private static IEnumerable<IVisualTreeElement> DrawnElements() =>
        VisiblePage() is { } page
            ? page.GetVisualTreeDescendants().Where(element =>
                element is SkUiView or ISkUiCoreNode && SkUiDiagnostics.GetWindowBounds(element) is not null)
            : [];

    /// <summary>The page on screen: the top modal page, else the Shell's or navigation page's current page, else the window's page.</summary>
    private static IVisualTreeElement? VisiblePage()
    {
        if (Application.Current?.Windows.FirstOrDefault()?.Page is not { } root)
            return null;
        if (root.Navigation.ModalStack.LastOrDefault() is { } modal)
            return modal;
        return root switch
        {
            Shell { CurrentPage: { } current } => current,
            NavigationPage { CurrentPage: { } current } => current,
            _ => root
        };
    }

    private static object Describe(IVisualTreeElement element)
    {
        var bounds = SkUiDiagnostics.GetWindowBounds(element);
        return new
        {
            type = element.GetType().Name,
            automationId = AutomationId(element),
            text = Text(element),
            bounds = bounds is { } b ? new { x = Math.Round(b.X, 1), y = Math.Round(b.Y, 1), width = Math.Round(b.Width, 1), height = Math.Round(b.Height, 1) } : null,
            parent = element.GetVisualParent()?.GetType().Name,
        };
    }

    private static string? AutomationId(IVisualTreeElement element) => element switch
    {
        VisualElement view => view.AutomationId,
        SkUiCoreNode node => node.AutomationId,
        _ => null
    };

    private static readonly ConcurrentDictionary<Type, PropertyInfo?> TextProperties = new();

    // SkiaUi's own controls are read directly, so the trimmer keeps their getters (Apple's Debug builds trim SkiaUi.Maui).
    private static string? Text(IVisualTreeElement element) => element switch
    {
        SkUiLabel label => label.Text,
        SkUiInputView input => input.Text,
        SkUiAvatarView avatar => avatar.Text,
        SkUiCoreLabel label => label.Text,
        SkUiCoreInputView input => input.Text,
        SkUiCoreAvatar avatar => avatar.Text,
        _ => TextProperties.GetOrAdd(element.GetType(), TextProperty)?.GetValue(element) as string
    };

    // Other drawn controls (the app's, SkiaUi.Maui.Markdown's) by reflection. GetType carries no trim annotations: a type whose Text
    // property, or only its getter, was trimmed away reports no text. A bindable property keeps the getter (BindableProperty.Create
    // roots its declaring type's public members); SkUiCoreMarkdown roots its own.
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Debug-only diagnostics; a trimmed Text property reports no text.")]
    private static PropertyInfo? TextProperty(Type type) =>
        type.GetProperty("Text", BindingFlags.Instance | BindingFlags.Public) is { CanRead: true, PropertyType: var t } property && t == typeof(string) ? property : null;

    private static Dictionary<string, string> Parameters(HttpRequest request)
    {
        var parameters = new Dictionary<string, string>(request.QueryParams, StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(request.Body))
        {
            using var document = JsonDocument.Parse(request.Body);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
                foreach (var property in document.RootElement.EnumerateObject())
                    parameters[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()! : property.Value.GetRawText();
        }
        return parameters;
    }

    private static Task<HttpResponse> OnUi(Func<HttpResponse> action) => MainThread.InvokeOnMainThreadAsync(action);
}
