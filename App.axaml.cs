using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using UniStayDesktop.Controls;
using UniStayDesktop.Data;

namespace UniStayDesktop;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        DbSeeder.Initialize();

        // Tự động gắn bộ lọc kiểu Excel + phân trang cho tất cả DataGrid trong toàn bộ ứng dụng
        Control.LoadedEvent.AddClassHandler<DataGrid>((grid, _) => DataGridFilterHelper.Attach(grid));

        // Double-click vào bất kỳ ô chọn ngày (CalendarDatePicker) nào để chọn nhanh ngày hôm nay
        Control.LoadedEvent.AddClassHandler<CalendarDatePicker>((picker, _) =>
        {
            if (ToolTip.GetTip(picker) == null)
                ToolTip.SetTip(picker, "Nhấp đúp để chọn nhanh ngày hôm nay");
        });
        InputElement.DoubleTappedEvent.AddClassHandler<CalendarDatePicker>((picker, e) =>
        {
            picker.SelectedDate = DateTime.Today;
            picker.IsDropDownOpen = false;
            e.Handled = true;
        });

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;
            desktop.MainWindow = new LoginWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
