using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using UniStayDesktop.Models;
using UniStayDesktop.Services;
using ZXing.Windows.Compatibility;

namespace UniStayDesktop.Dialogs;

public partial class HourlyCheckInDialog : Window
{
    public int SelectedRoomId { get; private set; }
    public string StayType { get; private set; } = "Theo giờ";
    public string GuestName { get; private set; } = "Khách lẻ";
    public string IdCardNumber { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public DateTime CheckInTime { get; private set; } = DateTime.Now;
    public string Note { get; private set; } = string.Empty;

    public HourlyCheckInDialog(List<Room> vacantRooms, int? preselectRoomId = null, string? preselectStayType = null)
    {
        InitializeComponent();
        RoomCombo.ItemsSource = vacantRooms;
        if (preselectRoomId.HasValue)
        {
            var match = vacantRooms.FirstOrDefault(r => r.Id == preselectRoomId.Value);
            RoomCombo.SelectedItem = match ?? vacantRooms.FirstOrDefault();
        }
        else if (vacantRooms.Any())
        {
            RoomCombo.SelectedIndex = 0;
        }

        if (!string.IsNullOrWhiteSpace(preselectStayType))
        {
            StayTypeCombo.SelectedIndex = preselectStayType switch
            {
                "Qua đêm" => 1,
                "Theo ngày" => 2,
                _ => 0
            };
        }

        CheckInTime = DateTime.Now;
        CheckInTimeBox.Text = CheckInTime.ToString("HH:mm · dd/MM/yyyy");
    }

    private async void ScanQr_Click(object? sender, RoutedEventArgs e)
    {
        var scanner = new CccdQrScannerDialog();
        if (!await scanner.ShowDialog<bool>(this) || scanner.Result is null)
            return;

        var res = scanner.Result;
        if (!string.IsNullOrWhiteSpace(res.IdCardNumber))
            IdCardBox.Text = res.IdCardNumber;
        if (!string.IsNullOrWhiteSpace(res.FullName))
            GuestNameBox.Text = res.FullName;

        QrStatusText.Text = string.IsNullOrWhiteSpace(res.FullName)
            ? $"Đã quét mã: {res.IdCardNumber}"
            : $"Đã quét CCCD: {res.FullName} ({res.IdCardNumber})";
        QrStatusText.IsVisible = true;
        CheckBlacklistLive();
    }

    private void IdentityInput_Changed(object? sender, TextChangedEventArgs e) => CheckBlacklistLive();

    private void CheckBlacklistLive()
    {
        var hit = AuditService.CheckBlacklist(IdCardBox.Text, PhoneBox.Text);
        if (hit != null)
        {
            BlacklistAlertTitle.Text = $"CẢNH BÁO DANH SÁCH ĐEN ({hit.Severity.ToUpperInvariant()}) — {hit.FullName}";
            BlacklistAlertDetail.Text = $"Lý do: {hit.Reason} (Ghi nhận ngày {hit.CreatedAt:dd/MM/yyyy})";
            BlacklistAlertBanner.IsVisible = true;
        }
        else
        {
            BlacklistAlertBanner.IsVisible = false;
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void Confirm_Click(object? sender, RoutedEventArgs e)
    {
        if (RoomCombo.SelectedItem is not Room room)
        {
            ErrorText.Text = "Vui lòng chọn phòng trống.";
            ErrorText.IsVisible = true;
            return;
        }

        SelectedRoomId = room.Id;
        StayType = (StayTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Theo giờ";
        GuestName = string.IsNullOrWhiteSpace(GuestNameBox.Text) ? "Khách lẻ" : GuestNameBox.Text.Trim();
        IdCardNumber = (IdCardBox.Text ?? string.Empty).Trim();
        Phone = (PhoneBox.Text ?? string.Empty).Trim();
        Note = (NoteBox.Text ?? string.Empty).Trim();

        Close(true);
    }
}

