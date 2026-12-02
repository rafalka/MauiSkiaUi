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
        // A view drawn away from its logical parent (an open sheet on the overlay layer) keeps the looks of its logical ancestors.
        var parent = node is SkUiView view ? view.SkiaParent : node.RenderParent;
        _look = node.LookOverride ?? parent?.TreeLook;
        _scheme = node.SchemeOverride ?? parent?.TreeScheme;
        _version = version;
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
    }
}
