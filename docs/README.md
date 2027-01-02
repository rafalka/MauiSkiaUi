# SkiaUi documentation

## Using SkiaUi

| Document | For |
| --- | --- |
| [README](../README.md) | What SkiaUi is, installation, a first page |
| [Controls](controls/README.md) | One page per control and layout: what it adds to its MAUI counterpart, its own API, samples |
| [Migration guide](Migration.md) | Porting MAUI pages to SkiaUi, step by step; what is not available yet |
| [Performance](Performance.md) | Device measurements against native MAUI, and the cost of each drawing effect |
| [Samples](../samples/README.md) | The samples app |
| [Changelog](../CHANGELOG.md) | What each release changed |
| [DevFlow](DevFlow.md) | Driving an app's drawn controls with .NET MAUI DevFlow: the `dev.skiaui` agent extension, package SkiaUi.Maui.DevFlow |
| Migration skills ([plugins/skiaui-migration](../plugins/skiaui-migration/README.md)) | Claude Code skills that audit and port MAUI pages |
| DevFlow skill ([plugins/skiaui-devflow](../plugins/skiaui-devflow/README.md)) | A Claude Code skill that adds the SkiaUi.Maui.DevFlow package to an app |

## Contributing

| Document | For |
| --- | --- |
| [CONTRIBUTING](../CONTRIBUTING.md) | Reporting bugs, proposing features, opening pull requests |
| [Development](../Development.md) | Solution layout, building, CI, adding a control |
| [Releasing](Releasing.md) | Versions, branches, the changelog and the publish workflow |
| [Code signing](CodeSigning.md) | How the released demo and samples apps are signed, the code signing policy and the setup |
| [Architecture](design/Architecture.md) | How SkiaUi works: start here |
| [Requirements](design/Requirements.md) | Goals, scope, principles, requirement status |
| [Roadmap](design/Roadmap.md) | What shipped in each release (the latest: 1.21, backdrop blur and the 1.20 follow-ups), the backlog and the open device checks |
| [Fluent setters in 2.0](design/ImplementationPlan-2.0-FluentSetters.md) | Accepted 2.0 plan: fluent `SetX` as generic extension members, with the pilot's rules, order, tooling and pitfalls |
| [Review, November 2026](design/Review-2026-11.md) | A review of the architecture, the implementation and the .NET 10 / 11 and C# 14 / 15 feature use at 1.12.0, with ten proposed additions; its work packages are in the [review plan](design/ImplementationPlan-PerformanceAndControls.md) |
| [Gallery findings, November 2026](design/Review-Gallery-2026-11.md) | What showing SkiaUi next to native controls in the .NET MAUI Gallery found at 1.18.0: fixes (most done in 1.19, D14 of the 1.19 plan; the gallery re-checks on the verification backlog, the rest on the backlog), and demo ideas taken from the gallery |

Design docs, by mechanism:

| Document | Covers |
| --- | --- |
| [LayoutSystem](design/LayoutSystem.md) | Measure / arrange, hosted vs standalone views, MAUI layout managers, right to left |
| [RenderingPipeline](design/RenderingPipeline.md) | Retained render tree, UI and render threads, surfaces, animation tiers, shadows and clips, composite-time effects |
| [EventMechanism](design/EventMechanism.md) | Gesture arena, recognizers, hover and tooltips, native coordination |
| [ScrollingAndCollectionViews](design/ScrollingAndCollectionViews.md) | Scroll engine, virtual stack, collection view, pull to refresh, carousel |
| [FieldLabel](design/FieldLabel.md) | 1.22: a text field's floating label and character counter, how they are placed, drawn and read |
| [TextInput](design/TextInput.md) | Editing engine, platform input proxies, text fields and their extensions |
| [ControlLook](design/ControlLook.md) | Looks: painters, default sizes, transitions, platform looks |
| [ColorScheme](design/ColorScheme.md) | Default palettes |
| [Popups](design/Popups.md) | The popup presenter contract and integration packages |
| [Badges](design/Badges.md) | Shipped in 1.19: a dot, count or text on any drawn view (`SkUiBadge` attached properties, a Core twin), drawn outside the view's clips in an adornment pass; phase 2 (counts with a maximum, icons, motion) in 1.22 |
| [Accessibility](design/Accessibility.md) | Semantics tree, platform bridges, keyboard focus, font scaling |
| [Localization](design/Localization.md) | SkiaUi's own texts |
| [Testing](design/Testing.md) | Test suites, memory-leak scenarios, device checklists and verification |
| [Benchmarks](design/Benchmarks.md) | Headless and device benchmarks (`scripts/bench.sh`) |

## Archive

[archive/](archive/README.md): design history (decisions, reviews, the 1.0 plan, the shipped release plans and requirement checklists). Kept as written, not updated.
