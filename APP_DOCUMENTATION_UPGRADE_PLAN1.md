# APP_DOCUMENTATION_UPGRADE_PLAN

## Kế hoạch rà soát, hoàn thiện và nâng cấp Sổ Trọ (UniStayDesktop)

> **Tài liệu nguồn:** `APP_DOCUMENTATION(3).md`\
> **Phiên bản kế hoạch:** 1.0\
> **Ngày lập:** 22/12/2026\
> **Mục tiêu:** Hướng dẫn Coding Agent kiểm tra mã nguồn thực tế, xác
> định khoảng cách so với tài liệu, lập kế hoạch và triển khai nâng cấp
> an toàn.\
> **Nguyên tắc quan trọng:** Đây là kế hoạch rà soát và đề xuất. Không
> được coi các vấn đề được nêu trong tài liệu tổng quan là sự thật đã
> xác minh nếu chưa kiểm tra mã nguồn.

------------------------------------------------------------------------

# 1. Mục tiêu và phạm vi

Sổ Trọ (`UniStayDesktop`) là ứng dụng desktop Windows quản lý nhà trọ,
căn hộ dịch vụ và nhà nghỉ/khách sạn mini. Tài liệu hiện tại mô tả nền
tảng `.NET 9.0`, Avalonia UI `11.2.3`, EF Core SQLite, mô hình
offline-first, 19 bảng dữ liệu, 14 màn hình nghiệp vụ và các dịch vụ nội
bộ như License, Auto-Update, Auto-Backup, VietQR.

Kế hoạch này nhằm:

1.  Kiểm tra mức độ khớp giữa tài liệu và mã nguồn.
2.  Xử lý các rủi ro bảo mật và an toàn dữ liệu trước khi phát hành
    thương mại.
3.  Hoàn thiện đặc tả nghiệp vụ, dữ liệu, phân quyền và kiểm thử.
4.  Cải thiện UI/UX mà không thiết kế lại tùy tiện.
5.  Chuẩn bị kiến trúc để có thể mở rộng trong tương lai, nhưng không
    triển khai Cloud Sync nếu chưa có yêu cầu được phê duyệt.
6.  Tạo quy trình nâng cấp có kiểm soát, có kiểm thử và có khả năng khôi
    phục.

## 1.1. Phạm vi

**Bao gồm:**

-   Ứng dụng Windows Desktop hiện tại.
-   Kiến trúc offline-first và SQLite cục bộ.
-   Đăng nhập, nhân viên, phân quyền và phạm vi cơ sở.
-   Quản lý phòng, khách thuê, hợp đồng, công-tơ, hóa đơn, thanh toán,
    thu chi.
-   Thuê giờ/qua đêm/ngày, minibar, giao ca.
-   Dữ liệu CCCD và thông tin cư trú.
-   License, Auto-Update, Auto-Backup, AuditLog.
-   Biểu mẫu, báo cáo, đóng gói và phát hành.
-   UI/UX, accessibility, hiệu năng và kiểm thử.

**Chưa mặc định nằm trong phạm vi triển khai:**

-   Chuyển ứng dụng thành web app.
-   Bắt buộc sử dụng backend/server.
-   Đồng bộ Cloud hoặc đồng bộ nhiều máy.
-   Tích hợp ngân hàng để tự động lấy giao dịch.
-   OCR công-tơ tự động.
-   Viết lại toàn bộ ứng dụng hoặc thay UI framework.

Các mục ngoài phạm vi chỉ được triển khai khi chủ sản phẩm phê duyệt yêu
cầu, chi phí và ảnh hưởng kiến trúc.

------------------------------------------------------------------------

# 2. Quy tắc bắt buộc dành cho Coding Agent

## 2.1. Kiểm tra trước khi sửa

Trước mỗi hạng mục, Agent phải:

1.  Đọc cấu trúc repository và các file cấu hình dự án.
2.  Xác định phiên bản .NET SDK, TargetFramework, Avalonia, EF Core và
    các package thực tế.
3.  Tìm Model, DbContext, Service, ViewModel, View, Dialog và các luồng
    nghiệp vụ liên quan.
4.  Đọc code đang chạy, không chỉ dựa vào tên file hoặc tài liệu.
5.  Xác định hành vi hiện tại và các phụ thuộc.
6.  Chạy build và test hiện có để ghi nhận baseline.
7.  Ghi lại các file dự kiến thay đổi và rủi ro trước khi sửa.

Không được kết luận một chức năng chưa tồn tại chỉ vì không thấy trong
tài liệu. Cần tìm trong toàn bộ solution trước khi đưa ra kết luận.

## 2.2. Không được tự ý

-   Không xóa hoặc ghi đè database người dùng.
-   Không đổi tên/xóa bảng, cột, Model hoặc enum nếu chưa có kế hoạch
    migration.
-   Không thay đổi cách tính tiền, điện nước, phụ thu, công nợ nếu chưa
    có test và xác nhận nghiệp vụ.
-   Không thay đổi mẫu biểu pháp lý chỉ dựa trên suy đoán.
-   Không tự thêm bảng khi chưa kiểm tra Model và luồng dữ liệu hiện
    tại.
-   Không đưa secret, private key, mật khẩu hoặc dữ liệu cá nhân vào
    source control/log.
-   Không thay đổi framework, kiến trúc hoặc thư viện lớn chỉ để xử lý
    một lỗi nhỏ.
-   Không triển khai Cloud Sync hoặc backend nếu chưa được phê duyệt.
-   Không tuyên bố hoàn thành khi chưa build, test và kiểm tra kết quả.

## 2.3. Quy trình thực hiện mỗi hạng mục

Với từng hạng mục, Agent phải tạo hoặc cập nhật báo cáo:

-   **Hiện trạng:** code và hành vi đang có.
-   **Vấn đề:** rủi ro hoặc thiếu sót có bằng chứng.
-   **Phương án:** cách sửa và lý do chọn.
-   **Phạm vi ảnh hưởng:** file, Model, DB, UI, dữ liệu cũ.
-   **Migration:** có/không; cách backup và phục hồi.
-   **Kiểm thử:** test case và kết quả.
-   **Kết quả:** hoàn thành, chưa hoàn thành hoặc cần quyết định.
-   **Tài liệu:** cập nhật `APP_DOCUMENTATION.md` và tài liệu liên quan.

------------------------------------------------------------------------

# 3. Giai đoạn 0 --- Audit mã nguồn và xác minh tài liệu

**Mức độ:** P0 --- Bắt buộc trước khi chỉnh sửa lớn.

## 3.1. Kiểm tra nền tảng và dependency

Xác minh:

-   TargetFramework thực tế trong `.csproj`.
-   SDK được sử dụng trong môi trường build.
-   Phiên bản Avalonia và các package liên quan.
-   Phiên bản EF Core SQLite.
-   WebView2 runtime/dependency.
-   ZXing và các package QR.
-   Package nào đã lỗi thời, có lỗ hổng hoặc không còn hỗ trợ.
-   Cấu hình publish, self-contained/single-file nếu có.
-   Kiến trúc x64 và các dependency native.

### Định hướng .NET

Tài liệu nguồn ghi `.NET 9.0`. Tại thời điểm lập kế hoạch, cần kiểm tra
tình trạng hỗ trợ chính thức và khả năng tương thích của toàn bộ
dependency. Ưu tiên đánh giá nâng cấp lên **.NET 10 LTS**.

Không nâng cấp chỉ bằng cách đổi `TargetFramework`. Phải kiểm tra:

-   Avalonia tương thích với runtime mục tiêu.
-   EF Core provider tương thích.
-   WebView2, SQLite native assets và thư viện QR hoạt động.
-   Build, publish, installer và Auto-Update.
-   Các API obsolete hoặc breaking changes.
-   Khả năng mở database cũ.

Nếu dependency quan trọng chưa tương thích, Agent phải báo cáo phương án
và rủi ro, không tự ý nâng cấp cưỡng ép.

## 3.2. Đối chiếu danh sách màn hình và Dialog

Tài liệu hiện ghi 14 màn hình nghiệp vụ và 24 Dialog. Danh sách Dialog
được liệt kê có thể không khớp số lượng tổng. Agent phải đếm từ
repository và cập nhật lại.

Đối chiếu:

-   Tên View và ViewModel.
-   Dialog và code-behind.
-   Điều hướng trên Sidebar.
-   Chức năng đã triển khai, đang triển khai hoặc chỉ là placeholder.
-   Chức năng bị trùng hoặc không còn được sử dụng.
-   Constructor và binding.
-   Cảnh báo `AVLN3001`, `MSB3277`, `CS0108` và các warning hiện tại.

Không được sửa warning hàng loạt nếu chưa hiểu nguyên nhân và tác động.

## 3.3. Đối chiếu database

Kiểm tra:

-   Danh sách DbSet thực tế.
-   Tất cả Model và quan hệ.
-   Kiểu dữ liệu, nullable, default value.
-   Primary Key, Foreign Key, unique/index.
-   DeleteBehavior.
-   Các lệnh `EnsureCreated`, `ALTER TABLE`, `CREATE TABLE`.
-   Cách khởi tạo/seeding.
-   Database cũ và các phiên bản schema thực tế.

**Đầu ra bắt buộc:**

`docs/audit/SOURCE_CODE_AUDIT.md`

Báo cáo phải có bảng: Hạng mục / Tài liệu mô tả / Hiện trạng code / Sai
khác / Mức độ / Đề xuất.

------------------------------------------------------------------------

# 4. Giai đoạn 1 --- Bảo mật và bảo vệ dữ liệu (P0)

Đây là nhóm ưu tiên cao nhất. Chỉ triển khai sau khi đã xác minh hiện
trạng.

## 4.1. Bảo vệ mật khẩu

Tài liệu nguồn nêu `StaffMember.Password` có thể đang lưu plain-text.
Agent phải xác minh trực tiếp.

Nếu đúng, thực hiện:

-   Không lưu mật khẩu gốc.
-   Dùng password hashing có salt và work factor phù hợp, ưu tiên
    Argon2id nếu dependency và chính sách triển khai cho phép; nếu
    không, dùng PBKDF2 hoặc BCrypt với cấu hình an toàn.
-   Mỗi mật khẩu có salt riêng.
-   Có version/metadata thuật toán để nâng cấp hash về sau.
-   So sánh hash bằng API an toàn.
-   Không ghi mật khẩu hoặc hash vào log.
-   Có cơ chế đổi mật khẩu.
-   Có quy trình chuyển đổi tài khoản cũ mà không làm mất quyền đăng
    nhập.

### Tiêu chí nghiệm thu

-   Không còn mật khẩu plain-text trong DB sau migration.
-   Đăng nhập tài khoản cũ được xử lý theo luồng chuyển đổi đã kiểm thử.
-   Đăng nhập sai không tiết lộ tài khoản có tồn tại hay không.
-   Có test cho tạo tài khoản, đăng nhập, đổi mật khẩu và dữ liệu cũ.

## 4.2. Bảo vệ License

Tài liệu nguồn nêu `VendorSecret` đang nằm trong `LicenseService.cs`.
Agent phải xác minh.

Định hướng:

-   Không nhúng private signing key hoặc master secret vào ứng dụng
    client.
-   Dùng chữ ký bất đối xứng như RSA hoặc Ed25519 nếu thư viện được chọn
    hỗ trợ phù hợp.
-   Private Key chỉ nằm trong công cụ phát hành license được bảo vệ.
-   Ứng dụng chỉ chứa public key để xác minh chữ ký.
-   Kiểm tra plan, ngày hết hạn, phiên bản license và Hardware ID.
-   Xử lý clock rollback ở mức phù hợp, không khóa nhầm người dùng hợp
    lệ.
-   Không ghi license key đầy đủ vào log.
-   Có quy trình thu hồi/gia hạn nếu mô hình kinh doanh cần.

Lưu ý: Chữ ký bất đối xứng xác minh tính xác thực license; không thể bảo
đảm tuyệt đối chống crack ứng dụng desktop. Không quảng bá cơ chế này là
chống sao chép tuyệt đối.

### Tiêu chí nghiệm thu

-   Không tìm thấy private key trong binary/client repository.
-   License hợp lệ được xác minh.
-   License sai chữ ký, bị sửa, hết hạn hoặc sai máy bị từ chối đúng quy
    tắc.
-   Công cụ phát hành license được tách biệt và có hướng dẫn bảo vệ key.

## 4.3. Bảo vệ dữ liệu cá nhân

Xác định các trường nhạy cảm, tối thiểu gồm:

-   Số CCCD và thông tin định danh.
-   Địa chỉ, số điện thoại.
-   Ảnh CCCD và tài liệu đính kèm.
-   Thông tin cư trú.
-   Thông tin liên hệ khẩn cấp.
-   Dữ liệu hợp đồng và thanh toán nếu có thông tin cá nhân.

Yêu cầu:

-   Lập danh mục dữ liệu cá nhân và mục đích xử lý.
-   Phân loại dữ liệu cần bảo vệ.
-   Mã hóa dữ liệu nhạy cảm khi lưu trữ nếu phù hợp với mô hình truy
    cập.
-   Bảo vệ khóa mã hóa bằng Windows DPAPI hoặc giải pháp quản lý khóa
    phù hợp.
-   Không hard-code encryption key.
-   Giới hạn quyền xem, sửa, xuất và in dữ liệu.
-   Không đưa CCCD, số điện thoại hoặc nội dung hợp đồng vào log.
-   Có quy tắc lưu giữ, chỉnh sửa, xóa/ẩn dữ liệu phù hợp nghĩa vụ pháp
    lý.
-   Kiểm tra thư mục ảnh và file đính kèm không bị truy cập công khai.

Agent không tự kết luận ứng dụng đã tuân thủ pháp luật. Các biểu mẫu và
quy trình cư trú cần được người có chuyên môn kiểm tra theo quy định
hiện hành.

## 4.4. Đăng nhập và phiên làm việc

Đánh giá và bổ sung nếu thiếu:

-   Giới hạn số lần đăng nhập sai.
-   Thời gian khóa tạm thời.
-   Tự khóa ứng dụng khi không hoạt động.
-   Khóa màn hình yêu cầu xác thực lại.
-   Đăng xuất và đóng session đúng cách.
-   Ghi nhận lịch sử đăng nhập thành công/thất bại.
-   Không lưu thông tin xác thực nhạy cảm trong cấu hình plain-text.
-   Kiểm soát quyền theo vai trò và cơ sở ở tầng nghiệp vụ, không chỉ ẩn
    nút trên UI.

## 4.5. Audit Log

Xác minh AuditLogs có ghi đủ các thao tác quan trọng:

-   Đăng nhập/đăng xuất.
-   Tạo/sửa/xóa khách thuê.
-   Tạo/sửa hợp đồng.
-   Chuyển phòng, trả phòng.
-   Tạo hóa đơn, sửa hóa đơn, hủy hóa đơn.
-   Ghi nhận thanh toán, hoàn tiền hoặc điều chỉnh.
-   Thay đổi giá dịch vụ.
-   Thay đổi quyền nhân viên.
-   Backup/restore.
-   Thay đổi cấu hình và license.

Log cần có thời gian, người thực hiện, cơ sở, hành động, đối tượng và
thông tin thay đổi phù hợp. Tránh lưu dữ liệu cá nhân không cần thiết.

------------------------------------------------------------------------

# 5. Giai đoạn 2 --- Database, Migration và an toàn dữ liệu (P0)

## 5.1. Vị trí database

Tài liệu nguồn ghi database đặt tại
`AppDomain.CurrentDomain.BaseDirectory`. Agent phải xác minh vị trí thực
tế và quyền ghi.

Định hướng:

-   Không đặt database người dùng trong thư mục cài đặt như
    `Program Files`.
-   Chọn thư mục dữ liệu người dùng phù hợp, ví dụ
    `%LocalAppData%\SoTro\Data` cho dữ liệu theo tài khoản Windows.
-   Chỉ chọn `%ProgramData%` nếu thực sự cần chia sẻ dữ liệu giữa nhiều
    tài khoản Windows và đã thiết kế quyền NTFS phù hợp.
-   Không tự di chuyển DB nếu chưa có quy trình sao chép, xác minh và
    fallback.
-   Hiển thị đường dẫn dữ liệu hiện tại trong phần Cài đặt.
-   Có chức năng mở thư mục dữ liệu/backup phù hợp.

## 5.2. Chiến lược migration

Tài liệu hiện mô tả `EnsureCreated()` kết hợp Safe Schema Migration. Cần
kiểm tra cách hoạt động thực tế.

Định hướng:

-   Dùng EF Core Migrations có quản lý phiên bản nếu phù hợp với cấu
    trúc hiện tại.
-   Nếu tiếp tục dùng migration thủ công, phải có bảng/version schema và
    migration tuần tự, idempotent, có log.
-   Không trộn `EnsureCreated()` với EF Migrations trên cùng database
    theo cách gây xung đột.
-   Migration phải chạy trong transaction khi SQLite hỗ trợ cho thao tác
    tương ứng.
-   Có kiểm tra backup trước migration.
-   Có kiểm tra tính toàn vẹn sau migration.
-   Có hướng xử lý nếu migration thất bại.
-   Không tự động hạ schema khi rollback ứng dụng nếu có nguy cơ mất dữ
    liệu.

## 5.3. Quy tắc dữ liệu

Đặc tả rõ:

-   Tiền tệ: lưu bằng `decimal`/kiểu số phù hợp, không dùng floating
    point cho tính toán tiền.
-   Đơn vị tiền: VND; quy tắc làm tròn phải nhất quán.
-   Ngày giờ: quy định rõ ngày nghiệp vụ, thời gian hệ thống và múi giờ
    `Asia/Ho_Chi_Minh`.
-   Số điện/nước: quy tắc số lẻ, đơn vị đo và kiểm tra chỉ số mới không
    nhỏ hơn chỉ số cũ, ngoại trừ trường hợp reset/thay đồng hồ được ghi
    nhận.
-   Trạng thái enum: có giá trị ổn định, không phụ thuộc thứ tự enum nếu
    lưu dạng integer.
-   Xóa dữ liệu: phân biệt xóa mềm, hủy giao dịch và xóa vật lý.
-   Unique: mã phòng trong phạm vi cơ sở, mã hóa đơn, mã nhân viên theo
    quy tắc được xác nhận.
-   Index: các trường tìm kiếm theo cơ sở, ngày, trạng thái, khách thuê
    và phòng.

## 5.4. Kiểm tra bổ sung bảng dữ liệu

Không tự động thêm bảng. Trước tiên, kiểm tra xem chức năng tương ứng đã
được lưu trong bảng hiện có hay chưa.

Các bảng có thể cần xem xét:

  -----------------------------------------------------------------------
  Bảng đề xuất            Mục đích                Điều kiện xem xét
  ----------------------- ----------------------- -----------------------
  `Payments`              Lưu từng lần thanh toán Khi Invoice hiện chỉ
                                                  lưu tổng đã thu và
                                                  không có lịch sử từng
                                                  lần

  `InvoiceDetails`        Chi tiết khoản thu      Khi cấu trúc Invoice
                                                  hiện tại không đủ biểu
                                                  diễn các dòng phí

  `BackupHistory`         Lịch sử backup/restore  Khi chưa có nơi theo
                                                  dõi kết quả và đường
                                                  dẫn backup

  `SchemaVersions`        Phiên bản schema        Khi chưa có cơ chế
                                                  version migration đáng
                                                  tin cậy

  `NotificationLogs`      Lịch sử nhắc việc       Khi có yêu cầu lưu lịch
                                                  sử thông báo
  -----------------------------------------------------------------------

Các bảng này là đề xuất có điều kiện, không phải yêu cầu bắt buộc.

## 5.5. ERD và Data Dictionary

Tạo:

-   `docs/database/ERD.md` hoặc sơ đồ Mermaid.
-   `docs/database/DATA_DICTIONARY.md`.
-   `docs/database/MIGRATION_POLICY.md`.

ERD phải thể hiện PK, FK, cardinality và quan hệ xóa. Data Dictionary
phải có tên trường, kiểu dữ liệu, nullable, ý nghĩa, ràng buộc và dữ
liệu nhạy cảm.

------------------------------------------------------------------------

# 6. Giai đoạn 3 --- Quy trình nghiệp vụ (P1)

Mỗi quy trình cần có: tác nhân, điều kiện đầu vào, luồng chính, luồng
ngoại lệ, trạng thái trước/sau, dữ liệu được tạo/cập nhật và quyền cần
thiết.

## 6.1. Tiếp nhận khách thuê

Luồng đề xuất:

1.  Tìm khách thuê hiện có để tránh tạo trùng.
2.  Tạo hoặc cập nhật hồ sơ.
3.  Nhập/quét thông tin CCCD.
4.  Kiểm tra phòng còn trống và điều kiện cho thuê.
5.  Xác định người ở cùng.
6.  Nhập ngày thuê, giá thuê, tiền cọc và chu kỳ thanh toán.
7.  Tạo hợp đồng.
8.  Ghi nhận tiền cọc/phiếu thu nếu có.
9.  Cập nhật trạng thái phòng và hồ sơ.

Ngoại lệ cần kiểm thử:

-   CCCD trùng.
-   Phòng đã có người thuê.
-   Khách bị cảnh báo/blacklist.
-   Thiếu thông tin bắt buộc.
-   Lỗi khi tạo hợp đồng giữa chừng.
-   Người dùng đóng dialog khi chưa lưu.

## 6.2. Quản lý hợp đồng

Cần đặc tả:

-   Ngày bắt đầu/kết thúc.
-   Gia hạn.
-   Thay đổi giá và phụ lục.
-   Chấm dứt trước hạn.
-   Tiền cọc và điều kiện hoàn cọc.
-   Người ở cùng.
-   Lịch sử hợp đồng.
-   Trạng thái hợp đồng.
-   In và xuất tài liệu.

Không sửa hợp đồng đã phát sinh giao dịch theo cách làm thay đổi lịch sử
tài chính. Cần lưu lịch sử hoặc phụ lục.

## 6.3. Chuyển phòng và trả phòng

Chuyển phòng:

-   Kiểm tra phòng đích.
-   Chốt công-tơ tại thời điểm chuyển.
-   Xử lý tiền cọc.
-   Xử lý hóa đơn/công nợ.
-   Cập nhật hợp đồng và trạng thái phòng.
-   Ghi lịch sử chuyển phòng.

Trả phòng:

-   Chốt chỉ số điện nước.
-   Tính các khoản phí còn lại.
-   Đối chiếu công nợ.
-   Xử lý tiền cọc.
-   Ghi nhận khoản phải thu/hoàn trả.
-   Kết thúc hợp đồng.
-   Cập nhật phòng sang trạng thái phù hợp.

Cần có quy tắc rõ khi khách còn nợ hoặc có khoản hoàn cọc chưa thanh
toán.

## 6.4. Điện, nước và hóa đơn

Đặc tả:

-   Chu kỳ ghi chỉ số.
-   Chỉ số đầu/cuối.
-   Đơn giá theo thời gian hiệu lực.
-   Giá bậc thang nếu nghiệp vụ hỗ trợ.
-   Phí dịch vụ cố định/theo đầu người/theo số lượng.
-   Phòng trống có tính phí hay không.
-   Tạo hóa đơn hàng loạt.
-   Điều chỉnh hóa đơn.
-   Hủy hóa đơn.
-   Thanh toán một phần/nhiều lần.
-   Công nợ còn lại.
-   In phiếu thu và VietQR.
-   Chống tạo hóa đơn trùng kỳ.

Mọi thao tác tạo hóa đơn và ghi nhận thanh toán phải bảo đảm tính nhất
quán dữ liệu bằng transaction phù hợp.

## 6.5. Thuê giờ/qua đêm/theo ngày

Đặc tả:

-   Cách tính thời gian.
-   Thời điểm bắt đầu/kết thúc.
-   Quy tắc làm tròn phút.
-   Giá giờ đầu và giờ tiếp theo.
-   Giá qua đêm/theo ngày.
-   Phụ thu nhận/trả sớm hoặc muộn.
-   Minibar và dịch vụ phát sinh.
-   Hủy lượt thuê.
-   Thanh toán và giao ca.
-   Trường hợp mất điện/đóng ứng dụng giữa lượt thuê.

Không tự suy diễn công thức giá. Phải trích xuất từ code hiện tại và xác
nhận với chủ sản phẩm.

## 6.6. Thu chi và báo cáo

Phân biệt rõ:

-   Doanh thu ghi nhận.
-   Tiền thực thu.
-   Công nợ.
-   Tiền cọc.
-   Khoản thu hộ/chi hộ.
-   Chi phí vận hành.
-   Lợi nhuận theo quy tắc kế toán/quản trị được xác nhận.

Báo cáo phải ghi rõ kỳ, cơ sở, phương pháp tính và thời điểm chốt dữ
liệu.

------------------------------------------------------------------------

# 7. Giai đoạn 4 --- Phân quyền và đa cơ sở (P1)

## 7.1. Ma trận quyền

Tài liệu hiện có bốn vai trò: Chủ nhà, Quản lý, Kế toán, Vận hành. Agent
phải kiểm tra role thực tế và tạo ma trận chi tiết.

Ma trận khởi đầu để chủ sản phẩm xác nhận:

  ----------------------------------------------------------------------------
  Chức năng        Chủ nhà        Quản lý        Kế toán        Vận hành
  ---------------- -------------- -------------- -------------- --------------
  Xem Dashboard    Toàn quyền     Theo cơ sở     Theo quyền     Hạn chế

  Quản lý phòng    Có             Có             Xem            Có

  Quản lý khách    Có             Có             Xem            Có
  thuê                                                          

  Quản lý hợp đồng Có             Có             Xem            Theo quyền

  Tạo hóa đơn      Có             Có             Có             Hạn chế

  Ghi nhận thanh   Có             Có             Có             Hạn chế
  toán                                                          

  Quản lý thu chi  Có             Có             Có             Xem

  Xem báo cáo lợi  Có             Theo quyền     Theo quyền     Không mặc định
  nhuận                                                         

  Quản lý nhân     Có             Theo quyền     Không          Không
  viên                                                          

  Cấu hình hệ      Có             Hạn chế        Không          Không
  thống                                                         

  Backup/Restore   Có             Theo quyền     Không          Không
  ----------------------------------------------------------------------------

Đây không phải ma trận cuối cùng. Chủ sản phẩm phải duyệt trước khi
triển khai.

## 7.2. Phân quyền theo cơ sở

Kiểm tra:

-   Một nhân viên có thể thuộc một hay nhiều cơ sở.
-   Dữ liệu truy vấn có luôn giới hạn theo cơ sở được cấp quyền.
-   Có thể chuyển cơ sở đang làm việc hay không.
-   Dashboard và báo cáo có lọc đúng cơ sở.
-   Không thể truy cập dữ liệu cơ sở khác bằng cách gọi trực tiếp
    service.
-   Thao tác thay đổi phạm vi quyền có được ghi AuditLog.

Phân quyền phải được thực thi tại tầng nghiệp vụ/service và truy vấn dữ
liệu, không chỉ dựa vào UI.

------------------------------------------------------------------------

# 8. Giai đoạn 5 --- Backup, Restore và Auto-Update (P0/P1)

## 8.1. Backup

Xác minh `AutoBackupService` đang dùng SQLite Online Backup API như tài
liệu mô tả.

Bổ sung/kiểm tra:

-   Backup thủ công.
-   Backup tự động theo lịch hoặc khi thoát.
-   Backup trước migration và update.
-   Kiểm tra backup thành công.
-   Tên file có thời gian và phiên bản.
-   Giới hạn số bản và dung lượng.
-   Không xóa bản backup cuối cùng còn hợp lệ.
-   Có thể chọn thư mục lưu.
-   Cảnh báo nếu ổ đĩa không đủ dung lượng.
-   Mã hóa backup nếu chứa dữ liệu nhạy cảm.
-   Có hướng dẫn phục hồi.

## 8.2. Restore

Restore phải có xác nhận rõ ràng vì có thể thay thế dữ liệu hiện tại.

Quy trình:

1.  Xác thực quyền.
2.  Kiểm tra file backup.
3.  Tạo backup dự phòng của DB hiện tại.
4.  Kiểm tra phiên bản schema của backup.
5.  Kiểm tra khả năng đọc và integrity.
6.  Đóng các kết nối DB.
7.  Phục hồi theo quy trình an toàn.
8.  Mở lại DB và kiểm tra.
9.  Ghi AuditLog và BackupHistory nếu có.
10. Thông báo kết quả và đường dẫn bản dự phòng.

## 8.3. Auto-Update

Tài liệu mô tả update qua HTTP/HTTPS, LAN hoặc thư mục cục bộ; manifest
có version, releaseNotes, mandatory, winDownloadUrl, winSha256.

Cần kiểm tra và bổ sung:

-   HTTPS bắt buộc cho nguồn Internet.
-   Xác minh chữ ký gói cập nhật hoặc manifest có chữ ký.
-   SHA-256 chỉ dùng kiểm tra integrity, không thay thế xác thực nhà
    phát hành.
-   Kiểm tra version và downgrade policy.
-   Kiểm tra dung lượng đĩa.
-   Kiểm tra app đang chạy nhiều instance.
-   Backup DB trước update.
-   Kiểm tra compatibility schema.
-   Cập nhật atomic hoặc có thư mục staging.
-   Rollback khi giải nén/khởi động thất bại.
-   Không thực thi script tải về nếu chưa xác thực nguồn và nội dung.
-   Không để file tạm chứa secret hoặc dữ liệu cá nhân.

Đặc biệt, phải kiểm thử trường hợp mất điện hoặc tắt máy giữa quá trình
cập nhật.

------------------------------------------------------------------------

# 9. Giai đoạn 6 --- UI/UX và Design System (P2)

Không thiết kế lại toàn bộ nếu chưa có bằng chứng về vấn đề. Trước tiên,
chụp/ghi nhận các màn hình thực tế ở kích thước cửa sổ khác nhau và đánh
giá bằng checklist.

## 9.1. Typography

Tài liệu hiện quy định font Mono trên toàn ứng dụng. Cần kiểm tra giao
diện thực tế và cân nhắc:

  -----------------------------------------------------------------------
  Khu vực                             Định hướng
  ----------------------------------- -----------------------------------
  Nội dung chung                      Segoe UI hoặc font sans-serif dễ
                                      đọc, hỗ trợ tiếng Việt

  Tiêu đề                             Segoe UI Semibold hoặc tương đương

  Số tiền                             Font dễ đọc, căn số ổn định

  Mã phòng/mã hóa đơn                 JetBrains Mono hoặc font Mono

  Chỉ số điện nước                    Font Mono nếu giúp so sánh số
  -----------------------------------------------------------------------

Không bắt buộc dùng một font duy nhất. Kiểm tra đủ dấu tiếng Việt, kích
thước chữ và độ tương phản.

## 9.2. Dashboard

Dashboard nên ưu tiên hành động và cảnh báo:

-   Tổng số phòng, phòng đang thuê, phòng trống.
-   Tỷ lệ lấp đầy.
-   Doanh thu theo kỳ.
-   Tiền đã thu và công nợ.
-   Hợp đồng sắp hết hạn.
-   Hóa đơn đến hạn/chưa thanh toán.
-   Phòng bảo trì.
-   Chưa ghi chỉ số điện nước.
-   Công việc cần xử lý hôm nay.
-   Hoạt động gần đây.

Không dùng số liệu giả trong bản phát hành. Mỗi KPI phải có định nghĩa,
kỳ tính, bộ lọc cơ sở và nguồn dữ liệu.

## 9.3. Sơ đồ phòng

Đánh giá khả năng hiển thị:

-   Khu/tầng.
-   Trạng thái phòng.
-   Khách thuê hiện tại.
-   Giá thuê hoặc thông tin cần thiết.
-   Cảnh báo hợp đồng/công nợ nếu có quyền.
-   Bộ lọc và tìm kiếm.
-   Trạng thái bằng màu kết hợp chữ/icon, không chỉ dựa vào màu sắc.
-   Kích thước cửa sổ và độ phân giải thấp.

Không đưa quá nhiều thông tin cá nhân lên thẻ phòng.

## 9.4. Bảng dữ liệu và Dialog

Kiểm tra:

-   Tìm kiếm, lọc, sắp xếp.
-   Phân trang hoặc tải dữ liệu lớn.
-   Empty state, loading, error state.
-   Xác nhận thao tác nguy hiểm.
-   Thông báo lỗi có hướng xử lý.
-   Validation ngay tại trường nhập.
-   Tab order và keyboard navigation.
-   Dialog không bị tràn ở màn hình nhỏ.
-   Nút hành động chính/phụ nhất quán.
-   Định dạng tiền, ngày tháng và số điện thoại Việt Nam.

## 9.5. Design System

Cập nhật tài liệu token:

-   Color palette.
-   Typography scale.
-   Spacing scale.
-   Border radius.
-   Elevation/shadow.
-   Button variants.
-   Input states.
-   Table styles.
-   Dialog styles.
-   Status badges.
-   Icon rules.
-   Accessibility contrast.

Giữ nhận diện xanh rừng và cam nhấn nếu kiểm tra thực tế cho thấy phù
hợp. Không đổi màu thương hiệu chỉ vì sở thích cá nhân của Agent.

**Đầu ra:** `docs/ui-ux/UI_UX_REVIEW.md` và
`docs/ui-ux/DESIGN_SYSTEM.md`.

------------------------------------------------------------------------

# 10. Giai đoạn 7 --- Biểu mẫu pháp lý, xuất dữ liệu và báo cáo (P1)

Tài liệu nguồn liệt kê Mẫu 01b, Mẫu 08, Mẫu 02, Mẫu NA17 và các định
dạng Word/CSV/HTML in A4.

Agent phải:

1.  Liệt kê chính xác biểu mẫu đang có trong code.
2.  Kiểm tra tên, trường dữ liệu, định dạng và phiên bản mẫu.
3.  Đối chiếu với nguồn pháp lý chính thức hiện hành.
4.  Ghi ngày kiểm tra và nguồn tham chiếu.
5.  Đánh dấu biểu mẫu chưa được xác minh.
6.  Kiểm tra dữ liệu tiếng Việt, font, dấu, khổ giấy và lề.
7.  Kiểm tra CSV Formula Injection.
8.  Kiểm tra file xuất không vô tình chứa dữ liệu ngoài phạm vi quyền.
9.  Có test dữ liệu thiếu, dữ liệu dài và ký tự đặc biệt.

Không ghi "chuẩn Công an" hoặc "đúng quy định hiện hành" khi chưa có xác
minh pháp lý.

------------------------------------------------------------------------

# 11. Giai đoạn 8 --- Testing và Quality Assurance (P1)

## 11.1. Các lớp kiểm thử

  Loại                  Phạm vi
  --------------------- -------------------------------------------
  Unit Test             Tính tiền, phụ thu, điện nước, công nợ
  Integration Test      EF Core, SQLite, migration, transaction
  ViewModel Test        Command, validation, trạng thái UI
  UI Test               Điều hướng, dialog, thao tác người dùng
  Security Test         Đăng nhập, phân quyền, dữ liệu nhạy cảm
  Backup/Restore Test   Tạo và phục hồi backup
  Update Test           Cập nhật, rollback, giữ nguyên dữ liệu
  Regression Test       Chức năng cũ sau mỗi lần nâng cấp
  Performance Test      DB lớn, nhiều hóa đơn, tìm kiếm
  Compatibility Test    Windows và môi trường publish được hỗ trợ

## 11.2. Test case nghiệp vụ bắt buộc

-   Tạo khách thuê và hợp đồng.
-   Chuyển phòng.
-   Trả phòng còn nợ.
-   Hoàn cọc.
-   Ghi chỉ số điện nước bình thường.
-   Chỉ số mới thấp hơn chỉ số cũ.
-   Thay đồng hồ/reset chỉ số.
-   Tạo hóa đơn hàng loạt.
-   Thanh toán một phần nhiều lần.
-   Hủy/điều chỉnh hóa đơn.
-   Tính phụ thu thuê giờ.
-   Check-in/check-out qua thời điểm nửa đêm.
-   Minibar và giao ca.
-   Hai thao tác đồng thời trên cùng dữ liệu.
-   Backup khi DB đang hoạt động.
-   Restore DB cũ.
-   Update khi app đang chạy.
-   Update thất bại giữa chừng.
-   Người dùng không có quyền truy cập cơ sở khác.

## 11.3. Tiêu chí chất lượng phát hành

-   Build Release thành công.
-   Không có lỗi nghiêm trọng hoặc lỗ hổng bảo mật chưa xử lý.
-   Migration được kiểm thử trên bản DB cũ đại diện.
-   Backup/restore được kiểm thử thực tế.
-   Auto-Update và rollback được kiểm thử.
-   Các luồng nghiệp vụ quan trọng có test.
-   Không có dữ liệu cá nhân trong log.
-   Tài liệu phát hành và hướng dẫn người dùng được cập nhật.
-   Có checklist nghiệm thu được chủ sản phẩm xác nhận.

------------------------------------------------------------------------

# 12. Giai đoạn 9 --- Đóng gói và phát hành thương mại (P1)

Kiểm tra các script hiện có:

-   `publish-exe.ps1`
-   `installer/build-release.ps1`
-   `installer/generate-license.ps1`

Bổ sung quy trình release:

1.  Tăng version.
2.  Chạy test.
3.  Build Release.
4.  Publish đúng runtime.
5.  Kiểm tra dependency.
6.  Tạo package.
7.  Tạo manifest.
8.  Ký số executable/package nếu có chứng thư phù hợp.
9.  Kiểm tra checksum và chữ ký.
10. Cài mới trên máy sạch.
11. Nâng cấp từ phiên bản cũ.
12. Kiểm tra DB và file người dùng được giữ nguyên.
13. Kiểm tra gỡ cài đặt không xóa dữ liệu ngoài ý muốn.
14. Lưu release notes và artifact.

Tài liệu cần phân biệt:

-   Version ứng dụng.
-   Version database schema.
-   Version định dạng backup.
-   Version manifest/update protocol.

------------------------------------------------------------------------

# 13. Định hướng tính năng tương lai (P3 --- Không triển khai mặc định)

Các tính năng sau có thể tạo giá trị thương mại nhưng cần đánh giá
riêng:

  -----------------------------------------------------------------------
  Tính năng               Giá trị                 Điều kiện trước khi làm
  ----------------------- ----------------------- -----------------------
  OCR công-tơ             Giảm nhập liệu          Có quy trình người dùng
                                                  xác nhận kết quả

  Nhắc việc tự động       Giảm quên hạn thu       Có lịch và cơ chế thông
                          tiền/hợp đồng           báo đáng tin cậy

  Đối soát chuyển khoản   Giảm thao tác kế toán   Có nguồn giao dịch hợp
                                                  pháp và được cấp quyền

  Cloud Sync              Nhiều máy và quản lý từ Có thiết kế conflict
                          xa                      resolution, auth và bảo
                                                  mật

  Báo cáo nâng cao        Hỗ trợ quyết định kinh  Định nghĩa thống nhất
                          doanh                   doanh thu, dòng tiền,
                                                  lợi nhuận

  Xuất báo cáo Excel/PDF  Thuận tiện quản lý      Có mẫu và kiểm soát
                                                  quyền xuất
  -----------------------------------------------------------------------

## 13.1. Điều kiện để triển khai Cloud Sync

Nếu sau này cần nhiều máy cùng quản lý dữ liệu, không được sao chép
SQLite qua lại như một cơ chế đồng bộ.

Cần thiết kế riêng:

-   Server/API hoặc dịch vụ đồng bộ.
-   Xác thực và phân quyền.
-   Đồng bộ incremental.
-   ID ổn định cho bản ghi.
-   Conflict resolution.
-   Ghi nhận thay đổi và tombstone.
-   Retry, idempotency.
-   Mã hóa truyền tải và lưu trữ.
-   Backup phía server.
-   Quy trình khôi phục khi mất kết nối.

Giữ ứng dụng offline-first ở giai đoạn hiện tại cho đến khi có quyết
định sản phẩm.

------------------------------------------------------------------------

# 14. Thứ tự triển khai và tiêu chí hoàn thành

  --------------------------------------------------------------------------
  Giai đoạn         Nội dung             Ưu tiên           Điều kiện hoàn
                                                           thành
  ----------------- -------------------- ----------------- -----------------
  0                 Audit mã nguồn       P0                Có báo cáo sai
                                                           khác và baseline
                                                           build/test

  1                 Bảo mật              P0                Mật khẩu,
                                                           license, dữ liệu
                                                           cá nhân được xử
                                                           lý và test

  2                 Database/Migration   P0                Có schema
                                                           version, backup
                                                           trước migration
                                                           và test DB cũ

  3                 Quy trình nghiệp vụ  P1                Có workflow và
                                                           test case được
                                                           xác nhận

  4                 Phân quyền           P1                Có ma trận quyền
                                                           được duyệt và
                                                           test theo cơ sở

  5                 Backup/Update        P0/P1             Backup, restore,
                                                           update, rollback
                                                           được kiểm thử

  6                 UI/UX                P2                Có review, thiết
                                                           kế được duyệt và
                                                           regression

  7                 Biểu mẫu/báo cáo     P1                Mẫu được xác minh
                                                           và test xuất

  8                 Testing              P1                Bộ test và
                                                           checklist QA đạt
                                                           yêu cầu

  9                 Release              P1                Cài mới/nâng cấp
                                                           trên môi trường
                                                           sạch thành công

  10                Tính năng tương lai  P3                Có yêu cầu và kế
                                                           hoạch riêng được
                                                           duyệt
  --------------------------------------------------------------------------

P0 phải được xử lý trước khi phát hành thương mại rộng rãi. Nếu một hạng
mục P0 chưa thể hoàn thành, phải ghi rõ rủi ro, biện pháp giảm thiểu và
người phê duyệt ngoại lệ.

------------------------------------------------------------------------

# 15. Cấu trúc tài liệu đề xuất sau khi hoàn thiện

Không nên nhồi toàn bộ chi tiết vào một file tổng quan. Đề xuất cấu
trúc:

``` text
docs/
├── APP_DOCUMENTATION.md
├── APP_DOCUMENTATION_UPGRADE_PLAN.md
├── audit/
│   └── SOURCE_CODE_AUDIT.md
├── architecture/
│   ├── SYSTEM_ARCHITECTURE.md
│   └── DATA_STORAGE_POLICY.md
├── database/
│   ├── ERD.md
│   ├── DATA_DICTIONARY.md
│   └── MIGRATION_POLICY.md
├── business/
│   ├── BUSINESS_WORKFLOWS.md
│   ├── BILLING_RULES.md
│   └── PERMISSION_MATRIX.md
├── security/
│   ├── SECURITY_REQUIREMENTS.md
│   └── PERSONAL_DATA_POLICY.md
├── ui-ux/
│   ├── UI_UX_REVIEW.md
│   └── DESIGN_SYSTEM.md
├── testing/
│   ├── TEST_STRATEGY.md
│   └── TEST_CASES.md
└── release/
    ├── RELEASE_CHECKLIST.md
    └── UPDATE_ROLLBACK_POLICY.md
```

Agent chỉ tạo các file tương ứng khi đã có nội dung được xác minh. Không
tạo file rỗng để làm đẹp cấu trúc.

------------------------------------------------------------------------

# 16. Prompt thực thi dành cho Coding Agent

Có thể sử dụng nội dung sau làm chỉ thị cho Agent:

> Bạn là Senior .NET Desktop Architect, Security Engineer và QA Lead
> chịu trách nhiệm rà soát, hoàn thiện dự án Sổ Trọ (`UniStayDesktop`).
>
> Hãy đọc `APP_DOCUMENTATION.md` và `APP_DOCUMENTATION_UPGRADE_PLAN.md`,
> sau đó kiểm tra repository thực tế.
>
> **Giai đoạn đầu tiên chỉ được audit, chưa sửa code.** Xác minh kiến
> trúc, dependency, database, nghiệp vụ, phân quyền, bảo mật,
> backup/update, UI/UX và test hiện có. Tạo
> `docs/audit/SOURCE_CODE_AUDIT.md` với bằng chứng cụ thể từ file và
> code.
>
> Sau khi audit, lập danh sách:
>
> -   Những điểm tài liệu đúng với code.
> -   Những điểm tài liệu sai hoặc đã lỗi thời.
> -   Những chức năng đã có nhưng chưa được mô tả.
> -   Những chức năng được mô tả nhưng chưa có hoặc chưa hoàn thiện.
> -   Rủi ro P0/P1/P2/P3.
> -   Các quyết định cần chủ sản phẩm xác nhận.
>
> **Không tự ý triển khai toàn bộ cùng lúc.** Chia công việc theo các
> giai đoạn trong Upgrade Plan. Với mỗi giai đoạn, trình bày phạm vi,
> file bị ảnh hưởng, rủi ro, migration, test case và tiêu chí nghiệm
> thu.
>
> Chỉ bắt đầu sửa code khi có phê duyệt cho giai đoạn tương ứng.
>
> Trong mọi thay đổi:
>
> 1.  Bảo toàn dữ liệu người dùng.
> 2.  Có backup trước thay đổi database nguy hiểm.
> 3.  Không làm thay đổi nghiệp vụ tính tiền nếu chưa được xác nhận.
> 4.  Không đưa secret hoặc dữ liệu cá nhân vào source control/log.
> 5.  Không thay kiến trúc offline-first hoặc thêm backend/Cloud Sync
>     nếu chưa được duyệt.
> 6.  Chạy build và test sau thay đổi.
> 7.  Cập nhật tài liệu và ghi rõ phần chưa hoàn thành.
>
> Báo cáo cuối mỗi giai đoạn phải có: việc đã làm, file thay đổi, kết
> quả build/test, rủi ro còn lại và hướng xử lý tiếp theo.

------------------------------------------------------------------------

# 17. Checklist nghiệm thu tổng thể

## Audit và kiến trúc

-   [ ] Đã đối chiếu tài liệu với repository.
-   [ ] Đã xác định TargetFramework và dependency thực tế.
-   [ ] Đã xác minh số lượng View, Dialog và bảng dữ liệu.
-   [ ] Đã ghi nhận baseline build/test.

## Bảo mật

-   [ ] Không lưu mật khẩu plain-text.
-   [ ] Không nhúng private signing key trong client.
-   [ ] Có bảo vệ dữ liệu cá nhân.
-   [ ] Có kiểm soát quyền ở tầng service.
-   [ ] Có kiểm soát session và đăng nhập.
-   [ ] AuditLog không chứa secret/dữ liệu nhạy cảm không cần thiết.

## Database

-   [ ] Database nằm ở vị trí dữ liệu phù hợp.
-   [ ] Có schema version và migration policy.
-   [ ] Migration đã được test với DB cũ.
-   [ ] Có ERD và Data Dictionary.
-   [ ] Có transaction cho thao tác tài chính quan trọng.

## Nghiệp vụ

-   [ ] Có workflow nhận khách.
-   [ ] Có workflow hợp đồng.
-   [ ] Có workflow chuyển/trả phòng.
-   [ ] Có quy tắc điện nước và hóa đơn.
-   [ ] Có quy tắc thanh toán một phần.
-   [ ] Có quy tắc thuê giờ và phụ thu.
-   [ ] Có định nghĩa rõ doanh thu, công nợ và lợi nhuận.

## Backup và Update

-   [ ] Backup thủ công hoạt động.
-   [ ] Auto-Backup hoạt động.
-   [ ] Restore được kiểm thử.
-   [ ] Update xác thực nguồn phát hành.
-   [ ] Có backup trước update.
-   [ ] Có rollback khi update thất bại.
-   [ ] DB và dữ liệu người dùng được giữ nguyên.

## UI/UX và QA

-   [ ] Typography hỗ trợ tiếng Việt tốt.
-   [ ] Dashboard có KPI và cảnh báo có định nghĩa.
-   [ ] Sơ đồ phòng dễ nhận biết trạng thái.
-   [ ] Bảng và Dialog có đủ loading/empty/error state.
-   [ ] Có Unit/Integration/Regression Test cho nghiệp vụ chính.
-   [ ] Có kiểm thử quyền và dữ liệu đa cơ sở.

## Phát hành

-   [ ] Build Release thành công.
-   [ ] Cài mới trên máy sạch thành công.
-   [ ] Nâng cấp từ phiên bản cũ thành công.
-   [ ] Release notes đầy đủ.
-   [ ] Biểu mẫu pháp lý được xác minh hoặc ghi rõ chưa xác minh.
-   [ ] Chủ sản phẩm đã duyệt các rủi ro còn lại.

------------------------------------------------------------------------

## 18. Nguyên tắc kết luận

Mục tiêu của Upgrade Plan không phải là thêm càng nhiều chức năng càng
tốt. Mục tiêu là làm cho Sổ Trọ trở thành một ứng dụng:

-   An toàn với dữ liệu khách thuê.
-   Chính xác trong tính tiền và công nợ.
-   Ổn định khi mất điện, lỗi ứng dụng hoặc cập nhật.
-   Dễ sử dụng với chủ nhà và nhân viên không chuyên công nghệ.
-   Có thể bảo trì và nâng cấp lâu dài.
-   Có tài liệu và kiểm thử đủ tin cậy để phát hành thương mại.

**Ưu tiên đúng thứ tự: xác minh hiện trạng → bảo vệ dữ liệu → ổn định
nghiệp vụ → kiểm thử → cải thiện trải nghiệm → mở rộng tính năng.**
