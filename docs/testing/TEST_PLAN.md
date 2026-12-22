# KẾ HOẠCH KIỂM THỬ TỔNG THỂ (MASTER TEST PLAN)
**Dự án:** Sổ Trọ (`UniStayDesktop`) · **Phiên bản:** `1.1.0`  
**Nền tảng:** `.NET 9.0` (`net9.0-windows`), Avalonia UI `11.2.3`, EF Core SQLite `9.0.8`, `System.IO.Ports 9.0.0`, WebView2, ZXing.Net  
**Vai trò thực hiện:** Senior QA Engineer & Test Architect  
**Ngày lập:** 22/12/2026  
**Trạng thái:** Phase 1 & Phase 2 (Khảo sát & Lập kế hoạch — **chưa chỉnh sửa code, chờ phê duyệt thực thi Phase 3**)

---

## 1. Mục tiêu và Nguyên tắc Kiểm thử

### 1.1. Mục tiêu
Đánh giá toàn diện chất lượng, độ chính xác nghiệp vụ, an toàn dữ liệu, bảo mật, hiệu năng và trải nghiệm người dùng của ứng dụng **Sổ Trọ (`UniStayDesktop`)** trước khi phát hành thương mại thông qua 10 loại kiểm thử:
1. Functional Testing (Chức năng)
2. UI/UX Testing (Giao diện & Trải nghiệm)
3. Business Logic Testing (Nghiệp vụ chuyên sâu)
4. Database Testing (Dữ liệu, Ràng buộc, Transaction, Migration)
5. Security Testing (Bảo mật, Phân quyền, PII, License, Auto-Update)
6. Performance Testing (Hiệu năng tải lớn)
7. Compatibility Testing (Windows, độ phân giải màn hình, thiết bị ngoại vi Zebra DS9308 COM/USB, WebView2)
8. Regression Testing (Hồi quy sau sửa lỗi)
9. Error Handling Testing (Xử lý lỗi & mất kết nối/mất điện/tệp hỏng)
10. Usability Testing (Khả năng sử dụng thực tế cho chủ trọ không chuyên CNTT)

### 1.2. Nguyên tắc bắt buộc
- **Không dùng database production/thật của người dùng** để thử nghiệm; mọi kiểm thử phá hủy/tải lớn phải chạy trên bản sao hoặc DB thử nghiệm biệt lập.
- **Không tự ý sửa code** trong quá trình lập kế hoạch hoặc thực thi kiểm thử (chỉ ghi nhận `BUG_REPORT.md` và `NEED CLARIFICATION`).
- **Không tạo kết luận PASS giả:** Mọi Test Case trong `TEST_CASES.md` khởi tạo ở trạng thái `NOT TESTED` và chỉ chuyển `PASS`/`FAIL`/`BLOCKED` khi có bằng chứng kiểm thử thực tế ở Phase 3.
- **Không tự suy diễn nghiệp vụ** khi tài liệu chưa quy định; các điểm mơ hồ phải gắn nhãn `NEED CLARIFICATION`.

---

## 2. Kết quả Khảo sát Kiến trúc & Danh mục Module (Phase 1)

> **Lưu ý kiến trúc thực tế:** Tài liệu ban đầu nêu MVVM (`CommunityToolkit.Mvvm`), nhưng khảo sát thực tế cho thấy `CommunityToolkit.Mvvm` đã được gỡ bỏ và toàn bộ **2 cửa sổ chính + 14 Views + 25 Dialogs** được triển khai theo mô hình **Code-behind trực tiếp** gọi `AppDbContext` và `Services/`.

### 2.1. Danh mục 16 Module & Màn hình cần kiểm thử
| Mã Module | Tên Module | Thành phần nguồn (`Views/` / `Dialogs/` / `Services/`) |
|---|---|---|
| **M01** | Đăng nhập, Phiên & Brute-force | `LoginWindow.axaml(.cs)`, `Services/PasswordHasher.cs`, `Services/SessionService.cs` |
| **M02** | Shell & Điều hướng đa cơ sở | `MainWindow.axaml(.cs)`, `Controls/DataGridFilterHelper.cs` |
| **M03** | Dashboard Tổng quan | `Views/DashboardView.axaml(.cs)`, `Controls/EChartWebView.cs`, `Controls/EChartHelper.cs` |
| **M04** | Quản lý Cơ sở | `Views/PropertiesView.axaml(.cs)`, `Dialogs/PropertyEditDialog.axaml(.cs)` |
| **M05** | Quản lý Phòng & Tài sản phòng | `Views/RoomsView.axaml(.cs)`, `Dialogs/AddRoomDialog.axaml(.cs)`, `Dialogs/RoomAssetsDialog.axaml(.cs)` |
| **M06** | Khách thuê, Người ở cùng & QR CCCD | `Views/TenantsView.axaml(.cs)`, `Dialogs/AddTenantDialog.axaml(.cs)`, `Dialogs/RoommatesDialog.axaml(.cs)`, `Dialogs/CccdQrScannerDialog.axaml(.cs)`, `Dialogs/BlacklistDialog.axaml(.cs)`, `Dialogs/TenantPaymentHistoryDialog.axaml(.cs)` |
| **M07** | Chuyển phòng & Quyết toán trả phòng | `Dialogs/TransferRoomDialog.axaml(.cs)`, `Dialogs/CheckoutSettlementDialog.axaml(.cs)` |
| **M08** | Hợp đồng thuê phòng | `Views/ContractsView.axaml(.cs)`, `Dialogs/CreateContractDialog.axaml(.cs)` |
| **M09** | Bảo trì & Đặt cọc giữ chỗ | `Views/OperationsView.axaml(.cs)` |
| **M10** | Thuê giờ / Qua đêm / Ngày & Minibar / Giao ca | `Views/HourlyStaysView.axaml(.cs)`, `Dialogs/HourlyCheckInDialog.axaml(.cs)`, `Dialogs/HourlyCheckoutDialog.axaml(.cs)`, `Dialogs/MotelPricingDialog.axaml(.cs)`, `Dialogs/MinibarDialog.axaml(.cs)`, `Dialogs/ShiftHandoverDialog.axaml(.cs)` |
| **M11** | Công-tơ Điện / Nước | `Views/MetersView.axaml(.cs)`, `Dialogs/ManualMeterDialog.axaml(.cs)` |
| **M12** | Hóa đơn, Thanh toán, VietQR & Đối soát | `Views/InvoicesView.axaml(.cs)`, `Dialogs/InvoiceReceiptDialog.axaml(.cs)`, `Dialogs/PartialPaymentDialog.axaml(.cs)`, `Dialogs/BankReconcileDialog.axaml(.cs)`, `Controls/VietQrHelper.cs`, `Controls/ClipboardImageHelper.cs` |
| **M13** | Thu – Chi & Sổ Doanh thu / Thuế | `Views/ExpensesView.axaml(.cs)`, `Views/RevenueView.axaml(.cs)` |
| **M14** | Cư trú, PCCC & Xuất biểu mẫu pháp lý | `Views/ComplianceView.axaml(.cs)`, `Dialogs/LegalFormsDialog.axaml(.cs)` |
| **M15** | Nhân viên, Phân quyền & AuditLog | `Views/StaffView.axaml(.cs)`, `Dialogs/AddStaffDialog.axaml(.cs)`, `Services/AuditService.cs`, `Services/SessionService.cs` |
| **M16** | Cài đặt, Database, Backup/Restore, Auto-Update & License | `Views/SettingsView.axaml(.cs)`, `Dialogs/LicenseDialog.axaml(.cs)`, `Dialogs/UpdateDialog.axaml(.cs)`, `Dialogs/ConfirmDialog.axaml(.cs)`, `Data/AppDbContext.cs`, `Data/DatabaseMigrator.cs`, `Services/AutoBackupService.cs`, `Services/AutoUpdateService.cs`, `Services/LicenseService.cs` |

---

## 3. Các Khu vực Rủi ro Cao (High-Risk Areas phát hiện qua Khảo sát Code)

Những khu vực sau cần được ưu tiên kiểm thử kỹ lưỡng ở Phase 3 vì khảo sát code cho thấy dấu hiệu thiếu validation, dữ liệu mô phỏng hoặc thiếu ràng buộc toàn vẹn:

1. **Rủi ro #1 — Số liệu giả / Hard-code trên Dashboard & Công-tơ (`S0/S1` tiềm ẩn):**
   - `Views/DashboardView.axaml.cs`: Chi phí EVN mặc định hard-code `_evnCost = 2450000`, kỳ kiểm tra thiếu công-tơ hard-code `"12/2026"`, và biểu đồ 6 tháng (`ElectricEChart`, `KwhEChart`, `RevenueEChart`) nhân theo mảng hệ số giả `{ 0.82, 0.88, 0.91, 0.86, 0.95, 1.0 }` thay vì truy vấn dữ liệu lịch sử thật từ DB.
   - `Views/MetersView.axaml.cs` (`PickImages_Click`): Chức năng tự nhận là *"AI OCR"* nhưng thực chất sinh số ngẫu nhiên (`Random.Next`) thay vì đọc số thật trên ảnh.
2. **Rủi ro #2 — Thiếu kiểm tra ràng buộc nghiệp vụ khi tạo Hợp đồng, Đặt cọc & Tạo phòng nhanh (`S1/S2`):**
   - `Views/OperationsView.axaml.cs` (`AddBooking_Click`): Nhập tên phòng tự do (`BookRoomBox`), không kiểm tra phòng có tồn tại hay đang `Maintenance`/`Occupied`; nút `MarkBookedDone_Click` chưa rõ có cập nhật trạng thái phòng hay không.
   - `Views/ContractsView.axaml.cs` (`CreateContract_Click`): Chưa kiểm tra trùng hợp đồng hiệu lực trên cùng 1 phòng, chưa cập nhật `Tenant.HasActiveContract`, mẫu in hợp đồng hard-code SĐT chủ nhà `"0911112119"`.
   - `Views/RoomsView.axaml.cs` (`BulkAdd_Click`): Tạo 4 phòng giá cứng `3,200,000đ` mà không kiểm tra trùng tên phòng khi thêm lặp.
3. **Rủi ro #3 — Tính nhất quán dữ liệu Hóa đơn / Thanh toán / Công nợ / Thuế (`S0/S1`):**
   - Không có bảng `Payments` riêng (chỉ cộng dồn `Invoice.PaidAmount`) và không có `InvoiceDetails` (chi tiết nước/wifi/rác/xe trên `InvoicesView` được tính ngược từ đơn giá *hiện tại* của `Property`, dẫn đến nguy cơ hiển thị sai chi tiết của hóa đơn kỳ cũ khi chủ nhà thay đổi bảng giá).
   - Chưa có chức năng **Hủy hóa đơn** hoặc **Điều chỉnh hóa đơn** theo chuẩn kế toán (`NEED CLARIFICATION`).
   - `Views/RevenueView.axaml.cs`: Mức thuế ước tính `(taxable - 500_000_000m) * 0.10m` và ngưỡng `500 triệu/năm` cần đối chiếu xác nhận quy tắc nghiệp vụ/thuế hộ kinh doanh (`NEED CLARIFICATION`).
4. **Rủi ro #4 — Phân quyền tầng Service chưa khép kín tại mọi màn hình (`S0/S1`):**
   - `SessionService.CanAccessPage` và `MainWindow.ApplyRolePermissions` đã chặn điều hướng Sidebar và lọc danh sách cơ sở ở `MainWindow`, nhưng nhiều nút bấm trong các `Views/` (ví dụ `PropertiesView.DeleteProperty_Click`, `InvoicesView`, `TenantsView`, `ExpensesView`) chưa gọi lại guard kiểm tra quyền & phạm vi `PropertyId` của `SessionService`.
5. **Rủi ro #5 — Ngoại lệ Cổng COM & Thiết bị phần cứng (`S1/S2`):**
   - Zebra DS9308 qua cổng COM (`AddTenantDialog` & `CccdQrScannerDialog`): Rủi ro xung đột cổng khi mở đồng thời 2 hộp thoại, rút cáp đột ngột khi đang mở cổng, tốc độ baud khác 9600, hoặc nhiều cổng COM (VD `COM1` hệ thống vs `COM15` máy quét).
6. **Rủi ro #6 — Hiệu năng với dữ liệu lớn (`S2`):**
   - Nhiều View đang gọi `.ToList()` toàn bộ bảng rồi mới lọc/phân trang trên bộ nhớ hoặc tạo `Bitmap` thumbnail đồng bộ trong `MetersView.LoadMeters()`. Cần đo thời gian phản hồi với **1.000+ phòng, 5.000 khách thuê, 10.000 hóa đơn**.
7. **Rủi ro #7 — Điểm `NEED CLARIFICATION` cần chủ sản phẩm xác nhận:**
   - Quy trình & quyền được phép **Hủy / Điều chỉnh hóa đơn** đã phát hành hoặc đã thu tiền.
   - Quy định xử lý khi khách **trả phòng còn công nợ** (chặn trả phòng hay cho phép trả phòng và giữ nợ).
   - Quy tắc tính tiền khi **thay đồng hồ / reset công-tơ** (chỉ số mới < chỉ số cũ hiện đang bị clamp về `0` trong `MeterReading.Consumption`).
   - Công thức tính **Thuế hộ kinh doanh** trong `RevenueView` (ngưỡng 500 triệu & thuế suất 10% áp dụng trên toàn bộ hay phần vượt ngưỡng).
   - Cách xử lý khi **tính năng AI OCR công-tơ** chưa tích hợp mô hình OCR thật.

---

## 4. Chiến lược & Môi trường Kiểm thử

- **Môi trường thử nghiệm biệt lập:** Toàn bộ kiểm thử thực thi (Phase 3) bắt buộc chạy trên bản sao/thư mục DB thử nghiệm riêng (tuyệt đối không chạy test phá hủy hay sinh 10.000 hóa đơn lên DB cá nhân `%LocalAppData%\SoTro\Data\unistay.db` của người dùng).
- **Công cụ kiểm thử:**
  1. Kiểm thử giao diện & thao tác thực tế trực tiếp trên ứng dụng Windows (`UniStayDesktop.exe` bản Release).
  2. Bộ Automated Test xUnit (`tests/UniStayDesktop.Tests/`) cho hồi quy, bảo mật, DB migration, backup/restore và tính tiền.
  3. Harness đo hiệu năng riêng cho bộ dữ liệu `100 / 500 / 1.000` phòng, `5.000` khách thuê, `10.000` hóa đơn.
- **Phân loại mức độ lỗi:** `S0 - Critical` | `S1 - High` | `S2 - Medium` | `S3 - Low` | `S4 - Cosmetic`.
- **Trạng thái đánh giá:** `PASS` | `FAIL` | `BLOCKED` | `NOT TESTED` | `NEED CLARIFICATION`.

---

## 5. Tiêu chí Vào / Ra (Entry & Exit Criteria)

- **Entry Criteria (Vào Phase 3):**
  - `TEST_PLAN.md` và `TEST_CASES.md` được chủ sản phẩm phê duyệt.
  - Ứng dụng build thành công (`0 Error`) ở cấu hình Release và có môi trường DB thử nghiệm biệt lập.
- **Exit Criteria (Hoàn tất QA):**
  - 100% Test Case P0/S0 và các luồng nghiệp vụ trọng yếu được thực thi (không để `NOT TESTED` cho luồng cốt lõi).
  - Không còn lỗi `S0 - Critical` chưa xử lý hoặc chưa được phê duyệt ngoại lệ.
  - Toàn bộ bộ báo cáo tại `docs/testing/` hoàn thiện đầy đủ bằng chứng thực tế (`BUG_REPORT.md`, `TEST_EXECUTION_REPORT.md`, `UI_UX_REVIEW.md`, `SECURITY_TEST_REPORT.md`, `PERFORMANCE_TEST_REPORT.md`, `REGRESSION_TEST_REPORT.md`).

