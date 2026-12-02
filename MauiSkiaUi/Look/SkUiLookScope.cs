using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>
/// Makes a node's own look and color scheme (or the nearest ancestor's) the ones <see cref="SkUiLook.Current"/> and
/// <see cref="SkUiColorScheme.Current"/> return on this thread while the node measures and records. Does nothing until a node
/// sets a look or a scheme, so apps with one app-wide look and scheme pay two flag checks and two thread-static reads.
/// </summary>
internal readonly struct SkUiLookScope : IDisposable
{
    private readonly SkUiLook? _previous;
    private readonly SkUiColorScheme? _previousScheme;
    private readonly bool _entered;

    private SkUiLookScope(SkUiLook? look, SkUiColorScheme? scheme)
    {
        _previous = SkUiLook.Scoped;
        _previousScheme = SkUiColorScheme.Scoped;
        SkUiLook.Scoped = look;
        SkUiColorScheme.Scoped = scheme;
        _entered = true;
    }

    /// <summary>Enters the scope of the look and scheme <paramref name="node"/> draws with, when it or an ancestor sets one.</summary>
    /// <remarks>
    /// A node without a tree look or scheme under another scope (a surface hosted in native content of a subtree with a look,
    /// measured inside that subtree's measure) leaves it: it uses the app's.
    /// </remarks>
    internal static SkUiLookScope Enter(ISkUiRenderable node)
    {
        var look = SkUiLook.AnyTreeLook ? node.TreeLook : null;
        var scheme = SkUiColorScheme.AnyTreeScheme ? node.TreeScheme : null;
        return ReferenceEquals(look, SkUiLook.Scoped) && ReferenceEquals(scheme, SkUiColorScheme.Scoped)
            ? default
            : new SkUiLookScope(look, scheme);
    }

    /// <summary>The look <paramref name="node"/> draws with: its own or the nearest ancestor's, else the app's.</summary>
    internal static SkUiLook Resolve(ISkUiRenderable node) =>
        (SkUiLook.AnyTreeLook ? node.TreeLook : null) ?? SkUiLook.App;

    /// <summary>The color scheme <paramref name="node"/> draws with: its own or the nearest ancestor's, else the app's.</summary>
    internal static SkUiColorScheme ResolveScheme(ISkUiRenderable node) =>
        (SkUiColorScheme.AnyTreeScheme ? node.TreeScheme : null) ?? SkUiColorScheme.App;

    /// <summary>
    /// Makes <paramref name="look"/> current on this thread (controls created in the scope read their defaults from it); the
    /// scheme stays the one in scope.
    /// </summary>
    internal static SkUiLookScope Enter(SkUiLook look) => new(look, SkUiColorScheme.Scoped);

    /// <summary>Restores the look and scheme the thread used before.</summary>
    public void Dispose()
    {
        if (!_entered)
            return;
        SkUiLook.Scoped = _previous;
        SkUiColorScheme.Scoped = _previousScheme;
    }
}
