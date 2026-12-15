using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace UniStayDesktop.Controls;

public static class DataGridFilterHelper
{
    private static readonly ConditionalWeakTable<DataGrid, GridFilterState> States = new();

    private const string EmptyLabel = "(Trống)";
    private static readonly Geometry FunnelGeometry = Geometry.Parse("M3,4 L21,4 L14,12.5 L14,19 L10,21 L10,12.5 Z");

    private sealed class GridFilterState
    {
        public List<object> SourceItems { get; set; } = new();
        public List<object> FilteredItems { get; set; } = new();
        public Dictionary<string, HashSet<string>> ActiveFilters { get; } = new();
        public Dictionary<string, Button> FilterButtons { get; } = new();
        public string? SortProperty { get; set; }
        public bool SortAscending { get; set; } = true;
        public bool IsApplying { get; set; }
        public bool HeadersInitialized { get; set; }
        public bool PaginationInitialized { get; set; }

        // Pagination state
        public int CurrentPage { get; set; } = 1;
        public int PageSize { get; set; } = 15;
        public Border? PaginationBar { get; set; }
        public TextBlock? InfoText { get; set; }
        public StackPanel? PageButtonsPanel { get; set; }
        public Button? FirstBtn { get; set; }
        public Button? PrevBtn { get; set; }
        public Button? NextBtn { get; set; }
        public Button? LastBtn { get; set; }
    }

    public static void Attach(DataGrid grid)
    {
        if (States.TryGetValue(grid, out var existing))
        {
            if (!existing.HeadersInitialized)
                InitializeHeaders(grid, existing);
            if (!existing.PaginationInitialized)
                InitializePagination(grid, existing);
            return;
        }

        var state = new GridFilterState();
        States.Add(grid, state);

        // Snapshot current ItemsSource if already set
        if (grid.ItemsSource != null)
            SnapshotSource(grid.ItemsSource, state);

        // Listen for future ItemsSource assignments from View code-behind
        grid.PropertyChanged += (_, args) =>
        {
            if (args.Property == DataGrid.ItemsSourceProperty && !state.IsApplying)
            {
                SnapshotSource(grid.ItemsSource, state);
                state.CurrentPage = 1;
                ApplyFilters(grid, state);
            }
        };

        InitializeHeaders(grid, state);
        InitializePagination(grid, state);
        ApplyFilters(grid, state);
    }

    private static void SnapshotSource(IEnumerable? itemsSource, GridFilterState state)
    {
        state.SourceItems.Clear();
        if (itemsSource == null) return;
        foreach (var item in itemsSource)
        {
            if (item != null) state.SourceItems.Add(item);
        }
    }

    private static void InitializeHeaders(DataGrid grid, GridFilterState state)
    {
        state.HeadersInitialized = true;
        grid.CanUserResizeColumns = true;
        grid.CanUserSortColumns = false;

        foreach (var col in grid.Columns)
        {
            string headerText = col.Header?.ToString()?.Trim() ?? "";
            if (string.IsNullOrEmpty(headerText)) continue;

            string? propPath = col is DataGridTextColumn textCol ? ExtractBindingPath(textCol.Binding) : null;
            bool addFilter = !string.IsNullOrWhiteSpace(propPath) && !headerText.Equals("STT", StringComparison.OrdinalIgnoreCase);

            // Đảm bảo độ rộng cột đủ hiển thị trọn vẹn chữ tiêu đề (JetBrains Mono 11px) + nút lọc mà không bị cắt "..."
            double minNeeded = Math.Ceiling(headerText.Length * 7.8) + 22 + (addFilter ? 24 : 0);
            col.MinWidth = Math.Max(col.MinWidth, minNeeded);
            if (col.Width.IsAbsolute && col.Width.Value < minNeeded)
            {
                col.Width = new DataGridLength(minNeeded);
            }

            if (!addFilter || propPath == null) continue;

            // Build custom header: [HeaderText] [FunnelButton]
            var headerGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center
            };

            var titleBlock = new TextBlock
            {
                Text = headerText,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(titleBlock, 0);

            var funnelPath = new Avalonia.Controls.Shapes.Path
            {
                Data = FunnelGeometry,
                Fill = new SolidColorBrush(Color.Parse("#8A8F98")),
                Stretch = Stretch.Uniform,
                Width = 9.5,
                Height = 9.5
            };

            var filterBtn = new Button
            {
                Content = funnelPath,
                Width = 18,
                Height = 18,
                Padding = new Thickness(0),
                Margin = new Thickness(3, 0, 0, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(4),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            ToolTip.SetTip(filterBtn, $"Lọc & sắp xếp: {headerText}");
            Grid.SetColumn(filterBtn, 1);

            state.FilterButtons[propPath] = filterBtn;

            string capturedProp = propPath;
            string capturedTitle = headerText;
            filterBtn.Click += (_, e) =>
            {
                e.Handled = true;
                OpenFilterFlyout(grid, state, filterBtn, capturedProp, capturedTitle);
            };

            headerGrid.Children.Add(titleBlock);
            headerGrid.Children.Add(filterBtn);
            col.Header = headerGrid;
        }
    }

    private static string? ExtractBindingPath(IBinding? binding)
    {
        if (binding is Binding b && !string.IsNullOrWhiteSpace(b.Path))
            return b.Path;

        var pathProp = binding?.GetType().GetProperty("Path");
        return pathProp?.GetValue(binding)?.ToString();
    }

    private static string GetItemValue(object item, string propertyPath)
    {
        object? current = item;
        foreach (var part in propertyPath.Split('.'))
        {
            if (current == null) return EmptyLabel;
            var prop = current.GetType().GetProperty(part, BindingFlags.Public | BindingFlags.Instance);
            if (prop == null) return EmptyLabel;
            current = prop.GetValue(current);
        }

        string s = current?.ToString()?.Trim() ?? "";
        if (string.IsNullOrEmpty(s) || s == "—") return EmptyLabel;
        return s;
    }

    private static void OpenFilterFlyout(DataGrid grid, GridFilterState state, Button anchor, string propPath, string title)
    {
        // Compute items filtered by OTHER columns (Excel behavior)
        var otherFiltered = state.SourceItems.Where(item =>
        {
            foreach (var kv in state.ActiveFilters)
            {
                if (kv.Key == propPath) continue;
                var val = GetItemValue(item, kv.Key);
                if (!kv.Value.Contains(val)) return false;
            }
            return true;
        }).ToList();

        // Group distinct values with counts
        var valueCounts = otherFiltered
            .GroupBy(item => GetItemValue(item, propPath))
            .Select(g => (Value: g.Key, Count: g.Count()))
            .OrderBy(x => x.Value == EmptyLabel ? 1 : 0)
            .ThenBy(x => x.Value, Comparer<string>.Create(SmartCompare))
            .ToList();

        var existingSelected = state.ActiveFilters.TryGetValue(propPath, out var set)
            ? new HashSet<string>(set)
            : null;

        var flyout = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft
        };

        var root = new StackPanel
        {
            Width = 275,
            Spacing = 8
        };

        // 1. Header: Lọc: <Title> + X
        var headerRow = new DockPanel();
        var closeBtn = new Button
        {
            Content = "✕",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 2),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#6B7280")),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        DockPanel.SetDock(closeBtn, Dock.Right);
        closeBtn.Click += (_, _) => flyout.Hide();

        var titleText = new TextBlock
        {
            Text = $"Lọc: {title}",
            FontSize = 13,
            FontWeight = FontWeight.Bold,
            Foreground = new SolidColorBrush(Color.Parse("#1F2328")),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        headerRow.Children.Add(closeBtn);
        headerRow.Children.Add(titleText);
        root.Children.Add(headerRow);

        // 2. Sort buttons
        var sortAscBtn = CreateSortButton("↑  Sắp xếp A → Z (Tăng dần)", state.SortProperty == propPath && state.SortAscending);
        sortAscBtn.Click += (_, _) =>
        {
            state.SortProperty = propPath;
            state.SortAscending = true;
            ApplyFilters(grid, state);
            flyout.Hide();
        };

        var sortDescBtn = CreateSortButton("↓  Sắp xếp Z → A (Giảm dần)", state.SortProperty == propPath && !state.SortAscending);
        sortDescBtn.Click += (_, _) =>
        {
            state.SortProperty = propPath;
            state.SortAscending = false;
            ApplyFilters(grid, state);
            flyout.Hide();
        };

        root.Children.Add(sortAscBtn);
        root.Children.Add(sortDescBtn);

        root.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#EAECEF")) });

        // 3. Search box
        var searchBox = new TextBox
        {
            Watermark = "Tìm giá trị (Enter để chọn)...",
            FontSize = 12,
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(10, 6)
        };
        root.Children.Add(searchBox);

        // 4. Select All checkbox
        bool updatingChecks = false;
        var selectAllCheck = new CheckBox
        {
            Content = "(Chọn tất cả)",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            IsChecked = existingSelected == null || valueCounts.All(v => existingSelected.Contains(v.Value))
        };
        root.Children.Add(selectAllCheck);

        // 5. Scrollable value list
        var listPanel = new StackPanel { Spacing = 2 };
        var valueCheckBoxes = new List<(string Value, CheckBox Check, Grid Row)>();

        foreach (var (val, count) in valueCounts)
        {
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Margin = new Thickness(0, 1)
            };

            var cb = new CheckBox
            {
                Content = new TextBlock
                {
                    Text = val,
                    FontSize = 12,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 185
                },
                IsChecked = existingSelected == null || existingSelected.Contains(val),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(cb, 0);

            var countLbl = new TextBlock
            {
                Text = $"({count})",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.Parse("#8A8F98")),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 4, 0)
            };
            Grid.SetColumn(countLbl, 1);

            cb.IsCheckedChanged += (_, _) =>
            {
                if (updatingChecks) return;
                updatingChecks = true;
                var visible = valueCheckBoxes.Where(x => x.Row.IsVisible).ToList();
                selectAllCheck.IsChecked = visible.Count > 0 && visible.All(x => x.Check.IsChecked == true);
                updatingChecks = false;
            };

            row.Children.Add(cb);
            row.Children.Add(countLbl);
            listPanel.Children.Add(row);
            valueCheckBoxes.Add((val, cb, row));
        }

        selectAllCheck.IsCheckedChanged += (_, _) =>
        {
            if (updatingChecks) return;
            updatingChecks = true;
            bool target = selectAllCheck.IsChecked == true;
            foreach (var item in valueCheckBoxes.Where(x => x.Row.IsVisible))
                item.Check.IsChecked = target;
            updatingChecks = false;
        };

        searchBox.TextChanged += (_, _) =>
        {
            string kw = (searchBox.Text ?? "").Trim().ToLower();
            foreach (var item in valueCheckBoxes)
            {
                item.Row.IsVisible = string.IsNullOrEmpty(kw) || item.Value.ToLower().Contains(kw);
            }
            updatingChecks = true;
            var visible = valueCheckBoxes.Where(x => x.Row.IsVisible).ToList();
            selectAllCheck.IsChecked = visible.Count > 0 && visible.All(x => x.Check.IsChecked == true);
            updatingChecks = false;
        };

        void CommitFilter()
        {
            var visibleSelected = valueCheckBoxes
                .Where(x => x.Row.IsVisible && x.Check.IsChecked == true)
                .Select(x => x.Value)
                .ToHashSet();

            if (visibleSelected.Count == valueCheckBoxes.Count)
                state.ActiveFilters.Remove(propPath);
            else
                state.ActiveFilters[propPath] = visibleSelected;

            ApplyFilters(grid, state);
            flyout.Hide();
        }

        searchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                CommitFilter();
            }
        };

        var scroll = new ScrollViewer
        {
            MaxHeight = 200,
            Content = listPanel
        };
        root.Children.Add(scroll);

        root.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#EAECEF")) });

        // 6. Footer: Xóa lọc | Hủy | Áp dụng
        var footer = new DockPanel();

        var clearBtn = new Button
        {
            Content = "↺ Xóa lọc",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 5),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#374151")),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        DockPanel.SetDock(clearBtn, Dock.Left);
        clearBtn.Click += (_, _) =>
        {
            state.ActiveFilters.Remove(propPath);
            if (state.SortProperty == propPath) state.SortProperty = null;
            ApplyFilters(grid, state);
            flyout.Hide();
        };

        var rightBtns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var cancelBtn = new Button
        {
            Content = "Hủy",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 6),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#6B7280")),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        cancelBtn.Click += (_, _) => flyout.Hide();

        var applyBtn = new Button
        {
            Content = "Áp dụng",
            Background = new SolidColorBrush(Color.Parse("#E85A2A")),
            Foreground = Brushes.White,
            FontWeight = FontWeight.SemiBold,
            FontSize = 12,
            Padding = new Thickness(14, 6),
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        applyBtn.Click += (_, _) => CommitFilter();

        rightBtns.Children.Add(cancelBtn);
        rightBtns.Children.Add(applyBtn);

        footer.Children.Add(clearBtn);
        footer.Children.Add(rightBtns);
        root.Children.Add(footer);

        flyout.Content = root;
        flyout.ShowAt(anchor);
    }

    private static Button CreateSortButton(string text, bool isActive)
    {
        return new Button
        {
            Content = text,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = isActive ? new SolidColorBrush(Color.Parse("#FFF1EB")) : Brushes.Transparent,
            Foreground = isActive ? new SolidColorBrush(Color.Parse("#E85A2A")) : new SolidColorBrush(Color.Parse("#374151")),
            FontWeight = isActive ? FontWeight.SemiBold : FontWeight.Normal,
            FontSize = 12,
            Padding = new Thickness(8, 6),
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
    }

    private static void ApplyFilters(DataGrid grid, GridFilterState state)
    {
        IEnumerable<object> query = state.SourceItems;

        foreach (var kv in state.ActiveFilters)
        {
            string prop = kv.Key;
            var allowed = kv.Value;
            query = query.Where(item => allowed.Contains(GetItemValue(item, prop)));
        }

        if (!string.IsNullOrEmpty(state.SortProperty))
        {
            string sortProp = state.SortProperty;
            var cmp = Comparer<string>.Create(SmartCompare);
            query = state.SortAscending
                ? query.OrderBy(item => GetItemValue(item, sortProp), cmp)
                : query.OrderByDescending(item => GetItemValue(item, sortProp), cmp);
        }

        var result = query.ToList();
        state.FilteredItems = result;

        int totalItems = result.Count;
        int totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)state.PageSize));
        if (state.CurrentPage > totalPages) state.CurrentPage = totalPages;
        if (state.CurrentPage < 1) state.CurrentPage = 1;

        var pageItems = result
            .Skip((state.CurrentPage - 1) * state.PageSize)
            .Take(state.PageSize)
            .ToList();

        state.IsApplying = true;
        try
        {
            grid.ItemsSource = pageItems;
        }
        finally
        {
            state.IsApplying = false;
        }

        // Update funnel icon colors to highlight active filters/sorts
        foreach (var kv in state.FilterButtons)
        {
            bool active = state.ActiveFilters.ContainsKey(kv.Key) || state.SortProperty == kv.Key;
            kv.Value.Background = active ? new SolidColorBrush(Color.Parse("#FFF1EB")) : Brushes.Transparent;
            if (kv.Value.Content is Avalonia.Controls.Shapes.Path p)
            {
                p.Fill = active
                    ? new SolidColorBrush(Color.Parse("#E85A2A"))
                    : new SolidColorBrush(Color.Parse("#8A8F98"));
            }
        }

        UpdatePaginationUI(grid, state);
    }

    private static void InitializePagination(DataGrid grid, GridFilterState state)
    {
        if (state.PaginationInitialized) return;
        state.PaginationInitialized = true;

        var bar = BuildPaginationBar(grid, state);
        state.PaginationBar = bar;

        if (grid.Parent is Border border)
        {
            border.Child = null;
            var dock = new DockPanel();
            DockPanel.SetDock(bar, Dock.Bottom);
            dock.Children.Add(bar);
            dock.Children.Add(grid);
            border.Child = dock;
        }
        else if (grid.Parent is DockPanel dock)
        {
            int idx = dock.Children.IndexOf(grid);
            DockPanel.SetDock(bar, Dock.Bottom);
            if (idx >= 0)
                dock.Children.Insert(idx, bar);
            else
                dock.Children.Add(bar);
        }
        else if (grid.Parent is Panel panel)
        {
            int idx = panel.Children.IndexOf(grid);
            if (idx >= 0)
                panel.Children.Insert(idx + 1, bar);
            else
                panel.Children.Add(bar);
        }
    }

    private static Border BuildPaginationBar(DataGrid grid, GridFilterState state)
    {
        var bar = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#F8FAF9")),
            BorderBrush = new SolidColorBrush(Color.Parse("#E2E8E4")),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(14, 8)
        };

        var layout = new DockPanel();

        // Left: info text
        var infoText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.Parse("#5F6B64")),
            VerticalAlignment = VerticalAlignment.Center
        };
        state.InfoText = infoText;

        // Right: page size + nav buttons
        var rightPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(rightPanel, Dock.Right);

        var sizeLabel = new TextBlock
        {
            Text = "Dòng/trang:",
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.Parse("#5F6B64")),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 2, 0)
        };

        var sizeCombo = new ComboBox
        {
            ItemsSource = new[] { 10, 15, 25, 50, 100 },
            SelectedItem = state.PageSize,
            MinWidth = 64,
            Height = 28,
            FontSize = 11.5,
            Padding = new Thickness(8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        sizeCombo.SelectionChanged += (_, _) =>
        {
            if (sizeCombo.SelectedItem is int newSize && newSize > 0 && newSize != state.PageSize)
            {
                state.PageSize = newSize;
                state.CurrentPage = 1;
                ApplyFilters(grid, state);
            }
        };

        var firstBtn = CreatePageNavButton("«", "Trang đầu");
        var prevBtn = CreatePageNavButton("‹", "Trang trước");
        var pageButtonsPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };
        var nextBtn = CreatePageNavButton("›", "Trang sau");
        var lastBtn = CreatePageNavButton("»", "Trang cuối");

        firstBtn.Click += (_, _) => { state.CurrentPage = 1; ApplyFilters(grid, state); };
        prevBtn.Click += (_, _) => { if (state.CurrentPage > 1) { state.CurrentPage--; ApplyFilters(grid, state); } };
        nextBtn.Click += (_, _) =>
        {
            int totalPages = Math.Max(1, (int)Math.Ceiling(state.FilteredItems.Count / (double)state.PageSize));
            if (state.CurrentPage < totalPages) { state.CurrentPage++; ApplyFilters(grid, state); }
        };
        lastBtn.Click += (_, _) =>
        {
            state.CurrentPage = Math.Max(1, (int)Math.Ceiling(state.FilteredItems.Count / (double)state.PageSize));
            ApplyFilters(grid, state);
        };

        state.FirstBtn = firstBtn;
        state.PrevBtn = prevBtn;
        state.PageButtonsPanel = pageButtonsPanel;
        state.NextBtn = nextBtn;
        state.LastBtn = lastBtn;

        rightPanel.Children.Add(sizeLabel);
        rightPanel.Children.Add(sizeCombo);
        rightPanel.Children.Add(firstBtn);
        rightPanel.Children.Add(prevBtn);
        rightPanel.Children.Add(pageButtonsPanel);
        rightPanel.Children.Add(nextBtn);
        rightPanel.Children.Add(lastBtn);

        layout.Children.Add(rightPanel);
        layout.Children.Add(infoText);
        bar.Child = layout;

        return bar;
    }

    private static Button CreatePageNavButton(string text, string tooltip, bool isActive = false)
    {
        var btn = new Button
        {
            Content = text,
            MinWidth = 28,
            Height = 28,
            Padding = new Thickness(7, 0),
            FontSize = 11.5,
            FontWeight = isActive ? FontWeight.Bold : FontWeight.SemiBold,
            Background = isActive
                ? new SolidColorBrush(Color.Parse("#145338"))
                : Brushes.White,
            Foreground = isActive
                ? Brushes.White
                : new SolidColorBrush(Color.Parse("#1E2924")),
            BorderBrush = isActive
                ? new SolidColorBrush(Color.Parse("#145338"))
                : new SolidColorBrush(Color.Parse("#D6DFDA")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        if (!string.IsNullOrEmpty(tooltip))
            ToolTip.SetTip(btn, tooltip);
        return btn;
    }

    private static void UpdatePaginationUI(DataGrid grid, GridFilterState state)
    {
        if (state.InfoText == null || state.PageButtonsPanel == null) return;

        int totalFiltered = state.FilteredItems.Count;
        int totalSource = state.SourceItems.Count;
        int totalPages = Math.Max(1, (int)Math.Ceiling(totalFiltered / (double)state.PageSize));

        if (totalFiltered == 0)
        {
            state.InfoText.Text = totalSource > 0
                ? $"Không có kết quả phù hợp (đã lọc từ {totalSource:N0} dòng)"
                : "Chưa có dữ liệu";
        }
        else
        {
            int from = (state.CurrentPage - 1) * state.PageSize + 1;
            int to = Math.Min(state.CurrentPage * state.PageSize, totalFiltered);
            state.InfoText.Text = totalFiltered < totalSource
                ? $"Hiển thị {from}–{to} / {totalFiltered:N0} dòng (lọc từ {totalSource:N0})"
                : $"Hiển thị {from}–{to} / {totalFiltered:N0} dòng";
        }

        if (state.FirstBtn != null) state.FirstBtn.IsEnabled = state.CurrentPage > 1;
        if (state.PrevBtn != null) state.PrevBtn.IsEnabled = state.CurrentPage > 1;
        if (state.NextBtn != null) state.NextBtn.IsEnabled = state.CurrentPage < totalPages;
        if (state.LastBtn != null) state.LastBtn.IsEnabled = state.CurrentPage < totalPages;

        state.PageButtonsPanel.Children.Clear();
        foreach (var page in GetVisiblePages(state.CurrentPage, totalPages))
        {
            if (page == -1)
            {
                state.PageButtonsPanel.Children.Add(new TextBlock
                {
                    Text = "…",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.Parse("#7B8881")),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(3, 0)
                });
            }
            else
            {
                int targetPage = page;
                bool active = targetPage == state.CurrentPage;
                var btn = CreatePageNavButton(targetPage.ToString(), $"Trang {targetPage}", active);
                if (!active)
                {
                    btn.Click += (_, _) =>
                    {
                        state.CurrentPage = targetPage;
                        ApplyFilters(grid, state);
                    };
                }
                state.PageButtonsPanel.Children.Add(btn);
            }
        }
    }

    private static IEnumerable<int> GetVisiblePages(int current, int total)
    {
        if (total <= 7)
        {
            for (int i = 1; i <= total; i++) yield return i;
            yield break;
        }

        yield return 1;

        int start = Math.Max(2, current - 1);
        int end = Math.Min(total - 1, current + 1);

        if (current <= 3) { start = 2; end = 4; }
        else if (current >= total - 2) { start = total - 3; end = total - 1; }

        if (start > 2) yield return -1;
        for (int i = start; i <= end; i++) yield return i;
        if (end < total - 1) yield return -1;

        yield return total;
    }

    private static int SmartCompare(string? a, string? b)
    {
        a ??= "";
        b ??= "";
        if (a == b) return 0;

        // Try dd/MM/yyyy date comparison
        if (DateTime.TryParseExact(a, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var da) &&
            DateTime.TryParseExact(b, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var db))
            return da.CompareTo(db);

        // Try MM/yyyy period comparison
        if (DateTime.TryParseExact(a, "MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var pa) &&
            DateTime.TryParseExact(b, "MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var pb))
            return pa.CompareTo(pb);

        // Try numeric/currency comparison (e.g. "3,500,000đ", "145 kWh", "12")
        if (TryExtractNumber(a, out var na) && TryExtractNumber(b, out var nb))
            return na.CompareTo(nb);

        return string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase);
    }

    private static bool TryExtractNumber(string s, out decimal value)
    {
        value = 0;
        var cleaned = Regex.Replace(s, @"[đ₫,\s]|kWh|tháng", "", RegexOptions.IgnoreCase).Trim();
        return decimal.TryParse(cleaned, NumberStyles.Any, CultureInfo.InvariantCulture, out value);
    }
}
