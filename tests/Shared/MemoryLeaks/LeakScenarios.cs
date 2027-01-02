using System.Collections.ObjectModel;
using System.Windows.Input;
using MauiSkiaUi;
using MauiSkiaUi.Core;
using Microsoft.Maui.Layouts;
using SkiaSharp;

namespace MauiSkiaUi.LeakTests;

/// <summary>
/// The leak scenario catalog. Each one exercises its controls the way a screen would before it is closed (clicks,
/// re-layout, scrolling and flings, gestures, animations, native overlays, surface switches), because leaks usually
/// come from state that only exists after interaction: captured pointers, gesture timers, render-thread animations,
/// overlay registrations, command subscriptions.
/// </summary>
public static class LeakScenarios
{
    public const string Controls = "Controls";
    public const string Layouts = "Layouts";
    public const string Scrolling = "Scrolling";
    public const string Input = "Input";
    public const string Rendering = "Rendering";
    public const string Core = "Core";
    public const string Native = "Native";

    public static IReadOnlyList<LeakScenario> All { get; } =
    [
        new("ButtonsClicked", Controls, "Buttons with a long-lived command, clicked twice each, disabled and re-enabled, a cancelled press; an image button.", () => new ButtonsRun()),
        new("TogglesTapped", Controls, "Switch, check boxes (one three-state) and a radio group, each tapped several times.", () => new TogglesRun()),
        new("SlidersAndProgress", Controls, "Horizontal, vertical and Core sliders dragged and tapped; progress bars animating and indeterminate at close.", () => new SlidersRun()),
        new("RangeSlidersAndRatings", Controls, "Range sliders (drawn, vertical with a draggable range, and Core) dragged, tapped and pushed by their minimum range; ratings (drawn with a custom shape, and Core) tapped and dragged; a range drag in progress at close.", () => new RangeSlidersRun()),
        new("LabelsReshaped", Controls, "Wrapped, truncated, RTL, Arabic, emoji and Simple / Shaped labels; text and width changed repeatedly; formatted text (drawn and Core) with tappable spans bound to a long-lived command, tapped, restyled and replaced; HTML text with links (both layers), tapped and changed.", () => new LabelsRun()),
        new("TextFitGroupShared", Controls, "Labels, a button and a Core label that shrink to fit, sharing a long-lived SkUiTextFitGroup (as an app-wide resource): texts lengthened and shortened so the group rescales, a member hidden, one leaving the group and joining again, the button's text changed.", () => new TextFitGroupRun()),
        new("MarkdownRebuilt", Controls, "Markdown views (drawn and Core) with tappable links, images and code buttons bound to a long-lived command, a link tapped, the text streamed and the style changed; they listen to the app-wide color scheme.", () => new MarkdownRun()),
        new("ChartsUpdated", Controls, "Charts (drawn and Core) and sparklines on long-lived collections and a long-lived style, listening to the app-wide color scheme: points tapped and dragged over, values and axes changed, series removed, new values on their way at close.", () => new ChartsRun()),
        new("ShapesRestyled", Controls, "Every shape (drawn and Core) and borders shaped by them, painted with long-lived shared brushes, dash arrays and a stroke shape; brushes, gradient stops, points, path data and stroke shapes changed; a border tapped.", () => new ShapesRun()),
        new("EffectsRestyled", Controls, "Gradient backgrounds, shadows (outline and content shadows, on both layers) and clips from long-lived shared brushes, geometries and Core shadows; brushes, gradient stops, shadows and clips changed while shown; shadowed cards scrolled and animated.", () => new EffectsRun()),
        new("ContentTemplated", Controls, "Buttons with images (a long-lived shared icon, edited while shown; stream images; content layouts changed) on both layers; radio buttons with text and view content, bordered, and with a long-lived shared ControlTemplate whose presenters show the content; tapped, content swapped, the template removed and applied again; Core radio buttons in their own rows grouped by `SkUiCoreRadioButtons.Group` with a long-lived callback, tapped.", () => new ContentRun()),
        new("ImagesReloaded", Controls, "Images decoded from streams, sources swapped, reloaded, aspect changed; cached sources shared by several views (both layers), transformations, placeholders and load events, an animated GIF playing at close, a slider thumb image; a long-lived icon source shared by images that are never disposed, edited while shown.", () => new ImagesRun()),
        new("VectorIconsSwitched", Controls, "SVG icons on both layers: a long-lived SkUiVectorImageSource shared by images, an image button, a button and a slider thumb, recolored and resized while shown; views growing and shrinking so the icons are drawn again; Core images switching colors and text sources; a file the reader rejects.", () => new VectorIconsRun()),
        new("AvatarsShown", Controls, "SkUiAvatarView rows in a SkUiCollectionView over a long-lived collection (initials from bound names, colors by name, badges), avatars with a cached photo and the long-lived shared icon, a Core avatar: the list flung so rows recycle, a name replaced, an avatar enlarged (decoded again while the smaller image stays), photos swapped and cleared; closed mid-fling.", () => new AvatarsRun()),
        new("LayoutsRelayout", Layouts, "Grid, stacks, absolute, flex, wrap and shrink layouts (drawn and Core) and a border with many children; resized, children added / removed / reordered, hidden, definitions changed; stacks (drawn and Core) turned horizontal.", () => new LayoutsRun()),
        new("GridSplittersDragged", Layouts, "SkUiGridSplitter between star rows and between columns of a nested grid (track limits on the definitions), a 1 DIP SkUiCoreGridSplitter at the end of a Core table's header cell (line shown, touch area and grip over the cells), a SkUiDragger resizing a box through its events: dragged both ways, moved by the keyboard; closed mid-drag.", () => new GridSplittersRun()),
        new("TilesOverflowed", Layouts, "Tile layouts on both layers with a row limit and an overflow tile (from a template, a long-lived command): the overflow tapped, photos added and removed across the limit, the limit lifted and set again so children leave and rejoin the drawn tiles, the template replaced and removed; a removed child tracked.", () => new TilesRun()),
        new("BindableLayoutItems", Layouts, "MAUI BindableLayout on a wrap layout bound to a long-lived collection and on a stack with a template selector and an empty view: items added, inserted, replaced, moved and removed, the collection cleared to the empty view and refilled, the items source swapped.", () => new BindableLayoutRun()),
        new("ShimmersShown", Layouts, "Skeleton loading: a SkUiShimmer of Core bones (wave in the surface region) switched to its content and back with a long-lived shared fade, its effect changed while shown (pulse, color shift, none); a SkUiShimmer of bones (SkUi and Core bones in a bordered card) switched between bones and silhouette and to its content; a SkUiCoreShimmer switched with a fade; a SkUiShimmer and a SkUiCoreShimmer whose content is the skeleton (labels with and without text, a button with a long-lived command, a kept title, a card, an empty collection view over a long-lived collection showing placeholder rows of its template) switched between bones and silhouette, a view's skeleton value changed, loaded and loading again; SkUiShimmer rows (IsLoading bound to a long-lived source) in a SkUiCollectionView over a long-lived collection, flung so rows recycle; closed while shimmering.", () => new ShimmersRun()),
        new("StatesSwitched", Layouts, "SkUiStateContainer on a grid and a stack: loading (spinner running), error (retry button with a long-lived command) and empty states switched directly and with the fade, a change rejected while one runs; hidden state views removed; automatic state change animations (one shared long-lived animation) retargeted while running; closed while one runs.", () => new StatesRun()),
        new("ContentDeferred", Layouts, "Three tabs of SkUiContentView sections that load when shown (explicit content and templates with a long-lived command, some with a delay or a fade-in): tabs switched so some load, a waiting section removed, closed with sections still waiting and delay timers pending.", () => new DeferredRun()),
        new("ExpanderToggled", Layouts, "SkUiExpander sections (explicit, template and lazy content, a hosted Entry, a long-lived command, both directions): expanded and collapsed by header taps, animated and not, reversed mid-animation, content replaced while collapsed; closed mid-collapse.", () => new ExpanderRun()),
        new("SwipeViewsSwiped", Layouts, "SkUiSwipeView rows in a SkUiCollectionView over a long-lived collection, sharing long-lived swipe items (a long-lived command): rows swiped open and closed, items tapped (a drawn item view, a swipe item that removes its row), opened by code, closed by flinging the list, an execute-mode swipe, a row recycled while open; closed mid-swipe.", () => new SwipeRun()),
        new("AlternateSwitched", Layouts, "SkUiAlternateContentView cards (explicit content and templates with a long-lived command, shared long-lived animations): switched directly and animated, retargeted while switching, an alternate replaced while hidden; closed mid-switch.", () => new AlternateRun()),
        new("ScrollFling", Scrolling, "Vertical list with a nested carousel: drags, flings, an animated scroll; closed mid-fling.", () => new ScrollRun()),
        new("ScrollEffectsAttached", Scrolling, "A list with scroll-linked effects on both layers: a collapsing header outside it (x:Reference style), a parallax picture, a fading title, a sticky header and footer and a floating button hidden by scroll-direction reveals (one shared), Core nodes following a SkUi* list; dragged, flung both ways, a reveal shown and hidden; closed mid-fling.", () => new ScrollEffectsRun()),
        new("VirtualListScrolled", Scrolling, "SkUiVirtualScrollView bound to a long-lived collection (items of different heights, recycled template views): dragged, flung, scrolled to an index, items inserted and removed and the item template replaced while shown; closed mid-fling.", () => new VirtualListRun()),
        new("DataGridScrolled", Scrolling, "SkUiDataGrid over a long-lived collection, a column with a long-lived binding, two frozen columns, cells and a header from templates (buttons with a long-lived command), row and cell styles, headers over groups of columns, a long-lived command for cell taps and for the selection, a long-lived list of selected items and a long-lived color scheme, sorted, filtered and with columns that can be resized: a cell tapped, dragged and flung both ways so rows, cells and their views recycle, items inserted and removed, columns added, hidden and removed, the style, the groups and a template changed while shown, scrolled to a cell; rows selected by a tap and by keys, with the focus ring shown; more loaded by a long-lived command with the grid's own button and with a view from a template, and filtered empty and back, with an empty view from a template and one that is set; closed mid-fling.", () => new DataGridRun()),
        new("VirtualHorizontalListScrolled", Scrolling, "SkUiVirtualScrollView laid out horizontally over a long-lived collection, with widths from QueryItemSize and a prefetch distance in DIPs: dragged and flung sideways, scrolled to an index, items inserted and removed, switched to vertical and back while shown; closed mid-fling.", () => new VirtualHorizontalListRun()),
        new("CollectionViewUsed", Scrolling, "SkUiCollectionView bound to a long-lived collection, with long-lived selection, item-tap and refresh commands, a sticky header and an empty view: items tapped to select and deselect, flung, scrolled to an item, pulled to refresh, the selected item removed, the collection emptied and refilled; closed mid-fling.", () => new CollectionViewRun()),
        new("CollectionViewReordered", Scrolling, "SkUiCollectionView over a long-lived collection with CanReorderItems, as a list and as a grid of two columns: items held and dragged to new places (rows and cells moving aside, the lifted copy scaled and shadowed), the selected item moved, an item held near the list's end so it scrolls, a drag cancelled by a change of the collection, an item moved by a screen-reader action; closed with an item lifted.", () => new CollectionViewReorderRun()),
        new("CollectionViewGrouped", Scrolling, "SkUiCollectionView over long-lived groups (a grid of two columns, sticky collapsible group headers), with a long-lived selected-items list and load-more command: headers tapped to collapse and expand, items selected, flung, scrolled to a group, groups and items added and removed, the template replaced; closed mid-fling.", () => new CollectionViewGroupedRun()),
        new("CollectionViewSelectedTemplate", Scrolling, "SkUiCollectionView over a long-lived collection with a SelectedItemTemplate (taller rows with a button running a long-lived command), as a list (multiple, extended selection) and as a grid of two columns (single selection): items tapped and added to the selection (as a Ctrl+click does) so rows swap to the selected template and back, everything selected and cleared, flung so both kinds recycle, the selected template replaced; closed with rows selected.", () => new CollectionViewSelectedTemplateRun()),
        new("CollectionViewItemsAnimated", Scrolling, "SkUiCollectionView over a long-lived collection with AnimatesItemChanges, as a list and as a grid of two columns with sticky collapsible group headers over long-lived groups: items inserted, removed (fading out over the items), moved and replaced, several changes while rows still glide, a group collapsed and expanded, the template replaced while removed rows fade; closed while rows glide and fade.", () => new CollectionViewItemsAnimatedRun()),
        new("RefreshPulled", Scrolling, "SkUiRefreshView (inline style, automatic completion) with a long-lived command around a header and a drawn scroller: pulled through the scroller and by the header (content held down while refreshing), each refresh ended by a deferral taken in Refreshing, a short pull released before the trigger (the indicator going back), the scroller replaced while still linked and the old one detached; closed mid-pull.", () => new RefreshRun()),
        new("RefreshPulledFromOtherEdges", Scrolling, "SkUiRefreshView pulled at the bottom around a drawn scroller, and horizontal SkUiCollectionViews over a long-lived collection that pull their own left and right edges (inline style), with a long-lived command: each pulled and held, items added at the held end, refreshes ended; an edge changed while refreshing; closed mid-pull.", () => new RefreshEdgesRun()),
        new("CarouselSwiped", Scrolling, "SkUiCarouselView over a long-lived collection with a long-lived shared cover flow effect, a long-lived position command and a linked indicator view: swiped and flung forward past the middle of its looping strip (moved back by corrections), an indicator tapped, the position set by code, items added and removed, the effect switched, looping turned off and the end reached (load-more command); closed mid-fling.", () => new CarouselRun()),
        new("CarouselAutoPlay", Scrolling, "SkUiCarouselView with autoplay (a short interval) over a long-lived collection, a linked indicator view and a long-lived position command: steps on its own a few times; closed while a step animates (its timer pending).", () => new CarouselAutoPlayRun()),
        new("CoreCarouselSwiped", Scrolling, "SkUiCoreCarouselView over a long-lived collection with a long-lived shared cover flow effect, an item factory and a linked SkUiCoreIndicatorView: swiped forward past the middle of its looping strip, the indicator set (a tap), the position set, items added and removed, pages of two, the effect switched, looping turned off and the end reached; closed mid-fling.", () => new CoreCarouselRun()),
        new("TabViewSwiped", Scrolling, "SkUiTabView with four tabs (a scrolled list, a template pane, a badge, a disabled tab with a long-lived icon) over a long-lived collection and command, header views from a strip template and one tab's own: swiped and flung across the panes, headers tapped, the selection set by code, a tab added and one removed (with its header view), the strip template replaced, the strip moved to the bottom with content widths; closed mid-fling.", () => new TabViewRun()),
        new("CoreTabViewSwiped", Scrolling, "SkUiCoreTabView with four tabs (a list of buttons with a long-lived command, a factory pane, a badge, a disabled tab with a long-lived icon), header nodes from a factory and one tab's own: swiped and flung across the panes, the selection set by code, a tab added and one removed (with its header node), the factory replaced, the strip moved to the bottom with content widths; closed mid-fling.", () => new CoreTabViewRun()),
        new("BadgesShown", Controls, "Badges (SkUiBadge attached properties) on buttons with a long-lived icon and command in SkUiCollectionView rows over a long-lived collection (text bound to each item, set by a style), an image button and a Core image button with Core badges anchored to their images: the list flung so rows recycle, items replaced so badges change, a badge hidden and shown, a Core badge moved to another node, a badged button removed while shown; closed mid-fling.", () => new BadgesRun()),
        new("ChipsShown", Controls, "SkUiChipGroup and SkUiCoreChipGroup over a long-lived collection (input chips removed through a long-lived command and ChipRemoved, a filter group selecting several, a single-choice group in a scrolling row with edge padding), and chips with a long-lived icon, a badge and a long-lived command: chips tapped and removed, items added, the selection set by code, a group switched between wrapping and scrolling; closed with chips pressed.", () => new ChipsRun()),
        new("SheetOpenedAndClosed", Controls, "SkUiSheet placed on a page (a scrolled list inside, a title, an action button with a long-lived command, a one-way binding to a long-lived source) and sheets opened by SkUiSheet.ShowAsync over the surface: opened, dragged to the full detent and flung back, the inner list scrolled and handed over, a sheet placed before it opened over it and a dialog from that one's content, closed by the scrim, by Escape and with a result; a dialog shown and closed with a result; a picker opened through SkUiSheetPopupPresenter and dismissed; closed with a sheet open mid-motion.", () => new SheetRun()),
        new("SegmentedControlShown", Controls, "SkUiSegmentedControl and SkUiCoreSegmentedControl with segments (one with a long-lived icon) and a long-lived command, and over a long-lived collection (a long-lived display binding / a display function): segments tapped (the marker sliding), the selection set by code, a segment added, disabled and removed, an item added and one removed, the items replaced; closed while a marker slides.", () => new SegmentedControlRun()),
        new("AutoCompleteSuggested", Controls, "SkUiAutoComplete over a long-lived list (a long-lived display binding) and one with a long-lived slow provider, and a SkUiCoreAutoComplete: typed in so their lists open on the surface overlay, a suggestion tapped, the list narrowed to nothing, opened by Down and moved through, chosen with Enter (Core), closed by Escape; one in the sheet presentation focused, typed in its sheet and a row chosen with Enter, and the Core twin's sheet opened and closed; closed with a list open and a provider call pending.", () => new AutoCompleteRun()),
        new("PickerOpened", Controls, "SkUiPicker and SkUiCorePicker over a long-lived collection (a display binding, an item template), opened on a long-lived presenter that keeps the last request (as a popup stack does): tapped open and an item chosen in the drawn list, dismissed, closed by IsOpen = false and by hiding the picker, opened by the keyboard, the Core picker chosen; closed with a popup open.", () => new PickerRun()),
        new("DisplayBindingChips", Controls, "Chips an app control builds from view-model items through a long-lived SkUiDisplayBinding over a long-lived binding (as one in app resources), fading on press: texts read from a list, from a sequence and one item alone, chips tapped, the items replaced and read again.", () => new DisplayBindingRun()),
        new("PickerWheelsOpened", Controls, "SkUiPicker with several choices (tokens with a template) and SkUiMultiColumnPicker, and their Core twins, over long-lived collections (columns' items, a long-lived presenter that keeps the last request): tapped open, rows toggled and wheels set through the request, completed with a selection, a draft accepted (UpdateMode WhenFinished), dismissed, closed by IsOpen = false and by hiding, columns removed while open; inline SkUiPickerWheels over the same items: chosen with a key, set by the app, built again when a column comes and goes; pickers of your own (a value picker and one on SkUiPickerBase) whose popup bodies hold their picker, completed through the request the presenter keeps; closed with a popup open.", () => new PickerWheelsRun()),
        new("DateTimePickersOpened", Controls, "SkUiDatePicker, SkUiTimePicker and SkUiDateTimePicker, and the Core date and time pickers, with long-lived blackout dates and a long-lived day rule, on a long-lived presenter that keeps the last request: tapped open, wheels turned (a month without the chosen day, a time before the minimum), a date and a time set and completed through the typed requests, a draft accepted (UpdateMode WhenFinished), cleared, dismissed, the range changed while open; closed with a popup open.", () => new DateTimePickersRun()),
        new("CalendarPopupsOpened", Controls, "SkUiDatePicker with a calendar popup, SkUiDateTimePicker with a calendar over its time wheels, SkUiDateRangePicker and SkUiCoreDateRangePicker, with long-lived blackout dates and a long-lived day rule, on a long-lived presenter that keeps the last request: tapped open, the calendar laid out, a date completed, a range drafted and accepted (UpdateMode WhenFinished), a range completed, dismissed; closed with a popup open.", () => new CalendarPopupsRun()),
        new("CalendarSwiped", Controls, "SkUiCalendar and SkUiCoreCalendar with long-lived blackout dates, a long-lived day rule and a long-lived day style (with an image marker of a long-lived source): a day tapped, swiped to the next month, the title tapped (the year page zooms in), pinched, a range chosen, the next month asked for by code; closed mid-slide.", () => new CalendarRun()),
        new("GesturesMixed", Input, "Tap, double tap, long press, swipe, pan and pinch recognizers (drawn and Core); closed with a finger still down.", () => new GesturesRun()),
        new("AnimationsRunning", Rendering, "Render-thread animations (fade-in from 0, move, rotate, scale), a spinner; closed while they run; a node detached mid-animation.", () => new AnimationsRun()),
        new("ImageFadingIn", Rendering, "SkUiImage, SkUiImageButton and SkUiCoreImage with FadeAnimationEnabled (a long fade) over a long-lived loading placeholder: sources set once the page is drawn, so they fade in on the render thread; an image and a Core image removed mid-fade; closed while the others still fade.", () => new ImageFadeRun()),
        new("TreesFollowingTheTheme", Rendering, "Cards on both layers that follow the app theme (SkUiThemeColorScheme: a long-lived pair of the app's own, and the look's): drawn, the theme switched and back (on a device), a token of a long-lived scheme changed in place, a card removed, one moved under another and one given a fixed scheme.", () => new ThemedTreesRun()),
        new("ShapedBordersReshaped", Rendering, "Equal ticket-shaped borders on both layers (each with its own stroke shape) sharing one outline and content clip; some resized, reshaped and given another stroke so they compute their own, some removed while the others keep the shared clip, a stroke shape edited while shown; shadowed so the silhouette is shared too.", () => new ShapedBordersRun()),
        new("SurfaceReplaced", Rendering, "A page replaces its GPU surface with a software one and back; the discarded surfaces are disconnected.", () => new SurfaceReplacedRun()),
        new("SurfaceRemovedFromLayout", Rendering, "GPU and software surfaces (a tapped button, a drawn entry, a native overlay, a running spinner) removed from a live MAUI Grid without disconnecting their handlers, as Grid.Clear or a native list's cell does, and new ones added in their place; the second time with a drawn entry focused (the platform's text input attached).", () => new SurfaceRemovedRun()),
        new("MovedBetweenSurfaces", Rendering, "A subtree with gestures, a scroller and a native Entry moves between two surfaces and back.", () => new MoveRun()),
        new("TextFieldsEdited", Input, "Drawn entries (a password, a search bar with a long-lived command; a leading label and a trailing image button with a long-lived command), an editor, steppers (on double, a typed decimal one with texts, a typed uint Core one) and numeric entries (a typed int one with split buttons, a Core decimal one with end buttons), with their Core twins: focused (the platform's text input attached), typed in, a word long-pressed (selection handles and the edit menu), tabbed through, the editor scrolled, the steppers and numeric entries stepped, text set by code; closed with a field focused.", () => new TextFieldsRun()),
        new("AccessibleFocused", Input, "Drawn and Core controls with semantic properties, read through a semantics tree that reports changes; focused by Focus() and Tab, activated by Space / Enter and screen-reader actions, a slider stepped; a focused row removed; a button given a long-lived Tag.", () => new AccessibilityRun()),
        new("CustomActionsPerformed", Input, "Drawn and Core cards that share one long-lived list of screen reader actions with a long-lived command, and one with a list of its own: read through a semantics tree, performed, the shared list and an action's text changed, a card of each layer removed.", () => new CustomActionsRun()),
        new("CoreStatesSwitched", Core, "SkUiCoreStateContainer over a Core list: loading (a spinner running), error (a retry button with a long-lived command, built by a factory) and skeleton (a SkUiCoreShimmer) states switched directly and with the fade, a change rejected while one runs; the shown state replaced and removed, hidden states removed; automatic state change animations (one shared long-lived animation) retargeted while running; closed while one runs.", () => new CoreStatesRun()),
        new("CoreExpanderToggled", Core, "SkUiCoreExpander sections (explicit and lazy content, a button with a long-lived command in the content, a long-lived command on the expander, both directions): expanded and collapsed by header taps, animated and not, reversed mid-animation, content replaced while collapsed; closed mid-collapse.", () => new CoreExpanderRun()),
        new("CoreSheetOpenedAndClosed", Core, "SkUiCoreSheet shown by ShowAsync over its anchor's surface (a Core scrolled list of buttons with a long-lived command inside, a title, an action button with a long-lived command): opened, set to the full detent, the inner list dragged and handed over to the sheet, closed with a result; a sheet the app built shown twice; a dialog and a side sheet closed by Back and dismissed; an SkUiSheet opened over a Core sheet and closed; closed with a Core sheet open mid-motion.", () => new CoreSheetRun()),
        new("CoreVirtualStackScrolled", Core, "SkUiCoreVirtualStackLayout in an SkUiCoreScrollView over a long-lived collection (Core buttons with a long-lived command, recycled per key, items of different heights): dragged, flung, scrolled to an index, items inserted and removed and the item factory replaced while shown; a horizontal Core stack with an endless index factory flung sideways; closed mid-fling.", () => new CoreVirtualStackRun()),
        new("CoreControls", Core, "Core buttons (long-lived command), toggles, a table and a scroll view: clicked, scrolled, rows removed, columns changed.", () => new CoreRun()),
        new("NativeOverlays", Native, "Entry / Editor overlays in a drawn scroller (snapshot mode): scrolled, an Entry focused, overlay content replaced.", () => new OverlaysRun()),
        new("NativeNesting", Native, "GPU and software surfaces inside a native ScrollView: drawn list, carousel and Core scroller dragged.", () => new NestingRun())
    ];

    /// <summary>A scenario that deliberately leaks its root: the checker must report it (detector self-test).</summary>
    public static LeakScenario DeliberateLeak { get; } =
        new("DeliberateLeak", "Self-test", "Keeps its surface root in a static list; the leak check must fail.", () => new DeliberateLeakRun());

    public static LeakScenario Find(string name) =>
        All.FirstOrDefault(scenario => scenario.Name == name)
        ?? (name == DeliberateLeak.Name ? DeliberateLeak : throw new ArgumentException($"Unknown leak scenario '{name}'.", nameof(name)));

    /// <summary>Automation id of the root <see cref="DeliberateLeak"/> retains: survivor reports name it.</summary>
    public const string DeliberateLeakMarker = "DeliberateLeakRoot";

    /// <summary>Clears what <see cref="DeliberateLeak"/> retained.</summary>
    public static void ReleaseDeliberateLeak() => DeliberateLeakRun.Retained.Clear();

    private static SkUiContentView Root(ISkUiView content) => new() { Content = content, Background = Colors.White };

    private static SkUiLabel Text(string text, double size = 14) =>
        new() { Text = text, FontSize = size, TextColor = LeakColors.Ink, Padding = new Thickness(8, 4) };

    // ---- Controls ---------------------------------------------------------------------------------------------

    private sealed class ButtonsRun : LeakScenarioRun
    {
        private readonly List<SkUiButton> _buttons = [];
        private SkUiImageButton? _imageButton;
        private int _clicks;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            for (var index = 1; index <= 6; index++)
            {
                var button = new SkUiButton { Text = $"Button {index}", FontSize = 15, Command = LeakCommands.Shared, CommandParameter = index };
                button.Clicked += OnClicked;
                _buttons.Add(button);
                stack.Children.Add(button);
            }
            _imageButton = new SkUiImageButton { Source = LeakImages.Create(SKColors.Teal), Command = LeakCommands.Shared, HeightRequest = 56, WidthRequest = 120 };
            _imageButton.Clicked += OnClicked;
            stack.Children.Add(_imageButton);
            return Root(stack);
        }

        private void OnClicked(object? sender, EventArgs e) => _clicks++;

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            foreach (var button in _buttons)
            {
                await context.TapAsync(button);
                await context.TapAsync(button);
            }
            _buttons[0].IsEnabled = false;
            await context.SettleAsync();
            _buttons[0].IsEnabled = true;
            LeakCommands.Shared.RaiseCanExecuteChanged();
            await context.WaitForAsync(_imageButton!.LoadingTask);
            await context.TapAsync(_imageButton);
            // Press, then drag off the button: the press is cancelled, nothing clicks.
            await context.DragAsync(_buttons[1], 0, 120);
        }

        public override string? CheckInteraction() => _clicks >= 13 ? null : $"{_clicks} clicks, expected 13.";
    }

    private sealed class TogglesRun : LeakScenarioRun
    {
        private readonly List<SkUiToggleControl> _toggles = [];
        private int _changes;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 10, Padding = new Thickness(12) };
            _toggles.Add(new SkUiSwitch { HeightRequest = 32, WidthRequest = 56 });
            _toggles.Add(new SkUiCheckBox { HeightRequest = 32, WidthRequest = 32 });
            _toggles.Add(new SkUiCheckBox { HeightRequest = 32, WidthRequest = 32, IsThreeState = true, CheckState = SkUiCheckState.Indeterminate });
            for (var index = 0; index < 3; index++)
                _toggles.Add(new SkUiRadioButton { GroupName = "leak-radio", HeightRequest = 32, WidthRequest = 32 });
            foreach (var toggle in _toggles)
            {
                toggle.CheckedChanged += (_, _) => _changes++;
                stack.Children.Add(toggle);
            }
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            for (var round = 0; round < 3; round++)
                foreach (var toggle in _toggles)
                    await context.TapAsync(toggle);
        }

        public override string? CheckInteraction() => _changes >= 6 ? null : $"{_changes} toggle changes, expected at least 6.";
    }

    private sealed class TextFitGroupRun : LeakScenarioRun
    {
        /// <summary>Outlives every screen, as a group in app resources does: it must not keep the page's labels.</summary>
        private static readonly SkUiTextFitGroup LongLived = new();

        private readonly List<SkUiLabel> _labels = [];
        private SkUiButton? _button;
        private SkUiCoreLabel? _core;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 6, Padding = new Thickness(12) };
            foreach (var text in new[] { "Save", "Save as a copy", "Save every open document" })
            {
                var label = new SkUiLabel
                {
                    Text = text, ShrinkToFit = true, LineBreakMode = LineBreakMode.TailTruncation, WidthRequest = 120,
                    HorizontalOptions = LayoutOptions.Start, TextColor = LeakColors.Ink, FitGroup = LongLived
                };
                _labels.Add(label);
                stack.Children.Add(label);
            }
            _button = new SkUiButton { Text = "Open", ShrinkToFit = true, WidthRequest = 120, HorizontalOptions = LayoutOptions.Start, FitGroup = LongLived };
            stack.Children.Add(_button);
            _core = new SkUiCoreLabel().SetText("Core caption").SetShrinkToFit(true).SetLineBreakMode(LineBreakMode.TailTruncation).SetFitGroup(LongLived);
            _core.SetHeight(24);
            stack.Children.Add(new SkUiCoreHost { WidthRequest = 120, HorizontalOptions = LayoutOptions.Start }.SetContent(_core));
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            foreach (var text in new[] { "A much longer caption than the others", "Short", "Save every open document" })
            {
                _labels[1].Text = text;
                _core!.SetText(text + " (Core)");
                await context.SettleAsync();
            }
            _labels[2].IsVisible = false;
            await context.SettleAsync();
            _labels[2].IsVisible = true;
            _labels[0].FitGroup = null;
            await context.SettleAsync();
            _labels[0].FitGroup = LongLived;
            _button!.Text = "Open the selected documents";
            await context.SettleAsync();
        }

        public override string? CheckInteraction()
        {
            if (_labels.Any(label => label.FitGroup != LongLived) || _button?.FitGroup != LongLived || _core?.FitGroup != LongLived)
                return "A member is not in the group at the end.";
            // Width, not the scale: text measures empty on hosts without fonts (Linux CI), so nothing shrinks there.
            return _labels.Any(label => label.Width <= 0) ? "A label was not laid out." : null;
        }
    }

    private sealed class LabelsRun : LeakScenarioRun
    {
        private const string Long = "The quick brown fox jumps over the lazy dog while the drawn label wraps its text across several lines.";
        private readonly List<SkUiLabel> _labels = [];
        private readonly HashSet<double> _widths = [];
        private SkUiContentView? _root;
        private SkUiLabel? _formatted;
        private SkUiCoreLabel? _coreFormatted;
        private SkUiLabel? _html;
        private SkUiCoreLabel? _coreHtml;
        private int _coreSpanTaps;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 6, Padding = new Thickness(12) };
            _formatted = new SkUiLabel { FormattedText = Formatted("Tap the link"), HorizontalTextAlignment = TextAlignment.Center, TextColor = LeakColors.Ink };
            stack.Children.Add(_formatted);
            var link = new SkUiCoreSpan("Core link").SetTextDecorations(TextDecorations.Underline);
            link.Tapped += (_, _) => _coreSpanTaps++;
            _coreFormatted = new SkUiCoreLabel().SetSpans(new SkUiCoreSpan("Core spans: ").SetFontAttributes(FontAttributes.Bold), link)
                .SetHorizontalTextAlignment(TextAlignment.Center);
            _coreFormatted.SetHeight(24);
            stack.Children.Add(new SkUiCoreHost().SetContent(_coreFormatted));
            _html = new SkUiLabel
            {
                Text = "<a href='https://example.com'><b>Open</b> the docs</a>", TextType = TextType.Html,
                HorizontalTextAlignment = TextAlignment.Center, LinkTappedCommand = LeakCommands.Shared
            };
            stack.Children.Add(_html);
            _coreHtml = new SkUiCoreLabel().SetTextType(TextType.Html).SetText("<a href='core'>Core <i>link</i></a>").SetHorizontalTextAlignment(TextAlignment.Center);
            _coreHtml.LinkTapped += (_, _) => _coreSpanTaps++;
            _coreHtml.SetHeight(24);
            stack.Children.Add(new SkUiCoreHost().SetContent(_coreHtml));
            Add(stack, new SkUiLabel { Text = Long, LineBreakMode = LineBreakMode.WordWrap });
            Add(stack, new SkUiLabel { Text = Long, LineBreakMode = LineBreakMode.TailTruncation });
            Add(stack, new SkUiLabel { Text = "مرحبا بالعالم", FlowDirection = FlowDirection.RightToLeft });
            Add(stack, new SkUiLabel { Text = "שלום עולם, hello", HorizontalTextAlignment = TextAlignment.End });
            Add(stack, new SkUiLabel { Text = "Emoji 👍🏽 🎉 fallback", TextRendering = SkUiTextRendering.Shaped });
            Add(stack, new SkUiLabel { Text = "Simple path 0123456789", TextRendering = SkUiTextRendering.Simple });
            Add(stack, new SkUiLabel { Text = "System family, bold", FontFamily = "serif", FontAttributes = FontAttributes.Bold, FontSize = 18 });
            return _root = Root(stack);
        }

        /// <summary>One tappable span (bound to the long-lived command) between two styled ones.</summary>
        private static FormattedString Formatted(string link)
        {
            var tappable = new Span { Text = link, TextDecorations = TextDecorations.Underline, FontAttributes = FontAttributes.Bold };
            tappable.GestureRecognizers.Add(new TapGestureRecognizer { Command = LeakCommands.Shared, CommandParameter = link });
            return new FormattedString
            {
                Spans = { new Span { Text = "Spans: ", FontSize = 18 }, tappable, new Span { Text = " (formatted)", FontAttributes = FontAttributes.Italic } }
            };
        }

        private void Add(SkUiVerticalStackLayout stack, SkUiLabel label)
        {
            label.TextColor = LeakColors.Ink;
            _labels.Add(label);
            stack.Children.Add(label);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            string[] texts = ["Short", Long + " " + Long, "مرحبا 123 hello", "🎉🎉🎉", Long];
            foreach (var text in texts)
            {
                foreach (var label in _labels)
                    label.Text = text;
                await context.SettleAsync();
            }
            foreach (var width in new[] { 300.0, 200, 360, -1 })
            {
                _root!.WidthRequest = width;
                await context.SettleAsync();
                _widths.Add(Math.Round(_labels[0].Width));
            }
            await context.TapAsync(_formatted!);
            await context.TapAsync(_coreFormatted!);
            var spans = _formatted!.FormattedText!.Spans;
            spans[0].TextColor = LeakColors.Border;
            spans[2].FontSize = 22;
            spans.Add(new Span { Text = " added" });
            await context.SettleAsync();
            var replaced = _formatted.FormattedText;
            _formatted.FormattedText = Formatted("Replaced link");
            context.TrackDetached(replaced, "replaced FormattedString");
            await context.SettleAsync();
            await context.TapAsync(_formatted);
            _coreFormatted!.Spans[0].SetTextColor(LeakColors.Border);
            _coreFormatted.AddSpan(new SkUiCoreSpan(" more"));
            await context.SettleAsync();
            await context.TapAsync(_html!);
            await context.TapAsync(_coreHtml!);
            _html!.Text = "<p>Changed <u>markup</u></p><ul><li>one</li><li><a href='b'>two</a></li></ul>";
            _coreHtml!.SetText("<s>gone</s> <a href='c'>again</a>");
            await context.SettleAsync();
        }

        public override string? CheckInteraction()
        {
            if (_labels.Any(label => label.Text != Long))
                return "Not every label shows the last text.";
            // Width, not height: text measures empty on hosts without fonts (Linux CI), labels still stretch.
            if (_labels.Any(label => label.Width <= 0))
                return "A label was not laid out.";
            return _widths.Count >= 3 ? null : $"The labels were laid out at {_widths.Count} widths, expected at least 3.";
        }
    }

    /// <summary>Resources that outlive every screen, as app-level styles and resources do.</summary>
    private static class LeakShapes
    {
        public static readonly SolidColorBrush Solid = new(LeakColors.Accent);
        public static readonly LinearGradientBrush Gradient = new(
            [new GradientStop(LeakColors.SampleA, 0), new GradientStop(LeakColors.SampleB, 1)], new Point(0, 0), new Point(1, 1));
        public static readonly Microsoft.Maui.Controls.Shapes.RoundRectangle StrokeShape = new() { CornerRadius = 12 };
        public static readonly DoubleCollection Dashes = [4, 2];
    }

    private sealed class MarkdownRun : LeakScenarioRun
    {
        private const string Document = "# Title\n\nA [link](https://example.com) and `code`.\n\n- [x] task\n- item\n\n```\ncode\n```\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\n![alt](/blocked.png)\n\n> quote\n\nArea: $\\pi r^2$\n\n$$\n\\frac{a}{\\sqrt{b}}\n$$";
        private Markdown.SkUiMarkdownView? _link;
        private Markdown.SkUiMarkdownView? _view;
        private Markdown.SkUiCoreMarkdown? _core;
        private Markdown.SkUiMarkdownStyle? _style;
        private int _taps;
        private bool _tapCanLand;

        public override View Build(LeakScenarioContext context)
        {
            // Headless there is no UI thread to come back to, so a background build would finish on a pool thread, across the test's frames: there it builds in place.
            var style = context.IsDevice ? Markdown.SkUiMarkdownStyle.Default : Markdown.SkUiMarkdownStyle.Default with { MaximumInPlaceParseLength = int.MaxValue };
            // All link, so a tap in its middle lands on the link.
            _link = new Markdown.SkUiMarkdownView { MarkdownStyle = style, Text = "[" + string.Concat(Enumerable.Repeat("a long link ", 40)) + "](x:y)", LinkTappedCommand = LeakCommands.Shared };
            _link.LinkTapped += (_, _) => _taps++;
            _view = new Markdown.SkUiMarkdownView { MarkdownStyle = style, Text = Document, LinkTappedCommand = LeakCommands.Shared, ImageTappedCommand = LeakCommands.Shared };
            _core = new Markdown.SkUiCoreMarkdown().SetMarkdownStyle(style).SetMathRenderer(Markdown.Math.SkUiMarkdownMath.Renderer).SetText(Document).SetLinkTappedCommand(LeakCommands.Shared);
            _style = style;
            return new SkUiVerticalStackLayout { Children = { _link, _view, new SkUiCoreHost().SetContent(_core) } };
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.WaitForAsync(_link!.WhenUpdated);
            await context.WaitForAsync(_view!.WhenUpdated);
            await context.SettleAsync();
            // Without fonts (Linux CI) text measures 0 wide, and a tap has nothing to land on.
            _tapCanLand = new SkUiLabel { Text = "a" }.Measure(100, 100).Width > 0;
            await context.TapAsync(_link);
            for (var length = Document.Length / 2; length < Document.Length; length += 20)
            {
                _view.Text = Document[..length];
                _core!.SetText(Document[..length]);
                await context.SettleAsync();
            }
            _core!.SetText(Document);
            await context.WaitForAsync(_core.WhenUpdated);
            _view.Text = Document;
            _view.MarkdownStyle = _style! with { BlockSpacing = 20 };
            await context.WaitForAsync(_view.WhenUpdated);
            await context.SettleAsync();
        }

        public override string? CheckInteraction()
        {
            if (_taps == 0 && _tapCanLand)
                return "The tap did not reach the link.";
            // A formula the engine could not typeset (its fonts trimmed away, say) would quietly show its source.
            return HasInlineFormula(_core!) ? null : "The inline formula was not typeset.";
        }

        private static bool HasInlineFormula(ISkUiCoreNode node)
        {
            if (node is SkUiCoreLabel label && label.Spans.Any(span => span.InlineObject is not null))
                return true;
            return ((IVisualTreeElement)node).GetVisualChildren().OfType<ISkUiCoreNode>().Any(HasInlineFormula);
        }
    }

    private sealed class ChartsRun : LeakScenarioRun
    {
        // An app's data: it outlives the page, and tells of its changes.
        private static readonly ObservableCollection<double> Values = [];
        private static readonly Charts.SkUiChartStyle Style = Charts.SkUiChartStyle.Default with { LabelFontSize = 11 };
        private Charts.SkUiChart? _chart;
        private Charts.SkUiCoreChart? _core;
        // The app keeps a line, as a view model may; its axis and chart go.
        private static readonly Charts.SkUiChartReferenceLine Goal = new Charts.SkUiChartReferenceLine().SetText("Goal").SetPosition(6d);
        private Charts.SkUiSparkline? _sparkline;
        private int _chosen;

        private static Charts.SkUiChartSeries Series(Charts.SkUiChartSeriesKind kind) => new Charts.SkUiChartSeries().SetKind(kind).SetName(kind.ToString()).SetItemsSource(Values);

        public override View Build(LeakScenarioContext context)
        {
            Values.Clear();
            foreach (var value in new[] { 3d, 7, 2, 9, 5 })
                Values.Add(value);
            _chart = new Charts.SkUiChart { ChartStyle = Style, HeightRequest = 160 }.SetShowsLegend(true)
                .AddSeries(context.Track(Series(Charts.SkUiChartSeriesKind.Bar))).AddSeries(context.Track(Series(Charts.SkUiChartSeriesKind.Line)));
            _chart.PointSelected += (_, _) => _chosen++;
            (Goal.Parent as Charts.SkUiChartAxis)?.Lines.Remove(Goal); // the last page's
            context.Track(_chart.YAxis).AddLine(Goal);
            _chart.XAxis.SetLabelAngle(-60).AddLine(new Charts.SkUiChartReferenceLine().SetText("Now").SetPosition(1d).SetStrokeDashArray([2, 2]));
            _core = new Charts.SkUiCoreChart().SetChartStyle(Style).AddSeries(context.Track(Series(Charts.SkUiChartSeriesKind.Area))).AddSeries(Series(Charts.SkUiChartSeriesKind.StackedBar));
            _core.SetHeight(160);
            _sparkline = new Charts.SkUiSparkline().SetValues(Values).SetShowsLastPoint(true);
            return new SkUiVerticalStackLayout
            {
                Children = { _chart, new SkUiCoreHost().SetContent(_core), _sparkline, new SkUiCoreHost().SetContent(new Charts.SkUiCoreSparkline().SetValues(Values).SetKind(Charts.SkUiSparklineKind.Bar)),
                    new Charts.SkUiDonutChart { ItemsSource = Values, ChartStyle = Style }, new SkUiCoreHost().SetContent(new Charts.SkUiCoreDonutChart().SetItemsSource(Values).SetChartStyle(Style)) }
            };
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.TapAsync(_chart!);
            await context.DragAsync(_chart!, 60, 0);
            _chart!.XAxis = new Charts.SkUiChartAxis { Kind = Charts.SkUiChartAxisKind.Category };
            Values.Add(4);
            await context.WaitAsync(100);
            RemoveSeries(context);
            await context.WaitAsync(400);
            Values[0] = 8; // on its way when the page closes
            await context.SettleAsync();
        }

        private void RemoveSeries(LeakScenarioContext context)
        {
            context.TrackDetached(_chart!.Series[0]);
            context.TrackDetached(_core!.Series[1]);
            _chart.Series.RemoveAt(0);
            _core.Series.RemoveAt(1);
        }

        public override string? CheckInteraction() => _chosen > 0 ? null : "No point was chosen.";
    }

    private sealed class ShapesRun : LeakScenarioRun
    {
        private readonly List<SkUiShape> _shapes = [];
        private SkUiBorder? _border;
        private SkUiPolygon? _polygon;
        private SkUiPath? _path;
        private SkUiCoreBorder? _coreBorder;
        private int _taps;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            var row = new SkUiHorizontalStackLayout { Spacing = 6, HeightRequest = 48 };
            _polygon = new SkUiPolygon([new(0, 40), new(20, 0), new(40, 40)]);
            _path = new SkUiPath { Aspect = Microsoft.Maui.Controls.Stretch.Uniform, WidthRequest = 48 }.SetData("M 0,20 C 10,0 30,40 40,20");
            SkUiShape[] shapes =
            [
                new SkUiEllipse { WidthRequest = 40 }, new SkUiRectangle { WidthRequest = 40, RadiusX = 6 },
                new SkUiRoundRectangle { WidthRequest = 40, CornerRadius = 10 }, new SkUiLine(0, 0, 40, 40),
                _polygon, new SkUiPolyline([new(0, 0), new(20, 40), new(40, 0)]), _path,
            ];
            foreach (var shape in shapes)
            {
                shape.Fill = LeakShapes.Gradient;
                shape.Stroke = LeakShapes.Solid;
                shape.StrokeThickness = 2;
                shape.StrokeDashArray = LeakShapes.Dashes;
                _shapes.Add(shape);
                row.Children.Add(shape);
            }
            _border = new SkUiBorder
            {
                StrokeShape = LeakShapes.StrokeShape, Stroke = LeakShapes.Gradient, StrokeThickness = 3, StrokeDashArray = LeakShapes.Dashes,
                Padding = new Thickness(8), Content = Text("Shaped border"),
            };
            _border.Tapped += (_, _) => _taps++;
            _coreBorder = new SkUiCoreBorder().SetStrokeShape(new SkUiCoreEllipse()).SetStroke(LeakColors.Accent).SetStrokeThickness(3)
                .SetContent(new SkUiCorePath("M 0,0 L 20,10 L 0,20 Z").SetFill(LeakColors.SampleA));
            _coreBorder.SetHeight(60);
            stack.Children.Add(row);
            stack.Children.Add(_border);
            stack.Children.Add(new SkUiCoreHost().SetContent(_coreBorder));
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.TapAsync(_border!);
            foreach (var shape in _shapes)
                shape.Fill = shape.Fill == LeakShapes.Gradient ? LeakShapes.Solid : LeakShapes.Gradient;
            LeakShapes.Gradient.GradientStops[0].Color = LeakColors.Surface; // a shared brush edited while shown
            _polygon!.Points.Add(new Point(30, 10));
            _path!.SetData("M 0,0 L 40,40 M 40,0 L 0,40");
            await context.SettleAsync();
            var replaced = new SkUiRoundRectangle { CornerRadius = 4 };
            _border!.StrokeShape = replaced;
            replaced.CornerRadius = 20;
            await context.SettleAsync();
            _border.StrokeShape = LeakShapes.StrokeShape;
            context.TrackDetached(replaced, "replaced stroke shape");
            _coreBorder!.SetStrokeShape(new SkUiCoreRoundRectangle().SetCornerRadius(10)).SetStrokeDashArray(2, 2);
            await context.SettleAsync();
            await context.TapAsync(_border);
            LeakShapes.Gradient.GradientStops[0].Color = LeakColors.SampleA;
        }

        public override string? CheckInteraction()
        {
            if (_taps != 2)
                return $"The border was tapped {_taps} times, expected 2.";
            return _shapes.Any(shape => shape.Width <= 0) ? "A shape was not laid out." : null;
        }
    }

    private sealed class TilesRun : LeakScenarioRun
    {
        private SkUiTileLayout? _tiles;
        private SkUiCoreTileLayout? _coreTiles;
        private int _taps;

        // No binding: headless runs have no dispatcher (TileLayoutTests binds the count).
        private static DataTemplate CountTemplate() => new(() => new SkUiBorder { Background = LeakColors.Accent, Content = Text("+") });

        public override View Build(LeakScenarioContext context)
        {
            _tiles = new SkUiTileLayout { TileSize = 60, ColumnSpacing = 4, RowSpacing = 4, MaximumRows = 1, OverflowTemplate = CountTemplate(), OverflowCommand = LeakCommands.Shared };
            _tiles.OverflowTapped += (_, _) => _taps++;
            for (var index = 0; index < 8; index++)
                _tiles.Children.Add(new SkUiBox { Color = index % 2 == 0 ? LeakColors.SampleA : LeakColors.SampleB });
            _coreTiles = new SkUiCoreTileLayout().SetTileSize(60).SetMaximumRows(1).SetOverflowCommand(LeakCommands.Shared)
                .SetOverflowTemplate(overflow => new SkUiCoreLabel().SetText($"+{overflow.HiddenCount}"));
            for (var index = 0; index < 8; index++)
                _coreTiles.Add(new SkUiCoreBox().SetColor(LeakColors.SampleA));
            return Root(new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12), WidthRequest = 240, Children = { _tiles, new SkUiCoreHost().SetContent(_coreTiles) } });
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.SettleAsync();
            await context.TapAsync(_tiles!.Children[_tiles.Columns - 1]); // under the overflow tile: the overflow takes it
            _tiles.MaximumRows = -1;
            _coreTiles!.SetMaximumRows(-1);
            await context.SettleAsync();
            _tiles.MaximumRows = 1;
            _coreTiles.SetMaximumRows(1);
            var removed = _tiles.Children[^1];
            _tiles.Children.Remove(removed);
            context.TrackDetached(removed, "removed tile");
            _tiles.Children.Add(new SkUiBox { Color = LeakColors.Border });
            await context.SettleAsync();
            _tiles.OverflowTemplate = CountTemplate();
            _coreTiles.SetOverflowTemplate(null);
            await context.SettleAsync();
            _tiles.OverflowTemplate = null;
            await context.SettleAsync();
        }

        public override string? CheckInteraction() => _taps == 1 ? null : $"The overflow tile was tapped {_taps} times, expected 1.";
    }

    private sealed class ShapedBordersRun : LeakScenarioRun
    {
        private const string Ticket = "M 0,8 A 8,8 0 0 0 8,0 L 192,0 A 8,8 0 0 0 200,8 L 200,26 A 10,10 0 0 0 200,46 L 200,64 " +
            "A 8,8 0 0 0 192,72 L 8,72 A 8,8 0 0 0 0,64 L 0,46 A 10,10 0 0 0 0,26 Z";

        private readonly List<SkUiBorder> _borders = [];
        private readonly List<SkUiCoreBorder> _coreBorders = [];
        private SkUiVerticalStackLayout? _stack;
        private SkUiCoreVerticalStackLayout? _coreStack;

        public override View Build(LeakScenarioContext context)
        {
            _stack = new SkUiVerticalStackLayout { Spacing = 6, Padding = new Thickness(12) };
            for (var index = 0; index < 4; index++)
            {
                var border = new SkUiBorder
                {
                    HeightRequest = 48, StrokeThickness = 2, Stroke = LeakShapes.Gradient, Background = Colors.White,
                    StrokeShape = new SkUiPath { Aspect = Microsoft.Maui.Controls.Stretch.Fill }.SetData(Ticket),
                    Shadow = new Shadow { Brush = Colors.Black, Offset = new Point(0, 2), Radius = 6, Opacity = 0.2f },
                    Padding = new Thickness(10, 0), Content = Text($"Ticket {index}"),
                };
                _borders.Add(border);
                _stack.Children.Add(border);
            }
            _coreStack = new SkUiCoreVerticalStackLayout().SetSpacing(6);
            for (var index = 0; index < 4; index++)
            {
                var border = new SkUiCoreBorder().SetStrokeShape(new SkUiCorePath(Ticket).SetAspect(SkUiCoreStretch.Fill))
                    .SetStroke(LeakColors.Accent).SetStrokeThickness(2).SetPadding(new Thickness(10, 0))
                    .SetContent(new SkUiCoreBox().SetColor(LeakColors.SampleA));
                border.SetBackground(Colors.White).SetHeight(48);
                border.SetShadow(new SkUiCoreShadow(Colors.Black, new Point(0, 2), 6, 0.2f));
                _coreBorders.Add(border);
                _coreStack.Add(border);
            }
            _stack.Children.Add(new SkUiCoreHost().SetContent(_coreStack));
            return Root(_stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.SettleAsync();
            _borders[0].HeightRequest = 60;
            _borders[1].StrokeThickness = 4;
            _coreBorders[0].SetHeight(60);
            _coreBorders[1].SetStrokeThickness(4);
            ((SkUiPath)_borders[2].StrokeShape!).SetData("M 0,0 L 200,0 L 200,72 L 0,72 Z M 90,30 L 110,30 L 110,42 L 90,42 Z");
            await context.SettleAsync();
            var removed = _borders[3];
            _borders.RemoveAt(3);
            _stack!.Children.Remove(removed);
            context.TrackDetached(removed, "removed shaped border");
            var removedCore = _coreBorders[3];
            _coreBorders.RemoveAt(3);
            _coreStack!.Remove(removedCore);
            context.TrackDetached(removedCore, "removed shaped Core border");
            await context.SettleAsync();
            _borders[0].HeightRequest = 48; // back to the shared outline
            _coreBorders[0].SetHeight(48);
            await context.SettleAsync();
        }

        public override string? CheckInteraction() =>
            _borders.Any(border => border.Width <= 0) || _coreBorders.Any(border => border.Frame.Width <= 0)
                ? "A shaped border was not laid out."
                : null;
    }

    /// <summary>An app-level radio button template, as <c>&lt;ControlTemplate x:Key="Tile"&gt;</c> in a style: it outlives every screen.</summary>
    private static readonly ControlTemplate SharedRadioTemplate = new(() =>
    {
        var root = new SkUiBorder { Stroke = LeakColors.Accent, StrokeThickness = 2, Padding = new Thickness(6), Content = new SkUiContentPresenter() };
        var isChecked = new VisualState { Name = SkUiRadioButton.CheckedVisualState };
        isChecked.Setters.Add(new Setter { Property = SkUiBorder.StrokeThicknessProperty, Value = 4d });
        var isUnchecked = new VisualState { Name = SkUiRadioButton.UncheckedVisualState };
        var group = new VisualStateGroup { Name = "CheckedStates" };
        group.States.Add(isChecked);
        group.States.Add(isUnchecked);
        VisualStateManager.SetVisualStateGroups(root, [group]);
        return root;
    });

    private sealed class ContentRun : LeakScenarioRun
    {
        private readonly List<SkUiButton> _buttons = [];
        private readonly List<SkUiRadioButton> _radios = [];
        private SkUiCoreButton? _coreButton;
        private readonly SkUiCoreRadioButton[] _coreRadios = [new(), new(), new()];
        private int _clicks;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            var buttons = new SkUiHorizontalStackLayout { Spacing = 8 };
            foreach (var (image, position) in new (ImageSource, Button.ButtonContentLayout.ImagePosition)[]
                     {
                         (SharedIcon, Button.ButtonContentLayout.ImagePosition.Left), (LeakImages.Create(SKColors.Teal), Button.ButtonContentLayout.ImagePosition.Top),
                     })
            {
                var button = new SkUiButton { Text = "Icon", ImageSource = image, ContentLayout = new Button.ButtonContentLayout(position, 6), Command = LeakCommands.Shared };
                button.Clicked += (_, _) => _clicks++;
                _buttons.Add(button);
                buttons.Children.Add(button);
            }
            _coreButton = new SkUiCoreButton().SetImageSource(SkUiImageSource.FromStream(LeakImages.CachedStream(SKColors.Gold), "leak-gold"));
            _coreButton.SetText("Core");
            buttons.Children.Add(new SkUiCoreHost().SetContent(_coreButton));
            stack.Children.Add(buttons);

            var group = new SkUiVerticalStackLayout { Spacing = 4 };
            RadioButtonGroup.SetGroupName(group, "leak-content");
            _radios.Add(new SkUiRadioButton { Content = "Text content", Value = 1, BorderColor = LeakColors.Accent, BorderWidth = 1, CornerRadius = 6, Padding = new Thickness(4) });
            _radios.Add(new SkUiRadioButton { Content = Text("View content"), Value = 2 });
            _radios.Add(new SkUiRadioButton { Content = Text("Templated"), Value = 3, ControlTemplate = SharedRadioTemplate });
            _radios.Add(new SkUiRadioButton { Content = "Templated text", Value = 4, ControlTemplate = SharedRadioTemplate });
            foreach (var radio in _radios)
                group.Children.Add(radio);
            stack.Children.Add(group);

            // Core radio buttons in their own rows, grouped by the helper; its callback belongs to a long-lived object
            // and the group is never disposed: neither may keep the screen alive.
            var coreColumn = new SkUiCoreVerticalStackLayout();
            foreach (var radio in _coreRadios)
            {
                var row = new SkUiCoreHorizontalStackLayout().SetSpacing(6);
                row.Add(radio);
                row.Add(new SkUiCoreLabel().SetText("Core option"));
                coreColumn.Add(row);
            }
            SkUiCoreRadioButtons.Group(_coreRadios, LeakSelection.Shared.Record);
            stack.Children.Add(new SkUiCoreHost().SetContent(coreColumn));

            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            foreach (var button in _buttons)
                await context.WaitForAsync(button.ImageLoadingTask);
            await context.WaitForAsync(_coreButton!.ImageLoadingTask);
            await context.TapAsync(_buttons[0]);
            SharedIcon.Glyph = SharedIcon.Glyph == "+" ? "-" : "+"; // the shared source edited while shown
            _buttons[1].ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Right, 10);
            _buttons[1].ImageSource = LeakImages.Create(SKColors.Purple);
            await context.WaitForAsync(_buttons[1].ImageLoadingTask);
            foreach (var radio in _radios)
                await context.TapAsync(radio);
            await context.SettleAsync();

            var replaced = Text("Replaced");
            _radios[1].Content = replaced;
            _radios[1].Content = "Text again";
            context.TrackDetached(replaced, "replaced radio content");
            _radios[2].ControlTemplate = null; // the content moves back beside the circle
            await context.SettleAsync();
            _radios[2].ControlTemplate = SharedRadioTemplate;
            _radios[3].Content = Text("Templated view");
            await context.SettleAsync();
            foreach (var radio in _coreRadios)
                await context.TapAsync(radio);
            await context.TapAsync(_buttons[0]);
        }

        public override string? CheckInteraction()
        {
            if (_clicks != 2)
                return $"The image button was clicked {_clicks} times, expected 2.";
            if (_buttons.Concat<SkUiView>(_radios).Any(view => view.Width <= 0))
                return "A button or radio button was not laid out.";
            if (_radios[2].TemplateRoot is null || !_radios[3].IsChecked)
                return "The template was not applied again, or the last radio button is not checked.";
            if (!_coreRadios.Select(radio => radio.IsChecked).SequenceEqual([false, false, true]))
                return "The grouped Core radio buttons did not exclude each other.";
            return _buttons.Any(button => button.ImageLoadingTask is not { IsCompletedSuccessfully: true }) ? "A button image did not load." : null;
        }
    }

    /// <summary>App-level resources for <see cref="EffectsRun"/>: they outlive every screen (MAUI's <c>Shadow</c> is per view, its brush shared).</summary>
    private static class LeakEffects
    {
        public static readonly LinearGradientBrush Background = new(
            [new GradientStop(LeakColors.SampleA, 0), new GradientStop(LeakColors.SampleB, 1)], new Point(0, 0), new Point(1, 0));
        public static readonly SolidColorBrush ShadowBrush = new(Colors.Black);
        public static readonly Microsoft.Maui.Controls.Shapes.EllipseGeometry Clip = new() { Center = new Point(24, 24), RadiusX = 24, RadiusY = 24 };
        public static readonly SkUiCoreShadow CoreShadow = new(Colors.Black, new Point(0, 4), 10, 0.3f);
        public static readonly SkUiCoreEllipse CoreClip = new();
    }

    private sealed class EffectsRun : LeakScenarioRun
    {
        private readonly List<SkUiView> _cards = [];
        private SkUiScrollView? _scroll;
        private SkUiLabel? _clipped;
        private SkUiCoreBorder? _coreCard;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 12, Padding = new Thickness(16) };
            for (var index = 0; index < 6; index++)
            {
                SkUiView card = index % 2 == 0
                    ? new SkUiBorder { StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }, Background = LeakEffects.Background, HeightRequest = 56, Content = Text($"Card {index}") }
                    : new SkUiEllipse { Fill = LeakEffects.Background, StrokeThickness = 0, HeightRequest = 56 }; // a content shadow
                card.Shadow = new Shadow { Brush = LeakEffects.ShadowBrush, Offset = new Point(0, 4), Radius = 10, Opacity = 0.3f };
                _cards.Add(card);
                stack.Children.Add(card);
            }
            _clipped = new SkUiLabel { Text = "AB", WidthRequest = 48, HeightRequest = 48, Background = LeakEffects.Background, Clip = LeakEffects.Clip };
            stack.Children.Add(_clipped);
            _coreCard = new SkUiCoreBorder().SetCornerRadius(new CornerRadius(12)).SetContent(new SkUiCoreLabel().SetText("Core card"));
            _coreCard.SetBackground(new SolidPaint(LeakColors.Surface)).SetShadow(LeakEffects.CoreShadow).SetHeight(56);
            var coreClipped = new SkUiCoreBox().SetColor(LeakColors.Accent).SetClip(LeakEffects.CoreClip).SetWidth(48).SetHeight(48);
            stack.Children.Add(new SkUiCoreHost().SetContent(new SkUiCoreVerticalStackLayout().Add(_coreCard).Add(coreClipped)));
            _scroll = new SkUiScrollView { Content = stack };
            return Root(_scroll);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.SettleAsync();
            LeakEffects.Background.GradientStops[0].Color = LeakColors.Surface; // shared brushes edited while shown
            LeakEffects.ShadowBrush.Color = LeakColors.Accent;
            LeakEffects.Clip.RadiusX = 20;
            await context.SettleAsync();
            _scroll!.ScrollTo(0, 120);
            await context.WaitForAsync(_cards[1].AnimateAsync(SkUiAnimatableProperty.TranslationX, 12, 120));
            _cards[0].Shadow = new Shadow { Brush = LeakEffects.Background, Radius = 4 };
            _clipped!.Clip = null;
            _coreCard!.SetShadow(new SkUiCoreShadow(LeakColors.Accent, new Point(2, 2), 4));
            await context.SettleAsync();
            _clipped.Clip = LeakEffects.Clip;
            LeakEffects.Background.GradientStops[0].Color = LeakColors.SampleA;
            LeakEffects.ShadowBrush.Color = Colors.Black;
            LeakEffects.Clip.RadiusX = 24;
        }

        public override string? CheckInteraction() =>
            _cards.Any(card => card.Width <= 0) ? "A card was not laid out." : null;
    }

    /// <summary>An app-level image resource, as <c>&lt;FontImageSource x:Key="Icon" …/&gt;</c>: it outlives every screen.</summary>
    private static readonly FontImageSource SharedIcon = new() { Glyph = "+", Size = 20, Color = LeakColors.Accent };

    private sealed class ImagesRun : LeakScenarioRun
    {
        private readonly List<SkUiImage> _images = [];
        private readonly List<SkUiCoreImage> _coreImages = [];
        private SkUiSlider? _slider;
        private int _finished;

        public override View Build(LeakScenarioContext context)
        {
            var grid = new SkUiGrid { RowSpacing = 8, ColumnSpacing = 8, Padding = new Thickness(12) };
            grid.ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)];
            grid.RowDefinitions = [new RowDefinition(new GridLength(120)), new RowDefinition(new GridLength(120)), new RowDefinition(new GridLength(80)), new RowDefinition(new GridLength(40))];
            SKColor[] colors = [SKColors.Coral, SKColors.SteelBlue, SKColors.Olive];
            for (var index = 0; index < 3; index++)
            {
                var image = new SkUiImage { Source = LeakImages.Create(colors[index]), Aspect = Aspect.AspectFit };
                Grid.SetRow(image, index / 2);
                Grid.SetColumn(image, index % 2);
                _images.Add(image);
                grid.Children.Add(image);
            }
            var button = new SkUiImageButton { Source = LeakImages.Create(SKColors.Gold) };
            Grid.SetRow(button, 1);
            Grid.SetColumn(button, 1);
            _images.Add(button);
            grid.Children.Add(button);

            // One cached source in three views (memory-cache leases), circle-cropped, plus a playing animation.
            var shared = LeakImages.Cached(SKColors.Teal);
            var row = new SkUiHorizontalStackLayout { Spacing = 8 };
            for (var index = 0; index < 2; index++)
            {
                var avatar = new SkUiImage { Source = shared, WidthRequest = 64, HeightRequest = 64 };
                avatar.Transformations.Add(new SkUiCircleTransformation(2, Colors.White));
                _images.Add(avatar);
                row.Children.Add(avatar);
            }
            var animated = new SkUiImage { Source = ImageSource.FromStream(() => new MemoryStream(LeakImages.AnimatedGif())), IsAnimationPlaying = true, WidthRequest = 64, HeightRequest = 64, Aspect = Aspect.Fill };
            // Placeholders (an animated loading one) and load events on the first image.
            _images[0].LoadingPlaceholder = ImageSource.FromStream(() => new MemoryStream(LeakImages.AnimatedGif()));
            _images[0].ErrorPlaceholder = LeakImages.Create(SKColors.Black);
            _images[0].LoadingFinished += (_, args) => _finished += args.IsSuccess ? 1 : 0;
            _images.Add(animated);
            row.Children.Add(animated);
            var core = new SkUiCoreImage().SetTransformations(new SkUiRoundedTransformation(12)).SetSourceStream(LeakImages.CachedStream(SKColors.Teal), "leak-teal");
            core.SetWidth(64).SetHeight(64);
            _coreImages.Add(core);
            row.Children.Add(new SkUiCoreHost().SetContent(core));
            Grid.SetRow(row, 2);
            Grid.SetColumnSpan(row, 2);
            grid.Children.Add(row);

            // The shared icon: images and an image button that are never disposed, and a slider thumb.
            for (var index = 0; index < 2; index++)
                row.Children.Add(new SkUiImage { Source = SharedIcon, WidthRequest = 24, HeightRequest = 24 });
            row.Children.Add(new SkUiImageButton { Source = SharedIcon, WidthRequest = 32, HeightRequest = 32 });

            _slider = new SkUiSlider { Value = 0.5, ThumbImageSource = SharedIcon };
            Grid.SetRow(_slider, 3);
            Grid.SetColumnSpan(_slider, 2);
            grid.Children.Add(_slider);
            return Root(grid);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            foreach (var image in _images)
                await context.WaitForAsync(image.LoadingTask);
            foreach (var aspect in new[] { Aspect.AspectFill, Aspect.Fill, Aspect.Center })
            {
                foreach (var image in _images)
                {
                    image.Source = LeakImages.Create(SKColors.Purple);
                    image.Aspect = aspect;
                }
                foreach (var image in _images)
                    await context.WaitForAsync(image.LoadingTask);
            }
            foreach (var core in _coreImages)
                await context.WaitForAsync(core.LoadingTask);
            _coreImages[0].SetTransformations(new SkUiGrayscaleTransformation());
            await context.WaitForAsync(_coreImages[0].LoadingTask);
            SharedIcon.Glyph = SharedIcon.Glyph == "+" ? "-" : "+"; // the shared source edited while shown
            await context.SettleAsync();
            _slider!.ThumbImageSource = LeakImages.Create(SKColors.Navy);
            _slider.ThumbImageSource = SharedIcon;
            _reload = _images[0].ReloadAsync();
            await context.WaitForAsync(_reload);
        }

        private Task? _reload;

        public override string? CheckInteraction()
        {
            if (_reload is not { IsCompletedSuccessfully: true })
                return $"The reload did not complete ({_reload?.Status}{(_reload?.Exception?.GetBaseException() is { } error ? $": {error}" : "")}).";
            var failed = _images.Where(image => !image.LoadingTask.IsCompletedSuccessfully || image.LoadError is not null || image.IsLoading).ToList();
            if (_finished == 0)
                return "The first image raised no successful LoadingFinished.";
            if (_coreImages.FirstOrDefault(image => image.LoadError is not null || image.IsLoading) is { } core)
                return $"A Core image did not load: {core.LoadError?.Message ?? "still loading"}.";
            return failed.Count == 0 ? null : $"{failed.Count} image(s) did not load: {failed[0].LoadError?.Message ?? "still loading"}.";
        }
    }

    private const string VectorIconText = """<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24"><style>.ring{stroke:rebeccapurple}</style><circle class="ring" cx="12" cy="12" r="10" fill="currentColor"/><rect x="9" y="9" width="6" height="6" fill="tomato"/></svg>""";
    private const string VectorIconRejected = """<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24"><linearGradient id="a"/></svg>""";

    /// <summary>An app-level icon resource: it outlives every screen, and the views that use it listen to it weakly.</summary>
    internal static readonly SkUiVectorImageSource SharedVectorIcon = new()
    {
        Source = LeakImages.TempFile("vector-icon.svg", static () => System.Text.Encoding.UTF8.GetBytes(VectorIconText)),
        Color = LeakColors.Accent,
        Size = 24
    };

    private sealed class VectorIconsRun : LeakScenarioRun
    {
        private readonly List<SkUiImage> _images = [];
        private readonly List<SkUiCoreImage> _coreImages = [];
        private SkUiButton? _button;
        private SkUiImage? _rejected;
        private int _grownPixels;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            foreach (var size in new[] { 24d, 48d })
            {
                var image = new SkUiImage { Source = SharedVectorIcon, WidthRequest = size, HeightRequest = size, HorizontalOptions = LayoutOptions.Start };
                _images.Add(image);
                stack.Children.Add(image);
            }
            var imageButton = new SkUiImageButton { Source = SharedVectorIcon, Padding = new Thickness(8), WidthRequest = 56, HeightRequest = 56, HorizontalOptions = LayoutOptions.Start };
            _images.Add(imageButton);
            stack.Children.Add(imageButton);
            _button = new SkUiButton { Text = "Icon", ImageSource = SharedVectorIcon, Command = LeakCommands.Shared };
            stack.Children.Add(_button);
            stack.Children.Add(new SkUiSlider { Value = 0.5, ThumbImageSource = SharedVectorIcon });

            var row = new SkUiHorizontalStackLayout { Spacing = 8 };
            for (var index = 0; index < 2; index++)
            {
                var core = new SkUiCoreImage().SetSource(SkUiImageSource.FromVectorText(VectorIconText, Colors.Teal, 24));
                core.SetWidth(40).SetHeight(40);
                _coreImages.Add(core);
                row.Children.Add(new SkUiCoreHost().SetContent(core));
            }
            stack.Children.Add(row);

            _rejected = new SkUiImage { Source = ImageSource.FromStream(() => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(VectorIconRejected))) };
            stack.Children.Add(_rejected);
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await WaitForLoads(context);
            foreach (var color in new[] { Colors.Coral, LeakColors.Accent })
            {
                SharedVectorIcon.Color = color; // a theme change, on the shared source
                await WaitForLoads(context);
                foreach (var core in _coreImages)
                    core.SetSource(SkUiImageSource.FromVectorText(VectorIconText, color, 32));
                await WaitForLoads(context);
            }
            SharedVectorIcon.Size = 32;
            await WaitForLoads(context);
            SharedVectorIcon.Size = 24;
            await WaitForLoads(context);
            foreach (var size in new[] { 96d, 64d, 24d })
            {
                _images[0].WidthRequest = _images[0].HeightRequest = size;
                await context.SettleAsync(); // laid out and drawn again at this size
                await WaitForLoads(context);
                await context.SettleAsync();
                if (_images[0].CachedImage is { } shown)
                    _grownPixels = Math.Max(_grownPixels, shown.Frames[0].Width);
            }
        }

        private async Task WaitForLoads(LeakScenarioContext context)
        {
            foreach (var image in _images)
                await context.WaitForAsync(image.LoadingTask);
            await context.WaitForAsync(_button!.ImageLoadingTask);
            foreach (var core in _coreImages)
                await context.WaitForAsync(core.LoadingTask);
            await context.WaitForAsync(_rejected!.LoadingTask);
        }

        public override string? CheckInteraction()
        {
            if (_images.FirstOrDefault(image => image.LoadError is not null || image.CachedImage is not { IsVector: true }) is { } image)
                return $"An icon did not load: {image.LoadError?.Message ?? "no vector shown"}.";
            if (_coreImages.FirstOrDefault(core => core.LoadError is not null || core.CachedImage is not { IsVector: true }) is { } node)
                return $"A Core icon did not load: {node.LoadError?.Message ?? "no vector shown"}.";
            if (_grownPixels <= _images[0].CachedImage!.Frames[0].Width)
                return "The icon was not drawn again when its view grew.";
            return _rejected!.LoadError is null ? "The file with a gradient did not fail." : null;
        }
    }

    private sealed class AvatarsRun : LeakScenarioRun
    {
        private SkUiCollectionView? _list;
        private SkUiAvatarView? _photo;
        private SkUiCoreAvatar? _core;
        private bool _photoShown;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 60; index++)
                LeakItems.Shared.Add($"Person{index} Family{index % 7}");
            _list = context.Track(new SkUiCollectionView
            {
                ItemsSource = LeakItems.Shared,
                HeightRequest = 240,
                ItemTemplate = new DataTemplate(() =>
                {
                    var avatar = context.Track(new SkUiAvatarView
                    {
                        WidthRequest = 40, HeightRequest = 40, Margin = new Thickness(8, 4),
                        AvatarColorMode = SkUiAvatarColorMode.LightBackground, Initials = SkUiAvatarInitials.FirstAndLastWord, BadgeColor = Colors.LimeGreen
                    }, "avatar row");
                    avatar.SetBinding(SkUiAvatarView.TextProperty, static (string name) => name);
                    return avatar;
                })
            }, "avatar list");
            _photo = context.Track(new SkUiAvatarView { ImageSource = LeakImages.Cached(SKColors.Teal), Text = "P" }, "photo avatar");
            var icon = new SkUiAvatarView { ImageSource = SharedIcon, Aspect = Aspect.Center };
            _core = new SkUiCoreAvatar().SetText("Core Avatar").SetInitials(SkUiAvatarInitials.FirstAndLastWord).SetBadge(Colors.Red, SkUiAvatarBadgePosition.TopRight)
                .SetImageSource(SkUiImageSource.FromStream(LeakImages.CachedStream(SKColors.Olive), "leak-olive"));
            var row = new SkUiHorizontalStackLayout { Spacing = 8, Children = { _photo, icon, new SkUiCoreHost().SetContent(_core) } };
            return Root(new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12), Children = { row, _list } });
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.WaitForAsync(_photo!.ImageLoadingTask);
            await context.WaitForAsync(_core!.ImageLoadingTask);
            _photoShown = _photo.IsShowingImage;
            await context.DragAsync(_list!, 0, -300, durationMs: 80); // fling: rows recycle
            await context.WaitAsync(200);
            LeakItems.Shared[0] = "Renamed Person";
            _photo.WidthRequest = _photo.HeightRequest = 96; // decoded again, larger
            await context.SettleAsync();
            await context.WaitForAsync(_photo.ImageLoadingTask);
            _photo.ImageSource = LeakImages.Create(SKColors.Purple);
            _core.SetImageSource(null);
            await context.WaitForAsync(_photo.ImageLoadingTask);
            await context.DragAsync(_list!, 0, -400, durationMs: 60); // closes mid-fling
        }

        public override string? CheckInteraction() =>
            !_photoShown ? "The cached photo did not show." : !_photo!.IsShowingImage ? "The swapped photo did not show." : null;
    }

    private sealed class BadgesRun : LeakScenarioRun
    {
        private SkUiCollectionView? _list;
        private SkUiImageButton? _bell;
        private SkUiCoreImageButton? _coreBell;
        private SkUiCoreBox? _coreDot;
        private SkUiCoreBadge? _coreBadge;
        private SkUiVerticalStackLayout? _stack;
        private SkUiButton? _removed;
        private int _taps;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 60; index++)
                LeakItems.Shared.Add((index * 7 % 120).ToString(System.Globalization.CultureInfo.InvariantCulture));
            var badged = new Style(typeof(SkUiButton))
            {
                Setters =
                {
                    new Setter { Property = SkUiBadge.AnchorProperty, Value = SkUiBadgeAnchor.Image },
                    new Setter { Property = SkUiBadge.ColorProperty, Value = LeakColors.Accent },
                }
            };
            _list = context.Track(new SkUiCollectionView
            {
                ItemsSource = LeakItems.Shared,
                HeightRequest = 240,
                ItemTemplate = new DataTemplate(() =>
                {
                    var button = context.Track(new SkUiButton
                    {
                        Text = "Inbox", ImageSource = LeakIcons.Shared, Command = LeakCommands.Shared, Style = badged, Margin = new Thickness(12, 8),
                    }, "badged row");
                    button.SetBinding(SkUiBadge.TextProperty, static (string count) => count);
                    return button;
                })
            }, "badged list");
            _bell = context.Track(new SkUiImageButton { Source = LeakIcons.Shared, WidthRequest = 40, HeightRequest = 40, Command = LeakCommands.Shared }, "badged image button");
            SkUiBadge.SetText(_bell, "");
            SkUiBadge.SetAnchor(_bell, SkUiBadgeAnchor.Image);
            _coreBadge = context.Track(new SkUiCoreBadge().SetText("9+").SetIcon(LeakIcons.Shared).SetAnchor(SkUiBadgeAnchor.Image).SetBorderWidth(1.5), "core badge");
            _coreBell = context.Track(new SkUiCoreImageButton().SetBadge(_coreBadge), "core badged image button");
            _coreBell.SetSource(LeakIcons.Shared);
            _coreBell.SetWidth(40);
            _coreBell.SetHeight(40);
            _coreDot = new SkUiCoreBox().SetColor(LeakColors.Ink);
            _coreDot.SetWidth(24);
            _coreDot.SetHeight(24);
            var coreRow = new SkUiCoreHorizontalStackLayout().SetSpacing(16);
            coreRow.Add(_coreBell);
            coreRow.Add(_coreDot);
            _removed = context.Track(new SkUiButton { Text = "Leaving", Command = LeakCommands.Shared }, "removed badged button");
            SkUiBadge.SetCount(_removed, 120);
            SkUiBadge.SetIcon(_removed, LeakIcons.Shared);
            SkUiBadge.SetPainter(_removed, static (canvas, paint) => canvas.DrawColor(paint.Fill));
            var row = new SkUiHorizontalStackLayout { Spacing = 16, Padding = new Thickness(8), Children = { _bell, new SkUiCoreHost { ClipToBounds = false }.SetContent(coreRow), _removed } };
            _stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12), Children = { row, _list } };
            return Root(_stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            // The shared icon decodes off the UI thread the first time (or after the memory cache was cleared), maybe queued
            // behind other decodes: loaded (and cached for the rows the flings realize) before the page closes, as a load still
            // queued then would hold its views until it runs.
            await context.WaitForAsync(Task.WhenAll(_bell!.LoadingTask, _coreBell!.LoadingTask));
            var executions = LeakCommands.Shared.Executions;
            await context.TapAsync(_bell!);
            _taps = LeakCommands.Shared.Executions - executions;
            await context.DragAsync(_list!, 0, -300, durationMs: 80); // fling: rows recycle with their badges
            await context.WaitAsync(200);
            LeakItems.Shared[0] = "120";
            LeakItems.Shared[1] = "";
            SkUiBadge.SetIsVisible(_bell!, false);
            await context.SettleAsync();
            SkUiBadge.SetIsVisible(_bell!, true);
            _coreBell!.Badge = null;
            _coreDot!.Badge = _coreBadge; // moved to another node
            _coreBadge!.SetText("10");
            ((SkUiHorizontalStackLayout)_removed!.Parent).Children.Remove(_removed);
            await context.SettleAsync();
            await context.DragAsync(_list!, 0, -400, durationMs: 60); // closes mid-fling,
            SkUiBadge.SetIsVisible(_bell!, false); // with a badge shrinking away
            _coreBadge!.SetText("11"); // and one bumping
        }

        public override string? CheckInteraction() =>
            _bell!.LoadingTask is not { IsCompletedSuccessfully: true } || _coreBell!.LoadingTask is not { IsCompletedSuccessfully: true }
                ? "A badged image button's icon did not finish loading."
            : (_bell.LoadError ?? _coreBell.LoadError) is { } error ? $"A badged image button's icon failed to load: {error.Message}"
            : _taps == 0 ? "The badged image button was not tapped."
            : !ReferenceEquals(_coreDot!.Badge, _coreBadge) ? "The Core badge did not move."
            : _removed!.Parent is not null ? "The badged button was not removed." : null;
    }

    private sealed class TextFieldsRun : LeakScenarioRun
    {
        private SkUiEntry? _entry;
        private SkUiEntry? _password;
        private SkUiSearchBar? _search;
        private SkUiImageButton? _searchButton;
        private SkUiEditor? _editor;
        private SkUiStepper? _stepper;
        private SkUiCoreEntry? _coreEntry;
        private SkUiCoreStepper? _coreStepper;
        private SkUiStepper<decimal>? _typedStepper;
        private SkUiCoreStepper<uint>? _typedCoreStepper;
        private SkUiNumericEntry<int>? _numeric;
        private SkUiCoreNumericEntry<decimal>? _coreNumeric;
        private SkUiScrollView? _scroll;
        private int _changes;

        public override View Build(LeakScenarioContext context)
        {
            _entry = new SkUiEntry { Placeholder = "Name", ReturnType = ReturnType.Next, ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
            _password = new SkUiEntry { Placeholder = "Password", IsPassword = true };
            _search = new SkUiSearchBar
            {
                Placeholder = "Search", SearchCommand = LeakCommands.Shared,
                TrailingView = _searchButton = new SkUiImageButton { Source = LeakImages.Create(SKColors.Teal), Command = LeakCommands.Shared, WidthRequest = 24, HeightRequest = 24 }
            };
            _entry.LeadingView = new SkUiLabel { Text = "@", TextColor = LeakColors.Ink };
            _editor = new SkUiEditor { HeightRequest = 90, Text = string.Join("\n", Enumerable.Range(1, 12).Select(index => $"Line {index}")) };
            _stepper = new SkUiStepper { Maximum = 10, HorizontalOptions = LayoutOptions.Start };
            _entry.TextChanged += (_, _) => _changes++;
            _editor.TextChanged += (_, _) => _changes++;
            _stepper.ValueChanged += (_, _) => _changes++;
            _typedStepper = new SkUiStepper<decimal> { Increment = 0.25m, Maximum = 2.5m, DecrementText = "Less", IncrementText = "More", HorizontalOptions = LayoutOptions.Start };
            _typedStepper.ValueChanged += (_, _) => _changes++;
            _numeric = new SkUiNumericEntry<int> { Minimum = 0, Maximum = 99, ButtonPlacement = SkUiStepButtonPlacement.Split, Format = "0 pcs", ReturnCommand = LeakCommands.Shared };
            _numeric.ValueChanged += (_, _) => _changes++;
            _coreEntry = new SkUiCoreEntry().SetPlaceholder("Core");
            _coreEntry.SetLeadingView(new SkUiCoreLabel().SetText("@"));
            _coreEntry.SetHeight(44);
            _coreEntry.TextChanged += (_, _) => _changes++;
            _coreStepper = new SkUiCoreStepper().SetOrientation(StackOrientation.Vertical);
            var coreStack = new SkUiCoreVerticalStackLayout().SetSpacing(8);
            coreStack.Add(_coreEntry);
            coreStack.Add(new SkUiCoreEditor().SetText("Core editor").SetHeight(60));
            coreStack.Add(new SkUiCoreSearchBar().SetPlaceholder("Core search"));
            coreStack.Add(_coreStepper);
            _typedCoreStepper = new SkUiCoreStepper<uint>().SetIncrement(5).SetValue(3);
            coreStack.Add(_typedCoreStepper);
            _coreNumeric = new SkUiCoreNumericEntry<decimal>().SetIncrement(0.25m).SetMaximumDecimalDigits(2).SetButtonPlacement(SkUiStepButtonPlacement.End);
            _coreNumeric.SetHeight(44);
            coreStack.Add(_coreNumeric);
            var host = new SkUiCoreHost { HeightRequest = 360 };
            host.SetContent(coreStack);
            _scroll = new SkUiScrollView
            {
                Content = new SkUiVerticalStackLayout
                {
                    Spacing = 12, Padding = new Thickness(12),
                    Children = { _entry, _password, _search, _editor, _stepper, _typedStepper, host, _numeric }
                }
            };
            return Root(_scroll);
        }

        /// <summary>
        /// Types into the focused field as the platform would: key presses where SkiaUi turns them into text (Android, headless), or
        /// the input method's insertions through the attached client where the platform delivers typed characters itself (Apple,
        /// Windows: their proxies ignore character keys).
        /// </summary>
        internal static void Type(object field, string text)
        {
            if (SkUiSemantics.RootOf((MauiSkiaUi.Rendering.ISkUiRenderable)field)?.FocusManager is not { } focus)
                return;
            if (focus.TextInput?.ReceivesCharacters ?? false)
            {
                var client = ((ISkUiTextInputNode)field).TextInputClient;
                foreach (var character in text)
                    client.InsertText(character.ToString());
                return;
            }
            foreach (var character in text)
                focus.KeyDown(character == ' ' ? SkUiKey.Space : SkUiKey.Character, character: character);
        }

        /// <summary>
        /// Commits <paramref name="text"/> as the input method would. Android's input method edits a mirror of the field through its
        /// <c>InputConnection</c>, which passes each batch on to the client: an edit made on the client directly would skip the mirror,
        /// and the input method's next batch (a word long-pressed moves the selection) would undo it. Elsewhere it goes straight to the client.
        /// </summary>
        private static async Task CommitFromInputMethodAsync(LeakScenarioContext context, object field, string text)
        {
#if ANDROID
            if (SkUiSemantics.RootOf((MauiSkiaUi.Rendering.ISkUiRenderable)field)?.FocusManager.TextInput is SkUiAndroidTextInput input)
            {
                // The input method asks for its connection once the focus change has reached it.
                for (var attempt = 0; input.Connection is null && attempt < 20; attempt++)
                    await context.WaitAsync(100);
                if (input.Connection is not { } connection)
                    throw new InvalidOperationException("The input method never connected to the focused entry.");
                using var committed = new Java.Lang.String(text);
                connection.CommitText(committed, 1);
                return;
            }
#endif
            ((ISkUiTextInputNode)field).TextInputClient.InsertText(text);
            await Task.CompletedTask;
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            // The search button's image decodes off the UI thread, maybe queued behind other decodes: loaded before the page
            // closes, as a load still queued then would hold the button until it runs.
            await context.WaitForAsync(_searchButton!.LoadingTask);
            await context.TapAsync(_entry!);
            Type(_entry!, "hello world");
            // What the input method would do: the same edits through the attached client.
            await CommitFromInputMethodAsync(context, _entry!, "!");
            await context.LongPressAsync(_entry!);
            await context.WaitAsync(200);
            SkUiSemantics.RootOf(_entry!)?.FocusManager.KeyDown(SkUiKey.Enter); // Next: on to the password
            Type(_password!, "secret");
            await context.FocusAsync(_search!);
            await context.TapAsync(_editor!);
            await context.DragAsync(_editor!, 0, -40, durationMs: 200);
            Type(_editor!, "more");
            _editor!.Text = "replaced";
            await context.TapAsync(_stepper!);
            await context.TapAsync(_coreStepper!);
            await context.TapAsync(_typedStepper!);
            await context.TapAsync(_typedCoreStepper!);
            // The numeric entries sit below the fold: focused (which attaches the platform's input), typed in, stepped by keys.
            _numeric!.Focus();
            Type(_numeric!, "41");
            SkUiSemantics.RootOf(_numeric!)?.FocusManager.KeyDown(SkUiKey.Up);
            SkUiSemantics.RootOf(_numeric!)?.FocusManager.KeyDown(SkUiKey.Enter);
            _coreNumeric!.Focus();
            Type(_coreNumeric!, "1.5");
            SkUiSemantics.RootOf(_coreNumeric!)?.FocusManager.KeyDown(SkUiKey.Down);
            _coreNumeric.SetValue(2.75m);
            await context.SettleAsync();
            await context.TapAsync(_coreEntry!);
            Type(_coreEntry!, "core");
            _coreEntry!.SetText("set by code");
            // The Core fields scrolled the page: back to the top for the first entry.
            await _scroll!.ScrollToAsync(0, 0, animated: false);
            await context.SettleAsync();
            // Closed with a field focused (the keyboard up, the platform's input attached).
            await context.TapAsync(_entry!);
        }

        public override string? CheckInteraction() =>
            _changes < 5 ? $"{_changes} text and value changes, expected at least 5."
            : _entry!.Text != "hello world!" ? $"The entry has \"{_entry.Text}\", expected \"hello world!\"."
            : _searchButton!.LoadingTask is not { IsCompletedSuccessfully: true } ? "The search button's image did not finish loading."
            : _searchButton.LoadError is { } error ? $"The search button's image failed to load: {error.Message}"
            : null;
    }

    private sealed class SlidersRun : LeakScenarioRun
    {
        private SkUiSlider? _horizontal;
        private SkUiSlider? _vertical;
        private SkUiCoreSlider? _core;
        private SkUiProgressBar? _bar;
        private int _changes;
        private int _drags;

        public override View Build(LeakScenarioContext context)
        {
            _horizontal = new SkUiSlider { Maximum = 100, HeightRequest = 40, DragCompletedCommand = LeakCommands.Shared };
            _vertical = new SkUiSlider { Orientation = StackOrientation.Vertical, HeightRequest = 160, HorizontalOptions = LayoutOptions.Start };
            _horizontal.ValueChanged += (_, _) => _changes++;
            _vertical.ValueChanged += (_, _) => _changes++;
            _horizontal.DragCompleted += (_, _) => _drags++;
            _core = new SkUiCoreSlider();
            _core.SetHeight(40);
            _core.ValueChanged += (_, _) => _changes++;
            _bar = new SkUiProgressBar { HeightRequest = 8 };
            var indeterminate = new SkUiProgressBar { IsIndeterminate = true, HeightRequest = 8 };
            var coreBar = new SkUiCoreProgressBar();
            coreBar.SetIsIndeterminate(true).SetHeight(8);
            var coreStack = new SkUiCoreVerticalStackLayout().SetSpacing(8);
            coreStack.Add(_core);
            coreStack.Add(coreBar);
            var host = new SkUiCoreHost { HeightRequest = 60 };
            host.SetContent(coreStack);
            return Root(new SkUiVerticalStackLayout
            {
                Spacing = 12, Padding = new Thickness(12),
                Children = { _horizontal, _vertical, _bar, indeterminate, host }
            });
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.DragAsync(_horizontal!, 80, 0, durationMs: 200);
            await context.TapAsync(_horizontal!);
            await context.DragAsync(_vertical!, 0, -50, durationMs: 200);
            await context.DragAsync(_core!, 60, 0, durationMs: 200);
            await context.WaitForAsync(_bar!.ProgressTo(0.5, 200));
            _ = _bar.ProgressTo(1, 5000); // still animating when the page closes
            await context.WaitAsync(200);
            // A drag still in progress when the page closes.
            await context.DragAsync(_horizontal!, -40, 0, release: false);
        }

        public override string? CheckInteraction() =>
            _changes < 4 ? $"{_changes} slider value changes, expected at least 4."
            : _drags < 1 ? "No slider drag completed."
            : _bar!.Progress < 0.49 ? $"ProgressTo did not run (progress {_bar.Progress:F2})."
            : null;
    }

    private sealed class RangeSlidersRun : LeakScenarioRun
    {
        private SkUiRangeSlider? _range;
        private SkUiRangeSlider? _vertical;
        private SkUiCoreRangeSlider? _coreRange;
        private SkUiRating? _rating;
        private SkUiCoreRating? _coreRating;
        private int _changes;
        private int _drags;

        public override View Build(LeakScenarioContext context)
        {
            _range = new SkUiRangeSlider { Maximum = 100, RangeStart = 20, RangeEnd = 60, MinimumRange = 10, HeightRequest = 40 };
            _vertical = new SkUiRangeSlider
            {
                Orientation = StackOrientation.Vertical, IsRangeDraggable = true, RangeStart = 0.2, RangeEnd = 0.6, HeightRequest = 160,
                HorizontalOptions = LayoutOptions.Start
            };
            _range.RangeChanged += (_, _) => _changes++;
            _vertical.RangeChanged += (_, _) => _changes++;
            _range.DragCompleted += (_, _) => _drags++;
            _rating = new SkUiRating { Precision = SkUiRatingPrecision.Half, Shape = new Microsoft.Maui.Controls.Shapes.EllipseGeometry(new Point(5, 5), 5, 5), HorizontalOptions = LayoutOptions.Start };
            _rating.ValueChanged += (_, _) => _changes++;
            _coreRange = new SkUiCoreRangeSlider().SetRangeStart(0.2).SetRangeEnd(0.4);
            _coreRange.SetHeight(40);
            _coreRange.RangeChanged += (_, _) => _changes++;
            _coreRating = new SkUiCoreRating().SetPrecision(SkUiRatingPrecision.Exact);
            _coreRating.ValueChanged += (_, _) => _changes++;
            var coreStack = new SkUiCoreVerticalStackLayout().SetSpacing(8);
            coreStack.Add(_coreRange);
            coreStack.Add(_coreRating);
            var host = new SkUiCoreHost { HeightRequest = 80 };
            host.SetContent(coreStack);
            return Root(new SkUiVerticalStackLayout
            {
                Spacing = 12, Padding = new Thickness(12),
                Children = { _range, _vertical, _rating, host }
            });
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.TapAsync(_range!); // the middle: the nearer thumb
            await context.DragAsync(_range!, 120, 0, durationMs: 200);
            await context.DragAsync(_vertical!, 0, -30, durationMs: 200);
            await context.DragAsync(_coreRange!, 60, 0, durationMs: 200);
            await context.TapAsync(_rating!);
            await context.DragAsync(_rating!, 40, 0, durationMs: 200);
            await context.TapAsync(_coreRating!);
            // A drag still in progress when the page closes.
            await context.DragAsync(_vertical!, 0, 20, release: false);
        }

        public override string? CheckInteraction() =>
            _changes < 5 ? $"{_changes} range or rating changes, expected at least 5."
            : _drags < 1 ? "No range slider drag completed."
            : null;
    }

    private sealed class AutoCompleteRun : LeakScenarioRun
    {
        private static readonly string[] Cities = ["Basel", "Bern", "Geneva", "Lausanne", "Lugano", "Luzern", "Zug", "Zürich"];
        private static readonly BindingBase CityDisplay = new Binding(".");

        private SkUiAutoComplete? _list;
        private SkUiAutoComplete? _slow;
        private SkUiCoreAutoComplete? _core;
        private SkUiAutoComplete? _sheet;
        private int _chosen;

        /// <summary>A long-lived provider (a static method): its pending call must not keep the field alive.</summary>
        private static async Task<IReadOnlyList<object>> SearchAsync(string text, CancellationToken token)
        {
            await Task.Delay(400, token);
            return [.. Cities.Where(city => city.Contains(text, StringComparison.OrdinalIgnoreCase))];
        }

        public override View Build(LeakScenarioContext context)
        {
            _list = new SkUiAutoComplete { Placeholder = "City", ItemsSource = Cities, ItemDisplayBinding = CityDisplay, MaxSuggestions = 20 };
            _list.SuggestionChosen += (_, _) => _chosen++;
            _slow = new SkUiAutoComplete { Placeholder = "Search", SuggestionsProvider = SearchAsync, DebounceMilliseconds = 50 };
            _core = new SkUiCoreAutoComplete().SetItemsSource(Cities);
            _core.SuggestionChosen += (_, _) => _chosen++;
            var host = new SkUiCoreHost { HeightRequest = 48 };
            host.SetContent(_core);
            _sheet = new SkUiAutoComplete { Placeholder = "Sheet", ItemsSource = Cities, SuggestionsPresentation = SkUiAutoCompletePresentation.Sheet };
            _sheet.SuggestionChosen += (_, _) => _chosen++;
            return Root(new SkUiVerticalStackLayout { Spacing = 12, Padding = new Thickness(12), Children = { _list, host, _slow, _sheet } });
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            // The platform's text input attached once (the device run moves the focus off it at the end), then a tap focuses for typing.
            await context.FocusAsync(_slow!);
            await context.TapAsync(_list!);
            TextFieldsRun.Type(_list!, "lu");
            await context.SettleAsync();
            if (_list!.Dropdown.Popup is { } popup)
                await context.TapAsync(popup);
            await context.SettleAsync();
            TextFieldsRun.Type(_list, "qq");
            await context.SettleAsync();
            var focus = SkUiSemantics.RootOf(_list)?.FocusManager;
            _list.Text = string.Empty;
            focus?.KeyDown(SkUiKey.Down);
            focus?.KeyDown(SkUiKey.Down);
            focus?.KeyDown(SkUiKey.Down);
            await context.SettleAsync();
            focus?.KeyDown(SkUiKey.Escape);

            _core!.Focus();
            TextFieldsRun.Type(_core, "b");
            focus?.KeyDown(SkUiKey.Down);
            focus?.KeyDown(SkUiKey.Enter);
            await context.SettleAsync();

            // The sheet presentation: focusing opens the sheet, its own field is typed in, a row is chosen; then the Core twin's
            // sheet opens and is closed.
            _sheet!.Focus();
            await context.WaitAsync(400); // the sheet's opening motion
            if (_sheet.Sheet.Field is { } sheetField)
                TextFieldsRun.Type(sheetField, "ba");
            await context.SettleAsync();
            focus?.KeyDown(SkUiKey.Down);
            focus?.KeyDown(SkUiKey.Enter);
            await context.WaitAsync(400);
            _core.SetSuggestionsPresentation(SkUiAutoCompletePresentation.Sheet);
            _core.Focus();
            await context.WaitAsync(400);
            _core.SetIsOpen(false);
            await context.WaitAsync(400);

            // Closed with the SkUi list open and the provider's call pending.
            _slow!.Focus();
            TextFieldsRun.Type(_slow, "ge");
            await context.WaitAsync(100);
            _list.IsOpen = true;
            await context.SettleAsync();
        }

        public override string? CheckInteraction() => _chosen < 3 ? $"{_chosen} suggestions chosen, expected 3." : null;
    }

    // ---- Layouts ----------------------------------------------------------------------------------------------

    private sealed class GridSplittersRun : LeakScenarioRun
    {
        private SkUiGrid? _grid;
        private SkUiGridSplitter? _rows;
        private SkUiGridSplitter? _columns;
        private SkUiCoreGrid? _coreGrid;
        private SkUiCoreGridSplitter? _core;
        private SkUiDragger? _dragger;
        private SkUiBox? _box;
        private int _drags;

        public override View Build(LeakScenarioContext context)
        {
            _rows = new SkUiGridSplitter();
            _rows.DragCompleted += (_, _) => _drags++;
            _columns = new SkUiGridSplitter();
            _columns.DragCompleted += (_, _) => _drags++;
            var columns = new SkUiGrid { ColumnDefinitions = [new(new GridLength(80)), new(GridLength.Auto), new(GridLength.Star)] };
            columns.Add(Text("Left", 12));
            columns.Add(_columns, 1);
            columns.Add(Text("Right", 12), 2);
            SkUiGridSplitter.SetMinimumLength(columns.ColumnDefinitions[0], 40);
            _core = new SkUiCoreGridSplitter();
            // 1 DIP wide: its touch area and grip reach over the header cells, drawn unclipped.
            _core.SetShowsLine(true).SetWidth(1).SetHorizontalAlignment(LayoutAlignment.End);
            _core.DragCompleted += (_, _) => _drags++;
            _coreGrid = new SkUiCoreTable()
                .SetRowDefinitions([new(new SkUiCoreGridLength(32)), new(SkUiCoreGridLength.Star)])
                .SetColumnDefinitions([new(new SkUiCoreGridLength(120)) { MinWidth = 40 }, new(SkUiCoreGridLength.Star)])
                .SetColumnSeparatorColor(Colors.Gray)
                .Add(new SkUiCoreLabel().SetText("Name"), 0, 0)
                .Add(_core, 0, 0);
            var host = new SkUiCoreHost();
            host.SetContent(_coreGrid);
            _box = new SkUiBox { HeightRequest = 40, Color = LeakColors.Surface };
            _dragger = new SkUiDragger { DragAxis = SkUiPanAxis.Vertical };
            double start = 0;
            _dragger.DragStarted += (_, _) => start = _box.HeightRequest;
            _dragger.DragDelta += (_, args) => _box.HeightRequest = Math.Max(10, start + args.TotalY);
            _dragger.DragCompleted += (_, _) => _drags++;
            _grid = new SkUiGrid
            {
                RowDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Star), new(new GridLength(140)), new(GridLength.Auto), new(GridLength.Auto)]
            };
            _grid.Add(columns);
            _grid.Add(_rows, 0, 1);
            _grid.Add(Text("Below", 12), 0, 2);
            _grid.Add(host, 0, 3);
            _grid.Add(_box, 0, 4);
            _grid.Add(_dragger, 0, 5);
            return Root(_grid);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.DragAsync(_rows!, 0, 40, durationMs: 200);
            await context.DragAsync(_rows!, 0, -60, durationMs: 200);
            await context.DragAsync(_columns!, 50, 0, durationMs: 200);
            await context.DragAsync(_core!, 30, 0, durationMs: 200);
            await context.DragAsync(_dragger!, 0, 20, durationMs: 200);
            ((ISkUiKeyHandler)_rows!).OnKeyDown(new SkUiKeyEvent(SkUiKey.Down, SkUiKeyModifiers.None, false));
            await context.WaitAsync(50);
            // A drag still in progress when the page closes.
            await context.DragAsync(_rows!, 0, 30, release: false);
        }

        public override string? CheckInteraction() =>
            _drags < 5 ? $"{_drags} splitter and dragger drags completed, expected 5."
            : _grid!.RowDefinitions[0].Height.IsStar && _grid.RowDefinitions[2].Height.IsStar ? null
            : "The row splitter changed the kind of its star rows.";
    }

    private sealed class LayoutsRun : LeakScenarioRun
    {
        private SkUiContentView? _root;
        private SkUiGrid? _grid;
        private SkUiVerticalStackLayout? _stack;
        private SkUiHorizontalStackLayout? _row;
        private SkUiAbsoluteLayout? _absolute;
        private SkUiBorder? _border;
        private SkUiFlexLayout? _flex;
        private SkUiWrapLayout? _wrap;
        private SkUiHorizontalShrinkLayout? _shrink;
        private SkUiCoreWrapLayout? _coreWrap;
        private SkUiCoreHorizontalShrinkLayout? _coreShrink;
        private SkUiStackLayout? _turning;
        private SkUiCoreStackLayout? _coreTurning;

        public override View Build(LeakScenarioContext context)
        {
            _grid = new SkUiGrid { RowSpacing = 2, ColumnSpacing = 2 };
            _grid.ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(2, GridUnitType.Star))];
            _grid.RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)];
            for (var index = 0; index < 12; index++)
            {
                var cell = Text($"Cell {index}", 12);
                cell.Background = index % 2 == 0 ? LeakColors.Surface : LeakColors.SurfaceAlt;
                Grid.SetRow(cell, index / 3);
                Grid.SetColumn(cell, index % 3);
                _grid.Children.Add(cell);
            }
            _row = new SkUiHorizontalStackLayout { Spacing = 4 };
            for (var index = 0; index < 8; index++)
                _row.Children.Add(new SkUiBox { Color = LeakColors.Accent, WidthRequest = 24, HeightRequest = 24 });
            _absolute = new SkUiAbsoluteLayout { HeightRequest = 80 };
            for (var index = 0; index < 4; index++)
            {
                var box = new SkUiBox { Color = LeakColors.SampleB };
                SkUiAbsoluteLayout.SetLayoutBounds(box, new Rect(0.1 + index * 0.25, 0.5, 0.2, 0.6));
                SkUiAbsoluteLayout.SetLayoutFlags(box, AbsoluteLayoutFlags.All);
                _absolute.Children.Add(box);
            }
            _border = new SkUiBorder { Stroke = LeakColors.Accent, StrokeThickness = 2, CornerRadius = 8, Content = Text("Bordered content") };
            _flex = new SkUiFlexLayout { Wrap = FlexWrap.Wrap, JustifyContent = FlexJustify.SpaceBetween };
            for (var index = 0; index < 8; index++)
            {
                var chip = Text($"Flex {index}", 12);
                SkUiFlexLayout.SetGrow(chip, index % 2);
                _flex.Children.Add(chip);
            }
            _wrap = new SkUiWrapLayout { Spacing = 4, RowSpacing = 4 };
            for (var index = 0; index < 8; index++)
                _wrap.Children.Add(Text($"Wrap chip {index}", 12));
            _shrink = new SkUiHorizontalShrinkLayout { Spacing = 4 };
            _shrink.Children.Add(new SkUiBox { Color = LeakColors.Accent, WidthRequest = 24, HeightRequest = 24 });
            for (var index = 0; index < 3; index++)
            {
                var label = Text($"A shrinkable label that is too long for the row {index}", 12);
                label.LineBreakMode = LineBreakMode.TailTruncation;
                SkUiShrinkLayout.SetShrink(label, SkUiShrinkFactor.Auto);
                _shrink.Children.Add(label);
            }
            _coreWrap = new SkUiCoreWrapLayout().SetSpacing(4).SetRowSpacing(4);
            for (var index = 0; index < 6; index++)
                _coreWrap.Add(new SkUiCoreLabel().SetText($"Core chip {index}").SetFontSize(12));
            _coreShrink = new SkUiCoreHorizontalShrinkLayout();
            for (var index = 0; index < 3; index++)
                _coreShrink.Add(new SkUiCoreLabel().SetText($"A Core shrinkable label that is too long {index}").SetFontSize(12)
                    .SetLineBreakMode(LineBreakMode.TailTruncation), index > 0 ? SkUiShrinkFactor.Auto : SkUiShrinkFactor.None);
            _turning = new SkUiStackLayout { Spacing = 4 };
            _coreTurning = new SkUiCoreStackLayout().SetSpacing(4);
            for (var index = 0; index < 3; index++)
            {
                _turning.Children.Add(Text($"Stack {index}", 12));
                _coreTurning.Add(new SkUiCoreLabel().SetText($"Core stack {index}").SetFontSize(12));
            }
            var core = new SkUiCoreVerticalStackLayout().SetSpacing(4).Add(_coreWrap).Add(_coreShrink).Add(_coreTurning);
            _stack = new SkUiVerticalStackLayout
            {
                Spacing = 8, Padding = new Thickness(12),
                Children = { _grid, _row, _absolute, _border, _flex, _wrap, _shrink, _turning, new SkUiCoreHost().SetContent(core) }
            };
            return _root = Root(_stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            foreach (var width in new[] { 360.0, 280, 420, -1 })
            {
                _root!.WidthRequest = width;
                await context.SettleAsync();
            }
            // Add and remove children: the removed ones must go while the layout lives on.
            for (var round = 0; round < 2; round++)
            {
                var added = Enumerable.Range(0, 10).Select(index => Text($"Added {round}.{index}", 12)).ToList();
                foreach (var child in added)
                    _stack!.Children.Add(child);
                await context.SettleAsync();
                foreach (var child in added)
                {
                    _stack!.Children.Remove(child);
                    context.TrackDetached(child);
                }
                await context.SettleAsync();
            }
            // Reorder, hide, change spacing and definitions.
            var first = _row!.Children[0];
            _row.Children.RemoveAt(0);
            _row.Children.Add(first);
            ((SkUiView)_row.Children[2]).IsVisible = false;
            _row.Spacing = 10;
            // Stacks that change direction: laid out again with the other layout manager.
            _turning!.Orientation = StackOrientation.Horizontal;
            _coreTurning!.SetOrientation(StackOrientation.Horizontal);
            _grid!.ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)];
            _grid.RowSpacing = 6;
            await context.SettleAsync();
            var removedCell = (SkUiView)_grid.Children[^1];
            _grid.Children.Remove(removedCell);
            context.TrackDetached(removedCell);
            var oldContent = _border!.Content!;
            _border.Content = Text("Replaced content");
            context.TrackDetached(oldContent);
            _stack!.Padding = new Thickness(20);
            await context.SettleAsync();
            // Flex / wrap / shrink: removed children must not stay in the layouts' own per-child state.
            var flexChild = (SkUiView)_flex!.Children[1];
            _flex.Children.Remove(flexChild);
            context.TrackDetached(flexChild);
            FlexLayout.SetOrder((BindableObject)_flex.Children[0], 3);
            _flex.Direction = FlexDirection.Column;
            var wrapChild = (SkUiView)_wrap!.Children[0];
            _wrap.Children.RemoveAt(0);
            _wrap.Children.Add(wrapChild);
            var wrapRemoved = (SkUiView)_wrap.Children[2];
            _wrap.Children.Remove(wrapRemoved);
            context.TrackDetached(wrapRemoved);
            var shrinkRemoved = (SkUiView)_shrink!.Children[^1];
            _shrink.Children.Remove(shrinkRemoved);
            context.TrackDetached(shrinkRemoved);
            SkUiShrinkLayout.SetShrink((BindableObject)_shrink.Children[1], SkUiShrinkFactor.None);
            var coreWrapRemoved = _coreWrap!.Children[^1];
            _coreWrap.Remove(coreWrapRemoved);
            context.TrackDetached(coreWrapRemoved);
            var coreShrinkRemoved = _coreShrink!.Children[^1];
            _coreShrink.Remove(coreShrinkRemoved);
            context.TrackDetached(coreShrinkRemoved);
            await context.SettleAsync();
        }

        public override string? CheckInteraction()
        {
            if (_stack!.Children.Count != 9)
                return $"The stack has {_stack.Children.Count} children after adding and removing, expected 9.";
            if (_turning!.Orientation != StackOrientation.Horizontal || _coreTurning!.Orientation != StackOrientation.Horizontal
                || _turning.Children[1].Frame.X <= 0 || _coreTurning.Children[1].Frame.X <= 0)
                return "The stacks did not turn horizontal.";
            if (_flex!.Children.Count != 7 || _wrap!.Children.Count != 7 || _shrink!.Children.Count != 3
                || _coreWrap!.Children.Count != 5 || _coreShrink!.Children.Count != 2)
                return "The flex / wrap / shrink changes were not applied.";
            // Width, not height: text measures empty on hosts without fonts (Linux CI), so label-only layouts are 0 tall.
            if (_flex.Width <= 0 || _wrap.Width <= 0 || _shrink.Width <= 0 || _coreWrap.Frame.Width <= 0 || _coreShrink.Frame.Width <= 0)
                return "The flex / wrap / shrink layouts were not laid out.";
            if (_grid!.Children.Count != 11 || _grid.ColumnDefinitions.Count != 3 || _grid.ColumnDefinitions[2].Width != GridLength.Auto)
                return "The grid changes were not applied.";
            if (_border!.Content is not SkUiLabel { Text: "Replaced content" })
                return "The border content was not replaced.";
            return _stack.Width > 0 && _stack.Height > 0 && _row!.Children[^1] is SkUiBox { Width: > 0 } ? null : "The layouts were not laid out.";
        }
    }

    // ---- Scrolling --------------------------------------------------------------------------------------------

    private sealed class BindableLayoutRun : LeakScenarioRun
    {
        private readonly ObservableCollection<string> _rows = [];
        private SkUiWrapLayout? _chips;
        private SkUiVerticalStackLayout? _list;
        private string? _problem;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 6; index++)
                LeakItems.Shared.Add($"Chip {index}");
            _chips = new SkUiWrapLayout { Spacing = 4, RowSpacing = 4 };
            BindableLayout.SetItemTemplate(_chips, new DataTemplate(() =>
            {
                var chip = Text("", 12);
                chip.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
                return chip;
            }));
            BindableLayout.SetItemsSource(_chips, LeakItems.Shared);
            _list = new SkUiVerticalStackLayout { Spacing = 2 };
            BindableLayout.SetItemTemplateSelector(_list, new RowTemplateSelector());
            BindableLayout.SetEmptyView(_list, Text("Nothing here"));
            BindableLayout.SetItemsSource(_list, _rows);
            return Root(new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12), Children = { _chips, _list } });
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            // Removed item views must go while the layouts and the long-lived collection live on.
            void Removed(SkUiLayout layout, int index) => context.TrackDetached(layout.Children[index], $"item {index} of {layout.GetType().Name}");
            for (var round = 0; round < 2; round++)
            {
                for (var index = 0; index < 4; index++)
                    LeakItems.Shared.Add($"Added {round}.{index}");
                LeakItems.Shared.Insert(1, $"Inserted {round}");
                await context.SettleAsync();
                Removed(_chips!, 1);
                LeakItems.Shared.RemoveAt(1);
                LeakItems.Shared.Move(0, 3);
                LeakItems.Shared[2] = $"Replaced {round}"; // same template: the view is reused
                for (var index = 0; index < 3; index++)
                    _rows.Add(index % 2 == 0 ? $"Row {round}.{index}" : $"Accent {round}.{index}");
                await context.SettleAsync();
                foreach (var child in _list!.Children)
                    context.TrackDetached(child, "row before clear");
                _rows.Clear();
                await context.SettleAsync();
                if (_list.Children.Count != 1 || BindableLayout.GetEmptyView(_list) != _list.Children[0])
                    _problem = "the empty view was not shown after the rows were cleared";
            }
            // A new source reuses the first views (same template) and removes the rest.
            for (var index = 2; index < _chips!.Children.Count; index++)
                Removed(_chips, index);
            BindableLayout.SetItemsSource(_chips, new[] { "Swapped A", "Swapped B" });
            _rows.Add("Row after empty");
            await context.SettleAsync();
            if (_chips.Children.Count != 2 || ((SkUiLabel)_chips.Children[1]).Text != "Swapped B")
                _problem ??= "swapping the items source did not regenerate the chips";
        }

        public override string? CheckInteraction() => _problem;

        private sealed class RowTemplateSelector : DataTemplateSelector
        {
            private readonly DataTemplate _plain = Template(LeakColors.Surface);
            private readonly DataTemplate _accent = Template(LeakColors.SurfaceAlt);

            private static DataTemplate Template(Color background) => new(() =>
            {
                var row = Text("", 12);
                row.Background = background;
                row.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
                return row;
            });

            protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
                item is string text && text.StartsWith("Accent", StringComparison.Ordinal) ? _accent : _plain;
        }
    }

    private sealed class ShimmersRun : LeakScenarioRun
    {
        private SkUiShimmer? _shimmer;
        private SkUiShimmer? _bones;
        private SkUiCoreShimmer? _core;
        private SkUiShimmer? _fromContent;
        private SkUiCoreShimmer? _coreFromContent;
        private SkUiLabel? _kept;
        private SkUiCollectionView? _list;

        // Long-lived, shared by every run (and frozen by the first one).
        private static readonly SkUiViewAnimation ShimmerFade = SkUiViewAnimation.FadeOut(120, Easing.CubicInOut);
        private static readonly LeakLoading Loading = new();
        private static readonly System.Collections.ObjectModel.ObservableCollection<string> EmptyPeople = [];

        private static SkUiCoreHost Bones() => new SkUiCoreHost().SetContent(new SkUiCoreHorizontalStackLayout { Spacing = 8 }
            .Add(new SkUiCoreBox { Color = Colors.Black, CornerRadius = 12, Width = 24, Height = 24 })
            .Add(new SkUiCoreBox { Color = Colors.Black, CornerRadius = 4, Width = 120, Height = 10, VerticalAlignment = LayoutAlignment.Center }));

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 60; index++)
                LeakItems.Shared.Add($"Row {index}");
            _shimmer = context.Track(new SkUiShimmer
            {
                SkeletonContent = Bones(), Content = Text("Loaded"), WaveRegion = SkUiShimmerWaveRegion.Surface,
                BeforeStateChangeAnimation = ShimmerFade
            }, "shimmer");
            var boneRow = new SkUiHorizontalStackLayout { Spacing = 8 };
            boneRow.Children.Add(context.Track(new SkUiShimmerBone { WidthRequest = 24, HeightRequest = 24, CornerRadius = 12 }, "bone"));
            boneRow.Children.Add(new SkUiCoreHost().SetContent(new SkUiCoreShimmerBone { Width = 120, Height = 10, CornerRadius = 4, VerticalAlignment = LayoutAlignment.Center }));
            _bones = context.Track(new SkUiShimmer
            {
                Mode = SkUiShimmerMode.Bones, Content = Text("Bones loaded"),
                SkeletonContent = new SkUiBorder { Stroke = Colors.Gray, StrokeThickness = 1, Padding = new Thickness(8), Content = boneRow }
            }, "bones shimmer");
            _core = new SkUiCoreShimmer
            {
                SkeletonContent = new SkUiCoreBox { Color = Colors.Black, CornerRadius = 4, Height = 16 },
                Content = new SkUiCoreLabel().SetText("Core loaded"), BeforeStateChangeAnimation = ShimmerFade
            };
            _kept = Text("Title");
            SkUiShimmer.SetSkeleton(_kept, SkUiSkeleton.Keep);
            var card = new SkUiBorder
            {
                Stroke = Colors.Gray, StrokeThickness = 1, Padding = new Thickness(8),
                Content = new SkUiVerticalStackLayout { Children = { Text("Name"), Text(string.Empty), new SkUiButton { Text = "Open", Command = LeakCommands.Shared } } }
            };
            var placeholders = context.Track(new SkUiCollectionView
            {
                ItemsSource = EmptyPeople, HeightRequest = 120, ItemTemplate = new DataTemplate(() => context.Track(Text(string.Empty), "placeholder row"))
            }, "placeholder list");
            _fromContent = context.Track(new SkUiShimmer { Content = new SkUiVerticalStackLayout { Children = { _kept, card, placeholders } } }, "content skeleton");
            _coreFromContent = new SkUiCoreShimmer().SetContent(new SkUiCoreVerticalStackLayout()
                .Add(new SkUiCoreLabel().SetText("Core name")).Add(new SkUiCoreLabel()).Add(new SkUiCoreSwitch()));
            _list = context.Track(new SkUiCollectionView
            {
                ItemsSource = LeakItems.Shared,
                HeightRequest = 200,
                ItemTemplate = new DataTemplate(() =>
                {
                    var row = context.Track(new SkUiShimmer { SkeletonContent = Bones(), Content = Text("row"), HeightRequest = 36, WaveRegion = SkUiShimmerWaveRegion.Surface }, "shimmer row");
                    row.SetBinding(SkUiShimmer.IsLoadingProperty, new Binding(nameof(LeakLoading.IsLoading), source: Loading));
                    return row;
                })
            }, "shimmer list");
            return Root(new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12), Children = { _shimmer, _bones, new SkUiCoreHost().SetContent(_core), _fromContent, new SkUiCoreHost().SetContent(_coreFromContent), _list } });
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.WaitAsync(200); // the waves run
            _shimmer!.IsLoading = false;
            _core!.IsLoading = false;
            for (var wait = 0; wait < 60 && (_shimmer.IsSwitching || _core.IsSwitching); wait++)
                await context.SettleAsync();
            _shimmer.IsLoading = true;
            _core.IsLoading = true;
            foreach (var effect in new[] { SkUiShimmerEffect.Pulse, SkUiShimmerEffect.Color, SkUiShimmerEffect.None, SkUiShimmerEffect.Wave })
            {
                _shimmer.Effect = effect;
                _bones!.Effect = effect;
                await context.SettleAsync();
            }
            _bones!.Mode = SkUiShimmerMode.Silhouette;
            await context.SettleAsync();
            _bones.Mode = SkUiShimmerMode.Bones;
            _bones.IsLoading = false;
            await context.SettleAsync();
            _bones.IsLoading = true;
            _fromContent!.Mode = SkUiShimmerMode.Bones;
            _coreFromContent!.Mode = SkUiShimmerMode.Bones;
            await context.SettleAsync();
            SkUiShimmer.SetSkeleton(_kept!, SkUiSkeleton.Hidden);
            _fromContent.IsLoading = false;
            _coreFromContent.IsLoading = false;
            await context.SettleAsync();
            _fromContent.IsLoading = true;
            _coreFromContent.IsLoading = true;
            await context.DragAsync(_list!, 0, -300, durationMs: 80); // fling: rows recycle, shimmering
            await context.WaitAsync(200); // closed while shimmering
        }
    }

    /// <summary>
    /// A long-lived loading flag the shimmer rows bind to (a page's view model that outlives its pages). Not changed during
    /// runs: headless runs have no dispatcher for bindings to react on.
    /// </summary>
    private sealed class LeakLoading
    {
        public bool IsLoading => true;
    }

    private sealed class StatesRun : LeakScenarioRun
    {
        private SkUiGrid? _grid;
        private SkUiVerticalStackLayout? _stack;
        private string? _problem;

        // Long-lived, shared by every run (and frozen by the first one).
        private static readonly SkUiViewAnimation StatesSlideIn = new([new(SkUiAnimatableProperty.TranslationY, from: 20), new(SkUiAnimatableProperty.Opacity, from: 0)], 160, Easing.CubicOut);

        private static T State<T>(T view, string key) where T : SkUiView
        {
            SkUiStateView.SetStateKey(view, key);
            return view;
        }

        public override View Build(LeakScenarioContext context)
        {
            _grid = new SkUiGrid { RowDefinitions = [new RowDefinition(40), new RowDefinition(40)], ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)] };
            for (var index = 0; index < 4; index++)
            {
                var cell = Text($"Cell {index}", 12);
                Grid.SetRow(cell, index / 2);
                Grid.SetColumn(cell, index % 2);
                _grid.Children.Add(cell);
            }
            var views = SkUiStateContainer.GetStateViews(_grid);
            views.Add(State(new SkUiActivityIndicator { IsRunning = true, HeightRequest = 32, WidthRequest = 32 }, "Loading"));
            views.Add(State(new SkUiButton { Text = "Retry", Command = LeakCommands.Shared }, "Error"));
            views.Add(State(Text("Nothing here"), "Empty"));
            _stack = new SkUiVerticalStackLayout { Spacing = 4, Children = { Text("Row A"), Text("Row B") } };
            SkUiStateContainer.GetStateViews(_stack).Add(State(Text("Loading rows"), "Loading"));
            return Root(new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12), Children = { _grid, _stack } });
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            foreach (var state in new[] { "Loading", "Error", "Empty", null, "Error" })
            {
                SkUiStateContainer.SetCurrentState(_grid!, state);
                await context.SettleAsync();
            }
            await context.TapAsync(SkUiStateContainer.GetStateViews(_grid!)[1]);
            var fade = SkUiStateContainer.ChangeStateWithAnimation(_grid!, "Loading");
            try
            {
                SkUiStateContainer.SetCurrentState(_grid!, "Empty");
                _problem = "a state change was accepted while an animated one ran";
            }
            catch (SkUiStateContainerException)
            {
            }
            await context.WaitForAsync(fade);
            await context.WaitForAsync(SkUiStateContainer.ChangeStateWithAnimation(_stack!, "Loading"));
            await context.WaitForAsync(SkUiStateContainer.ChangeStateWithAnimation(_stack!, null));
            // Hidden state views that are removed must go while the layout lives on. (Edit the list: a list set with
            // SetStateViews replaces the default one, which MAUI keeps with the layout.)
            var stackStates = SkUiStateContainer.GetStateViews(_stack!);
            foreach (var view in stackStates)
                context.TrackDetached(view, $"removed state view {SkUiStateView.GetStateKey(view)}");
            stackStates.Clear();
            stackStates.Add(State(Text("New loading"), "Loading"));
            SkUiStateContainer.SetCurrentState(_stack!, "Loading");
            await context.SettleAsync();
            // Automatic state change animations, retargeted while running and left running at close.
            SkUiStateContainer.SetBeforeStateChangeAnimation(_stack!, SkUiViewAnimation.FadeOut(120));
            SkUiStateContainer.SetAfterStateChangeAnimation(_stack!, StatesSlideIn);
            SkUiStateContainer.SetCurrentState(_stack!, null);
            SkUiStateContainer.SetCurrentState(_stack!, "Loading");
            SkUiStateContainer.SetCurrentState(_stack!, null);
            for (var wait = 0; wait < 60 && !SkUiStateContainer.GetCanStateChange(_stack!); wait++)
                await context.SettleAsync();
            if (SkUiStateContainer.GetCurrentState(_stack!) is not null || _stack!.Children.Count != 2)
                _problem ??= "the stack did not end with its own children after automatic changes";
            SkUiStateContainer.SetCurrentState(_stack!, "Loading");
            if (SkUiStateContainer.GetCurrentState(_grid!) != "Loading" || _grid!.Children.Count != 1)
                _problem ??= "the grid did not end in the loading state";
        }

        public override string? CheckInteraction() => _problem;
    }

    private sealed class DeferredRun : LeakScenarioRun
    {
        private readonly List<SkUiVerticalStackLayout> _tabs = [];
        private readonly List<SkUiContentView> _sections = [];
        private string? _problem;

        // Long-lived, shared by every run (and frozen by the first one).
        private static readonly SkUiViewAnimation SectionFadeIn = SkUiViewAnimation.FadeIn(150);

        public override View Build(LeakScenarioContext context)
        {
            var host = new SkUiGrid();
            for (var tab = 0; tab < 3; tab++)
            {
                var pane = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12), IsVisible = tab == 0 };
                for (var index = 0; index < 4; index++)
                {
                    var label = $"Tab {tab} section {index}";
                    var section = new SkUiContentView
                    {
                        ContentLoading = SkUiContentLoading.WhenShown,
                        HeightRequest = 90,
                        ContentLoadingDelay = index % 2 == 1 ? TimeSpan.FromMilliseconds(120) : TimeSpan.Zero,
                        ContentLoadedAnimation = index % 2 == 0 ? SectionFadeIn : null
                    };
                    if (index % 2 == 0)
                        section.Content = new SkUiBorder { Stroke = LeakColors.Accent, StrokeThickness = 1, Content = Text(label) };
                    else
                        section.ContentTemplate = new DataTemplate(() => new SkUiVerticalStackLayout
                        {
                            Children = { Text(label), new SkUiButton { Text = "Open", Command = LeakCommands.Shared, CommandParameter = label } }
                        });
                    _sections.Add(section);
                    pane.Children.Add(section);
                }
                _tabs.Add(pane);
                host.Children.Add(pane);
            }
            return Root(host);
        }

        private void Show(int tab)
        {
            for (var index = 0; index < _tabs.Count; index++)
                _tabs[index].IsVisible = index == tab;
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.SettleAsync();
            await context.WaitAsync(200); // the first tab's delays elapse
            Show(1);
            await context.SettleAsync(); // passed through: tab 1's delayed sections never load
            // A waiting section (in the tab never shown) must go once removed, with its IsShownChanged handler.
            var waiting = _tabs[2].Children[0] as SkUiContentView;
            if (waiting is null || waiting.IsContentLoaded)
            {
                _problem = "a section of a tab never shown loaded";
                return;
            }
            _sections.Remove(waiting);
            _tabs[2].Children.Remove(waiting);
            context.TrackDetached(waiting, "removed waiting section");
            context.TrackDetached(waiting.Content!, "removed waiting section's content");
            Show(0); // closed with tab 1's delay timers pending
        }

        public override string? CheckInteraction()
        {
            if (_problem is not null)
                return _problem;
            if (!_sections.Take(4).All(section => section.IsContentLoaded))
                return "the shown tab's sections did not all load";
            return _sections.Skip(8).Any(section => section.IsContentLoaded) ? "a section of a tab never shown loaded" : null;
        }
    }

    private sealed class AlternateRun : LeakScenarioRun
    {
        private readonly List<SkUiAlternateContentView> _cards = [];
        private string? _problem;

        // Long-lived, shared by every run (and frozen by the first one).
        private static readonly SkUiViewAnimation CardOut = SkUiViewAnimation.FadeOut(100);
        private static readonly SkUiViewAnimation CardIn = new([new(SkUiAnimatableProperty.TranslationY, from: 16), new(SkUiAnimatableProperty.Opacity, from: 0)], 140, Easing.CubicOut);

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            for (var index = 0; index < 4; index++)
            {
                var label = $"Card {index}";
                var card = new SkUiAlternateContentView
                {
                    HeightRequest = 70,
                    ShowsAlternate = false,
                    Content = new SkUiBorder { Stroke = LeakColors.Accent, StrokeThickness = 1, Content = Text(label) },
                    AlternateContentTemplate = new DataTemplate(() => new SkUiHorizontalStackLayout
                    {
                        Children = { Text($"Editing {label}"), new SkUiButton { Text = "Save", Command = LeakCommands.Shared, CommandParameter = label } }
                    }),
                    BeforeStateChangeAnimation = index % 2 == 0 ? CardOut : null,
                    AfterStateChangeAnimation = index % 2 == 0 ? CardIn : null
                };
                _cards.Add(card);
                stack.Children.Add(card);
            }
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.SettleAsync();
            foreach (var card in _cards)
                card.ShowsAlternate = true;
            _cards[0].ShowsAlternate = null; // retargeted while switching
            _cards[0].ShowsAlternate = true;
            for (var wait = 0; wait < 60 && _cards.Any(card => card.IsSwitching); wait++)
                await context.SettleAsync();
            if (_cards.Any(card => card.AlternateContent is null || ((Element)card.AlternateContent).Parent != card))
                _problem = "a card does not show its alternate content after switching";
            await context.TapAsync(((SkUiHorizontalStackLayout)_cards[1].AlternateContent!).Children[1]);

            // An alternate replaced while hidden must go while the card lives on.
            _cards[2].ShowsAlternate = false;
            for (var wait = 0; wait < 60 && _cards[2].IsSwitching; wait++)
                await context.SettleAsync(); // a running switch holds the view it animates until it ends
            var replaced = _cards[2].AlternateContent!;
            _cards[2].AlternateContent = Text("Replaced");
            context.TrackDetached(replaced, "replaced alternate content");
            await context.SettleAsync();
            _cards[0].ShowsAlternate = false; // closed mid-switch
        }

        public override string? CheckInteraction() => _problem;
    }

    private sealed class ExpanderRun : LeakScenarioRun
    {
        private readonly List<SkUiExpander> _sections = [];
        private string? _problem;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            for (var index = 0; index < 4; index++)
            {
                var label = $"Section {index}";
                var section = new SkUiExpander
                {
                    Header = new SkUiBorder { Stroke = LeakColors.Accent, StrokeThickness = 1, Padding = new Thickness(8), Content = Text(label) },
                    AnimationLength = index == 3 ? 0u : 120u,
                    Direction = index == 3 ? SkUiExpandDirection.Up : SkUiExpandDirection.Down,
                    LazyContentExpansion = index is 1 or 2,
                    Command = LeakCommands.Shared,
                    CommandParameter = label
                };
                switch (index)
                {
                    case 1:
                        section.ContentTemplate = new DataTemplate(() => new SkUiHorizontalStackLayout
                        {
                            Children = { Text($"{label} details"), new SkUiButton { Text = "Open", Command = LeakCommands.Shared, CommandParameter = label } }
                        });
                        break;
                    case 2:
                        section.Content = new SkUiMauiContentView { HeightRequest = 44, Content = new Entry { Placeholder = label } };
                        break;
                    default:
                        section.Content = new SkUiVerticalStackLayout { Children = { Text($"{label} line 1"), Text($"{label} line 2") } };
                        break;
                }
                _sections.Add(section);
                stack.Children.Add(section);
            }
            return Root(new SkUiScrollView { Content = stack });
        }

        private async Task SettleAnimationsAsync(LeakScenarioContext context)
        {
            for (var wait = 0; wait < 60 && _sections.Any(section => section.IsAnimating); wait++)
                await context.SettleAsync();
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.SettleAsync();
            foreach (var section in _sections)
                await context.TapAsync(section.Header!);
            _sections[0].IsExpanded = false; // reversed mid-animation
            _sections[0].IsExpanded = true;
            await SettleAnimationsAsync(context);
            if (_sections.Any(section => !section.IsExpanded || section.Content is not Element { Parent: not null }))
                _problem = "a section does not show its content after expanding";
            else
                await context.TapAsync(((SkUiHorizontalStackLayout)_sections[1].Content!).Children[1]);

            // Collapsed: lazy content leaves the tree, and replaced content must go while the section lives on.
            await context.TapAsync(_sections[2].Header!);
            await context.TapAsync(_sections[3].Header!);
            await SettleAnimationsAsync(context);
            if (_sections[2].Content is Element { Parent: not null })
                _problem ??= "lazy content stayed in the tree after collapsing";
            var replaced = _sections[3].Content!;
            _sections[3].Content = Text("Replaced");
            context.TrackDetached(replaced, "replaced expander content");
            await context.SettleAsync();
            _sections[0].IsExpanded = false; // closed mid-collapse
        }

        public override string? CheckInteraction() => _problem;
    }

    private sealed class SwipeRun : LeakScenarioRun
    {
        private SkUiCollectionView? _list;
        private int _invoked;
        private int _swipes;
        private string? _problem;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 200; index++)
                LeakItems.Shared.Add($"Message {index}");
            _list = context.Track(new SkUiCollectionView
            {
                ItemsSource = LeakItems.Shared,
                ItemTemplate = new DataTemplate(() =>
                {
                    var label = Text("", 13);
                    label.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
                    var delete = new SwipeItem { Text = "Delete", BackgroundColor = LeakColors.Accent, Command = LeakCommands.Shared };
                    delete.Invoked += OnDeleteInvoked;
                    var mute = new SkUiSwipeItemView { Command = LeakCommands.Shared, Content = Text("Mute", 13) };
                    mute.Invoked += OnInvoked;
                    var row = context.Track(new SkUiSwipeView
                    {
                        HeightRequest = 52,
                        Content = new SkUiContentView { Background = Colors.White, Content = label },
                        LeftItems = context.LongLived(LeakSwipeItems.Shared), // long-lived: must not keep rows alive
                        RightItems = [mute, delete]
                    }, "swipe row");
                    row.SwipeEnded += OnSwipeEnded;
                    return row;
                })
            }, "collection view");
            return Root(_list);
        }

        private void OnInvoked(object? sender, EventArgs e) => _invoked++;

        private void OnSwipeEnded(object? sender, SwipeEndedEventArgs e) => _swipes++;

        private void OnDeleteInvoked(object? sender, EventArgs e)
        {
            _invoked++;
            if (((Element)sender!).Parent?.Parent is SkUiSwipeView { BindingContext: string message })
                LeakItems.Shared.Remove(message);
        }

        private SkUiSwipeView Row(int index) => (SkUiSwipeView)_list!.GetRealizedView(index)!;

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var list = _list!;
            await context.SettleAsync();
            // Swiped open, then a drawn item view tapped (closes).
            await context.DragAsync(Row(1), -220, 0, durationMs: 300);
            if (!Row(1).IsOpen)
                _problem = "a swipe did not open the row";
            await context.TapAsync(Row(1).RightItems[0]);
            // Shared items on the left: swiped open and closed by a tap on the content.
            await context.DragAsync(Row(2), 220, 0, durationMs: 300);
            await context.TapAsync(Row(2).Content!);
            // Opened by code, then the list flung: scrolling closes it.
            var opened = Row(3);
            opened.Open(OpenSwipeItem.RightItems);
            await context.WaitAsync(300);
            await context.DragAsync(list, 0, -300, durationMs: 80);
            await context.WaitAsync(400);
            if (opened.IsOpen)
                _problem ??= "a row stayed open while the list scrolled";
            await context.WaitForAsync(list.ScrollToIndex(0, ScrollToPosition.Start, animated: false));
            await context.SettleAsync();
            // Execute mode: a full swipe invokes the first item; then a row open while its item is replaced (recycled).
            Row(4).RightItems.Mode = SwipeMode.Execute;
            // Execute swipe items share the row's width, so the threshold grows with it: swiped across most of the row.
            await context.DragAsync(Row(4), -Row(4).Width * 0.9, 0, durationMs: 300);
            Row(5).Open(OpenSwipeItem.RightItems, animated: false);
            LeakItems.Shared[5] = "Replaced";
            await context.SettleAsync();
            // The delete item removes its row.
            Row(6).Open(OpenSwipeItem.RightItems, animated: false);
            await context.SettleAsync();
            ((Microsoft.Maui.ISwipeItem)Row(6).RightItems[1]).OnInvoked();
            await context.SettleAsync();
            await context.DragAsync(Row(2), -150, 0, durationMs: 300, release: false); // closes mid-swipe
        }

        public override string? CheckInteraction() =>
            _problem ?? (_invoked >= 3 && _swipes >= 3 ? null : $"Items invoked {_invoked} times, {_swipes} swipes ended.");
    }

    private sealed class ScrollEffectsRun : LeakScenarioRun
    {
        private SkUiCollectionView? _list;
        private SkUiScrollReveal? _reveal;

        public override View Build(LeakScenarioContext context)
        {
            var items = Enumerable.Range(0, 60).Select(index => $"Row {index}").ToList();
            _reveal = new SkUiScrollReveal { Response = SkUiScrollRevealResponse.Triggered };
            var header = new SkUiBox { Color = LeakColors.SurfaceAlt, HeightRequest = 120 };
            header.AddScrollEffect(new SkUiScrollEffect(SkUiScrollEffectProperty.ClipHeight, 0, 64, 120, 56) { Reveal = new SkUiScrollReveal() });
            var footer = new SkUiBox { Color = LeakColors.Surface, HeightRequest = 48 };
            footer.AddScrollEffect(SkUiScrollEffect.HideOnScroll(_reveal, 48));
            _list = new SkUiCollectionView
            {
                ItemsSource = items, IsStickyHeader = true, IsStickyFooter = true, Header = header, Footer = footer,
                ItemTemplate = new DataTemplate(() =>
                {
                    var row = new SkUiLabel { HeightRequest = 44, TextColor = LeakColors.Ink };
                    row.SetBinding(SkUiLabel.TextProperty, ".");
                    return row;
                })
            };
            var hero = new SkUiBox { Color = LeakColors.Accent, HeightRequest = 160, VerticalOptions = LayoutOptions.Start };
            hero.AddScrollEffects(SkUiScrollEffect.CollapseTo(160, 60).SetSource(_list), SkUiScrollEffect.Parallax(0.5).SetSource(_list));
            var title = new SkUiLabel { Text = "Title", VerticalOptions = LayoutOptions.Start, TextColor = LeakColors.Ink };
            title.AddScrollEffect(SkUiScrollEffect.FadeIn(40, 100).SetSource(_list));
            var button = new SkUiButton { Text = "+", WidthRequest = 56, HeightRequest = 56, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End, Margin = new Thickness(16) };
            button.AddScrollEffects(SkUiScrollEffect.HideOnScroll(_reveal, 88), new SkUiScrollEffect { Property = SkUiScrollEffectProperty.Opacity, From = 1, To = 0, Reveal = _reveal });
            var core = new SkUiCoreBox().SetColor(LeakColors.Accent).SetWidth(40).SetHeight(40);
            core.AddScrollEffect(new SkUiScrollEffect(SkUiScrollEffectProperty.Opacity, 0, 200, 1, 0.2) { Source = _list });
            var coreHost = new SkUiCoreHost { HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End }.SetContent(core);
            var grid = new SkUiGrid();
            _list.ViewportInsets = new Thickness(0, 160, 0, 0);
            grid.Children.Add(_list);
            grid.Children.Add(hero);
            grid.Children.Add(title);
            grid.Children.Add(button);
            grid.Children.Add(coreHost);
            return Root(grid);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.DragAsync(_list!, 0, -200, durationMs: 400);
            await context.DragAsync(_list!, 0, 120, durationMs: 300);
            _reveal!.Hide();
            await context.WaitAsync(250);
            _reveal.Show();
            await context.WaitAsync(250);
            await context.DragAsync(_list!, 0, -300, durationMs: 80); // fling: closed while it runs
        }
    }

    private sealed class ScrollRun : LeakScenarioRun
    {
        private SkUiScrollView? _scroll;
        private SkUiScrollView? _carousel;
        private int _scrolls;
        private int _carouselScrolls;

        public override View Build(LeakScenarioContext context)
        {
            var rows = new SkUiVerticalStackLayout { Spacing = 4, Padding = new Thickness(8) };
            var cards = new SkUiHorizontalStackLayout { Spacing = 8, Padding = new Thickness(8) };
            for (var index = 0; index < 30; index++)
                cards.Children.Add(new SkUiButton { Text = $"Card {index}", WidthRequest = 110, HeightRequest = 70, FontSize = 13 });
            _carousel = new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, Content = cards, HeightRequest = 90 };
            rows.Children.Add(_carousel);
            for (var index = 0; index < 50; index++)
            {
                var row = new SkUiButton { Text = $"Row {index}", HeightRequest = 44, FontSize = 13, FillColor = index % 2 == 0 ? LeakColors.Surface : LeakColors.SurfaceAlt, TextColor = LeakColors.Ink };
                rows.Children.Add(row);
            }
            _scroll = new SkUiScrollView { Content = rows };
            _scroll.Scrolled += (_, _) => _scrolls++;
            _carousel.Scrolled += (_, _) => _carouselScrolls++;
            return Root(_scroll);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.DragAsync(_scroll!, 0, -200, durationMs: 400);
            await context.DragAsync(_scroll!, 0, -300, durationMs: 80); // fling
            await context.WaitAsync(300);
            await context.WaitForAsync(_scroll!.ScrollToAsync(0, 0, animated: true));
            await context.DragAsync(_carousel!, -250, 0, durationMs: 80); // horizontal fling in the nested carousel
            await context.WaitAsync(200);
            await context.DragAsync(_scroll!, 0, -400, durationMs: 60); // closes mid-fling
        }

        public override string? CheckInteraction() =>
            _scrolls > 0 && _carouselScrolls > 0 ? null : $"List scrolled {_scrolls} times, carousel {_carouselScrolls} times.";
    }

    private sealed class DataGridRun : LeakScenarioRun
    {
        private static readonly Binding Length = new(nameof(string.Length)); // as one in app resources
        private static readonly SkUiColorScheme Scheme = new();
        private static readonly DataGrid.SkUiDataGridCellStyle Marked = new() { BackgroundColor = Colors.LightYellow, FontAttributes = FontAttributes.Bold };
        private static readonly System.Collections.ObjectModel.ObservableCollection<object> Selected = [];
        private DataGrid.SkUiDataGrid? _grid;

        private static DataGrid.SkUiDataGridColumn Column(int number) =>
            new DataGrid.SkUiDataGridColumn().SetHeader($"Column {number}").SetWidth(80).SetValue(item => $"{item} {number}");

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 500; index++)
                LeakItems.Shared.Add($"Item {index}");
            _grid = new DataGrid.SkUiDataGrid { ItemsSource = LeakItems.Shared, FrozenColumnCount = 2, ColorScheme = Scheme, CellTappedCommand = LeakCommands.Shared }
                .SetGridStyle(DataGrid.SkUiDataGridStyle.Default with { ShowsAlternateRows = true, GridLines = DataGrid.SkUiDataGridLines.Both })
                .SetRowStyle(static item => ((string)item).EndsWith('7') ? Marked : null)
                .AddColumn(context.Track(new DataGrid.SkUiDataGridColumn().SetHeader("Length").SetWidth(60).SetBinding(Length)));
            for (var number = 1; number < 30; number++)
                _grid.AddColumn(context.Track(Column(number).SetHeaderGroup($"Group {number / 4}")));
            _grid.SetCanResizeColumns(true).SetFilter(static item => !((string)item).EndsWith("13", StringComparison.Ordinal))
                .SetSortDescriptions(new DataGrid.SkUiDataGridSortDescription(_grid.Columns[1], true));
            Selected.Clear();
            _grid.SetSelectionMode(SkUiSelectionMode.Multiple).SetIsExtendedSelectionEnabled(true).SetSelectedItems(Selected).SetSelectionChangedCommand(LeakCommands.Shared);
            _grid.SelectionChanging += static (_, _) => { };
            _grid.CurrentCellChanged += static (_, _) => { };
            _grid.SetHoverHighlight(DataGrid.SkUiDataGridHighlight.Row | DataGrid.SkUiDataGridHighlight.Column | DataGrid.SkUiDataGridHighlight.Cell);
            _grid.SetLoadMoreMode(SkUiLoadMoreMode.Manual).SetLoadMoreCommand(LeakCommands.Shared)
                .SetEmptyViewTemplate(new DataTemplate(() => context.Track(Text("Empty"), "created empty view")));
            _grid.LoadingMore += static (_, _) => { };
            _grid.Sorting += static (_, _) => { };
            _grid.SortChanged += static (_, _) => { };
            _grid.SetHeaderTappedCommand(LeakCommands.Shared).HeaderTapped += static (_, _) => { };
            _grid.CellLongPressed += static (_, _) => { };
            _grid.CellSecondaryTapped += static (_, _) => { };
            _grid.Columns[1].SetCellTemplate(CreateTemplate(context)).SetHeaderTemplate(new DataTemplate(() => context.Track(Text("Header"), "header view")));
            foreach (var number in new[] { 5, 9, 20 })
                _grid.Columns[number].SetCellTemplate(CreateTemplate(context));
            return Root(_grid);
        }

        private static DataTemplate CreateTemplate(LeakScenarioContext context) =>
            new(() =>
            {
                var button = context.Track(new SkUiButton { Command = LeakCommands.Shared }, "cell view");
                button.SetBinding(SkUiButton.TextProperty, Binding.SelfPath);
                return button;
            });

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.TapAsync(_grid!);
            await context.HoverAsync(_grid!);
            await context.DragAsync(_grid!, -300, 0, durationMs: 400);
            await context.DragAsync(_grid!, -300, 0, durationMs: 80); // fling sideways
            await context.WaitAsync(200);
            await context.DragAsync(_grid!, 0, -300, durationMs: 80); // and down
            await context.WaitAsync(200);
            LeakItems.Shared.Insert(0, "Inserted");
            LeakItems.Shared.RemoveAt(3);
            _grid!.SetSortDescriptions(new(_grid.Columns[3], true), new(_grid.Columns[1])); // column 3 goes below
            _grid.Columns[3].IsVisible = false;
            _grid.Columns.RemoveAt(4); // tracked: nothing keeps it
            _grid.AddColumn(Column(30));
            _grid.Columns[1].CellTemplate = CreateTemplate(context); // tracked: the other template's views go
            _grid.GridStyle = DataGrid.SkUiDataGridStyle.Default with { FontSize = 12 };
            _grid.Columns[8].HeaderGroup = null;
            _grid.Focus();
            foreach (var key in new[] { SkUiKey.Down, SkUiKey.Right, SkUiKey.Space })
                SkUiSemantics.RootOf(_grid)?.FocusManager.KeyDown(key);
            Selected.Add(LeakItems.Shared[1]);
            _ = _grid.ScrollToAsync(100, _grid.Columns[15]); // waits for the layout of these changes
            Scheme.DefaultForeground = Scheme.DefaultForeground == Colors.Navy ? Colors.Black : Colors.Navy;
            await context.SettleAsync();
            _ = _grid.ScrollToAsync(_grid.RowCount - 1, rowPosition: ScrollToPosition.Start, animated: false); // the button shows
            await context.SettleAsync();
            _grid.IsLoadMoreActive = true; // a spinner
            await context.WaitAsync(50);
            LeakItems.Shared.Add("Loaded");
            _grid.IsLoadMoreActive = false;
            _grid.LoadMoreTemplate = new DataTemplate(() => context.Track(Text("More"), "load-more view"));
            var filter = _grid.Filter;
            _grid.Filter = static _ => false;
            await context.SettleAsync();
            _grid.EmptyView = context.Track(Text("Nothing"), "empty view");
            await context.SettleAsync();
            _grid.EmptyView = null; // tracked: nothing keeps it
            _grid.Filter = filter;
            await context.SettleAsync();
            await context.DragAsync(_grid, -200, -300, durationMs: 60); // closes mid-fling
        }
    }

    private sealed class VirtualListRun : LeakScenarioRun
    {
        private readonly List<WeakReference<SkUiLabel>> _created = [];
        private SkUiVirtualScrollView? _list;
        private int _realized;
        private int _released;
        private int _dropped;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 2000; index++)
                LeakItems.Shared.Add($"Item {index}");
            _list = new SkUiVirtualScrollView
            {
                ItemsSource = LeakItems.Shared,
                // A small release distance, so scrolling releases views (the pool keeps some for recycling).
                ReleaseFactor = 0.5,
                ItemTemplate = CreateTemplate(context)
            };
            _list.ItemRealized += (_, args) =>
            {
                _realized++;
                ((SkUiLabel)args.View).HeightRequest = 32 + args.Index % 4 * 12;
            };
            _list.ItemReleased += (_, _) => _released++;
            return Root(_list);
        }

        private DataTemplate CreateTemplate(LeakScenarioContext context) =>
            new(() =>
            {
                var row = context.Track(Text("", 13), "virtual item view");
                row.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
                row.TappedCommand = LeakCommands.Shared;
                _created.Add(new WeakReference<SkUiLabel>(row));
                return row;
            });

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.DragAsync(_list!, 0, -300, durationMs: 400);
            await context.DragAsync(_list!, 0, -400, durationMs: 80); // fling
            await context.WaitAsync(300);
            await context.WaitForAsync(_list!.ScrollToIndex(1200, ScrollToPosition.Start, animated: true));
            LeakItems.Shared.Insert(0, "Inserted");
            LeakItems.Shared.RemoveAt(1201);
            await context.SettleAsync();
            // The views of the old template (realized and pooled ones) all go, whatever the timing of the scrolling.
            _list!.ItemTemplate = CreateTemplate(context);
            await context.SettleAsync();
            await context.DragAsync(_list!, 0, 400, durationMs: 80); // fling towards the start through estimated items
            await context.WaitAsync(200);
            await context.DragAsync(_list!, 0, -400, durationMs: 60); // closes mid-fling
            TrackDroppedViews(context);
        }

        /// <summary>
        /// Views released (while scrolling beyond the pool's cap, or by a template change) must be collectable while the
        /// list is still shown: neither the layout nor the shared command or collection may keep them. A collection may
        /// already have taken some (or all) of them: those count as dropped too.
        /// </summary>
        private void TrackDroppedViews(LeakScenarioContext context)
        {
            var items = _list!.Items;
            var kept = new HashSet<ISkUiView>(items.RecycledViews, ReferenceEqualityComparer.Instance);
            var (first, last) = items.RealizedRange;
            for (var index = first; index >= 0 && index <= last; index++)
                if (items.GetRealizedView(index) is { } view)
                    kept.Add(view);
            foreach (var reference in _created)
            {
                if (!reference.TryGetTarget(out var view))
                    _dropped++; // already collected while the list is shown: what the check is for
                else if (!kept.Contains(view))
                {
                    context.TrackDetached(view, "released virtual item view");
                    _dropped++;
                }
            }
        }

        public override string? CheckInteraction() =>
            _realized > 0 && _released > 0 && _dropped > 0 ? null
                : $"Items realized {_realized} times, released {_released} times; {_created.Count} views created, {_dropped} dropped from the pool.";
    }

    private sealed class VirtualHorizontalListRun : LeakScenarioRun
    {
        private SkUiVirtualScrollView? _list;
        private int _realized;
        private int _queried;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 2000; index++)
                LeakItems.Shared.Add($"Card {index}");
            _list = new SkUiVirtualScrollView
            {
                Orientation = ScrollOrientation.Horizontal,
                ItemsSource = LeakItems.Shared,
                ReleaseFactor = 0.5,
                PrefetchDistance = 200,
                QueryItemSize = (index, _) =>
                {
                    _queried++;
                    return 60 + index % 3 * 20;
                },
                ItemTemplate = new DataTemplate(() =>
                {
                    var card = context.Track(Text("", 13), "horizontal virtual item view");
                    card.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
                    card.TappedCommand = LeakCommands.Shared;
                    return card;
                })
            };
            _list.ItemRealized += (_, _) => _realized++;
            return Root(_list);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.DragAsync(_list!, -300, 0, durationMs: 400);
            await context.DragAsync(_list!, -400, 0, durationMs: 80); // fling
            await context.WaitAsync(300);
            await context.WaitForAsync(_list!.ScrollToIndex(1200, ScrollToPosition.Start, animated: true));
            LeakItems.Shared.Insert(0, "Inserted");
            LeakItems.Shared.RemoveAt(1201);
            await context.SettleAsync();
            _list!.Orientation = ScrollOrientation.Vertical;
            await context.SettleAsync();
            _list.Orientation = ScrollOrientation.Horizontal;
            await context.SettleAsync();
            await context.DragAsync(_list, 400, 0, durationMs: 80); // fling back
            await context.WaitAsync(200);
            await context.DragAsync(_list, -400, 0, durationMs: 60); // closes mid-fling
        }

        public override string? CheckInteraction() =>
            _realized > 0 && _queried > 0 && _list!.ScrollX > 0 ? null : $"Items realized {_realized} times, sizes queried {_queried} times, scrolled to x {_list!.ScrollX}.";
    }

    private sealed class CollectionViewRun : LeakScenarioRun
    {
        private SkUiCollectionView? _list;
        private int _selections;
        private int _taps;
        private int _refreshes;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 1000; index++)
                LeakItems.Shared.Add($"Order {index}");
            _list = context.Track(new SkUiCollectionView
            {
                ItemsSource = LeakItems.Shared,
                SelectionMode = SkUiSelectionMode.SingleDeselect,
                SelectionChangedCommand = LeakCommands.Shared,
                ItemTappedCommand = LeakCommands.Shared,
                RefreshCommand = LeakCommands.Shared,
                IsPullToRefreshEnabled = true,
                IsStickyHeader = true,
                Header = Text("Orders", 15),
                EmptyView = Text("No orders", 13),
                ItemTemplate = new DataTemplate(() =>
                {
                    var row = context.Track(Text("", 13), "collection item view");
                    row.HeightRequest = 44;
                    row.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
                    return row;
                })
            }, "collection view");
            _list.SelectionChanged += (_, _) => _selections++;
            _list.ItemTapped += (_, _) => _taps++;
            _list.Refreshing += (_, _) => _refreshes++;
            return Root(_list);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var list = _list!;
            await context.SettleAsync();
            await context.TapAsync(list.GetRealizedView(2)!);
            await context.TapAsync(list.GetRealizedView(2)!); // deselects
            await context.TapAsync(list.GetRealizedView(4)!);
            await context.DragAsync(list, 0, 300, durationMs: 400); // pull to refresh
            await context.SettleAsync();
            list.IsRefreshing = false;
            await context.DragAsync(list, 0, -400, durationMs: 80); // fling
            await context.WaitAsync(300);
            await context.WaitForAsync(list.ScrollToItem(LeakItems.Shared[600], ScrollToPosition.Center, animated: true));
            list.SelectedItem = LeakItems.Shared[600];
            LeakItems.Shared.RemoveAt(600); // clears the selection
            await context.SettleAsync();
            LeakItems.Shared.Clear(); // the empty view
            await context.SettleAsync();
            for (var index = 0; index < 200; index++)
                LeakItems.Shared.Add($"Again {index}");
            await context.SettleAsync();
            await context.DragAsync(list, 0, -400, durationMs: 60); // closes mid-fling
        }

        public override string? CheckInteraction() =>
            _taps >= 3 && _selections >= 4 && _refreshes == 1 && _list!.SelectedItem is null ? null
                : $"Tapped {_taps} times, selection changed {_selections} times, refreshed {_refreshes} times; selected {_list!.SelectedItem ?? "none"}.";
    }

    private sealed class CollectionViewSelectedTemplateRun : LeakScenarioRun
    {
        private SkUiCollectionView? _list;
        private SkUiCollectionView? _grid;
        private int _selectedViews;
        private int _selections;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 500; index++)
                LeakItems.Shared.Add($"Order {index}");
            _list = context.Track(List(context, span: 1), "list with a selected template");
            _list.SelectionMode = SkUiSelectionMode.Multiple;
            _list.IsExtendedSelectionEnabled = true;
            _grid = context.Track(List(context, span: 2), "grid with a selected template");
            _grid.SelectionMode = SkUiSelectionMode.Single;
            _list.SelectionChanged += (_, _) => _selections++;
            _grid.SelectionChanged += (_, _) => _selections++;
            var grid = new SkUiGrid { RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Star)] };
            grid.Add(_list);
            grid.Add(_grid, 0, 1);
            return Root(grid);
        }

        private SkUiCollectionView List(LeakScenarioContext context, int span) => new SkUiCollectionView
        {
            ItemsSource = LeakItems.Shared,
            ItemTemplate = new DataTemplate(() =>
            {
                var row = context.Track(Text("", 13), "collection item view");
                row.HeightRequest = 40;
                row.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
                return row;
            }),
            SelectedItemTemplate = SelectedTemplate(context)
        }.SetSpan(span);

        private DataTemplate SelectedTemplate(LeakScenarioContext context) => new(() =>
        {
            _selectedViews++;
            var title = Text("", 15);
            title.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
            var stack = context.Track(new SkUiVerticalStackLayout { HeightRequest = 90 }, "selected item view");
            stack.Children.Add(title);
            stack.Children.Add(new SkUiButton { Text = "Open", Command = LeakCommands.Shared });
            return stack;
        });

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var list = _list!;
            var grid = _grid!;
            await context.SettleAsync();
            await context.TapAsync(list.GetRealizedView(1)!);
            await context.SettleAsync();
            list.SelectedItems.Add(LeakItems.Shared[3]); // as Ctrl+click: the row swaps
            await context.SettleAsync();
            list.SelectAll();
            await context.SettleAsync();
            await context.DragAsync(list, 0, -300, durationMs: 80); // fling: selected rows recycle
            await context.WaitAsync(300);
            list.ClearSelection();
            await context.SettleAsync();
            await context.TapAsync(grid.GetRealizedView(2)!);
            await context.SettleAsync();
            await context.TapAsync(grid.GetRealizedView(5)!);
            await context.SettleAsync();
            grid.SelectedItemTemplate = SelectedTemplate(context); // every row made again
            await context.SettleAsync();
            await context.DragAsync(grid, 0, -300, durationMs: 80);
            await context.WaitAsync(300);
            list.SelectedItems.Add(LeakItems.Shared[0]); // closes with rows selected
            await context.SettleAsync();
        }

        public override string? CheckInteraction() =>
            _selectedViews >= 3 && _selections >= 6 && _grid!.SelectedItem is not null ? null
                : $"{_selectedViews} selected-template views made, selection changed {_selections} times; grid selection {_grid!.SelectedItem ?? "none"}.";
    }

    private sealed class CollectionViewItemsAnimatedRun : LeakScenarioRun
    {
        private SkUiCollectionView? _list;
        private SkUiCollectionView? _grid;
        private readonly ObservableCollection<ObservableCollection<string>> _groups = [];
        private int _rowViews;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 200; index++)
                LeakItems.Shared.Add($"Task {index}");
            for (var group = 0; group < 3; group++)
                _groups.Add(new ObservableCollection<string>(Enumerable.Range(0, 6).Select(index => $"Group {group} item {index}")));
            _list = context.Track(new SkUiCollectionView
            {
                ItemsSource = LeakItems.Shared,
                AnimatesItemChanges = true,
                ItemTemplate = RowTemplate(context)
            }, "animated list");
            _grid = context.Track(new SkUiCollectionView
            {
                ItemsSource = _groups,
                IsGrouped = true,
                AllowGroupExpandCollapse = true,
                IsStickyGroupHeader = true,
                AnimatesItemChanges = true,
                GroupHeaderTemplate = new DataTemplate(() => Text("Group", 15)),
                ItemTemplate = RowTemplate(context)
            }.SetSpan(2), "animated grid");
            var root = new SkUiGrid { RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Star)] };
            root.Add(_list);
            root.Add(_grid, 0, 1);
            return Root(root);
        }

        private DataTemplate RowTemplate(LeakScenarioContext context) => new(() =>
        {
            _rowViews++;
            var row = context.Track(Text("", 13), "animated item view");
            row.HeightRequest = 40;
            row.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
            return row;
        });

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var list = _list!;
            var grid = _grid!;
            await context.SettleAsync();
            LeakItems.Shared.Insert(1, "Inserted");
            await context.SettleAsync();
            LeakItems.Shared.RemoveAt(3); // fades out over the items
            await context.SettleAsync();
            LeakItems.Shared.Move(2, 6);
            LeakItems.Shared[4] = "Replaced";
            LeakItems.Shared.Insert(0, "First"); // while the rows still glide
            await context.WaitAsync(400);
            for (var index = 0; index < 3; index++)
                LeakItems.Shared.RemoveAt(2);
            list.ItemTemplate = RowTemplate(context); // while removed rows fade
            await context.WaitAsync(400);
            _groups[1].Insert(0, "New in group 1");
            _groups[0].RemoveAt(1);
            await context.SettleAsync();
            grid.CollapseGroup(_groups[0]);
            await context.WaitAsync(400);
            grid.ExpandGroup(_groups[0]);
            await context.SettleAsync();
            LeakItems.Shared.RemoveAt(1);
            _groups[2].Move(0, 3); // closes while rows glide and fade
            await context.SettleAsync();
        }

        public override string? CheckInteraction() =>
            _list!.ItemCount == 197 && _grid!.ItemCount == 18 && _rowViews > 0 ? null
                : $"List shows {_list!.ItemCount} items, grid {_grid!.ItemCount}; {_rowViews} row views made.";
    }

    private sealed class CollectionViewReorderRun : LeakScenarioRun
    {
        private SkUiCollectionView? _list;
        private SkUiCollectionView? _grid;
        private int _reorders;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 200; index++)
                LeakItems.Shared.Add($"Task {index}");
            _list = context.Track(List(context, span: 1), "reorderable list");
            _grid = context.Track(List(context, span: 2), "reorderable grid");
            _list.ReorderCompleted += (_, _) => _reorders++;
            _grid.ReorderCompleted += (_, _) => _reorders++;
            var layout = new SkUiGrid { RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Star)] };
            Grid.SetRow(_grid, 1);
            layout.Children.Add(_list);
            layout.Children.Add(_grid);
            return Root(layout);
        }

        private static SkUiCollectionView List(LeakScenarioContext context, int span) => new()
        {
            ItemsSource = LeakItems.Shared,
            CanReorderItems = true,
            Span = span,
            SelectionMode = SkUiSelectionMode.Single,
            ItemTemplate = new DataTemplate(() =>
            {
                var row = context.Track(Text("", 13), "reorderable item view");
                row.HeightRequest = 44;
                row.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
                return row;
            })
        };

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var list = _list!;
            var grid = _grid!;
            await context.SettleAsync();
            list.SelectedItem = LeakItems.Shared[1];
            // Each drop settles before the next drag: the two lists share the collection, and a change cancels a drag.
            await context.HoldAndDragAsync(list.GetRealizedView(1)!, 0, 100); // the selected item, two rows down
            await context.WaitAsync(400);
            await context.HoldAndDragAsync(grid.GetRealizedView(0)!, grid.Width / 2, 44); // to the next row's second cell
            await context.WaitAsync(400);
            await context.HoldAndDragAsync(list.GetRealizedView(0)!, 0, list.Height - 40, holdAtEndMs: 400); // scrolls while held
            await context.WaitAsync(400);
            await context.HoldAndDragAsync(list.GetRealizedView(list.FirstVisibleIndex)!, 0, 90,
                beforeRelease: () => LeakItems.Shared.Insert(0, "Inserted")); // cancelled
            if (SkUiSemantics.RootOf(list) is { } root && ((Element)list.GetRealizedView(list.FirstVisibleIndex)!).Parent is ISkUiAccessibleNode host)
            {
                var owner = root.SemanticsOwner ?? new SkUiSemanticsOwner(root);
                if (owner.Tree.Find(host) is { CustomActions: { } actions } element)
                    owner.PerformCustom(element.Id, SkUiCustomActionKey.Of(actions, 0));
            }
            await context.SettleAsync();
            await context.HoldAndDragAsync(grid.GetRealizedView(1)!, 0, 60, release: false); // closes with an item lifted
        }

        public override string? CheckInteraction() =>
            _reorders >= 4 && _list!.SelectedItem is "Task 1" ? null
                : $"Reordered {_reorders} times; selected {_list!.SelectedItem ?? "none"}.";
    }

    private sealed class RefreshRun : LeakScenarioRun
    {
        private SkUiRefreshView? _refresh;
        private SkUiLabel? _header;
        private SkUiGrid? _grid;
        private SkUiScrollView? _scroller;
        private SkUiRefreshDeferral? _deferral;
        private int _refreshes;

        public override View Build(LeakScenarioContext context)
        {
            _header = Text("Pull to refresh", 15);
            _scroller = context.Track(Scroller(context, "First"), "refreshed scroller");
            _grid = new SkUiGrid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };
            Grid.SetRow(_scroller, 1);
            _grid.Children.Add(_header);
            _grid.Children.Add(_scroller);
            _refresh = context.Track(new SkUiRefreshView
            {
                Content = _grid,
                Command = LeakCommands.Shared,
                RefreshColor = LeakColors.Accent,
                RefreshStyle = SkUiRefreshStyle.Inline,
                RefreshCompletion = SkUiRefreshCompletion.Automatic
            }, "refresh view");
            _refresh.Refreshing += (_, args) =>
            {
                _refreshes++;
                _deferral = args.GetDeferral(); // the refresh ends when the work (simulated below) completes it
            };
            return Root(_refresh);
        }

        private static SkUiScrollView Scroller(LeakScenarioContext context, string name)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 4, Padding = new Thickness(12) };
            for (var index = 0; index < 30; index++)
                stack.Children.Add(context.Track(Text($"{name} {index}", 13), "refreshed row"));
            return new SkUiScrollView { Content = stack };
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var refresh = _refresh!;
            await context.SettleAsync();
            await context.DragAsync(_scroller!, 0, 300, durationMs: 400); // pulled through the scroller
            await context.SettleAsync();
            _deferral?.Complete();
            await context.WaitAsync(300);
            await context.DragAsync(_header!, 0, 300, durationMs: 400); // pulled by the header
            await context.SettleAsync();
            _deferral?.Complete();
            await context.DragAsync(_header!, 0, 40, durationMs: 200); // released before the trigger
            await context.WaitAsync(SkUiRefreshView.PullBackLength + 100);

            // The scroller replaced: the old one, still the one pulled last, must go (the view links to it weakly).
            var old = _scroller!;
            _scroller = Scroller(context, "Second");
            Grid.SetRow(_scroller, 1);
            _grid!.Children.Remove(old);
            _grid.Children.Add(_scroller);
            context.TrackDetached(old, "replaced scroller");
            await context.SettleAsync();
            await context.DragAsync(_header!, 0, 200, durationMs: 400, release: false); // closes mid-pull
        }

        public override string? CheckInteraction() =>
            _refreshes == 2 && !_refresh!.IsRefreshing ? null : $"Refreshed {_refreshes} times (expected 2), still refreshing: {_refresh!.IsRefreshing}.";
    }

    private sealed class RefreshEdgesRun : LeakScenarioRun
    {
        private SkUiRefreshView? _refresh;
        private SkUiScrollView? _scroller;
        private SkUiCollectionView? _left;
        private SkUiCollectionView? _right;
        private int _refreshes;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 20; index++)
                LeakItems.Shared.Add($"Card {index}");
            var stack = new SkUiVerticalStackLayout { Spacing = 4, Padding = new Thickness(12) };
            for (var index = 0; index < 4; index++)
                stack.Children.Add(context.Track(Text($"Row {index}", 13), "refreshed row"));
            _scroller = context.Track(new SkUiScrollView { Content = stack }, "refreshed scroller");
            _refresh = context.Track(new SkUiRefreshView
            {
                Content = _scroller,
                Command = LeakCommands.Shared,
                RefreshEdge = SkUiRefreshEdge.Bottom,
                RefreshStyle = SkUiRefreshStyle.Inline
            }, "refresh view");
            _refresh.Refreshing += (_, _) => _refreshes++;
            _left = List(context, SkUiRefreshEdge.Left);
            _right = List(context, SkUiRefreshEdge.Right);

            var grid = new SkUiGrid { RowDefinitions = [new RowDefinition(80), new RowDefinition(80), new RowDefinition(GridLength.Star)] };
            grid.Children.Add(_left);
            Grid.SetRow(_right, 1);
            grid.Children.Add(_right);
            Grid.SetRow(_refresh, 2);
            grid.Children.Add(_refresh);
            return Root(grid);
        }

        private SkUiCollectionView List(LeakScenarioContext context, SkUiRefreshEdge edge)
        {
            var list = context.Track(new SkUiCollectionView
            {
                Orientation = ItemsLayoutOrientation.Horizontal,
                ItemsSource = LeakItems.Shared,
                ItemTemplate = new DataTemplate(() => context.Track(new SkUiBox { WidthRequest = 90 }, "card")),
                RefreshCommand = LeakCommands.Shared,
                IsPullToRefreshEnabled = true,
                RefreshEdge = edge,
                RefreshStyle = SkUiRefreshStyle.Inline
            }, "collection view");
            list.Refreshing += (_, _) => _refreshes++;
            return list;
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.SettleAsync();
            await context.DragAsync(_scroller!, 0, -300, durationMs: 400); // the content is short: its end is at rest
            await context.DragAsync(_left!, 300, 0, durationMs: 400);
            _right!.ScrollView.ScrollTo(double.MaxValue, 0);
            await context.SettleAsync();
            await context.DragAsync(_right, -300, 0, durationMs: 400);
            await context.SettleAsync();
            for (var index = 0; index < 3; index++)
                LeakItems.Shared.Add($"New card {index}"); // fills the room at the held end
            await context.SettleAsync();
            _left!.RefreshEdge = SkUiRefreshEdge.Right; // let go, held at the other side
            await context.SettleAsync();
            _refresh!.IsRefreshing = _left.IsRefreshing = _right.IsRefreshing = false;
            await context.SettleAsync();
            await context.DragAsync(_scroller!, 0, -200, durationMs: 400, release: false); // closes mid-pull
        }

        public override string? CheckInteraction() =>
            _refreshes == 3 ? null : $"Refreshed {_refreshes} times (expected 3).";
    }

    private sealed class PickerRun : LeakScenarioRun
    {
        private SkUiPicker? _picker;
        private SkUiCorePicker? _core;
        private int _chosen;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 30; index++)
                LeakItems.Shared.Add($"Option {index}");
            _picker = context.Track(new SkUiPicker
            {
                Title = "Pick one",
                ItemsSource = LeakItems.Shared,
                ItemDisplayBinding = new Binding("."),
                PopupPresenter = LeakPopupPresenter.Shared,
                PopupPlacement = SkUiPopupPlacement.Anchored,
                ItemTemplate = new DataTemplate(() =>
                {
                    var label = new SkUiLabel { Padding = new Thickness(12, 8), TextColor = LeakColors.Ink };
                    label.SetBinding(SkUiLabel.TextProperty, static (string text) => text);
                    return label;
                })
            }, "picker");
            _picker.SelectedIndexChanged += (_, _) => _chosen++;
            _core = context.Track(new SkUiCorePicker { Title = "Core", PopupPresenter = LeakPopupPresenter.Shared }, "core picker");
            foreach (var option in new[] { "Red", "Green", "Blue" })
                _core.Items.Add(option);
            var stack = new SkUiVerticalStackLayout { Spacing = 12, Padding = new Thickness(12) };
            stack.Children.Add(_picker);
            stack.Children.Add(new SkUiCoreHost().SetContent(_core));
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var picker = _picker!;
            // Tapped open, an item chosen in the drawn list.
            await context.TapAsync(picker);
            Track(context);
            ((LeakPopupPresenter.Shared.Last as SkUiListPopupRequest)?.Content as SkUiView)?.Measure(300, 400);
            (LeakPopupPresenter.Shared.Last as SkUiListPopupRequest)?.Complete(3);
            await context.SettleAsync();
            // Dismissed, closed by code, closed by hiding.
            picker.IsOpen = true;
            Track(context);
            LeakPopupPresenter.Shared.Dismiss();
            await context.SettleAsync();
            picker.IsOpen = true;
            Track(context);
            picker.IsOpen = false;
            await context.SettleAsync();
            picker.IsOpen = true;
            Track(context);
            picker.IsVisible = false;
            await context.SettleAsync();
            picker.IsVisible = true;
            // Opened by the keyboard (Space on the focused field), then the Core picker chosen.
            picker.Focus();
            picker.IsOpen = true;
            Track(context);
            picker.IsOpen = false;
            await context.TapAsync(_core!);
            Track(context);
            (LeakPopupPresenter.Shared.Last as SkUiListPopupRequest)?.Complete(1);
            await context.SettleAsync();
            // Closed with a popup open (its content goes once the UI thread has seen the popup close, after the page).
            picker.IsOpen = true;
            await context.SettleAsync();
        }

        /// <summary>Each opening's content must go once its popup has gone.</summary>
        private static void Track(LeakScenarioContext context)
        {
            if (LeakPopupPresenter.Shared.Last?.Content is { } content)
                context.Track(content, "picker popup content");
        }

        public override string? CheckInteraction() =>
            _chosen == 0 || _picker?.SelectedIndex != 3 ? "no item was chosen in the picker's list"
            : _core?.SelectedIndex != 1 ? "no item was chosen in the Core picker's list"
            : null;
    }

    private sealed class DisplayBindingRun : LeakScenarioRun
    {
        private SkUiHorizontalStackLayout? _chips;
        private int _taps;

        public override View Build(LeakScenarioContext context)
        {
            _chips = new SkUiHorizontalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            Show(LeakDisplayBindings.Names.GetTexts(Items(context, "Red", "Green", "Blue")));
            return Root(_chips);
        }

        private static List<LeakDisplayItem> Items(LeakScenarioContext context, params string[] names) =>
            [.. names.Select(name => context.Track(new LeakDisplayItem(name), "item " + name))];

        private void Show(IEnumerable<string> texts)
        {
            _chips!.Children.Clear();
            foreach (var text in texts)
            {
                var chip = new SkUiLabel
                {
                    Text = text, Padding = new Thickness(10, 6), TextColor = LeakColors.Ink, ShowsPressEffect = true, PressFeedback = SkUiPressFeedback.Fade
                };
                chip.Tapped += (_, _) => _taps++;
                _chips.Children.Add(chip);
            }
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.TapAsync(_chips!.Children[0]);
            var replaced = Items(context, "Cyan", "Magenta");
            Show(LeakDisplayBindings.Names.GetTexts(replaced.Select(item => item)));
            Show([.. _chips.Children.Cast<SkUiLabel>().Select(chip => chip.Text), LeakDisplayBindings.Names.GetText(context.Track(new LeakDisplayItem("Yellow"), "item Yellow"))]);
            await context.SettleAsync();
            await context.TapAsync(_chips.Children[^1]);
        }

        public override string? CheckInteraction() => _taps >= 2 ? null : $"{_taps} chip taps, expected 2.";
    }

    private sealed class PickerWheelsRun : LeakScenarioRun
    {
        private SkUiPicker? _multiple;
        private SkUiPicker? _single;
        private SkUiCorePicker? _coreMultiple;
        private SkUiMultiColumnPicker? _columns;
        private SkUiCoreMultiColumnPicker? _coreColumns;
        private SkUiPickerWheels? _inline;
        private LeakValuePicker? _valuePicker;
        private LeakCustomPicker? _customPicker;
        private LeakCoreValuePicker? _coreValuePicker;
        private int _changes;

        /// <summary>The Core twin of the value picker, its popup body holding the picker too.</summary>
        private sealed class LeakCoreValuePicker : SkUiCoreValuePicker<string?>
        {
            protected override SkUiValuePopupContent<string?> CreateValueContent(SkUiPickerPopupContext context) => new Body(this);

            private sealed class Body(LeakCoreValuePicker picker) : SkUiValuePopupContent<string?>
            {
                protected override SkUiView CreateBody()
                {
                    var button = new SkUiButton { Text = "Pick" };
                    button.Clicked += (_, _) => Complete(picker.Title);
                    return button;
                }
            }
        }

        /// <summary>Requests kept past the page, as a presenter with a popup stack keeps them: they must hold no popup or picker once completed.</summary>
        private static readonly List<SkUiPopupRequest> KeptRequests = [];

        /// <summary>A value picker of the app's whose popup body holds the picker (a button's handler), as the guide allows.</summary>
        private sealed class LeakValuePicker : SkUiValuePicker<string?>
        {
            protected override SkUiValuePopupContent<string?> CreateValueContent(SkUiPickerPopupContext context) => new Body(this);

            private sealed class Body(LeakValuePicker picker) : SkUiValuePopupContent<string?>
            {
                protected override SkUiView CreateBody()
                {
                    var button = new SkUiButton { Text = "Pick" };
                    button.Clicked += (_, _) => Complete(picker.Title);
                    return button;
                }
            }
        }

        /// <summary>A picker on SkUiPickerBase whose popup body applies to it.</summary>
        private sealed class LeakCustomPicker : SkUiPickerBase
        {
            public string? Choice { get; private set; }

            public void Choose(string? choice)
            {
                Choice = choice;
                SetFieldText(choice);
            }

            protected override void OnClearSelection() => Choose(null);

            protected override SkUiPickerPopupContent CreatePopupContent(SkUiPickerPopupContext context) => new Body(this);

            private sealed class Body(LeakCustomPicker picker) : SkUiPickerPopupContent
            {
                protected override SkUiView CreateBody()
                {
                    var button = new SkUiButton { Text = "Pick" };
                    button.Clicked += (_, _) => picker.Choose("tapped");
                    return button;
                }

                protected override void OnAccepted() => picker.Choose("accepted");
            }
        }

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 30; index++)
                LeakItems.Shared.Add($"Option {index}");
            _multiple = context.Track(new SkUiPicker
            {
                Title = "Several",
                SelectionMode = SkUiSelectionMode.Multiple,
                ItemsSource = LeakItems.Shared,
                PopupPresenter = LeakPopupPresenter.Shared,
                PopupPlacement = SkUiPopupPlacement.Anchored,
                SelectedItemsDisplay = SkUiSelectedItemsDisplay.Tokens,
                TokenTemplate = new DataTemplate(() =>
                {
                    var label = new SkUiLabel { TextColor = LeakColors.Ink };
                    label.SetBinding(SkUiLabel.TextProperty, static (string text) => text);
                    return label;
                }),
                IsSelectAllVisible = true,
                IsPopupClearButtonVisible = true,
                PopupHeaderTemplate = new DataTemplate(() => new SkUiLabel { Text = "Pick some", TextColor = LeakColors.Ink }),
                ItemEnabledBinding = new Binding(".", converter: LeakConverters.NotFirst),
                SelectionChangedCommand = LeakCommands.Shared
            }, "multiple picker");
            _single = context.Track(new SkUiPicker
            {
                Title = "One",
                ItemsSource = LeakItems.Shared,
                PopupPresenter = LeakPopupPresenter.Shared,
                UpdateMode = SkUiPickerUpdateMode.WhenFinished,
                IsClearButtonVisible = true,
                SelectedIndex = 2,
                SelectedItemTemplate = new DataTemplate(() =>
                {
                    var label = new SkUiLabel { TextColor = LeakColors.Ink };
                    label.SetBinding(SkUiLabel.TextProperty, static (string text) => text);
                    return label;
                })
            }, "picker with a field template");
            _multiple.SelectionChanged += (_, _) => _changes++;
            _coreMultiple = context.Track(new SkUiCorePicker { Title = "Core several", SelectionMode = SkUiSelectionMode.Multiple, PopupPresenter = LeakPopupPresenter.Shared },
                "core multiple picker");
            foreach (var option in new[] { "Red", "Green", "Blue" })
                _coreMultiple.Items.Add(option);
            _columns = context.Track(new SkUiMultiColumnPicker { Title = "Columns", PopupPresenter = LeakPopupPresenter.Shared, PopupPlacement = SkUiPopupPlacement.Anchored }, "columns picker");
            _columns.Columns.Add(new SkUiPickerColumn
            {
                ItemsSource = LeakItems.Shared, Loop = true, Header = "First",
                ItemTemplate = new DataTemplate(() => new SkUiLabel { TextColor = LeakColors.Ink })
            });
            _columns.Columns.Add(new SkUiPickerColumn { ItemsSource = LeakItems.Shared });
            _columns.SelectionChanged += (_, _) => _changes++;
            _coreColumns = context.Track(new SkUiCoreMultiColumnPicker { Title = "Core columns", PopupPresenter = LeakPopupPresenter.Shared, UpdateMode = SkUiPickerUpdateMode.WhenFinished }, "core columns picker");
            _coreColumns.Columns.Add(new SkUiPickerColumn { ItemsSource = LeakItems.Shared });
            var stack = new SkUiVerticalStackLayout { Spacing = 12, Padding = new Thickness(12) };
            stack.Children.Add(_multiple);
            stack.Children.Add(_single);
            stack.Children.Add(new SkUiCoreHost().SetContent(_coreMultiple));
            stack.Children.Add(_columns);
            stack.Children.Add(new SkUiCoreHost().SetContent(_coreColumns));
            // Inline wheels over the long-lived items: every set of wheels they build must go with them.
            _inline = context.Track(new SkUiPickerWheels { VisibleRows = 3, CommitDelay = TimeSpan.Zero, SelectionChangedCommand = LeakCommands.Shared }, "inline wheels");
            _inline.Columns.Add(new SkUiPickerColumn { ItemsSource = LeakItems.Shared, Loop = true, Header = "Inline" });
            _inline.SelectionChanged += (_, _) => _changes++;
            context.Track(_inline.Wheels, "inline wheels' first build");
            stack.Children.Add(_inline);
            _valuePicker = context.Track(new LeakValuePicker { Title = "Value", PopupPresenter = LeakPopupPresenter.Shared, UpdateMode = SkUiPickerUpdateMode.WhenFinished },
                "value picker of the app's");
            _customPicker = context.Track(new LeakCustomPicker { Title = "Custom", PopupPresenter = LeakPopupPresenter.Shared }, "custom picker of the app's");
            stack.Children.Add(_valuePicker);
            stack.Children.Add(_customPicker);
            _coreValuePicker = context.Track(new LeakCoreValuePicker { Title = "Core value", PopupPresenter = LeakPopupPresenter.Shared }, "core value picker of the app's");
            stack.Children.Add(new SkUiCoreHost().SetContent(_coreValuePicker));
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            // The list with several choices: tapped open, rows toggled through the request, dismissed (the choice stays).
            await context.TapAsync(_multiple!);
            Track(context);
            var list = (SkUiMultiListPopupRequest)LeakPopupPresenter.Shared.Last!;
            ((SkUiView)list.Content!).Measure(300, 400);
            list.SetSelected(3, true);
            list.SetSelected(5, true);
            LeakPopupPresenter.Shared.Dismiss();
            await context.SettleAsync();
            foreach (var tokenView in _multiple!.TokenViews)
                context.Track(tokenView, "token view");
            _multiple.IsOpen = true;
            Track(context);
            _multiple.IsOpen = false;
            await context.SettleAsync();
            _multiple.IsOpen = true;
            Track(context);
            _multiple.IsVisible = false;
            await context.SettleAsync();
            _multiple.IsVisible = true;
            // The field template, a draft accepted, then cleared by the field.
            await context.TapAsync(_single!);
            Track(context);
            var one = (SkUiListPopupRequest)LeakPopupPresenter.Shared.Last!;
            one.SetCurrentIndex(4);
            one.Accept();
            await context.SettleAsync();
            _single!.ClearSelection();
            _single.SelectedIndex = 5;
            // The wheels: tapped open, set through the request, completed with a selection.
            await context.TapAsync(_columns!);
            Track(context);
            var wheels = (SkUiColumnsPopupRequest)LeakPopupPresenter.Shared.Last!;
            ((SkUiView)wheels.Content!).Measure(300, 400);
            wheels.SetSelectedIndex(0, 4);
            wheels.Complete([2, 3]);
            await context.SettleAsync();
            _columns!.IsOpen = true;
            Track(context);
            LeakPopupPresenter.Shared.Dismiss();
            await context.SettleAsync();
            // Columns taken away while the popup is open.
            _columns.IsOpen = true;
            Track(context);
            _columns.Columns.RemoveAt(1);
            await context.SettleAsync();
            // The Core twins.
            await context.TapAsync(_coreMultiple!);
            Track(context);
            ((SkUiMultiListPopupRequest)LeakPopupPresenter.Shared.Last!).SetSelected(1, true);
            LeakPopupPresenter.Shared.Dismiss();
            await context.SettleAsync();
            await context.TapAsync(_coreColumns!);
            Track(context);
            // Its choice waits for OK: a draft, then accepted.
            var coreWheels = (SkUiColumnsPopupRequest)LeakPopupPresenter.Shared.Last!;
            coreWheels.SetSelectedIndex(0, 6);
            coreWheels.Accept();
            await context.SettleAsync();
            // Pickers of the app's: the presenter keeps the last request after each popup closed.
            await context.TapAsync(_valuePicker!);
            Track(context);
            var value = (SkUiValuePopupRequest<string?>)LeakPopupPresenter.Shared.Last!;
            KeptRequests.Clear();
            KeptRequests.Add(value);
            value.SetValue("draft");
            value.Accept();
            await context.SettleAsync();
            await context.TapAsync(_customPicker!);
            Track(context);
            KeptRequests.Add(LeakPopupPresenter.Shared.Last!);
            LeakPopupPresenter.Shared.Last!.Accept();
            await context.SettleAsync();
            await context.TapAsync(_coreValuePicker!);
            Track(context);
            var coreValue = (SkUiValuePopupRequest<string?>)LeakPopupPresenter.Shared.Last!;
            KeptRequests.Add(coreValue);
            coreValue.Complete("core");
            await context.SettleAsync();
            // The inline wheels: a key, the app's choice, then built again with a column added and taken away.
            ((ISkUiKeyHandler)_inline!).OnKeyDown(new SkUiKeyEvent(SkUiKey.Down, SkUiKeyModifiers.None, false));
            _inline.Columns[0].SelectedIndex = 7;
            _inline.Columns.Add(new SkUiPickerColumn { ItemsSource = LeakItems.Shared });
            context.Track(_inline.Wheels, "inline wheels' second build");
            _inline.Columns.RemoveAt(1);
            await context.SettleAsync();
            // Closed with popups open (their content goes once the UI thread has seen the popups close, after the page).
            _multiple.IsOpen = true;
            await context.SettleAsync();
        }

        /// <summary>Each opening's content must go once its popup has gone.</summary>
        private static void Track(LeakScenarioContext context)
        {
            if (LeakPopupPresenter.Shared.Last?.Content is { } content)
                context.Track(content, "picker popup content");
        }

        public override string? CheckInteraction() =>
            _multiple?.SelectedIndices.SequenceEqual([3, 5]) != true ? "the rows of the list with several choices were not chosen"
            : _multiple.TokenViews.Count != 2 ? "the tokens' template made no views"
            : _columns?.SelectedIndices.SequenceEqual([2]) != true ? "the wheels' selection was not applied"
            : _coreMultiple?.SelectedIndices.SequenceEqual([1]) != true ? "the Core list with several choices was not chosen"
            : _coreColumns?.SelectedIndices.SequenceEqual([6]) != true ? "the Core wheels' selection was not applied"
            : _inline?.SelectedIndices.SequenceEqual([7]) != true ? "the inline wheels did not follow the app's choice"
            : _valuePicker?.Value != "draft" ? "the value picker's draft was not accepted"
            : _customPicker?.Choice != "accepted" ? "the custom picker's content was not accepted"
            : _coreValuePicker?.Value != "core" ? "the Core value picker's choice was not applied"
            : _single?.SelectedIndex != 5 || _single.FieldView is null ? "the field template's picker did not show its choice"
            : _changes == 0 ? "no change was reported"
            : null;
    }

    private sealed class DateTimePickersRun : LeakScenarioRun
    {
        /// <summary>Long-lived blackout dates, shared by every run (as an app's holiday list).</summary>
        private static readonly ObservableCollection<DateTime> Holidays = [new DateTime(2026, 12, 25), new DateTime(2026, 12, 26)];

        /// <summary>A long-lived rule of the app's.</summary>
        private static readonly Func<DateTime, bool> Weekdays = date => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

        private SkUiDatePicker? _date;
        private SkUiTimePicker? _time;
        private SkUiDateTimePicker? _dateTime;
        private SkUiCoreDatePicker? _coreDate;
        private SkUiCoreTimePicker? _coreTime;
        private int _changes;

        public override View Build(LeakScenarioContext context)
        {
            _date = context.Track(new SkUiDatePicker
            {
                Title = "Date", Date = new DateTime(2026, 3, 31), BlackoutDates = Holidays, PopupPresenter = LeakPopupPresenter.Shared,
                PopupPlacement = SkUiPopupPlacement.Anchored, AreColumnHeadersVisible = true, IsClearButtonVisible = true,
                SelectionChangedCommand = LeakCommands.Shared
            }, "date picker");
            _date.DateEnabled = Weekdays;
            _date.DateSelected += (_, _) => _changes++;
            _time = context.Track(new SkUiTimePicker
            {
                Title = "Time", MinuteInterval = 15, MinimumTime = new TimeSpan(9, 0, 0), PopupPresenter = LeakPopupPresenter.Shared,
                UpdateMode = SkUiPickerUpdateMode.WhenFinished
            }, "time picker");
            _time.TimeSelected += (_, _) => _changes++;
            _dateTime = context.Track(new SkUiDateTimePicker
            {
                Title = "Appointment", MinimumDate = new DateTime(2026, 10, 13, 9, 0, 0), MaximumDate = new DateTime(2026, 12, 31),
                PopupPresenter = LeakPopupPresenter.Shared
            }, "date and time picker");
            _coreDate = context.Track(new SkUiCoreDatePicker().SetBlackoutDates(Holidays).SetDateEnabled(Weekdays), "core date picker");
            _coreDate.SetPopupPresenter(LeakPopupPresenter.Shared);
            _coreTime = context.Track(new SkUiCoreTimePicker().SetWheelFormat("HH:mm:ss"), "core time picker");
            _coreTime.SetPopupPresenter(LeakPopupPresenter.Shared);
            var stack = new SkUiVerticalStackLayout { Spacing = 12, Padding = new Thickness(12) };
            stack.Children.Add(_date);
            stack.Children.Add(_time);
            stack.Children.Add(_dateTime);
            stack.Children.Add(new SkUiCoreHost().SetContent(new SkUiCoreVerticalStackLayout().Add(_coreDate).Add(_coreTime)));
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            // The date: tapped open, its wheels laid out and turned (February: the 31st moves to the 27th, a Friday), then a
            // date set through the request; dismissed.
            await context.TapAsync(_date!);
            Track(context);
            var date = (SkUiDatePopupRequest)LeakPopupPresenter.Shared.Last!;
            var wheels = (SkUiView)date.Content!;
            wheels.Measure(300, 400);
            wheels.Arrange(new Rect(0, 0, 300, 400));
            date.SetSelectedIndex(0, 1);
            date.SetDate(new DateTime(2026, 2, 26));
            LeakPopupPresenter.Shared.Dismiss();
            await context.SettleAsync();
            // Completed with a date; then the range changes while open (it closes), and the clear button clears.
            _date!.IsOpen = true;
            Track(context);
            ((SkUiDatePopupRequest)LeakPopupPresenter.Shared.Last!).CompleteDate(new DateTime(2026, 4, 6));
            await context.SettleAsync();
            _date.IsOpen = true;
            Track(context);
            _date.MaximumDate = new DateTime(2099, 12, 31);
            await context.SettleAsync();
            // The time: a draft before the minimum moves to it, accepted.
            await context.TapAsync(_time!);
            Track(context);
            var time = (SkUiTimePopupRequest)LeakPopupPresenter.Shared.Last!;
            time.SetSelectedIndex(0, 7);
            time.SetTime(new TimeSpan(10, 30, 0));
            time.Accept();
            await context.SettleAsync();
            // A day and a time, completed; cleared through the popup.
            await context.TapAsync(_dateTime!);
            Track(context);
            ((SkUiDatePopupRequest)LeakPopupPresenter.Shared.Last!).CompleteDate(new DateTime(2026, 11, 2, 14, 0, 0));
            await context.SettleAsync();
            _dateTime!.IsOpen = true;
            Track(context);
            LeakPopupPresenter.Shared.Last!.Clear();
            await context.SettleAsync();
            // The Core twins.
            await context.TapAsync(_coreDate!);
            Track(context);
            ((SkUiDatePopupRequest)LeakPopupPresenter.Shared.Last!).CompleteDate(new DateTime(2026, 5, 5));
            await context.SettleAsync();
            await context.TapAsync(_coreTime!);
            Track(context);
            ((SkUiTimePopupRequest)LeakPopupPresenter.Shared.Last!).SetTime(new TimeSpan(8, 15, 30));
            LeakPopupPresenter.Shared.Dismiss();
            await context.SettleAsync();
            // Closed with a popup open.
            _time!.IsOpen = true;
            await context.SettleAsync();
        }

        /// <summary>Each opening's content must go once its popup has gone.</summary>
        private static void Track(LeakScenarioContext context)
        {
            if (LeakPopupPresenter.Shared.Last?.Content is { } content)
                context.Track(content, "date or time popup content");
        }

        public override string? CheckInteraction() =>
            _date?.Date != new DateTime(2026, 4, 6) ? $"the date picker has {_date?.Date}, not the date completed"
            : _time?.Time != new TimeSpan(10, 30, 0) ? $"the time picker has {_time?.Time}, not the accepted draft"
            : _dateTime?.Date is not null ? "the date and time picker was not cleared"
            : _coreDate?.Date != new DateTime(2026, 5, 5) ? "the Core date picker's date was not applied"
            : _coreTime?.Time != new TimeSpan(8, 15, 30) ? "the Core time picker's time was not applied"
            : _changes == 0 ? "no change was reported"
            : null;
    }

    private sealed class CalendarPopupsRun : LeakScenarioRun
    {
        /// <summary>Long-lived blackout dates and a rule, shared by every run (as an app's).</summary>
        private static readonly ObservableCollection<DateTime> Holidays = [new DateTime(2026, 12, 25), new DateTime(2026, 12, 26)];
        private static readonly Func<DateTime, bool> Weekdays = date => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

        private SkUiDatePicker? _date;
        private SkUiDateTimePicker? _dateTime;
        private SkUiDateRangePicker? _range;
        private SkUiCoreDateRangePicker? _coreRange;
        private int _changes;

        public override View Build(LeakScenarioContext context)
        {
            _date = context.Track(new SkUiDatePicker
            {
                Title = "Date", Date = new DateTime(2026, 11, 10), BlackoutDates = Holidays, PopupPresenter = LeakPopupPresenter.Shared,
                PopupStyle = SkUiDatePickerPopupStyle.Calendar, DateEnabled = Weekdays
            }, "calendar date picker");
            _date.DateSelected += (_, _) => _changes++;
            _dateTime = context.Track(new SkUiDateTimePicker
            {
                Title = "Meeting", Date = new DateTime(2026, 11, 10, 9, 0, 0), BlackoutDates = Holidays, PopupPresenter = LeakPopupPresenter.Shared,
                PopupStyle = SkUiDatePickerPopupStyle.Calendar, DateEnabled = Weekdays, UpdateMode = SkUiPickerUpdateMode.WhenFinished
            }, "calendar date and time picker");
            _dateTime.DateSelected += (_, _) => _changes++;
            _range = context.Track(new SkUiDateRangePicker
            {
                Title = "Stay", BlackoutDates = Holidays, PopupPresenter = LeakPopupPresenter.Shared, UpdateMode = SkUiPickerUpdateMode.WhenFinished,
                MaximumRangeDays = 14, AllowsDisabledDaysInRange = false, DateEnabled = Weekdays
            }, "date range picker");
            _range.ValueChanged += (_, _) => _changes++;
            _coreRange = context.Track(new SkUiCoreDateRangePicker().SetBlackoutDates(Holidays).SetDateEnabled(Weekdays), "core date range picker");
            _coreRange.SetPopupPresenter(LeakPopupPresenter.Shared);
            var stack = new SkUiVerticalStackLayout { Spacing = 12, Padding = new Thickness(12) };
            stack.Children.Add(_date);
            stack.Children.Add(_dateTime);
            stack.Children.Add(_range);
            stack.Children.Add(new SkUiCoreHost().SetContent(_coreRange));
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            // The date: tapped open, the calendar laid out, a date completed through the request.
            await context.TapAsync(_date!);
            Track(context);
            var date = (SkUiDatePopupRequest)LeakPopupPresenter.Shared.Last!;
            var calendar = (SkUiView)date.Content!;
            calendar.Measure(320, 480);
            calendar.Arrange(new Rect(0, 0, 320, 480));
            date.CompleteDate(new DateTime(2026, 11, 12));
            await context.SettleAsync();
            // Opened again and dismissed.
            _date!.IsOpen = true;
            Track(context);
            LeakPopupPresenter.Shared.Dismiss();
            await context.SettleAsync();
            // The date and time: laid out (the calendar over the time wheels), a draft accepted.
            await context.TapAsync(_dateTime!);
            Track(context);
            var dateTime = (SkUiDatePopupRequest)LeakPopupPresenter.Shared.Last!;
            var popup = (SkUiView)dateTime.Content!;
            popup.Measure(320, 640);
            popup.Arrange(new Rect(0, 0, 320, 640));
            dateTime.SetDate(new DateTime(2026, 11, 13, 14, 30, 0));
            dateTime.Accept();
            await context.SettleAsync();
            // The range: a draft accepted.
            await context.TapAsync(_range!);
            Track(context);
            var range = (SkUiValuePopupRequest<SkUiDateRange?>)LeakPopupPresenter.Shared.Last!;
            var body = (SkUiView)range.Content!;
            body.Measure(320, 480);
            body.Arrange(new Rect(0, 0, 320, 480));
            range.SetValue(new SkUiDateRange(new DateTime(2026, 11, 16), new DateTime(2026, 11, 20)));
            range.Accept();
            await context.SettleAsync();
            // The Core twin: completed.
            await context.TapAsync(_coreRange!);
            Track(context);
            ((SkUiValuePopupRequest<SkUiDateRange?>)LeakPopupPresenter.Shared.Last!).Complete(new SkUiDateRange(new DateTime(2026, 11, 2), new DateTime(2026, 11, 4)));
            await context.SettleAsync();
            // Closed with a popup open.
            _range!.IsOpen = true;
            await context.SettleAsync();
        }

        /// <summary>Each opening's content must go once its popup has gone.</summary>
        private static void Track(LeakScenarioContext context)
        {
            if (LeakPopupPresenter.Shared.Last?.Content is { } content)
                context.Track(content, "calendar popup content");
        }

        public override string? CheckInteraction() =>
            _date?.Date != new DateTime(2026, 11, 12) ? $"the date picker has {_date?.Date}, not the date completed"
            : _dateTime?.Date != new DateTime(2026, 11, 13, 14, 30, 0) ? $"the date and time picker has {_dateTime?.Date}, not the draft accepted"
            : _range?.Value != new SkUiDateRange(new DateTime(2026, 11, 16), new DateTime(2026, 11, 20)) ? "the range picker's draft was not accepted"
            : _coreRange?.Value != new SkUiDateRange(new DateTime(2026, 11, 2), new DateTime(2026, 11, 4)) ? "the Core range picker's range was not applied"
            : _changes == 0 ? "no change was reported"
            : null;
    }

    private sealed class CalendarRun : LeakScenarioRun
    {
        /// <summary>Long-lived blackout dates, a rule and a day style shared by every run (as an app's holidays and events).</summary>
        private static readonly ObservableCollection<DateTime> Holidays = [new DateTime(2026, 12, 25), new DateTime(2026, 12, 26)];
        private static readonly Func<DateTime, bool> Weekdays = date => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
        private static readonly SkUiImageSource Avatar = SkUiImageSource.FromStream(LeakImages.CachedStream(SKColors.Teal), "leak-calendar-avatar");
        private static readonly Func<DateTime, SkUiCalendarDayStyle?> Events = date => date.Day % 5 == 0
            ? new SkUiCalendarDayStyle { Markers = [SkUiCalendarMarker.Dot(Colors.Blue), SkUiCalendarMarker.Caption("Event"), SkUiCalendarMarker.Image(Avatar)] }
            : null;

        private SkUiCalendar? _calendar;
        private SkUiCoreCalendar? _core;
        private int _changes;

        public override View Build(LeakScenarioContext context)
        {
            _calendar = context.Track(new SkUiCalendar
            {
                DisplayDate = new DateTime(2026, 11, 1), FirstDayOfWeek = DayOfWeek.Monday, BlackoutDates = Holidays, WidthRequest = 280,
                DateEnabled = Weekdays, DayStyle = Events, DayMarkerAreaHeight = 4 // small rows: both calendars stay on the surface
            }, "calendar");
            _calendar.SelectionChanged += (_, _) => _changes++;
            _core = context.Track(new SkUiCoreCalendar().SetDisplayDate(new DateTime(2026, 11, 1)).SetFirstDayOfWeek(DayOfWeek.Monday)
                .SetBlackoutDates(Holidays).SetDateEnabled(Weekdays).SetDayStyle(Events).SetDayMarkerAreaHeight(4)
                .SetSelectionMode(SkUiCalendarSelectionMode.Range), "core calendar");
            _core.SelectionChanged += (_, _) => _changes++;
            var stack = new SkUiVerticalStackLayout { Spacing = 12, Padding = new Thickness(12) };
            stack.Children.Add(_calendar);
            stack.Children.Add(new SkUiCoreHost { WidthRequest = 280 }.SetContent(_core));
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            // The center of a 280-wide November page with Monday weeks is Thursday the 12th.
            await context.TapAsync(_calendar!);
            await context.DragAsync(_calendar!, -200, 0);
            await context.SettleAsync();
            _calendar!.DisplayMode = SkUiCalendarDisplayMode.Year;
            await context.TapAsync(_calendar);
            await context.PinchAsync(_calendar, spread: -15);
            await context.SettleAsync();
            await context.TapAsync(_core!);
            await context.TapAsync(_core!);
            await context.DragAsync(_core!, -200, 0);
            await context.SettleAsync();
            // Closed mid-slide.
            _calendar.GoToNext();
            _core!.GoToNext();
        }

        public override string? CheckInteraction() =>
            _changes == 0 ? "no selection change was reported"
            : _core?.SelectedRange is null ? "the Core calendar's range was not chosen"
            : null;
    }

    private sealed class CarouselRun : LeakScenarioRun
    {
        private SkUiCarouselView? _carousel;
        private SkUiIndicatorView? _indicator;
        private int _positions;
        private int _loads;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 6; index++)
                LeakItems.Shared.Add($"Card {index}");
            _indicator = context.Track(new SkUiIndicatorView { HeightRequest = 24 }, "carousel indicator");
            _carousel = context.Track(new SkUiCarouselView
            {
                ItemsSource = LeakItems.Shared,
                ItemExtent = 160,
                ItemEffect = LeakCarouselEffects.CoverFlow,
                IndicatorView = _indicator,
                PositionChangedCommand = LeakCommands.Shared,
                RemainingItemsThresholdReachedCommand = LeakCommands.Shared,
                ItemTemplate = new DataTemplate(Card)
            }, "carousel");
            _carousel.PositionChanged += (_, _) => _positions++;
            _carousel.RemainingItemsThresholdReached += (_, _) => _loads++;
            var grid = new SkUiGrid { RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)] };
            Grid.SetRow(_indicator, 1);
            grid.Children.Add(_carousel);
            grid.Children.Add(_indicator);
            return Root(grid);
        }

        private static SkUiBorder Card()
        {
            var label = new SkUiLabel { TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
            label.SetBinding(SkUiLabel.TextProperty, static (string text) => text);
            return new SkUiBorder { Background = LeakColors.Accent, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }, Content = label };
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var carousel = _carousel!;
            await context.SettleAsync();
            // Forward past the middle copy of the looping strip: moved back while flinging.
            for (var swipe = 0; swipe < 8; swipe++)
            {
                await context.DragAsync(carousel, -220, 0, durationMs: 60);
                await context.WaitAsync(500);
            }
            await context.TapAsync(_indicator!); // the middle indicator
            await context.WaitAsync(400);
            carousel.Position = 1;
            await context.WaitAsync(400);
            LeakItems.Shared.Add("Card added");
            LeakItems.Shared.RemoveAt(0);
            await context.SettleAsync();
            carousel.ItemEffect = new SkUiScaleEffect();
            carousel.Loop = false;
            carousel.RemainingItemsThreshold = 1;
            carousel.IsScrollAnimated = false;
            carousel.Position = LeakItems.Shared.Count - 1; // the end: the threshold asks for more
            await context.SettleAsync();
            carousel.ItemEffect = LeakCarouselEffects.CoverFlow;
            await context.DragAsync(carousel, 220, 0, durationMs: 60); // closes mid-fling
        }

        public override string? CheckInteraction() =>
            _positions >= 8 && _loads >= 1 ? null : $"Position changed {_positions} times (expected 8 or more), loaded {_loads} times (expected 1 or more).";
    }

    private sealed class CarouselAutoPlayRun : LeakScenarioRun
    {
        private SkUiCarouselView? _carousel;
        private int _positions;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 5; index++)
                LeakItems.Shared.Add($"Card {index}");
            var indicator = context.Track(new SkUiIndicatorView { HeightRequest = 24 }, "autoplay indicator");
            _carousel = context.Track(new SkUiCarouselView
            {
                ItemsSource = LeakItems.Shared,
                PeekAreaInsets = new Thickness(40, 0),
                ItemSpacing = 8,
                AutoPlayInterval = TimeSpan.FromMilliseconds(400),
                IndicatorView = indicator,
                PositionChangedCommand = LeakCommands.Shared,
                ItemTemplate = new DataTemplate(() => context.Track(Text("", 18), "autoplay card"))
            }, "autoplay carousel");
            _carousel.PositionChanged += (_, _) => _positions++;
            var grid = new SkUiGrid { RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)] };
            Grid.SetRow(indicator, 1);
            grid.Children.Add(_carousel);
            grid.Children.Add(indicator);
            return Root(grid);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            // A few steps on its own, then close right as the next one starts (its scroll animating, the timer pending).
            for (var wait = 0; wait < 200 && _positions < 3; wait++)
                await context.WaitAsync(16);
            var before = _positions;
            for (var wait = 0; wait < 100 && _positions == before; wait++)
                await context.WaitAsync(16);
        }

        public override string? CheckInteraction() =>
            _positions >= 4 ? null : $"The carousel stepped {_positions} times on its own (expected 4 or more).";
    }

    private sealed class CoreCarouselRun : LeakScenarioRun
    {
        private SkUiCoreCarouselView? _carousel;
        private SkUiCoreIndicatorView? _indicator;
        private int _positions;
        private int _loads;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 6; index++)
                LeakItems.Shared.Add($"Card {index}");
            _carousel = context.Track(new SkUiCoreCarouselView(), "core carousel");
            _carousel.SetItemsSource(LeakItems.Shared).SetItemExtent(160).SetItemEffect(LeakCarouselEffects.CoverFlow)
                .SetItemFactory(_ => context.Track(new SkUiCoreLabel().SetHorizontalTextAlignment(TextAlignment.Center), "core carousel card"),
                    static (node, item) => ((SkUiCoreLabel)node).SetText(item as string));
            _carousel.SetHeight(200);
            _carousel.PositionChanged += (_, _) => _positions++;
            _carousel.RemainingItemsThresholdReached += (_, _) => _loads++;
            _indicator = context.Track(new SkUiCoreIndicatorView(), "core carousel indicator").SetCarousel(_carousel);
            _indicator.SetHeight(24);
            var stack = new SkUiCoreVerticalStackLayout();
            stack.Add(_carousel);
            stack.Add(_indicator);
            return Root(new SkUiCoreHost().SetContent(stack));
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var carousel = _carousel!;
            await context.SettleAsync();
            for (var swipe = 0; swipe < 8; swipe++)
            {
                await context.DragAsync(carousel, -220, 0, durationMs: 60);
                await context.WaitAsync(500);
            }
            _indicator!.SetPosition(2); // as a tap on the third indicator
            await context.WaitAsync(400);
            carousel.SetPosition(1);
            await context.WaitAsync(400);
            LeakItems.Shared.Add("Card added");
            LeakItems.Shared.RemoveAt(0);
            await context.SettleAsync();
            carousel.SetItemsPerSnapPoint(2);
            await context.SettleAsync();
            carousel.SetItemsPerSnapPoint(1).SetItemEffect(new SkUiScaleEffect()).SetLoop(false).SetRemainingItemsThreshold(1).SetIsScrollAnimated(false);
            carousel.SetPosition(LeakItems.Shared.Count - 1); // the end: the threshold asks for more
            await context.SettleAsync();
            carousel.SetItemEffect(LeakCarouselEffects.CoverFlow);
            await context.DragAsync(carousel, 220, 0, durationMs: 60); // closes mid-fling
        }

        public override string? CheckInteraction() =>
            _positions >= 8 && _loads >= 1 ? null : $"Position changed {_positions} times (expected 8 or more), loaded {_loads} times (expected 1 or more).";
    }

    private sealed class TabViewRun : LeakScenarioRun
    {
        private SkUiTabView? _tabs;
        private int _changes;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 30; index++)
                LeakItems.Shared.Add($"Row {index}");
            _tabs = context.Track(new SkUiTabView(), "tab view");
            _tabs.SelectionChanged += (_, _) => _changes++;
            var list = context.Track(new SkUiCollectionView { ItemsSource = LeakItems.Shared, SelectionChangedCommand = LeakCommands.Shared }, "tab list");
            _tabs.AddTab(new SkUiTabItem("List", list));
            _tabs.AddTab(new SkUiTabItem { Header = "Template", BadgeText = "3", ContentTemplate = new DataTemplate(() => context.Track(Text("Made once", 18), "template pane")) });
            _tabs.AddTab(new SkUiTabItem("Off", Text("Disabled", 18)) { IsEnabled = false, Icon = LeakIcons.Shared });
            _tabs.AddTab(new SkUiTabItem("Last", Text("Last pane", 18))
            {
                HeaderTemplate = new DataTemplate(() => context.Track(new SkUiButton { Text = "Own header", Command = LeakCommands.Shared }, "own tab header"))
            });
            _tabs.HeaderTemplate = new DataTemplate(() =>
            {
                var header = context.Track(new SkUiLabel { Padding = new Thickness(12, 0) }, "tab header");
                header.SetBinding(SkUiLabel.TextProperty, static (SkUiTabItem tab) => tab.Header);
                return header;
            });
            return Root(_tabs);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var tabs = _tabs!;
            await context.SettleAsync();
            for (var swipe = 0; swipe < 3; swipe++)
            {
                await context.DragAsync(tabs, -220, 0, durationMs: 60);
                await context.WaitAsync(500);
            }
            await context.DragAsync(tabs, 220, 0, durationMs: 60);
            await context.WaitAsync(500);
            tabs.SelectedIndex = 0;
            await context.WaitAsync(400);
            tabs.AddTab(new SkUiTabItem("Added", Text("Added pane", 18)));
            tabs.Tabs.RemoveAt(3);
            tabs.SelectedIndex = tabs.Tabs.Count - 1;
            await context.WaitAsync(400);
            tabs.HeaderTemplate = new DataTemplate(() => context.Track(Text("Replaced header", 14), "replaced tab header"));
            tabs.TabStripPlacement = SkUiTabStripPlacement.Bottom;
            tabs.TabWidthMode = SkUiSegmentWidthMode.Content;
            await context.SettleAsync();
            await context.DragAsync(tabs, 220, 0, durationMs: 60); // closes mid-fling
        }

        public override string? CheckInteraction() =>
            _changes >= 4 ? null : $"The selection changed {_changes} times (expected 4 or more).";
    }

    private sealed class ChipsRun : LeakScenarioRun
    {
        private readonly List<SkUiChipGroup> _groups = [];
        private SkUiCoreChipGroup? _core;
        private SkUiChip? _badged;
        private SkUiCoreChip? _coreChip;
        private int _events;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            foreach (var item in new[] { "One", "Two", "Three", "Four" })
                LeakItems.Shared.Add(item);
            var stack = new SkUiVerticalStackLayout { Spacing = 12 };
            var input = context.Track(new SkUiChipGroup { ItemsSource = LeakItems.Shared, ChipKind = SkUiChipKind.Input, SelectionMode = SkUiChipSelectionMode.None },
                "input chip group");
            input.ChipRemoved += (_, args) =>
            {
                _events++;
                LeakItems.Shared.Remove((string)args.Item!);
            };
            var filters = context.Track(new SkUiChipGroup { ItemsSource = new[] { "Approved", "Pending", "Rejected" } }, "filter chip group");
            filters.SelectionChanged += (_, _) => _events++;
            var single = context.Track(new SkUiChipGroup
            {
                ItemsSource = LeakItems.Shared, SelectionMode = SkUiChipSelectionMode.Single, Wraps = false, Padding = new Thickness(16, 0)
            }, "scrolling chip group");
            single.SelectionChanged += (_, _) => _events++;
            _groups.AddRange([input, filters, single]);
            _badged = context.Track(new SkUiChip { Text = "Inbox", BadgeText = "12", ImageSource = LeakIcons.Shared, Command = LeakCommands.Shared }, "badged chip");
            _badged.RemoveCommand = LeakCommands.Shared;
            _core = context.Track(new SkUiCoreChipGroup().SetItemsSource(LeakItems.Shared).SetItemDisplay(static item => $"Item {item}"), "core chip group");
            _core.SelectionChanged += (_, _) => _events++;
            var coreChip = _coreChip = context.Track(new SkUiCoreChip().SetKind(SkUiChipKind.Input).SetRemoveCommand(LeakCommands.Shared), "core chip");
            coreChip.SetImageSource(LeakIcons.Shared);
            coreChip.SetText("Core");
            var nodes = new SkUiCoreVerticalStackLayout().SetSpacing(12);
            nodes.Add(_core);
            nodes.Add(coreChip);
            foreach (var group in _groups)
                stack.Children.Add(group);
            stack.Children.Add(_badged);
            stack.Children.Add(new SkUiCoreHost().SetContent(nodes));
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.SettleAsync();
            // The shared icon decodes off the UI thread the first time (or after the memory cache was cleared), maybe queued
            // behind other decodes: loaded before the page closes, as a load still queued then would hold its chips.
            await context.WaitForAsync(Task.WhenAll(_badged!.ImageLoadingTask, _coreChip!.ImageLoadingTask));
            foreach (var chip in _groups[1].Chips.Concat(_groups[2].Chips))
            {
                await context.TapAsync(chip);
                await context.WaitAsync(40);
            }
            await context.TapAsync(_badged!);
            _groups[0].Chips[0].Remove();
            _core!.Chips[0].Remove();
            LeakItems.Shared.Add("Five");
            _groups[2].SelectedItem = "Five";
            _core.SetSelectedItems(["Two"]);
            await context.SettleAsync();
            _groups[1].Wraps = false;
            _groups[2].Wraps = true;
            _core.SetWraps(false);
            await context.SettleAsync();
            await context.LongPressAsync(_groups[1].Chips[0], release: false); // closes with a chip held
        }

        public override string? CheckInteraction() =>
            _badged!.ImageLoadingTask is not { IsCompletedSuccessfully: true } || _coreChip!.ImageLoadingTask is not { IsCompletedSuccessfully: true }
                ? "A chip's icon did not finish loading."
            // A failed load also completes the task (the error is the slot's): a chip shows an image only after a successful one.
            : _badged.CachedImage is null || _coreChip.CachedImage is null ? "A chip's icon failed to load."
            : _events >= 6 ? null : $"Chips raised {_events} selection and removal events (expected 6 or more).";
    }

    /// <summary>Long-lived sheet options a placed sheet binds to (a view model that outlives its pages).</summary>
    private sealed class LeakSheetOptions
    {
        public bool Dismissible => true;
    }

    private sealed class SheetRun : LeakScenarioRun
    {
        private static readonly LeakSheetOptions Options = new();

        private SkUiSheet? _sheet;
        private SkUiSheet? _earlier;
        private SkUiButton? _open;
        private SkUiPicker? _picker;
        private int _closes;
        private object? _result;

        public override View Build(LeakScenarioContext context)
        {
            var list = new SkUiVerticalStackLayout();
            for (var row = 0; row < 30; row++)
                list.Children.Add(new SkUiButton { Text = $"Row {row}", Command = LeakCommands.Shared });
            _open = context.Track(new SkUiButton { Text = "Open" }, "page button");
            _picker = context.Track(new SkUiPicker { Title = "Fruit", ItemsSource = new[] { "Apple", "Pear" }, PopupPresenter = new SkUiSheetPopupPresenter() },
                "picker on the sheet presenter");
            _sheet = context.Track(new SkUiSheet
            {
                Title = "Breaks",
                Content = new SkUiScrollView { Content = list },
                Actions = new SkUiButton { Text = "Done", Command = LeakCommands.Shared }
            }, "placed sheet");
            _sheet.SetBinding(SkUiSheet.DismissOnScrimTapProperty, new Binding(nameof(LeakSheetOptions.Dismissible), BindingMode.OneWay, source: Options));
            _sheet.Closed += (_, _) => _closes++;
            // A sheet placed before the first one, opened from it: drawn over it while open.
            _earlier = context.Track(new SkUiSheet
            {
                Title = "More", Content = new SkUiButton { Text = "Over the first sheet", Command = LeakCommands.Shared }, Detents = [SkUiSheetDetent.FitContent]
            },
                "sheet opened from a sheet");
            var page = new SkUiVerticalStackLayout { Children = { _open, _picker } };
            return Root(new SkUiGrid { Children = { page, _earlier, _sheet } });
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var sheet = _sheet!;
            await context.SettleAsync();
            sheet.IsOpen = true;
            await context.WaitAsync(400);
            sheet.SelectedDetentIndex = 1;
            await context.WaitAsync(400);
            await context.DragAsync(sheet.Content!, 0, -200); // the list scrolls
            await context.DragAsync(sheet.Content!, 0, 500); // back to its top, then the sheet
            await context.WaitAsync(1000); // the sheet settles (dragged away, it closes)
            // Opened from the open sheet: one placed earlier, then a dialog from the sheet's content, each over the one before.
            sheet.IsOpen = true;
            await context.WaitAsync(400);
            _earlier!.IsOpen = true;
            await context.WaitAsync(400);
            _stackState = $"first open={sheet.IsOpen}, second open={_earlier.IsOpen}, shown=[{string.Join(", ", SkUiDiagnostics.GetSurfaceRoot(_open!)?.SurfaceOverlay.Shown.Select(view => ((SkUiSheet)view).Title ?? "?") ?? [])}]";
            _sawStack = sheet.IsOpen && SkUiDiagnostics.GetSurfaceRoot(_open!) is { } stackRoot && stackRoot.SurfaceOverlay.Shown.Count >= 2
                && ReferenceEquals(stackRoot.SurfaceOverlay.Shown[^1], _earlier);
            var nested = SkUiSheet.ShowAsync<bool>(_earlier.Content as SkUiView ?? _open!, new SkUiLabel { Text = "Sure?" },
                configured => configured.Presentation = SkUiSheetPresentation.Dialog);
            await context.WaitAsync(300);
            if (SkUiDiagnostics.GetSurfaceRoot(_open!) is { } nestedRoot && nestedRoot.SurfaceOverlay.Views.Count > 0
                && nestedRoot.SurfaceOverlay.Views[^1] is SkUiSheet dialogOverSheets)
                dialogOverSheets.Close(true);
            await context.WaitForAsync(nested);
            _earlier.Dismiss();
            await context.WaitAsync(400);
            sheet.Dismiss(); // as the scrim
            await context.WaitAsync(400);

            var shown = SkUiSheet.ShowAsync<string>(_open!, new SkUiButton { Text = "Pick", Command = LeakCommands.Shared },
                configured => configured.Title = "Shown");
            await context.WaitAsync(400);
            if (SkUiDiagnostics.GetSurfaceRoot(_open!) is { } root && root.SurfaceOverlay.Views.Count > 0 && root.SurfaceOverlay.Views[0] is SkUiSheet over)
                over.Close("chosen");
            await context.WaitForAsync(shown);
            _result = shown.IsCompletedSuccessfully ? shown.Result : null;

            var dialog = SkUiSheet.ShowAsync<bool>(_open!, new SkUiLabel { Text = "Delete?" }, configured => configured.Presentation = SkUiSheetPresentation.Dialog);
            await context.WaitAsync(300);
            if (SkUiDiagnostics.GetSurfaceRoot(_open!) is { } dialogRoot && dialogRoot.SurfaceOverlay.Views.Count > 0
                && dialogRoot.SurfaceOverlay.Views[0] is SkUiSheet card)
                card.Close(true);
            await context.WaitForAsync(dialog);

            _picker!.IsOpen = true;
            await context.WaitAsync(400);
            _picker.IsOpen = false;
            await context.WaitAsync(400);

            sheet.IsOpen = true; // closed mid-motion
            await context.WaitAsync(50);
        }

        public override string? CheckInteraction() =>
            _closes >= 1 && Equals(_result, "chosen") && _sawStack ? null
            : $"The sheet closed {_closes} times, ShowAsync gave '{_result}' and the sheet opened from a sheet was {(_sawStack ? "" : "not ")}on top ({_stackState}; expected a close, 'chosen' and on top).";

        private bool _sawStack;
        private string? _stackState;
    }

    private sealed class SegmentedControlRun : LeakScenarioRun
    {
        private readonly List<SkUiSegmentedControl> _drawn = [];
        private readonly List<SkUiCoreSegmentedControl> _core = [];
        private SkUiCoreHost? _host;
        private int _changes;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            foreach (var item in new[] { "One", "Two", "Three" })
                LeakItems.Shared.Add(item);
            var stack = new SkUiVerticalStackLayout { Spacing = 12 };
            var nodes = new SkUiCoreVerticalStackLayout().SetSpacing(12);
            for (var bound = 0; bound < 2; bound++)
            {
                var drawn = context.Track(new SkUiSegmentedControl { Command = LeakCommands.Shared }, "segmented control");
                var core = context.Track(new SkUiCoreSegmentedControl().SetCommand(LeakCommands.Shared), "core segmented control");
                if (bound == 0)
                {
                    drawn.SetSegments("Day", "Week", "Month");
                    core.SetSegments("Day", "Week", "Month");
                    drawn.Segments[0].Icon = LeakIcons.Shared;
                    core.Segments[0].SetIcon(LeakIcons.Shared);
                }
                else
                {
                    drawn.ItemDisplayBinding = LeakDisplayBindings.Name;
                    drawn.ItemsSource = new[] { context.Track(new LeakDisplayItem("Red"), "segment item"), context.Track(new LeakDisplayItem("Blue"), "segment item") };
                    core.SetItemDisplay(static item => $"Item {item}").SetItemsSource(LeakItems.Shared);
                }
                drawn.SelectedIndex = 0;
                core.SetSelectedIndex(0);
                drawn.SelectionChanged += (_, _) => _changes++;
                core.SelectionChanged += (_, _) => _changes++;
                _drawn.Add(drawn);
                _core.Add(core);
                stack.Children.Add(drawn);
                nodes.Add(core);
            }
            _host = new SkUiCoreHost().SetContent(nodes);
            stack.Children.Add(_host);
            return Root(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.SettleAsync();
            foreach (var control in _drawn.Cast<object>().Concat(_core))
            {
                await context.TapAsync(control); // the middle of the control
                await context.WaitAsync(60);
            }
            _drawn[0].SelectedIndex = 2;
            _core[0].SetSelectedIndex(2);
            _drawn[0].Segments.Add(new SkUiSegment("Year") { IsEnabled = false });
            _core[0].Segments.Add(new SkUiCoreSegment("Year").SetIsEnabled(false));
            await context.SettleAsync();
            _drawn[0].Segments.RemoveAt(0);
            _core[0].Segments.RemoveAt(0);
            LeakItems.Shared.Add("Four");
            LeakItems.Shared.RemoveAt(0);
            _drawn[1].ItemDisplayBinding = null;
            _drawn[1].ItemsSource = LeakItems.Shared;
            await context.WaitAsync(400);
            _drawn[0].SelectedIndex = 0; // closes while the markers slide
            _core[0].SetSelectedIndex(0);
            await context.SettleAsync();
        }

        public override string? CheckInteraction() =>
            _changes >= 6 ? null : $"The selection changed {_changes} times (expected 6 or more).";
    }

    private sealed class CoreTabViewRun : LeakScenarioRun
    {
        private SkUiCoreTabView? _tabs;
        private int _changes;

        public override View Build(LeakScenarioContext context)
        {
            _tabs = context.Track(new SkUiCoreTabView(), "core tab view");
            _tabs.SelectionChanged += (_, _) => _changes++;
            var list = new SkUiCoreVerticalStackLayout();
            for (var index = 0; index < 30; index++)
                list.Add(context.Track(new SkUiCoreButton().SetCommand(LeakCommands.Shared).SetText($"Row {index}"), "core tab row"));
            _tabs.AddTab(new SkUiCoreTabItem("List", context.Track(new SkUiCoreScrollView(), "core tab list").SetContent(list)));
            _tabs.AddTab(new SkUiCoreTabItem("Factory", () => context.Track(new SkUiCoreLabel().SetText("Made once"), "factory pane")).SetBadgeText("3"));
            _tabs.AddTab(new SkUiCoreTabItem("Off", new SkUiCoreLabel().SetText("Disabled")).SetIsEnabled(false).SetIcon(LeakIcons.Shared));
            _tabs.AddTab(new SkUiCoreTabItem("Last", new SkUiCoreLabel().SetText("Last pane"))
                .SetHeaderContent(context.Track(new SkUiCoreButton().SetCommand(LeakCommands.Shared).SetText("Own header"), "own core tab header")));
            _tabs.SetHeaderFactory(tab => context.Track(new SkUiCoreLabel().SetText(tab.Header), "core tab header"));
            return Root(new SkUiCoreHost().SetContent(_tabs));
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var tabs = _tabs!;
            await context.SettleAsync();
            for (var swipe = 0; swipe < 3; swipe++)
            {
                await context.DragAsync(tabs, -220, 0, durationMs: 60);
                await context.WaitAsync(500);
            }
            await context.DragAsync(tabs, 220, 0, durationMs: 60);
            await context.WaitAsync(500);
            tabs.SetSelectedIndex(0);
            await context.WaitAsync(400);
            tabs.AddTab(new SkUiCoreTabItem("Added", new SkUiCoreLabel().SetText("Added pane")));
            tabs.Tabs.RemoveAt(3);
            tabs.SetSelectedIndex(tabs.Tabs.Count - 1);
            await context.WaitAsync(400);
            tabs.SetHeaderFactory(tab => context.Track(new SkUiCoreLabel().SetText("Replaced " + tab.Header), "replaced core tab header"));
            tabs.SetTabStripPlacement(SkUiTabStripPlacement.Bottom).SetTabWidthMode(SkUiSegmentWidthMode.Content);
            await context.SettleAsync();
            await context.DragAsync(tabs, 220, 0, durationMs: 60); // closes mid-fling
        }

        public override string? CheckInteraction() =>
            _changes >= 4 ? null : $"The selection changed {_changes} times (expected 4 or more).";
    }

    private sealed class CollectionViewGroupedRun : LeakScenarioRun
    {
        private SkUiCollectionView? _list;
        private int _collapsed;

        public override View Build(LeakScenarioContext context)
        {
            LeakGroups.Shared.Clear();
            LeakGroups.Selected.Clear();
            for (var group = 0; group < 12; group++)
                LeakGroups.Shared.Add(new LeakGroups.Group($"Group {group}", Enumerable.Range(0, 9).Select(item => $"Item {group}.{item}")));
            _list = context.Track(new SkUiCollectionView
            {
                IsGrouped = true,
                ItemsSource = LeakGroups.Shared,
                Span = 2,
                SpanSpacing = 4,
                IsStickyGroupHeader = true,
                AllowGroupExpandCollapse = true,
                SelectionMode = SkUiSelectionMode.Multiple,
                SelectedItems = LeakGroups.Selected,
                LoadMoreMode = SkUiLoadMoreMode.Auto,
                LoadMoreCommand = LeakCommands.Shared,
                GroupHeaderTemplate = new DataTemplate(() =>
                {
                    var header = context.Track(Text("", 15), "group header view");
                    header.HeightRequest = 32;
                    header.SetBinding(SkUiLabel.TextProperty, nameof(LeakGroups.Group.Name));
                    return header;
                }),
                ItemTemplate = new DataTemplate(() =>
                {
                    var cell = context.Track(Text("", 13), "grid cell view");
                    cell.HeightRequest = 44;
                    cell.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
                    return cell;
                })
            }, "grouped collection view");
            _list.GroupCollapsed += (_, _) => _collapsed++;
            return Root(_list);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var list = _list!;
            await context.SettleAsync();
            await context.TapAsync(list.GetRealizedView(0)!);
            await context.TapAsync(list.GetRealizedView(1)!);
            await context.DragAsync(list, 0, -400, durationMs: 80); // fling: the sticky header follows
            await context.WaitAsync(300);
            await context.WaitForAsync(list.ScrollToGroup(LeakGroups.Shared[8], ScrollToPosition.Start, animated: true));
            list.CollapseGroup(LeakGroups.Shared[8]);
            list.ExpandGroup(LeakGroups.Shared[8]);
            list.CollapseGroup(LeakGroups.Shared[2]);
            LeakGroups.Shared.Insert(0, new LeakGroups.Group("New", ["Fresh 1", "Fresh 2", "Fresh 3"]));
            LeakGroups.Shared[5].RemoveAt(0);
            LeakGroups.Shared[5].Add("Late");
            LeakGroups.Shared.RemoveAt(3);
            list.IsLoadMoreActive = false;
            await context.SettleAsync();
            list.ItemTemplate = new DataTemplate(() =>
            {
                var cell = context.Track(Text("", 12), "grid cell view (second template)");
                cell.HeightRequest = 52;
                cell.SetBinding(SkUiLabel.TextProperty, Binding.SelfPath);
                return cell;
            });
            await context.SettleAsync();
            await context.DragAsync(list, 0, -400, durationMs: 60); // closes mid-fling
        }

        public override string? CheckInteraction() =>
            _collapsed >= 2 && LeakGroups.Selected.Count == 2 ? null
                : $"Groups collapsed {_collapsed} times, {LeakGroups.Selected.Count} items selected.";
    }

    // ---- Input ------------------------------------------------------------------------------------------------

    private sealed class GesturesRun : LeakScenarioRun
    {
        private readonly HashSet<string> _seen = [];
        private SkUiLabel? _target;
        private SkUiCoreBox? _coreTarget;

        public override View Build(LeakScenarioContext context)
        {
            _target = new SkUiLabel
            {
                Text = "Gesture target", HeightRequest = 180, Background = LeakColors.Surface, TextColor = LeakColors.Ink,
                HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center,
                SwipeDirections = SwipeDirection.Left | SwipeDirection.Right,
                TappedCommand = LeakCommands.Shared, LongPressedCommand = LeakCommands.Shared
            };
            _target.Tapped += (_, _) => _seen.Add("tap");
            _target.DoubleTapped += (_, _) => _seen.Add("double tap");
            _target.LongPressed += (_, _) => _seen.Add("long press");
            _target.Swiped += (_, _) => _seen.Add("swipe");
            _target.PinchUpdated += (_, _) => _seen.Add("pinch");
            _coreTarget = new SkUiCoreBox();
            _coreTarget.SetColor(LeakColors.SampleB).SetHeight(140);
            _coreTarget.Tapped += (_, _) => _seen.Add("core tap");
            _coreTarget.PanUpdated += (_, _) => _seen.Add("core pan");
            var host = new SkUiCoreHost { HeightRequest = 140 };
            host.SetContent(_coreTarget);
            return Root(new SkUiVerticalStackLayout { Spacing = 12, Padding = new Thickness(12), Children = { _target, host } });
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.TapAsync(_target!);
            await context.WaitAsync(SkUiGestureSettings.DoubleTapTimeout.TotalMilliseconds + 50);
            await context.DoubleTapAsync(_target!);
            await context.WaitAsync(SkUiGestureSettings.DoubleTapTimeout.TotalMilliseconds + 50);
            await context.LongPressAsync(_target!);
            await context.DragAsync(_target!, 160, 0, durationMs: 80); // swipe
            await context.PinchAsync(_target!);
            await context.TapAsync(_coreTarget!);
            await context.DragAsync(_coreTarget!, 60, 40, durationMs: 300); // pan
            // A finger still down (long press pending) when the page closes.
            await context.LongPressAsync(_target!, release: false);
            await context.DragAsync(_coreTarget!, 30, 0, release: false);
        }

        public override string? CheckInteraction()
        {
            string[] expected = ["tap", "double tap", "long press", "swipe", "pinch", "core tap", "core pan"];
            var missing = expected.Where(kind => !_seen.Contains(kind)).ToList();
            return missing.Count == 0 ? null : $"Not raised: {string.Join(", ", missing)}.";
        }
    }

    // ---- Rendering --------------------------------------------------------------------------------------------

    private sealed class AnimationsRun : LeakScenarioRun
    {
        private readonly List<SkUiBox> _boxes = [];
        private SkUiCoreBox? _coreBox;
        private SkUiVerticalStackLayout? _stack;

        public override View Build(LeakScenarioContext context)
        {
            _stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            for (var index = 0; index < 4; index++)
            {
                var box = new SkUiBox { Color = LeakColors.Accent, HeightRequest = 40, WidthRequest = 80, Opacity = index == 0 ? 0 : 1 };
                _boxes.Add(box);
                _stack.Children.Add(box);
            }
            _stack.Children.Add(new SkUiActivityIndicator { IsRunning = true, HeightRequest = 40, WidthRequest = 40 });
            _coreBox = new SkUiCoreBox();
            _coreBox.SetColor(LeakColors.SampleA).SetHeight(40);
            var host = new SkUiCoreHost { HeightRequest = 60 };
            host.SetContent(_coreBox);
            _stack.Children.Add(host);
            return Root(_stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            _fadeIn = _boxes[0].AnimateAsync(SkUiAnimatableProperty.Opacity, 1, 400); // fade-in from 0
            _ = _boxes[1].AnimateAsync(SkUiAnimatableProperty.TranslationX, 120, 5000);
            _ = _boxes[2].AnimateAsync(SkUiAnimatableProperty.Rotation, 360, 5000);
            _ = _boxes[3].AnimateAsync(SkUiAnimatableProperty.Scale, 1.5, 5000);
            _ = _coreBox!.AnimateAsync(SkUiAnimatableProperty.TranslationX, 100, 5000);
            await context.WaitAsync(250);
            // A node detached while its animation is queued and while another one runs.
            var queued = new SkUiBox { Color = LeakColors.SampleB, HeightRequest = 20 };
            _stack!.Children.Add(queued);
            await context.SettleAsync();
            _ = queued.AnimateAsync(SkUiAnimatableProperty.Opacity, 0, 5000);
            _stack.Children.Remove(queued);
            context.TrackDetached(queued);
            var rotating = _boxes[2];
            _boxes.RemoveAt(2);
            _stack.Children.Remove(rotating);
            context.TrackDetached(rotating);
            await context.WaitForAsync(_fadeIn);
        }

        private Task<bool>? _fadeIn;

        public override string? CheckInteraction() =>
            _fadeIn is { IsCompletedSuccessfully: true, Result: true } && _boxes[0].Opacity > 0.99
                ? null
                : $"The fade-in did not run to completion (opacity {_boxes[0].Opacity:F2}).";
    }

    private sealed class ImageFadeRun : LeakScenarioRun
    {
        private const int Fade = 5000; // still fading when the page closes
        // Warming decodes the images, which may queue behind other tests' decodes (a busy CI runner) for longer than
        // WaitForAsync's default: the views would then join those loads, completing off the UI thread headless (no fade).
        private const int WarmTimeoutMs = 30_000;
        // PNGs, not font glyphs: Linux CI has no system fonts to draw a glyph with.
        private static readonly ImageSource Placeholder = LeakImages.Cached(SKColors.LightGray);
        private static readonly SKColor[] FadeColors = [SKColors.Teal, SKColors.Purple, SKColors.Gold, SKColors.Olive];
        private readonly List<SkUiImage> _images = [];
        private readonly string?[] _loads = new string?[FadeColors.Length];
        private SkUiCoreImage? _coreImage;
        private SkUiCoreHost? _host;
        private SkUiVerticalStackLayout? _stack;
        private int _uiThread;
        private bool _faded;
        private string? _problem;

        public override View Build(LeakScenarioContext context)
        {
            _stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            for (var index = 0; index < 3; index++)
            {
                SkUiImage image = index == 2 ? new SkUiImageButton() : new SkUiImage();
                image.WidthRequest = image.HeightRequest = 48;
                image.LoadingPlaceholder = context.LongLived(Placeholder);
                image.SetFadeAnimation(true, Fade).SetFadeAnimationForCachedImages(true); // other runs may have cached the images
                _images.Add(image);
                _stack.Children.Add(image);
            }
            _coreImage = new SkUiCoreImage().SetFadeAnimation(true, Fade).SetFadeAnimationForCachedImages(true);
            _host = new SkUiCoreHost { HeightRequest = 48 };
            _host.SetContent(_coreImage);
            _stack.Children.Add(_host);
            return Root(_stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            // In the memory cache first, so the loads below complete on the UI thread, also headless (where a load from
            // a file completes on the thread pool, with no dispatcher to marshal back to, and does not fade).
            var warm = Task.WhenAll(FadeColors.Select(color => new SkUiCoreImage().SetSourceFile(LeakImages.CachedPath(color)).LoadingTask));
            await context.WaitForAsync(warm, WarmTimeoutMs);
            var warmed = warm.IsCompleted;
            // Drawn (committed): loads from now on fade in. A slow device can take more than one frame to get there.
            for (var frame = 0; frame < 60 && !_images.Append<ISkUiTransitionHost>(_coreImage!).All(host => host.TransitionClock is not null); frame++)
                await context.SettleAsync();
            // A CI machine may have Reduce Motion on, which shows images at once: the fades are what this run is about.
            // Devices only: headless the system never reduces motion, and other test classes set the override themselves.
            var systemReduced = SkUiMotion.IsMotionReduced;
            var reduceMotion = SkUiMotion.ReduceMotion;
            if (context.IsDevice)
                SkUiMotion.ReduceMotion = false;
            _uiThread = Environment.CurrentManagedThreadId;
            for (var index = 0; index < _images.Count; index++)
                _images[index].LoadingFinished += RecordLoad(index);
            _coreImage!.LoadingFinished += RecordLoad(_loads.Length - 1);
            try
            {
                for (var index = 0; index < _images.Count; index++)
                    _images[index].Source = LeakImages.Cached(FadeColors[index]);
                _coreImage!.SetSourceFile(LeakImages.CachedPath(FadeColors[^1]));
            }
            finally
            {
                SkUiMotion.ReduceMotion = reduceMotion; // fades already running go on
            }
            await context.WaitForAsync(Task.WhenAll(_images.Select(image => image.LoadingTask).Append(_coreImage.LoadingTask)));
            _faded = _images.All(image => image.IsFadingIn) && _coreImage.IsFadingIn;
            if (!_faded)
                _problem = string.Join("; ", _images.Append<ISkUiTransitionHost>(_coreImage).Select(host =>
                    $"{host.GetType().Name}: fading {(host is SkUiImage image ? image.IsFadingIn : _coreImage.IsFadingIn)}, " +
                    $"drawn {host.TransitionClock is not null}, loaded {(host is SkUiImage view ? view.CachedImage : _coreImage.CachedImage) is not null}, " +
                    $"load {_loads[host is SkUiImage loaded ? _images.IndexOf(loaded) : _loads.Length - 1] ?? "not finished"}")
                    .Append($"memory cache warmed: {warmed}, motion reduced by the system: {systemReduced}"));
            await context.WaitAsync(100);
            var removed = _images[0];
            _images.RemoveAt(0);
            _stack!.Children.Remove(removed);
            context.TrackDetached(removed);
            var core = _coreImage;
            _coreImage = null;
            _host!.SetContent(null);
            context.TrackDetached(core);
            await context.SettleAsync();
        }

        // Why an image did not fade, recorded where its load finishes (for the failure message): where the image came from,
        // whether the load completed off the UI thread, motion, and whether a fade started (and ended before the check).
        // The index is fixed when subscribing: the handler holds no view (removed views must be collectable) and does not
        // look one up in _images, which the UI thread changes while a late load may finish on the thread pool.
        private EventHandler<SkUiImageLoadFinishedEventArgs> RecordLoad(int index) => (sender, args) =>
        {
            var (fading, drawn) = sender is SkUiImage image
                ? (image.IsFadingIn, ((ISkUiTransitionHost)image).TransitionClock is not null)
                : (((SkUiCoreImage)sender!).IsFadingIn, ((ISkUiTransitionHost)sender).TransitionClock is not null);
            _loads[index] = $"{args.Status} from {args.Origin?.ToString() ?? "-"}" +
                $"{(Environment.CurrentManagedThreadId == _uiThread ? "" : " off the UI thread")}" +
                $"{(SkUiImageSlot.CompletingWithoutDispatcher ? " without a dispatcher" : "")} (then fading {fading}, drawn {drawn}, " +
                $"motion reduced {SkUiMotion.IsMotionReduced})";
        };

        public override string? CheckInteraction() => _faded ? null : $"The images did not fade in ({_problem}).";
    }

    private sealed class SurfaceReplacedRun : LeakScenarioRun
    {
        private ContentView? _holder;

        public override View Build(LeakScenarioContext context)
        {
            _holder = new ContentView { Content = Surface(hardware: true) };
            return _holder;
        }

        private static SkUiContentView Surface(bool hardware)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            stack.Children.Add(Text(hardware ? "GPU surface" : "Software surface", 18));
            stack.Children.Add(new SkUiButton { Text = "Button", HeightRequest = 44, Command = LeakCommands.Shared });
            stack.Children.Add(new SkUiActivityIndicator { IsRunning = true, HeightRequest = 40, WidthRequest = 40 });
            var root = Root(stack);
            root.HwAccelerated = hardware;
            return root;
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            if (!context.IsDevice)
                return; // about handlers and platform surfaces; headless hosts only the first surface
            foreach (var hardware in new[] { false, true })
            {
                var old = (SkUiContentView)_holder!.Content;
                await context.TapAsync(((SkUiVerticalStackLayout)old.Content!).Children[1]);
                // The discarded surface, its handler, platform view and what the handler owned must go while the page lives.
                var discarded = LeakTracker.TrackTree(old);
                _holder.Content = Surface(hardware);
                old.DisconnectHandlers();
                await context.WaitAsync(300);
                foreach (var entry in discarded)
                    if (entry.Reference.Target is { } target)
                        context.TrackDetached(target, entry.Label + " (replaced)");
            }
        }
    }

    /// <summary>
    /// MAUI disconnects handlers when a page goes, not when a view leaves a layout: a removed surface keeps its handler and
    /// platform views, and must still be collectable (on Apple, nothing natively retained may hold the tree strongly).
    /// </summary>
    private sealed class SurfaceRemovedRun : LeakScenarioRun
    {
        private Grid? _grid;

        public override View Build(LeakScenarioContext context)
        {
            _grid = new Grid { RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Star)], RowSpacing = 8 };
            AddSurfaces();
            return _grid;
        }

        private void AddSurfaces()
        {
            _grid!.Add(Surface(hardware: true), 0, 0);
            _grid.Add(Surface(hardware: false), 0, 1);
        }

        private static SkUiContentView Surface(bool hardware)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            stack.Children.Add(Text(hardware ? "GPU surface" : "Software surface", 18));
            stack.Children.Add(new SkUiButton { Text = "Button", HeightRequest = 44, Command = LeakCommands.Shared });
            stack.Children.Add(new SkUiEntry { Placeholder = "Drawn entry", HeightRequest = 44 });
            stack.Children.Add(new SkUiMauiContentView { Content = new Label { Text = "Native label", TextColor = LeakColors.Ink }, HeightRequest = 30 });
            stack.Children.Add(new SkUiActivityIndicator { IsRunning = true, HeightRequest = 40, WidthRequest = 40 });
            var root = Root(stack);
            root.HwAccelerated = hardware;
            return root;
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            if (!context.IsDevice)
                return; // about handlers and platform views
            foreach (var focused in new[] { false, true })
            {
                var removed = _grid!.Children.OfType<SkUiContentView>().ToList();
                foreach (var surface in removed)
                {
                    var stack = (SkUiVerticalStackLayout)surface.Content!;
                    await context.TapAsync(stack.Children[1]);
                    if (focused)
                        ((SkUiEntry)stack.Children[2]).Focus();
                }
                await context.SettleAsync();
                // The removed surfaces, their handlers, platform views and what the handlers own must go while the page lives.
                var discarded = removed.SelectMany(surface => LeakTracker.TrackTree(surface)).ToList();
                _grid.Clear();
                AddSurfaces();
                await context.WaitAsync(300);
                foreach (var entry in discarded)
                    if (entry.Reference.Target is { } target)
                        context.TrackDetached(target, entry.Label + " (removed)");
            }
        }
    }

    private sealed class MoveRun : LeakScenarioRun
    {
        private SkUiContentView? _first;
        private SkUiContentView? _second;
        private SkUiVerticalStackLayout? _moving;
        private SkUiButton? _button;
        private int _clicks;

        public override View Build(LeakScenarioContext context)
        {
            _button = new SkUiButton { Text = "Moving button", HeightRequest = 44, Command = LeakCommands.Shared };
            _button.Clicked += (_, _) => _clicks++;
            var list = new SkUiVerticalStackLayout { Spacing = 2 };
            for (var index = 0; index < 20; index++)
                list.Children.Add(Text($"Moving row {index}", 12));
            var entryHost = new SkUiMauiContentView { Content = new Entry { Placeholder = "Moving entry" }, HeightRequest = 44 };
            _moving = new SkUiVerticalStackLayout
            {
                Spacing = 6, Padding = new Thickness(8),
                Children = { _button, entryHost, new SkUiScrollView { Content = list, HeightRequest = 120 } }
            };
            _first = new SkUiContentView { Content = _moving, HeightRequest = 280, Background = Colors.White };
            _second = new SkUiContentView { HeightRequest = 280, Background = LeakColors.Surface };
            return new VerticalStackLayout { Spacing = 8, Children = { _first, _second } };
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.TapAsync(_button!);
            for (var round = 0; round < 2; round++)
            {
                _first!.Content = null;
                _second!.Content = _moving;
                await context.WaitAsync(150);
                await context.TapAsync(_button!);
                _second.Content = null;
                _first.Content = _moving;
                await context.WaitAsync(150);
                await context.TapAsync(_button!);
            }
        }

        public override string? CheckInteraction() => _clicks >= 5 ? null : $"{_clicks} clicks, expected 5.";
    }

    // ---- Core -------------------------------------------------------------------------------------------------

    private sealed class CustomActionsRun : LeakScenarioRun
    {
        /// <summary>As from a style in the app's resources: must not keep the cards alive.</summary>
        private static readonly SkUiAccessibilityActions Shared = [new SkUiAccessibilityAction { Text = "Archive", Command = LeakCommands.Shared }];
        private static readonly System.Collections.ObjectModel.ObservableCollection<SkUiCoreAccessibilityAction> CoreShared =
            [new SkUiCoreAccessibilityAction { Text = "Archive", Command = LeakCommands.Shared }];

        private readonly List<SkUiBorder> _cards = [];
        private readonly List<SkUiCoreBorder> _coreCards = [];
        private SkUiVerticalStackLayout? _stack;
        private SkUiCoreVerticalStackLayout? _coreStack;
        private int _invoked;
        private int _performed;

        public override View Build(LeakScenarioContext context)
        {
            _stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            for (var index = 0; index < 3; index++)
            {
                var card = new SkUiBorder { HeightRequest = 40, Content = Text($"Card {index}", 13), BindingContext = new object() };
                SkUiAccessibility.SetCustomActions(card, Shared);
                _cards.Add(card);
                _stack.Children.Add(card);
            }
            SkUiAccessibility.SetCustomActions(_cards[2], [new SkUiAccessibilityAction("Share", () => _invoked++) { Command = LeakCommands.Shared }]);
            _coreStack = new SkUiCoreVerticalStackLayout();
            for (var index = 0; index < 2; index++)
            {
                var card = new SkUiCoreBorder();
                card.SetAccessibilityActions(CoreShared).SetHeight(40);
                _coreCards.Add(card);
                _coreStack.Add(card);
            }
            _stack.Children.Add(new SkUiCoreHost().SetContent(_coreStack));
            return Root(_stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            if (SkUiSemantics.RootOf(_cards[0]) is not { } root)
                return;
            var owner = root.SemanticsOwner ?? new SkUiSemanticsOwner(root);
            void PerformAll()
            {
                foreach (var node in owner.Tree.Flatten().Where(node => node.CustomActions is not null).ToArray())
                    if (owner.PerformCustom(node.Id, SkUiCustomActionKey.Of(node.CustomActions, 0)))
                        _performed++;
            }
            PerformAll();
            Shared[0].Text = "Put away";
            CoreShared[0].Text = "Put away";
            Shared.Add(new SkUiAccessibilityAction { Text = "Pin" });
            PerformAll();
            await context.SettleAsync();
            _stack!.Children.Remove(_cards[0]);
            context.TrackDetached(_cards[0]);
            _cards.RemoveAt(0);
            _coreStack!.Remove(_coreCards[0]);
            context.TrackDetached(_coreCards[0]);
            _coreCards.RemoveAt(0);
            Shared.RemoveAt(1);
            Shared[0].Text = "Archive";
            CoreShared[0].Text = "Archive";
            await context.SettleAsync();
        }

        public override string? CheckInteraction() => (_performed, _invoked) == (10, 2) ? null : $"Expected 10 actions performed and 2 invoked, got {_performed} and {_invoked}.";
    }

    private sealed class AccessibilityRun : LeakScenarioRun
    {
        /// <summary>Long-lived object kept in a tag: the tag must not keep the view alive.</summary>
        private static readonly object _sharedTag = new();
        private readonly List<SkUiButton> _buttons = [];
        private SkUiVerticalStackLayout? _rows;
        private SkUiSlider? _slider;
        private SkUiCoreButton? _core;
        private int _clicks;
        private int _reports;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            var heading = Text("Accessible form", 18);
            SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
            stack.Children.Add(heading);
            _rows = new SkUiVerticalStackLayout { Spacing = 4 };
            for (var index = 1; index <= 4; index++)
            {
                var button = new SkUiButton { Text = $"Row {index}", HeightRequest = 40, Tag = _sharedTag, TabIndex = index };
                SemanticProperties.SetHint(button, "Opens the row");
                button.Clicked += OnClicked;
                _buttons.Add(button);
                _rows.Children.Add(button);
            }
            stack.Children.Add(_rows);
            _slider = new SkUiSlider { Maximum = 10, Value = 5 };
            SemanticProperties.SetDescription(_slider, "Volume");
            stack.Children.Add(_slider);
            _core = new SkUiCoreButton { Text = "Core", Tag = _sharedTag };
            _core.SetSemanticHint("Core hint").SetHeight(40);
            _core.Tapped += (_, _) => _clicks++;
            stack.Children.Add(new SkUiCoreHost().SetContent(_core));
            return Root(stack);
        }

        private void OnClicked(object? sender, EventArgs e) => _clicks++;

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            if (SkUiSemantics.RootOf(_buttons[0]) is not { } root)
                return;
            // A semantics tree reporting its changes, as a screen reader's bridge keeps one.
            var owner = root.SemanticsOwner ?? new SkUiSemanticsOwner(root);
            owner.Changed += OnSemanticsChanged;
            var focus = root.FocusManager;
            _buttons[0].Focus();
            focus.KeyDown(SkUiKey.Space);
            focus.KeyDown(SkUiKey.Tab);
            focus.KeyDown(SkUiKey.Enter);
            _slider!.Focus();
            focus.KeyDown(SkUiKey.Right);
            focus.KeyDown(SkUiKey.Left);
            _core!.Focus();
            focus.KeyDown(SkUiKey.Space);
            if (owner.Tree.Find(_buttons[3]) is { } element)
                owner.Perform(element.Id, SkUiSemanticsActions.Activate);
            _buttons[3].SetSemanticFocus();
            await context.SettleAsync();
            _buttons[2].Focus();
            owner.Invalidate();
            owner.Flush();
            // The reader goes away, the tree it read stays cached; then the focused row is removed. Focus is cleared, and
            // the row must be collectable while the surface lives (no cached tree may keep it).
            owner.Changed -= OnSemanticsChanged;
            _rows!.Children.Remove(_buttons[2]);
            context.TrackDetached(_buttons[2]);
            _buttons.RemoveAt(2);
            await context.SettleAsync();
        }

        private void OnSemanticsChanged(bool structure, IReadOnlyList<int> changed) => _reports++;

        public override string? CheckInteraction() =>
            _clicks < 4 ? $"Expected at least 4 activations, got {_clicks}." : _reports == 0 ? "The semantics tree reported no change." : null;
    }

    private sealed class CoreSheetRun : LeakScenarioRun
    {
        private SkUiCoreButton? _anchor;
        private SkUiCoreHost? _host;
        private object? _result;
        private int _shows;
        private bool _sawStack;

        public override View Build(LeakScenarioContext context)
        {
            _anchor = context.Track(new SkUiCoreButton(), "Core sheet anchor");
            _anchor.SetText("Open");
            _anchor.SetCommand(LeakCommands.Shared);
            var column = new SkUiCoreVerticalStackLayout().SetSpacing(8).SetPadding(new Thickness(10));
            column.Add(_anchor);
            _host = new SkUiCoreHost().SetContent(column);
            return Root(_host);
        }

        private SkUiCoreScrollView List(LeakScenarioContext context)
        {
            var rows = new SkUiCoreVerticalStackLayout();
            for (var row = 0; row < 30; row++)
            {
                var button = context.Track(new SkUiCoreButton(), "Core sheet row");
                button.SetText($"Row {row}");
                button.SetCommand(LeakCommands.Shared);
                button.SetHeight(40); // text measures empty on hosts without fonts (Linux CI)
                rows.Add(button);
            }
            var scroll = new SkUiCoreScrollView();
            scroll.SetContent(rows);
            return scroll;
        }

        private static SkUiCoreButton Action(LeakScenarioContext context, string text)
        {
            var button = context.Track(new SkUiCoreButton(), "Core sheet action");
            button.SetText(text);
            button.SetCommand(LeakCommands.Shared);
            return button;
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var anchor = _anchor!;
            await context.SettleAsync();
            SkUiCoreSheet? shown = null;
            var list = List(context);
            var first = SkUiCoreSheet.ShowAsync<string>(anchor, list, sheet =>
            {
                shown = context.Track(sheet, "Core sheet from ShowAsync");
                sheet.SetTitle("Breaks").SetActions(Action(context, "Done"));
                sheet.Opened += (_, _) => _shows++;
            });
            // Until open, not a fixed time: a slow emulator's open can outlast one, and a sheet closed while opening never raises Opened.
            await context.WaitForAsync(shown!.OpenAsync());
            shown.SelectedDetentIndex = 1;
            await context.WaitAsync(400);
            await context.DragAsync(list, 0, -200); // the list scrolls
            await context.DragAsync(list, 0, 200); // back to its top, then the sheet
            await context.WaitAsync(600);
            shown.Close("chosen");
            await context.WaitForAsync(first);
            _result = first.IsCompletedSuccessfully ? first.Result : null;

            // A sheet the app built, shown twice.
            var built = context.Track(new SkUiCoreSheet(), "Core sheet the app built").SetContent(new SkUiCoreBox().SetHeight(120));
            built.Opened += (_, _) => _shows++;
            for (var time = 0; time < 2; time++)
            {
                var again = built.ShowAsync<bool>(anchor);
                await context.WaitForAsync(built.OpenAsync());
                built.Close(true);
                await context.WaitForAsync(again);
            }

            // A dialog closed by Back, a side sheet dismissed (as the scrim).
            var dialog = SkUiCoreSheet.ShowAsync<bool>(anchor, new SkUiCoreBox().SetHeight(80), sheet =>
            {
                shown = context.Track(sheet, "Core dialog");
                sheet.SetPresentation(SkUiSheetPresentation.Dialog).SetTitle("Delete?").SetActions(Action(context, "Delete"));
            });
            await context.WaitAsync(300);
            shown.OnBackPressed();
            await context.WaitForAsync(dialog);
            var side = SkUiCoreSheet.ShowAsync<bool>(anchor, new SkUiCoreBox(), sheet => shown = context.Track(sheet.SetEdge(SkUiSheetEdge.End), "Core side sheet"));
            await context.WaitAsync(400);
            shown.Dismiss();
            await context.WaitForAsync(side);

            // An SkUi sheet over a Core sheet.
            var under = SkUiCoreSheet.ShowAsync<bool>(anchor, new SkUiCoreBox().SetHeight(120), sheet => shown = context.Track(sheet, "Core sheet under an SkUi sheet"));
            await context.WaitForAsync(shown.OpenAsync());
            SkUiSheet? overSheet = null;
            var over = SkUiSheet.ShowAsync<bool>(_host!, new SkUiLabel { Text = "Over" }, sheet => overSheet = context.Track(sheet, "SkUi sheet over a Core sheet"));
            await context.WaitForAsync(overSheet!.OpenAsync());
            _sawStack = SkUiDiagnostics.GetSurfaceRoot(anchor) is { } root && root.ModalPane is SkUiSheet && root.SurfaceOverlay.Shown.Count == 2;
            if (SkUiDiagnostics.GetSurfaceRoot(anchor) is { } overRoot && overRoot.ModalPane is SkUiSheet top)
                top.Close(true);
            await context.WaitForAsync(over);
            shown.Close(false);
            await context.WaitForAsync(under);

            // Closed with a sheet open mid-motion.
            _ = SkUiCoreSheet.ShowAsync<bool>(anchor, new SkUiCoreBox().SetHeight(120), sheet => context.Track(sheet, "Core sheet left open"));
            await context.WaitAsync(50);
        }

        public override string? CheckInteraction() =>
            Equals(_result, "chosen") && _shows >= 3 && _sawStack ? null
            : $"ShowAsync gave '{_result}', sheets opened {_shows} times and an SkUi sheet over a Core sheet was {(_sawStack ? "" : "not ")}on top (expected 'chosen', at least 3 and on top).";
    }

    private sealed class CoreVirtualStackRun : LeakScenarioRun
    {
        private readonly List<WeakReference<SkUiCoreButton>> _created = [];
        private SkUiCoreVirtualStackLayout? _list;
        private SkUiCoreScrollView? _scroll;
        private SkUiCoreVirtualStackLayout? _strip;
        private SkUiCoreScrollView? _stripScroll;
        private int _realized;
        private int _released;
        private int _dropped;

        public override View Build(LeakScenarioContext context)
        {
            LeakItems.Shared.Clear();
            for (var index = 0; index < 2000; index++)
                LeakItems.Shared.Add($"Core item {index}");
            _list = new SkUiCoreVirtualStackLayout()
                .SetItemsSource(LeakItems.Shared)
                // A small release distance, so scrolling releases nodes (the pool keeps some for recycling).
                .SetReleaseFactor(0.5)
                .SetItemSpacing(2);
            SetFactory(context);
            _list.ItemRealized += (_, args) => _realized++;
            _list.ItemReleased += (_, _) => _released++;
            _scroll = new SkUiCoreScrollView();
            _scroll.SetContent(_list);
            _scroll.SetHeight(320);

            // Fixed widths: text measures empty on hosts without fonts (Linux CI).
            _strip = new SkUiCoreVirtualStackLayout().SetOrientation(StackOrientation.Horizontal).SetItemExtent(90).SetReleaseFactor(0.5)
                .SetItemFactory(index => index < 5000 ? context.Track(new SkUiCoreLabel().SetText($"Card {index}").SetFontSize(12), "Core horizontal virtual item") : null);
            _stripScroll = new SkUiCoreScrollView().SetOrientation(ScrollOrientation.Horizontal);
            _stripScroll.SetContent(_strip);
            _stripScroll.SetHeight(60);

            var column = new SkUiCoreVerticalStackLayout().SetSpacing(8).SetPadding(new Thickness(10));
            column.Add(_scroll);
            column.Add(_stripScroll);
            return new SkUiCoreHost().SetContent(column);
        }

        private void SetFactory(LeakScenarioContext context) =>
            _list!.SetItemFactory(_ =>
            {
                var button = context.Track(new SkUiCoreButton(), "Core virtual item node");
                button.SetCommand(LeakCommands.Shared);
                _created.Add(new WeakReference<SkUiCoreButton>(button));
                return button;
            }, static (node, item) =>
            {
                var text = (string?)item ?? "";
                // Fixed heights: text measures empty on hosts without fonts (Linux CI), which would leave nothing to scroll.
                var button = (SkUiCoreButton)node;
                button.SetText(text);
                button.SetCommandParameter(text);
                button.SetHeight(32 + text.Length % 4 * 12);
            }, static item => ((string?)item)?.Length % 2 == 0 ? "even" : "odd");

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.DragAsync(_scroll!, 0, -300, durationMs: 400);
            await context.DragAsync(_scroll!, 0, -400, durationMs: 80); // fling
            await context.WaitAsync(300);
            await context.WaitForAsync(_list!.ScrollToIndex(1200, ScrollToPosition.Start, animated: true));
            LeakItems.Shared.Insert(0, "Inserted");
            LeakItems.Shared.RemoveAt(1201);
            await context.SettleAsync();
            // The nodes of the old factory (realized and pooled ones) all go, whatever the timing of the scrolling.
            SetFactory(context);
            await context.SettleAsync();
            await context.DragAsync(_stripScroll!, -300, 0, durationMs: 80); // the strip flung sideways
            await context.WaitAsync(200);
            await context.DragAsync(_scroll!, 0, 400, durationMs: 80); // fling towards the start through estimated items
            await context.WaitAsync(200);
            await context.DragAsync(_scroll!, 0, -400, durationMs: 60); // closes mid-fling
            TrackDroppedNodes(context);
        }

        /// <summary>Nodes released (beyond the pool's cap, or by a factory change) must be collectable while the list is still shown.</summary>
        private void TrackDroppedNodes(LeakScenarioContext context)
        {
            var kept = new HashSet<SkUiCoreNode>(_list!.Engine.RecycledViews, ReferenceEqualityComparer.Instance);
            foreach (var node in _list.RealizedNodes)
                kept.Add(node);
            foreach (var reference in _created)
            {
                if (!reference.TryGetTarget(out var node))
                    _dropped++; // already collected while the list is shown: what the check is for
                else if (!kept.Contains(node))
                {
                    context.TrackDetached(node, "released Core virtual item node");
                    _dropped++;
                }
            }
        }

        public override string? CheckInteraction() =>
            _realized > 0 && _released > 0 && _dropped > 0 && _stripScroll!.ScrollX > 0 ? null
                : $"Items realized {_realized} times, released {_released} times; {_created.Count} nodes created, {_dropped} dropped; strip at x {_stripScroll!.ScrollX}.";
    }

    private sealed class CoreRun : LeakScenarioRun
    {
        private readonly List<SkUiCoreButton> _buttons = [];
        private readonly List<SkUiCoreToggleControl> _toggles = [];
        private SkUiCoreTable? _table;
        private SkUiCoreScrollView? _scroll;
        private SkUiCoreVerticalStackLayout? _rows;
        private int _clicks;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiCoreVerticalStackLayout().SetSpacing(6).SetPadding(new Thickness(10));
            for (var index = 0; index < 4; index++)
            {
                var button = new SkUiCoreButton();
                button.SetText($"Core button {index}").SetHeight(40);
                button.SetCommand(LeakCommands.Shared).SetCommandParameter(index);
                button.SetClicked(() => _clicks++);
                _buttons.Add(button);
                stack.Add(button);
            }
            _toggles.Add(new SkUiCoreSwitch());
            _toggles.Add(new SkUiCoreCheckBox());
            foreach (var toggle in _toggles)
            {
                toggle.SetHeight(32).SetWidth(56);
                toggle.CheckedChanged += (_, _) => _clicks++;
                stack.Add(toggle);
            }
            _table = new SkUiCoreTable()
                .SetRowDefinitions(Enumerable.Range(0, 4).Select(_ => new SkUiCoreRowDefinition(SkUiCoreGridLength.Auto)))
                .SetColumnDefinitions(Enumerable.Range(0, 4).Select(_ => new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)))
                .SetRowSeparatorColor(LeakColors.Border).SetColumnSeparatorColor(LeakColors.Border);
            for (var row = 0; row < 4; row++)
                for (var column = 0; column < 4; column++)
                    _table.Add(new SkUiCoreLabel().SetText($"{row},{column}").SetFontSize(12), row, column);
            _table.SetCellBackground(1, 1, LeakColors.Surface, 2, 2);
            stack.Add(_table);
            _rows = new SkUiCoreVerticalStackLayout().SetSpacing(2);
            // Fixed row heights: text measures empty on hosts without fonts (Linux CI), which would leave nothing to scroll.
            for (var index = 0; index < 30; index++)
                _rows.Add(new SkUiCoreLabel().SetText($"Core row {index}").SetFontSize(13).SetHeight(24));
            _scroll = new SkUiCoreScrollView();
            _scroll.SetContent(_rows);
            _scroll.SetHeight(200);
            stack.Add(_scroll);
            var host = new SkUiCoreHost();
            host.SetContent(stack);
            return host;
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            foreach (var button in _buttons)
                await context.TapAsync(button);
            foreach (var toggle in _toggles)
            {
                await context.TapAsync(toggle);
                await context.TapAsync(toggle);
            }
            await context.DragAsync(_scroll!, 0, -150, durationMs: 300);
            await context.DragAsync(_scroll!, 0, -200, durationMs: 60);
            await context.WaitAsync(300);
            for (var index = 0; index < 5; index++)
            {
                var row = _rows!.Children[0];
                _rows.Remove(row);
                context.TrackDetached(row);
            }
            _table!.SetColumnDefinitions([new SkUiCoreColumnDefinition(SkUiCoreGridLength.Auto), new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star),
                new SkUiCoreColumnDefinition(new SkUiCoreGridLength(60)), new SkUiCoreColumnDefinition(SkUiCoreGridLength.Star)]);
            LeakCommands.Shared.RaiseCanExecuteChanged();
            await context.SettleAsync();
        }

        public override string? CheckInteraction() =>
            _clicks < 8 ? $"{_clicks} Core clicks / toggles, expected 8." : _scroll!.ScrollY <= 0 ? "The Core scroll view did not scroll." : null;
    }

    private sealed class CoreStatesRun : LeakScenarioRun
    {
        private const string Loading = "Loading";
        private const string Error = "Error";
        private const string Skeleton = "Skeleton";
        private SkUiCoreStateContainer? _states;
        private string? _problem;

        // Long-lived, shared by every run (and frozen by the first one).
        private static readonly SkUiViewAnimation CoreStatesSlideIn = new([new(SkUiAnimatableProperty.TranslationY, from: 20), new(SkUiAnimatableProperty.Opacity, from: 0)], 160, Easing.CubicOut);

        public override View Build(LeakScenarioContext context)
        {
            var rows = new SkUiCoreVerticalStackLayout().SetSpacing(4);
            for (var index = 0; index < 6; index++)
                rows.Add(new SkUiCoreLabel().SetText($"Core row {index}").SetFontSize(13).SetHeight(24));
            _states = new SkUiCoreStateContainer()
                .SetContent(rows)
                .AddState(Loading, new SkUiCoreActivityIndicator().SetIsRunning(true).SetWidth(32).SetHeight(32))
                .AddState(Error, () =>
                {
                    var retry = new SkUiCoreButton();
                    retry.SetText("Retry").SetHeight(40);
                    retry.SetCommand(LeakCommands.Shared);
                    return retry;
                })
                .AddState(Skeleton, new SkUiCoreShimmer().SetSkeletonContent(new SkUiCoreShimmerBone { Width = 200, Height = 12, CornerRadius = 4 }));
            _states.SetPadding(new Thickness(12)).SetHeight(220);
            return new SkUiCoreHost().SetContent(_states);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            var states = _states!;
            foreach (var state in new[] { Loading, Error, Skeleton, null, Error })
            {
                states.SetCurrentState(state);
                await context.SettleAsync();
            }
            await context.TapAsync(states.States[Error]);
            var fade = states.ChangeStateWithAnimation(Loading);
            try
            {
                states.SetCurrentState(Skeleton);
                _problem = "a Core state change was accepted while an animated one ran";
            }
            catch (SkUiStateContainerException)
            {
            }
            await context.WaitForAsync(fade);
            await context.WaitForAsync(states.ChangeStateWithAnimation(null));
            // The shown state replaced, then removed: the nodes that left must go while the container lives on.
            states.SetCurrentState(Loading);
            context.TrackDetached(states.States[Loading], "replaced Core loading state");
            states.States[Loading] = new SkUiCoreLabel().SetText("Loading again").SetHeight(24);
            await context.SettleAsync();
            context.TrackDetached(states.States[Loading], "removed Core loading state");
            context.TrackDetached(states.States[Skeleton], "removed Core skeleton state");
            states.States.Remove(Loading);
            states.States.Remove(Skeleton);
            await context.SettleAsync();
            states.States.Add(Loading, () => new SkUiCoreLabel().SetText("Loading once more").SetHeight(24));
            await context.SettleAsync();
            // Automatic state change animations, retargeted while running and left running at close.
            states.SetBeforeStateChangeAnimation(SkUiViewAnimation.FadeOut(120)).SetAfterStateChangeAnimation(CoreStatesSlideIn);
            states.SetCurrentState(null);
            states.SetCurrentState(Error);
            states.SetCurrentState(null);
            for (var wait = 0; wait < 60 && !states.CanStateChange; wait++)
                await context.SettleAsync();
            if (states.ShownState is not null || states.ShownChild is not SkUiCoreVerticalStackLayout)
                _problem ??= "the Core container did not end with its content after automatic changes";
            states.SetCurrentState(Loading);
        }

        public override string? CheckInteraction() => _problem;
    }

    private sealed class ThemedTreesRun : LeakScenarioRun
    {
        private static readonly LightSkUiColorScheme Light = new();
        private static readonly DarkSkUiColorScheme Dark = new();
        private static readonly SkUiThemeColorScheme Pair = new(Light, Dark);

        private SkUiVerticalStackLayout? _stack;
        private SkUiContentView? _card;
        private SkUiContentView? _looks;
        private SkUiCoreVerticalStackLayout? _coreCard;
        private string? _problem;

        public override View Build(LeakScenarioContext context)
        {
            _card = new SkUiContentView { Content = new SkUiButton { Text = "The app's pair", Command = LeakCommands.Shared }, ColorScheme = Pair };
            _looks = new SkUiContentView { Content = new SkUiCheckBox { IsChecked = true }, ColorScheme = SkUiThemeColorScheme.Instance };
            _coreCard = new SkUiCoreVerticalStackLayout().Add(new SkUiCoreSwitch().SetIsToggled(true)).Add(new SkUiCoreLabel().SetText("Core"));
            _coreCard.SetColorScheme(Pair);
            _stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12), Children = { _card, _looks, new SkUiCoreHost().SetContent(_coreCard) } };
            return Root(_stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            if (Application.Current is { } app) // a device: headless there is no application
            {
                var theme = app.UserAppTheme;
                foreach (var (next, scheme) in new (AppTheme, SkUiColorScheme)[] { (AppTheme.Dark, Dark), (AppTheme.Light, Light) })
                {
                    app.UserAppTheme = next;
                    await context.SettleAsync();
                    if (!ReferenceEquals(scheme, _card!.EffectiveColorScheme) || !ReferenceEquals(scheme, _coreCard!.EffectiveColorScheme))
                        _problem = $"a card did not follow the {next} theme";
                }
                app.UserAppTheme = theme;
                await context.SettleAsync();
            }
            Light.Accent = Equals(Light.Accent, Colors.Teal) ? Colors.Navy : Colors.Teal;
            await context.SettleAsync();
            _stack!.Children.Remove(_card!);
            context.TrackDetached(_card!, "removed card");
            var moved = new SkUiContentView { ColorScheme = Pair };
            _stack.Children.Remove(_looks!);
            moved.Content = _looks!;
            _stack.Children.Add(moved);
            await context.SettleAsync();
            _looks!.ColorScheme = Dark;
            await context.SettleAsync();
            if (!ReferenceEquals(Dark, _looks.EffectiveColorScheme))
                _problem = "the card given a fixed scheme does not use it";
            _card = null;
        }

        public override string? CheckInteraction() => _problem;
    }

    private sealed class CoreExpanderRun : LeakScenarioRun
    {
        private readonly List<SkUiCoreExpander> _sections = [];
        private string? _problem;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiCoreVerticalStackLayout().SetSpacing(6).SetPadding(new Thickness(10));
            for (var index = 0; index < 3; index++)
            {
                var header = new SkUiCoreLabel().SetText($"Core section {index}").SetFontSize(14);
                header.SetHeight(32);
                var retry = new SkUiCoreButton();
                retry.SetText("Retry").SetHeight(36);
                retry.SetCommand(LeakCommands.Shared);
                var body = new SkUiCoreVerticalStackLayout().SetSpacing(4);
                body.Add(new SkUiCoreLabel().SetText($"Details {index}").SetFontSize(13).SetHeight(24));
                body.Add(retry);
                var section = new SkUiCoreExpander()
                    .SetHeader(header)
                    .SetContent(body)
                    .SetCommand(LeakCommands.Shared)
                    .SetLazyContentExpansion(index == 1)
                    .SetDirection(index == 2 ? SkUiExpandDirection.Up : SkUiExpandDirection.Down)
                    .SetAnimationLength(index == 0 ? 0u : 180u);
                _sections.Add(section);
                stack.Add(section);
            }
            return new SkUiCoreHost().SetContent(stack);
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            foreach (var section in _sections)
                await context.TapAsync(section.HeaderHost);
            await context.WaitAsync(250);
            _sections[1].SetIsExpanded(false); // reversed mid-animation
            _sections[1].SetIsExpanded(true);
            await context.WaitAsync(250);
            if (_sections.Any(section => !section.IsExpanded || section.Content?.Parent is null))
                _problem = "a Core section did not expand with its content attached";
            await context.TapAsync(((SkUiCoreVerticalStackLayout)_sections[0].Content!).Children[1]);
            // Content replaced while collapsed: the old content must go while the expander lives on.
            _sections[1].SetIsExpanded(false);
            await context.WaitAsync(250);
            context.TrackDetached(_sections[1].Content!, "replaced Core expander content");
            _sections[1].SetContent(new SkUiCoreLabel().SetText("New details").SetHeight(24));
            await context.SettleAsync();
            // Closed mid-collapse.
            _sections[2].SetIsExpanded(false);
        }

        public override string? CheckInteraction() => _problem;
    }

    // ---- Native -----------------------------------------------------------------------------------------------

    private sealed class OverlaysRun : LeakScenarioRun
    {
        private SkUiScrollView? _scroll;
        private SkUiMauiContentView? _replaced;
        private Entry? _focusEntry;

        public override View Build(LeakScenarioContext context)
        {
            var stack = new SkUiVerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
            for (var index = 0; index < 4; index++)
            {
                stack.Children.Add(Text($"Entry {index}"));
                var entry = new Entry { Placeholder = $"Entry {index}" };
                _focusEntry ??= entry;
                stack.Children.Add(Overlay(entry, 44));
                stack.Children.Add(new SkUiBox { Color = LeakColors.Surface, HeightRequest = 120 });
            }
            stack.Children.Add(Overlay(new Editor { Text = "Native editor", HeightRequest = 100 }, 100));
            _replaced = Overlay(new Entry { Placeholder = "Replaced entry" }, 44);
            stack.Children.Add(_replaced);
            stack.Children.Add(new SkUiBox { Color = LeakColors.Surface, HeightRequest = 400 });
            _scroll = new SkUiScrollView { Content = stack };
            return Root(_scroll);
        }

        private static SkUiMauiContentView Overlay(View content, double height) =>
            new() { Content = content, HeightRequest = height, ScrollMode = SkUiOverlayScrollMode.Snapshot };

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.DragAsync(_scroll!, 0, -250, durationMs: 400);
            await context.DragAsync(_scroll!, 0, -300, durationMs: 70); // fling: snapshots while moving
            await context.WaitAsync(600);
            await context.WaitForAsync(_scroll!.ScrollToAsync(0, 0, animated: true));
            if (context.IsDevice)
                await context.FocusAsync(_focusEntry!);
            // Replace an overlay's native content: the old control, its handler and platform view must go.
            var old = _replaced!.Content!;
            var oldHandler = old.Handler;
            var oldPlatformView = oldHandler?.PlatformView;
            _replaced.Content = new Entry { Placeholder = "New entry" };
            await context.WaitAsync(200);
            context.TrackDetached(old);
            if (oldHandler is not null)
                context.TrackDetached(oldHandler, $"{oldHandler.GetType().Name} (replaced overlay)");
            if (oldPlatformView is not null)
                context.TrackDetached(oldPlatformView, $"{oldPlatformView.GetType().Name} (replaced overlay)");
            await context.DragAsync(_scroll, 0, -200, durationMs: 60); // closes mid-fling, snapshots showing
        }

        public override string? CheckInteraction() => _scroll!.ScrollY > 0 ? null : "The overlay list did not scroll.";
    }

    private sealed class NestingRun : LeakScenarioRun
    {
        private SkUiScrollView? _list;
        private SkUiScrollView? _carousel;
        private SkUiCoreScrollView? _core;

        public override View Build(LeakScenarioContext context)
        {
            var rows = new SkUiVerticalStackLayout { Spacing = 4, Padding = new Thickness(6) };
            // Fixed row heights: text measures empty on hosts without fonts (Linux CI), which would leave nothing to scroll.
            for (var index = 0; index < 20; index++)
            {
                var row = Text($"List row {index}", 13);
                row.HeightRequest = 28;
                rows.Children.Add(row);
            }
            _list = new SkUiScrollView { Content = rows };
            var cards = new SkUiHorizontalStackLayout { Spacing = 8, Padding = new Thickness(8) };
            for (var index = 0; index < 30; index++)
                cards.Children.Add(new SkUiButton { Text = $"Card {index}", WidthRequest = 110 });
            _carousel = new SkUiScrollView { Orientation = ScrollOrientation.Horizontal, Content = cards };
            var coreRows = new SkUiCoreVerticalStackLayout().SetSpacing(4).SetPadding(new Thickness(8));
            for (var index = 0; index < 12; index++)
                coreRows.Add(new SkUiCoreLabel().SetText($"Core row {index}").SetHeight(28));
            _core = new SkUiCoreScrollView();
            _core.SetContent(coreRows);
            var stack = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(12) };
            stack.Children.Add(Surface(_list, 200, hardware: true));
            stack.Children.Add(new Label { Text = "Native filler", HeightRequest = 200 });
            stack.Children.Add(Surface(_carousel, 90, hardware: false));
            stack.Children.Add(Surface(new SkUiCoreHost().SetContent(_core), 180, hardware: true));
            stack.Children.Add(new Label { Text = "More native filler", HeightRequest = 400 });
            return new ScrollView { Content = stack };
        }

        private static SkUiContentView Surface(ISkUiView content, double height, bool hardware)
        {
            var surface = new SkUiContentView { HeightRequest = height, Background = Colors.White, Content = content };
            surface.HwAccelerated = hardware;
            return surface;
        }

        public override async Task InteractAsync(LeakScenarioContext context)
        {
            await context.DragAsync(_list!, 0, -150, durationMs: 300);
            await context.DragAsync(_carousel!, -200, 0, durationMs: 70);
            await context.DragAsync(_core!, 0, -120, durationMs: 300);
            await context.WaitAsync(300);
        }

        public override string? CheckInteraction() =>
            _list!.ScrollY > 0 && _carousel!.ScrollX > 0 && _core!.ScrollY > 0
                ? null
                : $"Offsets: list {_list.ScrollY:F0}, carousel {_carousel!.ScrollX:F0}, core {_core!.ScrollY:F0}.";
    }

    // ---- Self-test ----------------------------------------------------------------------------------------------

    private sealed class DeliberateLeakRun : LeakScenarioRun
    {
        internal static readonly List<object> Retained = [];

        public override View Build(LeakScenarioContext context)
        {
            var root = Root(Text("This surface is retained on purpose"));
            root.AutomationId = DeliberateLeakMarker;
            Retained.Add(root);
            return root;
        }
    }
}

/// <summary>A long-lived selection store, as a view model or service that outlives screens.</summary>
public sealed class LeakSelection
{
    public static LeakSelection Shared { get; } = new();

    public int Count { get; private set; }

    public void Record(SkUiCoreRadioButton radio) => Count++;
}

/// <summary>A command that outlives every page, like one on an app-wide view model.</summary>
public static class LeakCommands
{
    public static SharedCommand Shared { get; } = new();

    public sealed class SharedCommand : ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public int Executions { get; private set; }

        /// <summary>Subscribed CanExecuteChanged listeners (weak listeners of collected controls are pruned on the next raise).</summary>
        public int ListenerCount => CanExecuteChanged?.GetInvocationList().Length ?? 0;

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => Executions++;

        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>A collection that outlives every scenario, like a view model's list: bound layouts must not stay reachable from it.</summary>
/// <summary>
/// A popup presenter that outlives every scenario (as an app's): it shows nothing, keeps the last request, and closes when
/// asked or dismissed. Pickers must not stay reachable from it, nor from the request it keeps.
/// </summary>
public sealed class LeakPopupPresenter : ISkUiPopupPresenter
{
    public static LeakPopupPresenter Shared { get; } = new();

    private TaskCompletionSource? _shown;

    public SkUiPopupRequest? Last { get; private set; }

    public Task ShowAsync(SkUiPopupRequest request, CancellationToken cancellationToken)
    {
        Last = request;
        var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _shown = shown;
        cancellationToken.Register(() => shown.TrySetResult());
        return shown.Task;
    }

    /// <summary>A tap outside the popup: it closes without a choice.</summary>
    public void Dismiss() => _shown?.TrySetResult();
}

/// <summary>Converters that outlive every scenario, like ones in app resources.</summary>
public static class LeakConverters
{
    /// <summary>Every item but "Option 0" (an item that cannot be chosen).</summary>
    public static IValueConverter NotFirst { get; } = new NotFirstConverter();

    private sealed class NotFirstConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => !Equals(value, "Option 0");

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }
}

public static class LeakItems
{
    public static ObservableCollection<string> Shared { get; } = [];
}

/// <summary>A display binding and its binding that outlive every scenario, like ones in app resources: items must not stay reachable from them.</summary>
public static class LeakDisplayBindings
{
    public static Binding Name { get; } = new(nameof(LeakDisplayItem.Name));

    public static SkUiDisplayBinding Names { get; } = new(Name);
}

/// <summary>A view-model item read through <see cref="LeakDisplayBindings"/>.</summary>
public sealed class LeakDisplayItem(string name)
{
    public string Name { get; } = name;
}

/// <summary>Carousel effects that outlive every scenario, like ones in app resources: carousels must not stay reachable from them.</summary>
public static class LeakCarouselEffects
{
    public static SkUiCoverFlowEffect CoverFlow { get; } = new();
}

/// <summary>Swipe items that outlive every scenario, like ones in app resources: swipe views must not stay reachable from them.</summary>
public static class LeakSwipeItems
{
    public static SwipeItems Shared { get; } = [new SwipeItem { Text = "Flag", BackgroundColor = Colors.Orange, Command = LeakCommands.Shared }];
}

/// <summary>Long-lived groups and selection for the grouped collection view scenario.</summary>
public static class LeakGroups
{
    public static ObservableCollection<Group> Shared { get; } = [];

    public static ObservableCollection<object> Selected { get; } = [];

    public sealed class Group(string name, IEnumerable<string> items) : ObservableCollection<string>(items)
    {
        public string Name { get; } = name;
    }
}

/// <summary>An icon source that outlives every scenario, like one in app resources: controls listen to it weakly.</summary>
public static class LeakIcons
{
    public static ImageSource Shared { get; } = LeakImages.Cached(SKColors.Teal);
}

/// <summary>Small in-memory PNG sources (no files or network, so they work headless too).</summary>
public static class LeakImages
{
    /// <summary>A stream source with a cache key: views of it share one decoded image.</summary>
    public static Func<CancellationToken, Task<Stream>> CachedStream(SKColor color)
    {
        var bytes = Png(color);
        return _ => Task.FromResult<Stream>(new MemoryStream(bytes));
    }

    /// <summary>A file source in the cache folder (absolute path: memory-cached by path).</summary>
    public static ImageSource Cached(SKColor color) => ImageSource.FromFile(CachedPath(color));

    /// <summary>The PNG file <see cref="Cached"/> loads, written on first use.</summary>
    public static string CachedPath(SKColor color) => TempFile($"{(uint)color:X8}.png", () => Png(color));

    // A folder of this process alone: test runs side by side (net10.0 and net11.0) must not write, or lock, each other's files.
    private static readonly Lazy<string> TempFolder = new(static () =>
    {
        var folder = Directory.CreateTempSubdirectory("skui-leak-").FullName;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Still read by a load: the system clears the temporary folder.
            }
        };
        return folder;
    });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<string>> TempFiles = new();

    /// <summary>The path of a file named <paramref name="name"/> with <paramref name="content"/>, written once per process, whole before anyone gets its path.</summary>
    internal static string TempFile(string name, Func<byte[]> content) => TempFiles.GetOrAdd(name, _ => new Lazy<string>(() =>
    {
        var path = Path.Combine(TempFolder.Value, name);
        File.WriteAllBytes(path, content());
        return path;
    })).Value;

    /// <summary>A looping 1×1 GIF of two frames (red, blue), 100 ms each.</summary>
    public static byte[] AnimatedGif()
    {
        static byte[] Frame(byte lzw) =>
        [
            0x21, 0xF9, 0x04, 0x00, 0x0A, 0x00, 0x00, 0x00,
            0x2C, 0, 0, 0, 0, 0x01, 0x00, 0x01, 0x00, 0x00,
            0x02, 0x02, lzw, 0x01, 0x00
        ];
        return
        [
            .. "GIF89a"u8.ToArray(),
            0x01, 0x00, 0x01, 0x00, 0x80, 0x00, 0x00,
            0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF,
            0x21, 0xFF, 0x0B, .. "NETSCAPE2.0"u8.ToArray(), 0x03, 0x01, 0x00, 0x00, 0x00,
            .. Frame(0x44),
            .. Frame(0x4C),
            0x3B
        ];
    }

    private static byte[] Png(SKColor color)
    {
        using var bitmap = new SKBitmap(64, 48);
        bitmap.Erase(color);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static ImageSource Create(SKColor color)
    {
        using var bitmap = new SKBitmap(64, 48);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(color);
            using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
            canvas.DrawCircle(32, 24, 14, paint);
        }
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var bytes = data.ToArray();
        return ImageSource.FromStream(() => new MemoryStream(bytes));
    }
}
