using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;

namespace UniStayDesktop.Views;

public partial class ExpensesView : UserControl
{
    private readonly int _propertyId;
    private string _period = "12/2026";
    private bool _isReady;

    public ExpensesView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        PeriodCombo.SelectedIndex = 0;
        _isReady = true;
        LoadData();
    }

    private void PeriodCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_isReady) return;
        if (PeriodCombo.SelectedItem is ComboBoxItem item && item.Tag is string p)
        {
            _period = p;
            LoadData();
        }
    }

    private void LoadData()
    {
        using var db = new AppDbContext();
        var invQuery = db.Invoices.Where(i => i.PropertyId == _propertyId);
        var expQuery = db.Expenses.Where(e => e.PropertyId == _propertyId);

        if (_period != "ALL")
        {
            invQuery = invQuery.Where(i => i.Period == _period);
            expQuery = expQuery.Where(e => e.Period == _period);
        }

        decimal totalIncome = invQuery.ToList().Sum(i => i.PaidAmount);
        var expenses = expQuery.OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToList();
        decimal totalExpense = expenses.Sum(e => e.Amount);
        decimal netProfit = totalIncome - totalExpense;

        KpiIncome.Text = $"{totalIncome:N0}đ";
        KpiExpense.Text = $"{totalExpense:N0}đ";
        KpiProfit.Text = $"{netProfit:N0}đ";

        ExpensesGrid.ItemsSource = expenses.Select((e, idx) => new
        {
            Index = idx + 1,
            e.Id,
            DateStr = e.Date.ToString("dd/MM/yyyy"),
            e.Period,
            e.Category,
            e.Title,
            AmountStr = $"{e.Amount:N0}đ",
            Note = string.IsNullOrEmpty(e.Note) ? "—" : e.Note
        }).ToList();
    }

    private void AddExpense_Click(object? sender, RoutedEventArgs e)
    {
        var title = (TitleBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(title) || !decimal.TryParse(AmountBox.Text, out var amount) || amount <= 0)
        {
            TitleBox.Focus();
            return;
        }

        string cat = (CatCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Khác";
        string targetPeriod = _period == "ALL" ? "12/2026" : _period;

        using var db = new AppDbContext();
        db.Expenses.Add(new Expense
        {
            PropertyId = _propertyId,
            Period = targetPeriod,
            Date = DateTime.Today,
            Category = cat,
            Title = title,
            Amount = amount,
            Note = (NoteBox.Text ?? "").Trim()
        });
        db.SaveChanges();

        TitleBox.Text = "";
        AmountBox.Text = "";
        NoteBox.Text = "";
        LoadData();
    }

    private async void DeleteExpense_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        var confirm = new ConfirmDialog("Xoá khoản chi", "Bạn có chắc chắn muốn xoá khoản chi này khỏi sổ Thu – Chi?");
        if (!await confirm.ShowDialog<bool>(owner)) return;

        using var db = new AppDbContext();
        var item = db.Expenses.Find(id);
        if (item != null)
        {
            db.Expenses.Remove(item);
            db.SaveChanges();
            LoadData();
        }
    }
}
