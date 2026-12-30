**FoldCall v1.0.2.** A small fix for long file names in list view: columns now fit the complete name, including its extension, within the width of the pane.

## Fixed

- **Long names stayed cut off in a wide window.** List columns were fixed at 240 pixels, so widening the window still left long names ending in `…`. Columns now grow to fit the longest complete name in the list, including names outside the visible area. A wider pane reveals more of the name; trimming remains only while there is not enough room.
- **Column width follows the list.** Adding or removing the longest name, filtering, navigating to another folder or changing the name font recalculates the width. Short names retain the usual column width, and columns never become wider than their pane.

## Good to know

- This changes only list view. Details and icons keep their existing layout. Horizontal scrolling, selection and keyboard navigation remain available, and off-screen rows are not created just to measure their names.
- Settings and presets keep their existing storage format. The Windows undo safeguards and limits of [v1.0.1](https://github.com/lead21pc/FoldCall/releases/tag/v1.0.1) still apply.

## Verification

- Windows Core tests: 115 passed, 0 failed.
- The focused Windows desktop test covers a narrow and wide pane, a longer extension, removal of the longest name, 4,001 files with a long name off screen, Down/Right/End navigation and virtualized horizontal scrolling.
- That focused test activates the button and key events directly in a real app window; it does not establish physical mouse or keyboard input. Full Windows CI and package tests are reported in the release's linked workflow runs.

## Install

Download the Windows ZIP below, unpack it, and start `FoldCall.exe`. To update, exit FoldCall from its tray icon first. Your settings and presets are kept. The app is not signed with a paid certificate, so Windows may ask whether you trust it: choose *More info*, then *Run anyway*.

FoldCall is made for Windows. The Linux package is built automatically and has not been tested by hand. There is no macOS package.

---

## Tiếng Việt

**FoldCall v1.0.2.** Bản vá nhỏ cho tên tệp dài trong kiểu xem danh sách: cột tự tăng độ rộng theo tên đầy đủ, gồm cả phần mở rộng, trong giới hạn bề rộng của khung.

### Đã sửa

- **Tên dài vẫn bị cắt dù cửa sổ đã rộng.** Trước đây, cột danh sách cố định ở 240 pixel nên kéo rộng cửa sổ vẫn để tên dài kết thúc bằng `…`. Giờ cột tăng theo tên đầy đủ dài nhất trong danh sách, kể cả tên nằm ngoài vùng đang thấy. Khung rộng hơn cho hiện thêm tên; chỉ rút gọn khi vẫn không đủ chỗ.
- **Độ rộng theo nội dung danh sách.** Thêm hoặc xóa tên dài nhất, lọc, chuyển thư mục hay đổi phông tên đều tính lại độ rộng. Tên ngắn giữ bề rộng cột thông thường và cột không rộng hơn khung chứa nó.

### Cần biết

- Chỉ kiểu xem danh sách thay đổi. Chi tiết và biểu tượng giữ bố trí cũ. Vẫn cuộn ngang, chọn mục và điều hướng bằng phím; không tạo các hàng ngoài màn hình chỉ để đo tên.
- Định dạng lưu cài đặt và bộ thư mục giữ nguyên. Các biện pháp bảo vệ và giới hạn hoàn tác trên Windows của [v1.0.1](https://github.com/lead21pc/FoldCall/releases/tag/v1.0.1) vẫn áp dụng.

### Kiểm chứng

- Kiểm thử Core trên Windows: 115 đạt, 0 lỗi.
- Kiểm thử Desktop riêng cho thay đổi này bao phủ khung hẹp và rộng, phần mở rộng dài hơn, xóa tên dài nhất, 4.001 tệp có tên dài ngoài vùng đang thấy, các phím Down/Right/End và cuộn ngang chỉ tạo các hàng gần vùng hiển thị.
- Kiểm thử riêng đó kích hoạt trực tiếp sự kiện nút và phím trong cửa sổ ứng dụng thật; không chứng minh thao tác chuột hay bàn phím vật lý. Kết quả CI Windows đầy đủ và kiểm thử gói được ghi ở các lượt workflow liên kết trong bản phát hành.

### Cách cài

Tải ZIP cho Windows ở bên dưới, giải nén và chạy `FoldCall.exe`. Khi cập nhật, hãy thoát FoldCall từ biểu tượng khay hệ thống trước. Cài đặt và bộ thư mục của bạn được giữ lại. App không được ký bằng chứng chỉ trả phí, nên Windows có thể hỏi bạn có tin nó không: chọn *More info*, rồi *Run anyway*.

FoldCall được làm cho Windows. Gói Linux được build tự động nhưng không được thử bằng tay. Không có gói cho macOS.
