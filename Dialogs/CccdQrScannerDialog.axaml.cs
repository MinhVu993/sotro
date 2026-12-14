using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.Web.WebView2.Core;
using ZXing.Common;
using ZXing.Windows.Compatibility;

namespace UniStayDesktop.Dialogs;

public sealed record CccdScanResult(
    string RawText,
    string IdCardNumber,
    string OldIdCardNumber,
    string FullName,
    string DateOfBirthStr,
    string Gender,
    string PermanentAddress,
    string IssueDateStr);

public partial class CccdQrScannerDialog : Window
{
    private CameraHostControl? _cameraHost;
    private bool _isDecodingFrame;
    private bool _completed;

    public CccdScanResult? Result { get; private set; }

    public CccdQrScannerDialog()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            _cameraHost = new CameraHostControl(OnWebMessageReceived, OnCameraStatus);
            CameraContainer.Child = _cameraHost;
            UsbScannerBox.Focus();
        };
        Closed += (_, _) => _cameraHost?.DisposeController();
    }

    private void OnCameraStatus(string msg)
    {
        Dispatcher.UIThread.Post(() => StatusText.Text = msg);
    }

    private void OnWebMessageReceived(string message)
    {
        if (_completed || string.IsNullOrEmpty(message)) return;

        if (message.StartsWith("QR:", StringComparison.Ordinal))
        {
            string raw = message[3..].Trim();
            if (!string.IsNullOrEmpty(raw))
            {
                Dispatcher.UIThread.Post(() => CompleteWithRawText(raw));
            }
            return;
        }

        if (message.StartsWith("STATUS:", StringComparison.Ordinal))
        {
            Dispatcher.UIThread.Post(() => StatusText.Text = message[7..]);
            return;
        }

        if (message.StartsWith("FRAME:", StringComparison.Ordinal))
        {
            if (_isDecodingFrame) return;
            _isDecodingFrame = true;
            string b64 = message[6..];
            _ = Task.Run(() =>
            {
                try
                {
                    var bytes = Convert.FromBase64String(b64);
                    using var ms = new MemoryStream(bytes);
                    using var bmp = new Bitmap(ms);
                    var reader = new BarcodeReader
                    {
                        AutoRotate = true,
                        Options = new DecodingOptions { TryHarder = true }
                    };
                    var res = reader.Decode(bmp);
                    if (res != null && !string.IsNullOrWhiteSpace(res.Text))
                    {
                        Dispatcher.UIThread.Post(() => CompleteWithRawText(res.Text.Trim()));
                    }
                }
                catch
                {
                }
                finally
                {
                    _isDecodingFrame = false;
                }
            });
        }
    }

    private void CompleteWithRawText(string raw)
    {
        if (_completed) return;
        _completed = true;
        Result = ParseCccdQr(raw);
        Close(true);
    }

    public static CccdScanResult ParseCccdQr(string raw)
    {
        // Chuẩn QR CCCD gắn chip VN: SoCCCD|SoCMND|HoTen|NgaySinh(ddMMyyyy)|GioiTinh|DiaChi|NgayCap(ddMMyyyy)
        var parts = raw.Split('|');
        string Get(int idx) => idx < parts.Length ? parts[idx].Trim() : string.Empty;

        if (parts.Length >= 3)
        {
            return new CccdScanResult(
                RawText: raw,
                IdCardNumber: Get(0),
                OldIdCardNumber: Get(1),
                FullName: Get(2),
                DateOfBirthStr: Get(3),
                Gender: Get(4),
                PermanentAddress: Get(5),
                IssueDateStr: Get(6));
        }

        return new CccdScanResult(raw, raw.Trim(), "", "", "", "", "", "");
    }

    private void UsbScannerBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(UsbScannerBox.Text))
        {
            e.Handled = true;
            CompleteWithRawText(UsbScannerBox.Text.Trim());
        }
    }

    private void UsbConfirm_Click(object? sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(UsbScannerBox.Text))
            CompleteWithRawText(UsbScannerBox.Text.Trim());
    }

    private async void PickImage_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn ảnh chứa mã QR trên CCCD",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("Ảnh") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp" } } }
        });
        if (files.Count == 0) return;

        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        try
        {
            using var bmp = new Bitmap(path);
            var reader = new BarcodeReader
            {
                AutoRotate = true,
                Options = new DecodingOptions { TryHarder = true }
            };
            var res = reader.Decode(bmp);
            if (res != null && !string.IsNullOrWhiteSpace(res.Text))
            {
                CompleteWithRawText(res.Text.Trim());
            }
            else
            {
                StatusText.Text = "Không đọc được mã QR từ ảnh này. Hãy thử ảnh rõ nét hơn.";
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Lỗi đọc ảnh: {ex.Message}";
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close(false);

    /// <summary>
    /// Native WebView2 host cho camera quét QR trực tiếp qua HTTPS virtual host.
    /// </summary>
    private sealed class CameraHostControl : NativeControlHost
    {
        private readonly Action<string> _onMessage;
        private readonly Action<string> _onStatus;
        private IntPtr _hwnd;
        private CoreWebView2Controller? _controller;

        public CameraHostControl(Action<string> onMessage, Action<string> onStatus)
        {
            _onMessage = onMessage;
            _onStatus = onStatus;
            SizeChanged += (_, _) => ResizeController();
        }

        protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
        {
            var handle = base.CreateNativeControlCore(parent);
            _hwnd = handle.Handle;
            _ = InitWebViewAsync();
            return handle;
        }

        private async Task InitWebViewAsync()
        {
            try
            {
                var userData = Path.Combine(Path.GetTempPath(), "UniStayDesktop_WebView2");
                var env = await CoreWebView2Environment.CreateAsync(null, userData);
                _controller = await env.CreateCoreWebView2ControllerAsync(_hwnd);
                ResizeController();

                var wv = _controller.CoreWebView2;
                wv.Settings.IsStatusBarEnabled = false;
                wv.Settings.AreDefaultContextMenusEnabled = false;

                // Tự động cấp quyền Camera cho trang quét QR nội bộ
                wv.PermissionRequested += (_, args) =>
                {
                    if (args.PermissionKind == CoreWebView2PermissionKind.Camera)
                        args.State = CoreWebView2PermissionState.Allow;
                };

                wv.WebMessageReceived += (_, args) =>
                {
                    try { _onMessage(args.TryGetWebMessageAsString()); } catch { }
                };

                var htmlDir = Path.Combine(Path.GetTempPath(), "UniStayDesktop_Scanner");
                Directory.CreateDirectory(htmlDir);
                var htmlPath = Path.Combine(htmlDir, "scanner.html");
                await File.WriteAllTextAsync(htmlPath, ScannerHtml, new UTF8Encoding(false));

                wv.SetVirtualHostNameToFolderMapping(
                    "scanner.unistay.local",
                    htmlDir,
                    CoreWebView2HostResourceAccessKind.Allow);

                wv.Navigate("https://scanner.unistay.local/scanner.html");
            }
            catch (Exception ex)
            {
                _onStatus($"Không thể khởi tạo camera: {ex.Message}");
            }
        }

        private void ResizeController()
        {
            if (_controller == null) return;
            var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
            int w = Math.Max(1, (int)(Bounds.Width * scale));
            int h = Math.Max(1, (int)(Bounds.Height * scale));
            _controller.Bounds = new Rectangle(0, 0, w, h);
        }

        public void DisposeController()
        {
            try
            {
                _controller?.Close();
                _controller = null;
            }
            catch { }
        }

        private const string ScannerHtml = """
<!DOCTYPE html>
<html lang="vi">
<head>
<meta charset="utf-8"/>
<style>
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body { width: 100%; height: 100%; background: #0f172a; overflow: hidden; font-family: 'Segoe UI', sans-serif; }
  #wrap { position: relative; width: 100%; height: 100%; display: flex; align-items: center; justify-content: center; }
  video { width: 100%; height: 100%; object-fit: cover; }
  .frame {
    position: absolute; width: 220px; height: 220px;
    border: 2px solid rgba(34, 197, 94, 0.9);
    border-radius: 14px;
    box-shadow: 0 0 0 9999px rgba(15, 23, 42, 0.45);
    pointer-events: none;
  }
  .scanline {
    position: absolute; left: 8px; right: 8px; height: 2px;
    background: #22c55e;
    box-shadow: 0 0 8px #22c55e;
    animation: sweep 2s ease-in-out infinite;
  }
  @keyframes sweep { 0% { top: 10px; } 50% { top: 206px; } 100% { top: 10px; } }
  #msg {
    position: absolute; bottom: 14px; left: 14px; right: 14px;
    text-align: center; color: #f8fafc; font-size: 12px;
    background: rgba(15, 23, 42, 0.72); padding: 6px 10px; border-radius: 8px;
  }
</style>
</head>
<body>
<div id="wrap">
  <video id="v" autoplay playsinline muted></video>
  <div class="frame"><div class="scanline"></div></div>
  <div id="msg">Đang khởi động camera...</div>
</div>
<canvas id="c" style="display:none;"></canvas>
<script>
(async () => {
  const video = document.getElementById('v');
  const canvas = document.getElementById('c');
  const msg = document.getElementById('msg');
  const post = (s) => window.chrome?.webview?.postMessage(s);

  try {
    const stream = await navigator.mediaDevices.getUserMedia({
      video: { facingMode: 'environment', width: { ideal: 1280 }, height: { ideal: 720 } },
      audio: false
    });
    video.srcObject = stream;
    await video.play();
    msg.textContent = 'Camera đã sẵn sàng · Đưa mã QR CCCD vào khung xanh';
    post('STATUS:Camera đang quét tự động...');

    let detector = null;
    if ('BarcodeDetector' in window) {
      try { detector = new BarcodeDetector({ formats: ['qr_code'] }); } catch {}
    }

    let tick = 0;
    setInterval(async () => {
      if (video.readyState < 2) return;
      tick++;
      if (detector) {
        try {
          const codes = await detector.detect(video);
          if (codes && codes.length > 0 && codes[0].rawValue) {
            post('QR:' + codes[0].rawValue);
            return;
          }
        } catch {}
      }
      // Fallback gửi frame cho ZXing C# mỗi ~450ms
      if (tick % 2 === 0) {
        const w = Math.min(video.videoWidth || 640, 800);
        const h = Math.round(w * (video.videoHeight || 480) / (video.videoWidth || 640));
        canvas.width = w;
        canvas.height = h;
        const ctx = canvas.getContext('2d');
        ctx.drawImage(video, 0, 0, w, h);
        const dataUrl = canvas.toDataURL('image/jpeg', 0.8);
        post('FRAME:' + dataUrl.split(',')[1]);
      }
    }, 220);
  } catch (err) {
    msg.textContent = 'Không tìm thấy camera hoặc chưa cấp quyền. Hãy dùng máy quét USB hoặc nút Chọn từ ảnh.';
    post('STATUS:Không mở được camera (' + (err.message || err.name) + ')');
  }
})();
</script>
</body>
</html>
""";
    }
}

