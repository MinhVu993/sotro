using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Web.WebView2.Core;
using Bitmap = Avalonia.Media.Imaging.Bitmap;
using Image = Avalonia.Controls.Image;

namespace UniStayDesktop.Controls;

public class EChartWebView : Grid
{
    private readonly Image _snapshotImage;
    private readonly NativeWebViewHost _host;
    private ScrollViewer? _parentScrollViewer;

    public Uri? Url
    {
        get => _host.Url;
        set => _host.Url = value;
    }

    public EChartWebView()
    {
        ClipToBounds = true;

        _snapshotImage = new Image
        {
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };

        _host = new NativeWebViewHost(bmp =>
        {
            Dispatcher.UIThread.Post(() => _snapshotImage.Source = bmp);
        });

        Children.Add(_snapshotImage);
        Children.Add(_host);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _parentScrollViewer = this.FindAncestorOfType<ScrollViewer>();
        if (_parentScrollViewer != null)
        {
            _parentScrollViewer.ScrollChanged += OnParentScrollChanged;
        }
        LayoutUpdated += OnLayoutUpdated;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_parentScrollViewer != null)
        {
            _parentScrollViewer.ScrollChanged -= OnParentScrollChanged;
            _parentScrollViewer = null;
        }
        LayoutUpdated -= OnLayoutUpdated;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnParentScrollChanged(object? sender, ScrollChangedEventArgs e) => UpdateVisibility();
    private void OnLayoutUpdated(object? sender, EventArgs e) => UpdateVisibility();

    private void UpdateVisibility()
    {
        if (_parentScrollViewer == null || Bounds.Width <= 0 || Bounds.Height <= 0) return;

        var topLeft = this.TranslatePoint(new Avalonia.Point(0, 0), _parentScrollViewer);
        if (topLeft == null) return;

        double x = topLeft.Value.X;
        double y = topLeft.Value.Y;
        double w = Bounds.Width;
        double h = Bounds.Height;
        double svW = _parentScrollViewer.Bounds.Width;
        double svH = _parentScrollViewer.Bounds.Height;

        // Only keep live Win32 WebView2 HWND visible when fully inside ScrollViewer viewport.
        // As soon as any edge clips, hide native HWND cleanly so Avalonia's snapshot image clips smoothly with zero black artifacts.
        bool fullyInside = y >= 1 && (y + h) <= (svH - 1) && x >= -1 && (x + w) <= (svW + 1);
        _host.IsVisible = fullyInside;
        _host.SetNativeVisible(fullyInside);
    }

    private sealed class NativeWebViewHost : NativeControlHost
    {
        private const int SW_HIDE = 0;
        private const int SW_SHOWNA = 8;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private readonly Action<Bitmap> _onSnapshotCaptured;
        private CoreWebView2Controller? _controller;
        private Uri? _pendingUrl;
        private IntPtr _hwnd;
        private bool _isNativeVisible = true;

        public NativeWebViewHost(Action<Bitmap> onSnapshotCaptured)
        {
            _onSnapshotCaptured = onSnapshotCaptured;
        }

        public Uri? Url
        {
            get => _pendingUrl;
            set
            {
                _pendingUrl = value;
                if (_controller?.CoreWebView2 != null && value != null)
                {
                    _controller.CoreWebView2.Navigate(value.AbsoluteUri);
                }
            }
        }

        public void SetNativeVisible(bool visible)
        {
            if (_isNativeVisible == visible) return;
            _isNativeVisible = visible;

            if (_controller != null)
                _controller.IsVisible = visible;
            if (_hwnd != IntPtr.Zero)
                ShowWindow(_hwnd, visible ? SW_SHOWNA : SW_HIDE);
        }

        protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
        {
            var handle = base.CreateNativeControlCore(parent);
            _hwnd = handle.Handle;
            _ = InitControllerAsync(_hwnd);
            return handle;
        }

        private async Task InitControllerAsync(IntPtr hwnd)
        {
            try
            {
                var userData = Path.Combine(Path.GetTempPath(), "UniStayWebView2");
                var env = await CoreWebView2Environment.CreateAsync(null, userData);
                _controller = await env.CreateCoreWebView2ControllerAsync(hwnd);
                _controller.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                _controller.CoreWebView2.Settings.AreDevToolsEnabled = false;
                _controller.CoreWebView2.NavigationCompleted += async (_, _) => await CaptureSnapshotAsync();
                UpdateBounds();
                _controller.IsVisible = _isNativeVisible;
                if (!_isNativeVisible && _hwnd != IntPtr.Zero)
                    ShowWindow(_hwnd, SW_HIDE);

                if (_pendingUrl != null)
                {
                    _controller.CoreWebView2.Navigate(_pendingUrl.AbsoluteUri);
                }
            }
            catch
            {
                // Ignore if Edge WebView2 Runtime is unavailable
            }
        }

        private async Task CaptureSnapshotAsync()
        {
            try
            {
                await Task.Delay(550); // Wait for ECharts initial render animation
                if (_controller?.CoreWebView2 == null) return;

                using var ms = new MemoryStream();
                await _controller.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
                ms.Position = 0;
                var bmp = new Bitmap(ms);
                _onSnapshotCaptured(bmp);
            }
            catch
            {
                // Ignore transient capture errors
            }
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == BoundsProperty)
            {
                UpdateBounds();
            }
        }

        private void UpdateBounds()
        {
            if (_controller == null) return;
            double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
            int w = Math.Max(1, (int)Math.Round(Bounds.Width * scale));
            int h = Math.Max(1, (int)Math.Round(Bounds.Height * scale));
            _controller.Bounds = new Rectangle(0, 0, w, h);
        }

        protected override void DestroyNativeControlCore(IPlatformHandle control)
        {
            _controller?.Close();
            _controller = null;
            _hwnd = IntPtr.Zero;
            base.DestroyNativeControlCore(control);
        }
    }
}
