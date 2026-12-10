# SkiaUi 2.0 implementation plan: fluent setters as generic extension members

**Goal:** every fluent `SetX` returns the receiver's own type, also on an app's subclass, without `public new` wrappers. Decision [D13 of the 1.19 plan](../archive/ImplementationPlan-1.19.md#decisions), accepted for 2.0 on 28 November 2026.

**Status:** accepted, not started. It is a 2.0 change: it removes every instance setter (a binary break), so 1.x keeps today's pattern, new 1.x controls included, and 2.0 converts one consistent shape.

**Starting point:** a pilot converted the Core label family; this plan is what it found. The pilot's code is on branch `claude/pilot-generic-extension-setters` (head `6b198ceb`; also `refs/pull/152/head`, [pull request #152](https://github.com/rafalka/MauiSkiaUi/pull/152), closed unmerged). Files worth reusing:

| File on the pilot branch | What it is |
| --- | --- |
| `MauiSkiaUi/Core/SkUiCoreFluentSetters.cs` | The converted shape: one static class per declaring type, one `extension<T>` block each, XML docs. |
| `MauiSkiaUi/Core/SkUiCoreLabel.cs`, `SkUiCoreButton.cs`, `SkUiCoreChip.cs`, `SkUiCoreNode.cs` | Setter bodies moved into property setters; `HasMinimumHeight` replacing the virtual `SetMinimumHeight`. |
| `tests/MauiSkiaUi.Tests/FluentSetter.cs` | Reflection helper that finds instance and extension setters alike and invokes either. |
| `tests/MauiSkiaUi.Tests/FluentExtensionSetterTests.cs` | Chains, a user subclass, resolution, shadowing, validation, the minimum-height paths, the "no instance setters" guard. |
| `tests/MauiSkiaUi.Tests/EnumValidationTests.cs`, `TwinParityTests.cs` | The two reflection tests adapted to `FluentSetter`. |
| `scripts/fluent_extensions.py` | Regex converter for the common Core shape (43 of the pilot's 50 setters); a sketch, see [Tooling](#tooling). |

## Numbers (devel at 1.19 start; recount before starting)

| What | Count | Recount with |
| --- | --- | --- |
| Instance fluent setters returning a `SkUi*` type, wrappers included | 2,357 (2,189 without the generic types such as `SkUiNumericEntry<T>`) | `git grep -cP "public (new \|virtual \|override )?SkUi[\w<>]* Set[A-Z]\w*\(" -- MauiSkiaUi` (sum) |
| `public new` setter wrappers | 841: 817 one-line forwards, 24 that do more | `git grep -cP "^\s*public new [\w.<>]+ Set[A-Z]\w*\(" -- MauiSkiaUi` |
| Virtual / override setters | 1, `SkUiCoreNode.SetMinimumHeight` (its 3 overrides went in 1.19, when the node took over `HasMinimumHeight`) | `git grep -n "virtual SkUiCoreNode Set\|override SkUiCoreNode Set"` |
| Public sealed types with setters | 8 types, 57 setters | see [Sealed types](#target-shape) |
| Unqualified `Set*(` calls in the library | ~1,300 (some are not fluent setters) | the compiler's CS0103 list after a family moves |

## Rules the pilot established

Each was checked with code: the test suite where it compiles, a scratch project where it must not (the cases are listed under [Compiler cases](#compiler-cases)).

1. **One static class per declaring type** (`SkUiCoreLabelExtensions`, `SkUiEntryExtensions`, …). Two same-named setters for unrelated hierarchies in one class clash (CS0111), also as two `extension` blocks: the implementation methods have the same signature. In separate classes they resolve, because a candidate whose constraint fails is dropped (C# 7.3+).
2. **No interface-constrained setter next to class-constrained ones of the same name.** `where T : ISkUiFontElement` and `where T : SkUiCoreLabel`, both `SetFontSize`, are ambiguous (CS0121) for any type meeting both; constraints are no tie-breaker. An interface-only setter is fine where no class one exists.
3. **An instance method always wins**, also one on a base class. A leftover instance setter or `new` wrapper returns its declaring type, and the chain breaks at the next derived-only setter (CS0311). An app subclass that declares its own `SetX` shadows the library's the same way (that is its choice).
4. **Extensions need a receiver.** `SetText(x)` inside the class (or an app's subclass) is CS0103: library code assigns the property (`Text = x`) or writes `this.SetText(x)`. This is a source break for app subclasses, not only a binary one (the demo's `OverflowCount : SkUiCoreLabel` hit it).
5. **Sealed types cannot be constraints** (CS0701): their setters are non-generic, `extension(SkUiCoreSpan span) { public SkUiCoreSpan SetText(…) }`.
6. **Behaviour lives in the property.** Core properties already called `SetX`; the body moves into `set` (`return this;` → `return;`, the parameter renamed to `value`). The extension only assigns and returns, so the property and the setter validate alike.
7. **Keep parameter names** where they are not `value` (`SetLineBreakMode(mode)`): named arguments compile against them. Inside the property they are `value`, so the exception's `ParamName` becomes `value`; say so in the changelog.
8. **Namespace: the type's own** (`MauiSkiaUi.Core` for Core types), not `MauiSkiaUi`: a file importing only `MauiSkiaUi.Core` must see the setters (the pilot used `MauiSkiaUi`, which happened to work in the repo).
9. **Crefs** to a moved setter use the classic static form: `<see cref="SkUiCoreLabelExtensions.SetSpans{T}(T, IEnumerable{SkUiCoreSpan})"/>`, or point to the property. Plain `cref="SetX"` no longer resolves (CS1574).
10. **What keeps working:** method groups (`Func<string?, SkUiCoreButton> f = button.SetText`), the static form (`SkUiCoreLabelExtensions.SetText(button, "a")`), IntelliSense (extension members list with the type's members, with their XML docs), trim and AOT (0 warnings), performance (no change in `scripts/bench.sh` on 1,000 Core buttons and labels). `dynamic` receivers do not see extensions.
11. **Reflection:** an extension block's members compile to classic static generic `[Extension]` methods in the static class, plus a compiler-generated nested marker type. Code that looks up `type.GetMethod("SetX")` must also look for those (the pilot's `FluentSetter`).

## Target shape

**Core property with a backing field:**

```csharp
public Color TextColor
{
    get => _textColor;
    set
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!SetProperty(ref _textColor, value, nameof(TextColor))) return;
        _richText = null;
        InvalidatePaint();
    }
}
```

```csharp
namespace MauiSkiaUi.Core;

/// <summary>The fluent setters of <see cref="SkUiCoreLabel"/>, for it and the types derived from it. …</summary>
public static class SkUiCoreLabelExtensions
{
    /// <param name="label">The label to set the property on; it is returned.</param>
    /// <typeparam name="T">The label's type, returned for chaining.</typeparam>
    extension<T>(T label) where T : SkUiCoreLabel
    {
        /// <summary>Sets <see cref="SkUiCoreLabel.TextColor"/>.</summary>
        public T SetTextColor(Color value)
        {
            label.TextColor = value;
            return label;
        }
    }
}
```

**SkUi property (bindable).** `validateValue` ignores an invalid value with a warning (MAUI's behaviour), while `SetX` throws, so here the extension validates itself before it assigns, with the same `SkUiValidate` call the old `SetX` made:

```csharp
extension<T>(T view) where T : SkUiLabel
{
    public T SetMaxLines(int value)
    {
        SkUiValidate.ThrowIfX(value, nameof(value)); // as the instance SetMaxLines did
        view.MaxLines = value;
        return view;
    }
}
```

Writes the control makes to its own properties keep going through `WriteBack`, never an extension (CLAUDE.md's property pattern).

**Setters without a one-to-one property:**

- **Several values or a convenience** (`SetCornerRadius(double)` → `CornerRadii`, `SetClicked(Action)` → `Command`, `SetFont(family, size, attributes)`): validate, then assign the properties.
- **A read-only property** (`SetSpans` → `Spans`): call an internal method (`ReplaceSpans`).

**Virtual setters and the 24 non-forwarding wrappers:** read each one.

- **A wrapper that only notes something** (the `SetMinimumHeight` overrides noted an explicit minimum): put that into the base property, as `HasMinimumHeight` did.
- **A wrapper whose extra work belongs to the derived type** (the avatar's `SetStroke`, `SetCornerRadius`; `SkUiCoreAbsoluteLayout.SetPadding`, …): use a `protected virtual void OnXChanged()` hook the base property calls, or the derived type's override of an existing hook. Never a derived instance `SetX` (rule 3).

**Sealed types:** a non-generic block, `extension(SkUiCoreSegment segment)`.

**Non-setter fluent methods** (`AddSpan`, `AddChild`, …): they also return the declaring type. Convert them the same way if they chain; the pilot left them as instance methods.

## Order

A half-moved hierarchy is worse than either state (rule 3), so whole hierarchies move together, roots first:

1. **`SkUiCoreNode`'s setters** (they return `SkUiCoreNode` mid-chain today, so this also fixes `new SkUiCoreButton().SetMargin(…).SetText(…)`).
2. **The Core families,** each with every `new` wrapper of its setters in derived types: labels and buttons (the pilot), input views (entry, editor, numeric entries; the generic `SkUiCoreNumericEntry<T>` adds 61 wrappers), pickers, toggles, shapes, layouts and the rest.
3. **`SkUiView`'s setters,** then the SkUi families in the same order.
4. **The packages:** CommunityToolkit, Markdown, Markdown.Math.

Each step builds, keeps the [guards](#guards-and-tests) green, and keeps the twins at parity (both layers of a control in the same step where the twin parity test compares them).

## Tooling

The pilot's [regex script](https://github.com/rafalka/MauiSkiaUi/blob/claude/pilot-generic-extension-setters/scripts/fluent_extensions.py) covers the common Core shape. For the whole library, write a Roslyn console tool (`MSBuildWorkspace` over `SkiaUi.slnx`):

1. **Find the setters:** for each public class, methods `Set{P}` returning the class with one parameter, where `P` is a property of the class or a base whose setter is `=> Set{P}(value)` (Core) or `SetValue({P}Property, value)` (SkUi).
2. **Core:** move the method body into the property's `set` (`return this;` → `return;`, the parameter renamed to `value`). List bodies that `return Helper(…)` or are expression-bodied for hand review (the pilot's chip badge-font setters).
3. **SkUi:** keep the property; copy the method's validation statements into the extension.
4. **Delete forwarding wrappers:** `new` methods whose body is `base.Set{P}(x); return this;`. List the other 24 for hand review.
5. **Emit the classes:** `public static class {Type}Extensions` in the type's namespace, with one `extension<T>(T {camelName}) where T : {Type}` block (non-generic for sealed types). Copy the XML docs, with crefs requalified through the semantic model, and keep the parameter names.
6. **Rewrite callers:** `SymbolFinder.FindReferencesAsync` on each removed method; rewrite unqualified calls to a property assignment (or `this.SetX(…)` where the return value is used) and crefs to the classic form.
7. **Build:** what remains is the compiler's list (CS0103, CS1574, CS0121).

## Guards and tests

- **Reflection tests:** port `FluentSetter` from the pilot; `EnumValidationTests`, `TwinParityTests` (its `FluentSetters`, `HasSetter`, `MethodsAndEvents`) and anything found by `grep -rn 'GetMethod($"Set'` use it. The pilot adapted the first two; they found every converted setter.
- **The shadowing guard:** the pilot's `PilotTypesDeclareNoInstanceSetters` grows into "no public type declares an instance `Set*` that a generic extension in the library also provides". A Roslyn analyzer in the repo is the stricter form (it also covers new code).
- **Per family:** a chain test (a base setter, then a derived one, keeping the derived type), a subclass test, and each moved non-forwarding behaviour tested through both the property and the setter.
- **Binary break, measured:** `scripts/api_compat.sh` against the last 1.x release lists every removed member (`CP0002`); the pilot's 50 setters and 5 wrappers gave 55 per framework. 2.0 sets a new baseline afterwards.
- **Perf:** `scripts/bench.sh --baseline HEAD` on the family's scenarios (`core-stress-buttons`, `core-labels-update`, the entry and picker scenarios); the pilot measured no change.

## Pitfalls the pilot hit

- **Measure cache:** a flag that changes `MeasureContent` (`HasMinimumHeight`) set without a measure invalidation. Setting `MinimumHeight` 0 → 0 on a measured button kept the look's minimum. Fixed in 1.19 for both `SetMinimumHeight` and `SetMinimumWidth` (`ExplicitMinimumSizeTests`); the node now owns `HasMinimumHeight` and the three overrides are gone, so the 2.0 conversion only moves that code into the property.
- **Validation order:** the old `SetMinimumHeight` overrides set their flag before the base validated, so `SetMinimumHeight(NaN)` threw but still dropped the default (also fixed in 1.19). Moved bodies keep validation first.
- **`[AllowNull]`:** a property whose setter maps `null` (`Text`: `null` → empty) needs `[AllowNull]` on the property so the extension's `string?` parameter assigns without a nullable warning.
- **Internal callers:** constructors that set defaults through setters (`SetLineBreakMode(…)` in the button) become property assignments. Mind the property pattern on the SkUi layer: constructors never overwrite applied styles (CLAUDE.md).
- **Docs:** the class summaries and control pages that list "`SetX` methods" change wording. Each control page in `docs/controls/` and the migration skills mention fluent setters; update them per family.

## Compiler cases

Kept from the pilot's scratch project (C# 14, .NET 11 SDK), for re-checking with a newer compiler:

| Case | Code | Result |
| --- | --- | --- |
| Base setter then derived setter | `new Button().SetText("a").SetCommand("c")` | `Button` |
| App subclass | `new MyButton().SetText("x").SetCommand("y").SetHouse(1)` | `MyButton` |
| Same name, unrelated types, separate classes | `new Input().SetTextColor(…)`, `new Label().SetTextColor(…)` | both resolve |
| Same name, unrelated types, one class | two blocks with `SetTextColor` in `LabelExtensions` | CS0111 |
| Interface and class constraint, same name | `new Label().SetFontSize(3)` with `T : IFont` and `T : Label` | CS0121 |
| Interface constraint alone | `new OtherFont().SetFontSize(3)` | resolves |
| Instance method left on a base | `new ShadowedChild().SetText("x").SetShadowOnly(1)` | CS0311 (`SetText` returned `Shadowed`) |
| Call without receiver | `SetText("inside")` in `Label` | CS0103 |
| Sealed constraint | `where T : SealedType` | CS0701 |
| Method group, static form | `Func<string, Button> f = b.SetText`; `LabelExtensions.SetText(b, "s")` | both work |
| `dynamic` | `dynamic d = new Label(); d.SetText("x")` | `RuntimeBinderException` |
