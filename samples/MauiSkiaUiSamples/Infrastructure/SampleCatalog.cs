using MauiSkiaUiSamples.Samples.Controls;
using MauiSkiaUiSamples.Samples.Controls.Calendar;
using MauiSkiaUiSamples.Samples.Controls.Contacts;
using MauiSkiaUiSamples.Samples.Controls.Dashboard;
using MauiSkiaUiSamples.Samples.Controls.Inventory;
using MauiSkiaUiSamples.Samples.Controls.Pickers;
using MauiSkiaUiSamples.Samples.Controls.TimeClock;
using MauiSkiaUiSamples.Samples.Core;
using MauiSkiaUiSamples.Samples.Customisation;
using MauiSkiaUiSamples.Samples.GettingStarted;

namespace MauiSkiaUiSamples;

/// <summary>Every example, in display order within its section. Add new examples here (explicit: no reflection).</summary>
public static class SampleCatalog
{
    public static IReadOnlyList<SampleEntry> All { get; } =
    [
        SampleEntry.For<AppFontsSample>(),
        SampleEntry.For<TextThatFitsSample>(),
        SampleEntry.For<TextWithLinksSample>(),
        SampleEntry.For<MarkdownDocumentSample>(),
        SampleEntry.For<CachedAvatarsSample>(),
        SampleEntry.For<VectorIconsSample>(),
        SampleEntry.For<ShapesAndBordersSample>(),
        SampleEntry.For<CardsWithShadowsSample>(),
        SampleEntry.For<ContentViewsSample>(),
        SampleEntry.For<OrderListSample>(),
        SampleEntry.For<LeaderboardLoadingSample>(),
        SampleEntry.For<StagedLoadingSample>(),
        SampleEntry.For<ContactsSample>(),
        SampleEntry.For<InventorySample>(),
        SampleEntry.For<SalesDashboardSample>(),
        SampleEntry.For<TripScrollEffectsSample>(),
        SampleEntry.For<TimeClockSample>(),
        SampleEntry.For<ShiftsAndLeaveSample>(),
        SampleEntry.For<PlanPickerSample>(),
        SampleEntry.For<SignInFormSample>(),
        SampleEntry.For<PickerPopupsSample>(),
        SampleEntry.For<CurrencyConverterSample>(),
        SampleEntry.For<PizzaOrderSample>(),
        SampleEntry.For<AlarmClockSample>(),
        SampleEntry.For<DateOfBirthSample>(),
        SampleEntry.For<BookingSample>(),
        SampleEntry.For<TeamCalendarSample>(),
        SampleEntry.For<CustomPickersSample>(),
        SampleEntry.For<CrossCheckBoxSample>(),
        SampleEntry.For<BrandLookSample>(),
        SampleEntry.For<FieldStylesSample>(),
        SampleEntry.For<FieldLabelsSample>(),
        SampleEntry.For<PresenceAvatarsSample>(),
        SampleEntry.For<TranslatedPickerTextsSample>(),
        SampleEntry.For<CorePickersSample>(),
        SampleEntry.For<CoreStylesSample>(),
    ];

    /// <summary>Sections that have examples, in <see cref="SampleSection"/> order.</summary>
    public static IEnumerable<SampleSection> Sections =>
        Enum.GetValues<SampleSection>().Where(section => All.Any(entry => entry.Info.Section == section));
}
