# Sổ Trọ (`UniStayDesktop`) — Tài liệu Tổng quan Hệ thống

> **Phiên bản:** `1.1.0` · **Nền tảng:** Windows Desktop (`.NET 9.0` + `Avalonia UI 11.2.3`) · **Kiến trúc:** Offline-first (SQLite cục bộ)

---

## 1. Tổng quan Sản phẩm & Công nghệ

**Sổ Trọ** là ứng dụng desktop quản lý vận hành toàn diện cho **nhà trọ, căn hộ dịch vụ, và nhà nghỉ/khách sạn mini** tại Việt Nam. Ứng dụng hoạt động hoàn toàn **offline** (không phụ thuộc server backend), lưu trữ dữ liệu trong tệp SQLite cục bộ (`%LocalAppData%\SoTro\Data\unistay.db`) và hỗ trợ xuất các biểu mẫu lưu trú/ANTT tham khảo *(cần đối chiếu với quy định pháp lý hiện hành tại địa phương trước khi nộp)*.

### Tech Stack
| Thành phần | Công nghệ / Thư viện | Mục đích |
|---|---|---|
| Framework | `.NET 9.0` (`net9.0-windows`) | Runtime chính |
| UI Framework | `Avalonia` + `Avalonia.Desktop` + `Avalonia.Themes.Fluent` (`11.2.3`) | Giao diện Desktop hiện đại |
| DataGrid | `Avalonia.Controls.DataGrid` (`11.2.3`) | Bảng dữ liệu có lọc/sắp xếp |
| Database / ORM | `Microsoft.EntityFrameworkCore.Sqlite` (`9.0.8`) | Lưu trữ SQLite cục bộ |
| Biểu đồ / Web | `Microsoft.Web.WebView2` (`1.0.2903.40`) + ECharts | Nhúng biểu đồ tương tác (`EChartWebView`) |
| Mã vạch / QR | `ZXing.Net` (`0.16.11`) + `Windows.Compatibility` | Quét QR CCCD & tạo mã QR VietQR |

---

## 2. Hệ thống Thiết kế UI/UX (Design System)

Định nghĩa tập trung tại [App.axaml](file:///D:/out%20source/room-stay/App.axaml) với phong cách **Light Theme** sắc nét, mang hơi hướng "Database Studio / Ledger".

### 2.1. Bảng màu (Color Palette)
| Token (`DynamicResource`) | Mã màu | Vai trò |
|---|---|---|
| `ForestBrush` | `#145338` | Màu thương hiệu chính (Xanh rừng), tab active, trạng thái tích cực |
| `ForestSoftBrush` | `#E6F4EC` | Nền nhấn nhẹ (badge, nav active, plan card) |
| `AccentBrush` | `#E85D04` | Màu nhấn hành động (Cam cháy), nút CTA chính (`Button.accent`) |
| `AccentHoverBrush` | `#CC4E02` | Trạng thái hover của nút CTA |
| `AccentSoftBrush` | `#FFF4EC` | Nền banner thông báo cập nhật |
| `AppBackgroundBrush` | `#F3F6F4` | Nền tổng thể cửa sổ chính |
| `PanelSurfaceBrush` | `#FFFFFF` | Nền card, sidebar, dialog |
| `ToolbarSurfaceBrush` | `#F7FAF8` | Nền thanh công cụ, pill-bar, status bar |
| `BorderSubtleBrush` | `#DCE5DF` | Đường viền tinh tế cho card, input, bảng |
| `DangerTextBrush` / `DangerSoftBrush` | `#C81E3A` / `#FFF0F3` | Nút nguy hiểm, cảnh báo, đăng xuất |
| `TextPrimaryBrush` / `Secondary` / `Muted` | `#11221A` / `#344B3F` / `#667B70` | Hệ thống phân cấp chữ |

### 2.2. Typography & Components
- **Font chữ toàn cục:** `Segoe UI, Inter, Arial, sans-serif` (tối ưu độ rõ dấu tiếng Việt cho giao diện và văn bản); lớp `.mono` (`JetBrains Mono, Cascadia Mono, Consolas, monospace`) dành cho số liệu, mã phòng và chỉ số công-tơ.
- **Component Classes chuẩn hóa:**
  - `Border.card`: Bo góc `6px`, viền `1px`, bóng đổ nhẹ `0 1 4 0 #08145338`.
  - `Border.pill-bar` & `Button.pill-tab` (`.active`): Thanh chuyển tab dạng viên thuốc.
  - `Button`: Bo góc `5px`, hiệu ứng micro-interaction `scale(0.97)` khi nhấn (`:pressed`) và chuyển màu nền mượt `0.15s`. Các biến thể: `.accent`, `.dark-pill`, `.hero-glass`, `.ghost`, `.danger`, `.nav` (`.active` có viền trái `3px` màu `ForestBrush`).
  - `CalendarDatePicker`: Định dạng chuẩn Việt Nam `dd/MM/yyyy`.
  - `DataGrid`: Header nền `#EFF5F1`, dòng chọn `#E6F4EC`, dòng hover `#F3F8F5`, có helper lọc cột [DataGridFilterHelper.cs](file:///D:/out%20source/room-stay/Controls/DataGridFilterHelper.cs).

### 2.3. Bố cục Khung ứng dụng ([MainWindow.axaml](file:///D:/out%20source/room-stay/MainWindow.axaml))
- **Top Bar:** Dải gradient thương hiệu (`#145338` → `#E85D04`, cao `3px`), logo **SỔ TRỌ**, `PropertyCombo` (chuyển nhanh cơ sở/chi nhánh), nút quản lý cơ sở, kiểm tra cập nhật, badge người dùng hiện tại, nút đăng xuất.
- **Update Banner:** Ẩn mặc định, tự hiện khi `AutoUpdateService` phát hiện phiên bản mới.
- **Left Sidebar (`236px`):** Chia 4 nhóm nghiệp vụ rõ ràng + thẻ **Gói bản quyền & Kích hoạt** ghim ở đáy.
- **Workspace (`ContentControl`):** Hiển thị 14 màn hình nghiệp vụ.
- **Bottom Status Bar:** Trạng thái SQLite (`unistay.db`) và phiên bản ứng dụng.

---

## 3. Bản đồ Màn hình (Views) & Hộp thoại (Dialogs)

### 3.1. Cửa sổ chính & Đăng nhập
- [LoginWindow.axaml](file:///D:/out%20source/room-stay/LoginWindow.axaml): Đăng nhập bằng SĐT + mật khẩu (đối chiếu bảng `StaffMembers`).
- [MainWindow.axaml](file:///D:/out%20source/room-stay/MainWindow.axaml): Shell điều hướng chính, quản lý phiên làm việc và cơ sở đang chọn.

### 3.2. 14 Màn hình Nghiệp vụ (`Views/`)
| Nhóm | Màn hình | Tệp nguồn | Chức năng chính |
|---|---|---|---|
| **Tổng quan & Phòng** | Tổng quan | [DashboardView.axaml](file:///D:/out%20source/room-stay/Views/DashboardView.axaml) | KPI lấp đầy, doanh thu, cảnh báo hết hạn, biểu đồ ECharts |
| | Phòng & sơ đồ | [RoomsView.axaml](file:///D:/out%20source/room-stay/Views/RoomsView.axaml) | Sơ đồ phòng theo Khu/Tầng, trạng thái (Trống/Đã thuê/Bảo trì/Đang dọn), tài sản phòng |
| | Thuê giờ & Nhà nghỉ | [HourlyStaysView.axaml](file:///D:/out%20source/room-stay/Views/HourlyStaysView.axaml) | Check-in/Check-out theo giờ/qua đêm/ngày, phụ thu sớm/muộn, minibar, giao ca |
| | Bảo trì & Đặt cọc | [OperationsView.axaml](file:///D:/out%20source/room-stay/Views/OperationsView.axaml) | Phiếu sửa chữa (`MaintenanceTicket`), đặt cọc giữ chỗ (`RoomBooking`) |
| **Khách thuê & Pháp lý** | Người thuê | [TenantsView.axaml](file:///D:/out%20source/room-stay/Views/TenantsView.axaml) | Hồ sơ khách thuê, người ở cùng, quét QR CCCD, blacklist, chuyển phòng, trả phòng |
| | Hợp đồng | [ContractsView.axaml](file:///D:/out%20source/room-stay/Views/ContractsView.axaml) | Lập, quản lý và in hợp đồng thuê phòng |
| | Cư trú & PCCC (CA) | [ComplianceView.axaml](file:///D:/out%20source/room-stay/Views/ComplianceView.axaml) | Theo dõi đăng ký tạm trú, checklist PCCC/ANTT, mở hộp thoại xuất biểu mẫu Công an |
| **Tài chính & Thuế** | Quét công-tơ điện/nước | [MetersView.axaml](file:///D:/out%20source/room-stay/Views/MetersView.axaml) | Ghi chỉ số điện/nước theo kỳ, lưu ảnh chụp công-tơ, cảnh báo bất thường |
| | Hoá đơn | [InvoicesView.axaml](file:///D:/out%20source/room-stay/Views/InvoicesView.axaml) | Tạo hóa đơn hàng loạt, thu tiền 1 phần/toàn phần, phiếu thu kèm mã VietQR, đối soát sao kê |
| | Thu – Chi & Lãi | [ExpensesView.axaml](file:///D:/out%20source/room-stay/Views/ExpensesView.axaml) | Quản lý chi phí vận hành (Điện EVN, Nước, Sửa chữa, Lương NV) & tính lãi ròng |
| | Sổ doanh thu & thuế | [RevenueView.axaml](file:///D:/out%20source/room-stay/Views/RevenueView.axaml) | Tổng hợp doanh thu phục vụ kê khai thuế hộ kinh doanh |
| **Hệ thống** | Quản lý cơ sở | [PropertiesView.axaml](file:///D:/out%20source/room-stay/Views/PropertiesView.axaml) | Quản lý đa cơ sở/chi nhánh, cấu hình đơn giá dịch vụ & tài khoản ngân hàng |
| | Nhân viên & phân quyền | [StaffView.axaml](file:///D:/out%20source/room-stay/Views/StaffView.axaml) | Quản lý tài khoản nhân viên (`Chủ nhà`, `Quản lý`, `Kế toán`, `Vận hành`) |
| | Cài đặt | [SettingsView.axaml](file:///D:/out%20source/room-stay/Views/SettingsView.axaml) | Sao lưu/khôi phục SQLite, cấu hình Auto-Backup, Auto-Update, nhật ký Audit |

### 3.3. 25 Hộp thoại Chức năng (`Dialogs/`)
- **Phòng & Khách thuê:** `AddRoomDialog`, `AddTenantDialog`, `RoommatesDialog`, `RoomAssetsDialog`, `TransferRoomDialog`, `CheckoutSettlementDialog`, `BlacklistDialog`, `CccdQrScannerDialog`.
- **Nhà nghỉ / Thuê giờ:** `HourlyCheckInDialog`, `HourlyCheckoutDialog`, `MotelPricingDialog`, `MinibarDialog`, `ShiftHandoverDialog`.
- **Tài chính & Hóa đơn:** `ManualMeterDialog`, `InvoiceReceiptDialog`, `PartialPaymentDialog`, `TenantPaymentHistoryDialog`, `BankReconcileDialog`, `CreateContractDialog`.
- **Pháp lý Công an:** `LegalFormsDialog` — xuất **Mẫu 01b** (Báo cáo quý ANTT - A4/Word `.doc`), **Mẫu 08** (Sổ quản lý lưu trú - A4/CSV), **Mẫu 02** (Bản khai lý lịch & DS nhân sự - A4/CSV), **Mẫu NA17** (Tạm trú người nước ngoài - A4/CSV).
- **Hệ thống:** `PropertyEditDialog`, `AddStaffDialog`, `LicenseDialog`, `UpdateDialog`, `ConfirmDialog`.

---

## 4. Cơ sở dữ liệu & Mô hình Dữ liệu (`Data/` & `Models/`)

- **Engine:** SQLite (`unistay.db` đặt tại `%LocalAppData%\SoTro\Data\unistay.db`; tự động sao chép an toàn từ `unistay.db` cũ cạnh `.exe` nếu có và giữ nguyên tệp cũ làm bản dự phòng).
- **Migration:** Khởi tạo bằng `db.Database.EnsureCreated()` kết hợp [DatabaseMigrator.cs](file:///D:/out%20source/room-stay/Data/DatabaseMigrator.cs) (quản lý phiên bản qua bảng `SchemaVersions`, chạy tuần tự trong `SqliteTransaction`, tự động backup trước migration và kiểm tra `PRAGMA integrity_check` sau migration). Xem chi tiết tại [MIGRATION_POLICY.md](file:///D:/out%20source/room-stay/docs/database/MIGRATION_POLICY.md).

### Danh sách 21 bảng (`DbSet` trong `AppDbContext`)
1. `Properties` — Thông tin cơ sở, đơn giá điện/nước/wifi/rác/xe, tài khoản ngân hàng, bảng giá nhà nghỉ (giờ đầu, giờ thêm, qua đêm, ngày, làm tròn phút, phụ thu sớm/muộn).
2. `Rooms` — Phòng, khu (`Zone`), tầng, giá thuê, tiền cọc, diện tích, tiện ích, trạng thái (`Vacant`, `Occupied`, `Maintenance`, `Cleaning`).
3. `Tenants` — Khách thuê chính, CCCD cũ/mới, thường trú, biển số xe, liên hệ khẩn cấp, tình trạng tạm trú (`TemporaryResidenceRegistered`, `TempResidenceExpiry`), xóa mềm (`IsDeleted`).
4. `Roommates` — Người ở cùng gắn với `TenantId`, đầy đủ thông tin CCCD & tạm trú.
5. `Contracts` — Hợp đồng thuê phòng, ngày hiệu lực, trạng thái ký.
6. `MeterReadings` — Chỉ số công-tơ Điện/Nước (`Electric` | `Water`), kỳ, chỉ số cũ/mới, ảnh chụp (`ImagePath`).
7. `Invoices` — Hóa đơn theo kỳ, tiền phòng, tiền điện, snapshot phí (`WaterAmount`, `WifiAmount`, `TrashAmount`, `ParkingAmount`), đã thu, còn nợ, trạng thái (`Unpaid`, `Partial`, `Paid`, `Cancelled`).
8. `Payments` — Lịch sử từng lần thu tiền / khấu trừ cọc gắn với `InvoiceId`.
8. `Expenses` — Chi phí vận hành theo kỳ & danh mục.
9. `MaintenanceTickets` — Phiếu bảo trì/sửa chữa, chi phí, bên chịu phí (`Chủ nhà` | `Khách thuê`).
10. `RoomBookings` — Đặt cọc giữ phòng.
11. `PriceHistories` — Lịch sử thay đổi đơn giá dịch vụ.
12. `HourlyStays` — Lượt thuê ngắn hạn (Theo giờ / Qua đêm / Theo ngày), tính phụ thu tự động (`EstimateSurcharge`), phương thức thanh toán.
13. `MinibarItems` — Danh mục nước/đồ ăn minibar & tồn kho cảnh báo.
14. `ShiftHandovers` — Biên bản giao ca lễ tân (tiền mặt đầu ca, doanh thu tiền mặt/CK, chi phí, tiền thực tế cuối ca).
15. `BlacklistedGuests` — Danh sách khách cảnh báo / cấm thuê.
16. `RoomAssets` — Danh mục tài sản, hiện trạng và mức đền bù theo từng phòng.
17. `SafetyChecks` — Hạng mục tự kiểm tra PCCC, ANTT, Điện/Xe điện.
18. `StaffMembers` — Tài khoản nhân sự, vai trò, phạm vi cơ sở phụ trách.
20. `AuditLogs` — Nhật ký thao tác hệ thống (ai làm gì, lúc nào, đối tượng nào).
21. `SchemaVersions` — Lịch sử phiên bản schema & migration CSDL.

---

## 5. Tích hợp, API & Dịch vụ Nội bộ (`Services/` & `Controls/`)

Ứng dụng không gọi backend REST API nghiệp vụ, nhưng tích hợp các giao thức và dịch vụ sau:

### 5.1. VietQR Offline (`EMVCo / NAPAS 247`) — [VietQrHelper.cs](file:///D:/out%20source/room-stay/Controls/VietQrHelper.cs)
- Tạo chuỗi payload chuẩn **EMVCo + NAPAS 247** (`QRIBFTTA`, tiền tệ `704` VND, checksum `CRC-16/CCITT-FALSE`) hoàn toàn **offline**, không cần gọi API bên thứ ba.
- Hỗ trợ sẵn BIN của 15 ngân hàng phổ biến tại Việt Nam (VCB, TCB, MB, ACB, BIDV, VietinBank, VPBank, TPBank, Agribank, Sacombank, HDBank, VIB, SHB, OCB, MSB).

### 5.2. Auto-Update HTTPS/LAN Feed — [AutoUpdateService.cs](file:///D:/out%20source/room-stay/Services/AutoUpdateService.cs)
- **Nguồn cập nhật:** Bắt buộc **HTTPS** đối với nguồn Internet (`GET update.json` với `Cache-Control: no-cache`, từ chối HTTP thường); vẫn hỗ trợ đường dẫn mạng LAN (`\\server\share\update.json`) và thư mục cục bộ.
- **Định dạng Manifest (`update.json`):** `version`, `releaseNotes`, `mandatory`, `winDownloadUrl`, `winSha256`, `signature` (chữ ký số ECDSA P-256 của nhà phát hành).
- **Bảo mật & An toàn dữ liệu:** Bắt buộc kiểm tra toàn vẹn **SHA-256**, xác minh chữ ký số ECDSA P-256 trên manifest, kiểm tra nhiều instance đang mở, tự động sao lưu DB (`PreUpdate`) trước khi cập nhật, sao lưu tệp cũ để **tự động rollback** nếu lỗi giữa chừng, bỏ qua tệp `.db`, `.db-wal`, `.db-shm` và tự xóa script tạm sau khi hoàn tất.
- **Lưu cấu hình:** `%LocalAppData%\SoTro\update_policy.json` (tự tương thích đọc file cũ ở `UniStayDesktop\`).

### 5.3. Bản quyền & Kích hoạt (Licensing) — [LicenseService.cs](file:///D:/out%20source/room-stay/Services/LicenseService.cs)
- **Hardware ID:** Sinh từ `SHA-256(MachineName|UserName|Platform|ProcessorCount)` → định dạng `STHW-XXXX-XXXX-XXXX`.
- **Dùng thử:** 15 ngày kể từ `FirstRunDate`, có kiểm tra lùi đồng hồ cơ bản (`LastSeenUtc`) và thông báo nhắc kích hoạt khi hết hạn.
- **Định dạng License Key:** `ST2.<Base64Url(PLAN|YYYYMMDD|HWID)>.<Base64Url(ECDSA_P256_SHA256_SIG)>`, hỗ trợ gói `ST6M`, `ST1Y`, `STPR` (vĩnh viễn `20991231`), ký bất đối xứng **ECDSA P-256** (ứng dụng client chỉ nhúng Public Key; Private Key nằm ngoài mã nguồn tại `installer/private/license-signing-key.json` đã loại trừ khỏi Git).
- **Lưu trạng thái:** `%LocalAppData%\SoTro\license.json`.

### 5.4. Sao lưu Tự động (Auto-Backup) — [AutoBackupService.cs](file:///D:/out%20source/room-stay/Services/AutoBackupService.cs)
- Sử dụng **SQLite Online Backup API** (`SqliteConnection.BackupDatabase`) — an toàn khi DB đang mở, không khóa file.
- Tự động chạy khi thoát ứng dụng (`RunOnAppExitIfEnabled`), lưu mặc định tại `Documents\SoTro_AutoBackups`, tự dọn bản cũ giữ tối đa `MaxRetainedFiles` (mặc định 14 bản).

### 5.5. Tiện ích UI & Xuất tài liệu
- **Biểu đồ:** [EChartWebView.cs](file:///D:/out%20source/room-stay/Controls/EChartWebView.cs) + [EChartHelper.cs](file:///D:/out%20source/room-stay/Controls/EChartHelper.cs) nhúng WebView2 để vẽ biểu đồ ECharts.
- **Quét CCCD QR:** [CccdQrScannerDialog.axaml.cs](file:///D:/out%20source/room-stay/Dialogs/CccdQrScannerDialog.axaml.cs) dùng `ZXing.Net` giải mã QR trên thẻ CCCD gắn chip.
- **Xuất ấn phẩm:** Sinh HTML chuẩn in A4 (tự gọi `window.print()`), file Word (`.doc` HTML-based) và file Excel `.csv` (UTF-8 BOM, có chống CSV Formula Injection trong `CsvCell`).

---

## 6. Đóng gói & Phát hành (`installer/` & `publish-exe.ps1`)
- [publish-exe.ps1](file:///D:/out%20source/room-stay/publish-exe.ps1): Build & publish bản `win-x64` ra `publish/win-x64/UniStayDesktop.exe`.
- [installer/build-release.ps1](file:///D:/out%20source/room-stay/installer/build-release.ps1): Đóng gói bản phát hành `.zip` và tạo `releases/update.json` kèm mã SHA-256.
- [installer/generate-license.ps1](file:///D:/out%20source/room-stay/installer/generate-license.ps1): Công cụ nội bộ sinh mã bản quyền HMAC khớp với `LicenseService`.

---

## 7. Checklist Review & Đề xuất Cải tiến Kỹ thuật

Các điểm nên ưu tiên xem xét khi review dự án trước khi phát hành thương mại diện rộng:

| Mức độ | Hạng mục | Hiện trạng | Đề xuất |
|---|---|---|---|
| **Cao (Bảo mật)** | Mật khẩu nhân viên | ✅ Đã nâng cấp ở Giai đoạn 1: PBKDF2-SHA256 (120.000 vòng, salt riêng), bỏ backdoor, tự migration DB cũ, chống brute-force | Hoàn thành (đã có Unit Test) |
| **Cao (Bảo mật)** | Khóa ký License | ✅ Đã nâng cấp ở Giai đoạn 1: ECDSA P-256 bất đối xứng (chỉ nhúng Public Key trong client, tách Private Key ra `installer/private/`) | Hoàn thành (đã có Unit Test) |
| **Trung bình (XAML)** | Cảnh báo biên dịch `AVLN3001` | ~36 file `.axaml` (Views/Dialogs) bị cảnh báo `AVLN3001` do thiếu parameterless constructor cho XAML previewer/runtime loader | Thêm constructor rỗng `public Xxx() : this(...)` hoặc `Design.IsDesignMode` nếu cần dùng Avalonia Previewer |
| **Trung bình (Hiệu năng)** | Compiled Bindings | Đa số `Views/` và `Dialogs/` vẫn dùng reflection binding mặc định của Avalonia 11 | Bật `x:DataType` + `x:CompileBindings="True"` dần (như đã làm ở `LegalFormsDialog`) để sẵn sàng nâng cấp lên Avalonia 12 |
| **Thấp (Build)** | Cảnh báo `MSB3277` & `CS0108` | `CS0108` tại `AddStaffDialog.IsActive` đã được sửa (`IsStaffActive`); còn `MSB3277` từ `WebView2.Wpf.dll` | Giữ theo dõi `MSB3277` khi nâng cấp WebView2 |

