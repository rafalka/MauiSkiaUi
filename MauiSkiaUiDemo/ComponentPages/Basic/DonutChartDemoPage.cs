using MauiSkiaUi;
using MauiSkiaUi.Charts;

namespace MauiSkiaUiDemo;

/// <summary><see cref="SkUiDonutChart"/>: its hole, where it starts, its colors, and a ring without values.</summary>
public sealed class DonutChartDemoPage : ComponentDemoPage
{
    private static readonly Color[] StateColors = [Colors.SeaGreen, Colors.Goldenrod, Colors.IndianRed];
    private readonly Random _random = new(23);
    private readonly SkUiDonutChart _donut;
    private bool _isEmpty;

    private sealed record State(string Name, int Count, Color Color);

    public DonutChartDemoPage() : base(nameof(SkUiDonutChart), new SkUiDonutChart(), widthRange: (24, 480, 160), heightRange: (24, 480, 160))
    {
        _donut = (SkUiDonutChart)SkiaControl;
        _donut.SetSliceValue(item => ((State)item).Count).SetSliceName(item => ((State)item).Name);
        ShowNewValues();
        _donut.Tapped += (_, _) => Feedback("Tapped");

        Number(nameof(SkUiDonutChart.InnerRadius), 0, 0.95, 0.6, value => _donut.InnerRadius = value, () => _donut.InnerRadius);
        Number(nameof(SkUiDonutChart.StartAngle), -180, 180, -90, value => _donut.StartAngle = value, () => _donut.StartAngle);
        Toggle(nameof(SkUiDonutChart.SliceColor), false, value => _donut.SliceColor = value ? static item => ((State)item).Color : null, () => _donut.SliceColor is not null);
        Toggle("No values", false, value =>
        {
            _isEmpty = value;
            ShowNewValues();
        }, () => _isEmpty);
        ActionButton("New values", ShowNewValues);
    }

    private void ShowNewValues()
    {
        string[] names = ["Done", "Open", "Late"];
        var states = names.Select((name, index) => new State(name, _isEmpty ? 0 : _random.Next(1, 10), StateColors[index])).ToArray();
        _donut.ItemsSource = states;
        Feedback(string.Join(", ", states.Select(state => $"{state.Name} {state.Count}")));
    }
}
