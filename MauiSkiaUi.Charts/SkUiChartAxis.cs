using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace MauiSkiaUi.Charts;

/// <summary>
/// An axis of a <see cref="SkUiChart"/> or <see cref="SkUiCoreChart"/>: what its values are, where it starts and ends, and its
/// texts. Bindable, so XAML binds it to the chart's view model; charts follow every change and are not kept alive.
/// </summary>
/// <remarks>In XAML its <see cref="Lines"/> are its content.</remarks>
[ContentProperty(nameof(Lines))]
public class SkUiChartAxis : Element
{
    private const double LargestAngle = 90;
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiChartBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiChartBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiChartAxis);

    /// <summary>Bindable property for <see cref="Kind"/>.</summary>
    public static readonly BindableProperty KindProperty = BindableProperty.Create(nameof(Kind), typeof(SkUiChartAxisKind), BindableDeclaringType, SkUiChartAxisKind.Numeric,
        validateValue: SkUiChartBindable.Defined<SkUiChartAxisKind>());

    /// <summary>Bindable property for <see cref="Minimum"/>.</summary>
    public static readonly BindableProperty MinimumProperty = BindableProperty.Create(nameof(Minimum), typeof(double?), BindableDeclaringType, null,
        validateValue: static (_, value) => SkUiChartBindable.IsNumberOrNull(value));

    /// <summary>Bindable property for <see cref="Maximum"/>.</summary>
    public static readonly BindableProperty MaximumProperty = BindableProperty.Create(nameof(Maximum), typeof(double?), BindableDeclaringType, null,
        validateValue: static (_, value) => SkUiChartBindable.IsNumberOrNull(value));

    /// <summary>Bindable property for <see cref="Title"/>.</summary>
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="LabelFormat"/>.</summary>
    public static readonly BindableProperty LabelFormatProperty = BindableProperty.Create(nameof(LabelFormat), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="ShowsGridLines"/>.</summary>
    public static readonly BindableProperty ShowsGridLinesProperty = BindableProperty.Create(nameof(ShowsGridLines), typeof(bool?), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="LabelText"/>.</summary>
    public static readonly BindableProperty LabelTextProperty = BindableProperty.Create(nameof(LabelText), typeof(Func<double, string?>), BindableDeclaringType, null);

    /// <summary>Bindable property for <see cref="Step"/>.</summary>
    public static readonly BindableProperty StepProperty = BindableProperty.Create(nameof(Step), typeof(double?), BindableDeclaringType, null,
        validateValue: static (_, value) => value is null || SkUiChartBindable.IsSize(value));

    /// <summary>Bindable property for <see cref="ShowsEndLabels"/>.</summary>
    public static readonly BindableProperty ShowsEndLabelsProperty = BindableProperty.Create(nameof(ShowsEndLabels), typeof(bool), BindableDeclaringType, false);

    /// <summary>Bindable property for <see cref="LabelAngle"/>.</summary>
    public static readonly BindableProperty LabelAngleProperty = BindableProperty.Create(nameof(LabelAngle), typeof(double), BindableDeclaringType, 0d,
        validateValue: static (_, value) => value is >= -LargestAngle and <= LargestAngle);

    private readonly LineCollection _lines;

    /// <summary>Creates an axis of numbers.</summary>
    public SkUiChartAxis() => _lines = new LineCollection(this);

    /// <summary>What the values are.</summary>
    public SkUiChartAxisKind Kind { get => (SkUiChartAxisKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <summary>
    /// Where the axis starts, exactly; <c>null</c> (default): from the data, on a numeric axis moved out to a round value. A date is its
    /// <see cref="DateTime.Ticks"/> (<see cref="SetMinimum(DateTime?)"/>). Not used by a category axis.
    /// </summary>
    public double? Minimum { get => (double?)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }

    /// <summary>Where the axis ends, exactly; <c>null</c> (default): from the data, as <see cref="Minimum"/>.</summary>
    public double? Maximum { get => (double?)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>What the axis shows, e.g. "Orders per day".</summary>
    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>
    /// .NET format of the labels in the current culture (<c>"C0"</c>, <c>"MMM yyyy"</c>); <c>null</c> (default): as many digits, or parts of a
    /// date, as the distance between two labels needs. A format that does not fit the axis's values is ignored.
    /// </summary>
    public string? LabelFormat { get => (string?)GetValue(LabelFormatProperty); set => SetValue(LabelFormatProperty, value); }

    /// <summary>
    /// Gives the text of a value, wherever the chart writes one of this axis (labels, tooltip, screen readers); where it gives <c>null</c>, and
    /// without it, <see cref="LabelFormat"/> does. A date is its <see cref="DateTime.Ticks"/> (<see cref="SetDateLabelText"/>), a category its
    /// place, from 0. It should give the same text for the same value: set another function when they change.
    /// </summary>
    public Func<double, string?>? LabelText { get => (Func<double, string?>?)GetValue(LabelTextProperty); set => SetValue(LabelTextProperty, value); }

    /// <summary>
    /// The distance between two labels, counted from <see cref="Minimum"/>, else from zero; <c>null</c> (default): a round one that suits the space.
    /// Where there is no room for all of them, every second, third, … is shown. On a date axis it is in <see cref="TimeSpan.Ticks"/>
    /// (<see cref="SetStep(TimeSpan?)"/>). Not used by a category axis.
    /// </summary>
    public double? Step { get => (double?)GetValue(StepProperty); set => SetValue(StepProperty, value); }

    /// <summary>
    /// Whether the two ends of the axis have a label too, where no step ends there; a label too near to them is left out. Not used by a
    /// category axis.
    /// </summary>
    public bool ShowsEndLabels { get => (bool)GetValue(ShowsEndLabelsProperty); set => SetValue(ShowsEndLabelsProperty, value); }

    /// <summary>
    /// The angle the labels of the x axis are turned by when they do not all fit beside each other, -90 to 90 degrees; below zero they rise towards their
    /// end. 0 (default): they stay level, and some are left out.
    /// </summary>
    public double LabelAngle { get => (double)GetValue(LabelAngleProperty); set => SetValue(LabelAngleProperty, value); }

    /// <summary>Lines across the plot at values of this axis, over the series; later ones over earlier ones. A line is in one axis at a time.</summary>
    public IList<SkUiChartReferenceLine> Lines => _lines;

    /// <summary>Whether a line crosses the plot at each label; <c>null</c> (default): on the y axis only.</summary>
    public bool? ShowsGridLines { get => (bool?)GetValue(ShowsGridLinesProperty); set => SetValue(ShowsGridLinesProperty, value); }

    /// <summary>Sets <see cref="Kind"/>.</summary>
    public SkUiChartAxis SetKind(SkUiChartAxisKind value)
    {
        SkUiChartBindable.ThrowIfNotDefined(value, nameof(value));
        Kind = value;
        return this;
    }

    /// <summary>Sets <see cref="Minimum"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    public SkUiChartAxis SetMinimum(double? value) { SkUiChartBindable.ThrowIfNotNumberOrNull(value, nameof(value)); Minimum = value; return this; }

    /// <summary>Sets <see cref="Minimum"/> of a date axis.</summary>
    public SkUiChartAxis SetMinimum(DateTime? value) { Minimum = value?.Ticks; return this; }

    /// <summary>Sets <see cref="Maximum"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    public SkUiChartAxis SetMaximum(double? value) { SkUiChartBindable.ThrowIfNotNumberOrNull(value, nameof(value)); Maximum = value; return this; }

    /// <summary>Sets <see cref="Maximum"/> of a date axis.</summary>
    public SkUiChartAxis SetMaximum(DateTime? value) { Maximum = value?.Ticks; return this; }

    /// <summary>Sets <see cref="Title"/>.</summary>
    public SkUiChartAxis SetTitle(string? value) { Title = value; return this; }

    /// <summary>Sets <see cref="LabelFormat"/>.</summary>
    public SkUiChartAxis SetLabelFormat(string? value) { LabelFormat = value; return this; }

    /// <summary>Sets <see cref="ShowsGridLines"/>.</summary>
    public SkUiChartAxis SetShowsGridLines(bool? value) { ShowsGridLines = value; return this; }

    /// <summary>Sets <see cref="LabelText"/>.</summary>
    public SkUiChartAxis SetLabelText(Func<double, string?>? value) { LabelText = value; return this; }

    /// <summary>Sets <see cref="LabelText"/> of a date axis.</summary>
    public SkUiChartAxis SetDateLabelText(Func<DateTime, string?>? value)
    {
        LabelText = value is null ? null : ticks => value(new DateTime((long)Math.Clamp(ticks, 0, SkUiChartDateTicks.LastTicks)));
        return this;
    }

    /// <summary>Sets <see cref="Step"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a finite number above zero.</exception>
    public SkUiChartAxis SetStep(double? value)
    {
        if (value is { } step && !SkUiChartBindable.IsSize(step))
            throw new ArgumentOutOfRangeException(nameof(value), value, "The step must be finite and above zero.");
        Step = value;
        return this;
    }

    /// <summary>Sets <see cref="Step"/> of a date axis.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not above zero.</exception>
    public SkUiChartAxis SetStep(TimeSpan? value) => SetStep((double?)value?.Ticks);

    /// <summary>Sets <see cref="ShowsEndLabels"/>.</summary>
    public SkUiChartAxis SetShowsEndLabels(bool value) { ShowsEndLabels = value; return this; }

    /// <summary>Sets <see cref="LabelAngle"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not between -90 and 90.</exception>
    public SkUiChartAxis SetLabelAngle(double value)
    {
        if (value is not (>= -LargestAngle and <= LargestAngle))
            throw new ArgumentOutOfRangeException(nameof(value), value, "The angle must be between -90 and 90 degrees.");
        LabelAngle = value;
        return this;
    }

    /// <summary>Adds a line across the plot.</summary>
    public SkUiChartAxis AddLine(SkUiChartReferenceLine line) { _lines.Add(line); return this; }

    /// <inheritdoc />
    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        foreach (var line in _lines)
            SetInheritedBindingContext(line, BindingContext);
    }

    private void OnLinesChanged() => OnPropertyChanged(nameof(Lines));

    /// <summary>The lines, whose parent is the axis: its binding context, the app theme and resources reach them.</summary>
    private sealed class LineCollection(SkUiChartAxis axis) : Collection<SkUiChartReferenceLine>
    {
        // Weak: a line the app keeps does not keep the axis, and the chart with it.
        private readonly Dictionary<SkUiChartReferenceLine, SkUiWeakListener<SkUiChartAxis>> _listeners = [];

        protected override void InsertItem(int index, SkUiChartReferenceLine item)
        {
            ThrowIfNotNew(item);
            base.InsertItem(index, item);
            Attach(item);
            axis.OnLinesChanged();
        }

        protected override void SetItem(int index, SkUiChartReferenceLine item)
        {
            var old = this[index];
            if (ReferenceEquals(item, old))
                return;
            ThrowIfNotNew(item);
            base.SetItem(index, item);
            Detach(old);
            Attach(item);
            axis.OnLinesChanged();
        }

        protected override void RemoveItem(int index)
        {
            var old = this[index];
            base.RemoveItem(index);
            Detach(old);
            axis.OnLinesChanged();
        }

        protected override void ClearItems()
        {
            var old = this.ToArray();
            base.ClearItems();
            foreach (var line in old)
                Detach(line);
            axis.OnLinesChanged();
        }

        private static void ThrowIfNotNew(SkUiChartReferenceLine item)
        {
            ArgumentNullException.ThrowIfNull(item);
            if (item.Parent is not null)
                throw new ArgumentException("The line is in an axis already.", nameof(item));
        }

        private void Attach(SkUiChartReferenceLine line)
        {
            line.Parent = axis;
            SetInheritedBindingContext(line, axis.BindingContext);
            var listener = new SkUiWeakListener<SkUiChartAxis>(axis, static (owner, _) => owner.OnLinesChanged());
            listener.Listen(line);
            _listeners[line] = listener;
        }

        private void Detach(SkUiChartReferenceLine line)
        {
            if (_listeners.Remove(line, out var listener))
                listener.Listen(null);
            line.Parent = null;
        }
    }
}
