**FoldCall v1.0.0-rc.1.** The first try of 1.0: gather files from many folders and copy them at once, and a question before a whole drive is copied.

This is a pre-release. Please use it for a while and tell what goes wrong; 1.0.0 follows when nothing new of weight turns up.

## New

- **Gather, then copy.** Choose files in any window and pick *Add to the collection* in the right-click menu: from several folders, from what a search in the subfolders found, or from what comparing two panes picked out. Then, in the folder you want them in, pick *Copy the collection here*. A look at the collection names that folder in full and each file with the folder it is in, and says that a file whose name is taken is copied under another name while the files already there stay as they are. After the copy each line shows where the file arrived, by the name Windows gave it. What arrived leaves the collection; a file that did not, because it is gone, the copy was stopped, or Windows refused it, stays with the reason, so copying again tries only what is missing. One `Ctrl+Z` takes back exactly the copies of that round.
- **A whole drive asks first.** Dropping, pasting or sending a drive from This PC into a folder used to start copying the whole drive at once. Now FoldCall asks, naming the drive and the folder, and a drive you mean to copy still can be.

## Fixed

- **The count after Windows' question.** When a name was taken and you chose *Skip* or closed Windows' question, the status still said one item was copied, and after *Replace* it said two. It now counts only what Windows copied. `Ctrl+Z` was never wrong about it.

## Good to know

- The collection takes files only, never folders, and only copies, never moves. It is for one run of FoldCall: it is not saved, and copying text in the meantime does not touch it.
- To have FoldCall ready after you sign in, switch on *Start in the tray when signing in* in **Settings → System**. It stays off until you do.

## Install

Download the file for Windows below, unpack it, and start `FoldCall.exe`. Your settings and presets are kept. The app is not signed with a paid certificate, so Windows asks once whether you trust it: choose *More info*, then *Run anyway*.

FoldCall is made for Windows and tried out on Windows 10. A package for Linux is built automatically, but it is not tested by hand. There is no package for macOS.

---

## Tiếng Việt

**FoldCall v1.0.0-rc.1.** Bản thử đầu tiên của 1.0: gom tệp từ nhiều thư mục rồi chép một lần, và câu hỏi trước khi chép cả một ổ đĩa.

Đây là bản thử trước khi phát hành. Bạn hãy dùng một thời gian và báo những gì không ổn; 1.0.0 sẽ ra khi không còn lỗi đáng kể nào mới.

### Mới

- **Gom rồi chép.** Chọn tệp ở bất kỳ cửa sổ nào và chọn *Thêm vào danh sách gom* trong menu chuột phải: từ nhiều thư mục, từ kết quả tìm trong thư mục con, hay từ những gì phép đối chiếu hai ô đã chọn ra. Rồi ở thư mục muốn chép vào, chọn *Chép danh sách gom vào đây*. Hộp xem lại ghi đầy đủ thư mục đó, mỗi tệp kèm thư mục chứa nó, và nói rõ: tệp trùng tên sẽ được chép dưới tên khác, tệp có sẵn được giữ nguyên. Sau khi chép, mỗi dòng cho biết tệp đã tới đâu, theo đúng tên Windows đặt. Tệp đã chép rời khỏi danh sách gom; tệp chưa chép được, vì không còn ở đó, vì việc chép bị dừng hay vì Windows từ chối, vẫn ở lại kèm lý do, nên chép lại chỉ thử phần còn thiếu. Một lần `Ctrl+Z` lấy lại đúng các bản chép của lượt đó.
- **Chép cả một ổ đĩa thì hỏi trước.** Thả, dán hay gửi một ổ đĩa từ This PC vào một thư mục trước đây sẽ chép ngay cả ổ. Giờ FoldCall hỏi trước, nêu tên ổ và thư mục; ổ bạn thật sự muốn chép thì vẫn chép được.

### Đã sửa

- **Số đếm sau câu hỏi của Windows.** Khi trùng tên mà bạn chọn *Skip* hoặc đóng câu hỏi của Windows, thanh trạng thái vẫn ghi đã chép một mục, còn sau *Replace* thì ghi hai. Giờ chỉ đếm những gì Windows thật sự đã chép. `Ctrl+Z` thì chưa bao giờ sai ở chỗ này.

### Cần biết

- Danh sách gom chỉ nhận tệp, không nhận thư mục, và chỉ chép, không di chuyển. Nó chỉ sống trong một lần chạy FoldCall: không được lưu, và việc chép chữ trong lúc đó không làm mất nó.
- Muốn FoldCall sẵn sàng ngay sau khi đăng nhập, hãy bật *Chạy sẵn trong khay khi đăng nhập* trong **Cài đặt → Hệ thống**. Tuỳ chọn này tắt cho tới khi bạn bật.

### Cách cài

Tải tệp cho Windows ở bên dưới, giải nén và chạy `FoldCall.exe`. Cài đặt và bộ thư mục của bạn được giữ lại. App không được ký bằng chứng chỉ trả phí, nên Windows sẽ hỏi một lần bạn có tin nó không: chọn *More info*, rồi *Run anyway*.

FoldCall được làm cho Windows và đã thử trên Windows 10. Gói cho Linux được build tự động nhưng không được thử bằng tay. Không có gói cho macOS.
