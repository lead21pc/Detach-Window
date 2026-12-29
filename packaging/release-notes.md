**FoldCall v1.0.0-rc.3.** The next try of 1.0, after v1.0.0-rc.1: everyday file work in fewer steps, a copy that tells what it left undone, a folder tree opened only when asked, and names with numbers in the order of the numbers.

This is a pre-release. Please use it for a while and tell what goes wrong; 1.0.0 follows when nothing new of weight turns up.

## New

- **Put into a new folder.** Choose items, pick *Put into a new folder...* in the right-click menu and give a name: FoldCall makes the folder beside them and moves them in. A name that is taken is refused before anything is made. One `Ctrl+Z` brings everything home and removes the folder if nothing else went into it.
- **Paste into the chosen folder.** With one folder chosen and files copied, *Paste into 'folder'* puts them there without opening it. `Ctrl+V` still pastes into the folder you are in. It has no key, but you can give it one in **Settings → Change keys...**.
- **Paste as a file.** *Paste as a file...* saves copied text as a `.txt` file, or a picture such as a screenshot as a `.png` file, in the folder you are in, under the name you give. Nothing is ever saved over another file, and `Ctrl+Z` takes it back.
- **A copy tells what it left undone.** The status now counts what arrived, what was skipped, stopped or failed. A folder in which the copy was stopped, or a file was skipped, is no longer counted as copied: it is named with where it is, so you know it is not complete. A file that Windows gave another name because its own was taken is named with the new one, and what arrives in the folder you are in is chosen there.
- **Shown from Everything.** Started with the path of a file, FoldCall opens its folder with the file chosen, also while it runs. The README shows how to make *Open Path* of Everything use FoldCall.
- **What is inside, in WinMerge.** If WinMerge is installed, the menu of a pane in a group opens the two folders in it, or the two files when one is chosen on each side.
- **Go to another folder.** `Ctrl+G`, or the button beside Up, opens a panel over the pane: *Go to an open pane*, *Visited in this pane*, or *Browse other folders...* with a tree from the folder above. It closes once you are there and changes nothing else.
- **Who is using this?** In the right-click menu of one file or folder: the programs that hold it, with *Check again* once they let go. Nothing is ever closed.
- **A list view** beside details and icons, as Explorer has it.
- **Numbers in names count.** `scan2` now comes before `scan10`, in the list, in search results and in a batch rename.
- **Rename many from any number.** The batch rename has *Start at*, so `HD##` can go on from `HD98`, or start at 0.
- **Up chooses where you came from.** Going up chooses the folder you just left.

## Fixed

- **What Alt and a number choose.** After sending files to another pane, the target chose them by the names they had, so a file that was already there could be chosen as if it had just come. It now chooses only what Windows reported arriving, under the name it got.

## Good to know

- *Paste as a file...* saves text in UTF-8 and pictures only as PNG.
- FoldCall keeps no index of its own and does not ask Everything for anything; Everything only starts FoldCall with a path.
- WinMerge is never required. Without it the entry is not shown, and FoldCall's own comparison by name, size and date stays as it was.

## Install

Download the file for Windows below, unpack it, and start `FoldCall.exe`. Your settings and presets are kept. The app is not signed with a paid certificate, so Windows asks once whether you trust it: choose *More info*, then *Run anyway*.

FoldCall is made for Windows and tried out on Windows 10. A package for Linux is built automatically, but it is not tested by hand. There is no package for macOS.

---

## Tiếng Việt

**FoldCall v1.0.0-rc.3.** Bản thử tiếp theo của 1.0, sau v1.0.0-rc.1: việc tệp hằng ngày gọn hơn, việc chép cho biết phần nào chưa xong, cây thư mục chỉ mở khi cần, và tên có số được xếp theo giá trị của số.

Đây là bản thử trước khi phát hành. Bạn hãy dùng một thời gian và báo những gì không ổn; 1.0.0 sẽ ra khi không còn lỗi đáng kể nào mới.

### Mới

- **Đưa vào thư mục mới.** Chọn các mục, chọn *Đưa vào thư mục mới…* trong menu chuột phải và đặt tên: FoldCall tạo thư mục ngay cạnh chúng rồi chuyển chúng vào. Tên đã có sẽ bị từ chối trước khi tạo gì. Một lần `Ctrl+Z` đưa mọi thứ về chỗ cũ và xoá thư mục nếu không có gì khác được đặt vào đó.
- **Dán vào thư mục đang chọn.** Khi chọn một thư mục và đã chép tệp, *Dán vào 'thư mục'* đặt tệp vào đó mà không cần mở nó. `Ctrl+V` vẫn dán vào thư mục đang mở. Lệnh này không có phím sẵn, bạn có thể gán trong **Cài đặt → Đổi phím...**.
- **Dán thành tệp.** *Dán thành tệp…* lưu văn bản đã chép thành tệp `.txt`, hoặc ảnh như ảnh chụp màn hình thành tệp `.png`, vào thư mục đang mở, với tên bạn đặt. Không bao giờ ghi đè tệp khác, và `Ctrl+Z` lấy lại được.
- **Việc chép cho biết phần chưa xong.** Thanh trạng thái giờ đếm những gì đã tới, những gì bị bỏ qua, bị dừng hay không thành công. Thư mục mà việc chép bị dừng giữa chừng, hoặc có tệp bị bỏ qua, không còn bị tính là đã chép: FoldCall nêu tên và vị trí của nó để bạn biết nó chưa đủ. Tệp được Windows đặt tên khác vì tên cũ đã có sẽ được nêu bằng tên mới, và những gì tới thư mục đang mở sẽ được chọn sẵn.
- **Mở từ Everything.** Khi được chạy với đường dẫn của một tệp, FoldCall mở thư mục chứa nó và chọn sẵn tệp đó, kể cả khi đang chạy. README hướng dẫn cách cho *Open Path* của Everything dùng FoldCall.
- **So nội dung bằng WinMerge.** Nếu máy đã cài WinMerge, menu của một ô trong nhóm mở hai thư mục bằng WinMerge, hoặc hai tệp khi mỗi bên chọn một tệp.
- **Đi tới thư mục khác.** `Ctrl+G`, hoặc nút cạnh nút Lên, mở một bảng trên ô: *Chuyển tới ô đang mở*, *Đã ghé trong ô này*, hoặc *Duyệt thư mục khác…* với cây thư mục từ thư mục cha. Bảng đóng lại khi bạn đã tới nơi và không thay đổi gì khác.
- **Ai đang dùng mục này?** Trong menu chuột phải của một tệp hay thư mục: các chương trình đang giữ nó, kèm *Kiểm tra lại* khi chúng đã nhả ra. FoldCall không bao giờ tự đóng gì.
- **Kiểu xem danh sách** bên cạnh chi tiết và biểu tượng, như Explorer.
- **Số trong tên được tính theo giá trị.** `scan2` giờ đứng trước `scan10`, trong danh sách, kết quả tìm kiếm và khi đổi tên hàng loạt.
- **Đổi tên hàng loạt từ số bất kỳ.** Hộp đổi tên hàng loạt có *Bắt đầu từ*, nên `HD##` có thể nối tiếp từ `HD98`, hoặc bắt đầu từ 0.
- **Lên thì chọn thư mục vừa rời.** Khi đi lên, thư mục bạn vừa rời được chọn sẵn.

### Đã sửa

- **Những gì Alt và số chọn.** Sau khi gửi tệp sang ô khác, ô đích chọn tệp theo tên chúng có ở nguồn, nên một tệp vốn đã có có thể bị chọn như thể vừa tới. Giờ ô đích chỉ chọn những gì Windows báo là đã tới, theo đúng tên được đặt.

### Cần biết

- *Dán thành tệp…* lưu văn bản theo UTF-8 và ảnh chỉ ở dạng PNG.
- FoldCall không tự lập chỉ mục và không hỏi Everything điều gì; Everything chỉ chạy FoldCall với một đường dẫn.
- WinMerge không bắt buộc. Không có nó thì mục này không hiện, và phép đối chiếu theo tên, kích thước và ngày của FoldCall vẫn như cũ.

### Cách cài

Tải tệp cho Windows ở bên dưới, giải nén và chạy `FoldCall.exe`. Cài đặt và bộ thư mục của bạn được giữ lại. App không được ký bằng chứng chỉ trả phí, nên Windows sẽ hỏi một lần bạn có tin nó không: chọn *More info*, rồi *Run anyway*.

FoldCall được làm cho Windows và đã thử trên Windows 10. Gói cho Linux được build tự động nhưng không được thử bằng tay. Không có gói cho macOS.
