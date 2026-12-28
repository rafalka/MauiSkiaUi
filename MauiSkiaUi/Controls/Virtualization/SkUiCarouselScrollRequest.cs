namespace MauiSkiaUi;

/// <summary>
/// One call of a carousel's <c>ScrollToIndex</c>, on either layer: the task it returns is that of its own scroll, whatever a handler
/// asks for on the way.
/// </summary>
internal sealed class SkUiCarouselScrollRequest(int index, bool animated)
{
    /// <summary>The task of a request that a newer one won over before its scroll started.</summary>
    public static readonly Task Cancelled = Task.FromCanceled(new CancellationToken(canceled: true));

    /// <summary>
    /// Stands for a request that runs later: its scroll ends it itself, as forwarding another task's end goes through a pool thread,
    /// which can make what awaits it miss the frames that follow.
    /// </summary>
    public TaskCompletionSource? Waiting { get; private set; }

    /// <summary>The item to scroll to; moves with a position that is coerced before the request runs.</summary>
    public int Index { get; set; } = index;

    public bool Animated { get; } = animated;

    /// <summary>The request's scroll, or <see cref="Cancelled"/>; <c>null</c> until it was asked of the scroller.</summary>
    public Task? Scroll { get; set; }

    /// <summary>The task of a request that runs later (<see cref="Complete"/>).</summary>
    public Task Wait() => (Waiting ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

    /// <summary>The request that waited ends as <paramref name="scroll"/> does (its own already did, or will).</summary>
    public void Complete(Task scroll)
    {
        if (Waiting is not { } completion || scroll == completion.Task)
            return;
        if (scroll.IsCompleted)
            End(scroll, completion);
        else
            scroll.ContinueWith(static (ended, state) => End(ended, (TaskCompletionSource)state!), completion,
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private static void End(Task scroll, TaskCompletionSource completion)
    {
        if (scroll.IsCompletedSuccessfully)
            completion.TrySetResult();
        else
            completion.TrySetCanceled(); // a scroll never fails
    }
}
