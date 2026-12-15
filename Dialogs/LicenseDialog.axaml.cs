using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using UniStayDesktop.Services;

namespace UniStayDesktop.Dialogs;

public partial class LicenseDialog : Window
{
    public bool IsLicenseActivated { get; private set; }

    public LicenseDialog()
    {
        InitializeComponent();
        RefreshUi();
    }

    private void RefreshUi()
    {
        var st = LicenseService.GetCurrentStatus();
        var saved = LicenseService.LoadState();

        HardwareIdBox.Text = st.HardwareId;
        CustomerNameBox.Text = saved.CustomerName;
        if (!string.IsNullOrEmpty(saved.LicenseKey))
            LicenseKeyBox.Text = saved.LicenseKey;

        CurrentPlanText.Text = $"Gói hiện tại: {st.PlanName}";
        CurrentExpiryText.Text = st.ExpiryLabel;
        StatusBadgeText.Text = st.IsTrial ? (st.IsValid ? "Đang dùng thử" : "Hết hạn dùng thử") : "Đã kích hoạt";
    }

    private async void CopyHwId_Click(object? sender, RoutedEventArgs e)
    {
        if (Clipboard != null && !string.IsNullOrEmpty(HardwareIdBox.Text))
        {
            await Clipboard.SetTextAsync(HardwareIdBox.Text);
            FeedbackText.Text = $"Đã sao chép Mã máy: {HardwareIdBox.Text}";
            FeedbackText.Foreground = new SolidColorBrush(Color.Parse("#145338"));
            FeedbackText.IsVisible = true;
        }
    }

    private void Activate_Click(object? sender, RoutedEventArgs e)
    {
        bool ok = LicenseService.ActivateLicense(LicenseKeyBox.Text ?? "", CustomerNameBox.Text ?? "", out string msg);
        FeedbackText.Text = msg;
        FeedbackText.Foreground = ok
            ? new SolidColorBrush(Color.Parse("#145338"))
            : new SolidColorBrush(Color.Parse("#DC2626"));
        FeedbackText.IsVisible = true;

        if (ok)
        {
            IsLicenseActivated = true;
            RefreshUi();
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close(IsLicenseActivated);
}
