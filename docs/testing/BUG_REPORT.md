# BÁO CÁO LỖI (BUG REPORT) — SỔ TRỌ (`UniStayDesktop` v1.1.0)

> **Ngày lập:** 22/12/2026 · **Tổng số lỗi phát hiện:** 10 (`1 S0`, `5 S1`, `3 S2`, `1 S3`) · **Trạng thái sau Phase 5 Regression:** **Đã sửa & xác minh 10/10 lỗi (`Fixed`)**.

---

### BUG-001: Dashboard hiển thị biểu đồ 6 tháng bằng hệ số giả & hard-code chi phí EVN / kỳ thiếu công-tơ

- **Module:** M03 — Dashboard Tổng quan · **Severity:** `S0 - Critical` · **Status:** **Fixed (Verified Phase 5)**
- **Root Cause & Fix:** Bỏ mảng hệ số giả `{ 0.82, 0.88, ... }` và chuỗi `"12/2026"`; [DashboardView.axaml.cs](file:///D:/out%20source/room-stay/Views/DashboardView.axaml.cs) nay tổng hợp 6 tháng thực tế từ `Invoices`, `MeterReadings`, `Expenses`.

### BUG-002: Chức năng "Scan công-tơ AI OCR" thực tế sinh chỉ số ngẫu nhiên

- **Module:** M11 — Công-tơ Điện/Nước · **Severity:** `S1 - High` · **Status:** **Fixed (Verified Phase 5)**
- **Root Cause & Fix:** Loại bỏ `new Random()` trong [MetersView.axaml.cs](file:///D:/out%20source/room-stay/Views/MetersView.axaml.cs); chuyển sang lấy chỉ số kỳ trước thực tế từ DB để người dùng đối chiếu ảnh và nhập tay chính xác.

### BUG-003: Chi tiết hóa đơn cũ bị tính sai theo đơn giá hiện tại & thiếu Hủy hóa đơn / bảng Payments

- **Module:** M12 — Hóa đơn & Thanh toán · **Severity:** `S1 - High` · **Status:** **Fixed (Verified Phase 5)**
- **Root Cause & Fix:** Migration `v3` thêm các cột snapshot phí (`WaterAmount`, `WifiAmount`, `TrashAmount`, `ParkingAmount`) vào `Invoices`, tạo bảng `Payments`, thêm `InvoiceStatus.Cancelled` và nút Huỷ hoá đơn trong Transaction ([InvoicesView.axaml.cs](file:///D:/out%20source/room-stay/Views/InvoicesView.axaml.cs), [InvoiceReceiptDialog.axaml.cs](file:///D:/out%20source/room-stay/Dialogs/InvoiceReceiptDialog.axaml.cs)). Verified qua `RegressionTests`.

### BUG-004: Quyết toán trả phòng xóa trắng nợ hóa đơn ngay cả khi tổng nợ > tiền cọc

- **Module:** M07 — Quyết toán trả phòng · **Severity:** `S1 - High` · **Status:** **Fixed (Verified Phase 5)**
- **Root Cause & Fix:** [CheckoutSettlementDialog.axaml.cs](file:///D:/out%20source/room-stay/Dialogs/CheckoutSettlementDialog.axaml.cs) xuất `AvailableDepositForDebt`; [RoomsView.axaml.cs](file:///D:/out%20source/room-stay/Views/RoomsView.axaml.cs) cấn trừ FIFO trong Transaction đúng giới hạn cọc khả dụng và ghi `Payment`, giữ lại phần nợ còn thiếu nếu nợ > cọc.

### BUG-005: Đặt cọc phòng Bảo trì/Đã thuê, Hợp đồng trùng phòng, Xóa phòng có khách & Hard-code SĐT in

- **Module:** M05, M08, M09 · **Severity:** `S1 - High` · **Status:** **Fixed (Verified Phase 5)**
- **Root Cause & Fix:** [OperationsView.axaml.cs](file:///D:/out%20source/room-stay/Views/OperationsView.axaml.cs) kiểm tra phòng tồn tại và chặn đặt cọc phòng `Maintenance`/`Occupied`; [ContractsView.axaml.cs](file:///D:/out%20source/room-stay/Views/ContractsView.axaml.cs) chặn hợp đồng trùng phòng, cập nhật `HasActiveContract` và lấy SĐT chủ nhà từ `StaffMembers`; [RoomsView.axaml.cs](file:///D:/out%20source/room-stay/Views/RoomsView.axaml.cs) chặn xóa phòng đang `Occupied` hoặc đã phát sinh lịch sử.

### BUG-006: Thiếu guard phân quyền `SessionService` ở thao tác ghi/xóa bên trong Views

- **Module:** M15 — Phân quyền · **Severity:** `S1 - High` · **Status:** **Fixed (Verified Phase 5)**
- **Root Cause & Fix:** Bổ sung `SessionService.EnsureActionAllowed` trên toàn bộ thao tác ghi/xóa ở `RoomsView`, `InvoicesView`, `TenantsView`, `ContractsView`, `OperationsView`, `ExpensesView`, `PropertiesView`. Verified qua `RegressionTests`.

### BUG-007: Không kiểm tra trùng CCCD khi thêm khách & Xóa mềm khách không giải phóng phòng

- **Module:** M06 — Khách thuê · **Severity:** `S2 - Medium` · **Status:** **Fixed (Verified Phase 5)**
- **Root Cause & Fix:** [AddTenantDialog.axaml.cs](file:///D:/out%20source/room-stay/Dialogs/AddTenantDialog.axaml.cs) kiểm tra trùng CCCD đang ở trong cùng cơ sở; [TenantsView.axaml.cs](file:///D:/out%20source/room-stay/Views/TenantsView.axaml.cs) tự giải phóng phòng về `Vacant` trong Transaction khi xóa mềm khách cuối cùng của phòng.

### BUG-008: Tạo hóa đơn hàng loạt bỏ qua điện bậc thang EVN & Thêm tầng nhanh hard-code giá/trùng tên

- **Module:** M05 & M12 · **Severity:** `S2 - Medium` · **Status:** **Fixed (Verified Phase 5)**
- **Root Cause & Fix:** Tạo [BillingCalculator.cs](file:///D:/out%20source/room-stay/Services/BillingCalculator.cs) tính đủ 6 bậc EVN và đơn giá cố định (verified qua `RegressionTests`); `RoomsView.BulkAdd_Click` kiểm tra trùng tên phòng và lấy giá thuê theo cơ sở.

### BUG-009: Thay đồng hồ / chỉ số mới < chỉ số cũ bị ép về 0 không cảnh báo

- **Module:** M11 — Công-tơ · **Severity:** `S2 - Medium` · **Status:** **Fixed (Verified Phase 5)**
- **Root Cause & Fix:** [ManualMeterDialog.axaml.cs](file:///D:/out%20source/room-stay/Dialogs/ManualMeterDialog.axaml.cs) cảnh báo rõ khi chỉ số mới < chỉ số cũ và yêu cầu xác nhận checkbox thay đồng hồ trước khi lưu.

### BUG-010: Thiếu thông báo lỗi inline ở form nhập nhanh

- **Module:** UI/UX (`ExpensesView`, `OperationsView`) · **Severity:** `S3 - Low` · **Status:** **Fixed (Verified Phase 5)**
- **Root Cause & Fix:** Bổ sung `ExpenseErrorText`, `MaintErrorText`, `BookErrorText` hiển thị thông báo tiếng Việt rõ ràng khi người dùng nhập thiếu hoặc sai định dạng.

