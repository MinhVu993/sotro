# SOURCE_CODE_AUDIT — Báo cáo Kiểm toán Mã nguồn Sổ Trọ (`UniStayDesktop`)

> **Ngày kiểm toán:** 22/12/2026  
> **Phiên bản ứng dụng:** `1.1.0` (`UniStayDesktop.csproj`)  
> **Tài liệu đối chiếu:** `APP_DOCUMENTATION.md` & `APP_DOCUMENTATION_UPGRADE_PLAN1.md`  
> **Trạng thái Giai đoạn 0:** Chỉ kiểm toán và ghi nhận baseline, **chưa chỉnh sửa mã nguồn ứng dụng**.

---

## 1. Baseline Môi trường, Dependency & Build

### 1.1. Môi trường & Package thực tế
- **SDK cài đặt trên máy:** `9.0.305` (`C:\Program Files\dotnet\sdk`) — **Chưa có .NET 10 SDK**.
- **TargetFramework (`UniStayDesktop.csproj`):** `net9.0-windows`, `UseWindowsForms=true`, `Nullable=enable`, `ImplicitUsings=enable`, `BuiltInComInteropSupport=true`.
- **NuGet Packages thực tế:**
  - `Avalonia` `11.2.3`, `Avalonia.Desktop` `11.2.3`, `Avalonia.Themes.Fluent` `11.2.3`, `Avalonia.Controls.DataGrid` `11.2.3`
  - `CommunityToolkit.Mvvm` `8.4.2` *(tham chiếu nhưng **không được sử dụng** ở bất kỳ file nào — 0 tham chiếu trong toàn bộ mã nguồn)*
  - `Microsoft.EntityFrameworkCore.Sqlite` `9.0.8`
  - `Microsoft.Web.WebView2` `1.0.2903.40`
  - `ZXing.Net` `0.16.11` + `ZXing.Net.Bindings.Windows.Compatibility` `0.16.17`
- **Đánh giá nâng cấp .NET 10 LTS:** Chưa thể nâng cấp ngay vì môi trường build hiện chỉ có SDK `9.0.305`, đồng thời cần kiểm tra tương thích của `Avalonia 11.2.3`, `EF Core 9.0.8`, `WebView2` và `ZXing.Net` trước khi quyết định.

### 1.2. Kết quả Baseline Build & Test
- **Lệnh build:** `dotnet build UniStayDesktop.csproj --no-restore -v minimal`
- **Kết quả:** **Thành công — 0 Error, 38 Warning** (thời gian `8.12s`):
  - **1× `MSB3277`:** Xung đột phiên bản `WindowsBase` (`4.0.0.0` từ `Microsoft.NETCore.App.Ref` vs `5.0.0.0` từ `Microsoft.Web.WebView2.Wpf.dll`).
  - **1× `CS0108`:** `Dialogs/AddStaffDialog.axaml.cs:18` — `AddStaffDialog.IsActive` che khuất `WindowBase.IsActive`.
  - **36× `AVLN3001`:** Các file `.axaml` (`MainWindow`, 13/14 `Views/` trừ `StaffView`, và 22/25 `Dialogs/`) không có public parameterless constructor nên không thể nạp qua XAML runtime loader / previewer.
- **Test hiện có:** **Không có** project kiểm thử nào (0 Unit Test, 0 Integration Test, 0 UI Test).

---

## 2. Bảng Đối chiếu Tài liệu vs Mã nguồn Thực tế

| Hạng mục | Tài liệu mô tả (`APP_DOCUMENTATION.md`) | Hiện trạng code thực tế | Sai khác | Mức độ | Đề xuất |
|---|---|---|---|---|---|
| **Tech Stack / MVVM** | `CommunityToolkit.Mvvm` (`8.4.2`) hỗ trợ MVVM | Có trong `.csproj`, **0 sử dụng**; toàn bộ 14 Views + 25 Dialogs viết code-behind thuần | Tài liệu nêu dùng MVVM nhưng thực tế 100% code-behind | P2 | Cập nhật tài liệu đúng thực tế; tách logic nghiệp vụ ra `Services/` trước, chưa cần viết lại MVVM hàng loạt |
| **Số lượng Views** | 14 màn hình nghiệp vụ (`Views/`) | Đúng **14** file `.axaml` trong `Views/`, tất cả được điều hướng từ `MainWindow.NavigateTo` | Khớp | — | Giữ nguyên |
| **Số lượng Dialogs** | Ghi tiêu đề **"24 Hộp thoại"** | Thực tế có **25** file `.axaml` trong `Dialogs/` (danh sách liệt kê cũng có 25 tên) | Sai số đếm (24 vs 25) | P3 | Sửa tài liệu thành 25 Dialogs |
| **Số lượng bảng DB** | 19 bảng (`DbSet` trong `AppDbContext`) | Đúng **19** `DbSet` trong `Data/AppDbContext.cs` | Khớp | — | Đánh giá bổ sung `SchemaVersions`, `Payments`, `BackupHistory` ở Giai đoạn 2 |
| **Vị trí SQLite DB** | `unistay.db` tại `AppDomain.CurrentDomain.BaseDirectory` | Xác nhận tại `Data/AppDbContext.cs:32` | Khớp tài liệu nhưng **rủi ro cao** nếu cài vào `Program Files` (không có quyền ghi) | **P0** | Chuyển sang `%LocalAppData%\SoTro\Data\unistay.db` kèm quy trình di chuyển an toàn & fallback |
| **Migration DB** | `EnsureCreated()` + Safe Schema Migration (`TryExec`) | `DbSeeder.Initialize()` chạy ~50 lệnh `TryExec` nuốt toàn bộ exception (`catch {}`), không có bảng version schema, không backup trước migration | Thiếu quản lý phiên bản & không kiểm soát lỗi migration | **P0** | Thêm bảng `SchemaVersions`, migration tuần tự idempotent trong transaction, tự backup trước migration |
| **Seeding dữ liệu mẫu** | Không nêu rõ hành vi seed | `DbSeeder.Initialize()` tự bơm dữ liệu giả (2 cơ sở, 10 phòng, 6 khách, 5 hóa đơn, 2 nhân viên mật khẩu `12345678`) nếu DB trống | Rủi ro dữ liệu giả lẫn vào bản thương mại | P1 | Tách rõ chế độ khởi tạo sạch vs dữ liệu demo; bỏ mật khẩu mặc định hard-code |
| **Mật khẩu nhân viên** | Ghi chú là rủi ro plain-text | Xác nhận plain-text ở `Entities.cs:204`, `LoginWindow.axaml.cs:74`, `SettingsView.axaml.cs:299`, `AddStaffDialog.axaml.cs:37` (hiển thị thẳng mật khẩu cũ trên UI!) | Xác nhận rủi ro bảo mật nghiêm trọng | **P0** | Hash bằng PBKDF2 (`Rfc2898DeriveBytes` SHA-256, >= 100k–600k iterations, salt riêng, có prefix version) + migration an toàn cho DB cũ |
| **Backdoor đăng nhập** | Không mô tả trong tài liệu | `LoginWindow.axaml.cs:84`: `else if (phone != "0911112119" \|\| pass != "12345678")` cho phép đăng nhập quyền `Quản lý` kể cả khi tài khoản không có trong DB | Lỗ hổng bảo mật nghiêm trọng không được ghi nhận | **P0** | Loại bỏ hoàn toàn tài khoản hard-code; chỉ xác thực từ DB |
| **Lộ thông tin tài khoản & Brute-force** | Không mô tả | `LoginWindow.axaml.cs:76` báo riêng `"Mật khẩu chưa đúng."` vs `"SĐT hoặc mật khẩu chưa đúng."`; không giới hạn số lần sai; không khóa tạm thời; không ghi log đăng nhập sai hoặc đăng xuất | Thiếu kiểm soát xác thực & phiên | **P0** | Thống nhất thông báo lỗi chung, giới hạn số lần sai + khóa tạm thời, ghi AuditLog đăng nhập sai & đăng xuất |
| **License (`VendorSecret`)** | Ghi chú là rủi ro HMAC secret nằm trong client | Xác nhận `LicenseService.cs:29` chứa `VendorSecret = "SoTro-Commercial-Edition-2026-SecretKey-v1"`; chữ ký chỉ 8 ký tự hex (32-bit); `ActivateLicense` ghi **full license key** vào `AuditLogs` (line 125); `IsValid` **không được kiểm tra chặn** khi hết hạn | Rủi ro bảo mật + lộ key trong log + chưa thực thi kiểm tra | **P0** | Chuyển sang chữ ký bất đối xứng (ECDSA P-256 / RSA / Ed25519), chỉ nhúng Public Key trong app, ẩn/mask key trong AuditLog, tách tool sinh key |
| **Vai trò nhân viên (RBAC)** | Tài liệu ghi 4 vai trò: `Chủ nhà`, `Quản lý`, `Kế toán`, `Vận hành` | `AddStaffDialog.axaml.cs:56` chỉ có **3 vai trò** (`Quản lý`, `Kế toán`, `Vận hành`); `MainWindow.ApplyRolePermissions` chỉ ẩn nút Sidebar trên UI | Sai lệch số vai trò; phân quyền chỉ ở tầng UI, không kiểm tra tầng nghiệp vụ | **P0/P1** | Thống nhất ma trận quyền 4 vai trò và thực thi kiểm tra quyền ở tầng Service/Data |
| **Phân quyền đa cơ sở** | `StaffMember.AssignedProperties` giới hạn phạm vi cơ sở | `MainWindow.LoadProperties()` (line 213) tải **TẤT CẢ** `db.Properties`, không lọc theo `AssignedProperties`! | Chức năng phân quyền theo cơ sở **chưa hoạt động thực tế** | **P0** | Lọc danh sách cơ sở theo `AssignedProperties` của phiên đăng nhập và chặn truy vấn chéo cơ sở |
| **Backup thủ công & tự động** | Mô tả dùng SQLite Online Backup API | `AutoBackupService.cs` có dùng `BackupDatabase`, **nhưng** `SettingsView.BackupDb_Click` (line 369) dùng `File.Copy` trực tiếp (dễ hỏng DB khi đang mở); cả 2 không kiểm tra `PRAGMA integrity_check` và không có dung lượng đĩa | Không đồng nhất & rủi ro hỏng file backup thủ công | **P0** | Chuẩn hóa toàn bộ Backup qua `AutoBackupService` (Online Backup API + integrity check + kiểm tra dung lượng đĩa + tên file có version) |
| **Restore DB** | Mô tả có khôi phục SQLite | `SettingsView.RestoreDb_Click` (line 318) gọi `File.Copy` đè thẳng lên `unistay.db` **không** tạo bản dự phòng trước, **không** kiểm tra file SQLite hợp lệ/integrity, **không** ghi AuditLog | Rủi ro mất trắng dữ liệu nếu chọn nhầm file hỏng | **P0** | Bổ sung quy trình Restore an toàn: xác thực quyền → kiểm tra SQLite & integrity → backup bản hiện tại → khôi phục → mở kiểm tra → ghi AuditLog |
| **Auto-Update** | Kiểm tra SHA-256, giữ lại `.db` khi update | `AutoUpdateService.cs`: cho phép `http://` không mã hóa; **bỏ qua** SHA-256 nếu manifest để trống; không xác minh chữ ký số nhà phát hành; không backup DB trước update; không có rollback nếu ghi đè lỗi giữa chừng; không xóa script `.ps1` tạm; lưu config ở `UniStayDesktop` (lệch với thư mục `SoTro` của License/Backup) | Thiếu xác thực nguồn, thiếu rollback & thiếu đồng bộ thư mục config | **P0/P1** | Bắt buộc HTTPS cho nguồn Internet, xác minh chữ ký manifest/gói, bắt buộc SHA-256, backup DB trước update, staging + rollback khi lỗi |
| **Transaction tài chính** | Upgrade Plan yêu cầu đảm bảo nhất quán dữ liệu | **0 lần gọi `BeginTransaction`** trong toàn bộ mã nguồn (tạo hóa đơn, thu tiền, chuyển phòng, quyết toán, đối soát sao kê) | Nguy cơ lệch dữ liệu khi lỗi giữa chừng hoặc mất điện | **P1** | Bọc các thao tác đa bảng (thu tiền, chuyển phòng, trả phòng, đối soát) trong `BeginTransaction` |
| **Chi tiết hóa đơn lịch sử** | Hóa đơn lưu tổng tiền phòng, điện, phí khác | `InvoicesView.axaml.cs:54-79` dùng đơn giá **hiện tại** của `Property` để suy ngược tiền nước/wifi/rác/xe cho hóa đơn cũ; `Invoice` không có bảng `Payments` lưu từng lần thu | Đổi giá dịch vụ sẽ làm hiển thị sai chi tiết hóa đơn cũ; mất lịch sử thu nhiều lần | **P1** | Lưu snapshot phí / bảng `Payments` khi thu tiền nhiều lần |
| **AuditLog & Dữ liệu cá nhân (PII)** | Ghi nhật ký thao tác, không lộ PII | 33 điểm gọi `AuditService.Log`, nhưng **thiếu**: đăng xuất, đăng nhập sai, tạo/sửa khách thuê, tạo/sửa hợp đồng, tạo/sửa hóa đơn, ghi nhận thanh toán, backup/restore thủ công, reset DB. Đồng thời đang ghi **CCCD, SĐT, full License Key** vào `AuditLogs` | Thiếu sự kiện quan trọng & rò rỉ dữ liệu nhạy cảm vào log | **P0/P1** | Bổ sung đủ sự kiện AuditLog, mask/loại bỏ CCCD, SĐT, license key khỏi log |
| **Xuất CSV AuditLog** | Tài liệu ghi có chống CSV Formula Injection (`CsvCell`) | `LegalFormsDialog.axaml.cs` có `CsvCell`, nhưng `StaffView.ExportAudit_Click` (line 93) nối chuỗi CSV thô không escape `=`, `+`, `-`, `@` hay dấu ngoặc kép | Lỗ hổng CSV Formula Injection tại `StaffView` | **P1** | Dùng chung helper `CsvCell` an toàn cho mọi chức năng xuất CSV |
| **Tính năng chưa hoàn thiện / ẩn** | Không mô tả trong tài liệu | 1) `SettingsView.SaveIoT_Click` (line 277) là **placeholder** rỗng.<br>2) `MainWindow.MainWindow_KeyDown` có phím tắt ẩn `Ctrl+Shift+S` chụp 13 ảnh marketing ra Desktop.<br>3) `SettingsView.ResetEmptyDb_Click` quên xóa 8 bảng (`HourlyStays`, `MinibarItems`, `ShiftHandovers`, `RoomAssets`, `SafetyChecks`, `PriceHistories`, `AuditLogs`, `BlacklistedGuests`). | Chức năng placeholder và phím tắt debug còn sót trong bản phát hành | P2 | Ẩn/đánh dấu rõ tab IoT, tắt phím tắt marketing ở Release, hoàn thiện `ResetEmptyDb` có backup trước |
| **Script đóng gói** | Ghi `publish-exe.ps1` xuất ra `publish/win-x64` | Thực tế `publish-exe.ps1` xuất ra `publish\UniStayDesktop-win-x64`; `installer/build-release.ps1` vẫn để mặc định `$Version = "1.0.0"` trong khi `.csproj` là `1.1.0` | Lệch đường dẫn & version mặc định | P2 | Đồng bộ version và đường dẫn publish trong script & tài liệu |
| **Typography & UI/UX** | Font Mono toàn cục (`JetBrains Mono`) | Xác nhận trong `App.axaml:24-37` áp `JetBrains Mono` cho toàn bộ `Window`, `TextBlock`, `TextBox`, `Button`, `ComboBox`, `CalendarDatePicker` | Văn bản tiếng Việt dài dùng font Mono kém dễ đọc hơn sans-serif | P2 | Đánh giá ở Giai đoạn 6: dùng Segoe UI / sans-serif cho văn bản chung, giữ Mono cho mã phòng/số liệu/công-tơ |

---

## 3. Tổng hợp Rủi ro theo Mức độ Ưu tiên

### 🔴 P0 — Bắt buộc xử lý trước khi phát hành thương mại
1. **Mật khẩu plain-text + Backdoor đăng nhập (`0911112119` / `12345678`) + Lộ mật khẩu cũ trên `AddStaffDialog` + Không giới hạn brute-force / enumeration.**
2. **Nhúng `VendorSecret` (HMAC) ngay trong client `LicenseService.cs` + Ghi full license key vào `AuditLogs` + Không thực thi kiểm tra bản quyền.**
3. **Phân quyền đa cơ sở (`AssignedProperties`) chưa được thực thi** (mọi nhân viên thấy và sửa được tất cả cơ sở) và **phân quyền vai trò chỉ ẩn nút UI**.
4. **Database đặt trong thư mục cài đặt (`AppDomain.CurrentDomain.BaseDirectory`)**, không có `SchemaVersions`, migration nuốt lỗi (`TryExec`), không backup trước migration.
5. **Backup thủ công dùng `File.Copy` trực tiếp & Restore ghi đè thẳng không kiểm tra integrity, không backup dự phòng trước khi ghi đè.**
6. **Dữ liệu cá nhân (CCCD, SĐT, địa chỉ, ảnh) lưu plain-text không kiểm soát truy cập & bị ghi vào `AuditLogs`.**
7. **Auto-Update cho phép `http://`, bỏ qua SHA-256 nếu rỗng, không xác minh chữ ký nhà phát hành, không backup DB trước update và không có rollback.**

### 🟠 P1 — Ưu tiên cao cho ổn định nghiệp vụ & kiểm thử
1. **Thiếu hoàn toàn Automated Tests** (0 Unit/Integration/Security Test).
2. **Không dùng Database Transaction** (`BeginTransaction` = 0) cho các luồng tài chính và chuyển/trả phòng.
3. **Thiếu bảng `Payments` / snapshot chi tiết hóa đơn** (sửa đơn giá làm sai hiển thị breakdown hóa đơn cũ).
4. **Thiếu nhiều sự kiện AuditLog quan trọng** (hóa đơn, thanh toán, hợp đồng, khách thuê, đăng xuất, đăng nhập sai, backup/restore).
5. **CSV Formula Injection** ở `StaffView.ExportAudit_Click`.
6. **Xác minh pháp lý các biểu mẫu Công an** (`Mẫu 01b`, `Mẫu 08`, `Mẫu 02`, `Mẫu NA17`) và loại bỏ khẳng định "chuẩn Công an" nếu chưa có xác minh pháp lý chính thức.
7. **Cơ chế Seeding dữ liệu mẫu** cần tách khỏi luồng khởi tạo sạch cho khách hàng mới.

### 🟡 P2 — Cải thiện kỹ thuật, UI/UX & đóng gói
1. Dọn 38 cảnh báo build (`AVLN3001`, `CS0108`, `MSB3277`) và bỏ package thừa `CommunityToolkit.Mvvm` (hoặc dùng đúng mục đích).
2. Xử lý tab Smart Meter / IoT placeholder, tắt phím tắt chụp ảnh marketing (`Ctrl+Shift+S`) ở bản Release, sửa `ResetEmptyDb_Click`.
3. Rà soát UI/UX (Typography sans-serif vs Mono, Dashboard, Sơ đồ phòng, Empty/Loading/Error states).
4. Đồng bộ thư mục config (`%LocalAppData%\SoTro` thống nhất thay vì tách `SoTro` và `UniStayDesktop`), đồng bộ `publish-exe.ps1` và `installer/build-release.ps1`.

### 🔵 P3 — Định hướng tương lai (chưa triển khai)
- Đánh giá nâng cấp `.NET 10 LTS` khi đã cài SDK và kiểm thử tương thích dependency.
- Các tính năng mở rộng (OCR công-tơ, đối soát tự động, Cloud Sync...) chỉ triển khai khi có phê duyệt riêng.

---

## 4. Các Quyết định cần Chủ sản phẩm Xác nhận trước khi Sửa Code

1. **Chính sách License khi hết hạn dùng thử 15 ngày:** Nên chuyển sang chế độ chỉ đọc (read-only), khóa tạo mới dữ liệu, hay chỉ hiển thị nhắc kích hoạt? Có giữ hỗ trợ key đa máy (`ALL-MACHINES`) không?
2. **Phân quyền 4 vai trò (`Chủ nhà`, `Quản lý`, `Kế toán`, `Vận hành`):** Xác nhận ma trận quyền chi tiết theo Mục 7.1 của Upgrade Plan (hiện code mới có 3 vai trò, gộp `Chủ nhà` vào `Quản lý`).
3. **Vị trí lưu Database mặc định:** Chuyển sang `%LocalAppData%\SoTro\Data\unistay.db` (tự động sao chép an toàn từ `unistay.db` cũ cạnh `.exe` nếu phát hiện có sẵn) — xác nhận có cần dùng `%ProgramData%` cho nhiều tài khoản Windows trên cùng máy không?
4. **Mã hóa dữ liệu cá nhân (CCCD / SĐT):** Mức độ bảo vệ mong muốn — mã hóa cột nhạy cảm bằng Windows DPAPI (ràng buộc theo user/máy Windows, cần lưu ý khi khôi phục backup sang máy khác) hay mã hóa bằng khóa dẫn xuất kết hợp cơ chế sao lưu có mật khẩu?
5. **Nâng cấp .NET 10 LTS:** Giữ nguyên `.NET 9.0` cho các giai đoạn P0/P1 trước hay ưu tiên cài SDK .NET 10 và nâng cấp ngay?

