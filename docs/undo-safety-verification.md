# Kiểm chứng sửa Ctrl+Z — FC-07, FC-08, FC-09

Phạm vi mã sửa: từ `a2be76fa269a6afa5728291fea228ddd5c5e6e65` đến `452056502248a29037308d66ce3285b9e5089f83`, nhánh `claude/project-thread-6rvi1s`. Cây làm việc và vùng stage ban đầu sạch. Lượt sửa và kiểm thử ban đầu không đổi phiên bản, phụ thuộc, định dạng lưu, nhánh hay CI. Lượt kiểm thử đầy đủ ngày 30/12/2026 bên dưới chạy trên đúng commit `4520565`; báo cáo được commit riêng tại `0f36ffb`. Sau đó bản vá 1.0.1 được chuẩn bị theo yêu cầu, như ghi ở cuối tài liệu. Không push, tạo tag hoặc phát hành trong các lượt này.

**Nguyên nhân và thay đổi**

FC-07: `FileActions.UndoAsync` chỉ kiểm tra đường dẫn đích còn tồn tại và nguồn cũ chưa có mục khác. `MovedStep` và `IntoNewFolderStep` nay giữ dấu của từng mục thực sự được thao tác báo đã chuyển đến, gồm toàn cây khi là thư mục. Trước khi đưa từng mục về, kiểm tra danh tính, nội dung, nguồn cũ và khả năng xác minh cùng volume. Thư mục đã bị sửa được giữ nguyên cả cây. Thư mục chứa do thao tác tạo cũng được kiểm tra trước khi xóa rỗng.

FC-08: `ItemMark` cũ chỉ có loại mục, kích thước và thời gian; thư mục không có dấu danh tính. Dấu mới thêm SHA-256 của luồng dữ liệu chính và danh tính do lớp Windows cung cấp: số volume, file ID 128 bit và ngày tạo lấy từ handle. Kiểm tra lại danh tính sau khi đọc và kiểm tra lại metadata của tệp sau khi băm; tất cả việc đọc cây và nội dung chạy ngoài luồng UI. Nếu không đọc được hoặc không xác minh được thì giữ lại, không lùi về phép so sánh metadata. Với thư mục chép, chỉ gửi từng tệp hợp lệ vào Thùng rác, rồi xóa từng thư mục đã xác minh còn rỗng; không gửi cả cây vào Thùng rác. Không đụng tới mục nằm trong một thư mục đã bị thay thế.

FC-09: lịch sử cũ lấy bước ra trước khi biết kết quả. Nay chỉ thay hoặc bỏ đúng bước đang xử lý khi đã có kết quả. Mỗi lần gọi Shell xử lý một mục; phần xác nhận đã xong được bỏ khỏi phần chờ. Phần thất bại còn nguyên được giữ cho lần thử lại, không chạy lại phần đã xong. Hai lần Ctrl+Z đồng thời bị chặn. Bước mới thêm trong khi chờ Windows không bị xóa nhầm. Đổi tên nhiều mục giữ các đường dẫn thực tế còn chờ; kết quả khôi phục Thùng rác có lỗi tổng hợp được giữ như bước không rõ kết quả, vì giao diện hiện có không trả biên nhận từng mục.

`UncertainStep` giữ thông tin và chặn tự động chạy lại hoặc đi xuống bước cũ hơn khi không phân biệt chắc được phần đã thực hiện. Nó không có thao tác bỏ qua mới trong giao diện; người dùng phải kiểm tra tệp thủ công, và lịch sử này chỉ tồn tại trong phiên chạy.

Các tệp chính: `Core/UndoHistory.cs`, `Core/FileActions.cs`, `Interop/UndoIdentity.cs`, `desktop/Platform/DesktopFileShell.cs`, `languages/vi.json`. Bộ thử dùng thêm `tests/FoldCall.Tests/UndoSafety.cs`, hai chương trình chạy thử và mục liên kết biên dịch trong hai `.csproj`. `tests/FoldCall.DesktopTests/Tests.cs` có ca bấm Ctrl+Z thật để kiểm tra giữ mục thay thế, hiển thị lỗi và thử lại mục bị chặn. Hai điểm bổ sung của `IFileShell` là cần thiết để phần Core hỏi danh tính và khả năng xác minh di chuyển mà không chứa lệnh Windows.

**Các phương án đã đối chiếu**

| Phương án | Kết luận |
| --- | --- |
| Chỉ đường dẫn, kích thước và thời gian | Bị bác bằng các ca tái hiện trước sửa. |
| Chỉ SHA-256 | Không phân biệt được thư mục rỗng bị thay hoặc tệp khác có cùng nội dung. |
| Chỉ mã danh tính | Không phát hiện việc ghi nội dung mới vào chính tệp đó. Mã có thể được tái sử dụng sau khi xóa. |
| Giữ handle lâu trong lịch sử | Bị loại: thí nghiệm thư mục tạm trên máy này cho thấy giữ handle con làm `Directory.Move` thư mục cha bị từ chối; giữ handle gốc riêng thì không. Tránh gây tác động lên thao tác di chuyển khác của người dùng. |
| Danh tính NTFS, ngày tạo, metadata và SHA-256; handle ngắn hạn | Phương án được thực hiện. Khắc phục các ca đã tái hiện trong phạm vi kiểm chứng; còn giới hạn thời gian và hệ thống tệp bên dưới. |

Trên Windows, chỉ chấp nhận danh tính từ volume NTFS cục bộ đã mở thực tế, qua `GetFileInformationByHandleEx`; không suy từ ký tự ổ hoặc coi ReFS, FAT/exFAT, SMB là tương đương. Đường dẫn liên kết/junction được giữ lại khi hoàn tác. Trước khi đưa về, mở và so sánh volume thật của nơi đi và thư mục nguồn cũ. Hoàn tác khác volume bị từ chối trước lệnh di chuyển; thao tác di chuyển ban đầu vẫn hoạt động.

**Kết quả trước và sau sửa**

Lượt này đã chạy bộ lõi trước sửa: **96/96 đạt**. Sau khi thêm chín ca hồi quy đầu tiên nhưng chưa sửa mã: **98 đạt, 7 thất bại**. Bảy thất bại là thay tệp đích di chuyển, thay thư mục đích di chuyển, thay mục trong thư mục mới, sửa bản chép cùng kích thước và mốc thời gian, thay thư mục rỗng, thử lại di chuyển bị chặn, và thử lại hoàn tác nhiều mục thành công một phần. Đây là phép thử Core với Shell giả; không nhận là đã chạy lại Windows trước sửa. Bằng chứng Windows trước sửa nằm trong bản chuyển giao của người dùng.

Kết quả sau sửa, bao gồm lượt chạy đầy đủ ngày 30/12/2026:

| Nhóm | Kết quả | Ranh giới |
| --- | --- | --- |
| Core | **115/115 đạt** | Kết quả lượt triển khai trước: 96 ca cũ và 19 ca hồi quy mới; có danh tính Windows thật và Shell giả, lỗi có chủ ý. Lượt kiểm thử đầy đủ Desktop/UI không đổi mã và không chạy lại Core. |
| Windows trực tiếp, `--undo-safety` | **20/20 đạt** | 19 ca hồi quy dùng `IFileOperation` cho thao tác đầu và `SHFileOperation` cho các lần đưa về bình thường, cùng một ca chuyển tệp và thư mục giữa hai volume NTFS thật. Thùng rác giả; một số lỗi và kết quả không rõ được tiêm có chủ ý, không phải mọi lỗi đều do Windows tạo. |
| Desktop toàn bộ | **63/63 đạt, 0 lỗi** | Chạy tất cả mục trong `Tests.All`, không lọc tên hoặc chia phần. Bao gồm 7 ca liên quan Ctrl+Z đã kiểm tra riêng trước đó. Có nhánh tự thoát theo môi trường bên dưới; runner vẫn tính các mục đó là đạt. |
| UI riêng tiến trình toàn bộ | **31/31 đạt, 0 lỗi, 0 bỏ qua** | Không lọc tên; gồm kéo thả Explorer, tên trùng, lỗi tệp bị khóa, hộp Open/Save, desktop ảo, bộ sưu tập và Ctrl+Z. |
| Build Desktop và hai dự án thử giao diện | Đạt | Còn cảnh báo có sẵn về `Bitmap.Save` và vị trí gọi `WinMerge.Find`; không sửa ngoài phạm vi. |

Các ca mới còn kiểm tra tệp không đọc được rồi giải phóng, mất danh tính lúc ghi dấu và lúc hoàn tác, ghi dấu hỗn hợp có mục không xác minh được, giữ dữ liệu thêm/sửa trong thư mục chép, thư mục di chuyển bị sửa, mục nguồn cũ bị tệp khác chiếm, thất bại Thùng rác từng phần, hai Ctrl+Z đồng thời và kết quả di chuyển không rõ không chạy lại.

**Lượt kiểm thử đầy đủ ngày 30/12/2026**

Baseline và mã được chạy: `452056502248a29037308d66ce3285b9e5089f83`, cây làm việc và vùng stage sạch. Môi trường: Windows build `10.0.19045.0`, .NET SDK `10.0.301`, cấu hình Debug, một màn hình, không đặt biến `CI`. Đã build lại Desktop cùng hai dự án thử trước khi chạy. Chạy Desktop và UI tuần tự ngoài sandbox, tránh tranh chuột và bàn phím; cả hai kết thúc với mã thoát 0. Sau đó chạy lại `--undo-safety`: **20 đạt, 0 lỗi**, mã thoát 0, gồm trường hợp tệp và thư mục chuyển giữa hai volume NTFS thật. Không phát hiện lỗi liên quan cần sửa; lượt này chỉ cập nhật báo cáo.

Giới hạn nhánh bên trong Desktop, dù runner báo 63 mục đạt:

- Máy chỉ có một màn hình: ca `Windows return to a second monitor` thoát trước nhánh màn hình thứ hai.
- Không đặt `CI`: `StartAtSignIn` không thay thư mục Startup của người dùng; `CreateAndDelete` dừng sau tạo thư mục; `UndoFileWork` không chạy phần xóa rồi khôi phục từ Thùng rác; `SearchSameNames` không chạy phần xóa/khôi phục. Các phần chép, di chuyển, đổi tên và hoàn tác trước đó trong những ca này vẫn được chạy.
- Không bật `CI` để vượt các điều kiện trên trên máy cá nhân. Nhánh Startup, xóa/khôi phục có điều kiện và màn hình thứ hai vẫn cần môi trường kiểm thử thích hợp; không coi chúng đã đạt chỉ từ nhãn của runner.

UI không có ca `TestSkipped` nào trong lượt này. Ca kéo từ ổ khác của UI dùng `subst`, nên riêng ca đó không chứng minh chuyển giữa hai volume thật; bằng chứng hai volume NTFS thật đến từ `--undo-safety`.

Log đầy đủ được giữ cục bộ trong các đường dẫn dưới đây. Chúng nằm trong `bin/`, được Git bỏ qua và không nằm trong commit báo cáo:

- `tests/FoldCall.DesktopTests/bin/verification-full-4520565.log`
- `tests/FoldCall.UiTests/bin/verification-full-4520565.log`
- `tests/FoldCall.DesktopTests/bin/verification-undo-4520565.log`

Mọi dữ liệu kiểm thử là dữ liệu tổng hợp trong thư mục tạm; ca khác volume tạo thư mục tạm tên ngẫu nhiên trên volume NTFS thứ hai rồi dọn. Nhóm Windows trực tiếp dùng Thùng rác giả. Các ca Desktop/UI dùng Shell của ứng dụng thật và có thể đưa tệp thử vào Thùng rác Windows; không dọn hoặc khôi phục các mục sẵn có của người dùng trong Thùng rác. Nhánh thử khôi phục xóa thật của Desktop chỉ chạy khi có biến `CI`, nên các lượt chạy cục bộ này không xác minh nhánh đó.

NuGet trong sandbox có lỗi TLS và không thấy các gói của tài khoản người dùng. Đã restore bằng kho gói có sẵn tại `C:\Users\Sheeplark\.nuget\packages`, không đổi phụ thuộc hoặc cấu hình dự án. Thử gọi Shell thật trong sandbox bị treo; đã dừng tiến trình thử thuộc nhiệm vụ và chạy lại ngoài sandbox. Các kết quả Windows/Desktop/UI ở trên là các lượt ngoài sandbox thành công.

Các lệnh kiểm chứng chính, sau khi restore/build; lệnh Core thuộc lượt triển khai trước, các lệnh Desktop/UI toàn bộ và `--undo-safety` thuộc lượt kiểm thử đầy đủ:

```powershell
dotnet run --project tests/FoldCall.Tests --no-restore
dotnet build tests/FoldCall.DesktopTests --no-restore
dotnet run --project tests/FoldCall.DesktopTests --no-build --no-restore -- --undo-safety
dotnet run --project tests/FoldCall.DesktopTests --no-build --no-restore
dotnet build tests/FoldCall.UiTests --no-restore
dotnet run --project tests/FoldCall.UiTests --no-build --no-restore -- --exe 'C:\Users\Sheeplark\Desktop\FoldCall\desktop\bin\Debug\net10.0\FoldCall.exe' --no-countdown
```

**Giới hạn và quyết định cho 1.0.1**

Đây không phải bảo vệ tuyệt đối. [Microsoft ghi rõ file ID có thể được tái sử dụng và `ReplaceFile` có thể giữ ID](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/ns-fileapi-by_handle_file_information); ngày tạo và dấu nội dung bổ sung bằng chứng nhưng không biến ID ngắn hạn thành danh tính vĩnh viễn. Không kiểm chứng trường hợp cố ý tái tạo đồng thời toàn bộ danh tính, ngày tạo và nội dung đã ghi.

Kiểm tra và lệnh Shell vẫn là hai thao tác theo đường dẫn, có khoảng đua: mục có thể bị thay hoặc sửa sau kiểm tra, cũng như trước lần ghi dấu đầu tiên sau thao tác tạo. Không giữ khóa xuyên suốt Shell, không có hệ thống sao lưu hoặc phiên bản. Băm chỉ đọc luồng dữ liệu chính; chưa kiểm chứng luồng NTFS phụ, thay ACL hoặc các dạng thay đổi metadata ngoài dấu đang ghi. Chưa đo chi phí đọc nội dung với cây/tệp rất lớn.

ReFS, FAT/exFAT, đường dẫn mạng và liên kết chưa được chứng minh tương đương; bản sửa chủ động giữ chúng khi không có đủ bằng chứng. Hoàn tác di chuyển khác volume hiện bị từ chối, không suy từ tệp tồn tại ở nguồn để đoán đã trả về. Đã chạy toàn bộ danh sách Desktop/UI trên Windows, với giới hạn nhánh theo môi trường nêu trên; không chạy hoặc sửa bộ macOS/Linux. Không coi các kết quả này là chứng minh an toàn cho mọi thao tác Ctrl+Z, đặc biệt danh tính của các bước đổi tên hoặc khôi phục xóa khác phạm vi FC-07/FC-08.

Trước khi phát hành cần xem xét giới hạn NTFS/cùng volume và các bước không rõ kết quả chặn lịch sử, đồng thời rà soát riêng nếu yêu cầu bảo đảm mạnh hơn trước thay thế đồng thời hoặc các loại dữ liệu chưa được kiểm chứng. Việc chuẩn bị bản vá không thay đổi các giới hạn này hoặc cấp quyền xuất bản.

**Chuẩn bị 1.0.1 cục bộ — chưa phát hành**

Theo yêu cầu tiếp theo, chuẩn bị từ baseline sạch `0f36ffb5c3b9902732de3c06e9b7a5470bd8e889`. Chỉ đổi `<Version>` trong `desktop/FoldCall.Desktop.csproj` từ `1.0.0` thành `1.0.1`, đồng bộ `assemblyIdentity` trong manifest Windows thành `1.0.1.0`, thay ghi chú của bản hiện tại bằng [ghi chú 1.0.1](../packaging/release-notes.md) và cập nhật báo cáo này. Repo dùng `packaging/release-notes.md` cho changelog của mỗi bản; nội dung 1.0.0 trước đó vẫn có trong lịch sử Git.

Đã build Release bằng `dotnet build desktop/FoldCall.Desktop.csproj -c Release --no-restore`: đạt, 0 lỗi, còn cảnh báo `Bitmap.Save` có sẵn. Đã đọc và đối chiếu metadata của tệp build:

| Giá trị | Kết quả |
| --- | --- |
| Phiên bản dự án | `1.0.1` |
| Phiên bản manifest Windows | `1.0.1.0` |
| AssemblyVersion | `1.0.1.0` |
| FileVersion của EXE và DLL | `1.0.1.0` |
| ProductVersion của EXE và DLL | `1.0.1` kèm SHA nguồn do SDK thêm |

Đã đối chiếu diff với `4520565`: ngoài hai metadata phiên bản trên, mã ứng dụng và bộ thử giữ nguyên. Không chạy lại các bộ Core/Desktop/UI chỉ vì đổi số phiên bản; các kết quả 115/63/31/20 ở trên vẫn được ghi rõ là kết quả trên mã sửa trước khi đổi nhãn. Chưa tạo hoặc thử gói phân phối 1.0.1, chưa push, tạo tag hoặc phát hành. Không đổi phụ thuộc, định dạng dữ liệu hoặc giao diện.
