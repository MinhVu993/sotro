# Chính sách Lưu trữ, Migration & Sao lưu/Khôi phục CSDL (`UniStayDesktop`)

> **Cập nhật:** 22/12/2026 · **Schema hiện tại:** `v3` (`DatabaseMigrator.LatestSchemaVersion`)

---

## 1. Vị trí lưu trữ cơ sở dữ liệu
- **Đường dẫn mặc định:** `%LocalAppData%\SoTro\Data\unistay.db` (thuộc tài khoản Windows hiện tại, luôn có quyền ghi ngay cả khi ứng dụng cài vào `C:\Program Files\`).
- **Di chuyển an toàn từ bản cũ (`DbSeeder.EnsureDatabaseLocationReady`):**
  1. Nếu `%LocalAppData%\SoTro\Data\unistay.db` chưa tồn tại nhưng phát hiện `unistay.db` cũ nằm cạnh file `.exe`, hệ thống tự động sao chép bằng **SQLite Online Backup API** ra tệp tạm `.migrating.tmp`.
  2. Chạy `PRAGMA integrity_check;` trên tệp tạm. Chỉ khi trả về `ok` mới đổi tên sang `unistay.db`.
  3. **Không xóa tệp cũ** cạnh `.exe` để giữ làm bản dự phòng fallback.
- **Hiển thị trong ứng dụng:** Đường dẫn CSDL hiện tại, phiên bản Schema và nút **Mở thư mục dữ liệu** hiển thị tại `Cài đặt → Tài khoản`.

## 2. Quản lý phiên bản Schema & Migration (`Data/DatabaseMigrator.cs`)
- Bảng `SchemaVersions` lưu lịch sử các bản nâng cấp schema (`Version`, `Name`, `AppliedAt`, `AppVersion`).
- Các quy tắc bắt buộc:
  1. **Backup trước migration:** Mọi CSDL đã tồn tại cần nâng cấp schema đều được sao lưu tự động (`SoTro_PreMigration_v...db`) trước khi chạy migration.
  2. **Transactional & Idempotent:** Từng bước migration chạy trong `SqliteTransaction`, kiểm tra `TableExists` / `ColumnExists` trước khi `ALTER TABLE` hoặc `CREATE INDEX`, không nuốt lỗi SQL âm thầm.
  3. **Kiểm tra toàn vẹn sau migration:** Chạy `PRAGMA integrity_check;` sau khi hoàn tất.
  4. **Không tự động hạ schema:** Nếu gặp DB có `SchemaVersions.Version > LatestSchemaVersion`, ứng dụng không tự hạ schema để tránh mất dữ liệu.

### Lịch sử Schema Versions
| Version | Tên Migration | Nội dung |
|---|---|---|
| `1` | `20261222_BaselineLegacySchema` | Chuẩn hóa toàn bộ bảng và cột từ các phiên bản Sổ Trọ cũ (`Properties`, `Tenants`, `Roommates`, `HourlyStays`, `StaffMembers`, `AuditLogs`, v.v.) |
| `2` | `20261222_PerformanceIndexes` | Tạo index tìm kiếm cho `Rooms`, `Tenants`, `Invoices`, `MeterReadings`, `HourlyStays`, `AuditLogs` |
| `3` | `20261222_InvoiceSnapshotsAndPayments` | Bổ sung cột snapshot phí (`WaterAmount`, `WifiAmount`, `TrashAmount`, `ParkingAmount`) vào `Invoices` và tạo bảng `Payments` (`IX_Payments_InvoiceId`) |

## 3. Chính sách Sao lưu & Khôi phục (`Services/AutoBackupService.cs`)
- **Sao lưu (Tự động & Thủ công):**
  - Toàn bộ sử dụng **SQLite Online Backup API** (không dùng `File.Copy` trực tiếp trên DB đang mở).
  - Kiểm tra dung lượng trống ổ đĩa trước khi ghi (`>= max(2 × kích thước DB, 10 MB)`).
  - Ghi ra tệp `.tmp` → kiểm tra `PRAGMA integrity_check` → mới đổi tên thành `SoTro_<Label>_v<AppVer>_<yyyyMMdd_HHmmss>.db`.
  - Xoay vòng giữ tối đa `MaxRetainedFiles` (tối thiểu 3 bản), không bao giờ xóa bản hợp lệ cuối cùng.
- **Khôi phục (Restore):**
  1. Xác thực quyền `AppPermission.BackupRestore`.
  2. Kiểm tra tệp tồn tại, `PRAGMA integrity_check = ok`, tồn tại bảng cốt lõi (`Properties`, `Rooms`), và `SchemaVersion <= LatestSchemaVersion`.
  3. Tự động tạo bản dự phòng `PreRestore` cho CSDL hiện tại trước khi ghi đè.
  4. Đóng connection pools, dọn `-wal`/`-shm`, ghi tệp mới và chạy lại `PRAGMA integrity_check`.
  5. Nếu bước kiểm tra sau ghi thất bại, **tự động hoàn tác (rollback)** về bản `PreRestore`.
  6. Ghi `AuditLog` và hiển thị đường dẫn bản dự phòng cho người dùng.

