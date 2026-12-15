using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Models;

namespace UniStayDesktop.Dialogs;

public partial class PropertyEditDialog : Window
{
    public string PropName => (NameBox.Text ?? "").Trim();
    public string PropCode => string.IsNullOrWhiteSpace(CodeBox.Text) ? "CS" : CodeBox.Text.Trim().ToUpperInvariant();
    public string PropAddress => (AddressBox.Text ?? "").Trim();
    public string BankName => (BankNameBox.Text ?? "").Trim();
    public string BankAccountNumber => (BankAccBox.Text ?? "").Trim();
    public string BankAccountHolder => (BankHolderBox.Text ?? "").Trim().ToUpperInvariant();
    public decimal ElectricUnitPrice => decimal.TryParse(ElecPriceBox.Text, out var v) && v >= 0 ? v : 4000;
    public decimal WaterUnitPrice => decimal.TryParse(WaterPriceBox.Text, out var v) && v >= 0 ? v : 100000;
    public decimal WifiFee => decimal.TryParse(WifiFeeBox.Text, out var v) && v >= 0 ? v : 100000;
    public decimal TrashFee => decimal.TryParse(TrashFeeBox.Text, out var v) && v >= 0 ? v : 30000;

    public PropertyEditDialog(Property? existing = null, Property? templateFrom = null)
    {
        InitializeComponent();

        if (existing != null)
        {
            Title = $"Cập nhật cơ sở · {existing.Name}";
            TitleText.Text = $"Cập nhật cơ sở · {existing.Name}";
            SaveBtn.Content = "Lưu thay đổi";

            NameBox.Text = existing.Name;
            CodeBox.Text = existing.Code;
            AddressBox.Text = existing.Address;
            BankNameBox.Text = existing.BankName;
            BankAccBox.Text = existing.BankAccountNumber;
            BankHolderBox.Text = existing.BankAccountHolder;
            ElecPriceBox.Text = existing.ElectricUnitPrice.ToString("0");
            WaterPriceBox.Text = existing.WaterUnitPrice.ToString("0");
            WifiFeeBox.Text = existing.WifiFee.ToString("0");
            TrashFeeBox.Text = existing.TrashFee.ToString("0");
        }
        else if (templateFrom != null)
        {
            // Kế thừa sẵn thông tin ngân hàng & đơn giá từ cơ sở chính để chủ nhà đỡ gõ lại
            BankNameBox.Text = templateFrom.BankName;
            BankAccBox.Text = templateFrom.BankAccountNumber;
            BankHolderBox.Text = templateFrom.BankAccountHolder;
            ElecPriceBox.Text = templateFrom.ElectricUnitPrice.ToString("0");
            WaterPriceBox.Text = templateFrom.WaterUnitPrice.ToString("0");
            WifiFeeBox.Text = templateFrom.WifiFee.ToString("0");
            TrashFeeBox.Text = templateFrom.TrashFee.ToString("0");
        }

        Opened += (_, _) => NameBox.Focus();
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            ErrorText.Text = "Vui lòng nhập Tên cơ sở.";
            ErrorText.IsVisible = true;
            return;
        }
        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}

