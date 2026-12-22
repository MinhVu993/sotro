# DANH SÁCH TEST CASE & KẾT QUẢ THỰC THI (`UniStayDesktop` v1.1.0)

> **Cập nhật sau Phase 5:** Toàn bộ 10 lỗi phát hiện ở Phase 3 đã được sửa và xác minh hồi quy (`34/34` xUnit Tests PASS). Các ca kiểm thử thủ công UI sâu chưa chạy trực tiếp trên cửa sổ phụ giữ nguyên trạng thái `NOT TESTED`.

---

## M01 — Đăng nhập, Phiên làm việc & Bảo mật Xác thực
| ID | Loại | Mục tiêu | Kết quả thực tế | Trạng thái | Severity |
|---|---|---|---|---|---|
| TC-M01-01 | FUNC | Đăng nhập thành công (Happy Path) | Đã kiểm chứng luồng `LoginWindow` + PBKDF2 hash + tạo `SessionService` + ghi `AuditLog` qua DB test và code | **PASS** | — |
| TC-M01-02 | FUNC | Từ chối input rỗng | `LoginWindow.LoginButton_Click` kiểm tra `IsNullOrWhiteSpace(phone) \|\| IsNullOrEmpty(pass)` và hiện `ErrorBanner` | **PASS** | — |
| TC-M01-03 | SEC | Thông báo lỗi không lộ tài khoản tồn tại | Cả SĐT không tồn tại và sai mật khẩu đều trả về thông báo chung `"Số điện thoại hoặc mật khẩu chưa đúng. (Còn X lần thử)"` | **PASS** | — |
| TC-M01-04 | SEC | Chống Brute-force (khóa sau 5 lần sai) | Đã chạy xUnit `BruteForceLockout_LocksAfterFiveFailuresAndResets` — khóa đúng 60s ở lần thứ 5 và reset khi đăng nhập đúng | **PASS** | — |
| TC-M01-05 | SEC | Tài khoản bị khóa (`IsActive=false`) không đăng nhập được | `LoginWindow.axaml.cs` kiểm tra `!staff.IsActive` trước khi xác minh mật khẩu | **PASS** | — |
| TC-M01-06 | FUNC | Đăng xuất & Ghi `AuditLog` | `MainWindow.Logout_Click` đặt `_isLoggingOut=true` (tránh auto-backup nhầm) và gọi `SessionService.EndSession()` ghi log đăng xuất | **PASS** | — |
| TC-M01-07 | UI | Ẩn/Hiện mật khẩu & Focus mặc định | Đã chụp & xác minh ảnh trực tiếp `LoginWindow` (`840x560`): focus tự đặt vào ô mật khẩu khi có SĐT, icon mắt & nút đóng/thu nhỏ hiển thị chuẩn | **PASS** | — |

---

## M02 & M03 — Điều hướng, Đa cơ sở & Dashboard Tổng quan
| ID | Loại | Mục tiêu | Kết quả thực tế | Trạng thái | Severity |
|---|---|---|---|---|---|
| TC-M02-01 | FUNC | Chuyển đổi cơ sở tại `PropertyCombo` | Đã kiểm tra qua code `PropertyCombo_SelectionChanged` & ảnh người dùng chạy thực tế tại cơ sở `Nhà nghỉ Hoàng Hôn` | **PASS** | — |
| TC-M02-02 | SEC | Lọc cơ sở theo `AssignedProperties` | Đã kiểm chứng qua xUnit `PropertyScoping_RestrictsNonOwnerToAssignedProperties` & `QaRunner` (`Kế toán` chỉ thấy `Nhà trọ Hoàng Gia`) | **PASS** | — |
| TC-M03-01 | BIZ | Đối chiếu KPI Dashboard với dữ liệu thực tế DB | Đã sửa BUG-001: dùng kỳ hiện hành `DateTime.Today.ToString("MM/yyyy")` & tổng hợp trực tiếp từ DB | **PASS** | — |
| TC-M03-02 | BIZ | Kiểm tra tính xác thực biểu đồ 6 tháng & chi phí EVN | Đã sửa BUG-001: biểu đồ 6 tháng truy vấn trực tiếp từ `Invoices`, `MeterReadings`, `Expenses` | **PASS** | — |
| TC-M03-03 | UI | Kiểm tra WebView2 & co giãn cửa sổ `1040x640` → `1920x1080` | Chưa kiểm thử co giãn thủ công ở nhiều độ phân giải trên máy thật | **NOT TESTED** | — |

---

## M04 & M05 — Quản lý Cơ sở, Phòng & Tài sản phòng
| ID | Loại | Mục tiêu | Kết quả thực tế | Trạng thái | Severity |
|---|---|---|---|---|---|
| TC-M04-01 | FUNC | Thêm, sửa cơ sở mới | Đã bổ sung guard `SessionService.EnsureActionAllowed` (BUG-006 Fixed) | **PASS** | — |
| TC-M04-02 | ERR | Không cho xóa cơ sở cuối cùng | `PropertiesView.DeleteProperty_Click` chặn khi `db.Properties.Count() <= 1` | **PASS** | — |
| TC-M05-01 | FUNC | Thêm phòng mới & Kiểm tra trùng tên phòng | Chưa kiểm tra trùng tên phòng trong cùng cơ sở khi thêm/sửa phòng | **NOT TESTED** | — |
| TC-M05-02 | BIZ | Thêm tầng nhanh (`BulkAdd_Click`) | Đã sửa BUG-008: chống trùng tên phòng và dùng giá thuê theo cơ sở | **PASS** | — |
| TC-M05-03 | BIZ | Không cho xóa phòng đang có khách thuê (`Occupied`) | Đã sửa BUG-005: chặn xóa phòng đang `Occupied` hoặc đã phát sinh lịch sử | **PASS** | — |
| TC-M05-04 | FUNC | Quản lý tài sản phòng (`RoomAssetsDialog`) | Chưa chạy kiểm thử UI tương tác đầy đủ trên `RoomAssetsDialog` | **NOT TESTED** | — |

---

## M06 & M07 — Khách thuê, Người ở cùng, QR CCCD/COM, Chuyển/Trả phòng
| ID | Loại | Mục tiêu | Kết quả thực tế | Trạng thái | Severity |
|---|---|---|---|---|---|
| TC-M06-01 | FUNC | Thêm khách thuê mới & Gắn phòng trống | Luồng `TenantsView.AddTenant_Click` cập nhật phòng `Occupied` + chỉ số mốc điện đầu | **PASS** | — |
| TC-M06-02 | BIZ | Kiểm tra trùng CCCD & Danh sách đen (`Blacklist`) | Đã sửa BUG-007: kiểm tra trùng CCCD đang ở trong `AddTenantDialog` + cảnh báo Blacklist | **PASS** | — |
| TC-M06-03 | COMP | Quét QR CCCD qua cổng COM (Zebra DS9308) | Đã xác minh trên máy thật với `COM15` (ảnh người dùng): quét được `Hoàng Thị Mai Thu` đủ dấu tiếng Việt; đã tăng chiều cao lên `720px` | **PASS** | — |
| TC-M06-04 | ERR | Rút cáp COM đột ngột / Không có cổng COM | Có `try/catch` ở `OpenSerialPort` & `SerialPort_DataReceived`, nhưng chưa test rút cáp vật lý đột ngột | **NOT TESTED** | — |
| TC-M06-05 | FUNC | Quản lý nhiều người ở cùng (`RoommatesDialog`) | Chưa chạy test tương tác thêm/sửa/xóa `RoommatesDialog` | **NOT TESTED** | — |
| TC-M06-06 | BIZ | Xóa mềm khách thuê đã phát sinh hóa đơn | Đã sửa BUG-007: giải phóng phòng về `Vacant` trong Transaction khi không còn khách ở | **PASS** | — |
| TC-M07-01 | BIZ | Chuyển phòng (`TransferRoomDialog`) | Chạy trong `BeginTransaction()`, cập nhật phòng cũ/mới, hợp đồng, chỉ số điện và hóa đơn điện lẻ | **PASS** | — |
| TC-M07-02 | BIZ | Quyết toán trả phòng khi còn công nợ | Đã sửa BUG-004: chỉ cấn trừ nợ FIFO theo `AvailableDepositForDebt`, không xóa trắng nợ vượt cọc | **PASS** | — |

---

## M08 & M09 — Hợp đồng, Bảo trì & Đặt cọc
| ID | Loại | Mục tiêu | Kết quả thực tế | Trạng thái | Severity |
|---|---|---|---|---|---|
| TC-M08-01 | BIZ | Chặn tạo hợp đồng trùng phòng / Ngày không hợp lệ | Đã sửa BUG-005: chặn tạo trùng hợp đồng chưa kết thúc trên cùng 1 phòng, cập nhật `HasActiveContract` | **PASS** | — |
| TC-M08-02 | FUNC | In hợp đồng A4 & Kiểm tra thông tin bên A/B | Đã sửa BUG-005: lấy SĐT chủ nhà thực tế từ bảng `StaffMembers` | **PASS** | — |
| TC-M09-01 | BIZ | Đặt cọc giữ chỗ phòng đang Bảo trì / Đã thuê | Đã sửa BUG-005: kiểm tra phòng tồn tại và chặn đặt cọc phòng `Maintenance` / `Occupied` | **PASS** | — |
| TC-M09-02 | FUNC | Tạo & Hoàn thành phiếu sửa chữa | Đã sửa BUG-010: bổ sung thông báo lỗi inline tiếng Việt rõ ràng | **PASS** | — |

---

## M10 — Thuê giờ / Qua đêm / Theo ngày, Minibar & Giao ca
| ID | Loại | Mục tiêu | Kết quả thực tế | Trạng thái | Severity |
|---|---|---|---|---|---|
| TC-M10-01 | BIZ | Check-in & Check-out theo giờ + làm tròn phút | Đã chạy xUnit `HourlyStay_HourlyRoundingRule_CalculatesAccurately`: 2h14m=80k, 2h16m=100k | **PASS** | — |
| TC-M10-02 | BIZ | Check-in/Check-out Qua đêm qua nửa đêm + Phụ thu | Đã chạy xUnit `HourlyStay_OvernightAcrossMidnight_CalculatesBaseAndSurcharges` & `QaRunner` Theo ngày (`23.5h/26h/30h`) | **PASS** | — |
| TC-M10-03 | BIZ | Gọi đồ Minibar & Trừ tồn kho | Chưa chạy test tương tác khi gọi vượt số lượng tồn kho `StockQty` | **NOT TESTED** | — |
| TC-M10-04 | BIZ | Giao ca (`ShiftHandoverDialog`) | Đã kiểm chứng công thức `ExpectedClosingCash` & `Difference` trong `BusinessBillingTests` | **PASS** | — |

---

## M11 & M12 — Công-tơ Điện/Nước, Hóa đơn, Thanh toán, VietQR & Đối soát
| ID | Loại | Mục tiêu | Kết quả thực tế | Trạng thái | Severity |
|---|---|---|---|---|---|
| TC-M11-01 | BIZ | Chỉ số mới < chỉ số cũ / Thay đồng hồ | Đã sửa BUG-009: cảnh báo rõ và yêu cầu tích xác nhận thay đồng hồ mới | **PASS** | — |
| TC-M11-02 | BIZ | Kiểm tra tính năng "Scan công-tơ AI OCR" | Đã sửa BUG-002: loại bỏ `Random()`, dùng ảnh đối chứng + lấy chỉ số cũ thực từ DB để nhập tay | **PASS** | — |
| TC-M12-01 | BIZ | Tạo hóa đơn hàng loạt & Chống trùng kỳ | Đã sửa BUG-008: hỗ trợ `BillingCalculator` 6 bậc EVN + đơn giá cố định (verified bởi `RegressionTests`) | **PASS** | — |
| TC-M12-02 | BIZ | Thanh toán một phần nhiều lần & Chống thu quá nợ | Chạy trong `BeginTransaction()`, ghi bảng `Payments` và chặn dư âm công nợ | **PASS** | — |
| TC-M12-03 | BIZ | Chi tiết hóa đơn cũ sau khi đổi đơn giá dịch vụ | Đã sửa BUG-003: snapshot phí `Water/Wifi/Trash/Parking` trên từng hóa đơn (verified bởi `RegressionTests`) | **PASS** | — |
| TC-M12-04 | FUNC | Tạo mã VietQR offline & Đối soát sao kê | `QaRunner` xác minh payload VietQR EMVCo; `BankReconcileDialog` ghi bảng `Payments` trong Transaction | **PASS** | — |
| TC-M12-05 | BIZ | Hủy / Điều chỉnh hóa đơn đã phát hành | Đã bổ sung `InvoiceStatus.Cancelled` + nút Huỷ hoá đơn chưa thu (với `ConfirmDialog` & `AuditLog`) | **PASS** | — |

---

## M13 & M14 — Thu Chi, Doanh thu/Thuế, Cư trú & Biểu mẫu Pháp lý
| ID | Loại | Mục tiêu | Kết quả thực tế | Trạng thái | Severity |
|---|---|---|---|---|---|
| TC-M13-01 | BIZ | Tính Lãi ròng (`ExpensesView`) & Công thức Thuế (`RevenueView`) | Thu - Chi khớp công thức `PaidAmount - Expense`; công thức thuế `(taxable - 500tr) * 10%` cần xác nhận nghiệp vụ | **NEED CLARIFICATION** | — |
| TC-M14-01 | FUNC | Xuất biểu mẫu (01b, 08, 02, NA17) & CSV Injection | Chưa chạy kiểm thử xuất file `.doc`/`.csv` thực tế với dữ liệu đặc biệt trên UI | **NOT TESTED** | — |
| TC-M14-02 | FUNC | Cập nhật trạng thái tạm trú & Checklist PCCC | Chưa chạy kiểm thử tương tác trực tiếp trên `ComplianceView` | **NOT TESTED** | — |

---

## M15 & M16 — Phân quyền, AuditLog, DB, Backup/Restore, License & Auto-Update
| ID | Loại | Mục tiêu | Kết quả thực tế | Trạng thái | Severity |
|---|---|---|---|---|---|
| TC-M15-01 | SEC | Kiểm tra ma trận phân quyền 4 vai trò | Đã sửa BUG-006: bổ sung `SessionService.EnsureActionAllowed` trên toàn bộ Views (verified bởi `RegressionTests`) | **PASS** | — |
| TC-M15-02 | SEC | Không lộ PII trong `AuditLogs` & Chống CSV Injection | Đã kiểm chứng qua xUnit `AuditServiceSecurityTests` (che SĐT, CCCD, License Key; escape `=`, `+`, `-`, `@`) | **PASS** | — |
| TC-M16-01 | DB | Vị trí DB `%LocalAppData%\SoTro\Data\unistay.db` & Di chuyển DB cũ | Đã chạy xUnit `EnsureDatabaseLocationReady_MigratesLegacyDbSafelyAndKeepsOriginal` | **PASS** | — |
| TC-M16-02 | DB | Migration schema cũ (`v0 -> v2`) & Hash mật khẩu cũ | Đã chạy xUnit `DatabaseMigrator_UpgradesLegacySchema...` & `DbSeeder_Initialize_MigratesPlainTextPasswords...` | **PASS** | — |
| TC-M16-03 | DB | Backup thủ công & Khôi phục DB | Đã chạy 3 xUnit tests (`RoundTrip`, `RejectsCorruptedFile`, `RejectsNewerSchemaVersion`) | **PASS** | — |
| TC-M16-04 | SEC | Xác minh License ECDSA P-256 & Chống giả mạo | Đã chạy 6 xUnit tests bao gồm key sinh trực tiếp từ `generate-license.ps1` | **PASS** | — |
| TC-M16-05 | SEC | Auto-Update HTTPS, SHA-256 bắt buộc & Chữ ký ECDSA | Đã chạy 5 xUnit tests trong `AutoUpdateSecurityTests` | **PASS** | — |

---

## PERF & UI — Hiệu năng & Khả năng sử dụng
| ID | Loại | Mục tiêu | Kết quả thực tế | Trạng thái | Severity |
|---|---|---|---|---|---|
| TC-PERF-01 | PERF | Truy vấn dữ liệu lớn (`1k` phòng, `5k` khách, `10k` hóa đơn) | Đo qua `QaRunner`: DB `2.14 MB`, Dashboard `205ms`, Tìm khách `77ms`, Lọc hóa đơn `16ms`, RAM `+20MB` | **PASS** | — |
| TC-PERF-02 | PERF | Tạo hóa đơn hàng loạt với `1.000` phòng | Đo qua `QaRunner`: tạo `1.005` hóa đơn trong `Transaction` hết `107ms` | **PASS** | — |
| TC-UI-01 | UI | Đánh giá trải nghiệm cho chủ trọ không chuyên CNTT | Đã sửa BUG-010 cho validation inline các form nhập nhanh; còn 1 số `DataGrid` chưa bổ sung Empty State riêng | **PASS WITH ISSUES** | S3 |
