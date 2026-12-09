using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

// The tokens' own template (1.20 T2): with several choices shown as tokens, each token's content is a view of the app's, bound to
// its item, inside the token's input chip (the chip, its × and "+N" stay the field's).
public partial class SkUiPicker
{
    private readonly List<TokenView> _tokenViews = [];
    private readonly List<(int Slot, Rect Frame)> _tokenFrames = [];
    private int _shownTokenViews;

    /// <summary>A token's view and the template that made it (a selector's choice).</summary>
    private sealed record TokenView(SkUiView View, DataTemplate Template);

    /// <summary>Bindable property for <see cref="TokenTemplate"/>.</summary>
    public static readonly BindableProperty TokenTemplateProperty = BindableProperty.Create(nameof(TokenTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: (view, _, _) => ((SkUiPicker)view).UpdateTokenViews(templateChanged: true));

    /// <summary>
    /// With several choices shown as tokens (<see cref="SelectedItemsDisplay"/> <see cref="SkUiSelectedItemsDisplay.Tokens"/>): the
    /// drawn view (an <c>SkUi*</c> view) each token shows instead of its text, bound to its item (a <see cref="DataTemplateSelector"/>
    /// picks per item). The view sits inside the token's chip, after the chip's padding and before its ×, and the token is as wide as
    /// the view measures (at most the field's width) and as tall as the line's tallest content. The views take no taps (a tap on the ×
    /// removes the item, elsewhere it opens the list) and screen readers read the field. "+N" stays text. <c>null</c> (default): the
    /// item's text. SkiaUi extension.
    /// </summary>
    public DataTemplate? TokenTemplate { get => (DataTemplate?)GetValue(TokenTemplateProperty); set => SetValue(TokenTemplateProperty, value); }

    /// <summary>Sets <see cref="TokenTemplate"/> (same as the property setter).</summary>
    public SkUiPicker SetTokenTemplate(DataTemplate? value) { TokenTemplate = value; return this; }

    /// <summary>The tokens' views, by slot (tests).</summary>
    internal IReadOnlyList<SkUiView> TokenViews => [.. _tokenViews.Select(token => token.View)];

    /// <summary>
    /// The tokens' views follow the tokens: one per token, made by the template (or the selector's choice for its item), bound to
    /// its item; a view whose template still applies is kept and bound again. Without a template or tokens, there are none.
    /// </summary>
    private void UpdateTokenViews(bool templateChanged = false)
    {
        if (Model is null)
            return;
        var template = TokenTemplate;
        var tokens = Model.Tokens;
        if (template is null || !_multiple || !Model.ShowsTokens)
            tokens = [];
        if (templateChanged)
            RemoveTokenViews(0);
        for (var slot = 0; slot < tokens.Count; slot++)
        {
            var item = ItemAtIndex(tokens[slot].Index);
            var chosen = template is DataTemplateSelector selector ? selector.SelectTemplate(item, this) : template;
            if (slot < _tokenViews.Count && ReferenceEquals(_tokenViews[slot].Template, chosen))
            {
                _tokenViews[slot].View.BindingContext = item;
                continue;
            }
            if (chosen?.CreateContent() is not SkUiView view)
            {
                // Ignored with a warning, as invalid values are: the tokens show their texts.
                System.Diagnostics.Trace.TraceWarning("SkiaUi: a picker's TokenTemplate must create a drawn SkUi* view; the tokens show their texts.");
                RemoveTokenViews(0);
                Model.Tokens = Model.Tokens;
                InvalidateMeasureOverride();
                InvalidatePaint();
                return;
            }
            // The field takes the taps; screen readers read the field (the items' texts).
            view.InputTransparent = true;
            AutomationProperties.SetIsInAccessibleTree(view, false);
            // The item before the view is attached, so its bindings never see the picker's own context (issue #108).
            view.BindingContext = item;
            if (slot < _tokenViews.Count)
            {
                Release(_tokenViews[slot].View);
                _tokenViews[slot] = new TokenView(view, chosen);
            }
            else
                _tokenViews.Add(new TokenView(view, chosen));
            AttachChild(view);
        }
        RemoveTokenViews(tokens.Count);
        Model.TokenContentSize = _tokenViews.Count > 0 ? MeasureTokenView : null;
        Model.Tokens = Model.Tokens; // laid out again
        InvalidateMeasureOverride();
        InvalidatePaint();
    }

    /// <summary>The views from <paramref name="first"/> on go.</summary>
    private void RemoveTokenViews(int first)
    {
        for (var slot = _tokenViews.Count - 1; slot >= first; slot--)
        {
            Release(_tokenViews[slot].View);
            _tokenViews.RemoveAt(slot);
        }
        if (_tokenViews.Count == 0 && Model is not null)
            Model.TokenContentSize = null;
    }

    private void Release(SkUiView view)
    {
        view.BindingContext = null;
        DetachChild(view);
    }

    private Size? MeasureTokenView(int slot, double available) =>
        slot < _tokenViews.Count ? ((IView)_tokenViews[slot].View).Measure(available, double.PositiveInfinity) : null;

    /// <summary>
    /// Arranges each shown token's view in its content area, left to right (drawn children are mirrored in right-to-left layouts);
    /// the views of tokens "+N" stands for are not drawn.
    /// </summary>
    private void ArrangeTokenViews(Size size)
    {
        if (_tokenViews.Count == 0)
        {
            _shownTokenViews = 0;
            return;
        }
        Model.TokenContentFrames(size.Width, size.Height, _tokenFrames);
        var rightToLeft = IsRightToLeft;
        foreach (var (slot, frame) in _tokenFrames)
        {
            if (slot >= _tokenViews.Count)
                continue;
            var bounds = rightToLeft ? new Rect(size.Width - frame.Right, frame.Top, frame.Width, frame.Height) : frame;
            IView view = _tokenViews[slot].View;
            view.Measure(bounds.Width, bounds.Height);
            view.Arrange(bounds);
        }
        // The tokens "+N" stands for come after the shown ones: the drawn views are the first ones.
        var shown = _tokenFrames.Count;
        if (shown != _shownTokenViews)
        {
            _shownTokenViews = shown;
            InvalidateRender(SkUiRenderDirty.Children);
        }
    }
}
