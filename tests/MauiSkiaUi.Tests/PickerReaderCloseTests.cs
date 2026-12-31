using MauiSkiaUi.Core;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// How a screen reader's user closes a picker's popup: an OK button, while VoiceOver or TalkBack runs, in popups that stay open after a choice
/// that applied at once, and the reader's escape (VoiceOver's scrub, TalkBack's dismiss) in all of them.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public sealed class PickerReaderCloseTests : IDisposable
{
    private const string Ok = "OK";
    private static readonly DateTime Day = new(2026, 11, 10, 14, 30, 0);

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly RecordingPopupPresenter _presenter = new();
    private readonly ISkUiPopupPresenter? _previous = SkUiPopups.Presenter;
    private readonly IDisposable _culture = DateTimeWheelsTests.UseCulture("en-US");

    public PickerReaderCloseTests() => SkUiPopups.Presenter = _presenter;

    public void Dispose()
    {
        SkUiPopups.Presenter = _previous;
        _culture.Dispose();
        _ui.Dispose();
    }

    /// <summary>Runs <paramref name="test"/> with a reader or without; the override is per thread, so it is set and reset here.</summary>
    private static void WithReader(bool reader, Action test)
    {
        SkUiScreenReader.Override = reader;
        try
        {
            test();
        }
        finally
        {
            SkUiScreenReader.Override = null;
        }
    }

    private SkUiView Open(SkUiPickerBase picker)
    {
        var stack = new SkUiVerticalStackLayout { Padding = new Thickness(10, 20) };
        stack.Children.Add(picker);
        return Open(stack, () => picker.IsOpen = true);
    }

    private SkUiView Open(SkUiCorePickerBase picker) => Open(new SkUiCoreHost().SetContent(picker), () => picker.SetIsOpen(true));

    private SkUiView Open(SkUiView root, Action open)
    {
        SkUiTestHelpers.Arrange(root, 360, 700);
        open();
        var content = Assert.IsType<SkUiView>(_presenter.Current!.Content, exactMatch: false);
        SkUiTestHelpers.Arrange(content, (int)_presenter.Current.Bounds.Width, (int)_presenter.Current.Bounds.Height);
        return content;
    }

    private static void Tap(SkUiView view) => Assert.NotNull(SkUiDiagnostics.SimulateTap(view));

    private static IEnumerable<ISkUiView> Descendants(ISkUiView view)
    {
        yield return view;
        if (view is SkUiView node)
            foreach (var child in node.SkiaChildren)
                foreach (var descendant in Descendants(child))
                    yield return descendant;
    }

    private static SkUiButton[] Buttons(SkUiView content) => [.. Descendants(content).OfType<SkUiButton>()];

    private static T WithItems<T>(T picker) where T : SkUiPicker
    {
        foreach (var item in new[] { "Baboon", "Blue Monkey", "Capuchin Monkey" })
            picker.Items.Add(item);
        return picker;
    }

    private static SkUiMultiColumnPicker Columns(int selected)
    {
        var picker = new SkUiMultiColumnPicker();
        picker.Columns.Add(new SkUiPickerColumn { ItemsSource = new[] { "09", "10", "11" }, SelectedIndex = selected });
        picker.Columns.Add(new SkUiPickerColumn { ItemsSource = new[] { "00", "30" }, SelectedIndex = selected });
        return picker;
    }

    private static SkUiPickerBase Picker(string kind) => kind switch
    {
        "date wheels" => new SkUiDatePicker { Date = Day },
        "time wheels" => new SkUiTimePicker { Time = Day.TimeOfDay },
        "columns" => Columns(1),
        "calendar and time" => new SkUiDateTimePicker { PopupStyle = SkUiDatePickerPopupStyle.Calendar, Date = Day },
        "several choices" => WithItems(new SkUiPicker { SelectionMode = SkUiSelectionMode.Multiple }),
        "own content" => new TestDurationPicker(),
        "several choices, closing" => WithItems(new SkUiPicker { SelectionMode = SkUiSelectionMode.Multiple, IsPopupClosedOnSelection = true }),
        "list" => WithItems(new SkUiPicker()),
        "calendar" => new SkUiDatePicker { PopupStyle = SkUiDatePickerPopupStyle.Calendar, Date = Day },
        "range" => new SkUiDateRangePicker(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    [Theory]
    [InlineData("date wheels", true)]
    [InlineData("time wheels", true)]
    [InlineData("columns", true)]
    [InlineData("calendar and time", true)]
    [InlineData("several choices", true)]
    [InlineData("own content", true)]
    [InlineData("several choices, closing", false)]
    [InlineData("list", false)]
    [InlineData("calendar", false)]
    [InlineData("range", false)]
    public void APopupThatStaysOpenHasAnOkButtonForAReader(string kind, bool staysOpen)
    {
        var own = 0; // buttons of the content itself
        var height = 0d;
        WithReader(false, () =>
        {
            var content = Open(Picker(kind));
            own = Buttons(content).Length;
            Assert.DoesNotContain(Buttons(content), static button => button.Text == Ok);
            height = _presenter.Current!.Bounds.Height;
            _presenter.Dismiss();
        });
        WithReader(true, () =>
        {
            var content = Open(Picker(kind));
            var added = Buttons(content).Length - own;
            Assert.Equal(staysOpen ? 1 : 0, added); // no Cancel: there is nothing to discard
            if (!staysOpen)
                return;
            Assert.True(_presenter.Current!.Bounds.Height > height); // room of its own, not the wheels'
            var ok = Assert.Single(Buttons(content), static button => button.Text == Ok);
            var closes = _presenter.Closes;
            Tap(ok);
            Assert.Equal(closes + 1, _presenter.Closes);
        });
    }

    [Fact]
    public void OkKeepsTheChoice() => WithReader(true, () =>
    {
        var picker = Columns(1);
        var content = Open(picker);
        Assert.True(Assert.IsType<SkUiColumnsPopupRequest>(_presenter.Current).SetSelectedIndex(0, 2));
        Tap(Buttons(content).Single());
        Assert.Equal([2, 1], picker.Columns.Select(static column => column.SelectedIndex));
        Assert.False(picker.IsOpen);
    });

    /// <summary>A value finer than the wheels (seconds, a day under months, minutes between the steps) is not rounded to them by closing the popup.</summary>
    [Theory]
    [InlineData("months", false)]
    [InlineData("quarters", false)]
    [InlineData("calendar and time", false)]
    [InlineData("date and time wheels", false)]
    [InlineData("date and time wheels", true)]
    public void OkLeavesAValueTheUserDidNotTouch(string kind, bool core) => WithReader(true, () =>
    {
        var moment = new DateTime(2026, 11, 15, 14, 37, 25);
        SkUiView content;
        Func<object?> value;
        object before = moment;
        if (core)
        {
            var picker = new SkUiCoreDateTimePicker().SetDate(moment);
            value = () => picker.Date;
            content = Open(picker);
        }
        else if (kind == "quarters")
        {
            var picker = new SkUiTimePicker { MinuteInterval = 15, Time = moment.TimeOfDay };
            value = () => picker.Time;
            before = moment.TimeOfDay;
            content = Open(picker);
        }
        else if (kind == "months")
        {
            var picker = new SkUiDatePicker { WheelFormat = "MMMM yyyy", Date = moment.Date };
            value = () => picker.Date;
            before = moment.Date;
            content = Open(picker);
        }
        else
        {
            var picker = new SkUiDateTimePicker { Date = moment };
            if (kind == "calendar and time")
                picker.PopupStyle = SkUiDatePickerPopupStyle.Calendar;
            value = () => picker.Date;
            content = Open(picker);
        }
        Assert.Equal(before, value());
        var closes = _presenter.Closes;
        Tap(Buttons(content).Single(static button => button.Text == Ok));
        Assert.Equal(closes + 1, _presenter.Closes);
        Assert.Equal(before, value());
    });

    /// <summary>The reader read the items in the middle of the wheels, so OK chooses them; a dismissal chooses nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OkChoosesWhatWheelsWithNothingChosenShow(bool ok) => WithReader(true, () =>
    {
        var columns = Columns(-1);
        var date = new SkUiDatePicker { MinimumDate = Day.Date, MaximumDate = Day.Date.AddYears(1) };
        var moment = new SkUiDateTimePicker { PopupStyle = SkUiDatePickerPopupStyle.Calendar, MinimumDate = Day.Date, MaximumDate = Day.Date.AddYears(1) };
        foreach (var picker in new SkUiPickerBase[] { columns, date, moment })
        {
            if (picker is SkUiDatePicker shown)
                shown.Date = null;
            if (picker is SkUiDateTimePicker shownMoment)
                shownMoment.Date = null;
            var content = Open(picker);
            if (ok)
                Tap(Buttons(content).Single(static button => button.Text == Ok));
            else
                Assert.True(new SkUiSemanticsOwner(content).Escape(null));
            Assert.False(picker.IsOpen);
        }
        Assert.All(columns.Columns, column => Assert.Equal(ok ? 0 : -1, column.SelectedIndex));
        Assert.Equal(ok, date.Date is not null);
        Assert.Equal(ok, moment.Date is not null);
    });

    /// <summary>Popups with buttons of their own keep them: OK and Cancel, or a bottom pane's close button.</summary>
    [Fact]
    public void PopupsWithAWayToCloseGetNoOther() => WithReader(true, () =>
    {
        var waiting = Open(new SkUiDatePicker { Date = Day, UpdateMode = SkUiPickerUpdateMode.WhenFinished });
        Assert.Equal(2, Buttons(waiting).Length);
        _presenter.Dismiss();
        var pane = Open(new SkUiDatePicker { Date = Day, PopupPlacement = SkUiPopupPlacement.BottomPane });
        Assert.Empty(Buttons(pane));
        Assert.Single(Descendants(pane).OfType<SkUiPopupCloseButton>());
    });

    [Fact]
    public void TheButtonHasThePickersText() => WithReader(true, () =>
        Assert.Equal("Fertig", Assert.Single(Buttons(Open(new SkUiDatePicker { Date = Day, AcceptText = "Fertig" }))).Text));

    [Fact]
    public void ACorePickersPopupHasTheButtonToo() => WithReader(true, () =>
    {
        var picker = new SkUiCoreDatePicker().SetDate(Day);
        var ok = Assert.Single(Buttons(Open(picker)));
        Assert.Equal(Ok, ok.Text);
        Tap(ok);
        Assert.False(picker.IsOpen);
        Assert.Equal(Day.Date, picker.Date?.Date);
    });

    /// <summary>The escape closes any popup, from an element in it or from the surface, without a choice; once it closes there is nothing to dismiss.</summary>
    [Theory]
    [InlineData("list")]
    [InlineData("date wheels")]
    [InlineData("calendar")]
    [InlineData("calendar and time")]
    [InlineData("range")]
    [InlineData("several choices")]
    [InlineData("own content")]
    public void TheReadersEscapeClosesThePopup(string kind) => WithReader(true, () =>
    {
        foreach (var fromElement in new[] { true, false })
        {
            var picker = Picker(kind);
            var content = Open(picker);
            var owner = new SkUiSemanticsOwner(content);
            Assert.True(owner.CanDismissPopup);
            int? id = fromElement ? owner.Tree.Flatten().First().Id : null;
            Assert.True(owner.Escape(id));
            Assert.False(picker.IsOpen);
            Assert.False(_presenter.Current!.HasResult);
            Assert.False(owner.CanDismissPopup);
            Assert.False(owner.Escape(null));
        }
    });

    [Fact]
    public void ASurfaceThatIsNoPopupHasNothingToDismiss()
    {
        var root = new SkUiContentView { Content = new SkUiButton { Text = "Page" } };
        SkUiTestHelpers.Arrange(root, 200, 100);
        var owner = new SkUiSemanticsOwner(root);
        Assert.False(owner.CanDismissPopup);
        Assert.False(owner.Escape(null));
    }
}
