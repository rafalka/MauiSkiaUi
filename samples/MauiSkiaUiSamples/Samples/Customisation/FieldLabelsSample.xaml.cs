namespace MauiSkiaUiSamples.Samples.Customisation;

/// <summary>
/// HOWTO: name a form's fields inside them. The page's XAML (FieldLabelsSample.xaml) shows:
/// <list type="number">
/// <item>A <c>Label</c> that rests in the empty field and moves up with focus or text, on the border of an outlined field and inside
/// a filled one.</item>
/// <item>A <c>Placeholder</c> as an example under the raised label.</item>
/// <item>A label that is always up (<c>LabelMode="Always"</c>) on a numeric entry.</item>
/// <item>A character counter (<c>ShowsCharacterCount</c>) beside an editor's helper text.</item>
/// </list>
/// </summary>
public sealed partial class FieldLabelsSample : SamplePage, ISample
{
    public static SampleInfo Info { get; } = new(
        SampleSection.Customisation,
        Title: "Labels inside the fields",
        Summary: "A form without captions above its fields: each field's label rests in the empty field and moves up when you type there. " +
                 "The message counts its characters.",
        HowTo:
        [
            "Name the field: `Label=\"Phone\"`. Keep `Placeholder` for an example; it shows once the label is up.",
            "Keep the label up: `LabelMode=\"Always\"`.",
            "Count the characters: `ShowsCharacterCount=\"True\"`, with `MaxLength` as \"12 / 120\"."
        ],
        ThingsToKnow:
        [
            "The field's style places the label: on the top border of an outline, inside the field above the value in the others.",
            "A field keeps its height as its label moves. It is a little taller than the same field without a label.",
            "Screen readers read the label as the field's name, so it needs no `SemanticProperties.Description`.",
            "The counter counts what `MaxLength` counts: an emoji is two or more."
        ]);

    public FieldLabelsSample() : base(Info) => InitializeComponent();
}
