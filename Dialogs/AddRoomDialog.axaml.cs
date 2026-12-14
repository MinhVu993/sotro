using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Models;

namespace UniStayDesktop.Dialogs;

public partial class AddRoomDialog : Window
{
    public string RoomName { get; private set; } = string.Empty;
    public string Zone { get; private set; } = "Khu A";
    public int Floor { get; private set; } = 1;
    public decimal MonthlyRent { get; private set; } = 3000000;
    public decimal Deposit { get; private set; } = 3000000;
    public double AreaSqm { get; private set; } = 20;
    public int MaxOccupants { get; private set; } = 2;
    public string Amenities { get; private set; } = string.Empty;
    public string Notes { get; private set; } = string.Empty;

    public AddRoomDialog(Room? existing = null, string? defaultZone = null)
    {
        InitializeComponent();
        if (!string.IsNullOrWhiteSpace(defaultZone))
            ZoneBox.Text = defaultZone;

        if (existing != null)
        {
            Title = $"Cập nhật phòng {existing.Name}";
            DialogTitleText.Text = $"Cập nhật thông tin Phòng {existing.Name}";
            SubmitBtn.Content = "✓  Lưu thay đổi";

            RoomNameBox.Text = existing.Name;
            ZoneBox.Text = string.IsNullOrWhiteSpace(existing.Zone) ? "Khu A" : existing.Zone;
            FloorBox.Text = existing.Floor.ToString();
            RentBox.Text = existing.MonthlyRent.ToString("0");
            DepositBox.Text = existing.Deposit.ToString("0");
            AreaBox.Text = existing.AreaSqm.ToString("0.##");
            MaxOccupantsBox.Text = existing.MaxOccupants.ToString();
            AmenitiesBox.Text = existing.Amenities;
            NotesBox.Text = existing.Notes;
        }
    }

    private void Create_Click(object? sender, RoutedEventArgs e)
    {
        var name = (RoomNameBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name)) return;

        RoomName = name;
        Zone = string.IsNullOrWhiteSpace(ZoneBox.Text) ? "Khu A" : ZoneBox.Text.Trim();
        if (int.TryParse(FloorBox.Text, out var f)) Floor = f;
        if (decimal.TryParse(RentBox.Text, out var r)) MonthlyRent = r;
        if (decimal.TryParse(DepositBox.Text, out var d)) Deposit = d;
        if (double.TryParse(AreaBox.Text, out var a)) AreaSqm = a;
        if (int.TryParse(MaxOccupantsBox.Text, out var m)) MaxOccupants = m;
        Amenities = (AmenitiesBox.Text ?? "").Trim();
        Notes = (NotesBox.Text ?? "").Trim();
        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}

