using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// A date or time finer than the popup's wheels (seconds, a day under a month wheel, minutes between the steps) stays as it is when the popup ends
/// on the rows it opened with; what the user or a presenter chose instead is applied, on the wheels' grid.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class PickerFinerValueTests : IDisposable
{
    private static readonly DateTime Moment = new(2026, 11, 15, 14, 37, 25);

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly RecordingPopupPresenter _presenter = new();
    private readonly ISkUiPopupPresenter? _previous = SkUiPopups.Presenter;
    private readonly IDisposable _culture = DateTimeWheelsTests.UseCulture("en-US");

    public PickerFinerValueTests() => SkUiPopups.Presenter = _presenter;

    public void Dispose()
    {
        SkUiPopups.Presenter = _previous;
        _culture.Dispose();
        _ui.Dispose();
    }

    private SkUiPopupRequest Open(SkUiPickerBase picker)
    {
        var stack = new SkUiVerticalStackLayout();
        stack.Children.Add(picker);
        SkUiTestHelpers.Arrange(stack, 360, 700);
        picker.IsOpen = true;
        return Opened();
    }

    private SkUiPopupRequest Opened()
    {
        var request = _presenter.Current!;
        SkUiTestHelpers.Arrange((SkUiView)request.Content!, (int)request.Bounds.Width, (int)request.Bounds.Height);
        return request;
    }

    private static void Enter(SkUiPopupRequest request) =>
        ((ISkUiKeyHandler)request.Content!).OnKeyDown(new SkUiKeyEvent(SkUiKey.Enter, SkUiKeyModifiers.None, false));

    /// <summary>Enter, and what OK and the bottom pane's Done do (<see cref="SkUiPopupRequest.Accept"/>).</summary>
    [Theory]
    [InlineData(SkUiPickerUpdateMode.Immediately, true)]
    [InlineData(SkUiPickerUpdateMode.Immediately, false)]
    [InlineData(SkUiPickerUpdateMode.WhenFinished, true)]
    [InlineData(SkUiPickerUpdateMode.WhenFinished, false)]
    public void AnUntouchedValueStays(SkUiPickerUpdateMode mode, bool enter)
    {
        var months = new SkUiDatePicker { WheelFormat = "MMMM yyyy", Date = Moment.Date, PopupStyle = SkUiDatePickerPopupStyle.Wheels };
        var quarters = new SkUiTimePicker { MinuteInterval = 15, Time = Moment.TimeOfDay };
        var wheels = new SkUiDateTimePicker { Date = Moment, PopupStyle = SkUiDatePickerPopupStyle.Wheels };
        var calendar = new SkUiDateTimePicker { Date = Moment, PopupStyle = SkUiDatePickerPopupStyle.Calendar };
        foreach (var picker in new SkUiPickerBase[] { months, quarters, wheels, calendar })
        {
            picker.UpdateMode = mode;
            var request = Open(picker);
            if (enter)
                Enter(request);
            else
                Assert.True(request.Accept());
            _ui.RunPending();
            Assert.False(picker.IsOpen);
        }
        Assert.Equal(Moment.Date, months.Date);
        Assert.Equal(Moment.TimeOfDay, quarters.Time);
        Assert.Equal(Moment, wheels.Date);
        Assert.Equal(Moment, calendar.Date);
    }

    [Fact]
    public void AnUntouchedValueStaysOnTheCoreLayer()
    {
        var date = new SkUiCoreDateTimePicker().SetDate(Moment);
        var time = new SkUiCoreTimePicker().SetTime(Moment.TimeOfDay);
        foreach (var picker in new SkUiCorePickerBase[] { date, time })
        {
            SkUiTestHelpers.Arrange(new SkUiCoreHost().SetContent(picker), 360, 700);
            picker.SetIsOpen(true);
            Assert.True(Opened().Accept());
            _ui.RunPending();
        }
        Assert.Equal(Moment, date.Date);
        Assert.Equal(Moment.TimeOfDay, time.Time);
    }

    /// <summary>A wheel the user turned chooses on the grid, as before.</summary>
    [Theory]
    [InlineData(SkUiPickerUpdateMode.Immediately)]
    [InlineData(SkUiPickerUpdateMode.WhenFinished)]
    public void ATurnedWheelChoosesOnTheGrid(SkUiPickerUpdateMode mode)
    {
        var picker = new SkUiTimePicker { WheelFormat = "HH:mm", Time = Moment.TimeOfDay, UpdateMode = mode };
        var request = Open(picker);
        DatePickerTests.Turn((SkUiColumnsPopup)request.Content!, 0, 15);
        Assert.True(request.Accept());
        Assert.Equal(new TimeSpan(15, 37, 0), picker.Time);
    }

    /// <summary>A presenter that names a moment means it, also when the wheels show it on the rows of the current value.</summary>
    [Theory]
    [InlineData(SkUiPickerUpdateMode.Immediately, true)]
    [InlineData(SkUiPickerUpdateMode.Immediately, false)]
    [InlineData(SkUiPickerUpdateMode.WhenFinished, true)]
    [InlineData(SkUiPickerUpdateMode.WhenFinished, false)]
    public void ANamedMomentIsApplied(SkUiPickerUpdateMode mode, bool complete)
    {
        var time = new SkUiTimePicker { MinuteInterval = 15, Time = Moment.TimeOfDay, UpdateMode = mode };
        var timeRequest = (SkUiTimePopupRequest)Open(time);
        var half = new TimeSpan(14, 30, 0);
        Assert.True(complete ? timeRequest.CompleteTime(half) : timeRequest.SetTime(half) && timeRequest.Accept());
        Assert.Equal(half, time.Time);

        var date = new SkUiDateTimePicker { Date = Moment, UpdateMode = mode };
        var dateRequest = (SkUiDatePopupRequest)Open(date);
        var minute = new DateTime(2026, 11, 15, 14, 37, 0);
        Assert.True(complete ? dateRequest.CompleteDate(minute) : dateRequest.SetDate(minute) && dateRequest.Accept());
        Assert.Equal(minute, date.Date);
    }

    /// <summary>A presenter's own dialog that ends with the moment it was given keeps it whole.</summary>
    [Fact]
    public void ThePickersOwnMomentNamedAgainStays()
    {
        var picker = new SkUiDateTimePicker { Date = Moment };
        var request = (SkUiDatePopupRequest)Open(picker);
        Assert.True(request.CompleteDate(request.Date));
        Assert.Equal(Moment, picker.Date);
    }

    /// <summary>What the app set while the popup was open is the untouched value then, also after a presenter named a moment.</summary>
    [Theory]
    [InlineData(SkUiPickerUpdateMode.Immediately)]
    [InlineData(SkUiPickerUpdateMode.WhenFinished)]
    public void AValueTheAppSetsWhileOpenStays(SkUiPickerUpdateMode mode)
    {
        var picker = new SkUiTimePicker { MinuteInterval = 15, Time = Moment.TimeOfDay, UpdateMode = mode };
        var request = (SkUiTimePopupRequest)Open(picker);
        Assert.True(request.SetTime(new TimeSpan(14, 30, 0)));
        picker.Time = new TimeSpan(14, 40, 5);
        Assert.True(request.Accept());
        Assert.Equal(new TimeSpan(14, 40, 5), picker.Time);
    }

    [Fact]
    public void ClearStillClears()
    {
        var picker = new SkUiDateTimePicker { Date = Moment };
        Assert.True(Open(picker).Clear());
        Assert.Null(picker.Date);
    }

    /// <summary>Rows chosen again are a choice, so a value between the steps can be moved to the step before it: the same in every popup.</summary>
    [Theory]
    [InlineData(SkUiDatePickerPopupStyle.Wheels, SkUiPickerUpdateMode.Immediately)]
    [InlineData(SkUiDatePickerPopupStyle.Wheels, SkUiPickerUpdateMode.WhenFinished)]
    [InlineData(SkUiDatePickerPopupStyle.Calendar, SkUiPickerUpdateMode.Immediately)]
    [InlineData(SkUiDatePickerPopupStyle.Calendar, SkUiPickerUpdateMode.WhenFinished)]
    public void AWheelTurnedAwayAndBackChooses(SkUiDatePickerPopupStyle style, SkUiPickerUpdateMode mode)
    {
        var picker = new SkUiDateTimePicker { MinuteInterval = 15, Date = Moment, PopupStyle = style, UpdateMode = mode };
        var request = Open(picker);
        TurnMinutes(request, 3);
        TurnMinutes(request, 2);
        Assert.True(request.Accept());
        Assert.Equal(new DateTime(2026, 11, 15, 14, 30, 0), picker.Date);
    }

    /// <summary>So is the first day chosen again: with the time the wheels show.</summary>
    [Theory]
    [InlineData(SkUiDatePickerPopupStyle.Wheels, SkUiPickerUpdateMode.Immediately)]
    [InlineData(SkUiDatePickerPopupStyle.Wheels, SkUiPickerUpdateMode.WhenFinished)]
    [InlineData(SkUiDatePickerPopupStyle.Calendar, SkUiPickerUpdateMode.Immediately)]
    [InlineData(SkUiDatePickerPopupStyle.Calendar, SkUiPickerUpdateMode.WhenFinished)]
    public void ADayChosenAwayAndBackChooses(SkUiDatePickerPopupStyle style, SkUiPickerUpdateMode mode)
    {
        var picker = new SkUiDateTimePicker { MinuteInterval = 15, Date = Moment, PopupStyle = style, UpdateMode = mode };
        var request = (SkUiDatePopupRequest)Open(picker);
        if (request.Content is SkUiDateTimeCalendarPopup)
        {
            var calendar = Descendants((SkUiView)request.Content).OfType<SkUiCalendar>().Single();
            calendar.SelectedDate = Moment.Date.AddDays(1);
            calendar.SelectedDate = Moment.Date;
        }
        else
        {
            const int DayColumn = 1; // en-US: month, day, year
            var day = request.SelectedIndices[DayColumn];
            Assert.True(request.SetSelectedIndex(DayColumn, day + 1));
            Assert.True(request.SetSelectedIndex(DayColumn, day));
        }
        Assert.True(request.Accept());
        Assert.Equal(new DateTime(2026, 11, 15, 14, 30, 0), picker.Date);
    }

    /// <summary>Items chosen after a moment was named replace it.</summary>
    [Fact]
    public void ItemsChosenAfterANamedMomentReplaceIt()
    {
        var picker = new SkUiTimePicker { Time = Moment.TimeOfDay, UpdateMode = SkUiPickerUpdateMode.WhenFinished };
        var request = (SkUiTimePopupRequest)Open(picker);
        Assert.True(request.SetTime(new TimeSpan(15, 37, 0)));
        Assert.True(request.SetTime(Moment.TimeOfDay)); // the picker's own again: whole
        Assert.True(request.Accept());
        Assert.Equal(Moment.TimeOfDay, picker.Time);

        _ui.RunPending();
        picker.IsOpen = true;
        request = (SkUiTimePopupRequest)Opened();
        Assert.True(request.SetTime(Moment.TimeOfDay));
        var rows = request.SelectedIndices.ToArray();
        Assert.True(request.SetSelectedIndex(0, rows[0] + 1));
        Assert.True(request.SetSelectedIndex(0, rows[0]));
        Assert.True(request.Accept());
        Assert.Equal(new TimeSpan(14, 37, 0), picker.Time);
    }

    /// <summary>The app's handler puts another moment in place of the chosen one: the popup shows it, and closing keeps it.</summary>
    [Theory]
    [InlineData(SkUiDatePickerPopupStyle.Wheels)]
    [InlineData(SkUiDatePickerPopupStyle.Calendar)]
    public void AValueTheAppSetsInItsHandlerStays(SkUiDatePickerPopupStyle style)
    {
        var dispatcher = new MarkdownTests.QueueDispatcher();
        using var _ = SkUiTestHelpers.UseTestDispatcher(dispatcher);
        var own = new DateTime(2026, 11, 20, 9, 0, 0);
        var picker = new SkUiDateTimePicker { Date = Moment, PopupStyle = style, UpdateMode = SkUiPickerUpdateMode.Immediately };
        picker.DateSelected += (_, _) => picker.Date = own;
        var request = (SkUiDatePopupRequest)Open(picker);
        TurnMinutes(request, 38);
        Assert.Equal(own, picker.Date);
        Assert.Equal(own, request.CurrentDate);
        _ui.RunPending();
        dispatcher.RunAll();
        if (request.Content is SkUiDateTimeCalendarPopup calendar)
            Assert.Equal(own, calendar.Draft);
        Assert.True(request.Accept());
        Assert.Equal(own, picker.Date);
    }

    /// <summary>Turns the minute wheel (the last but AM/PM) to its item <paramref name="index"/>.</summary>
    private static void TurnMinutes(SkUiPopupRequest request, int index)
    {
        var calendar = request.Content as SkUiDateTimeCalendarPopup;
        var minutes = (calendar?.TimeTexts.Length ?? ((SkUiColumnsPopupRequest)request).Columns.Count) - 2;
        var wheels = calendar?.TimeWheels ?? Descendants((SkUiView)request.Content!).OfType<SkUiWheelsView>().Single();
        _ = wheels.Wheel(minutes).ScrollToIndex(index, animated: false);
    }

    private static IEnumerable<ISkUiView> Descendants(ISkUiView view) =>
        view is SkUiView node ? node.SkiaChildren.SelectMany(Descendants).Prepend(view) : [view];
}
