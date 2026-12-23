#if ANDROID || IOS || MACCATALYST || WINDOWS
using Microsoft.Maui.Platform;
using SkiaSharp;
#if ANDROID
using SkiaSharp.Views.Android;
using PlatformView = Android.Views.View;
#elif IOS || MACCATALYST
using SkiaSharp.Views.iOS;
using PlatformView = UIKit.UIView;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;
#endif

namespace MauiSkiaUi;

public partial class SkUiMauiContentView
{
    private SkUiViewHandler? _attachedRoot;
    private PlatformView? _nativeView;

    partial void AttachOverlayIfPossible()
    {
        if (_content is null) return;
        var root = SkUiViewHandler.FindRoot(this);
        if (ReferenceEquals(root, _attachedRoot)) return;
        // Re-hosted (e.g. content moved out of a root before that root disconnected): leave the old root first.
        DetachOverlay();
        if (root is null) return;
        _attachedRoot = root;
        _nativeView = _content.ToPlatform(root.MauiContext!);
        // Measured before it had a handler (zero): now the platform view gives its size (a SearchBar's native height).
        InvalidateMeasureOverride();
        root.AttachOverlay(_nativeView, this);
        SyncOverlayBounds();
        if (IsNativeHidden)
            SetNativeHidden(true);
    }

    partial void DetachOverlay()
    {
        if (_attachedRoot is null) return;
        if (_nativeView is not null) _attachedRoot.DetachOverlay(_nativeView);
        _content?.Handler?.DisconnectHandler();
        _nativeView = null;
        _attachedRoot = null;
    }

    partial void SyncOverlayBounds()
    {
        if (_attachedRoot is null || _nativeView is null) return;
        _attachedRoot.UpdateOverlayBounds(_nativeView, ComputeRootRelativeFrame(), ComputeRootRelativeClip());
    }

    partial void ReadNativePlacement(ref SkUiOverlayPlacement? placement)
    {
        if (_attachedRoot is not null && _nativeView is not null)
            placement = _attachedRoot.GetOverlayPlacement(_nativeView);
    }

    partial void SetNativeHidden(bool hidden)
    {
        if (_attachedRoot is not null && _nativeView is not null)
            _attachedRoot.SetOverlayHidden(_nativeView, hidden);
    }

#if WINDOWS
    /// <summary>
    /// The overlay container places the native view by setting its Width and Height, and MAUI measures a native view within them: the
    /// size of its first arrange (0 before it had a handler, or its minimum) would stay its measured size for good. So it is measured
    /// with the sizes the hosted view asks for and gets the placed ones back. Without a request the value is cleared, not NaN: a size
    /// from the control's style counts then (a ProgressRing's 32), which NaN would override.
    /// </summary>
    partial void MeasureNative(double widthConstraint, double heightConstraint, ref Size? measured)
    {
        if (_nativeView is not { } native || _content is not { } content)
            return;
        var (placedWidth, placedHeight) = (native.Width, native.Height);
        SetRequested(native, PlatformView.WidthProperty, ((IView)content).Width);
        SetRequested(native, PlatformView.HeightProperty, ((IView)content).Height);
        try
        {
            measured = content.Measure(widthConstraint, heightConstraint);
        }
        finally
        {
            native.Width = placedWidth;
            native.Height = placedHeight;
        }
    }

    private static void SetRequested(PlatformView view, Microsoft.UI.Xaml.DependencyProperty property, double value)
    {
        if (double.IsNaN(value))
            view.ClearValue(property);
        else
            view.SetValue(property, value);
    }
#endif

#if ANDROID
    partial void HideNativeKeyboard()
    {
        // Looked up for each call and not kept, so its peer is a live one: SkUiAndroidServices is for services kept across calls.
        if (_nativeView is { WindowToken: { } token } view
            && view.Context?.GetSystemService(Android.Content.Context.InputMethodService) is Android.Views.InputMethods.InputMethodManager manager)
            manager.HideSoftInputFromWindow(token, Android.Views.InputMethods.HideSoftInputFlags.None);
    }
#endif

    partial void StartCapture(Action<SKImage?> done, ref bool started)
    {
        if (_nativeView is not { } view)
            return;
#if ANDROID
        if (view.Width <= 0 || view.Height <= 0)
            return;
        // Software draw of the view hierarchy: works for text inputs and WebView, and is unaffected by what covers the
        // view on screen (a window pixel copy would also capture neighbours of a partly clipped overlay).
        using var bitmap = Android.Graphics.Bitmap.CreateBitmap(view.Width, view.Height, Android.Graphics.Bitmap.Config.Argb8888!)!;
        using (var canvas = new Android.Graphics.Canvas(bitmap))
            view.Draw(canvas);
        started = true;
        done(bitmap.ToSKImage());
#elif IOS || MACCATALYST
        var size = view.Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
            return;
        using var renderer = new UIKit.UIGraphicsImageRenderer(size);
        using var image = renderer.CreateImage(_ => view.DrawViewHierarchy(view.Bounds, afterScreenUpdates: false));
        started = true;
        done(image.ToSKImage());
#elif WINDOWS
        if (view.ActualWidth <= 0 || view.ActualHeight <= 0)
            return;
        started = true;
        CaptureWindows(view, done);
#endif
    }

#if WINDOWS
    private static async void CaptureWindows(PlatformView view, Action<SKImage?> done)
    {
        SKImage? image = null;
        try
        {
            // RenderTargetBitmap cannot capture WebView2 content (it comes back blank); ask WebView2 itself.
            if (view is Microsoft.UI.Xaml.Controls.WebView2 { CoreWebView2: { } core })
            {
                using var stream = new global::Windows.Storage.Streams.InMemoryRandomAccessStream();
                await core.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, stream);
                using var reader = new global::Windows.Storage.Streams.DataReader(stream.GetInputStreamAt(0));
                var bytes = new byte[stream.Size];
                await reader.LoadAsync((uint)bytes.Length);
                reader.ReadBytes(bytes);
                image = SKImage.FromEncodedData(bytes);
            }
            else
            {
                var target = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
                await target.RenderAsync(view);
                var pixels = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(await target.GetPixelsAsync());
                image = SKImage.FromPixelCopy(new SKImageInfo(target.PixelWidth, target.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul), pixels);
            }
        }
        catch (Exception)
        {
            image = null; // capture unavailable: stay live
        }
        done(image);
    }
#endif
}
#endif
