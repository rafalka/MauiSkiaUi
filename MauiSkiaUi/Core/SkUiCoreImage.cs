using MauiSkiaUi.Rendering;
using SkiaSharp;

namespace MauiSkiaUi.Core;

/// <summary>
/// Core image node: an <see cref="SkUiImageSource"/> (file / <c>MauiImage</c>, URI, stream, font glyph) loaded through
/// the image cache shared with the SkUi* controls (<see cref="SkUiImageCache"/>), or a decoded <see cref="SKImage"/>.
/// Supports transformations, downsampling, EXIF orientation and animated GIF / WebP, as <c>SkUiImage</c>.
/// Does not use MAUI <c>ImageSource</c> — keep decoding outside Controls/XAML.
/// </summary>
public class SkUiCoreImage : SkUiCoreNode
{
    private readonly SkUiImageSlot _slot;
    private SkUiImageSource? _source;
    private SkUiImageOptions _options;
    private Aspect _aspect = Aspect.AspectFit;
    private bool _downsampleToViewSize;
    private SkUiViewSizedDecode _viewSizedDecode;
    private bool _fadeAnimationEnabled;
    private int? _fadeAnimationDuration;
    private bool _fadeAnimationForCachedImages;
    private SkUiImageFade? _fade;
    private Action<SKCanvas>? _paintFadeLayer;

    /// <summary>Creates an image node.</summary>
    public SkUiCoreImage() => _slot = new SkUiImageSlot(this, PublishState)
    {
        LoadingStarted = args => LoadingStarted?.Invoke(this, args),
        LoadingFinished = args => LoadingFinished?.Invoke(this, args),
        DownloadProgress = args =>
        {
            OnPropertyChanged(nameof(LoadingProgress));
            DownloadProgress?.Invoke(this, args);
        },
        FadesIn = StartsFade
    };

    /// <summary>Raised while <see cref="Source"/> downloads, after <see cref="LoadingProgress"/> changed (see <c>SkUiImage.DownloadProgress</c>).</summary>
    public event EventHandler<SkUiImageDownloadProgressEventArgs>? DownloadProgress;

    /// <summary>Raised when a load of <see cref="Source"/> starts (also for a memory-cache hit, which finishes at once).</summary>
    public event EventHandler<SkUiImageLoadStartedEventArgs>? LoadingStarted;

    /// <summary>
    /// Raised once for every <see cref="LoadingStarted"/>, after the state is updated: succeeded (with where the image
    /// came from), failed or cancelled (see <c>SkUiImage.LoadingFinished</c>).
    /// </summary>
    public event EventHandler<SkUiImageLoadFinishedEventArgs>? LoadingFinished;

    private SkUiImageSource? _loadingPlaceholder;
    private SkUiImageSource? _errorPlaceholder;
    private bool _transformPlaceholders = true;
    private Color? _imageColor;

    /// <summary>Shown while <see cref="Source"/> loads (see <c>SkUiImage.LoadingPlaceholder</c>).</summary>
    public SkUiImageSource? LoadingPlaceholder { get => _loadingPlaceholder; set => SetLoadingPlaceholder(value); }

    /// <summary>Shown when <see cref="Source"/> failed to load.</summary>
    public SkUiImageSource? ErrorPlaceholder { get => _errorPlaceholder; set => SetErrorPlaceholder(value); }

    /// <summary>Whether placeholders get the image's transformations and downsampling (default <c>true</c>).</summary>
    public bool TransformPlaceholders { get => _transformPlaceholders; set => SetTransformPlaceholders(value); }

    /// <summary>Whether a loading or error placeholder is drawn instead of the image.</summary>
    public bool IsShowingPlaceholder => _slot.IsShowingPlaceholder;

    /// <summary>The color the image is drawn in (<c>null</c>, the default: as it is); see <see cref="SkUiImage.ImageColor"/>.</summary>
    public Color? ImageColor
    {
        get => _imageColor;
        set => SetImageColor(value);
    }

    /// <summary>Sets <see cref="ImageColor"/> (<c>null</c>: the image as it is).</summary>
    public SkUiCoreImage SetImageColor(Color? value)
    {
        if (!SetProperty(ref _imageColor, value, nameof(ImageColor))) return this;
        InvalidatePaint();
        if (IsFadingIn)
        {
            // The fade's drawable recorded the image in the old color: make it again.
            ForgetOwnDrawable();
            InvalidateRender(SkUiRenderDirty.Props);
        }
        return this;
    }

    /// <summary>Sets the loading placeholder.</summary>
    public SkUiCoreImage SetLoadingPlaceholder(SkUiImageSource? value) => SetPlaceholder(ref _loadingPlaceholder, value, nameof(LoadingPlaceholder));

    /// <summary>Sets the error placeholder.</summary>
    public SkUiCoreImage SetErrorPlaceholder(SkUiImageSource? value) => SetPlaceholder(ref _errorPlaceholder, value, nameof(ErrorPlaceholder));

    /// <summary>Sets the loading and error placeholders.</summary>
    public SkUiCoreImage SetPlaceholders(SkUiImageSource? loading, SkUiImageSource? error) => SetLoadingPlaceholder(loading).SetErrorPlaceholder(error);

    /// <summary>Sets whether placeholders get the image's transformations and downsampling.</summary>
    public SkUiCoreImage SetTransformPlaceholders(bool value)
    {
        if (SetProperty(ref _transformPlaceholders, value, nameof(TransformPlaceholders)))
            _slot.SetPlaceholders(_loadingPlaceholder, _errorPlaceholder, value);
        return this;
    }

    private SkUiCoreImage SetPlaceholder(ref SkUiImageSource? field, SkUiImageSource? value, string name)
    {
        if (SetProperty(ref field, value, name))
            _slot.SetPlaceholders(_loadingPlaceholder, _errorPlaceholder, _transformPlaceholders);
        return this;
    }

    /// <summary>Fit, fill, stretch or center (unscaled) within the arranged bounds.</summary>
    public Aspect Aspect
    {
        get => _aspect;
        set => SetAspect(value);
    }

    /// <summary>The source being shown, or <c>null</c> (also after <see cref="SetImage"/>).</summary>
    public SkUiImageSource? Source => _source;

    /// <summary>Whether an animated GIF / WebP plays (default <c>false</c>: the first frame shows).</summary>
    public bool IsAnimationPlaying
    {
        get => _slot.IsAnimationPlaying;
        set => SetIsAnimationPlaying(value);
    }

    /// <summary>Transformations applied in order to the decoded image (see <c>SkUiImage.Transformations</c>).</summary>
    public IReadOnlyList<ISkUiImageTransformation> Transformations => _options.Transformations ?? [];

    /// <summary>Which caches the load may use (default <see cref="SkUiImageCacheType.All"/>).</summary>
    public SkUiImageCacheType CacheType
    {
        get => _options.CacheType;
        set => SetCacheType(value);
    }

    /// <summary>
    /// This node's cache identity for <see cref="Source"/> (<c>null</c>: the app's
    /// <see cref="SkUiImageCache.CacheKeyFactory"/>, else the source's own key; see <c>SkUiImage.CacheKey</c>).
    /// </summary>
    public string? CacheKey
    {
        get => _options.CacheKey;
        set => SetCacheKey(value);
    }

    /// <summary>Decode at most this wide, in DIPs at the display density (0: no bound).</summary>
    public double DownsampleWidth => _options.DownsampleWidth;

    /// <summary>Whether a loaded image fades in over its loading placeholder (see <c>SkUiImage.FadeAnimationEnabled</c>; default <c>false</c>).</summary>
    public bool FadeAnimationEnabled
    {
        get => _fadeAnimationEnabled;
        set => SetFadeAnimation(value);
    }

    /// <summary>The fade's length in milliseconds (<c>null</c>: the look's <see cref="SkUiTransitionKind.ImageFadeIn"/>; 0: no fade).</summary>
    public int? FadeAnimationDuration
    {
        get => _fadeAnimationDuration;
        set => SetFadeAnimationDuration(value);
    }

    /// <summary>Whether images from the memory cache fade in too (default <c>false</c>).</summary>
    public bool FadeAnimationForCachedImages
    {
        get => _fadeAnimationForCachedImages;
        set => SetFadeAnimationForCachedImages(value);
    }

    /// <summary>Sets whether a loaded image fades in, and, when given, the fade's length in milliseconds.</summary>
    public SkUiCoreImage SetFadeAnimation(bool enabled, int? duration = null)
    {
        if (duration is not null)
            SetFadeAnimationDuration(duration);
        SetProperty(ref _fadeAnimationEnabled, enabled, nameof(FadeAnimationEnabled));
        return this;
    }

    /// <summary>Sets <see cref="FadeAnimationEnabled"/>.</summary>
    public SkUiCoreImage SetFadeAnimationEnabled(bool value) => SetFadeAnimation(value);

    /// <summary>Sets the fade's length in milliseconds (<c>null</c>: the look's).</summary>
    public SkUiCoreImage SetFadeAnimationDuration(int? value)
    {
        if (value is < 0)
            throw new ArgumentOutOfRangeException(nameof(value), value, "The fade duration cannot be negative.");
        SetProperty(ref _fadeAnimationDuration, value, nameof(FadeAnimationDuration));
        return this;
    }

    /// <summary>Sets whether images from the memory cache fade in too.</summary>
    public SkUiCoreImage SetFadeAnimationForCachedImages(bool value)
    {
        SetProperty(ref _fadeAnimationForCachedImages, value, nameof(FadeAnimationForCachedImages));
        return this;
    }

    /// <summary>Whether the image decodes no larger than the node is arranged (see <see cref="SetDownsampleToViewSize"/>).</summary>
    public bool DownsampleToViewSize
    {
        get => _downsampleToViewSize;
        set => SetDownsampleToViewSize(value);
    }

    /// <summary>Decode at most this high, in DIPs at the display density (0: no bound).</summary>
    public double DownsampleHeight => _options.DownsampleHeight;

    /// <summary>Current asynchronous load task (completed when idle).</summary>
    public Task LoadingTask => _slot.LoadingTask;

    /// <summary>Whether the current source is loading.</summary>
    public bool IsLoading => _slot.IsLoading;

    /// <summary>
    /// How far the load is: the fraction of a download received (0–1), -1 while downloading without a known size, 1 once
    /// the image is shown, 0 otherwise (see <c>SkUiImage.LoadingProgress</c>).
    /// </summary>
    public double LoadingProgress => _slot.LoadingProgress;

    /// <summary>Last load error for the current source, or <c>null</c> on success.</summary>
    public Exception? LoadError => _slot.LoadError;

    /// <summary>
    /// Intrinsic size in DIPs: source pixels divided by the source's density (a MauiImage lays out at its base size,
    /// other bitmaps one pixel per DIP; a font glyph at its font size).
    /// </summary>
    /// <remarks>Large sources are decoded at reduced resolution (<see cref="SkUiImageDecoder.MaxDecodeDimension"/>, downsampling); this still reports the source size.</remarks>
    public Size ImageSize => _slot.Size;

    /// <summary>Whether the image is fading in (tests).</summary>
    internal bool IsFadingIn => _fade is { IsActive: true };

    /// <summary>The shown cache entry (tests: views of one source share it).</summary>
    internal SkUiCachedImage? CachedImage => _slot.Entry;

    /// <summary>Sets aspect mode.</summary>
    public SkUiCoreImage SetAspect(Aspect value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        var old = _aspect;
        if (!SetProperty(ref _aspect, value, nameof(Aspect))) return this;
        InvalidatePaint();
        if (_slot.Entry is { IsVector: true })
        {
            if (value == Aspect.Center && old != Aspect.Center)
            {
                _viewSizedDecode.Stop();
                _viewSizedDecode.ForgetVector();
                _slot.Load(_source, _options, keepShown: true); // drawn unscaled: at its own size, not the view's
            }
            else
            {
                InvalidateMeasure(); // the next arrange draws it for this aspect
            }
        }
        // Fitting and covering decode to different bounds; a centered image is not downsampled to the node.
        else if (_downsampleToViewSize && _source is not null
            && (SkUiViewSizedDecode.Fills(old) != SkUiViewSizedDecode.Fills(value) || (old == Aspect.Center) != (value == Aspect.Center)))
        {
            Load(restart: false);
        }
        return this;
    }

    /// <summary>Plays or pauses an animated image.</summary>
    public SkUiCoreImage SetIsAnimationPlaying(bool value)
    {
        if (_slot.IsAnimationPlaying == value) return this;
        _slot.IsAnimationPlaying = value;
        OnPropertyChanged(nameof(IsAnimationPlaying));
        return this;
    }

    /// <summary>
    /// Assigns a decoded image. When <paramref name="ownsImage"/> is <c>true</c>, this node disposes it when it is replaced or cleared, or when the node is collected.
    /// </summary>
    public SkUiCoreImage SetImage(SKImage? image, bool ownsImage = true)
    {
        _source = null;
        _viewSizedDecode.Stop();
        _slot.SetImage(image, ownsImage);
        return this;
    }

    /// <summary>Loads <paramref name="source"/> (<c>null</c> clears); an equal source already shown does not reload.</summary>
    public SkUiCoreImage SetSource(SkUiImageSource? source)
    {
        if (source is not null && Equals(_source, source) && (_slot.Entry is not null || _slot.IsLoading || _viewSizedDecode.IsWaiting))
            return this;
        _source = source;
        Load(restart: true);
        return this;
    }

    /// <summary>
    /// Loads an absolute file, or a package name: the <c>MauiImage</c> for the display density, else a raw package
    /// asset (see <see cref="SkUiImageSource.FromFile"/>).
    /// </summary>
    public SkUiCoreImage SetSourceFile(string path) => SetSource(SkUiImageSource.FromFile(path));

    /// <summary>
    /// Loads an image from a stream factory. The returned stream is disposed after decode. Without
    /// <paramref name="cacheKey"/> each load decodes (not cached); with one, nodes with the same key share the image.
    /// </summary>
    public SkUiCoreImage SetSourceStream(Func<CancellationToken, Task<Stream>> open, string? cacheKey = null) =>
        SetSource(SkUiImageSource.FromStream(open, cacheKey));

    /// <summary>
    /// Loads an image from an HTTP(S) URI (plain http needs the platform's cleartext permission), kept in the disk
    /// cache for <paramref name="cacheValidity"/> (default one day) when <paramref name="cachingEnabled"/>.
    /// </summary>
    public SkUiCoreImage SetSourceUri(Uri uri, bool cachingEnabled = true, TimeSpan? cacheValidity = null) =>
        SetSource(SkUiImageSource.FromUri(uri, cachingEnabled, cacheValidity));

    /// <summary>Shows a font glyph (MAUI's <c>FontImageSource</c>; see <see cref="SkUiImageSource.FromFont"/>).</summary>
    public SkUiCoreImage SetSourceFont(string glyph, string? fontFamily = null, double size = SkUiFontImageSource.DefaultSize, Color? color = null,
        FontAttributes fontAttributes = FontAttributes.None) =>
        SetSource(SkUiImageSource.FromFont(glyph, fontFamily, size, color, fontAttributes));

    /// <summary>Replaces the transformations (reloads the source).</summary>
    public SkUiCoreImage SetTransformations(params ISkUiImageTransformation[] transformations)
    {
        ArgumentNullException.ThrowIfNull(transformations);
        return SetTransformations((ReadOnlySpan<ISkUiImageTransformation>)transformations);
    }

    /// <summary>Replaces the transformations (reloads the source), without a params array.</summary>
    public SkUiCoreImage SetTransformations(params ReadOnlySpan<ISkUiImageTransformation> transformations)
    {
        var list = transformations.IsEmpty ? null : transformations.ToArray();
        if (list is not null && Array.IndexOf(list, null) >= 0)
            throw new ArgumentException("Transformations cannot be null.", nameof(transformations));
        return SetOptions(_options with { Transformations = list }, nameof(Transformations));
    }

    /// <summary>Sets the caches the load may use (reloads the source).</summary>
    public SkUiCoreImage SetCacheType(SkUiImageCacheType value)
    {
        SkUiValidate.ThrowIfNotDefined(value, nameof(value));
        return SetOptions(_options with { CacheType = value }, nameof(CacheType));
    }

    /// <summary>Sets the cache identity of the source (<c>null</c> or empty: the default; reloads the source).</summary>
    public SkUiCoreImage SetCacheKey(string? value) =>
        SetOptions(_options with { CacheKey = string.IsNullOrEmpty(value) ? null : value }, nameof(CacheKey));

    /// <summary>
    /// Sets whether the image decodes no larger than the node is arranged (see <c>SkUiImage.DownsampleToViewSize</c>):
    /// a new source starts loading at the node's next arrange.
    /// </summary>
    public SkUiCoreImage SetDownsampleToViewSize(bool value)
    {
        if (!SetProperty(ref _downsampleToViewSize, value, nameof(DownsampleToViewSize))) return this;
        if (_source is not null)
            Load(restart: false);
        return this;
    }

    /// <summary>Sets <see cref="DownsampleWidth"/> in DIPs (0: no bound; reloads the source).</summary>
    public SkUiCoreImage SetDownsampleWidth(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        return SetOptions(_options with { DownsampleWidth = value }, nameof(DownsampleWidth));
    }

    /// <summary>Sets <see cref="DownsampleHeight"/> in DIPs (0: no bound; reloads the source).</summary>
    public SkUiCoreImage SetDownsampleHeight(double value)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(value, nameof(value));
        return SetOptions(_options with { DownsampleHeight = value }, nameof(DownsampleHeight));
    }

    /// <summary>Sets the decode bounds in DIPs (0: no bound; reloads the source).</summary>
    public SkUiCoreImage SetDownsample(double width, double height)
    {
        SkUiValidate.ThrowIfNegativeOrNotFinite(width, nameof(width));
        SkUiValidate.ThrowIfNegativeOrNotFinite(height, nameof(height));
        var old = _options;
        _options = old with { DownsampleWidth = width, DownsampleHeight = height };
        if (_options == old) return this;
        // Exact: whether each value changed.
        if (old.DownsampleWidth != width) OnPropertyChanged(nameof(DownsampleWidth));
        if (old.DownsampleHeight != height) OnPropertyChanged(nameof(DownsampleHeight));
        if (_source is not null)
            Load(restart: false);
        return this;
    }

    private SkUiCoreImage SetOptions(SkUiImageOptions options, string property)
    {
        if (_options == options) return this;
        _options = options;
        OnPropertyChanged(property);
        if (_source is not null)
            Load(restart: false);
        return this;
    }

    /// <summary>Loads the current source again (for example after <see cref="SkUiImageCache.RemoveAsync(SkUiImageSource)"/>).</summary>
    /// <remarks>With <see cref="DownsampleToViewSize"/> before the node was arranged, the load starts at its arrange.</remarks>
    public Task ReloadAsync()
    {
        return _source is null ? Task.CompletedTask : Load(restart: false);
    }

    /// <summary>Clears the current image and source.</summary>
    public SkUiCoreImage Clear()
    {
        _source = null;
        Load(restart: true);
        return this;
    }

    // A new source (restart) waits for the next arrange with DownsampleToViewSize; new settings reuse the bounds decided.
    private Task Load(bool restart)
    {
        _viewSizedDecode.ForgetVector();
        if (SkUiViewSizedDecode.ForVectorSource(_source, ImageArea(Frame.Size), _options, _aspect, out var sized))
        {
            _viewSizedDecode.Stop();
            _viewSizedDecode.MarkSizedAsVector();
            return _slot.Load(_source, sized);
        }
        if (_source is null || !SkUiViewSizedDecode.AppliesTo(_downsampleToViewSize, _options, _aspect))
        {
            _viewSizedDecode.Stop();
            return _slot.Load(_source, _options);
        }
        if (restart || !_viewSizedDecode.HasBounds)
        {
            // Empty until then, so the arrange that starts the load is the layout's size, not the previous image's.
            _viewSizedDecode.Wait();
            _slot.Load(null, _options);
            return Task.CompletedTask;
        }
        return _slot.Load(_source, _viewSizedDecode.Apply(_options, _aspect));
    }

    /// <inheritdoc />
    protected override void ArrangeContent(Size size)
    {
        base.ArrangeContent(size);
        if (_slot.TryGetVector(out var idle, out var intrinsic, out var pixels))
        {
            // One redraw at a time: the one finishing invalidates the measure, so this runs again with the latest size. A
            // redraw would end a fade: it waits for the fade's end, which comes back here too.
            if (idle && _viewSizedDecode.FollowVector(ImageArea(size), intrinsic, pixels, _options, _aspect, out var redraw))
                _slot.Load(_source, redraw, keepShown: true);
            return;
        }
        var sizedBitmap = idle && _source is not null && _slot.Entry is not null && _viewSizedDecode.TakeSizedBitmap();
        if (sizedBitmap)
        {
            if (!_downsampleToViewSize)
            {
                _slot.Load(_source, _options, keepShown: true);
                return;
            }
            _viewSizedDecode.Wait();
        }
        // A view that outgrew an image decoded at full size keeps it: larger bounds give no more pixels.
        if (_viewSizedDecode.OnArranged(size, out var grew) && !(grew && _slot.Entry is { IsReduced: false }))
            _slot.Load(_source, _viewSizedDecode.Apply(_options, _aspect), keepShown: grew || sizedBitmap);
    }

    /// <summary>The part of the arranged <paramref name="size"/> the image is drawn in.</summary>
    private protected virtual Size ImageArea(Size size) => size;

    /// <summary>The padding around the image (an image button's), in which the image is fitted.</summary>
    private protected virtual Thickness ImagePadding => default;

    /// <summary>The content anchor is inside the padding; the image anchor where the image is drawn (aspect kept, cut to the area).</summary>
    protected override Rect GetBadgeAnchor(SkUiBadgeAnchor anchor)
    {
        if (anchor == SkUiBadgeAnchor.Bounds)
            return base.GetBadgeAnchor(anchor);
        var area = SkUiView.Inside(new Rect(0, 0, Math.Max(0, Frame.Width), Math.Max(0, Frame.Height)), ImagePadding, rightToLeft: false);
        return anchor == SkUiBadgeAnchor.Image && SkUiBadgeState.FitImage(area, _slot.DisplayedSize, _aspect) is { } image ? image : area;
    }

    private void PublishState()
    {
        if (_fade is { IsActive: true } && !_slot.IsFading)
            EndFade(); // a new load or image replaced the one fading in
        OnPropertyChanged(nameof(IsLoading));
        OnPropertyChanged(nameof(LoadingProgress));
        OnPropertyChanged(nameof(LoadError));
        OnPropertyChanged(nameof(ImageSize));
        OnPropertyChanged(nameof(IsShowingPlaceholder));
        InvalidateMeasure();
    }

    /// <inheritdoc />
    /// <remarks>The image's size, else the placeholder's while one shows.</remarks>
    protected override Size MeasureContent(double widthConstraint, double heightConstraint) => _slot.DisplayedSize;

    /// <inheritdoc />
    protected override void OnPaintContent(SKCanvas canvas) => PaintImage(canvas, new SKRect(0, 0, (float)Frame.Width, (float)Frame.Height));

    /// <summary>Draws the current image (frame) into <paramref name="area"/> (local DIPs) with <see cref="Aspect"/>; nothing while none is set.</summary>
    protected void PaintImage(SKCanvas canvas, SKRect area)
    {
        // While the image fades in, the content shows the placeholder it fades in over (the compositor draws the image).
        var placeholder = _slot.IsFading && _fade is { PaintsImage: false };
        var color = _imageColor is not null && (_transformPlaceholders || !(placeholder || _slot.IsShowingPlaceholder)) ? _imageColor : null;
        // AspectFill and Center draw past the area (the parent's clip cuts them, not the image): the layer must not.
        var tintCount = SkUiImageButtonDrawing.BeginImageColor(canvas, color, _aspect is Aspect.AspectFit or Aspect.Fill ? area : null);
        if (placeholder)
            _slot.PaintPlaceholder(canvas, area, _aspect);
        else
            _slot.Paint(canvas, area, _aspect);
        SkUiImageButtonDrawing.EndImageColor(canvas, tintCount);
    }

    // Called by the slot when a load succeeds with nothing shown: whether the image fades in.
    private bool StartsFade(SkUiImageOrigin origin)
    {
        if (!_fadeAnimationEnabled || SkUiImageSlot.CompletingWithoutDispatcher
            || (origin == SkUiImageOrigin.MemoryCache && !_fadeAnimationForCachedImages))
            return false;
        if (!(_fade ??= new SkUiImageFade()).Start(this, _fadeAnimationDuration, EndFade))
            return false;
        InvalidateRender(SkUiRenderDirty.Props);
        return true;
    }

    private void EndFade()
    {
        if (_fade?.Finish() != true)
            return;
        _fade.ForgetDrawable();
        _slot.EndFade();
        if (_slot.Entry is { IsVector: true } || _viewSizedDecode.IsSizedAsVector)
            InvalidateMeasure(); // the redraw or reload that waited for the fade
        InvalidatePaint();
        InvalidateRender(SkUiRenderDirty.Props);
    }

    /// <inheritdoc />
    internal override void OnGetRenderProps(ref SkUiRenderProps props)
    {
        base.OnGetRenderProps(ref props);
        if (_fade is { IsActive: true } fade)
            props.Drawable = fade.GetDrawable(_slot.Image, props.Width, props.Height, _aspect, _paintFadeLayer ??= OnPaintContent);
    }

    /// <inheritdoc />
    internal override void ReleaseDrawingResources()
    {
        base.ReleaseDrawingResources();
        _fade?.ForgetDrawable();
    }

    /// <inheritdoc />
    /// <remarks>A skeleton's bones replaced the fade's drawable (the view disposes it): the next commit makes a new one.</remarks>
    private protected override void ForgetOwnDrawable() => _fade?.ForgetDrawable();

    /// <inheritdoc />
    /// <remarks>A fade in progress ends (the image shows): its clock no longer holds the view.</remarks>
    protected override void OnAnimationRootChanged(bool subtreeDetached = false)
    {
        base.OnAnimationRootChanged(subtreeDetached);
        EndFade();
    }

    /// <inheritdoc />
    protected override void OnPopulateSemantics(SkUiSemanticsInfo info)
    {
        base.OnPopulateSemantics(info);
        info.Role = SkUiSemanticsRole.Image;
    }
}
