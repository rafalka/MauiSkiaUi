using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>Layout calculation tests for <see cref="SkUiCoreGrid"/>.</summary>
public class CoreGridLayoutTests
{
    [Fact]
    public void EmptyDefinitions_ImplyOneStarRowAndColumn()
    {
        var grid = new SkUiCoreGrid();
        // No explicit size → Fill stretches into the star cell.
        var box = new SkUiCoreBox();
        grid.Add(box);

        grid.Measure(200, 100);
        grid.Arrange(new Rect(0, 0, 200, 100));

        Assert.Equal(1, grid.RowCount);
        Assert.Equal(1, grid.ColumnCount);
        Assert.Equal(200, grid.GetColumnWidth(0), 1);
        Assert.Equal(100, grid.GetRowHeight(0), 1);
        Assert.Equal(new Rect(0, 0, 200, 100), box.Frame);
    }

    [Fact]
    public void AbsoluteTracks_MatchSizesPlusSpacingAndPadding()
    {
        var grid = new SkUiCoreGrid()
            .SetPadding(new Thickness(10))
            .SetRowSpacing(5)
            .SetColumnSpacing(8)
            .SetRowDefinitions([
                new SkUiCoreRowDefinition(new SkUiCoreGridLength(30)),
                new SkUiCoreRowDefinition(new SkUiCoreGridLength(40))
            ])
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(new SkUiCoreGridLength(50)),
                new SkUiCoreColumnDefinition(new SkUiCoreGridLength(60))
            ]);

        var a = new SkUiCoreBox();
        var b = new SkUiCoreBox();
        grid.Add(a, 0, 0);
        grid.Add(b, 1, 1);

        var desired = grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        // 50+8+60 + pad20 = 138; 30+5+40 + pad20 = 95
        Assert.Equal(138, desired.Width, 1);
        Assert.Equal(95, desired.Height, 1);

        grid.Arrange(new Rect(0, 0, desired.Width, desired.Height));
        Assert.Equal(new Rect(10, 10, 50, 30), a.Frame);
        Assert.Equal(new Rect(10 + 50 + 8, 10 + 30 + 5, 60, 40), b.Frame);
    }

    [Fact]
    public void AutoTracks_SizeToLargestChildInTrack()
    {
        var grid = new SkUiCoreGrid()
            .SetRowDefinitions([new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto)])
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto)
            ]);

        var wide = FixedBox(80, 20);
        var tall = FixedBox(30, 40);
        grid.Add(wide, 0, 0);
        grid.Add(tall, 0, 1);

        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        grid.Arrange(new Rect(0, 0, grid.DesiredSize.Width, grid.DesiredSize.Height));

        Assert.Equal(80, grid.GetColumnWidth(0), 1);
        Assert.Equal(30, grid.GetColumnWidth(1), 1);
        Assert.Equal(40, grid.GetRowHeight(0), 1);
        // Explicit sizes keep their size; Fill then centers them in the cell, as MAUI's ComputeFrame.
        Assert.Equal(new Rect(0, 10, 80, 20), wide.Frame);
        Assert.Equal(new Rect(80, 0, 30, 40), tall.Frame);
        Assert.Equal(new Rect(0, 0, 80, 40), grid.GetCellBounds(0, 0));
    }

    [Fact]
    public void StarTracks_SplitRemainingSpaceByWeight()
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(new SkUiCoreGridLength(40)),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star),
                new SkUiCoreColumnDefinition(new SkUiCoreGridLength(2, SkUiCoreGridUnitType.Star))
            ])
            .SetRowDefinitions([new SkUiCoreRowDefinition(SkUiCoreGridLength.Star)]);

        var a = new SkUiCoreBox();
        var b = new SkUiCoreBox();
        var c = new SkUiCoreBox();
        grid.Add(a, 0, 0);
        grid.Add(b, 0, 1);
        grid.Add(c, 0, 2);

        grid.Measure(200, 100);
        grid.Arrange(new Rect(0, 0, 200, 100));

        Assert.Equal(40, grid.GetColumnWidth(0), 1);
        Assert.Equal(160.0 / 3, grid.GetColumnWidth(1), 1);
        Assert.Equal(320.0 / 3, grid.GetColumnWidth(2), 1);
        Assert.Equal(100, grid.GetRowHeight(0), 1);
    }

    [Fact]
    public void ColumnSpan_UnionsTracksAndSpacing()
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(new SkUiCoreGridLength(50)),
                new SkUiCoreColumnDefinition(new SkUiCoreGridLength(50))
            ])
            .SetRowDefinitions([new SkUiCoreRowDefinition(new SkUiCoreGridLength(40))])
            .SetColumnSpacing(10);

        var spanned = new SkUiCoreBox();
        grid.Add(spanned, 0, 0, rowSpan: 1, columnSpan: 2);

        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        grid.Arrange(new Rect(0, 0, grid.DesiredSize.Width, grid.DesiredSize.Height));

        Assert.Equal(new Rect(0, 0, 110, 40), spanned.Frame);
        Assert.Equal(new Rect(0, 0, 110, 40), grid.GetCellBounds(0, 0, 1, 2));
    }

    [Fact]
    public void AutoSpan_GrowsTracksForSpannedContent()
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto)
            ])
            .SetRowDefinitions([new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto)]);

        var spanned = FixedBox(100, 20);
        grid.Add(spanned, 0, 0, columnSpan: 2);

        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        grid.Arrange(new Rect(0, 0, grid.DesiredSize.Width, grid.DesiredSize.Height));

        Assert.Equal(100, grid.DesiredSize.Width, 1);
        Assert.Equal(100, spanned.Frame.Width, 1);
    }

    [Fact]
    public void HiddenChild_IsSkippedByTracks()
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto)
            ])
            .SetRowDefinitions([new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto)]);

        var visible = FixedBox(40, 20);
        var hidden = FixedBox(200, 200);
        hidden.IsVisible = false;
        grid.Add(visible, 0, 0);
        grid.Add(hidden, 0, 1);

        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        grid.Arrange(new Rect(0, 0, grid.DesiredSize.Width, grid.DesiredSize.Height));

        Assert.Equal(40, grid.GetColumnWidth(0), 1);
        Assert.Equal(0, grid.GetColumnWidth(1), 1);
        Assert.Equal(Rect.Zero, hidden.Frame);
    }

    [Fact]
    public void Alignment_CentersChildInsideLargerCell()
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([new SkUiCoreColumnDefinition(new SkUiCoreGridLength(100))])
            .SetRowDefinitions([new SkUiCoreRowDefinition(new SkUiCoreGridLength(80))]);

        var box = FixedBox(40, 20);
        box.HorizontalAlignment = LayoutAlignment.Center;
        box.VerticalAlignment = LayoutAlignment.Center;
        grid.Add(box);

        grid.Measure(100, 80);
        grid.Arrange(new Rect(0, 0, 100, 80));

        Assert.Equal(new Rect(30, 30, 40, 20), box.Frame);
    }

    [Fact]
    public void DefinitionMinMax_ClampsAbsoluteAndAuto()
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(new SkUiCoreGridLength(200)).SetMaxWidth(80).SetMinWidth(40)
            ])
            .SetRowDefinitions([
                new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto).SetMinHeight(50).SetMaxHeight(60)
            ]);

        var box = FixedBox(10, 10);
        grid.Add(box);

        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        grid.Arrange(new Rect(0, 0, grid.DesiredSize.Width, grid.DesiredSize.Height));

        Assert.Equal(80, grid.GetColumnWidth(0), 1);
        Assert.Equal(50, grid.GetRowHeight(0), 1);
    }

    [Fact]
    public void StarMax_RedistributesLeftover()
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star).SetMaxWidth(40),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)
            ])
            .SetRowDefinitions([new SkUiCoreRowDefinition(SkUiCoreGridLength.Star)]);

        grid.Add(new SkUiCoreBox(), 0, 0);
        grid.Add(new SkUiCoreBox(), 0, 1);

        grid.Measure(200, 50);
        grid.Arrange(new Rect(0, 0, 200, 50));

        Assert.Equal(40, grid.GetColumnWidth(0), 1);
        Assert.Equal(160, grid.GetColumnWidth(1), 1);
    }

    [Fact]
    public void StarMin_IsFloorNotAddedToProportionalShare()
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star).SetMinWidth(40),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)
            ])
            .SetRowDefinitions([
                new SkUiCoreRowDefinition(SkUiCoreGridLength.Star).SetMinHeight(40),
                new SkUiCoreRowDefinition(SkUiCoreGridLength.Star)
            ]);

        grid.Add(new SkUiCoreBox(), 0, 0);
        grid.Add(new SkUiCoreBox(), 0, 1);
        grid.Add(new SkUiCoreBox(), 1, 0);

        grid.Measure(200, 200);
        grid.Arrange(new Rect(0, 0, 200, 200));

        Assert.Equal(100, grid.GetColumnWidth(0), 1);
        Assert.Equal(100, grid.GetColumnWidth(1), 1);
        Assert.Equal(100, grid.GetRowHeight(0), 1);
        Assert.Equal(100, grid.GetRowHeight(1), 1);
    }

    [Fact]
    public void StarMin_TakesFromSiblingWhenShareIsSmaller()
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star).SetMinWidth(150),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)
            ])
            .SetRowDefinitions([new SkUiCoreRowDefinition(SkUiCoreGridLength.Star)]);

        grid.Add(new SkUiCoreBox(), 0, 0);
        grid.Add(new SkUiCoreBox(), 0, 1);

        grid.Measure(200, 40);
        grid.Arrange(new Rect(0, 0, 200, 40));

        Assert.Equal(150, grid.GetColumnWidth(0), 1);
        Assert.Equal(50, grid.GetColumnWidth(1), 1);
    }

    [Fact]
    public void SpanDeficit_PrefersRemainingAutoRoomOverStar()
    {
        // Two Auto columns (first capped) + Star: a wide spanned cell must give leftover
        // to the second Auto after the first hits Max — not dump it on the Star track.
        var grid = new SkUiCoreGrid()
            .SetPadding(new Thickness(0))
            .SetColumnSpacing(0)
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto).SetMaxWidth(20),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)
            ])
            .SetRowDefinitions([new SkUiCoreRowDefinition(new SkUiCoreGridLength(20))]);

        var spanned = FixedBox(100, 10);
        grid.Add(spanned, 0, 0, columnSpan: 3);

        grid.Measure(200, 20);
        grid.Arrange(new Rect(0, 0, 200, 20));

        Assert.Equal(20, grid.GetColumnWidth(0), 1);
        Assert.Equal(80, grid.GetColumnWidth(1), 1);
        Assert.Equal(100, grid.GetColumnWidth(2), 1);
    }

    [Fact]
    public void SpotParity_WithMauiGrid_AbsoluteAutoStar()
    {
        var core = new SkUiCoreGrid()
            .SetPadding(new Thickness(10))
            .SetRowSpacing(5)
            .SetColumnSpacing(10)
            .SetRowDefinitions([
                new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto),
                new SkUiCoreRowDefinition(SkUiCoreGridLength.Star)
            ])
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(new SkUiCoreGridLength(60)),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)
            ]);
        var coreFirst = FixedBox(60, 30);
        var coreSecond = new SkUiCoreBox();
        core.Add(coreFirst, 0, 0);
        core.Add(coreSecond, 1, 1);
        core.Measure(240, 160);
        core.Arrange(new Rect(0, 0, 240, 160));

        var maui = new SkUiGrid
        {
            Padding = new Thickness(10),
            RowSpacing = 5,
            ColumnSpacing = 10,
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)],
            ColumnDefinitions = [new ColumnDefinition(new GridLength(60)), new ColumnDefinition(GridLength.Star)]
        };
        var mauiFirst = new SkUiBox { WidthRequest = 60, HeightRequest = 30 };
        var mauiSecond = new SkUiBox();
        Grid.SetRow(mauiSecond, 1);
        Grid.SetColumn(mauiSecond, 1);
        maui.Children.Add(mauiFirst);
        maui.Children.Add(mauiSecond);
        SkUiTestHelpers.Arrange(maui, 240, 160);

        Assert.Equal(150, core.GetColumnWidth(1), 1);
        Assert.Equal(mauiFirst.Frame.X, coreFirst.Frame.X, 1);
        Assert.Equal(mauiFirst.Frame.Y, coreFirst.Frame.Y, 1);
        Assert.Equal(mauiFirst.Frame.Width, coreFirst.Frame.Width, 1);
        Assert.Equal(mauiFirst.Frame.Height, coreFirst.Frame.Height, 1);
        Assert.Equal(mauiSecond.Frame.X, coreSecond.Frame.X, 1);
        Assert.Equal(mauiSecond.Frame.Y, coreSecond.Frame.Y, 1);
        Assert.Equal(mauiSecond.Frame.Width, coreSecond.Frame.Width, 1);
        Assert.Equal(mauiSecond.Frame.Height, coreSecond.Frame.Height, 1);
    }

    [Theory]
    [InlineData(LayoutAlignment.Start)]
    [InlineData(LayoutAlignment.Center)]
    [InlineData(LayoutAlignment.End)]
    [InlineData(LayoutAlignment.Fill)]
    public void StarColumn_MeasuresToContent_LikeMauiGrid(LayoutAlignment alignment)
    {
        // Issue #173: a *,Auto grid measured at a finite width reported the whole width, so a chip (text + remove
        // button) in a wrap layout was as wide as the row. MAUI's GridStructure measures star tracks at their
        // content size, capped at the space available (MinimizeStarsForMeasurement), whatever the alignment.
        var grid = StarAutoGrid(alignment, FixedBox(40, 18), FixedBox(18, 18));

        var desired = grid.Measure(300, double.PositiveInfinity);

        Assert.Equal(58, desired.Width, 1);
        Assert.Equal(18, desired.Height, 1);
        Assert.Equal(MauiStarAutoGrid(40, 18).Measure(300, double.PositiveInfinity).Width, desired.Width, 1);
    }

    [Fact]
    public void StarColumn_MeasureIsCappedAtTheConstraint()
    {
        var text = FixedBox(500, 18);
        var grid = StarAutoGrid(LayoutAlignment.Start, text, FixedBox(18, 18));

        var desired = grid.Measure(300, double.PositiveInfinity);
        grid.Arrange(new Rect(0, 0, 300, 100));

        Assert.Equal(300, desired.Width, 1);
        Assert.Equal(MauiStarAutoGrid(500, 18).Measure(300, double.PositiveInfinity).Width, desired.Width, 1);
        Assert.Equal(282, grid.GetColumnWidth(0), 1);
    }

    [Fact]
    public void StarColumn_FillGridStillExpandsInArrange()
    {
        var text = new SkUiCoreBox { Height = 18 }; // 40 wide by default, as a BoxView
        var button = FixedBox(18, 18);
        var grid = StarAutoGrid(LayoutAlignment.Fill, text, button);
        var host = new SkUiCoreVerticalStackLayout();
        host.Add(grid);

        host.Measure(300, double.PositiveInfinity);
        host.Arrange(new Rect(0, 0, 300, 100));

        Assert.Equal(58, grid.DesiredSize.Width, 1);
        Assert.Equal(new Rect(0, 0, 300, 18), grid.Frame);
        Assert.Equal(282, text.Frame.Width, 1);
        Assert.Equal(282, button.Frame.X, 1);
    }

    [Fact]
    public void StarColumn_StartGridArrangesAtContentWidth()
    {
        var text = FixedBox(40, 18);
        var button = FixedBox(18, 18);
        var grid = StarAutoGrid(LayoutAlignment.Start, text, button);
        var host = new SkUiCoreVerticalStackLayout();
        host.Add(grid);

        host.Measure(300, double.PositiveInfinity);
        host.Arrange(new Rect(0, 0, 300, 100));

        Assert.Equal(new Rect(0, 0, 58, 18), grid.Frame);
        Assert.Equal(new Rect(0, 0, 40, 18), text.Frame);
        Assert.Equal(new Rect(40, 0, 18, 18), button.Frame);
    }

    [Fact]
    public void StarRow_MeasuresToContent_LikeMauiGrid()
    {
        var grid = new SkUiCoreGrid()
            .SetRowDefinitions([new SkUiCoreRowDefinition(SkUiCoreGridLength.Star), new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto)]);
        grid.Add(FixedBox(20, 30), 0, 0);
        grid.Add(FixedBox(20, 10), 1, 0);

        var desired = grid.Measure(100, 300);

        var maui = new SkUiGrid { RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)] };
        var second = new SkUiBox { WidthRequest = 20, HeightRequest = 10 };
        Grid.SetRow(second, 1);
        maui.Children.Add(new SkUiBox { WidthRequest = 20, HeightRequest = 30 });
        maui.Children.Add(second);
        Assert.Equal(40, desired.Height, 1);
        Assert.Equal(maui.Measure(100, 300).Height, desired.Height, 1);
    }

    [Fact]
    public void WeightedStars_MeasureLikeMauiGrid()
    {
        // Two weighted stars and an Auto column, plus spacing and padding.
        var core = new SkUiCoreGrid()
            .SetPadding(new Thickness(4))
            .SetColumnSpacing(6)
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star),
                new SkUiCoreColumnDefinition(new SkUiCoreGridLength(2, SkUiCoreGridUnitType.Star)),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto)
            ])
            .SetRowDefinitions([new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto), new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto)]);
        core.Add(FixedBox(30, 10), 0, 0);
        core.Add(FixedBox(50, 10), 0, 1);
        core.Add(FixedBox(20, 10), 0, 2);
        core.Add(FixedBox(25, 10), 1, 0);

        var maui = new SkUiGrid
        {
            Padding = new Thickness(4),
            ColumnSpacing = 6,
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(2, GridUnitType.Star)), new ColumnDefinition(GridLength.Auto)],
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)]
        };
        AddMauiBox(maui, 30, 0, 0);
        AddMauiBox(maui, 50, 0, 1);
        AddMauiBox(maui, 20, 0, 2);
        AddMauiBox(maui, 25, 1, 0);

        foreach (var width in new[] { 400.0, 100.0 })
            Assert.Equal(maui.Measure(width, double.PositiveInfinity).Width, core.Measure(width, double.PositiveInfinity).Width, 1);
    }

    [Fact]
    public void FillGrid_GivenItsDesiredSize_KeepsEachStarsContent()
    {
        // Review regression: a Fill *,* grid in a wrap layout gets its desired width (120); sharing it by weight
        // (60/60) clipped the 100 wide cell.
        var wide = FixedBox(100, 18);
        var narrow = FixedBox(20, 18);
        wide.SetHorizontalAlignment(LayoutAlignment.Start);
        narrow.SetHorizontalAlignment(LayoutAlignment.Start);
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star), new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)]);
        grid.Add(wide, 0, 0);
        grid.Add(narrow, 0, 1);
        var wrap = new SkUiCoreWrapLayout();
        wrap.Add(grid);

        wrap.Measure(300, double.PositiveInfinity);
        wrap.Arrange(new Rect(0, 0, 300, 100));

        Assert.Equal(120, grid.Frame.Width, 1);
        Assert.Equal(new Rect(0, 0, 100, 18), wide.Frame);
        Assert.Equal(new Rect(100, 0, 20, 18), narrow.Frame);
    }

    [Fact]
    public void FillGrid_InItsFullSlot_StillSharesStarsByWeight()
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star), new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)]);
        grid.Add(FixedBox(100, 18), 0, 0);
        grid.Add(FixedBox(20, 18), 0, 1);

        grid.Measure(300, double.PositiveInfinity);
        grid.Arrange(new Rect(0, 0, 300, 18));

        Assert.Equal(150, grid.GetColumnWidth(0), 1);
        Assert.Equal(150, grid.GetColumnWidth(1), 1);
    }

    [Fact]
    public void FillGrid_GivenItsDesiredSize_TracksStayInsideTheFrame()
    {
        // Review regression: a star grown by an Auto+Star span (MinimumSize) was left out of the content size, so the
        // desired width (110) was smaller than the floors arrange then kept (10 + 100 + 45).
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto).SetMaxWidth(10),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)
            ])
            .SetRowDefinitions([new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto), new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto)]);
        grid.Add(FixedBox(100, 10), 0, 1);
        grid.Add(FixedBox(100, 10), 1, 0, 1, 3);
        var wrap = new SkUiCoreWrapLayout();
        wrap.Add(grid);

        wrap.Measure(300, double.PositiveInfinity);
        wrap.Arrange(new Rect(0, 0, 300, 100));

        var tracks = grid.GetColumnWidth(0) + grid.GetColumnWidth(1) + grid.GetColumnWidth(2);
        Assert.Equal(grid.DesiredSize.Width, grid.Frame.Width, 1);
        Assert.Equal(grid.Frame.Width, tracks, 1);
        Assert.Equal(100, grid.GetColumnWidth(1), 1);
    }

    [Fact]
    public void StarSpan_GivesWhatACappedStarCannotTakeToTheOtherStars()
    {
        // Review regression: the deficit was split evenly and a star at its max dropped its part (desired 70).
        var box = FixedBox(100, 10);
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star).SetMaxWidth(20),
                new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)
            ]);
        grid.SetHorizontalAlignment(LayoutAlignment.Start);
        grid.Add(box, 0, 0, 1, 2);

        var desired = grid.Measure(300, double.PositiveInfinity);
        grid.Arrange(new Rect(0, 0, desired.Width, desired.Height));

        Assert.Equal(100, desired.Width, 1);
        Assert.Equal(20, grid.GetColumnWidth(0), 1);
        Assert.Equal(80, grid.GetColumnWidth(1), 1);
        Assert.Equal(100, box.Frame.Width, 1);
    }

    [Fact]
    public void TrackMetricsAfterMeasure_MatchTheDesiredSize()
    {
        // PR review: after Measure alone the star track still reported the constraint's share (300 in all), while the
        // desired width was 58 + padding and spacing.
        var grid = StarAutoGrid(LayoutAlignment.Start, FixedBox(40, 18), FixedBox(18, 18))
            .SetPadding(new Thickness(5))
            .SetColumnSpacing(4);

        var desired = grid.Measure(300, double.PositiveInfinity);

        var tracks = grid.GetColumnWidth(0) + grid.GetColumnWidth(1) + 4 + 10;
        Assert.Equal(72, desired.Width, 1);
        Assert.Equal(desired.Width, tracks, 1);
        Assert.Equal(40, grid.GetColumnWidth(0), 1);
        Assert.Equal(new Rect(5 + 40 + 4, 5, 18, 18), grid.GetCellBounds(0, 1, 1, 1));
    }

    [Fact]
    public void StartGrid_InASlotTooSmall_KeepsStarsAtTheirContentSize()
    {
        // PR review: as MAUI's grid, a grid that does not fill its slot never shrinks its stars below their content;
        // they overflow the frame instead of being split by weight.
        var wide = FixedBox(100, 18);
        var narrow = FixedBox(20, 18);
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star), new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)]);
        grid.SetHorizontalAlignment(LayoutAlignment.Start);
        grid.Add(wide, 0, 0);
        grid.Add(narrow, 0, 1);

        grid.Measure(300, double.PositiveInfinity);
        grid.Arrange(new Rect(0, 0, 80, 18));

        Assert.Equal(80, grid.Frame.Width, 1);
        Assert.Equal(100, grid.GetColumnWidth(0), 1);
        Assert.Equal(20, grid.GetColumnWidth(1), 1);
    }

    [Fact]
    public void StarSpan_MeasuresWhatTheCellNeedsBeyondTheSpacing()
    {
        // 30 and 50 wide cells in two star columns; a 90 wide cell spans both and the 6 spacing between them.
        var grid = new SkUiCoreGrid()
            .SetColumnSpacing(6)
            .SetColumnDefinitions([new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star), new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)])
            .SetRowDefinitions([new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto), new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto)]);
        grid.Add(FixedBox(30, 10), 0, 0);
        grid.Add(FixedBox(50, 10), 0, 1);
        grid.Add(FixedBox(90, 10), 1, 0, 1, 2);
        grid.SetHorizontalAlignment(LayoutAlignment.Start);

        var desired = grid.Measure(400, double.PositiveInfinity);
        grid.Arrange(new Rect(0, 0, desired.Width, desired.Height));

        // The span needs 84 from its stars, 4 more than 30 + 50: 2 each (MAUI also counts the spacing, measuring 96).
        Assert.Equal(90, desired.Width, 1);
        Assert.Equal(32, grid.GetColumnWidth(0), 1);
        Assert.Equal(52, grid.GetColumnWidth(1), 1);
    }

    [Fact]
    public void Chips_InWrapLayout_SizeToTheirTextAndTruncateWhenTooLong()
    {
        // The issue's scenario: label (one line, tail truncation) in a * column, a remove button in an Auto column.
        using var _ = SkUiTestHelpers.UseBundledFont();
        var shortLabel = ChipLabel("Short");
        var longLabel = ChipLabel(string.Concat(Enumerable.Repeat("Very long chip text ", 10)));
        var shortChip = StarAutoGrid(LayoutAlignment.Start, shortLabel, FixedBox(18, 18));
        var longChip = StarAutoGrid(LayoutAlignment.Start, longLabel, FixedBox(18, 18));
        var wrap = new SkUiCoreWrapLayout().SetSpacing(4);
        wrap.Add(shortChip);
        wrap.Add(longChip);

        wrap.Measure(300, double.PositiveInfinity);
        wrap.Arrange(new Rect(0, 0, 300, 200));

        var shortText = shortLabel.Measure(double.PositiveInfinity, double.PositiveInfinity).Width;
        Assert.InRange(shortText, 1, 100);
        Assert.Equal(shortText + 18, shortChip.Frame.Width, 1);
        // Truncated at the last glyph that fits beside the button, so a little under the row.
        Assert.InRange(longChip.Frame.Width, 250, 300);
        Assert.InRange(longLabel.Frame.Width, 230, 282);
        Assert.Equal(longChip.Frame.Width - 18, longLabel.Frame.Width, 1);
        Assert.True(longChip.Frame.Y > shortChip.Frame.Y, "the long chip wraps to its own row");
    }

    private static SkUiCoreLabel ChipLabel(string text)
    {
        var label = new SkUiCoreLabel { Text = text, FontFamily = SkUiTestHelpers.BundledFontFamily };
        label.SetMaxLines(1).SetLineBreakMode(LineBreakMode.TailTruncation);
        return label;
    }

    private static SkUiCoreGrid StarAutoGrid(LayoutAlignment alignment, SkUiCoreNode text, SkUiCoreNode button)
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star), new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto)]);
        grid.SetHorizontalAlignment(alignment);
        grid.Add(text, 0, 0);
        grid.Add(button, 0, 1);
        return grid;
    }

    private static SkUiGrid MauiStarAutoGrid(double textWidth, double buttonWidth)
    {
        var grid = new SkUiGrid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
        AddMauiBox(grid, textWidth, 0, 0);
        AddMauiBox(grid, buttonWidth, 0, 1);
        return grid;
    }

    private static void AddMauiBox(SkUiGrid grid, double width, int row, int column, int columnSpan = 1)
    {
        var box = new SkUiBox { WidthRequest = width, HeightRequest = 18 };
        Grid.SetRow(box, row);
        Grid.SetColumn(box, column);
        Grid.SetColumnSpan(box, columnSpan);
        grid.Children.Add(box);
    }

    private static SkUiCoreBox FixedBox(double width, double height)
    {
        var box = new SkUiCoreBox();
        box.Width = width;
        box.Height = height;
        return box;
    }

    [Fact]
    public void StarColumnsMeasureEachChildOnceAtTheResolvedWidth()
    {
        var grid = new SkUiCoreGrid()
            .SetColumnDefinitions([new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star), new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)])
            .SetRowDefinitions([new SkUiCoreRowDefinition(new SkUiCoreGridLength(40)), new SkUiCoreRowDefinition(new SkUiCoreGridLength(40))]);
        var probes = Enumerable.Range(0, 4).Select(_ => new MeasureCountingNode()).ToArray();
        for (var i = 0; i < probes.Length; i++)
            grid.Add(probes[i], i / 2, i % 2);
        grid.Measure(200, double.PositiveInfinity);
        Assert.All(probes, probe =>
        {
            // Regression: star cells were first measured at width 0 (unresolved star), then again after resolution.
            Assert.Equal(1, probe.Measures);
            Assert.Equal(100, probe.LastWidthConstraint, 3);
        });
    }

    private sealed class MeasureCountingNode : SkUiCoreNode
    {
        public int Measures { get; private set; }
        public double LastWidthConstraint { get; private set; }

        protected override Size MeasureContent(double widthConstraint, double heightConstraint)
        {
            Measures++;
            LastWidthConstraint = widthConstraint;
            return new Size(10, 10);
        }
    }
}
