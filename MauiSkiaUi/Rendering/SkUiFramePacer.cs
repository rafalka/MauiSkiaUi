namespace MauiSkiaUi.Rendering;

/// <summary>
/// Paces the frames of a surface that draws on request and is not held back by its swap (Android's texture view): while a
/// render-thread motion runs there is one frame per display refresh, on the vsync, and a commit that comes meanwhile goes
/// into the next of them instead of drawing a second frame that the display drops. With nothing moving a commit is drawn at once.
/// </summary>
/// <param name="requestRender">Asks the surface for a frame (any thread; requests made before the frame starts are one).</param>
/// <param name="postVsync">Calls <see cref="OnVsync"/> at the next display refresh (any thread).</param>
internal sealed class SkUiFramePacer(Action requestRender, Action postVsync)
{
    private int _vsyncPosted;
    private int _drawing;

    /// <summary>Any thread, after <see cref="SkUiCompositor.Commit"/>: gets the commit drawn, by a frame that is coming anyway or by one of its own.</summary>
    public void OnCommit()
    {
        // The commit must be visible to the render thread before the flags are read (a store and then a load: no other fence
        // orders them): either this sees the flag cleared and asks for a frame, or the frame that clears it sees the commit.
        Interlocked.MemoryBarrier();
        if (Volatile.Read(ref _vsyncPosted) == 0 && Volatile.Read(ref _drawing) == 0)
            requestRender();
    }

    /// <summary>The vsync asked for came (any thread).</summary>
    public void OnVsync()
    {
        // Cleared before the request: a commit that still saw it set is in the frame requested here.
        Interlocked.Exchange(ref _vsyncPosted, 0);
        requestRender();
    }

    /// <summary>
    /// Render thread: a frame starts, for whatever reason. Until <see cref="EndFrame"/> commits ask for nothing. Set here and not
    /// at the vsync, whose request a surface without a window may never answer: commits must not wait for that one.
    /// </summary>
    public void BeginFrame() => Interlocked.Exchange(ref _drawing, 1);

    /// <summary>
    /// Render thread: the frame is done. A motion gets its next frame on the vsync; without one, a commit that came while this
    /// frame was drawn, too late to be in it, is drawn at once.
    /// </summary>
    public void EndFrame(SkUiCompositor compositor)
    {
        if (compositor.IsMoving && Interlocked.Exchange(ref _vsyncPosted, 1) == 0)
            postVsync();
        Interlocked.Exchange(ref _drawing, 0); // before looking for a commit, see OnCommit
        if (compositor.HasPendingCommits && Volatile.Read(ref _vsyncPosted) == 0)
            requestRender();
    }
}
