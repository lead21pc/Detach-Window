# FoldCall 1.0.1 — Bản vá Ctrl+Z

**Chưa phát hành công khai.** Bản vá từ mã sửa đã kiểm thử ở `4520565`, với báo cáo đầy đủ tại `0f36ffb`.

## Đã sửa

- **Giữ mục đã bị thay sau khi di chuyển.** Trước đây, `Ctrl+Z` có thể đưa một tệp khác cùng đường dẫn về nguồn và báo thành công. Giờ FoldCall kiểm tra danh tính và nội dung của tệp hoặc thư mục trước khi đưa về; mục bị thay, bị sửa, không đọc được hoặc không xác minh được sẽ được giữ lại và báo rõ. Điều này cũng áp dụng cho *Đưa vào thư mục mới…*.
- **Phát hiện bản chép bị sửa dù kích thước và thời gian trùng nhau.** Dấu kiểm tra thêm nội dung tệp và danh tính NTFS, kể cả với thư mục rỗng bị thay. Với thư mục đã chép, chỉ từng tệp còn khớp được đưa vào Thùng rác, sau đó chỉ các thư mục đã xác minh còn rỗng mới bị xóa; phần thêm, sửa hoặc thay thế được giữ lại.
- **Giữ khả năng thử lại khi hoàn tác thất bại.** Bước bị chặn không còn biến mất khỏi lịch sử. Khi chỉ hoàn tác được một phần, lần thử lại chỉ xử lý phần chưa xong, không chạy lại những mục đã hoàn tất và không lặng lẽ chuyển sang bước cũ hơn. Hai lần `Ctrl+Z` đồng thời không xử lý trùng một bước.

## Giới hạn hoàn tác còn lại trên Windows

- **Danh tính chỉ được xác minh trên NTFS cục bộ.** Khi không đủ bằng chứng, FoldCall giữ dữ liệu và báo lỗi, không thay bằng phép đoán từ đường dẫn. ReFS, FAT/exFAT, đường dẫn mạng và liên kết/junction chưa được chứng minh tương đương.
- **Chỉ tự đưa mục di chuyển về trong cùng volume NTFS.** Hoàn tác di chuyển sang volume khác bị từ chối trước khi di chuyển dữ liệu; mục và bước chờ được giữ nguyên. Thao tác di chuyển ban đầu giữa các volume vẫn hoạt động.
- **Thư mục đã di chuyển mà nội dung thay đổi được giữ nguyên cả cây.** FoldCall không tự chia nhỏ cây đó để đưa về. Thư mục chứa do *Đưa vào thư mục mới…* tạo ra chỉ bị xóa khi danh tính còn khớp và nó còn rỗng.
- **Kết quả không rõ sẽ chặn tự động thử lại.** Nếu không xác định được phần nào đã hoàn tác, FoldCall giữ bản ghi, báo người dùng kiểm tra tệp thủ công và không tự chạy lại bước đó hoặc đi xuống các bước cũ hơn. Không có thao tác bỏ qua bước này trong giao diện; lịch sử chỉ tồn tại trong phiên chạy.
- **Không phải cơ chế sao lưu.** Dữ liệu đã bị ghi đè trước đó không được khôi phục; thư mục gộp vào thư mục đã có và thao tác chuyển sang ổ khác chỉ hoàn tất một phần không thể được lấy lại trọn vẹn.
- **Không bảo vệ tuyệt đối trước thay đổi đồng thời.** Việc kiểm tra và lệnh Shell theo đường dẫn vẫn có khoảng đua; mục có thể đổi sau kiểm tra hoặc trước khi ghi dấu ban đầu. Mã danh tính có thể bị tái sử dụng sau khi xóa, nên việc kết hợp nó với ngày tạo và dấu nội dung không tạo thành danh tính vĩnh viễn.
- **Phạm vi nội dung còn giới hạn.** Dấu nội dung chỉ đọc luồng dữ liệu chính của tệp. Luồng NTFS phụ, thay đổi quyền truy cập và các metadata khác chưa được kiểm chứng; chưa đo chi phí băm cây hoặc tệp rất lớn. Bản vá không chứng minh mọi dạng hoàn tác khác đều an toàn trước mục thay thế.

## Kiểm chứng mã sửa

| Bộ thử trên Windows | Kết quả |
| --- | --- |
| Core | 115 đạt, 0 lỗi |
| Desktop toàn bộ | 63 đạt, 0 lỗi |
| UI riêng tiến trình toàn bộ | 31 đạt, 0 lỗi, 0 bỏ qua |
| Windows Ctrl+Z trực tiếp | 20 đạt, 0 lỗi; Thùng rác giả |

Các kết quả trên thuộc mã sửa `4520565`, trước khi đổi số phiên bản thành 1.0.1. Bộ Desktop có nhánh tự thoát do máy chỉ có một màn hình và không đặt `CI`: nhánh màn hình thứ hai, thay thư mục Startup và một số nhánh xóa/khôi phục Thùng rác chưa được thực hiện. Nhãn đạt của bộ chạy không chứng minh các nhánh đó đã được kiểm tra.

Chi tiết kết quả, lệnh chạy, ranh giới Thùng rác thật/giả và giới hạn kiểm chứng nằm trong [báo cáo hoàn tác](../docs/undo-safety-verification.md).

Bản vá không đổi định dạng lưu cài đặt hoặc bộ thư mục.
