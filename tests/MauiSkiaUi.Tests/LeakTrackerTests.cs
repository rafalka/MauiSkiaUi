using MauiSkiaUi.LeakTests;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The device runner's check (<see cref="LeakTracker.WaitForCollectionAsync"/>) overwrites old stacks of pool threads on Mono.
/// These tests run on CoreCLR, so they call that part themselves. Runs alone: it holds every pool thread for a moment, and
/// other tests' work would keep threads busy.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class LeakTrackerTests
{
    [ThreadStatic] private static object? _heldByThread;

    /// <summary>What an idle pool thread really keeps is still reported, and what nothing keeps is not.</summary>
    [Fact]
    public async Task ReportsWhatAnIdlePoolThreadKeeps()
    {
        var kept = await TrackOnPoolThreadAsync("kept", keep: true);
        var dropped = await TrackOnPoolThreadAsync("dropped", keep: false);
        await LeakTracker.OverwritePoolStacksAsync();
        Assert.Equal(["kept"], await LeakTracker.WaitForCollectionAsync([kept, dropped], TimeSpan.FromSeconds(1)));
    }

    /// <summary>
    /// Blocking work leaves more threads than the pool runs at once: the ones idle the longest get work too. Without the raised
    /// minimum this fails in about half the runs on 4 or more processors, and never on 2: the pool can run more at once for a
    /// while, after earlier work. So check a change to that with several runs of this class alone.
    /// </summary>
    [Fact]
    public async Task OverwritesStacksOfThreadsBeyondThePoolsGoal()
    {
        ThreadPool.GetMinThreads(out var minimum, out var minimumIo);
        // Work that blocks in Task.Wait: the pool adds a thread for each, and goes back to its own number once they are free.
        // Only a few more than that, which the pool adds within seconds even when memory is short (then about one a second).
        var threads = minimum + 8;
        var gate = new TaskCompletionSource();
        using (var together = new CountdownEvent(threads))
        {
            var blocked = Task.WhenAll(Enumerable.Range(0, threads).Select(_ => Task.Run(() =>
            {
                together.Signal();
                gate.Task.Wait();
            })));
            try
            {
                Assert.True(together.Wait(TimeSpan.FromSeconds(30)), "The pool did not add threads: the test shows nothing.");
            }
            finally
            {
                // Also when the check fails: threads left blocked would starve later tests.
                gate.SetResult();
                await blocked;
            }
        }

        // The test host may keep a thread or two of its own busy, so not all that exist: the ones that worked above, once they
        // wait for work again. A released thread counts as busy for a moment longer.
        for (var waited = 0; LeakTracker.IdlePoolThreads() < threads && waited < 5000; waited += 10)
            Thread.Sleep(10);
        var existing = ThreadPool.ThreadCount;
        var reached = await LeakTracker.OverwritePoolStacksAsync();
        Assert.True(reached >= threads, $"Reached {reached} of {threads} idle threads ({existing} exist).");

        ThreadPool.GetMinThreads(out var after, out var afterIo);
        Assert.Equal((minimum, minimumIo), (after, afterIo));
    }

    private static Task<TrackedObject> TrackOnPoolThreadAsync(string label, bool keep) => Task.Run(() =>
    {
        var instance = new object();
        if (keep)
            _heldByThread = instance;
        return LeakTracker.Track(instance, label);
    });
}
