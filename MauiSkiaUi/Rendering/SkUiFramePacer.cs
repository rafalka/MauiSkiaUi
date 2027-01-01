namespace MauiSkiaUi.Rendering;

/// <summary>
/// Paces the frames of a surface that draws on request and is not held back by its swap (Android's texture view): while a
/// render-thread motion runs there is one frame per display refresh, on the vsync, and a commit that comes meanwhile goes
/// into the next of them instead of drawing a second frame that the display drops. With nothing moving a commit is drawn at once.
/// </summary>
/// <remarks>
/// One lock holds the state together with the requests made from it, so that no frame can start between the decision to ask for
/// one and the request, which would then be left over for a second frame. The callbacks run inside the lock: they must only pass
/// the request on. The lock also orders a commit and the frame that looks for it: whoever comes second sees the other.
/// </remarks>
/// <param name="requestRender">Asks the surface for a frame (any thread).</param>
/// <param name="postVsync">Calls <see cref="OnVsync"/> at the next display refresh, never from inside the call (any thread).</param>
internal sealed class SkUiFramePacer(Action requestRender, Action postVsync)
{
    private readonly Lock _gate = new();
    private bool _requested; // and not started: the surface may have taken the request already
    private bool _drawing;
    private bool _vsyncPosted;

    /// <summary>Any thread, after <see cref="SkUiCompositor.Commit"/>: gets the commit drawn, by a frame that is coming anyway or by one of its own.</summary>
    public void OnCommit()
    {
        lock (_gate)
            if (!_drawing && !_vsyncPosted)
                Request();
    }

    /// <summary>Any thread: asks for a frame that starts after this call, whatever is scheduled (a warm-up turn).</summary>
    public void RequestFrame()
    {
        lock (_gate)
            Request();
    }

    /// <summary>The vsync asked for came (any thread).</summary>
    public void OnVsync()
    {
        lock (_gate)
        {
            _vsyncPosted = false;
            Request();
        }
    }

    /// <summary>
    /// Render thread: a frame starts, for whatever reason, before it takes the commits. Every frame the surface draws must come
    /// here: a request counts as open until then. A surface that cannot draw (no window, paused) keeps the request or starts
    /// with a frame of its own once it can, so an open request never holds back a commit that could be shown.
    /// </summary>
    public void BeginFrame()
    {
        lock (_gate)
        {
            _requested = false;
            _drawing = true;
        }
    }

    /// <summary>
    /// Render thread: the frame is done. A motion gets its next frame on the vsync; without one, a commit that came while this
    /// frame was drawn, too late to be in it, is drawn at once.
    /// </summary>
    /// <param name="compositor">What the frame drew; <c>null</c> when the surface has nothing to draw yet.</param>
    public void EndFrame(SkUiCompositor? compositor)
    {
        lock (_gate)
        {
            _drawing = false;
            if (compositor is null)
                return;
            if (compositor.IsMoving && !_vsyncPosted)
            {
                _vsyncPosted = true;
                postVsync();
            }
            if (compositor.HasPendingCommits && !_vsyncPosted)
                Request();
        }
    }

    private void Request()
    {
        if (_requested)
            return;
        _requested = true;
        requestRender();
    }
}
