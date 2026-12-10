using MauiSkiaUi;
using MauiSkiaUi.Core;

namespace MauiSkiaUiDemo;

/// <summary>
/// <see cref="SkUiCoreSheet"/> (1.20 S3): the time-clock screen of the <see cref="SkUiSheet"/> page on Core nodes. A confirm dialog and a
/// list of break types (fitted to its content) open with the static <see cref="SkUiCoreSheet.ShowAsync{TResult}(SkUiCoreNode, SkUiCoreNode, Action{SkUiCoreSheet}?, CancellationToken)"/>;
/// the shift form is a sheet the page built once and shows again each time, whose "Add a break…" opens the break sheet over it. Editors
/// for the form's edge, presentation, detent and options; the feedback line reports what each sheet returned.
/// </summary>
public sealed class CoreSheetDemoPage : ComponentDemoPage
{
    private const string Lunch = "Lunch";
    private const string Coffee = "Coffee";
    private const string Personal = "Personal";
    private const string CaptionDialog = "Always a dialog";
    private const string CaptionBreaks = "Always a bottom sheet, fitted to the list";
    private const string CaptionForm = "The shift form: the settings apply to this sheet";

    public CoreSheetDemoPage()
        : base(nameof(SkUiCoreSheet), CreateSample(out var page, out var form, out var takeBreak), native: null, widthRange: (260, 480, 360),
            heightRange: (420, 760, 600), height: PreviewHeight.Fill)
    {
        Form = form;
        form.DetentChanged += (_, args) => Feedback($"Form detent {args.CurrentIndex} (was {args.PreviousIndex})");
        page.Confirm.Clicked += async (_, _) =>
        {
            var cancel = new SkUiCoreButton();
            cancel.SetText("Cancel");
            var clockOut = new SkUiCoreButton();
            clockOut.SetText("Clock out");
            var actions = new SkUiCoreHorizontalStackLayout().SetSpacing(8);
            actions.SetHorizontalAlignment(LayoutAlignment.End);
            actions.Add(cancel);
            actions.Add(clockOut);
            var message = new SkUiCoreLabel().SetText("You worked 7 h 40 min today.");
            message.SetMargin(new Thickness(24, 0));
            var result = await SkUiCoreSheet.ShowAsync<bool>(page.Confirm, message, sheet =>
            {
                sheet.SetPresentation(SkUiSheetPresentation.Dialog).SetTitle("Clock out now?").SetActions(actions);
                cancel.Clicked += (_, _) => sheet.Close(false);
                clockOut.Clicked += (_, _) => sheet.Close(true);
            });
            Feedback(result ? "Clocked out" : "Still clocked in");
        };
        page.Breaks.Clicked += async (_, _) => await ChooseBreakAsync(page.Breaks);
        takeBreak.Clicked += async (_, _) => await ChooseBreakAsync(takeBreak); // over the form
        page.Form.Clicked += async (_, _) =>
        {
            if (form.IsOpen)
                return; // already shows
            var saved = await form.ShowAsync<string>(page.Form);
            Feedback(saved is null ? "Form dismissed" : $"Form saved: {saved}");
        };

        Choice(FormTitle(nameof(SkUiCoreSheet.Edge)), Enum.GetValues<SkUiSheetEdge>(), SkUiSheetEdge.Bottom, value => form.SetEdge(value), () => form.Edge);
        Choice(FormTitle(nameof(SkUiCoreSheet.Presentation)), Enum.GetValues<SkUiSheetPresentation>(), SkUiSheetPresentation.Sheet,
            value => form.SetPresentation(value), () => form.Presentation);
        Number(FormTitle(nameof(SkUiCoreSheet.SelectedDetentIndex)), 0, 1, 0, value => form.SetSelectedDetentIndex((int)value), () => form.SelectedDetentIndex, whole: true);
        Toggle(FormTitle(nameof(SkUiCoreSheet.IsModal)), true, value => form.SetIsModal(value), () => form.IsModal);
        Toggle(FormTitle(nameof(SkUiCoreSheet.IsDragEnabled)), true, value => form.SetIsDragEnabled(value), () => form.IsDragEnabled);
        Toggle(FormTitle(nameof(SkUiCoreSheet.HasGrabber)), true, value => form.SetHasGrabber(value), () => form.HasGrabber);
        Toggle(FormTitle(nameof(SkUiCoreSheet.DismissOnScrimTap)), true, value => form.SetDismissOnScrimTap(value), () => form.DismissOnScrimTap);
        Number(FormTitle(nameof(SkUiCoreSheet.CornerRadius)), -1, 40, -1, value => form.SetCornerRadius(value < 0 ? -1 : value), () => form.CornerRadius);
    }

    /// <summary>An editor's title, noted as setting the shift form: the other sheets always open the same way.</summary>
    private static string FormTitle(string property) => $"{property} (shift form)";

    /// <summary>
    /// The shift form the page built and shows again each time. A Core sheet is not placed in the preview: it shows over the surface,
    /// so this is the sheet the gallery's checks look for.
    /// </summary>
    internal SkUiCoreSheet Form { get; }

    private async Task ChooseBreakAsync(SkUiCoreNode anchor)
    {
        var result = await ShowBreaksAsync(anchor);
        Feedback(result is null ? "No break chosen" : $"Break: {result}");
    }

    /// <summary>A list of break types, fitted to its content, over whatever <paramref name="anchor"/> is in: a choice closes it with it.</summary>
    internal static Task<string?> ShowBreaksAsync(SkUiCoreNode anchor)
    {
        var options = new SkUiCoreVerticalStackLayout().SetPadding(new Thickness(0, 0, 0, 8));
        SkUiCoreSheet? shown = null;
        foreach (var type in new[] { Lunch, Coffee, Personal })
        {
            var row = new SkUiCoreButton();
            row.SetText(type);
            row.SetBackground(Colors.Transparent);
            row.SetTextColor(Ink);
            row.SetCornerRadius(0);
            row.Clicked += (_, _) => shown?.Close(type);
            options.Add(row);
        }
        return SkUiCoreSheet.ShowAsync<string>(anchor, options, sheet =>
        {
            shown = sheet;
            sheet.SetTitle("Take a break").SetDescription("Your manager sees the type you choose.").SetDetents(SkUiSheetDetent.FitContent);
        });
    }

    /// <summary>The controls gallery's sample: a button that opens the break list over the gallery (an open sheet covers its whole surface, so it cannot sit in a frame).</summary>
    internal static SkUiCoreHost CreateGallerySample()
    {
        var open = new SkUiCoreButton();
        open.SetText("Take a break…");
        var chosen = new SkUiCoreLabel().SetText("No break yet").SetTextColor(SkUiColors.Muted);
        open.Clicked += async (_, _) => chosen.SetText(await ShowBreaksAsync(open) is { } type ? $"Break: {type}" : "No break chosen");
        var column = new SkUiCoreVerticalStackLayout().SetSpacing(8).SetPadding(new Thickness(12));
        column.Add(open);
        column.Add(chosen);
        return new SkUiCoreHost().SetContent(column);
    }

    /// <summary>The page's buttons that open the sheets.</summary>
    internal sealed record PageButtons(SkUiCoreButton Confirm, SkUiCoreButton Breaks, SkUiCoreButton Form);

    internal static SkUiCoreHost CreateSample(out PageButtons page, out SkUiCoreSheet form, out SkUiCoreButton takeBreak)
    {
        static SkUiCoreButton Button(string text)
        {
            var button = new SkUiCoreButton();
            button.SetText(text);
            return button;
        }

        // Each button says what it opens: only the shift form follows the editors.
        static SkUiCoreVerticalStackLayout Captioned(SkUiCoreButton button, string caption)
        {
            var group = new SkUiCoreVerticalStackLayout().SetSpacing(4);
            group.Add(button);
            group.Add(new SkUiCoreLabel().SetText(caption).SetFontSize(12).SetTextColor(SkUiColors.Muted));
            return group;
        }

        page = new PageButtons(Button("Clock out…"), Button("Take a break…"), Button("Edit the shift…"));
        var column = new SkUiCoreVerticalStackLayout().SetSpacing(8).SetPadding(new Thickness(16)); // fits a phone's 340-DIP preview
        var header = new SkUiCoreHorizontalStackLayout().SetSpacing(8);
        header.Add(new SkUiCoreLabel().SetText("Thursday").SetFontSize(22).SetFontAttributes(FontAttributes.Bold));
        var clockedIn = new SkUiCoreLabel().SetText("clocked in at 8:02").SetTextColor(SkUiColors.Muted);
        clockedIn.SetVerticalAlignment(LayoutAlignment.Center);
        header.Add(clockedIn);
        column.Add(header);
        column.Add(Captioned(page.Confirm, CaptionDialog));
        column.Add(Captioned(page.Breaks, CaptionBreaks));
        column.Add(Captioned(page.Form, CaptionForm));

        // The form: built once, shown again each time (its fields keep what was typed).
        var fields = new SkUiCoreVerticalStackLayout().SetSpacing(8).SetPadding(new Thickness(16, 0));
        var start = new SkUiCoreEntry().SetPlaceholder("Start (8:00)");
        var end = new SkUiCoreEntry().SetPlaceholder("End (16:00)");
        var note = new SkUiCoreEntry().SetPlaceholder("Note for your manager");
        takeBreak = Button("Add a break…");
        takeBreak.SetHorizontalAlignment(LayoutAlignment.Start);
        fields.Add(new SkUiCoreLabel().SetText("Start"));
        fields.Add(start);
        fields.Add(new SkUiCoreLabel().SetText("End"));
        fields.Add(end);
        fields.Add(note);
        fields.Add(takeBreak);
        var scroll = new SkUiCoreScrollView();
        scroll.SetContent(fields);
        var save = Button("Save");
        save.SetHorizontalAlignment(LayoutAlignment.End);
        form = new SkUiCoreSheet().SetTitle("Edit the shift").SetContent(scroll).SetActions(save);
        form.SetAutomationId("CoreShiftForm");
        var formSheet = form;
        save.Clicked += (_, _) => formSheet.Close($"{Or(start.Text, "8:00")}–{Or(end.Text, "16:00")}");
        return new SkUiCoreHost { WidthRequest = 360, HeightRequest = 600 }.SetContent(column);

        static string Or(string? text, string fallback) => string.IsNullOrWhiteSpace(text) ? fallback : text;
    }
}
