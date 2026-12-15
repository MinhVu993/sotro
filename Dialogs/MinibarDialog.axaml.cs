using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Dialogs;

public partial class MinibarDialog : Window
{
    private readonly int _propertyId;
    private readonly int? _stayId;
    private readonly Dictionary<int, int> _cart = new();
    private List<MinibarItem> _items = new();

    public bool OrderApplied { get; private set; }

    public MinibarDialog(int propertyId, int? stayId = null)
    {
        _propertyId = propertyId;
        _stayId = stayId;
        InitializeComponent();

        using (var db = new AppDbContext())
        {
            DbSeeder.EnsureMinibarDefaults(db, _propertyId);
            if (_stayId.HasValue)
            {
                var stay = db.HourlyStays.Include(s => s.Room).FirstOrDefault(s => s.Id == _stayId.Value);
                if (stay != null)
                {
                    HeaderTitle.Text = $"Gọi đồ uống / dịch vụ · P.{stay.Room?.Name} ({stay.GuestName})";
                    HeaderSub.Text = string.IsNullOrEmpty(stay.ServicesSummary)
                        ? "Chọn số lượng món khách gọi thêm để cộng vào tiền phòng"
                        : $"Đã gọi trước đó: {stay.ServicesSummary} ({stay.ServiceCharge:N0}đ)";
                }
            }
        }

        if (!_stayId.HasValue)
        {
            TabOrderBtn.IsVisible = false;
            ShowStockTab(true);
        }
        else
        {
            ShowStockTab(false);
        }

        ReloadAll();
    }

    private void ShowStockTab(bool stockMode)
    {
        OrderPanel.IsVisible = !stockMode;
        StockPanel.IsVisible = stockMode;
        ConfirmOrderBtn.IsVisible = !stockMode && _stayId.HasValue;
        TabOrderBtn.Classes.Set("active", !stockMode);
        TabStockBtn.Classes.Set("active", stockMode);
    }

    private void SwitchOrderTab_Click(object? sender, RoutedEventArgs e) => ShowStockTab(false);
    private void SwitchStockTab_Click(object? sender, RoutedEventArgs e) => ShowStockTab(true);

    private void ReloadAll()
    {
        using var db = new AppDbContext();
        _items = db.MinibarItems
            .Where(m => m.PropertyId == _propertyId && m.IsActive)
            .OrderBy(m => m.Name)
            .ToList();

        RefreshOrderRows();

        StockGrid.ItemsSource = _items.Select((m, idx) => new
        {
            Index = idx + 1,
            m.Id,
            m.Name,
            m.Unit,
            PriceStr = $"{m.UnitPrice:N0}đ",
            StockStr = m.StockQty >= 900 ? "Không giới hạn" : (m.StockQty <= m.MinStockAlert ? $"{m.StockQty} {m.Unit} (Sắp hết)" : $"{m.StockQty} {m.Unit}")
        }).ToList();
    }

    private void RefreshOrderRows()
    {
        OrderItemsList.ItemsSource = _items.Select(m =>
        {
            int qty = _cart.TryGetValue(m.Id, out var q) ? q : 0;
            bool low = m.StockQty < 900 && m.StockQty <= m.MinStockAlert;
            return new
            {
                m.Id,
                m.Name,
                StockLabel = m.StockQty >= 900 ? $"Dịch vụ ({m.Unit})" : $"Tồn kho: {m.StockQty} {m.Unit}",
                StockColor = low ? new SolidColorBrush(Color.Parse("#DC2626")) : new SolidColorBrush(Color.Parse("#667B70")),
                PriceLabel = $"{m.UnitPrice:N0}đ / {m.Unit}",
                OrderQty = qty,
                LineTotalLabel = qty > 0 ? $"+{(qty * m.UnitPrice):N0}đ" : "—"
            };
        }).ToList();

        decimal sum = 0;
        var summaryParts = new List<string>();
        foreach (var kv in _cart.Where(x => x.Value > 0))
        {
            var item = _items.FirstOrDefault(i => i.Id == kv.Key);
            if (item == null) continue;
            sum += item.UnitPrice * kv.Value;
            summaryParts.Add($"{kv.Value} {item.Name}");
        }

        OrderTotalText.Text = $"+{sum:N0}đ";
        CurrentServicesText.Text = summaryParts.Count > 0
            ? "Món chọn thêm: " + string.Join(", ", summaryParts)
            : "Chưa chọn món mới";
    }

    private void PlusQty_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        var item = _items.FirstOrDefault(i => i.Id == id);
        if (item == null) return;
        int cur = _cart.TryGetValue(id, out var q) ? q : 0;
        if (item.StockQty < 900 && cur >= item.StockQty)
        {
            StatusText.Text = $"{item.Name} chỉ còn {item.StockQty} {item.Unit} trong kho.";
            return;
        }
        _cart[id] = cur + 1;
        RefreshOrderRows();
    }

    private void MinusQty_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        int cur = _cart.TryGetValue(id, out var q) ? q : 0;
        if (cur > 0) _cart[id] = cur - 1;
        RefreshOrderRows();
    }

    private void ConfirmOrder_Click(object? sender, RoutedEventArgs e)
    {
        if (!_stayId.HasValue) return;
        var activeCart = _cart.Where(kv => kv.Value > 0).ToList();
        if (!activeCart.Any())
        {
            Close(false);
            return;
        }

        using var db = new AppDbContext();
        var stay = db.HourlyStays.Include(s => s.Room).FirstOrDefault(s => s.Id == _stayId.Value);
        if (stay == null) return;

        decimal addedAmount = 0;
        var addedLabels = new List<string>();

        foreach (var kv in activeCart)
        {
            var item = db.MinibarItems.Find(kv.Key);
            if (item == null) continue;
            if (item.StockQty < 900)
                item.StockQty = Math.Max(0, item.StockQty - kv.Value);
            addedAmount += item.UnitPrice * kv.Value;
            addedLabels.Add($"{kv.Value}x {item.Name}");
        }

        stay.ServiceCharge += addedAmount;
        string addedText = string.Join(", ", addedLabels);
        stay.ServicesSummary = string.IsNullOrWhiteSpace(stay.ServicesSummary)
            ? addedText
            : $"{stay.ServicesSummary}, {addedText}";

        db.SaveChanges();
        AuditService.Log("Gọi đồ Minibar", $"P.{stay.Room?.Name}", $"+{addedAmount:N0}đ ({addedText})", _propertyId);
        OrderApplied = true;
        Close(true);
    }

    private void AddStockItem_Click(object? sender, RoutedEventArgs e)
    {
        string name = (NewItemNameBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name)) return;
        string unit = string.IsNullOrWhiteSpace(NewItemUnitBox.Text) ? "Chai" : NewItemUnitBox.Text.Trim();
        decimal price = decimal.TryParse(NewItemPriceBox.Text, out var p) && p >= 0 ? p : 10000;
        int stock = int.TryParse(NewItemStockBox.Text, out var s) && s >= 0 ? s : 24;

        using var db = new AppDbContext();
        db.MinibarItems.Add(new MinibarItem
        {
            PropertyId = _propertyId,
            Name = name,
            Unit = unit,
            UnitPrice = price,
            StockQty = stock,
            MinStockAlert = 5,
            IsActive = true
        });
        db.SaveChanges();
        AuditService.Log("Thêm mặt hàng Minibar", name, $"Giá {price:N0}đ · Tồn đầu {stock} {unit}", _propertyId);
        NewItemNameBox.Text = "";
        StatusText.Text = $"Đã thêm {name} vào danh mục.";
        ReloadAll();
    }

    private void Restock12_Click(object? sender, RoutedEventArgs e) => RestockBy(sender, 12);
    private void Restock24_Click(object? sender, RoutedEventArgs e) => RestockBy(sender, 24);

    private void RestockBy(object? sender, int delta)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var item = db.MinibarItems.Find(id);
        if (item == null) return;
        item.StockQty += delta;
        db.SaveChanges();
        AuditService.Log("Nhập kho Minibar", item.Name, $"+{delta} {item.Unit} (Tồn mới: {item.StockQty})", _propertyId);
        StatusText.Text = $"Đã nhập thêm +{delta} {item.Unit} {item.Name}.";
        ReloadAll();
    }

    private void DeleteItem_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var item = db.MinibarItems.Find(id);
        if (item == null) return;
        item.IsActive = false;
        db.SaveChanges();
        AuditService.Log("Ẩn mặt hàng Minibar", item.Name, "Ngưng bán mặt hàng", _propertyId);
        ReloadAll();
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close(OrderApplied);
}

