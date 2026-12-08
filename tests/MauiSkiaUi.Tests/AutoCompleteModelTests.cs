using System.Globalization;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// 1.20 U2 <see cref="SkUiAutoCompleteModel"/>: filtering a list (modes, culture, accents, the limit, matched ranges), the minimum
/// prefix, and a provider's debounce, cancellation and late answers, with a fake clock (debounce delays the test completes).
/// </summary>
public sealed class AutoCompleteModelTests : IDisposable
{
    private static readonly string[] Cities = ["Zürich", "Zug", "Bern", "Basel", "Lausanne", "Lugano", "Luzern", "Geneva"];

    private readonly TestUiContext _ui = TestUiContext.Install();
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly List<(TimeSpan Delay, TaskCompletionSource Done, CancellationToken Token)> _delays = [];
    private int _changes;

    public AutoCompleteModelTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _ui.Dispose();
    }

    private SkUiAutoCompleteModel Model(Func<string, CancellationToken, Task<IReadOnlyList<object>>>? provider = null) => new(() => _changes++, FakeDelay)
    {
        Items = Cities,
        Provider = provider
    };

    private Task FakeDelay(TimeSpan delay, CancellationToken token)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        token.Register(() => done.TrySetCanceled(token));
        _delays.Add((delay, done, token));
        return done.Task;
    }

    /// <summary>The fake clock reaches the end of the last debounce.</summary>
    private void ElapseDebounce()
    {
        _delays[^1].Done.TrySetResult();
        _ui.RunPending();
    }

    private static string[] Texts(SkUiAutoCompleteModel model) => [.. model.Suggestions.Select(static suggestion => suggestion.Text)];

    [Fact]
    public void StartsWithIgnoresCaseAndAccentsAndMarksTheMatch()
    {
        var model = Model();
        model.Query("zu");
        Assert.Equal(["Zürich", "Zug"], Texts(model));
        Assert.All(model.Suggestions, static suggestion => Assert.Equal((0, 2), (suggestion.MatchStart, suggestion.MatchLength)));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void ContainsFindsTheTextAnywhere()
    {
        var model = Model();
        model.FilterMode = SkUiAutoCompleteFilterMode.Contains;
        model.Query("ER");
        Assert.Equal(["Bern", "Luzern"], Texts(model));
        Assert.Equal((1, 2), (model.Suggestions[0].MatchStart, model.Suggestions[0].MatchLength));
        Assert.Equal((3, 2), (model.Suggestions[1].MatchStart, model.Suggestions[1].MatchLength));
    }

    [Fact]
    public void CustomUsesTheFilterAndMarksWhereTheTextContainsThePhrase()
    {
        var model = Model();
        model.FilterMode = SkUiAutoCompleteFilterMode.Custom;
        model.Query("a");
        Assert.Empty(model.Suggestions); // no filter: nothing
        model.Filter = static (item, phrase) => ((string)item).EndsWith(phrase, StringComparison.OrdinalIgnoreCase);
        model.Query("a");
        Assert.Equal(["Geneva"], Texts(model));
        Assert.Equal((5, 1), (model.Suggestions[0].MatchStart, model.Suggestions[0].MatchLength));
        model.Query("no");
        Assert.Equal(["Lugano"], Texts(model));
    }

    [Theory]
    [InlineData("Z\u00fcrich", "zu", 2)]          // precomposed ü
    [InlineData("Zu\u0308rich", "zu", 3)]         // ü as u + mark: the mark stays with its letter
    [InlineData("Zu\u0308rich", "z\u00fcr", 4)]   // a precomposed phrase over a decomposed text
    [InlineData("Z\u00fcrich", "zu\u0308r", 3)]   // and the other way round
    [InlineData("Basel", "", 0)]
    public void TheMatchedLengthFollowsTheTextNotThePhrase(string text, string phrase, int length)
    {
        // Found by comparing, without the CompareInfo overloads that return a length: they throw on Apple platforms.
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        Assert.True(compare.IsPrefix(text, phrase, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace));
        Assert.Equal(length, SkUiAutoCompleteModel.MatchedLength(compare, text, 0, phrase));
    }

    [Fact]
    public void AtMostMaxSuggestionsInTheItemsOrder()
    {
        var model = Model();
        model.FilterMode = SkUiAutoCompleteFilterMode.Contains;
        model.MaxSuggestions = 3;
        model.Query("e");
        Assert.Equal(["Bern", "Basel", "Lausanne"], Texts(model));
    }

    [Fact]
    public void ShorterThanTheMinimumPrefixSuggestsNothingUnlessForced()
    {
        var model = Model();
        model.MinimumPrefixLength = 2;
        model.Query("L");
        Assert.Empty(model.Suggestions);
        model.Query("  Lu"); // leading white space does not count
        Assert.Equal(["Lugano", "Luzern"], Texts(model));
        model.Query("");
        Assert.Empty(model.Suggestions);
        model.MaxSuggestions = 100;
        model.Query("", force: true); // Down on an empty field: everything
        Assert.Equal(Cities, Texts(model));
        Assert.All(model.Suggestions, static suggestion => Assert.Equal(0, suggestion.MatchLength));
    }

    [Fact]
    public void ItemsAreShownByTheirDisplayAndNullItemsSkipped()
    {
        var model = Model();
        model.Items = new object?[] { null, 1, 12, 21, 3 };
        model.Display = static item => $"#{item}";
        model.Query("#1");
        Assert.Equal(["#1", "#12"], Texts(model));
        Assert.Equal(12, model.Suggestions[1].Item);
    }

    [Fact]
    public void TheProviderIsAskedAfterTheDebounceWithTheTypedText()
    {
        var asked = new List<string>();
        var model = Model((text, _) =>
        {
            asked.Add(text);
            return Task.FromResult<IReadOnlyList<object>>(["Lima", "Lisbon"]);
        });
        model.DebounceMilliseconds = 250;
        model.Query("li");
        Assert.Empty(asked);
        Assert.True(model.IsQuerying);
        Assert.Equal(TimeSpan.FromMilliseconds(250), _delays[^1].Delay);
        ElapseDebounce();
        Assert.Equal(["li"], asked);
        Assert.False(model.IsQuerying);
        Assert.Equal(["Lima", "Lisbon"], Texts(model));
        Assert.Equal((0, 2), (model.Suggestions[0].MatchStart, model.Suggestions[0].MatchLength));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void EachQueryCancelsTheOneBeforeIt()
    {
        var asked = new List<string>();
        var tokens = new List<CancellationToken>();
        var answers = new List<TaskCompletionSource<IReadOnlyList<object>>>();
        var model = Model((text, token) =>
        {
            asked.Add(text);
            tokens.Add(token);
            var answer = new TaskCompletionSource<IReadOnlyList<object>>(TaskCreationOptions.RunContinuationsAsynchronously);
            answers.Add(answer);
            return answer.Task;
        });
        // Typed within the debounce: only the last text is asked for.
        model.Query("l");
        model.Query("li");
        Assert.True(_delays[0].Token.IsCancellationRequested);
        ElapseDebounce();
        Assert.Equal(["li"], asked);
        // Typed while the provider works: its call is cancelled, and its late answer dropped.
        model.Query("lim");
        Assert.True(tokens[0].IsCancellationRequested);
        answers[0].SetResult(["Lisbon"]);
        _ui.RunPending();
        Assert.Empty(model.Suggestions);
        Assert.Equal(0, _changes);
        ElapseDebounce();
        answers[1].SetResult(["Lima"]);
        _ui.RunPending();
        Assert.Equal(["Lima"], Texts(model));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void ClearCancelsThePendingAnswer()
    {
        var model = Model((_, _) => Task.FromResult<IReadOnlyList<object>>(["Lima"]));
        model.Query("li");
        model.Clear();
        Assert.False(model.IsQuerying);
        Assert.True(_delays[^1].Token.IsCancellationRequested);
        _ui.RunPending();
        Assert.Empty(model.Suggestions);
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void AProviderThatThrowsSuggestsNothing()
    {
        var model = Model((_, _) => throw new InvalidOperationException("offline"));
        model.DebounceMilliseconds = 0; // asked at once, without the clock
        model.Query("li");
        _ui.RunPending();
        Assert.Empty(_delays);
        Assert.Empty(model.Suggestions);
        Assert.False(model.IsQuerying);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void AProviderAnswerIsLimitedAndSkipsNulls()
    {
        var model = Model((_, _) => Task.FromResult<IReadOnlyList<object>>(["a", null!, "b", "c"]));
        model.DebounceMilliseconds = 0;
        model.MaxSuggestions = 2;
        model.Query("x");
        _ui.RunPending();
        Assert.Equal(["a", "b"], Texts(model));
        Assert.All(model.Suggestions, static suggestion => Assert.Equal(0, suggestion.MatchLength)); // "x" is in neither
    }

    [Fact]
    public void ItemWithTextIgnoresCaseAndAccents()
    {
        Assert.Equal("Zürich", SkUiAutoCompleteModel.ItemWithText(Cities, "zurich", SkUiAutoCompleteModel.DefaultDisplay));
        Assert.Null(SkUiAutoCompleteModel.ItemWithText(Cities, "zur", SkUiAutoCompleteModel.DefaultDisplay));
        Assert.Null(SkUiAutoCompleteModel.ItemWithText(Cities, "", SkUiAutoCompleteModel.DefaultDisplay));
    }
}
