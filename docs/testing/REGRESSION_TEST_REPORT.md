# BÁO CÁO KIỂM THỬ HỒI QUY (`REGRESSION_TEST_REPORT.md`)

> **Cập nhật Phase 5:** 22/12/2026 · **Trạng thái:** **34/34 Automated Tests PASSED** · Đã xác minh sửa toàn bộ **10/10 lỗi** (`BUG-001` → `BUG-010`).

---

## 1. Kết quả Bộ Kiểm thử Hồi quy Tự động (`UniStayDesktop.Tests` — Release)
- **Lệnh thực thi:** `dotnet test tests\UniStayDesktop.Tests\UniStayDesktop.Tests.csproj -c Release --logger "console;verbosity=normal"`
- **Tổng số test:** `34` · **Passed:** `34` · **Failed:** `0` · **Skipped:** `0` · **Thời gian:** `1.81s`

| File Test | Số test | Kết quả | Chi tiết hồi quy |
|---|---|---|---|
| `SecurityTests.cs` | 15 | **15/15 PASS** | PBKDF2-SHA256, ECDSA P-256 License, Brute-force lockout, 4-role RBAC, Property scoping, PII masking, CSV Injection |
| `DatabaseAndBackupTests.cs` | 6 | **6/6 PASS** | Migration vị trí DB, Migration `v0 → v3` idempotent, hash mật khẩu cũ, Backup/Restore round-trip & từ chối file hỏng/schema mới hơn |
| `AutoUpdateAndBusinessTests.cs` | 8 | **8/8 PASS** | Chặn HTTP update, bắt buộc SHA-256, ECDSA manifest signature, tính tiền thuê giờ/qua đêm/phụ thu, công nợ, công-tơ, giao ca |
| `RegressionTests.cs` | 5 | **5/5 PASS** | `BillingCalculator` EVN 6 bậc, `InvoiceStatus.Cancelled`, `HasFeeSnapshot`, `SessionService.EnsureActionAllowed`, Migration `v3` (`Payments` + Snapshot columns) |

---

## 2. Xác minh Sửa từng Lỗi (`BUG-001` → `BUG-010`)

| Bug ID | Mức độ | Trạng thái | Biện pháp đã áp dụng & Kiểm chứng |
|---|---|---|---|
| **BUG-001** | S0 | **Fixed** | `DashboardView.axaml.cs` tổng hợp 6 tháng thực tế từ `Invoices`, `MeterReadings`, `Expenses`; kỳ thiếu công-tơ lấy `DateTime.Today.ToString("MM/yyyy")`; bỏ hoàn toàn hệ số giả. |
| **BUG-002** | S1 | **Fixed** | `MetersView.axaml.cs` xóa bỏ `new Random()`, lấy chỉ số kỳ trước thực tế từ DB để người dùng đối chiếu ảnh và nhập tay. |
| **BUG-003** | S1 | **Fixed** | Migration `v3` bổ sung snapshot phí (`WaterAmount`, `WifiAmount`, `TrashAmount`, `ParkingAmount`), bảng `Payments`, trạng thái `InvoiceStatus.Cancelled` + nút Huỷ hoá đơn trong Transaction (verified bởi `RegressionTests`). |
| **BUG-004** | S1 | **Fixed** | `RoomsView.SetVacant_Click` kết hợp `CheckoutSettlementDialog.AvailableDepositForDebt` chỉ cấn trừ nợ FIFO trong phạm vi tiền cọc khả dụng và ghi `Payment` trong Transaction. |
| **BUG-005** | S1 | **Fixed** | `OperationsView` chặn đặt cọc phòng Bảo trì/Đã thuê/không tồn tại; `ContractsView` chặn hợp đồng trùng phòng, cập nhật `HasActiveContract`, đọc SĐT chủ nhà từ DB; `RoomsView` chặn xoá phòng đang ở hoặc đã có lịch sử. |
| **BUG-006** | S1 | **Fixed** | Bổ sung `SessionService.EnsureActionAllowed` cho toàn bộ thao tác ghi/xoá ở `RoomsView`, `InvoicesView`, `TenantsView`, `ContractsView`, `OperationsView`, `ExpensesView`, `PropertiesView` (verified bởi `RegressionTests`). |
| **BUG-007** | S2 | **Fixed** | `AddTenantDialog` kiểm tra trùng CCCD đang ở trong cùng cơ sở; `TenantsView.DeleteTenant_Click` tự giải phóng phòng về `Vacant` trong Transaction nếu không còn khách nào khác. |
| **BUG-008** | S2 | **Fixed** | `BillingCalculator.cs` tính đủ 6 bậc EVN khi bật chế độ bậc thang (verified bởi `RegressionTests`); `RoomsView.BulkAdd_Click` kiểm tra trùng tên phòng và dùng giá thuê hiện hữu của cơ sở. |
| **BUG-009** | S2 | **Fixed** | `ManualMeterDialog` cảnh báo khi chỉ số mới < cũ và hỗ trợ checkbox xác nhận thay đồng hồ / reset chỉ số. |
| **BUG-010** | S3 | **Fixed** | `ExpensesView` và `OperationsView` hiển thị thông báo lỗi inline tiếng Việt rõ ràng khi thiếu/sai dữ liệu. |

