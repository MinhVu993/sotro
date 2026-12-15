using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Views;

public partial class HourlyStaysView : UserControl
{
    private readonly int _propertyId;
    private readonly DispatcherTimer _liveTimer;
    private string _roomFilter = "All";
    private bool _isReady;

    public HourlyStaysView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();

        _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _liveTimer.Tick += (_, _) => LoadBoard();

        AttachedToVisualTree += (_, _) =>
        {
            _isReady = true;
            LoadBoard();
            _liveTimer.Start();
        };
        DetachedFromVisualTree += (_, _) => _liveTimer.Stop();
    }

    private void RoomFilter_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string filter) return;
        _roomFilter = filter;

        foreach (var b in new[] { FilterAllBtn, FilterMotelBtn, FilterActiveBtn, FilterVacantBtn, FilterCleaningBtn })
        {
            bool active = b == btn;
            b.Classes.Set("dark-pill", active);
            b.Classes.Set("ghost", !active);
        }

        LoadBoard();
    }

    private void HistoryFilter_Changed(object? sender, TextChangedEventArgs e)
    {
        if (_isReady) LoadBoard();
    }

    private void HistoryTime_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_isReady) LoadBoard();
    }

    private void RenderRatePills(Property prop)
    {
        RatePillsPanel.Children.Clear();
        var pills = new[]
        {
            $"{prop.FirstHoursCount}h đầu: {prop.FirstHoursPrice:N0}đ",
            $"+1h thêm: {prop.ExtraHourPrice:N0}đ",
            $"Qua đêm: {prop.OvernightPrice:N0}đ",
            $"Theo ngày: {prop.DailyPrice:N0}đ",
            $"Làm tròn >{prop.RoundingMinutes}p"
        };

        foreach (var text in pills)
        {
            RatePillsPanel.Children.Add(new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.Parse("#E4E4E7")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3),
                Margin = new Thickness(0, 0, 6, 4),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.Parse("#3F3F46"))
                }
            });
        }
    }

    private void LoadBoard()
    {
        using var db = new AppDbContext();
        var prop = db.Properties.Find(_propertyId);
        if (prop == null) return;

        RenderRatePills(prop);

        var rooms = db.Rooms.Where(r => r.PropertyId == _propertyId).ToList();
        var activeTenantsByRoom = db.Tenants
            .Where(t => t.PropertyId == _propertyId && !t.IsDeleted && t.RoomId.HasValue)
            .ToList()
            .GroupBy(t => t.RoomId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var activeStays = db.HourlyStays
            .Include(s => s.Room)
            .Where(s => s.PropertyId == _propertyId && s.Status == "Đang ở")
            .ToList();
        var activeByRoom = activeStays.GroupBy(s => s.RoomId).ToDictionary(g => g.Key, g => g.First());

        var allHistory = db.HourlyStays
            .Include(s => s.Room)
            .Where(s => s.PropertyId == _propertyId)
            .OrderByDescending(s => s.CheckInTime)
            .ToList();

        var now = DateTime.Now;
        decimal activeEstimate = activeStays.Sum(s => s.EstimateRoomCharge(prop, now));
        var todayCheckouts = allHistory
            .Where(s => s.Status == "Đã trả phòng" && s.CheckOutTime.HasValue && s.CheckOutTime.Value.Date == DateTime.Today)
            .ToList();
        decimal todayRev = todayCheckouts.Sum(s => s.PaidAmount);

        int cleaningCount = rooms.Count(r => r.Status == RoomStatus.Cleaning && !activeByRoom.ContainsKey(r.Id));
        int vacantCount = rooms.Count(r => r.Status == RoomStatus.Vacant && !activeByRoom.ContainsKey(r.Id));
        int motelUsableCount = activeStays.Count + cleaningCount + vacantCount;

        KpiActive.Text = $"{activeStays.Count} phòng";
        KpiActiveSub.Text = $"Tạm tính {activeEstimate:N0}đ";
        KpiCleaning.Text = $"{cleaningCount} phòng";
        KpiVacant.Text = $"{vacantCount} phòng";
        KpiTodayRevenue.Text = $"{todayRev:N0}đ";
        KpiTodaySub.Text = $"{todayCheckouts.Count} lượt đã trả phòng";

        // Update filter button counts
        FilterAllBtn.Content = $"Tất cả ({rooms.Count})";
        FilterMotelBtn.Content = $"Khả dụng giờ ({motelUsableCount})";
        FilterActiveBtn.Content = $"Đang ở ({activeStays.Count})";
        FilterVacantBtn.Content = $"Phòng trống ({vacantCount})";
        FilterCleaningBtn.Content = $"Đang dọn ({cleaningCount})";

        // Sort rooms smartly: Active hourly -> Cleaning -> Vacant -> Monthly Occupied -> Maintenance
        int GetPriority(Room r)
        {
            if (activeByRoom.ContainsKey(r.Id)) return 0;
            if (r.Status == RoomStatus.Cleaning) return 1;
            if (r.Status == RoomStatus.Vacant) return 2;
            if (r.Status == RoomStatus.Occupied) return 3;
            return 4;
        }

        var filteredRooms = rooms
            .Where(r =>
            {
                bool isActiveHourly = activeByRoom.ContainsKey(r.Id);
                return _roomFilter switch
                {
                    "Motel" => isActiveHourly || r.Status == RoomStatus.Vacant || r.Status == RoomStatus.Cleaning,
                    "Active" => isActiveHourly,
                    "Vacant" => !isActiveHourly && r.Status == RoomStatus.Vacant,
                    "Cleaning" => !isActiveHourly && r.Status == RoomStatus.Cleaning,
                    _ => true
                };
            })
            .OrderBy(GetPriority)
            .ThenBy(r => r.Floor)
            .ThenBy(r => r.Name)
            .ToList();

        RoomsBoardPanel.Children.Clear();
        foreach (var room in filteredRooms)
        {
            activeByRoom.TryGetValue(room.Id, out var stay);
            activeTenantsByRoom.TryGetValue(room.Id, out var monthlyTenant);
            RoomsBoardPanel.Children.Add(BuildRoomCard(room, stay, monthlyTenant, prop, now));
        }

        // Filter history table
        string kw = (HistorySearchBox.Text ?? "").Trim().ToLower();
        int timeIdx = HistoryTimeCombo.SelectedIndex;
        var filteredHistory = allHistory.Where(s =>
        {
            if (timeIdx == 1 && s.Status != "Đang ở") return false;
            if (timeIdx == 2 && s.CheckInTime.Date != DateTime.Today && (!s.CheckOutTime.HasValue || s.CheckOutTime.Value.Date != DateTime.Today)) return false;
            if (timeIdx == 3 && s.CheckInTime.Date < DateTime.Today.AddDays(-7)) return false;

            if (!string.IsNullOrEmpty(kw))
            {
                string rName = s.Room?.Name.ToLower() ?? "";
                if (!s.GuestName.ToLower().Contains(kw) &&
                    !s.IdCardNumber.ToLower().Contains(kw) &&
                    !rName.Contains(kw))
                    return false;
            }
            return true;
        }).ToList();

        HistoryCountText.Text = $"{filteredHistory.Count} lượt";
        EmptyHistoryPanel.IsVisible = filteredHistory.Count == 0;
        HistoryGrid.IsVisible = filteredHistory.Count > 0;

        HistoryGrid.ItemsSource = filteredHistory.Select((s, idx) => new
        {
            Index = idx + 1,
            RoomName = s.Room != null ? $"P.{s.Room.Name}" : $"#{s.RoomId}",
            s.GuestName,
            IdCardNumber = string.IsNullOrEmpty(s.IdCardNumber) ? "—" : s.IdCardNumber,
            PhoneStr = string.IsNullOrEmpty(s.Phone) ? "—" : s.Phone,
            s.StayType,
            CheckInStr = s.CheckInTime.ToString("HH:mm · dd/MM/yy"),
            CheckOutStr = s.CheckOutTime.HasValue ? s.CheckOutTime.Value.ToString("HH:mm · dd/MM/yy") : "Đang ở",
            RoomChargeStr = $"{(s.Status == "Đang ở" ? s.EstimateRoomCharge(prop, now) : s.RoomCharge):N0}đ",
            s.Status
        }).ToList();
    }

    private Control BuildRoomCard(Room room, HourlyStay? stay, Tenant? monthlyTenant, Property prop, DateTime now)
    {
        bool isInactiveLongTerm = stay == null && (room.Status == RoomStatus.Occupied || room.Status == RoomStatus.Maintenance);

        static IBrush MakeGrad(string fromHex, string toHex) => new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(Color.Parse(fromHex), 0),
                new GradientStop(Color.Parse(toHex), 1)
            }
        };

        IBrush cardBg = MakeGrad("#EDFBF3", "#D0F1DF");
        string badgeBg = "#FFFFFF";
        string badgeFg = "#145338";
        string badgeText = "● Trống";

        if (stay != null)
        {
            cardBg = MakeGrad("#FFF0E3", "#FFD3B0");
            badgeBg = "#FFFFFF";
            badgeFg = "#C2410C";
            badgeText = $"● {stay.StayType}";
        }
        else if (room.Status == RoomStatus.Cleaning)
        {
            cardBg = MakeGrad("#FEFCE8", "#FDE68A");
            badgeBg = "#FFFFFF";
            badgeFg = "#A16207";
            badgeText = "● Đang dọn";
        }
        else if (room.Status == RoomStatus.Occupied)
        {
            cardBg = MakeGrad("#F4F7F5", "#E2EAE5");
            badgeBg = "#FFFFFF";
            badgeFg = "#475E52";
            badgeText = "Thuê tháng";
        }
        else if (room.Status == RoomStatus.Maintenance)
        {
            cardBg = MakeGrad("#FFF0F3", "#FFD5DE");
            badgeBg = "#FFFFFF";
            badgeFg = "#BE123C";
            badgeText = "Bảo trì";
        }

        var card = new Border
        {
            Height = 160,
            Margin = new Thickness(0, 0, 12, 12),
            Padding = new Thickness(14, 12),
            CornerRadius = new CornerRadius(12),
            Background = cardBg,
            BorderThickness = new Thickness(0),
            BoxShadow = BoxShadows.Parse("0 2 8 0 #1411221A"),
            Opacity = isInactiveLongTerm ? 0.9 : 1.0
        };

        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto")
        };

        // 1. TOP ROW: Room Title + Badge
        var topRow = new DockPanel();
        var badge = new Border
        {
            Background = new SolidColorBrush(Color.Parse(badgeBg)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = badgeText,
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse(badgeFg))
            }
        };
        DockPanel.SetDock(badge, Dock.Right);
        topRow.Children.Add(badge);
        topRow.Children.Add(new TextBlock
        {
            Text = $"Phòng {room.Name}",
            FontSize = 15,
            FontWeight = FontWeight.Bold,
            Foreground = new SolidColorBrush(Color.Parse("#18181B")),
            VerticalAlignment = VerticalAlignment.Center
        });
        Grid.SetRow(topRow, 0);
        layout.Children.Add(topRow);

        // 2. MIDDLE & 3. BOTTOM ZONES
        if (stay != null)
        {
            var elapsed = now - stay.CheckInTime;
            if (elapsed.TotalMinutes < 0) elapsed = TimeSpan.Zero;
            decimal est = stay.EstimateRoomCharge(prop, now) + stay.ServiceCharge;

            var mid = new StackPanel { Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(stay.IdCardNumber)
                    ? stay.GuestName
                    : $"{stay.GuestName} · {stay.IdCardNumber}",
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.Parse("#18181B")),
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            if (stay.ServiceCharge > 0)
            {
                mid.Children.Add(new TextBlock
                {
                    Text = $"Đồ uống/DV: +{stay.ServiceCharge:N0}đ ({stay.ServicesSummary})",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.Parse("#145338")),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }

            var timerStrip = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#FFF7ED")),
                BorderBrush = new SolidColorBrush(Color.Parse("#FED7AA")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 5)
            };
            var timerDock = new DockPanel();
            var priceBlock = new TextBlock
            {
                Text = $"{est:N0}đ",
                FontSize = 13,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse("#EA580C")),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(priceBlock, Dock.Right);
            timerDock.Children.Add(priceBlock);
            timerDock.Children.Add(new TextBlock
            {
                Text = $"{(int)elapsed.TotalHours:00}h {elapsed.Minutes:00}p · vào {stay.CheckInTime:HH:mm}",
                FontSize = 11.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.Parse("#9A3412")),
                VerticalAlignment = VerticalAlignment.Center
            });
            timerStrip.Child = timerDock;
            mid.Children.Add(timerStrip);
            Grid.SetRow(mid, 1);
            layout.Children.Add(mid);

            var bottomStack = new StackPanel { Spacing = 5 };
            var quickRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*") };

            int stayId = stay.Id;
            var drinkBtn = new Button
            {
                Content = "+ Đồ uống",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(6, 4),
                FontSize = 11
            };
            drinkBtn.Click += async (_, _) => await HandleOrderMinibarAsync(stayId);
            Grid.SetColumn(drinkBtn, 0);

            var moveBtn = new Button
            {
                Content = "Đổi phòng",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(6, 4),
                FontSize = 11
            };
            moveBtn.Click += async (_, _) => await HandleMoveRoomAsync(stayId);
            Grid.SetColumn(moveBtn, 2);

            quickRow.Children.Add(drinkBtn);
            quickRow.Children.Add(moveBtn);

            var checkoutBtn = new Button
            {
                Content = "Trả phòng & Thu tiền",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(10, 6),
                FontSize = 12
            };
            checkoutBtn.Classes.Add("accent");
            checkoutBtn.Click += async (_, _) => await HandleCheckoutAsync(stayId);

            bottomStack.Children.Add(quickRow);
            bottomStack.Children.Add(checkoutBtn);
            Grid.SetRow(bottomStack, 2);
            layout.Children.Add(bottomStack);
        }
        else if (room.Status == RoomStatus.Cleaning)
        {
            var mid = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(new TextBlock
            {
                Text = $"Tầng {room.Floor} · Khách vừa trả phòng",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.Parse("#71717A"))
            });
            mid.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#FEF3C7")),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 5),
                Child = new TextBlock
                {
                    Text = "Chờ kiểm tra & dọn buồng phòng",
                    FontSize = 11.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Color.Parse("#B45309"))
                }
            });
            Grid.SetRow(mid, 1);
            layout.Children.Add(mid);

            var cleanDoneBtn = new Button
            {
                Content = "✓ Xác nhận đã dọn xong",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(10, 6),
                FontSize = 12
            };
            cleanDoneBtn.Classes.Add("dark-pill");
            int rId = room.Id;
            cleanDoneBtn.Click += (_, _) =>
            {
                using var db = new AppDbContext();
                var r = db.Rooms.Find(rId);
                if (r != null)
                {
                    r.Status = RoomStatus.Vacant;
                    db.SaveChanges();
                }
                LoadBoard();
            };
            Grid.SetRow(cleanDoneBtn, 2);
            layout.Children.Add(cleanDoneBtn);
        }
        else if (room.Status == RoomStatus.Vacant)
        {
            var mid = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(new TextBlock
            {
                Text = $"Tầng {room.Floor} · {room.AreaSqm:0} m² · Tối đa {room.MaxOccupants} người",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.Parse("#71717A"))
            });
            mid.Children.Add(new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.Parse("#CBE8D8")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 5),
                Child = new TextBlock
                {
                    Text = $"{prop.FirstHoursCount}h: {prop.FirstHoursPrice:N0}đ  ·  Đêm: {prop.OvernightPrice:N0}đ",
                    FontSize = 11.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Color.Parse("#145338"))
                }
            });
            Grid.SetRow(mid, 1);
            layout.Children.Add(mid);

            var bottomGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,Auto") };
            int rId = room.Id;

            var hourlyBtn = new Button
            {
                Content = "＋ Nhận phòng",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(10, 6),
                FontSize = 12
            };
            hourlyBtn.Classes.Add("dark-pill");
            hourlyBtn.Click += async (_, _) => await OpenCheckInAsync(rId, "Theo giờ");
            Grid.SetColumn(hourlyBtn, 0);

            var overnightBtn = new Button
            {
                Content = "Qua đêm",
                Padding = new Thickness(10, 6),
                FontSize = 11.5
            };
            overnightBtn.Click += async (_, _) => await OpenCheckInAsync(rId, "Qua đêm");
            Grid.SetColumn(overnightBtn, 2);

            bottomGrid.Children.Add(hourlyBtn);
            bottomGrid.Children.Add(overnightBtn);
            Grid.SetRow(bottomGrid, 2);
            layout.Children.Add(bottomGrid);
        }
        else
        {
            var mid = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            if (room.Status == RoomStatus.Occupied)
            {
                mid.Children.Add(new TextBlock
                {
                    Text = monthlyTenant != null ? $"Khách: {monthlyTenant.FullName}" : "Đang có khách thuê tháng",
                    FontSize = 12,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Color.Parse("#3F3F46")),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                mid.Children.Add(new TextBlock
                {
                    Text = $"Tầng {room.Floor} · {room.MonthlyRent:N0}đ / tháng",
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.Parse("#71717A"))
                });
            }
            else
            {
                mid.Children.Add(new TextBlock
                {
                    Text = $"Tầng {room.Floor} · {room.AreaSqm:0} m²",
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.Parse("#71717A"))
                });
                mid.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(room.Notes) ? "Đang kiểm tra / sửa chữa thiết bị" : room.Notes,
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.Parse("#71717A")),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            Grid.SetRow(mid, 1);
            layout.Children.Add(mid);

            var footerPill = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#F4F4F5")),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 6),
                Child = new TextBlock
                {
                    Text = room.Status == RoomStatus.Occupied ? "Đang hợp đồng thuê tháng" : "Tạm ngưng đón khách",
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.Parse("#71717A")),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            Grid.SetRow(footerPill, 2);
            layout.Children.Add(footerPill);
        }

        card.Child = layout;
        return card;
    }

    private async void ConfigurePricing_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var prop = db.Properties.Find(_propertyId);
        if (prop == null) return;

        var dlg = new MotelPricingDialog(prop);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        prop.FirstHoursCount = dlg.FirstHoursCount;
        prop.FirstHoursPrice = dlg.FirstHoursPrice;
        prop.ExtraHourPrice = dlg.ExtraHourPrice;
        prop.RoundingMinutes = dlg.RoundingMinutes;
        prop.OvernightPrice = dlg.OvernightPrice;
        prop.DailyPrice = dlg.DailyPrice;
        prop.OvernightCheckInHour = dlg.OvernightCheckInHour;
        prop.OvernightCheckOutHour = dlg.OvernightCheckOutHour;
        prop.EarlyCheckInFeePerHour = dlg.EarlyCheckInFeePerHour;
        prop.LateCheckOutFeePerHour = dlg.LateCheckOutFeePerHour;
        db.SaveChanges();

        AuditService.Log("Cập nhật bảng giá nhà nghỉ", prop.Name, $"Giờ đầu {prop.FirstHoursPrice:N0}đ · Qua đêm {prop.OvernightPrice:N0}đ · Ngày {prop.DailyPrice:N0}đ", _propertyId);
        ExportStatusText.Text = "Đã cập nhật bảng giá nhà nghỉ!";
        ExportStatusText.IsVisible = true;
        LoadBoard();
    }

    private async void ShiftHandover_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var dlg = new ShiftHandoverDialog(_propertyId);
        await dlg.ShowDialog(owner);
    }

    private async void OpenMinibarStock_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var dlg = new MinibarDialog(_propertyId, null);
        await dlg.ShowDialog(owner);
    }

    private async void OpenBlacklist_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var dlg = new BlacklistDialog();
        await dlg.ShowDialog(owner);
    }

    private async System.Threading.Tasks.Task HandleOrderMinibarAsync(int stayId)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var dlg = new MinibarDialog(_propertyId, stayId);
        if (await dlg.ShowDialog<bool>(owner))
        {
            ExportStatusText.Text = "Đã cộng đồ uống / dịch vụ vào phòng.";
            ExportStatusText.IsVisible = true;
            LoadBoard();
        }
    }

    private async System.Threading.Tasks.Task HandleMoveRoomAsync(int stayId)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var stay = db.HourlyStays.Include(s => s.Room).FirstOrDefault(s => s.Id == stayId);
        if (stay == null) return;

        var vacantRooms = db.Rooms
            .Where(r => r.PropertyId == _propertyId && r.Status == RoomStatus.Vacant && r.Id != stay.RoomId)
            .OrderBy(r => r.Floor).ThenBy(r => r.Name)
            .ToList();

        if (!vacantRooms.Any())
        {
            ExportStatusText.Text = "Không còn phòng trống nào khác để đổi phòng.";
            ExportStatusText.IsVisible = true;
            return;
        }

        // Compact inline room selector window
        var win = new Window
        {
            Title = $"Đổi phòng lưu trú — P.{stay.Room?.Name}",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.White
        };

        var combo = new ComboBox
        {
            ItemsSource = vacantRooms.Select(r => $"Phòng {r.Name} (Tầng {r.Floor} · {r.Zone})").ToList(),
            SelectedIndex = 0,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
        };
        var cleanOldCheck = new CheckBox
        {
            Content = "Đánh dấu phòng cũ sang trạng thái Đang dọn",
            IsChecked = true,
            FontSize = 12
        };

        bool confirmed = false;
        var okBtn = new Button { Content = "Xác nhận đổi phòng", Padding = new Thickness(16, 7) };
        okBtn.Classes.Add("dark-pill");
        okBtn.Click += (_, _) => { confirmed = true; win.Close(); };
        var cancelBtn = new Button { Content = "Huỷ", Padding = new Thickness(14, 7) };
        cancelBtn.Click += (_, _) => win.Close();

        var btnRow = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Children = { cancelBtn, okBtn }
        };

        win.Content = new StackPanel
        {
            Margin = new Thickness(22),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = $"Đổi phòng cho khách {stay.GuestName}", FontSize = 16, FontWeight = FontWeight.Bold },
                new TextBlock { Text = $"Giữ nguyên giờ nhận phòng ({stay.CheckInTime:HH:mm dd/MM}) và đồ uống đã gọi.", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#667B70")) },
                new TextBlock { Text = "Chọn phòng trống mới:", FontSize = 12, FontWeight = FontWeight.SemiBold },
                combo,
                cleanOldCheck,
                btnRow
            }
        };

        await win.ShowDialog(owner);
        if (!confirmed || combo.SelectedIndex < 0) return;

        var targetRoom = vacantRooms[combo.SelectedIndex];
        string oldName = stay.Room?.Name ?? $"#{stay.RoomId}";
        if (stay.Room != null)
            stay.Room.Status = cleanOldCheck.IsChecked == true ? RoomStatus.Cleaning : RoomStatus.Vacant;

        var newRoomEntity = db.Rooms.Find(targetRoom.Id);
        if (newRoomEntity != null)
            newRoomEntity.Status = RoomStatus.Occupied;

        stay.RoomId = targetRoom.Id;
        db.SaveChanges();

        AuditService.Log("Đổi phòng lưu trú", $"P.{oldName} → P.{targetRoom.Name}", $"Khách {stay.GuestName} (nhận lúc {stay.CheckInTime:HH:mm})", _propertyId);
        ExportStatusText.Text = $"Đã chuyển khách {stay.GuestName} từ P.{oldName} sang P.{targetRoom.Name}.";
        ExportStatusText.IsVisible = true;
        LoadBoard();
    }

    private async void QuickCheckIn_Click(object? sender, RoutedEventArgs e) => await OpenCheckInAsync(null, null);

    private async System.Threading.Tasks.Task OpenCheckInAsync(int? preselectRoomId, string? preselectStayType)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var vacantRooms = db.Rooms
            .Where(r => r.PropertyId == _propertyId && r.Status == RoomStatus.Vacant)
            .OrderBy(r => r.Floor).ThenBy(r => r.Name)
            .ToList();

        if (!vacantRooms.Any())
        {
            ExportStatusText.Text = "Hiện không còn phòng trống nào để nhận khách.";
            ExportStatusText.IsVisible = true;
            return;
        }

        var dlg = new HourlyCheckInDialog(vacantRooms, preselectRoomId, preselectStayType);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        var room = db.Rooms.Find(dlg.SelectedRoomId);
        if (room != null) room.Status = RoomStatus.Occupied;

        db.HourlyStays.Add(new HourlyStay
        {
            PropertyId = _propertyId,
            RoomId = dlg.SelectedRoomId,
            GuestName = dlg.GuestName,
            IdCardNumber = dlg.IdCardNumber,
            Phone = dlg.Phone,
            StayType = dlg.StayType,
            CheckInTime = dlg.CheckInTime,
            Status = "Đang ở",
            Note = dlg.Note
        });
        db.SaveChanges();
        LoadBoard();
    }

    private async System.Threading.Tasks.Task HandleCheckoutAsync(int stayId)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var stay = db.HourlyStays.Include(s => s.Room).FirstOrDefault(s => s.Id == stayId);
        var prop = db.Properties.Find(_propertyId);
        if (stay == null || prop == null) return;

        var dlg = new HourlyCheckoutDialog(stay, prop);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        stay.StayType = dlg.SelectedStayType;
        stay.CheckOutTime = dlg.CheckOutTime;
        stay.RoomCharge = dlg.RoomCharge;
        stay.ServiceCharge = dlg.ServiceCharge;
        stay.ServicesSummary = dlg.ServicesSummary;
        stay.PaymentMethod = dlg.PaymentMethod;
        stay.PaidAmount = stay.RoomCharge + stay.ServiceCharge;
        stay.Status = "Đã trả phòng";

        if (stay.Room != null)
            stay.Room.Status = dlg.SetRoomCleaning ? RoomStatus.Cleaning : RoomStatus.Vacant;

        string serviceNote = stay.ServiceCharge > 0 && !string.IsNullOrEmpty(stay.ServicesSummary)
            ? $" · Minibar: {stay.ServicesSummary}"
            : "";

        var inv = new Invoice
        {
            PropertyId = _propertyId,
            RoomId = stay.RoomId,
            TenantName = $"{stay.GuestName} ({stay.StayType})",
            Period = dlg.CheckOutTime.ToString("MM/yyyy"),
            RoomRent = stay.RoomCharge,
            ElectricKwh = 0,
            ElectricAmount = 0,
            OtherFees = stay.ServiceCharge,
            PaidAmount = stay.PaidAmount,
            DueDate = dlg.CheckOutTime.Date,
            Status = InvoiceStatus.Paid,
            Note = $"Lưu trú {stay.StayType} ({stay.CheckInTime:HH:mm} - {dlg.CheckOutTime:HH:mm}) · {stay.PaymentMethod}{serviceNote}"
        };
        db.Invoices.Add(inv);
        db.SaveChanges();

        AuditService.Log("Trả phòng ngắn hạn", $"P.{stay.Room?.Name}", $"{stay.GuestName} · Tổng {stay.PaidAmount:N0}đ ({stay.PaymentMethod})", _propertyId);

        LoadBoard();

        if (dlg.PrintReceipt)
        {
            var savedInv = db.Invoices.Include(i => i.Room).FirstOrDefault(i => i.Id == inv.Id);
            if (savedInv != null)
            {
                var receipt = new InvoiceReceiptDialog(savedInv, prop);
                await receipt.ShowDialog(owner);
            }
        }
    }

    private async void ExportPoliceLog_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Xuất danh sách lưu trú chuẩn ASM (Bộ Công an)",
            SuggestedFileName = $"ASM_KhaiBaoLuuTru_{DateTime.Today:yyyyMMdd}.csv",
            FileTypeChoices = new[] { new FilePickerFileType("Excel CSV (Chuẩn ASM)") { Patterns = new[] { "*.csv" } } }
        });
        if (file == null) return;

        using var db = new AppDbContext();
        var list = db.HourlyStays.Include(s => s.Room)
            .Where(s => s.PropertyId == _propertyId)
            .OrderByDescending(s => s.CheckInTime)
            .ToList();

        var sb = new StringBuilder();
        sb.AppendLine("STT,HoVaTen,LoaiGiayTo,SoDinhDanh_CCCD,SoDienThoai,QuocTich,TenPhong,HinhThucLuuTru,ThoiGianDen,ThoiGianDi,LyDoLuuTru,TrangThai,GhiChu");
        int idx = 1;
        foreach (var s in list)
        {
            string rName = s.Room != null ? $"P.{s.Room.Name}" : $"#{s.RoomId}";
            string co = s.CheckOutTime.HasValue ? s.CheckOutTime.Value.ToString("dd/MM/yyyy HH:mm") : "";
            string cccd = string.IsNullOrEmpty(s.IdCardNumber) ? "" : $"'{s.IdCardNumber}";
            string phone = string.IsNullOrEmpty(s.Phone) ? "" : $"'{s.Phone}";
            sb.AppendLine($"{idx++},\"{s.GuestName}\",CCCD,\"{cccd}\",\"{phone}\",Việt Nam,{rName},{s.StayType},{s.CheckInTime:dd/MM/yyyy HH:mm},{co},Lưu trú du lịch/công tác,{s.Status},\"{s.Note}\"");
        }

        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream, new UTF8Encoding(true));
        await writer.WriteAsync(sb.ToString());

        ExportStatusText.Text = $"Đã xuất file chuẩn ASM Bộ Công an: {file.Name}";
        ExportStatusText.IsVisible = true;
    }
}
