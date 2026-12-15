namespace MauiSkiaUi.Rendering;

/// <summary>
/// A scale the compositor draws a node's adornment (a badge) with, about the middle of
/// <see cref="SkUiRenderProps.AdornmentBounds"/>, from the render clock: appearing, disappearing, or a bump (it grows and comes
/// back). Nothing is recorded or committed per frame; frames are requested only while it runs and the node is drawn.
/// </summary>
/// <remarks>Managed and immutable. A settled one may stay committed: it draws at its last scale and costs nothing.</remarks>
internal sealed class SkUiRenderAdornmentMotion
{
    /// <summary>How far a motion may grow without a peak of its own: room for an easing that goes past its end (a spring).</summary>
    private const float Overshoot = 1.25f;

    private readonly TimeSpan _start;
    private readonly TimeSpan _duration;
    private readonly Easing _easing;
    private readonly float _from;
    private readonly float _to;
    private readonly float _peak; // 0: not a bump

    private SkUiRenderAdornmentMotion(TimeSpan start, in SkUiTransition transition, float from, float to, float peak)
    {
        _start = start;
        _duration = transition.Duration;
        _easing = transition.Easing ?? Easing.Linear;
        _from = from;
        _to = to;
        _peak = peak;
        MaxScale = Math.Max(Overshoot, peak);
    }

    /// <summary>The largest scale it draws with: what the node's ink bounds leave room for.</summary>
    public float MaxScale { get; }

    /// <summary>Whether it grows and comes back.</summary>
    public bool IsBump => _peak > 0;

    /// <summary>From <paramref name="from"/> to <paramref name="to"/>, starting now.</summary>
    public static SkUiRenderAdornmentMotion Scale(float from, float to, in SkUiTransition transition) =>
        new(SkUiRenderClock.Now, transition, from, to, 0);

    /// <summary>
    /// To <paramref name="peak"/> times its size and back. One that replaces a running bump (<paramref name="running"/>) goes on
    /// from the size that shows: on its way up it goes on up, on its way down it turns back up.
    /// </summary>
    public static SkUiRenderAdornmentMotion Bump(float peak, in SkUiTransition transition, SkUiRenderAdornmentMotion? running = null)
    {
        var now = SkUiRenderClock.Now;
        var progress = running is { IsBump: true } && running.IsRunning(now) ? (now - running._start) / running._duration : 0;
        return new SkUiRenderAdornmentMotion(now - Math.Min(progress, 1 - progress) * transition.Duration, transition, 1, 1, peak);
    }

    /// <summary>Whether it still changes at <paramref name="now"/>.</summary>
    public bool IsRunning(TimeSpan now) => now - _start < _duration;

    /// <summary>The scale at <paramref name="now"/> (<see cref="SkUiRenderClock"/>).</summary>
    public float ScaleAt(TimeSpan now)
    {
        var progress = Math.Clamp((now - _start) / _duration, 0, 1);
        if (progress >= 1)
            return _to;
        var eased = IsBump ? 1 + (_peak - 1) * Math.Sin(Math.PI * progress) : _from + (_to - _from) * _easing.Ease(progress);
        return (float)Math.Clamp(eased, 0, MaxScale);
    }
}
