using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>
/// A drawn node's resolved <see cref="ISkUiRenderable.TreeLook"/> and <see cref="ISkUiRenderable.TreeScheme"/>, valid until
/// <see cref="SkUiLook.TreeLookVersion"/> moves (a look or scheme set, or a drawn parent changed), and the app-wide changes the node
/// was made with or told of. Read on the UI thread only. Make it with <c>new()</c>: a default one has missed every change so far.
/// </summary>
internal struct SkUiTreeLookCache()
{
    private SkUiLook? _look;
    private SkUiColorScheme? _scheme;
    private int _version; // TreeLookVersion + 1 it was resolved at; 0: never
    private int _appVersion = SkUiLook.AppVersion; // the one the node was made at or last told of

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
        _look = node.LookOverride ?? parent?.TreeLook;
        _scheme = node.SchemeOverride is { } scheme ? SkUiColorScheme.ForTree(scheme, _look) : parent?.TreeScheme;
        _version = version;
    }

    /// <summary>
    /// The node <paramref name="node"/> takes its look and scheme from: a view drawn away from its logical parent (an open sheet on
    /// the overlay layer) keeps the looks of its logical ancestors.
    /// </summary>
    internal static ISkUiRenderable? ParentOf(ISkUiRenderable node) => node is SkUiView view ? view.SkiaParent : node.RenderParent;

    /// <summary>The node was told of every app-wide change so far (it forgot its look defaults and re-records).</summary>
    public void Told() => _appVersion = SkUiLook.AppVersion;

    /// <summary>
    /// Whether an app-wide change (<see cref="SkUiLook.AppVersion"/>) was made since the node was made or last told of one: no
    /// surface showed it then. Reading its look in between resolves it, which is not being told.
    /// </summary>
    public readonly bool MissedAppChange => _appVersion != SkUiLook.AppVersion;

    /// <summary>
    /// <paramref name="node"/>'s drawn parent changed: looks and schemes resolve again, and when it now draws with another look
    /// or scheme, or joins a tree after it missed an app-wide change, its subtree forgets its cached measures and re-records (as
    /// when a look is set).
    /// </summary>
    public void ParentChanged(ISkUiRenderable node)
    {
        var changed = MissedAppChange && ParentOf(node) is not null;
        if (SkUiLook.AnyTreeLook || SkUiColorScheme.AnyTreeScheme)
        {
            var look = _look; // the look and scheme it last measured or drew with
            var scheme = _scheme;
            SkUiLook.TreeChanged();
            Resolve(node);
            changed |= !ReferenceEquals(look, _look) || !ReferenceEquals(scheme, _scheme);
        }
        if (changed)
            SkUiRenderInvalidation.MarkLookChanged(node);
    }
}
