using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi;

/// <summary>
/// One tab of a <see cref="SkUiTabView"/>: its header (<see cref="Header"/>, <see cref="Icon"/>, <see cref="BadgeText"/>, drawn by
/// the look, or a view of the app's from <see cref="HeaderTemplate"/>) and its pane (<see cref="Content"/>, a drawn view, or
/// <see cref="ContentTemplate"/>, made once). The pane is created when it first comes into view and kept after that. A tab item
/// takes the tab view's binding context.
/// </summary>
[ContentProperty(nameof(Content))]
public class SkUiTabItem : Element
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiTabItem);

    /// <summary>Bindable property for <see cref="Header"/>.</summary>
    public static readonly BindableProperty HeaderProperty = BindableProperty.Create(nameof(Header), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="Icon"/>.</summary>
    public static readonly BindableProperty IconProperty = BindableProperty.Create(nameof(Icon), typeof(ImageSource), BindableDeclaringType, null,
        propertyChanged: static (item, previous, _) => ((SkUiTabItem)item).OnIconChanged((ImageSource?)previous));

    /// <summary>Bindable property for <see cref="BadgeText"/>.</summary>
    public static readonly BindableProperty BadgeTextProperty = BindableProperty.Create(nameof(BadgeText), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="IsEnabled"/>.</summary>
    public static readonly BindableProperty IsEnabledProperty = BindableProperty.Create(nameof(IsEnabled), typeof(bool), BindableDeclaringType, true);

    /// <summary>Bindable property for <see cref="Content"/>.</summary>
    public static readonly BindableProperty ContentProperty = BindableProperty.Create(nameof(Content), typeof(View), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="ContentTemplate"/>.</summary>
    public static readonly BindableProperty ContentTemplateProperty = BindableProperty.Create(nameof(ContentTemplate), typeof(DataTemplate), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="HeaderTemplate"/>.</summary>
    public static readonly BindableProperty HeaderTemplateProperty = BindableProperty.Create(nameof(HeaderTemplate), typeof(DataTemplate), BindableDeclaringType, null);

    private static readonly BindablePropertyKey IsSelectedPropertyKey = BindableProperty.CreateReadOnly(nameof(IsSelected), typeof(bool), BindableDeclaringType, false);

    /// <summary>Bindable property for <see cref="IsSelected"/> (read-only).</summary>
    public static readonly BindableProperty IsSelectedProperty = IsSelectedPropertyKey.BindableProperty;

    private static readonly BindablePropertyKey CurrentTextColorPropertyKey = BindableProperty.CreateReadOnly(nameof(CurrentTextColor), typeof(Color), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="CurrentTextColor"/> (read-only).</summary>
    public static readonly BindableProperty CurrentTextColorProperty = CurrentTextColorPropertyKey.BindableProperty;

    /// <summary>Creates an empty tab.</summary>
    public SkUiTabItem() { }

    /// <summary>Creates a tab with <paramref name="header"/> and <paramref name="content"/>.</summary>
    public SkUiTabItem(string? header, View? content = null)
    {
        Header = header;
        Content = content;
    }

    /// <summary>The header's text (default <c>null</c>).</summary>
    public string? Header { get => (string?)GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }

    /// <summary>An icon at the start of the header's text (above it in some looks), or alone.</summary>
    public ImageSource? Icon { get => (ImageSource?)GetValue(IconProperty); set => SetValue(IconProperty, value); }

    /// <summary>A badge at the header's top end: a number or a short text in a small pill; an empty string a dot; <c>null</c> (default) none.</summary>
    public string? BadgeText { get => (string?)GetValue(BadgeTextProperty); set => SetValue(BadgeTextProperty, value); }

    /// <summary>Whether the user can select the tab (default <c>true</c>); a disabled tab is dimmed and skipped by swipes and keys, and code can still select it.</summary>
    public bool IsEnabled { get => (bool)GetValue(IsEnabledProperty); set => SetValue(IsEnabledProperty, value); }

    /// <summary>The pane: a drawn view (native views go inside an <see cref="SkUiMauiContentView"/>).</summary>
    public View? Content { get => (View?)GetValue(ContentProperty); set => SetValue(ContentProperty, value); }

    /// <summary>Makes the pane when it is first shown, when <see cref="Content"/> is not set.</summary>
    public DataTemplate? ContentTemplate { get => (DataTemplate?)GetValue(ContentTemplateProperty); set => SetValue(ContentTemplateProperty, value); }

    /// <summary>
    /// Makes a header view of the app's for this tab (a drawn view, made once), in place of the look's text, icon and badge;
    /// <c>null</c> (default): the tab view's <see cref="SkUiTabView.HeaderTemplate"/>, else the look's header. The view's binding
    /// context is this tab item (<c>{Binding Header}</c>, <c>{Binding IsSelected}</c>, <c>{Binding CurrentTextColor}</c>), and its
    /// root is in the <c>Selected</c> visual state while the tab is selected (<c>Disabled</c> while it is disabled). It takes no
    /// input, focus or screen reader of its own: a tap selects the tab, and screen readers read <see cref="Header"/>.
    /// </summary>
    public DataTemplate? HeaderTemplate { get => (DataTemplate?)GetValue(HeaderTemplateProperty); set => SetValue(HeaderTemplateProperty, value); }

    /// <summary>Whether the tab is the selected one (set by its tab view): for header views and triggers.</summary>
    public bool IsSelected { get => (bool)GetValue(IsSelectedProperty); private set => SetValue(IsSelectedPropertyKey, value); }

    /// <summary>
    /// The color the look gives this tab's header text now: selected, unselected or disabled, with the tab view's
    /// <see cref="SkUiTabView.HeaderTextColor"/> / <see cref="SkUiTabView.SelectedHeaderTextColor"/> over the look's; <c>null</c>
    /// outside a tab view. A header view of the app's binds to it to look like the drawn headers.
    /// </summary>
    public Color? CurrentTextColor { get => (Color?)GetValue(CurrentTextColorProperty); private set => SetValue(CurrentTextColorPropertyKey, value); }

    /// <summary>Sets <see cref="Header"/> (same as the property setter).</summary>
    public SkUiTabItem SetHeader(string? value) { Header = value; return this; }

    /// <summary>Sets <see cref="Icon"/> (same as the property setter).</summary>
    public SkUiTabItem SetIcon(ImageSource? value) { Icon = value; return this; }

    /// <summary>Sets <see cref="BadgeText"/> (same as the property setter).</summary>
    public SkUiTabItem SetBadgeText(string? value) { BadgeText = value; return this; }

    /// <summary>Sets <see cref="IsEnabled"/> (same as the property setter).</summary>
    public SkUiTabItem SetIsEnabled(bool value) { IsEnabled = value; return this; }

    /// <summary>Sets <see cref="Content"/> (same as the property setter).</summary>
    public SkUiTabItem SetContent(View? value) { Content = value; return this; }

    /// <summary>Sets <see cref="ContentTemplate"/> (same as the property setter).</summary>
    public SkUiTabItem SetContentTemplate(DataTemplate? value) { ContentTemplate = value; return this; }

    /// <summary>Sets <see cref="HeaderTemplate"/> (same as the property setter).</summary>
    public SkUiTabItem SetHeaderTemplate(DataTemplate? value) { HeaderTemplate = value; return this; }

    /// <summary>The tab view tells the tab whether it is selected and its header's text color (<c>null</c>: it left).</summary>
    internal void SetHeaderState(bool selected, Color? textColor)
    {
        IsSelected = selected;
        CurrentTextColor = textColor;
    }

    private void OnIconChanged(ImageSource? previous)
    {
        if (previous is not null && ReferenceEquals(previous.Parent, this))
        {
            previous.Parent = null;
            (Parent as SkUiTabView)?.ReadoptIcon(previous);
        }
        AdoptIcon();
    }

    /// <summary>
    /// The icon becomes the item's child, as in MAUI: bindings and dynamic resources inside it (a color, a glyph) resolve against
    /// the item. One that several items share belongs to the last that took it, and to another of
    /// the same control when that one lets it go.
    /// </summary>
    internal void AdoptIcon()
    {
        if (Icon is not { } icon)
            return;
        icon.Parent = this;
        SetInheritedBindingContext(icon, BindingContext);
    }

    /// <inheritdoc />
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        if (Icon is not { } icon)
            return;
        if (ReferenceEquals(icon.Parent, this))
            SetInheritedBindingContext(icon, BindingContext);
        else if (icon.Parent is null && Parent is not null)
            AdoptIcon(); // an item of another control had it, and left
    }
}
