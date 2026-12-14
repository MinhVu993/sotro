using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Models;

namespace UniStayDesktop.Dialogs;

public partial class CreateContractDialog : Window
{
    public record RoomOpt(int Id, string Name, decimal Rent, decimal Deposit, string Amenities, string Label);
    public record TenantOpt(int Id, int? RoomId, string FullName, string Label);

    private readonly List<TenantOpt> _tenants;
    private bool _isReady;

    public string SelectedRoomName => (RoomCombo.SelectedItem as RoomOpt)?.Name ?? "101";
    public string SelectedTenantName => (TenantCombo.SelectedItem as TenantOpt)?.FullName ?? "Khách thuê";
    public DateTime StartDate => StartDatePicker.SelectedDate ?? DateTime.Today;
    public int DurationMonths => int.TryParse((DurationCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out var m) ? m : 12;
    public decimal MonthlyRent => decimal.TryParse(RentBox.Text, out var v) && v > 0 ? v : 3500000;
    public decimal Deposit => decimal.TryParse(DepositBox.Text, out var v) && v >= 0 ? v : 3500000;

    public CreateContractDialog(List<Room> rooms, List<Tenant> tenants)
    {
        InitializeComponent();
        StartDatePicker.SelectedDate = DateTime.Today;

        var roomOpts = rooms.OrderBy(r => r.Name)
            .Select(r => new RoomOpt(r.Id, r.Name, r.MonthlyRent, r.Deposit, r.Amenities, $"Phòng {r.Name} ({r.MonthlyRent:N0}đ)"))
            .ToList();
        _tenants = tenants.OrderBy(t => t.FullName)
            .Select(t => new TenantOpt(t.Id, t.RoomId, t.FullName, $"{t.FullName} ({t.Phone})"))
            .ToList();

        RoomCombo.ItemsSource = roomOpts;
        TenantCombo.ItemsSource = _tenants;
        _isReady = true;

        if (roomOpts.Any()) RoomCombo.SelectedIndex = 0;
        if (_tenants.Any() && TenantCombo.SelectedIndex < 0) TenantCombo.SelectedIndex = 0;
    }

    private void RoomCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_isReady || RoomCombo.SelectedItem is not RoomOpt r) return;
        RentBox.Text = r.Rent.ToString("0");
        DepositBox.Text = r.Deposit.ToString("0");
        if (!string.IsNullOrWhiteSpace(r.Amenities))
            AssetsBox.Text = r.Amenities;

        int tIdx = _tenants.FindIndex(t => t.RoomId == r.Id);
        if (tIdx >= 0) TenantCombo.SelectedIndex = tIdx;
    }

    private void Create_Click(object? sender, RoutedEventArgs e) => Close(true);
    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
