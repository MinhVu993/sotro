using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Models;

namespace UniStayDesktop.Dialogs;

public partial class PartialPaymentDialog : Window
{
    private readonly decimal _remaining;
    public decimal PaymentAmount => decimal.TryParse(AmountBox.Text, out var v) && v > 0 ? v : 0;
    public string PaymentNote => (NoteBox.Text ?? "").Trim();

    public PartialPaymentDialog(Invoice invoice)
    {
        _remaining = invoice.RemainingAmount;
        InitializeComponent();
        HeaderText.Text = $"Thu tiền · P.{invoice.Room?.Name} ({invoice.TenantName})";
        TotalText.Text = $"{invoice.TotalAmount:N0}đ";
        PaidSoFarText.Text = $"{invoice.PaidAmount:N0}đ";
        RemainingText.Text = $"{_remaining:N0}đ";
        AmountBox.Text = _remaining.ToString("0");
        NoteBox.Text = invoice.Note;
        Opened += (_, _) => AmountBox.Focus();
    }

    private void FillHalf_Click(object? sender, RoutedEventArgs e) => AmountBox.Text = Math.Round(_remaining / 2m).ToString("0");
    private void FillFull_Click(object? sender, RoutedEventArgs e) => AmountBox.Text = _remaining.ToString("0");

    private void Confirm_Click(object? sender, RoutedEventArgs e)
    {
        if (PaymentAmount <= 0)
        {
            AmountBox.Focus();
            return;
        }
        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
