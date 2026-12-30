using MauiSkiaUi;
using MauiSkiaUi.Charts;

namespace MauiSkiaUiDemo;

/// <summary><see cref="SkUiSparkline"/>: its kinds, the dot of the last value, color and line width.</summary>
public sealed class SparklineDemoPage : ComponentDemoPage
{
    private const int Count = 24;
    private readonly Random _random = new(23);
    private readonly SkUiSparkline _sparkline;

    public SparklineDemoPage() : base(nameof(SkUiSparkline), new SkUiSparkline(), widthRange: (24, 720, 200), heightRange: (12, 200, 48))
    {
        _sparkline = (SkUiSparkline)SkiaControl;
        SemanticProperties.SetDescription(_sparkline, "Price of the last 24 hours");
        ShowNewValues();

        Choice(nameof(SkUiSparkline.Kind), Enum.GetNames<SkUiSparklineKind>(), nameof(SkUiSparklineKind.Line),
            value => _sparkline.Kind = Enum.Parse<SkUiSparklineKind>(value), () => _sparkline.Kind.ToString());
        Toggle(nameof(SkUiSparkline.ShowsLastPoint), false, value => _sparkline.ShowsLastPoint = value, () => _sparkline.ShowsLastPoint);
        Number(nameof(SkUiSparkline.StrokeWidth), 0.5, 6, 1.5, value => _sparkline.StrokeWidth = value, () => _sparkline.StrokeWidth);
        Choice(nameof(SkUiSparkline.Color), ["Default", "Green", "Red"], "Default",
            value => _sparkline.Color = value switch { "Green" => Colors.SeaGreen, "Red" => Colors.IndianRed, _ => null },
            () => _sparkline.Color is not { } color ? "Default" : color.Equals(Colors.SeaGreen) ? "Green" : "Red");
        ActionButton("New values", ShowNewValues);
    }

    private void ShowNewValues()
    {
        var values = new double[Count];
        var value = 20d;
        for (var index = 0; index < values.Length; index++)
            values[index] = value = Math.Max(0, value + (_random.NextDouble() - 0.5) * 8);
        _sparkline.Values = values;
    }
}
