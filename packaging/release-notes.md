**FoldCall v1.0.0.** The first full release: everything of v1.0.0-rc.1, everyday file work in fewer steps, a copy or move that tells what it left undone, a folder tree opened only when asked, names with numbers in the order of the numbers, and a `Ctrl+Z` that takes back only what is still as it was made.

Since v1.0.0-rc.1, which brought the collection (gather files from many folders, then copy them at once) and the question before a whole drive is copied, these are new:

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
- **A folder merged into one of its name.** Copying a folder into a place that had a folder of that name was told as failed, although everything arrived. It is now told as gone into that folder, and chosen there.
- **Moves that Windows gave another name.** Files of one name moved from several folders, or onto a name that was taken, were told without their new names, the file that was there could be chosen as if it had just come, and `Ctrl+Z` brought only one of them home. Each moved file is now told and chosen under the name Windows gave it, and `Ctrl+Z` takes each one home to its own folder, never the file that was there.
- **`Ctrl+Z` of a copy or a new folder.** It sent the whole folder to the Recycle Bin, with whatever had been put in it, changed or replaced since. It now takes only what is still as the copy or the new folder made it, and keeps and tells the rest. A new file from *Paste as a file...* that was written to since stays too.
- **A skip is not a stop.** Choosing *Skip* in Windows' question no longer adds that the work was stopped before everything was done.
- **Told once.** A chosen file that is gone before the copy is told once, not twice.

## Good to know

- `Ctrl+Z` takes back only what the step made and what is still as it was made. A folder merged into one that was there, a file that replaced another, and a move to another drive that stopped half way cannot be taken back in full: the status says so right away, so that `Ctrl+Z` is not pressed for it, which would take back the step before.
- *Paste as a file...* saves text in UTF-8 and pictures only as PNG.
- FoldCall keeps no index of its own and does not ask Everything for anything; Everything only starts FoldCall with a path.
- WinMerge is never required. Without it the entry is not shown, and FoldCall's own comparison by name, size and date stays as it was.

## Install

Download the file for Windows below, unpack it, and start `FoldCall.exe`. Your settings and presets are kept. The app is not signed with a paid certificate, so Windows asks once whether you trust it: choose *More info*, then *Run anyway*.

FoldCall is made for Windows and tried out on Windows 10. A package for Linux is built automatically, but it is not tested by hand. There is no package for macOS.

---

## Tiếng Việt

**FoldCall v1.0.0.** Bản phát hành đầy đủ đầu tiên: mọi thứ của v1.0.0-rc.1, việc tệp hằng ngày gọn hơn, việc chép hay chuyển cho biết phần nào chưa xong, cây thư mục chỉ mở khi cần, tên có số được xếp theo giá trị của số, và `Ctrl+Z` chỉ lấy lại những gì vẫn còn như lúc được tạo.

Từ v1.0.0-rc.1, bản đã có gom tệp (gom tệp từ nhiều thư mục rồi chép một lần) và câu hỏi trước khi chép cả một ổ đĩa, những điểm sau là mới:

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
- **Thư mục được gộp vào thư mục cùng tên.** Chép một thư mục vào nơi đã có thư mục cùng tên bị báo là không thành công, dù mọi thứ đã tới. Giờ FoldCall báo nó đã được gộp vào thư mục đó và chọn sẵn ở đó.
- **Những tệp được Windows đặt tên khác khi chuyển.** Khi chuyển các tệp cùng tên từ nhiều thư mục, hoặc vào một tên đã có, FoldCall không nêu tên mới, có thể chọn nhầm tệp vốn đã có như thể vừa tới, và `Ctrl+Z` chỉ đưa một tệp về. Giờ mỗi tệp được nêu và chọn theo tên Windows đặt, và `Ctrl+Z` đưa từng tệp về đúng thư mục của nó, không bao giờ đụng tệp vốn đã có.
- **`Ctrl+Z` của việc chép hay thư mục mới.** Trước đây cả thư mục bị đưa vào Thùng rác, kèm mọi thứ được thêm, sửa hay thay vào đó sau này. Giờ chỉ những gì vẫn còn như lúc chép hay lúc tạo mới bị lấy lại; phần còn lại được giữ và nêu rõ. Tệp mới tạo bằng *Dán thành tệp…* đã được ghi thêm sau đó cũng được giữ.
- **Bỏ qua không phải là dừng.** Chọn *Skip* trong câu hỏi của Windows không còn bị báo là việc đã dừng trước khi làm xong.
- **Chỉ báo một lần.** Một tệp đã chọn nhưng không còn nữa trước khi chép chỉ được báo một lần, không phải hai.

### Cần biết

- `Ctrl+Z` chỉ lấy lại những gì bước đó đã tạo và vẫn còn như lúc được tạo. Thư mục được gộp vào thư mục cùng tên đã có, tệp đã thay một tệp khác, và việc chuyển sang ổ khác dừng giữa chừng không lấy lại được trọn vẹn: thanh trạng thái báo ngay điều đó, để bạn không bấm `Ctrl+Z` cho nó, vì khi ấy `Ctrl+Z` sẽ lấy lại bước trước đó.
- *Dán thành tệp…* lưu văn bản theo UTF-8 và ảnh chỉ ở dạng PNG.
- FoldCall không tự lập chỉ mục và không hỏi Everything điều gì; Everything chỉ chạy FoldCall với một đường dẫn.
- WinMerge không bắt buộc. Không có nó thì mục này không hiện, và phép đối chiếu theo tên, kích thước và ngày của FoldCall vẫn như cũ.

### Cách cài

Tải tệp cho Windows ở bên dưới, giải nén và chạy `FoldCall.exe`. Cài đặt và bộ thư mục của bạn được giữ lại. App không được ký bằng chứng chỉ trả phí, nên Windows sẽ hỏi một lần bạn có tin nó không: chọn *More info*, rồi *Run anyway*.

FoldCall được làm cho Windows và đã thử trên Windows 10. Gói cho Linux được build tự động nhưng không được thử bằng tay. Không có gói cho macOS.
