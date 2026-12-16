using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>
/// A drawn node's resolved <see cref="ISkUiRenderable.TreeLook"/> and <see cref="ISkUiRenderable.TreeScheme"/>, valid until
/// <see cref="SkUiLook.TreeLookVersion"/> moves (a look or scheme set, or a drawn parent changed). Read on the UI thread only.
/// </summary>
internal struct SkUiTreeLookCache
{
    private SkUiLook? _look;
    private SkUiColorScheme? _scheme;
    private int _version; // TreeLookVersion + 1 it was resolved at; 0: never
    private int _themeVersion; // TreeThemeVersion the node was told about (or first resolved at); resolving again tells it nothing

    /// <summary>The look <paramref name="node"/> draws with when it or an ancestor sets one, else <c>null</c>.</summary>
    public SkUiLook? Get(ISkUiRenderable node)
    {
        Resolve(node);
        return _look;
    }

    /// <summary>The color scheme <paramref name="node"/> draws with when it or an ancestor sets one, else <c>null</c>.</summary>
    public SkUiColorScheme? GetScheme(ISkUiRenderable node)
    {
        Resolve(node);
        return _scheme;
    }

    private void Resolve(ISkUiRenderable node)
    {
        var version = SkUiLook.TreeLookVersion + 1;
        if (_version == version)
            return;
        var parent = ParentOf(node);
        if (_version == 0)
            ThemeTold();
        var parentLook = parent?.TreeLook; // also with a look and a scheme of its own: CatchUpWithTheme counts on resolved ancestors
        _look = node.LookOverride ?? parentLook;
        _scheme = node.SchemeOverride is { } scheme ? SkUiColorScheme.ForTree(scheme, _look) : parent?.TreeScheme;
        _version = version;
    }

    /// <summary>
    /// The node <paramref name="node"/> takes its look and scheme from: a view drawn away from its logical parent (an open sheet on
    /// the overlay layer) keeps the looks of its logical ancestors.
    /// </summary>
    internal static ISkUiRenderable? ParentOf(ISkUiRenderable node) => node is SkUiView view ? view.SkiaParent : node.RenderParent;

    /// <summary>The node was told of the current theme (it forgot its look defaults and re-records where it follows the theme).</summary>
    public void ThemeTold() => _themeVersion = SkUiColorScheme.TreeThemeVersion;

    /// <summary>
    /// <paramref name="node"/> comes (back) to a surface: when the theme changed since the node was last told of one, the trees under
    /// it that follow the theme (<see cref="SkUiThemeColorScheme"/>) take it now, as no surface told them. Reading the scheme in
    /// between resolves it, which is not being told.
    /// </summary>
    public readonly void CatchUpWithTheme(ISkUiRenderable node)
    {
        if (_version != 0 && _themeVersion != SkUiColorScheme.TreeThemeVersion)
            SkUiRenderInvalidation.MarkThemeChanged(node);
    }

    /// <summary>
    /// <paramref name="node"/>'s drawn parent changed: looks and schemes resolve again, and when it now draws with another look
    /// or scheme its subtree forgets its cached measures and re-records (as when a look is set).
    /// </summary>
    public void ParentChanged(ISkUiRenderable node)
    {
        if (!SkUiLook.AnyTreeLook && !SkUiColorScheme.AnyTreeScheme)
            return;
        var look = _look; // the look and scheme it last measured or drew with
        var scheme = _scheme;
        SkUiLook.TreeChanged();
        Resolve(node);
        if (!ReferenceEquals(look, _look) || !ReferenceEquals(scheme, _scheme))
            SkUiRenderInvalidation.MarkLookChanged(node);
        else
            CatchUpWithTheme(node);
    }
}
