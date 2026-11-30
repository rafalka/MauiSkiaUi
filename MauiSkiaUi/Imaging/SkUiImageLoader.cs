using System.Text;
using SkiaSharp;

namespace MauiSkiaUi;

/// <summary>How a view wants its image: caches to use, decode bounds and transformations (part of the cache key).</summary>
/// <param name="CacheType">Caches the load may use.</param>
/// <param name="DownsampleWidth">Decode at most this wide, in DIPs (0: no bound); the intrinsic size stays the source's.</param>
/// <param name="DownsampleHeight">Decode at most this high, in DIPs (0: no bound).</param>
/// <param name="Transformations">Applied in order to the decoded image; <c>null</c> or empty: none.</param>
/// <param name="DownsampleToFill">
/// With both bounds, decode just large enough to cover them (aspect fill: an avatar's photo) instead of fitting inside them.
/// </param>
/// <param name="CacheKey">
/// The view's cache identity for its source (<c>SkUiImage.CacheKey</c>), in place of the app's factory and the source's
/// own key; <c>null</c> or empty: those. Placeholders do not use it.
/// </param>
internal readonly record struct SkUiImageOptions(
    SkUiImageCacheType CacheType = SkUiImageCacheType.All,
    double DownsampleWidth = 0,
    double DownsampleHeight = 0,
    IReadOnlyList<ISkUiImageTransformation>? Transformations = null,
    bool DownsampleToFill = false,
    string? CacheKey = null);

/// <summary>A lease on a loaded image and where it came from (<see cref="SkUiImageOrigin.MemoryCache"/> for a cache hit).</summary>
internal readonly record struct SkUiImageLoad(SkUiCachedImage Image, SkUiImageOrigin Origin);

/// <summary>What a source needs while loading: the display scale, whether it may use the disk cache, decode bounds.</summary>
internal sealed class SkUiImageLoadContext(float displayScale, bool useDiskCache, SKSizeI maxPixels, string? sourceKey, bool fill = false)
{
    /// <summary>Where the source read its bytes from; each source sets it while loading.</summary>
    public SkUiImageOrigin Origin { get; set; } = SkUiImageOrigin.Stream;

    /// <summary>The source's cache key (custom from <see cref="SkUiImageCache.CacheKeyFactory"/>, else its own); names its disk-cache file.</summary>
    public string? SourceKey { get; } = sourceKey;

    /// <summary>Pixels per DIP of the main display (picks density-specific MauiImage files and font raster size).</summary>
    public float DisplayScale { get; } = displayScale;

    /// <summary>Whether downloads may be read from and written to the disk cache.</summary>
    public bool UseDiskCache { get; } = useDiskCache;

    /// <summary>Decode bounds in pixels per axis (0: none).</summary>
    public SKSizeI MaxPixels { get; } = maxPixels;

    /// <summary>Whether <see cref="MaxPixels"/> is covered (aspect fill) rather than fitted.</summary>
    public bool Fill { get; } = fill;

    /// <summary>The vector source this load is for, once it has started: its color and size when the bytes turn out to be an SVG.</summary>
    public SkUiVectorSource? Vector { get; set; }

    /// <summary>The download being written to the disk cache, once the source started writing it (a preload waits for it).</summary>
    public Task? DiskWrite { get; set; }

    /// <summary>Told the bytes received and the total (<c>null</c>: unknown) while a download runs, on its thread.</summary>
    public Action<long, long?>? Progress { get; set; }

    /// <summary>Decodes off the UI thread, a few images at a time so a list of images does not flood the thread pool.</summary>
    public Task<SkUiDecodedImage> DecodeAsync(byte[] bytes, float sourceScale, CancellationToken token)
    {
        var bounds = MaxPixels;
        var fill = Fill;
        var displayScale = DisplayScale;
        var vector = Vector;
        return RenderAsync(() => SkUiImageDecoder.Decode(bytes, sourceScale, bounds, fill, displayScale, vector, token), token);
    }

    /// <summary>Reads and draws an SVG's text off the UI thread, as <see cref="DecodeAsync"/>.</summary>
    public Task<SkUiDecodedImage> DecodeVectorTextAsync(string text, CancellationToken token)
    {
        var bounds = MaxPixels;
        var fill = Fill;
        var displayScale = DisplayScale;
        var vector = Vector;
        return RenderAsync(() => SkUiImageDecoder.DrawVector(SkUiVectorDocument.ParseText(text, token), 1, bounds, fill, displayScale, vector, token), token);
    }

    /// <summary>Runs <paramref name="render"/> (a decode, a platform drawable drawn) off the UI thread, as <see cref="DecodeAsync"/>.</summary>
    public async Task<SkUiDecodedImage> RenderAsync(Func<SkUiDecodedImage> render, CancellationToken token)
    {
        await SkUiImageLoader.DecodeGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await Task.Run(render, token).ConfigureAwait(false);
        }
        finally
        {
            SkUiImageLoader.DecodeGate.Release();
        }
    }
}

/// <summary>
/// The image pipeline shared by both layers (N9): memory cache → one shared load per key → source (disk cache,
/// download, package, file, stream, font) → decode → transformations → memory cache. Returns leases
/// (<see cref="SkUiCachedImage"/>) the caller releases.
/// </summary>
internal static class SkUiImageLoader
{
    /// <summary>The largest encoded image accepted.</summary>
    internal const int MaxEncodedBytes = 32 * 1024 * 1024;

    internal static readonly SemaphoreSlim DecodeGate = new(Math.Max(2, Environment.ProcessorCount));
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, Pending> InFlight = new(StringComparer.Ordinal);
    private static float _displayScale;
    private static int _decodes;

    /// <summary>Decodes and glyph renders so far (tests: a second view of a cached source adds none).</summary>
    internal static int LoadCount => Volatile.Read(ref _decodes);

    /// <summary>Pixels per DIP of the main display; resolved on first use from the UI thread, 1 without a platform.</summary>
    internal static float DisplayScale
    {
        get
        {
            var scale = Volatile.Read(ref _displayScale);
            if (scale > 0)
                return scale;
#if ANDROID || IOS || MACCATALYST || WINDOWS
            try
            {
                var density = DeviceDisplay.Current.MainDisplayInfo.Density;
                if (density > 0)
                    Volatile.Write(ref _displayScale, scale = (float)density);
            }
            catch (Exception)
            {
                // Not on the UI thread or no display yet: 1 for now, resolved again next time.
            }
            return scale > 0 ? scale : 1;
#else
            return 1;
#endif
        }
        set => Volatile.Write(ref _displayScale, value);
    }

    /// <summary>
    /// A lease on the image for <paramref name="source"/>. A memory-cache hit (and a font glyph) completes synchronously.
    /// Concurrent loads of one key share the work, which is cancelled only when every waiter cancelled.
    /// <paramref name="progress"/> is told how a download goes (bytes received, total or <c>null</c>), on the download's
    /// thread, also when the download is another waiter's; not while the caller holds a lock the reports could need.
    /// </summary>
    internal static ValueTask<SkUiImageLoad> LoadAsync(SkUiImageSource source, in SkUiImageOptions options, CancellationToken token,
        Action<long, long?>? progress = null)
    {
        var load = Load(source, options, token, progress, out var hit);
        if (hit is not null)
            return new ValueTask<SkUiImageLoad>(new SkUiImageLoad(hit, SkUiImageOrigin.MemoryCache));
        if (load!.IsCompletedSuccessfully)
            return new ValueTask<SkUiImageLoad>(new SkUiImageLoad(load.Result, load.Result.Origin));
        return new ValueTask<SkUiImageLoad>(WithOrigin(load));
    }

    /// <summary>
    /// Whether the memory cache could be asked for <paramref name="source"/> without loading it: then <paramref name="hit"/>
    /// is a lease on the cached image, or <c>null</c> on a miss (or when the options skip the memory cache). <c>false</c>
    /// when the cache key cannot be made (the app's factory or a transformation's key failed): a load reports the error.
    /// </summary>
    internal static bool TryPeek(SkUiImageSource source, in SkUiImageOptions options, out SkUiCachedImage? hit)
    {
        hit = null;
        if (options.CacheType is not (SkUiImageCacheType.All or SkUiImageCacheType.Memory))
            return true;
        string? key;
        try
        {
            // The live transformations: their keys are what the snapshot a load takes would have.
            key = MemoryKey(source, options, SourceKey(source, options.CacheKey), MaxPixels(options, DisplayScale), options.Transformations);
        }
        catch (Exception)
        {
            return false;
        }
        if (key is not null)
            hit = SkUiImageMemoryCache.TryGet(key);
        return true;
    }

    /// <summary>
    /// <see cref="SkUiImageCache.PreloadAsync(SkUiImageSource, SkUiImageCacheType, CancellationToken)"/>: a URI's download into the disk cache (decoded at 1×1 only to check it is an
    /// image, as a view's load keeps only bytes that decode), then a full-size decode into the memory cache.
    /// </summary>
    internal static async Task PreloadAsync(SkUiImageSource source, SkUiImageCacheType caches, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (caches is SkUiImageCacheType.All or SkUiImageCacheType.Disk && source.BytesSource is SkUiUriImageSource { CachingEnabled: true } uri
            && SkUiImageCache.DiskCacheMaxBytes > 0)
        {
            string? sourceKey;
            try
            {
                sourceKey = SourceKey(source);
            }
            catch (Exception error)
            {
                throw new InvalidOperationException("SkUiImageCache.CacheKeyFactory failed.", error);
            }
            var context = new SkUiImageLoadContext(DisplayScale, useDiskCache: true, new SKSizeI(1, 1), sourceKey);
            var decoded = await uri.LoadAsync(context, token).ConfigureAwait(false);
            Dispose(decoded.Frames);
            if (context.DiskWrite is { } write)
                await write.ConfigureAwait(false);
        }
        if (caches is SkUiImageCacheType.All or SkUiImageCacheType.Memory)
        {
            var load = await LoadAsync(source, new SkUiImageOptions(caches), token).ConfigureAwait(false);
            load.Image.Release(); // the memory cache keeps its own reference (unless the image alone exceeds the budget)
        }
    }

    // Not an async method: a cancelled load passes through without being thrown (each await of one throws, and replaced
    // loads are cancelled all the time).
    private static Task<SkUiImageLoad> WithOrigin(Task<SkUiCachedImage> load)
    {
        var result = new TaskCompletionSource<SkUiImageLoad>();
        load.ContinueWith(static (task, state) =>
        {
            var target = (TaskCompletionSource<SkUiImageLoad>)state!;
            if (task.IsCompletedSuccessfully)
                target.TrySetResult(new SkUiImageLoad(task.Result, task.Result.Origin));
            else if (task.IsCanceled)
                target.TrySetCanceled();
            else
                target.TrySetException(task.Exception!.InnerExceptions);
        }, result, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return result.Task;
    }

    /// <summary>The load for <paramref name="source"/>, or <c>null</c> with the lease in <paramref name="hit"/> for a memory-cache hit.</summary>
    private static Task<SkUiCachedImage>? Load(SkUiImageSource source, in SkUiImageOptions options, CancellationToken token,
        Action<long, long?>? progress, out SkUiCachedImage? hit)
    {
        hit = null;
        var scale = DisplayScale;
        var maxPixels = MaxPixels(options, scale);
        string? sourceKey;
        try
        {
            sourceKey = SourceKey(source, options.CacheKey);
        }
        catch (Exception error)
        {
            return Task.FromException<SkUiCachedImage>(new InvalidOperationException("SkUiImageCache.CacheKeyFactory failed.", error));
        }
        var fill = Fills(options, maxPixels);
        // The key and the work use the same settings: copies taken now.
        var transformations = SkUiImageTransformation.Snapshot(options.Transformations);
        var key = options.CacheType is SkUiImageCacheType.All or SkUiImageCacheType.Memory
            ? MemoryKey(source, options, sourceKey, maxPixels, transformations) : null;
        // A hit needs no load context.
        if (key is not null && SkUiImageMemoryCache.TryGet(key) is { } cached)
        {
            hit = cached;
            return null;
        }
        var context = new SkUiImageLoadContext(scale, options.CacheType is SkUiImageCacheType.All or SkUiImageCacheType.Disk, maxPixels, sourceKey, fill);
        if (key is null)
        {
            context.Progress = progress;
            return LoadCoreAsync(source, transformations, context, null, token);
        }
        return LoadSharedAsync(source, transformations, context, key, progress, token);
    }

    private static SKSizeI MaxPixels(in SkUiImageOptions options, float scale) =>
        new(Pixels(options.DownsampleWidth, scale), Pixels(options.DownsampleHeight, scale));

    private static bool Fills(in SkUiImageOptions options, SKSizeI maxPixels) =>
        options.DownsampleToFill && maxPixels.Width > 0 && maxPixels.Height > 0;

    private static string? MemoryKey(SkUiImageSource source, in SkUiImageOptions options, string? sourceKey, SKSizeI maxPixels,
        IReadOnlyList<ISkUiImageTransformation>? transformations) =>
        KeyFor(sourceKey, options with { Transformations = transformations, DownsampleToFill = Fills(options, maxPixels) }, maxPixels,
            source as SkUiVectorSource);

    internal static int Pixels(double dips, float scale) =>
        dips > 0 && double.IsFinite(dips) ? Math.Max(1, (int)Math.Ceiling(dips * scale)) : 0;

    /// <summary>
    /// The source's cache identity: the view's <paramref name="viewKey"/>, else the app's
    /// <see cref="SkUiImageCache.CacheKeyFactory"/> key (both kept apart from the built-in keys by one prefix, so a view's
    /// key and a factory's key that are equal share an entry), else the source's own key; <c>null</c>: not cacheable.
    /// </summary>
    internal static string? SourceKey(SkUiImageSource source, string? viewKey = null)
    {
        // The bytes' identity: a download on disk is shared by every color and size, and the app's factory sees the real source.
        source = source.BytesSource;
        if (source is SkUiFailedImageSource)
            return null;
        if (!string.IsNullOrEmpty(viewKey))
            return CustomKey(viewKey);
        var custom = SkUiImageCache.CacheKeyFactory?.Invoke(source);
        return string.IsNullOrEmpty(custom) ? source.CacheKey : CustomKey(custom);
    }

    /// <summary>The cache identity of an app-chosen key (a view's or the factory's).</summary>
    internal static string CustomKey(string key) => "key:" + key;

    /// <summary>The memory-cache key: the source's key, then the decode bounds, a vector's color and size, and transformation keys.</summary>
    internal static string? KeyFor(string? sourceKey, in SkUiImageOptions options, SKSizeI maxPixels, SkUiVectorSource? vector = null)
    {
        if (sourceKey is null)
            return null;
        var key = new StringBuilder(sourceKey.Length + 32)
            .Append(sourceKey).Append(SkUiImageMemoryCache.OptionsSeparator)
            .Append(maxPixels.Width).Append('x').Append(maxPixels.Height).Append('/').Append(SkUiImageDecoder.MaxDecodeDimension);
        if (options.DownsampleToFill)
            key.Append("/fill");
        if (vector is not null)
            key.Append(SkUiImageMemoryCache.OptionsSeparator).Append(vector.DrawingKey);
        if (options.Transformations is { Count: > 0 } transformations)
        {
            foreach (var transformation in transformations)
                key.Append(SkUiImageMemoryCache.OptionsSeparator).Append(transformation.Key);
        }
        return key.ToString();
    }

    private static Task<SkUiCachedImage> LoadSharedAsync(SkUiImageSource source, IReadOnlyList<ISkUiImageTransformation>? transformations,
        SkUiImageLoadContext context, string key, Action<long, long?>? progress, CancellationToken token)
    {
        Pending pending;
        var created = false;
        lock (Gate)
        {
            if (!InFlight.TryGetValue(key, out pending!))
            {
                InFlight[key] = pending = new Pending(key);
                created = true;
            }
            pending.Waiters++;
            if (progress is not null)
                pending.Listen(progress);
        }
        if (created)
        {
            context.Progress = pending.Report;
            _ = RunAsync(pending, LoadCoreAsync(source, transformations, context, key, pending.Cancellation.Token));
        }

        return new Waiter(pending, progress, token).Task;
    }

    /// <summary>Publishes the shared load; while waiters remain, the result keeps a reference of its own for them.</summary>
    private static async Task RunAsync(Pending pending, Task<SkUiCachedImage> load)
    {
        try
        {
            var image = await load.ConfigureAwait(false);
            lock (Gate)
            {
                Finish(pending);
                pending.Result = image;
                if (pending.Waiters == 0)
                    image.Release(); // everyone cancelled meanwhile; the memory cache may still hold it
            }
            pending.Completion.TrySetResult(image);
        }
        catch (OperationCanceledException)
        {
            lock (Gate)
                Finish(pending);
            pending.Completion.TrySetCanceled();
        }
        catch (Exception error)
        {
            lock (Gate)
                Finish(pending);
            pending.Completion.TrySetException(error);
        }
    }

    private static void Finish(Pending pending)
    {
        pending.Done = true;
        if (InFlight.TryGetValue(pending.Key, out var current) && ReferenceEquals(current, pending))
            InFlight.Remove(pending.Key);
        pending.Cancellation.Dispose();
    }

    private static void Leave(Pending pending, bool acquire, Action<long, long?>? progress)
    {
        lock (Gate)
        {
            if (progress is not null)
                pending.Unlisten(progress);
            if (acquire)
                pending.Result!.TryAcquire(); // cannot fail: the shared reference lives until the last waiter leaves
            if (--pending.Waiters > 0)
                return;
            if (!pending.Done)
            {
                pending.Cancellation.Cancel(); // nobody wants it any more
                InFlight.Remove(pending.Key);
            }
            else
            {
                pending.Result?.Release();
            }
        }
    }

    private static async Task<SkUiCachedImage> LoadCoreAsync(SkUiImageSource source, IReadOnlyList<ISkUiImageTransformation>? transformations,
        SkUiImageLoadContext context, string? key, CancellationToken token)
    {
        var loading = source.LoadAsync(context, token);
        var synchronous = loading.IsCompleted;
        var decoded = await loading.ConfigureAwait(false);
        Interlocked.Increment(ref _decodes);
        if (transformations is { Count: > 0 })
        {
            var input = decoded;
            var keys = key is null ? null : Keys(transformations);
            // Glyphs stay synchronous; decoded bitmaps are transformed off the UI thread. Either way Transform consumes
            // the input, also when it fails or is cancelled (between frames and transformations; Task.Run itself is not
            // cancelled, so the input always reaches Transform).
            decoded = synchronous
                ? Transform(input, transformations, token)
                : await Task.Run(() => Transform(input, transformations, token), CancellationToken.None).ConfigureAwait(false);
            // A custom transformation changed its settings meanwhile: the result is not what the key describes.
            if (keys is not null && keys != Keys(transformations))
                key = null;
        }
        if (token.IsCancellationRequested)
        {
            Dispose(decoded.Frames);
            token.ThrowIfCancellationRequested();
        }
        var image = new SkUiCachedImage(decoded, key, origin: context.Origin);
        SkUiImageMemoryCache.Add(image);
        return image;
    }

    private static string Keys(IReadOnlyList<ISkUiImageTransformation> transformations)
    {
        var keys = new StringBuilder();
        foreach (var transformation in transformations)
            keys.Append(transformation.Key).Append(SkUiImageMemoryCache.OptionsSeparator);
        return keys.ToString();
    }

    private static void Dispose(SKImage?[] frames)
    {
        foreach (var frame in frames)
            frame?.Dispose();
    }

    /// <summary>
    /// Applies <paramref name="transformations"/> to every frame. Consumes <paramref name="decoded"/>: its frames are
    /// disposed when replaced, and all of them when a transformation fails.
    /// </summary>
    internal static SkUiDecodedImage Transform(SkUiDecodedImage decoded, IReadOnlyList<ISkUiImageTransformation> transformations,
        CancellationToken token = default)
    {
        var first = decoded.Frames[0];
        var pixelsPerDip = (float)(first.Width / decoded.Size.Width);
        var dipsPerPixel = new SKSize((float)(decoded.Size.Width / first.Width), (float)(decoded.Size.Height / first.Height));
        var inputs = (SKImage?[])decoded.Frames.Clone();
        var frames = new SKImage?[inputs.Length];
        try
        {
            for (var index = 0; index < frames.Length; index++)
            {
                var current = inputs[index]!;
                inputs[index] = null;
                try
                {
                    foreach (var transformation in transformations)
                    {
                        token.ThrowIfCancellationRequested();
                        var next = transformation.Transform(current, pixelsPerDip) ?? throw new InvalidOperationException(
                            $"Image transformation '{transformation.Key}' returned null.");
                        if (!ReferenceEquals(next, current))
                            current.Dispose();
                        current = next;
                    }
                }
                catch
                {
                    current.Dispose();
                    throw;
                }
                frames[index] = current;
            }
            return decoded.WithFrames(frames!, dipsPerPixel);
        }
        catch
        {
            Dispose(frames);
            Dispose(inputs);
            throw;
        }
    }

    /// <summary>
    /// Reads <paramref name="stream"/> to the end and disposes it, at most <see cref="MaxEncodedBytes"/>, telling
    /// <paramref name="progress"/> the bytes read and <paramref name="total"/> after each chunk.
    /// </summary>
    internal static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken token, long? total = null, Action<long, long?>? progress = null)
    {
        await using (stream.ConfigureAwait(false))
        {
            using var bytes = new MemoryStream(total is > 0 and <= MaxEncodedBytes ? (int)total.Value : 0);
            var buffer = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
            {
                if (bytes.Length + read > MaxEncodedBytes)
                    throw new InvalidDataException("Image exceeds the 32 MiB encoded limit.");
                bytes.Write(buffer, 0, read);
                progress?.Invoke(bytes.Length, total);
            }
            return bytes.ToArray();
        }
    }

    /// <summary>
    /// Downloads an image; a non-success status or a text / JSON response fails. <paramref name="progress"/> hears 0 when
    /// the headers arrived, then the bytes received after each chunk, with <c>Content-Length</c> as the total.
    /// </summary>
    internal static async Task<byte[]> DownloadAsync(Uri uri, CancellationToken token, Action<long, long?>? progress = null)
    {
        using var response = await SkUiImageCache.HttpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is not null && (mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
            || mediaType.Contains("json", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException($"The response is not an image ({mediaType}).");
        var total = response.Content.Headers.ContentLength;
        progress?.Invoke(0, total);
        var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        return await ReadAllAsync(stream, token, total, progress).ConfigureAwait(false);
    }

    /// <summary>
    /// One caller's wait for a shared load. Leaving it (the caller's token cancelled) completes it as cancelled without
    /// throwing, so views that replace their loads (settings changed, rows scrolled away) cost no exceptions.
    /// </summary>
    private sealed class Waiter : TaskCompletionSource<SkUiCachedImage>
    {
        private readonly Pending _pending;
        private readonly Action<long, long?>? _progress;
        private readonly CancellationTokenRegistration _registration;
        private int _done;

        // Continuations run on the pool: a cancellation comes from the view's thread, inside its slot's lock.
        public Waiter(Pending pending, Action<long, long?>? progress, CancellationToken token) : base(TaskCreationOptions.RunContinuationsAsynchronously)
        {
            _pending = pending;
            _progress = progress;
            // Registered first: an already cancelled token leaves here, and the completion below then finds it done.
            _registration = token.UnsafeRegister(static (state, cancelled) => ((Waiter)state!).Cancel(cancelled), this);
            pending.Completion.Task.ContinueWith(static (task, state) => ((Waiter)state!).Complete(task), this,
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        private void Cancel(CancellationToken token)
        {
            if (Interlocked.Exchange(ref _done, 1) != 0)
                return;
            Leave(_pending, acquire: false, _progress);
            TrySetCanceled(token);
        }

        private void Complete(Task<SkUiCachedImage> task)
        {
            if (Interlocked.Exchange(ref _done, 1) != 0)
                return;
            _registration.Dispose();
            if (task.IsCompletedSuccessfully)
            {
                Leave(_pending, acquire: true, _progress);
                TrySetResult(task.Result);
                return;
            }
            Leave(_pending, acquire: false, _progress);
            if (task.IsCanceled)
                TrySetCanceled();
            else
                TrySetException(task.Exception!.InnerExceptions);
        }
    }

    private sealed class Pending(string key)
    {
        public string Key { get; } = key;
        public CancellationTokenSource Cancellation { get; } = new();
        public TaskCompletionSource<SkUiCachedImage> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Waiters;
        public bool Done;
        public SkUiCachedImage? Result;
        // Copied on write under Gate; reports read it without a lock (they run on the download's thread).
        private Action<long, long?>[] _listeners = [];

        public void Listen(Action<long, long?> listener) => Volatile.Write(ref _listeners, [.. _listeners, listener]);

        public void Unlisten(Action<long, long?> listener)
        {
            var index = Array.IndexOf(_listeners, listener);
            if (index >= 0)
                Volatile.Write(ref _listeners, [.. _listeners[..index], .. _listeners[(index + 1)..]]);
        }

        public void Report(long received, long? total)
        {
            foreach (var listener in Volatile.Read(ref _listeners))
                listener(received, total);
        }
    }
}
