using MauiSkiaUi.Core;

namespace MauiSkiaUi.DataGrid;

/// <summary>The text of a cell. Screen readers read it with the name of its column; what they read is asked for only while one runs.</summary>
internal sealed class SkUiDataGridCellLabel(SkUiDataGridRowBase row) : SkUiCoreLabel
{
    /// <summary>The column it shows; <c>null</c>: it is no cell.</summary>
    public SkUiDataGridColumn? Column { get; set; }

    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        if (Column is not null && row.GetTemplate(Column) is null) // a template's view has an element of its own
            row.Describe(info, Column);
    }

    protected override bool OnSemanticsAction(SkUiSemanticsActions action) =>
        (Column is not null && row.Act(action, Column)) || base.OnSemanticsAction(action);
}

/// <summary>
/// Around the view of a column's template: tells screen readers the column and what a tap on the cell does, and the grid the keys that the
/// view leaves. Texts of the view are read with it, its buttons by themselves.
/// </summary>
internal sealed class SkUiDataGridCellHost(SkUiDataGridRowBase row, View view) : SkUiLayout
{
    public View View { get; } = view;

    public SkUiDataGridColumn? Column { get; set; }

    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        if (Column is not null)
            row.Describe(info, Column);
    }

    protected override bool OnSemanticsAction(SkUiSemanticsActions action) =>
        (Column is not null && row.Act(action, Column)) || base.OnSemanticsAction(action);

    protected override void OnKeyDown(SkUiKeyEventArgs args)
    {
        base.OnKeyDown(args);
        if (!args.Handled && Column is not null && !HasFocusedField(this))
            args.Handled = row.UseKey(args, Column);
    }

    /// <summary>A text field keeps its keys.</summary>
    private static bool HasFocusedField(IVisualTreeElement element) =>
        element is SkUiInputView { IsFocused: true } or SkUiCoreInputView { IsFocused: true } || element.GetVisualChildren().Any(HasFocusedField);

    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => ((IView)View).Measure(widthConstraint, heightConstraint);

    protected override void ArrangeContent(Size size) => ((IView)View).Arrange(new Rect(Point.Zero, size));
}
