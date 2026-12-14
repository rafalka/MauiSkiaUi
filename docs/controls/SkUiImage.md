# SkUiImage

Asynchronously loaded, Skia-drawn image with MAUI's sources and aspect modes, a shared memory and disk cache, and FFImageLoading-style transformations.

**MAUI counterpart:** [`Image`](https://learn.microsoft.com/dotnet/maui/user-interface/controls/image)

## How it works

Changing `Source` (or a property of the source object) starts a load through the image loader that both layers share:

1. **Memory cache.** If the same source with the same decode size and transformations was decoded before, the view shows it **synchronously**: no empty frame and no decode. Views of one source share one decoded image.
2. **Shared load.** On a miss, the load starts on the dispatcher's next turn (at once when set from a load event handler, or for a placeholder), so settings changed together (XAML and initializers set `Source`, `DownsampleWidth` and `Transformations` one at a time) start one load, not one per change. A source replaced before then starts nothing: it raised `LoadingStarted` when set, and its `LoadingFinished` reports `Cancelled`, so the two stay paired; font glyphs, which draw synchronously, start at once. Views that ask for the same image at the same time share one download and one decode. The work is cancelled only when every one of them has let go (source changed or cleared); a view letting go throws no exception.
3. **Source.** The bytes come from the disk cache (downloads), the network, the app package, a file or a stream. Font glyphs are drawn through the text engine.
4. **Decode** happens off the UI thread, a few images at a time. EXIF orientation is applied. Large images are decoded at reduced size (`SkUiImageDecoder.MaxDecodeDimension`, `DownsampleWidth` / `DownsampleHeight`, `DownsampleToViewSize`). Animated GIF / WebP decode to all their frames.
5. **Transformations** run off the UI thread. The result goes into the memory cache.

Completion is applied on the dispatcher that started the load; a load started without one (headless tests, a tree built off the UI thread) completes on the thread pool, serialized with the image's other members (a new source, a placeholder, painting). Errors set `LoadError` and show the `ErrorPlaceholder` (else nothing). While loading, the previous image is cleared and the `LoadingPlaceholder` shows. Drawing goes through `SkUiLook.Current.DrawImage`, the same path as `SkUiCoreImage`. `Aspect.Center` draws the image unscaled (one intrinsic DIP per DIP) in the middle, clipped to the bounds, also when the decoder reduced it.

**Intrinsic size** (`ImageSize`, used by measure) is in DIPs: source pixels divided by the source's density. A `MauiImage` lays out at its base size, as in MAUI. Other bitmaps use one pixel per DIP, and a font glyph uses its font size. Downsampling, the decode limit and EXIF do not change it (a quarter-turn EXIF orientation swaps width and height). Transformations that change the pixel size do: a circle crop of a 40 × 20 image is 20 × 20.

## Shared conventions

All SkiaUi controls inherit [`SkUiView`](SkUiView.md) behavior:

- **Coordinates** use DIPs. Paint and touch share the same local space as measure/arrange.
- **BindableProperty + fluent `Set*` setters:** a `Set*` setter is the property setter in fluent form (`label.SetText("a").SetFontSize(20)`): getters read the bindable store, as in MAUI, so bindings, triggers and `x:Reference` see every change (FR-10). Invalid values: `Set*` throws; XAML, bindings, styles and the property setter ignore them with a logged warning, as MAUI does.
- **`StartUpdating` / `EndUpdating`** batch layout and paint invalidation.
- **Gestures** use SkiaUi's gesture arena (`Tapped` / `TappedCommand`, `DoubleTapped`, `LongPressed`, `Swiped`, `PanUpdated`, `PinchUpdated`, custom recognizers in `Gestures`). MAUI's `GestureRecognizers` run on the arena too: tap (any `NumberOfTapsRequired`, primary or secondary button), swipe, pan, pinch and pointer recognizers; drag and drop is not run and is reported once as a `Trace` line. See [EventMechanism.md](../design/EventMechanism.md#maui-gesture-recognizers).
- **Hosted vs standalone:** when nested under another SkiaUi parent, the node has no platform handler and paints into the root surface. See [LayoutSystem.md](../design/LayoutSystem.md).

## How to use

MAUI markup works with only the prefix changed:

```xml
<sk:SkUiImage Source="dotnet_bot.png" Aspect="AspectFit" />                <!-- MauiImage -->
<sk:SkUiImage Source="https://aka.ms/campus.jpg" />                       <!-- download, disk-cached -->
<sk:SkUiImage Source="spinner.gif" IsAnimationPlaying="True" />
<sk:SkUiImage>
  <sk:SkUiImage.Source>
    <FontImageSource FontFamily="MaterialSymbols" Glyph="&#xe88a;" Size="24" Color="Black" />
  </sk:SkUiImage.Source>
</sk:SkUiImage>
```

Avatars in a list: a small decode, circle-cropped, shared by every row that shows the same URL:

```xml
<sk:SkUiImage Source="{Binding AvatarUrl}" WidthRequest="48" HeightRequest="48"
              DownsampleWidth="48">
  <sk:SkUiImage.Transformations>
    <sk:SkUiCircleTransformation BorderWidth="2" BorderColor="White" />
  </sk:SkUiImage.Transformations>
</sk:SkUiImage>
```

```csharp
await image.LoadingTask; // wait for success or error publication
```

## Sources

| Source | Resolves to |
| --- | --- |
| `FileImageSource`, relative (`"dotnet_bot.png"`) | The **`MauiImage`** Resizetizer made for the display density: an Android drawable (density bucket), iOS / Mac Catalyst `name@3x.png` / `@2x` / `name.png`, Windows `name.scale-NNN.png`. An SVG item is referenced by its generated `.png` name, as in MAUI. If there is no MauiImage of that name, a **`MauiAsset`** in Resources/Raw; an `.svg` asset is drawn at runtime. |
| `FileImageSource`, absolute path | The file. |
| `UriImageSource` (HTTP(S)) | A download. With `CachingEnabled` (default) the bytes go into the disk cache for `CacheValidity` (default 1 day). Plain `http://` needs the platform's cleartext permission (Android `usesCleartextTraffic` / network security config, iOS App Transport Security). |
| `SkUiVectorImageSource` | An SVG icon: `Source` (a string, as `Image.Source`), `Color` (the starting value of `currentColor`; `null`: black), `Size` (the longest edge in DIPs; 0: the file's). A changed property draws it again. A `MauiImage` of that name wins, and then `Color` and `Size` do nothing. Core: `SkUiImageSource.FromVector` / `FromVectorText`. |
| `StreamImageSource` (`ImageSource.FromStream`, `FromResource`) | The stream's bytes. Not cached: the factory may return different content each time. |
| `FontImageSource` | The glyph, drawn through the text engine: fonts from `ConfigureFonts` / `SkUiFonts`, ligatures (icon names), per-character fallback. The image is the text's advance wide and its line high, rasterized at the display density, in `Color` (white when unset, as MAUI). Synchronous. |

## Placeholders and load events

```xml
<sk:SkUiImage Source="{Binding PhotoUrl}" LoadingPlaceholder="photo_loading.png" ErrorPlaceholder="photo_broken.png" />
```

- **`LoadingPlaceholder`** shows while `Source` loads; **`ErrorPlaceholder`** after it failed. Both take any source
  kind and load through the same cache, so a `MauiImage` or a `FontImageSource` glyph shows at once. A source that
  is already in the memory cache shows without its loading placeholder appearing.
- While a placeholder shows, the view measures as the placeholder (an image without a size request does not
  collapse); `ImageSize` stays the image's own size (zero until it loads), and `IsShowingPlaceholder` is true.
- **`TransformPlaceholders`** (default `true`): placeholders get the same `Transformations` and downsampling, so a
  circle avatar's placeholder is a circle too.
- Animated placeholders (a spinner GIF) always play, whatever `IsAnimationPlaying` says.

**`LoadingStarted`** and **`LoadingFinished`** report every load of `Source`, also memory-cache hits (both raised
at once):

```csharp
image.LoadingFinished += (_, e) =>
{
    if (e.IsSuccess) Log($"{e.Source} from {e.Origin} in {e.Elapsed.TotalMilliseconds} ms");
    else if (e.Status == SkUiImageLoadStatus.Failed) Log($"{e.Source} failed: {e.Error}");
};
```

| `SkUiImageLoadFinishedEventArgs` | Meaning |
| --- | --- |
| `Status` / `IsSuccess` | `Succeeded`, `Failed`, or `Cancelled` (the source changed or was cleared before the load finished) |
| `Origin` | Where a successful image came from: `MemoryCache`, `DiskCache`, `Network`, `MauiImage`, `PackageAsset`, `File`, `Stream`, `Font`. A view that joined another view's load of the same image reports that load's origin |
| `Error` | Why it failed |
| `ImageSize`, `Elapsed`, `Source` | The image's intrinsic size, the load time, and the `SkUiImageSource` that was loaded (SkUi* views convert MAUI's `ImageSource`; read `image.Source` for the MAUI object) |

- **Pairing:** every `LoadingStarted` gets exactly one `LoadingFinished`.
- **Timing:** both are raised on the UI thread. `LoadingFinished` comes after `IsLoading`, `LoadError` and
  `ImageSize` are updated.
- **Scope:** placeholder loads raise no events.

### Fade-in

`FadeAnimationEnabled` (FFImageLoading's; default `false`, as MAUI's `Image` does not fade) fades a loaded image in
over the placeholder it replaces:

```xml
<sk:SkUiImage Source="{Binding PhotoUrl}" LoadingPlaceholder="photo_loading.png" FadeAnimationEnabled="True" />
```

- The fade takes the look's `ImageFadeIn` transition (200 ms, cubic out); `FadeAnimationDuration` (milliseconds)
  replaces its length. Under reduced motion nothing fades.
- It runs on the render thread: nothing is recorded per frame, so a list of rows can fade while it scrolls. The
  placeholder stays under the image until the fade ends (`IsShowingPlaceholder` is already `false`).
- What shows at once: images from the memory cache (unless `FadeAnimationForCachedImages`), images loaded before the
  view was first drawn (a page that is not shown yet), and an image that replaces a shown one (another source set in
  its place, a larger decode with `DownsampleToViewSize`).
- A fade ends early, showing the image, when the page closes, the view leaves the tree, or a new source or `null` is
  set.

### Download progress

**`LoadingProgress`** (read-only, bindable) and **`DownloadProgress`** (FFImageLoading's) follow a URI download:

```xml
<Grid>
    <sk:SkUiImage x:Name="photo" Source="{Binding PhotoUrl}" />
    <sk:SkUiProgressBar Progress="{Binding LoadingProgress, Source={x:Reference photo}}"
                        IsVisible="{Binding IsLoading, Source={x:Reference photo}}" VerticalOptions="End" />
</Grid>
```

- `LoadingProgress` is the fraction received (0–1) while downloading, **-1** while downloading from a server that sent
  no `Content-Length`, 1 once the image shows, and 0 otherwise (no source, a failed load). Sources other than URIs,
  disk-cache reads and memory-cache hits go from 0 to 1 without reports in between.
- `DownloadProgress` (`SkUiImageDownloadProgressEventArgs`: `Source`, `BytesReceived`, `TotalBytes` (`null` when
  unknown), `Progress` (`null` when unknown)) is raised on the UI thread after `LoadingProgress` changed, at most once
  per dispatcher turn: the chunks received meanwhile are one report.
- Views that share one load (the same cache key, decode size and transformations, started while it runs) all hear it; a view whose source changed hears no
  more of the old one.

## Vector icons

An `.svg` draws at runtime through a small reader in `SkiaUi.Maui`, with no extra package: sharp at the size the view has, and in the color the theme asks for. Ship the file as a `MauiAsset`. The default `Resources/Images/*` item would turn it into a PNG at build time, so keep runtime icons in `Resources/Raw`:

```xml
<MauiAsset Include="Resources\Raw\**" LogicalName="%(RecursiveDir)%(Filename)%(Extension)" />
```

```xml
<!-- A MauiAsset: currentColor is black, as SVG says -->
<sk:SkUiImage Source="check.svg" WidthRequest="32" HeightRequest="32" />

<!-- Color is the starting value of currentColor; Size is the longest edge in DIPs (default: the file's size) -->
<sk:SkUiImage>
    <sk:SkUiImage.Source>
        <sk:SkUiVectorImageSource Source="check.svg" Color="{AppThemeBinding Light=Black, Dark=White}" Size="24" />
    </sk:SkUiImage.Source>
</sk:SkUiImage>
```

`SkUiVectorImageSource` is shaped like `FontImageSource`, so it works in every image property of the SkUi\* controls: `SkUiButton.ImageSource`, `SkUiSlider.ThumbImageSource`, `SkUiAvatarView.ImageSource`, placeholders. Changing a property draws the icon again, and a new color or size keeps the old one shown until then. Its `Source` is a string, read as `Image.Source`'s is. MAUI's native `Image` does not know it. Core: `SkUiImageSource.FromVector(source, color, size)` and `FromVectorText(svg, color, size)`.

The reader works from any source that reads bytes (`Source="https://…/check.svg"`, a file, a stream), with the same caches and load events. A response with a `text/*` or JSON content type is refused, as for any image, so a server must not send an SVG as `text/xml` or `text/plain`.

- **Size:** the image measures at the file's size (or `Size`). `SkUiImage` and `SkUiImageButton` then draw it again in exact pixels at the size they show it, larger or smaller, when that differs by more than a pixel. `DownsampleWidth` / `DownsampleHeight` win, and `Aspect.Center` draws at the file's size or `Size`. Button icons and slider thumbs draw at the file's size or `Size`, avatars at their content size, and placeholders at the image's decode bounds when it has any. A transformation that crops a non-square icon (`SkUiCircleTransformation`) gets exact pixels with `Aspect.AspectFill`; with a fitting aspect it has fewer pixels than the view shows.
- **Redraws are loads:** each raises the load events and reads the source again, which is the disk cache for a download by default, and the file for an asset. A stream or an uncached download is read once per size. In a view of another size, the first load is at the file's size and the redraw follows, so an icon loads twice the first time; an `SkUiVectorImageSource` set on a view that already has a size (a new color, a recycled row) goes straight to that size.
- **Colors:** `Color` is the starting value of `currentColor`, and colors written in the file stay. A `color` written in the file (on the root or a group) wins for what is inside it: remove it for `Color` to apply. `SkUiTintTransformation` still recolors a whole file.
- **Same name:** a `MauiImage` of that name, or an Android drawable, wins over the asset. Then it is that image: `Color` and `Size` do nothing.

**What it draws:** `path`, `rect`, `circle`, `ellipse`, `line`, `polyline`, `polygon`, `g`, `a`, `defs`, `clipPath`, `mask`, `style` with `.class` rules, and one-line `text`. Fill and stroke with their inheritance, dashes, opacity, transforms, `viewBox` and `preserveAspectRatio`; colors as hex, `rgb()`, `rgba()`, CSS names and `currentColor`.

**What fails:** gradients, `image`, `use`, `symbol`, `pattern`, `filter`, `foreignObject`, `tspan`, `textPath`, `marker`, `switch`, a nested `svg`, selectors other than a class, blend modes, a `paint-order` that strokes first, `vector-effect`, a `transform-origin` other than zero, other colors (`hsl()`), lengths in `%` or `em` on shapes, clips and masks with content in `objectBoundingBox` units, a mask region smaller than the element in them, text with a list of positions, and text in a `clipPath`. The load fails with a `LoadError` naming what stopped it, instead of drawing an icon with a part missing. Elements it does not know (`title`, `metadata`, `script`, the `animate` elements, a design tool's own) are skipped with their content, unknown properties are ignored, and a `clip-path` or `mask` naming an id the file lacks draws unclipped. An animated file draws its first state.

A file cannot reach outside itself: no element makes a request or reads a file, a DTD is skipped, and its entities are not expanded. Limits: 1 MiB, 20,000 elements, 64 levels of nesting, a size up to 1,000,000 DIPs a side, and a budget of work for the cascade and for drawing, so a small file cannot hold a thread for long. Beyond them it is a `LoadError`, and a load that is no longer wanted stops.

Try it in the samples app ("Icons from SVG files") and the demo's gallery ("SkUiImage: SVG icons at runtime").

**When to use a `MauiImage` instead:** artwork with gradients or embedded images, app icons and splash screens, and native `Image` views. An `.svg` `MauiImage` is a PNG made at build time, which the reader never sees, so anything goes. Costs compared: [Performance.md](../Performance.md#vector-icons).

## Android XML drawables

On Android a file source names a drawable by its resource name, as MAUI's `Image` does, and drawables defined in XML
(`Platforms/Android/Resources/drawable/*.xml`: vectors, shapes, layer lists, insets, with `android:tint`) are drawn by
Android into the image:

```xml
<sk:SkUiImage Source="ic_star" />  <!-- Platforms/Android/Resources/drawable/ic_star.xml -->
```

- The intrinsic size is the drawable's (`android:width` / `android:height` in dp). `?attr/` colors and tints resolve with
  the current activity's theme, as for a native image.
- It is drawn at that size in pixels, or at the decode bounds (`DownsampleWidth` / `DownsampleHeight`,
  `DownsampleToViewSize`), larger ones too: a vector stays sharp in a view larger than its intrinsic size.
- A drawable without an intrinsic size (a `<shape>` without `<size>`) needs both bounds, or loading fails with a
  `LoadError` that says so.
- Animated vectors draw their first frame. Other platforms have no drawables: use a `MauiImage` (an SVG becomes a
  PNG at build time) for images all platforms share.

## Caching

`SkUiImageCache` configures the caches shared by every image, image button and slider thumb on both layers:

| Member | Meaning |
| --- | --- |
| `MemoryCacheMaxBytes` | Budget for decoded images (4 bytes per pixel). Default: an eighth of the memory available to the process, between 32 and 256 MiB. Least recently used images go first. An image still shown stays alive until its views let go. |
| `MemoryCacheBytes`, `MemoryCacheCount`, `ClearMemoryCache()` | Current use; empty the cache. It is also cleared when the OS reports memory pressure (Android `onTrimMemory`, iOS / Mac Catalyst memory warnings). |
| `ClearAsync(caches)` | Empty the memory cache, the disk cache or both (default), e.g. for a "Clear cache" setting or at sign-out. Views keep their images; the next load decodes and downloads again. |
| `PreloadAsync(source or uri, caches, token)` | Load a source before any view shows it (FFImageLoading's `Preload`), e.g. the signed-in user's avatar while online, so a view shows it later offline. `Disk` (default) downloads an HTTP(S) source with caching enabled into the disk cache (kept when a file within its `CacheValidity` is there; the task ends once the file is written; other sources have nothing to keep on disk); `Memory` decodes it at full size into the memory cache (used by views without downsampling or transformations); `All` does both. Same key (`CacheKeyFactory`), `HttpClient` and validity as a view's load; a view with its own `CacheKey` uses that key instead. Errors fault the task and cache nothing. |
| `GetDiskCacheBytesAsync()` | Size of the downloaded files (to show the cache size). |
| `DiskCacheDirectory`, `DiskCacheMaxBytes` (100 MiB), `ClearDiskCacheAsync()` | Download cache in `FileSystem.CacheDirectory/SkiaUi.Images`. One file per URI, kept only when it decodes (an error page or a corrupt response is not cached; a cached file that no longer decodes is dropped). The oldest files are removed past the budget. Clearing deletes only the cache's own files (`*.img`), so the folder may be shared. |
| `RemoveAsync(Uri)` / `RemoveAsync(SkUiImageSource)` / `RemoveByKeyAsync(key)` | Forget one source, or everything cached under an app-chosen key (all its decode sizes and transformations, and its download), so the next load fetches it again. Call `ReloadAsync()` on views that should refresh. |
| `CacheKeyFactory` | App-wide cache identity: a source → key delegate, `null` for the default key ([below](#custom-cache-keys)). |
| `HttpClient` | The client that downloads images (set one with your headers, handler or timeout). |

Per view: `CacheType` (`All`, `Memory`, `Disk`, `None`, as FFImageLoading's) and `CacheKey` ([below](#a-key-per-view)). For a URI, `UriImageSource.CachingEnabled = false` also skips the disk.

### Custom cache keys

By default a source is cached by its URI, file path, stream key or glyph settings. When one image is reachable
through URLs that differ in an access token, a signature or an expiry, set an app-wide key factory at startup:

```csharp
// MauiProgram: the same image whatever its token or signature
SkUiImageCache.CacheKeyFactory = SkUiImageCacheKeys.IgnoreQueryParameters("token", "sig", "expires"); // params span or array

// or your own rule; return null to keep the default key
SkUiImageCache.CacheKeyFactory = source => source switch
{
    SkUiUriImageSource { Uri.Host: "cdn.example.com" } uri => SkUiImageCacheKeys.WithoutQueryParameters(uri.Uri),
    SkUiStreamImageSource => null, // e.g. look the user's id up to cache avatars from streams
    _ => null
};
```

- Sources with the same key share the decoded image in memory (per decode size and transformations) and the
  downloaded file on disk. Images are still downloaded from the source's own URL.
- **Make sure the URLs are one image.** A shared key means one file for all of them: whichever URL downloaded it
  first is what the others show, and `CacheValidity` counts from when that file was written, not per URL. Give CDN
  variants that really differ (sizes, formats, crops) their own keys, e.g. keep the query parameters that select them.
- A key for a stream source makes it cacheable, which otherwise it is not.
- The factory sees SkiaUi's source records (`SkUiUriImageSource`, `SkUiFileImageSource`, `SkUiStreamImageSource`,
  `SkUiFontImageSource`), on both layers: MAUI's `ImageSource` is converted first (`SkUiImageSource.FromMaui`, public for
  Core nodes and own controls; strings by MAUI's XAML rule with `SkUiImageSource.FromString`; both convert implicitly).
- It runs for every load on the thread that starts it (usually the UI thread): keep it fast and thread-safe. An
  exception fails the load with a `LoadError`.
- Images cached before the factory changed keep their old keys: set it before images load.
- `RemoveAsync` removes by key, so it forgets every URL that shares it.

### A key per view

`CacheKey` (FFImageLoading's) sets the cache identity of one view's source, when the view knows it better than a rule
for all sources can: a list row showing a user's avatar from a signed URL or a stream, keyed by the user's id.

```xml
<sk:SkUiImage Source="{Binding PhotoUrl}" CacheKey="{Binding PhotoKey}" />
```

```csharp
new SkUiCoreImage().SetCacheKey($"avatar-{user.Id}").SetSourceStream(token => photos.OpenAsync(user.Id, token));
```

- It replaces `CacheKeyFactory` and the source's own key for that view; `null` or empty keeps them. Views with the
  same key share one entry in memory and, for a URI, one download on disk, whatever their sources, with the same
  caveat as above: one key, one image.
- A key equal to one the factory returns names the same entry, so `SkUiImageCache.RemoveByKeyAsync(key)` forgets
  both.
- Placeholders keep their own keys. Changing `CacheKey` reloads the source.

## Transformations

`Transformations` is a list per view, applied in order to the decoded image before it is cached. Adding or removing items reloads. Stock transformations (sizes in the image's DIPs):

| Transformation | Effect |
| --- | --- |
| `SkUiCircleTransformation` | Centered square, clipped to a circle; optional `BorderWidth` / `BorderColor` inside it |
| `SkUiRoundedTransformation` | Per-corner `CornerRadius`; optional `AspectRatio` crop and border |
| `SkUiCropTransformation` | `AspectRatio`, `ZoomFactor`, `OffsetX` / `OffsetY` (-1 … 1) |
| `SkUiFlipTransformation` | `Horizontal` / `Vertical` mirror |
| `SkUiRotateTransformation` | `Degrees` clockwise; the image grows to hold the rotated pixels |
| `SkUiBlurTransformation` | Gaussian `Radius`, edges clamped |
| `SkUiTintTransformation` | `Color` with a `BlendMode` (default `SrcIn`: recolors monochrome icons; for a color that changes, `ImageColor` draws it without decoding again: [below](#a-color-for-the-image)) |
| `SkUiColorMatrixTransformation`, `SkUiGrayscaleTransformation`, `SkUiSepiaTransformation` | 4 × 5 color matrix |

Write your own by implementing `ISkUiImageTransformation` (`Key` + `Transform(SKImage, pixelsPerDip)`), or deriving from `SkUiImageTransformation` for the raster-canvas helper. The `Key` must identify every setting: it is part of the cache key. Settings are read when a load starts, so changing a property of a transformation in use applies on the next load: the stock ones are copied for each load. A custom transformation is used as it is: keep its settings fixed while it is in use, or replace it; if its `Key` changes during a load, that result is shown but not cached. A load that is cancelled stops between frames and transformations.

Transformations change the decoded pixels once. For clipping that follows the layout (rounded corners at the view's size), use `SkUiImageButton`'s `CornerRadii` or a `SkUiBorder` instead.

## A color for the image

`ImageColor` (SkiaUi 1.21, `Color?`, default `null`: drawn as it is) draws the image in one color: every pixel takes the color and keeps its alpha, so a monochrome icon (a PNG, a glyph, an SVG) follows the theme or a state, as the Community Toolkit's `IconTintColorBehavior` does.

```xml
<sk:SkUiImage Source="bell.png" ImageColor="{AppThemeBinding Light=Black, Dark=White}" WidthRequest="24" HeightRequest="24" />
```

- **Drawn, not decoded:** the color is applied when the image is drawn (a layer with an `SrcIn` color filter over what the image draws), so a new color records the image again and never loads or decodes it, and every color shares one cache entry. `SkUiTintTransformation` recolors the decoded pixels instead: one decode and one cache entry per color, and no drawing cost after that. Use `ImageColor` for a color that changes (a theme, a selection, a state), the transformation for a fixed one on many images.
- **Placeholders** take the color while `TransformPlaceholders` is on (the default), as they take the transformations. A fade-in shows the new color at once.
- **Other blends:** `ImageColor` always replaces the color (`SrcIn`); for another `BlendMode` use the transformation. A vector source whose file uses `currentColor` can also take its `Color` (only the parts drawn in `currentColor` change).
- `SkUiImageButton` inherits it (disabled, it dims it with the rest of its content); `SkUiCoreImage` / `SkUiCoreImageButton`: `ImageColor`, `SetImageColor`. Text buttons have their own `ImageColor` ([SkUiButton](SkUiButton.md#image-and-content-layout)). MAUI's `Image` has no counterpart.

## Key properties

`Source`, `Aspect`, `IsAnimationPlaying`, `ImageColor`, `Transformations`, `CacheType`, `CacheKey`, `DownsampleWidth`, `DownsampleHeight`, `DownsampleToViewSize`, `LoadingPlaceholder`, `ErrorPlaceholder`, `TransformPlaceholders`, `FadeAnimationEnabled`, `FadeAnimationDuration`, `FadeAnimationForCachedImages`, `IsLoading`, `LoadingProgress`, `LoadError`, `ImageSize`, `IsShowingPlaceholder`, `LoadingTask`, `ReloadAsync()`. Events: `LoadingStarted`, `LoadingFinished`, `DownloadProgress`. Fluent: `SetSource`, `SetAspect`, `SetIsAnimationPlaying`, `SetTransformations(...)` (`params` array or span), `SetCacheType`, `SetCacheKey`, `SetDownsample(width, height)`, `SetDownsampleToViewSize`, `SetFadeAnimation(enabled, duration)`, `SetFadeAnimationForCachedImages`, `SetPlaceholders(loading, error)`, `SetTransformPlaceholders`.

`DownsampleWidth` / `DownsampleHeight` are DIPs at the display density (FFImageLoading's with `DownsampleUseDipUnits`). The image is decoded no larger than that, aspect kept, never upscaled. Use them for thumbnails of large photos.

`DownsampleToViewSize` (FFImageLoading's) takes the bounds from the view instead, for photos in cells whose size the layout decides:

- A new source starts loading at the view's next arrange (the view is empty until then, so that arrange is the layout's size, not the previous image's) and decodes to fit inside the arranged size, or to cover it for `AspectFill` and `Fill`. `ReloadAsync` and changes of other options reuse the bounds already decided.
- Bounds round up to steps of 16 DIPs, so rows of one size share cache entries. A larger arrange decodes again, showing the smaller image meanwhile (and keeping it, with no `LoadError`, if that decode fails: `LoadingFinished` still reports the failure); a smaller one keeps the image. An image decoded at its full size is not decoded again.
- A dimension the view takes from its image (arranged at 0 while empty: an image with `Start` alignment, the height in a vertical stack) is not bounded, so auto-sized images measure as without it.
- `DownsampleWidth` / `DownsampleHeight` win, and `Aspect="Center"` (drawn unscaled) decodes as without it. Placeholders get the same bounds with `TransformPlaceholders`.
- It saves memory, not time: a cache hit happens at the arrange instead of when the source is set, and a new source takes one more layout pass (`skui-images-viewsized` in the benchmarks).

Animated GIF / WebP play on the view's UI clock while `IsAnimationPlaying` is true, re-recording only this image when its frame changes. Paused, the current frame stays. An animation whose frames would take more than `SkUiImageDecoder.MaxAnimationBytes` (64 MiB) decodes to its first frame and draws still.

## Differences from MAUI Image

| Topic | SkiaUi |
| --- | --- |
| Caching | Memory cache of decoded images shared by all views; download cache with MAUI's `CachingEnabled` / `CacheValidity`; plus `CacheType` per view |
| Transformations, downsampling, placeholders, load events, download progress, fade-in | SkiaUi extensions (from FFImageLoading); MAUI has only `IsLoading` |
| `MauiImage` lookup | The file Resizetizer generated for the display density. On Android, drawables defined in XML (vectors, shapes, layer lists) are drawn by Android, as MAUI's `Image` shows them ([below](#android-xml-drawables)) |
| `FontImageSource.FontAutoScalingEnabled` | As MAUI's: the glyph follows the system text size (default `true`). The size is fixed when the source is set: after a change of the system text size or `SkUiLook.FontScale`, images already shown keep their size (labels re-measure); set the source again to draw the glyph at the new size |
| Screen readers | An image is read only with `SemanticProperties.Description` (or `AutomationProperties.IsInAccessibleTree="True"`); an image button is a button named by its description |
| `IsOpaque` | Accepted for MAUI markup; a hint for platform image views, so drawn images draw the same either way |
| `IsLoading` | As MAUI's, also as the read-only `IsLoadingProperty` for triggers and bindings. A load started without a dispatcher finishes on the thread pool: it raises `IsLoading` there, and the stored value (what triggers read) follows on the view's next change |
| SVG at runtime | SkiaUi draws icons at runtime, which MAUI's `Image` does not: see [Vector icons](#vector-icons). An SVG `MauiImage` keeps working as the PNG generated at build time |
| Size limits | 32 MiB encoded; decoded edge ≤ `MaxDecodeDimension` (2048 px) |
| Disposal | Not needed (images are not `IDisposable`): a collected image releases its reference on the shared cache by itself; set `Source` to `null` (Core: `Clear()`) to release it at once |

## Related

[`SkUiImageButton`](SkUiImageButton.md), [`SkUiSlider`](SkUiSlider.md) (`ThumbImageSource`), Core: [`SkUiCoreImage`](SkUiCore.md) (MAUI sources: [Images from MAUI sources](SkUiCore.md#images-from-maui-sources)). Gallery: `ImageDemoPage` (every source kind, animation, transformations, cache).
