using System.ComponentModel;

namespace MauiSkiaUi.DataGrid;

/// <content>What shows while there are no rows.</content>
public partial class SkUiDataGrid
{
    private ISkUiView? _createdEmptyView; // from EmptyViewTemplate
    private DataTemplate? _usedEmptyTemplate; // the one a selector chose for it

    /// <summary>Bindable property for <see cref="EmptyView"/>.</summary>
    public static readonly BindableProperty EmptyViewProperty = BindableProperty.Create(nameof(EmptyView), typeof(ISkUiView), BindableDeclaringType, null,
        propertyChanged: static (view, _, _) => ((SkUiDataGrid)view).UpdateEmptyView());

    /// <summary>Bindable property for <see cref="EmptyViewTemplate"/>.</summary>
    public static readonly BindableProperty EmptyViewTemplateProperty = BindableProperty.Create(nameof(EmptyViewTemplate), typeof(DataTemplate), BindableDeclaringType, null,
        propertyChanged: static (view, _, _) =>
        {
            ((SkUiDataGrid)view)._createdEmptyView = null;
            ((SkUiDataGrid)view).UpdateEmptyView();
        });

    /// <summary>
    /// A drawn view shown in the place of the rows while there are none: without items, or when <see cref="Filter"/> lets none through. Not
    /// while more are loading (<see cref="IsLoadMoreActive"/>). The header stays. The view is as wide as the grid, stays in place while the
    /// columns scroll, and fills the height the grid has; where the grid is as tall as its rows, it gives the height.
    /// </summary>
    /// <remarks>In XAML, text makes a centered label of it (<c>EmptyView="No orders"</c>).</remarks>
    [TypeConverter(typeof(SkUiCenteredTextViewTypeConverter))]
    public ISkUiView? EmptyView { get => (ISkUiView?)GetValue(EmptyViewProperty); set => SetValue(EmptyViewProperty, value); }

    /// <summary>
    /// Creates the view for <see cref="EmptyView"/> when that is not set, the first time there are no rows. Its binding context is the
    /// grid's, by which a <see cref="DataTemplateSelector"/> chooses.
    /// </summary>
    public DataTemplate? EmptyViewTemplate { get => (DataTemplate?)GetValue(EmptyViewTemplateProperty); set => SetValue(EmptyViewTemplateProperty, value); }

    /// <summary>Sets <see cref="EmptyView"/>.</summary>
    public SkUiDataGrid SetEmptyView(ISkUiView? value) { EmptyView = value; return this; }

    /// <summary>Sets <see cref="EmptyViewTemplate"/>.</summary>
    public SkUiDataGrid SetEmptyViewTemplate(DataTemplate? value) { EmptyViewTemplate = value; return this; }

    /// <inheritdoc />
    protected override void OnParentSet()
    {
        base.OnParentSet();
        UpdateEmptyView();
    }

    /// <summary>Shows or hides the empty view, and creates it when it is needed: in a tree, where everything else is set.</summary>
    private void UpdateEmptyView()
    {
        var isShown = RowCount == 0 && !IsLoadMoreActive;
        if (isShown && Parent is not null && EmptyView is null && _createdEmptyView is null && EmptyViewTemplate is { } template)
        {
            _usedEmptyTemplate = Select(template);
            _createdEmptyView = _usedEmptyTemplate?.CreateContent() switch
            {
                null => null,
                ISkUiView view => view,
                _ => throw new InvalidOperationException($"{nameof(EmptyViewTemplate)} of {nameof(SkUiDataGrid)} must create drawn (SkUi*) views; put native views inside an SkUiMauiContentView.")
            };
        }
        Body.Content.SetEmptyView(EmptyView ?? _createdEmptyView, isShown);
    }

    private DataTemplate? Select(DataTemplate template) => template is DataTemplateSelector selector ? selector.SelectTemplate(BindingContext, this) : template;

    /// <summary>The binding context changed: a selector may choose another template for it.</summary>
    private void ReselectEmptyView()
    {
        if (EmptyViewTemplate is not DataTemplateSelector selector || (_createdEmptyView is not null && ReferenceEquals(Select(selector), _usedEmptyTemplate)))
            return;
        _createdEmptyView = null;
        UpdateEmptyView();
    }
}
