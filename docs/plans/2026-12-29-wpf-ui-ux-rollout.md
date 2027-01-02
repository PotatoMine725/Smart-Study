# Smart Study Planner — Triển khai UI/UX từ mock HTML sang WPF

## Goal — Mục tiêu

Người dùng mở Dashboard, biết bài cần học tiếp theo, bắt đầu học bằng một lần bấm và thấy tiến độ cập nhật khi kết thúc phiên. Có thể tìm, thêm hoặc sửa bài từ nơi đang làm việc mà vẫn giữ bộ lọc và vị trí trong danh sách.

Giữ WPF trên .NET 10, MVVM, CommunityToolkit.Mvvm, LiveChartsCore và khả năng làm việc ngoại tuyến. Dùng [mock Hôm nay](../mockups/hom-nay.html) làm chuẩn bảng màu, bố cục và tương tác, trừ các điểm nêu ở bảng quyết định bên dưới. Dữ liệu, cách tính và quyền ghi theo ứng dụng C#.

## Status — Trạng thái

**Status: in-progress** · 29/12/2026 · S01 đã có code trên nhánh `feat-ui-s01-overdue-status` ([báo cáo](../reports/2026-12-29-ui-s01-overdue-status.md)), chưa merge. Đã sửa sau review cùng ngày theo quyết định của chủ dự án.

- Mốc triển khai là `origin/dev` tại `83f2d3a`, đã có [PR #118](https://github.com/PotatoMine725/Smart-Study/pull/118) (merge 29/12/2026). Các đường dẫn của bộ tối ưu lịch bên dưới tính theo #118.
- **Mốc A** phát hành riêng bản sửa quá hạn S01. **Mốc B** hoàn tất nền token S00 và luồng chính S02–S08. **Mốc C** hoàn tất S09–S12.
- Khi phần đầu tiên được merge, chuyển sang `in-progress`, thêm liên kết vào `docs/active/README.md` và cập nhật `docs/CHANGELOG.md`. Ghi số PR thực, ngày merge và bằng chứng kiểm thử ngay tại dòng tương ứng trong bảng dưới.

### Quyết định của chủ dự án (29/12/2026)

| Chủ đề | Quyết định | Áp dụng |
|---|---|---|
| Bảng màu và bố cục | Theo mock 29/12, thay cho hình thức của các bản cũ | S02 trở đi |
| Focus Mode | Theo [bản 05/07](2026-07-05-ui-mobile-ready-polish.md): cửa sổ thường, đổi được kích thước, có nút **Ghim trên cùng**, mặc định tắt | S09 |
| Sức học tối đa | 8 giờ/ngày. Bỏ mức 10 giờ của bản 05/07 | S10 |
| Analytics | Giữ hai vùng theo [bản 20/07](2026-07-20-analytics-two-section-redesign.md), dùng màu và kiểu thẻ của mock 29/12 | S11 |
| Theme | Làm P2 TokenGen của [spec mobile](../specs/2026-10-31-mobile-companion-direction.md) trước khi đổi giao diện | S00 → S02 |

Khi merge phần đầu tiên, ghi vào bản 05/07 và 20/07 rằng phần nào được thay thế và phần nào còn hiệu lực theo bảng này.

## Slice list — 8 phase, 13 phần triển khai

Mỗi mã S là một phần có thể build, kiểm thử và phát hành độc lập sau các phụ thuộc, dự kiến một PR với một commit khi merge. Số S là mã kế hoạch. Đường dẫn mặc định thuộc `SmartStudyPlanner/`, ký hiệu `Core/` chỉ `SmartStudyPlanner.Core/`. File XAML bao gồm code-behind liên quan. Test đặt trong `SmartStudyPlanner.Tests/` theo nhóm chức năng.

| Mã | Phase | Phụ thuộc | File hoặc nhóm file chính | Điều kiện hoàn tất |
|---|---|---|---|---|
| S01 | 0 · Quá hạn | #118 | `Core/Services/TaskStatusEvaluator.cs` (mới), `ViewModels/{DashboardViewModel,QuanLyTaskViewModel,DashboardChartModels}.cs`, `Views/{DashboardPage,QuanLyTaskPage}.xaml`, `Controls/DonutChart.xaml`, `Converters/DashboardConverters.cs`, `Themes/SubjectPalette.xaml` | Nhãn, màu, số đếm, biểu đồ và tỷ lệ Top 5 cùng đúng trên giao diện hiện tại |
| S00 | 1 · Token (P2) | S01 | `tools/TokenGen/` (mới), `design-tokens.json` (mới), `Themes/{LightTheme,DarkTheme,SubjectPalette}.xaml` | Theme sinh từ token, giữ nguyên mọi key và giá trị màu hiện có |
| S02 | 1 · Giao diện chung | S00 | `design-tokens.json`, `App.xaml`, `Themes/`, `Controls/`, `Converters/` | Bảng màu 29/12 áp dụng ở cả hai theme và không làm hỏng trang cũ |
| S03 | 2 · Khung ứng dụng | S02 | `Views/MainWindow.xaml`, `Themes/SidebarStyles.xaml`, `Services/INavigationService.cs` (mới), `Services/ServiceLocator.cs` | Chọn môn mở đúng danh sách, quay lại giữ ngữ cảnh |
| S04 | 2 · Tìm kiếm và phím tắt | S03 | `Views/MainWindow.xaml`, `ViewModels/SearchViewModel.cs` (mới), `Controls/` | Tìm không dấu, mở đúng bài theo ID và dùng được bàn phím |
| S05 | 3 · Môn và bài tập | S01, S03 | `Views/{QuanLyMonHocPage,QuanLyTaskPage}.xaml`, hai ViewModel tương ứng, `Themes/StudyWorkspaceStyles.xaml` | Lọc toàn kỳ hoặc từng môn, hoàn thành và xóa đúng đối tượng |
| S06 | 3 · Trình chỉnh sửa | S04, S05 | `Controls/TaskEditorDrawer.xaml` (mới), `ViewModels/QuanLyTaskViewModel.cs`, `Views/MainWindow.xaml` | Nhập nhanh, lưu bài rồi lưu ghi chú và liên kết, thử lại không tạo bài trùng, giữ bản nháp khi lỗi |
| S07 | 4 · Định danh bài trên lịch | #118 | `Core/Models/ScheduleModels.cs`, `Core/Services/WorkloadServiceImpl.cs`, `Core/Services/Soe/ScheduleProjection.cs` | Hai đường tạo lịch giữ ID của mọi phần học và cho kết quả lịch như trước |
| S08 | 4 · Dashboard | S01, S06, S07 | `Views/DashboardPage.xaml`, `ViewModels/DashboardViewModel.cs`, `Themes/DashboardStyles.xaml`, `Services/TaskDashboardItemFactory.cs` (mới), `ViewModels/FocusViewModel.cs`, điểm mở `FocusWindow` | Học ngay một lần bấm, xem chi tiết và mở danh sách quá hạn |
| S09 | 5 · Tập trung | S08 | `Views/FocusWindow.xaml`, `ViewModels/FocusViewModel.cs` | Cửa sổ thường có nút ghim, ghi đúng phút học một lần kể cả khi thử lại, thoát an toàn khi lỗi |
| S10 | 5 · Cân bằng tải | S07, S08 | `Views/WorkloadBalancerPage.xaml`, `ViewModels/WorkloadBalancerViewModel.cs`, `Themes/WorkloadStyles.xaml` | Lịch và biểu đồ khớp sức học đã áp dụng, mở đúng ngày và bài |
| S11 | 6 · Analytics và AI | S02, S03 | `Views/{AnalyticsPage,WeightOptimizerWindow}.xaml`, hai ViewModel tương ứng, `Themes/AnalyticsStyles.xaml` | Hai vùng có phạm vi lọc rõ ràng, phân biệt hai điều kiện dữ liệu, chỉ áp dụng đề xuất khi người dùng xác nhận |
| S12 | 7 · Kiểm thử và hoàn thiện | S00–S11 | `Themes/`, `Controls/`, các View bị ảnh hưởng, `SmartStudyPlanner.Tests/`, `docs/reports/` | Qua toàn bộ tiêu chí nghiệm thu, có ảnh đối chiếu và báo cáo hồi quy |

### Phase 0 — Sửa lỗi quá hạn và chỉ số Top 5 · P0

`DashboardViewModel.GetWarningLevel` và `QuanLyTaskViewModel` đang phân loại bài chưa xong theo điểm ưu tiên. Dashboard còn tự đếm từng nhóm riêng. Bài trễ 1–3 ngày có điểm 100 nên đang mang nhãn Khẩn cấp. Bài trễ quá 3 ngày có điểm 0 nên bị gắn nhãn An toàn. Chỉ số mang tên “Hoàn thành · Top 5” cũng đang đếm số bài An toàn.

Tạo bộ phân loại thuần `TaskStatusEvaluator` trong Core. Đầu vào gồm trạng thái hoàn thành, hạn chót, điểm ưu tiên và ngày địa phương. Đầu ra là một giá trị `TaskDisplayStatus`. WPF ánh xạ giá trị sang chữ và màu. Dùng chung một ngày tham chiếu từ `IClock.Now.Date` cho cả lần tính. Xét từ trên xuống và dừng ở điều kiện đầu tiên thỏa mãn.

| Thứ tự | Điều kiện | Giá trị | Nhãn | Màu dự kiến |
|---|---|---|---|---|
| 1 | Bài đã hoàn thành, kể cả hoàn thành muộn | Done | Đã xong | Xám |
| 2 | Chưa xong và ngày hạn trước hôm nay | Overdue | Quá hạn | Đỏ đậm |
| 3 | Điểm ưu tiên ≥ 80 | Urgent | Khẩn cấp | Đỏ cam |
| 4 | Điểm ưu tiên ≥ 50 | Warn | Chú ý | Vàng cam |
| 5 | Còn lại | Safe | An toàn | Xanh lá |

- Bài đến hạn hôm nay vẫn xét theo điểm. Rủi ro do Risk Engine cung cấp độc lập. Tổ hợp **Quá hạn · Rủi ro cao · Điểm ưu tiên 0** là hợp lệ. Không đổi điểm hoặc thứ tự để sửa nhãn.
- Dùng kết quả trên cho từng dòng, số đếm trong `DashboardSummary`, `TrangThaiSegments`, chú giải, biểu đồ và các bộ lọc sau này. Mỗi bài trong học kỳ thuộc đúng một nhóm. Thêm key `SeverityOverdue` vào `SubjectPalette.xaml` và nhánh tương ứng trong `DonutChart.xaml.cs` ngay trong S01 để có thể phát hành riêng.
- `PriorityToBrushConverter` đang tô màu theo điểm, nên bài quá hạn điểm 0 vẫn có màu xanh. Chuyển màu của nhãn trạng thái ở cả hai trang sang `TaskDisplayStatus`. Thanh điểm ưu tiên của bài quá hạn dùng màu trung tính.
- Đổi KPI thành **An toàn trong Top 5**. Lấy tối đa năm bài chưa xong theo thứ tự điểm hiện tại. Chia số bài Safe cho số bài thực có trong danh sách, làm tròn đến phần trăm nguyên. Danh sách rỗng hiển thị `—`. Khi mọi bài đã xong vẫn hiển thị tổng kết học kỳ.
- Làm mới sau khi sửa hạn, hoàn thành, xóa, qua nửa đêm địa phương và khi kích hoạt lại ứng dụng sau khi ngủ. Chỉ cập nhật dữ liệu hiển thị, giữ nội dung đang sửa, gỡ đăng ký sự kiện khi đóng. Tiêm `IClock` vào hai ViewModel.
- Cột `MucDoCanhBao` đã có trong database và là trường dẫn xuất. Luôn tính lại nhãn khi hiển thị, không đọc giá trị đã lưu để quyết định. Không ghi database chỉ vì chuyển ngày và không tăng phiên bản đồng bộ.

**Kiểm thử trước khi sửa.** Cố định ngày 29/12/2026 với bộ mẫu của mock. Trong 14 bài phải có 9 Quá hạn, 1 Chú ý, 4 Đã xong, 0 Khẩn cấp và 0 An toàn. Top 5 gồm 4 Quá hạn và 1 Chú ý, tỷ lệ An toàn là 0% thay cho 80%. Kiểm tra hạn hôm qua, hôm nay, ngày mai ở điểm 0, 49,99, 50, 79,99, 80. Kiểm tra bài đã xong, Top 5 có 0–4 bài và app mở qua đêm khi đang sửa bài.

### Phase 1 — Token và hệ thống giao diện dùng chung · P0

**S00 — P2 TokenGen, không đổi hình ảnh.** Tạo `design-tokens.json` và `tools/TokenGen` theo U-1, U-2 của spec mobile. Công cụ sinh ResourceDictionary cho WPF, đầu ra Avalonia có thể thêm khi làm P3. Lấy đúng giá trị màu hiện tại, gồm cả `SeverityOverdue` của S01, làm đầu vào ban đầu. Test so sánh tập key và giá trị trước và sau, đồng thời báo lỗi khi file sinh ra lệch với JSON. PR này chỉ đụng `Themes/`, `tools/`, file token và test.

**S02 — Áp dụng bảng màu 29/12.** Đổi giá trị trong `design-tokens.json` rồi sinh lại theme. Giữ tên key cũ để không vỡ binding, chỉ thêm key khi thiếu vai trò.

| Key | Sáng | Tối | Nguồn trong mock |
|---|---|---|---|
| `AppBackground` | `#F5F8F8` | `#12201F` | `--bg` |
| `CardBackground`, `StatCardBackground`, `SidebarBackground` | `#FFFFFF` | `#1C2D2C` | `--paper` |
| `PrimaryText` | `#1C3034` | `#E8F3EF` | `--ink` |
| `SecondaryText` | `#617479` | `#AABFBB` | `--muted` |
| `BorderColor`, `SidebarBorder` | `#E0E8E8` | `#334A48` | `--line` |
| `AccentColor`, `AccentText`, `SidebarActiveText` | `#116752` | `#88E0BC` | `--primary` |
| `SidebarActiveBackground` | `#E1F3EB` | `#23483E` | `--mint` |
| `OnAccentText` (mới) | `#FFFFFF` | `#112F25` | chữ trên nút chính |
| `SeverityOverdue` | `#C93757` | `#C93757` | nhóm Quá hạn |
| `SeverityUrgent` | `#EA7947` | `#EA7947` | nhóm Khẩn cấp |
| `SeverityWarn` | `#E3A447` | `#E3A447` | nhóm Chú ý |
| `SeveritySafe` | `#209778` | `#47BA98` | `--green` |
| `SeverityDone` | `#8294A7` | `#93A8BB` | `--shade` |

- Các key còn lại lấy từ vai trò tương ứng trong mock. Tách `SeveritySafe` và `SeverityDone` theo theme vì mock dùng hai giá trị.
- `SubjectColor1..6` lấy sáu màu đầu trong `palette` của mock. Bỏ màu thứ bảy vì gần trùng màu An toàn. Giữ cách chọn màu theo tên môn.
- Chữ phải đạt tương phản 4,5:1 theo U-5. Nhãn Khẩn cấp trong mock (`#BD4939` trên `#FFEDE8`) chỉ đạt 4,44:1, nên dùng `#B34334`.
- Chuyển các mã màu viết cứng trong `Converters/` và style dùng chung sang token. Mã màu trong từng trang được dọn ở phần sửa trang đó. Rà các nút dùng chữ trắng trên `AccentColor` và đổi sang `OnAccentText`.
- Định nghĩa thêm chữ, khoảng cách, bo góc, kích thước và các trạng thái trỏ chuột, chọn, nhấn, vô hiệu hóa, focus bàn phím. Trạng thái luôn có nhãn văn bản.
- Dùng Style, ControlTemplate và DataTemplate cho `StatusBadge`, `SubjectIndicator`, `TaskRow`, `SectionCard`, `IconButton` và `EmptyState`. Tách `SideDrawer`, `ToastHost` và `ConfirmDialog` khi cần quản lý hành vi riêng. Chuyển dần từng trang sang tài nguyên mới.

### Phase 2 — Khung ứng dụng và thao tác nhanh · P0

- Sidebar gồm học kỳ hiện tại, Dashboard, Môn học & bài tập, Cân bằng tải, Analytics, Trọng số AI, danh sách môn kèm số bài, Lưu tiến trình và Giao diện. Thanh trên cùng đặt tiêu đề, tìm kiếm và Thêm bài. Thu gọn sidebar còn biểu tượng khi cửa sổ hẹp hơn 1100. Hạ kích thước tối thiểu của `MainWindow` từ 900×600 xuống 680×480 để dùng được ở mức scaling cao.
- Nút Lưu tiến trình hiện chỉ chạy khi đang ở Dashboard. Chuyển lệnh lưu về khung ứng dụng để nút và `Ctrl+S` chạy ở mọi trang.
- `INavigationService` của WPF nhận trang đích, ID môn, ID bài và bộ lọc. Lưu tab, vị trí cuộn và phần tử đang chọn khi quay lại. Chọn môn mở thẳng danh sách bài. Giữ nguyên Setup, khay hệ thống và quy trình lưu học kỳ.
- Tìm tên bài, tên môn hoặc ghi chú trong học kỳ hiện tại, bỏ qua hoa thường và dấu tiếng Việt, kể cả đ/d. Enter mở kết quả đầu tiên. Dùng ID để phân biệt bài trùng tên. S04 dùng màn hình chỉnh sửa hiện có, S06 chuyển cùng lệnh sang bảng bên phải.

| Phím | Hành vi |
|---|---|
| `/` hoặc `Ctrl+K` | Mở tìm kiếm |
| `N` hoặc `Ctrl+N` | Thêm bài, chọn sẵn môn nếu có |
| `Ctrl+S` | Lưu form đang mở, nếu không có form thì lưu tiến trình |
| `Ctrl+Enter` | Xác nhận form hiện tại |
| `Esc` | Đóng lớp trên cùng, kiểm tra thay đổi chưa lưu và trả focus về nơi mở |

Không bắt phím đơn trong ô nhập. Không để phím tắt toàn cục tác động cửa sổ chính khi Focus Mode hoặc hộp thoại đang mở.

### Phase 3 — Môn học, bài tập và trình chỉnh sửa · P0

- Tab **Môn học** hiển thị màu, tín chỉ, số bài và tiến độ. Giữ thêm, sửa, xóa môn. Tab **Bài tập** lọc theo môn hoặc toàn kỳ, kết hợp Tất cả, Chưa xong, Quá hạn, Đã hoàn thành. Chưa xong bao gồm Quá hạn. Sắp xếp theo điểm ưu tiên.
- Mở cùng một bảng chỉnh sửa từ danh sách, tìm kiếm và Dashboard. Luồng nhập gồm chọn môn → nhập tay hoặc dán thông báo → Tự điền → kiểm tra tên, hạn, loại sự kiện, độ khó 1–5 → ghi chú và liên kết → Lưu. Nếu chưa có môn, cho phép tạo môn rồi quay lại form.
- Tái sử dụng parser và danh mục sự kiện thật. Tự điền chỉ cập nhật thông tin cốt lõi, cần người dùng xác nhận trước khi ghi. Cho phép thêm, mở, sao chép và xóa liên kết. Báo lỗi ngay cạnh trường sai. Nút Lưu luôn trong vùng nhìn thấy.
- Giữ bản nháp riêng. Khi đóng có thay đổi, đưa ra **Lưu / Bỏ thay đổi / Sửa tiếp**. Chặn lưu lặp. Giữ hai bước lưu theo [ruling 16/10](../specs/2026-10-16-fence-slice5-owner-rulings.md): `LuuHocKyAsync` lưu bài, sau đó `ITaskEditorRepository.SaveEditorAsync` lưu ghi chú và liên kết trong một giao dịch riêng. Không đổi chữ ký hiện có. Chỉ đóng form khi cả hai bước thành công.
- Nếu một bước lỗi hoặc bị từ chối do xung đột, giữ form và bản nháp. Nếu bài mới đã lưu mà bước hai lỗi, lần thử lại phải cập nhật đúng bài đó.
- Sửa lỗi hiện có: `ThemTask` bỏ qua `SaveEditorAsync` khi ghi chú trống và không còn liên kết, nên xóa hết nội dung cũ không được lưu. Khi sửa bài đã có, luôn gọi bước hai. Thêm test xóa ghi chú và liên kết cuối cùng.
- Hoàn thành trực tiếp từ dòng bài tập. Xác nhận trước khi xóa môn hoặc bài, nêu phạm vi ảnh hưởng. Giữ đường lưu học kỳ, kiểm tra xung đột và khôi phục trạng thái hiện có. Chỉ báo thành công sau khi ghi thành công. Hoãn Hoàn tác sau xóa cho đến khi có cơ chế phục hồi đầy đủ.

### Phase 4 — Dashboard và bắt đầu học · P0

**S07 phải đi trước thao tác trực tiếp trên lịch.** `ScheduledItem` có `MaTask` nhưng `ScheduledTask` phục vụ hiển thị đang mất ID. Bổ sung `Guid MaTask` vào `ScheduledTask`, truyền từ bài gốc qua cả đường lịch cơ sở và `ScheduleProjection` của #118, kể cả khi gộp, chia phần hoặc quay về lịch dự phòng. Giữ chữ ký `IWorkloadService`. Nếu ID không còn hợp lệ, làm mới lịch và thông báo. Không suy ra ID từ tên hoặc hậu tố “Phần n”.

| Thứ tự | Cột chính | Cột phụ |
|---|---|---|
| 1 | Kế hoạch hôm nay, minh họa tĩnh, bài tiếp theo, Học ngay và Chi tiết | An toàn trong Top 5, số bài, phút đã xếp, chuỗi ngày học |
| 2 | Các phần học còn lại hôm nay | Biểu đồ trạng thái và chú giải có thể chọn Quá hạn |
| 3 | Top 5 với hạn, mức cảnh báo, điểm, rủi ro, thời gian và thao tác | Gợi ý thích nghi dẫn đến môn liên quan |
| 4 | Biểu đồ thời gian kỳ vọng so với thực tế và khối lượng bài theo môn | |

- Dùng lịch của đúng ngày địa phương. Nếu hôm nay trống, hiển thị **Thêm bài** và **Xem lịch**. Học ngay mở đúng bài và chạy đồng hồ một lần, thêm tham số tự bắt đầu cho `FocusViewModel`. Chi tiết mở bảng sửa. Đi tới mở đúng môn, cuộn tới bài và đặt focus.
- `FocusWindow` cần `TaskDashboardItem` có `PredictedMinutes`, `Confidence` và `IsMLPrediction`. Lịch có thể chứa bài ngoài Top 5, nên tạo item theo `MaTask` qua `TaskDashboardItemFactory` dùng chung cho Dashboard và Cân bằng tải. Test một bài ngoài Top 5 vẫn ghi đủ dự đoán vào `StudyTimeOutcomeLog`.
- Bài trễ quá 3 ngày có điểm 0 nên không được xếp lịch. Hiển thị dòng **N bài trễ quá 3 ngày chưa được xếp lịch** ở Dashboard và Cân bằng tải, bấm vào mở bộ lọc Quá hạn.
- Chọn Quá hạn mở tab Bài tập với bộ lọc Quá hạn trên toàn kỳ. Hiển thị số phút đã học từ lịch sử, số phút cần thêm từ dự đoán hoặc giá trị dự phòng, phút hôm nay từ lịch và kỳ vọng từ ước lượng hiện có. Đánh dấu dự đoán AI bằng ký hiệu kèm giải thích.
- So sánh đầu ra lịch trước và sau S07 với cùng dữ liệu, cho phép khác duy nhất trường ID mới. Kiểm tra hai bài trùng tên trong cùng môn, khác môn và một bài có nhiều phần.

### Phase 5 — Focus Mode và Cân bằng tải · P1

**S09 — Focus Mode.** Dùng cửa sổ thường, đổi được kích thước, không mở toàn màn hình. Nút **Ghim trên cùng** bật tắt `Topmost`, mặc định tắt. Giữ `ShowDialog` để mỗi lần chỉ có một phiên. Cửa sổ thường có nút X, nên đóng bằng X hoặc Alt+F4 phải đi qua cùng luồng với Thoát khẩn cấp để không mất phút học. Bố cục và màu theo mock 29/12. Thứ tự hiển thị gồm môn và bài, đồng hồ, trạng thái học/nghỉ, ghi chú, tài liệu, Tạm dừng/Tiếp tục, Xong bài và Thoát khẩn cấp. Giữ chu kỳ Pomodoro hiện có. Chỉ ghi phút học trọn vẹn, loại thời gian nghỉ và tạm dừng. Hết phiên hoặc hết một phần lịch vẫn giữ bài chưa xong cho đến khi người dùng chọn Xong bài.

Hiện tại `ThoiGianDaHoc` tăng trước khi ghi log, nên lưu lỗi rồi bấm lại sẽ cộng phút hai lần. Sửa như sau:

- Chốt kết quả phiên một lần, gồm số phút, `StudiedMinutesSoFar` và ID cố định cho hai bản ghi `StudyTimeOutcomeLog`, `StudyLog`.
- Ghi nhớ bước đã xong. Lần thử lại chỉ chạy bước còn thiếu. Chỉ tăng `ThoiGianDaHoc` và chuỗi ngày học một lần, sau khi hai log đã ghi.
- Phiên dưới một phút mà thoát thì không ghi `StudyLog`. Bấm Xong bài vẫn ghi log 0 phút để giữ dấu hoàn thành cho Analytics.

Khi kết thúc, cập nhật log, chuỗi ngày học, Dashboard và lịch. Kiểm thử phiên dưới một phút, lưu thất bại, lỗi ở từng bước ghi rồi thử lại không ghi trùng, đóng bằng nút X, bật tắt ghim và thoát khẩn cấp vẫn đóng được khi tự lưu lỗi.

**S10 — Cân bằng tải.** Slider 1–8 giờ/ngày, bước 1 giờ, khớp giới hạn trong `WorkloadServiceImpl`. Dùng `CapacityHours` cho giá trị chọn, `RenderedCapacityHours` cho biểu đồ hiện tại và `IsScheduleStale` cho cảnh báo chưa áp dụng. Khi chỉnh slider, chỉ cập nhật lịch sau khi chọn **Xếp lịch lại**. Dùng đường giới hạn và nhãn ngày đầy. Chọn cột để cuộn tới ngày, mở chi tiết hoặc học theo ID. Thông báo thành công bằng toast.

Dashboard và Cân bằng tải cùng dùng kết quả từ dịch vụ xếp lịch của #118. Với một bài còn 117 phút, đủ thời gian trước hạn và không có bài cạnh tranh, kiểm tra giới hạn 1 giờ cho 60 + 57 phút, 2 giờ cho 117 phút. Kiểm tra riêng nhánh dự phòng của bộ tối ưu và bài trễ 1–3 ngày. Bài trễ quá 3 ngày không có trong lịch.

### Phase 6 — Analytics và Trọng số AI · P1

- Một trang cuộn, chia hai vùng có tiêu đề. Bộ lọc 7/30/90 ngày nằm trên cùng và áp dụng cho cả hai vùng.

| Vùng | Nội dung | Bộ lọc môn |
|---|---|---|
| Theo môn | Bộ chọn môn, thời gian học theo ngày, tiến độ của môn đang chọn | Có |
| Toàn học kỳ | Tổng kết tuần, điểm năng suất, gợi ý tiếp theo, bản đồ nhiệt, bảng so sánh các môn | Không |

- ViewModel tách dữ liệu theo môn và dữ liệu toàn kỳ. Khi môn đang chọn không có dữ liệu, chỉ vùng Theo môn hiện trạng thái trống. Hiển thị rõ khoảng thời gian của từng biểu đồ. Kết quả tải cũ không được ghi đè bộ lọc mới.
- Phân biệt đang tải, chưa có lịch sử, không có kết quả theo bộ lọc và lỗi tải. Mỗi trạng thái có hành động phù hợp. Không đưa giá trị boolean hoặc tên enum nội bộ lên UI.
- Sidebar và Analytics mở cùng cửa sổ Trọng số AI. Tách hai điều kiện dữ liệu và hiển thị số còn thiếu theo đúng đơn vị:
  - **Đề xuất trọng số:** code đếm tổng số bài chưa xóa (ít nhất 5), không phải bài có lịch sử học. Độ tin cậy còn phải đạt 0,60, tính từ số bài và số phút học trong 30 ngày. Sửa thông báo hiện tại trong `WeightOptimizerViewModel` và không dùng câu “5 bài có lịch sử” của mock.
  - **Huấn luyện lại:** nút bật khi học kỳ có ít nhất 50 `StudyLog`, nhưng dữ liệu thật lấy từ `StudyTimeOutcomeLog`. Nếu nguồn này chưa đủ 50 dòng, app huấn luyện bằng dữ liệu giả lập. Hiển thị số dòng thật và báo rõ trường hợp này trước khi chạy.
- Cho phép làm mới, so sánh trọng số hiện tại với đề xuất thật và áp dụng sau xác nhận. Giữ kiểm tra độ tin cậy hiện có. Kiểm thử 49/50 `StudyLog`, 49/50 `StudyTimeOutcomeLog`, 4/5 bài, đủ 5 bài nhưng độ tin cậy dưới 0,60, và đổi môn không làm thay đổi vùng Toàn học kỳ.

### Phase 7 — Hoàn thiện và hồi quy · P1

- Kiểm tra cửa sổ ở kích thước tối thiểu 680×480, màn 1366×768 ở scaling 100% và 125%, màn 1920×1080 ở scaling 100%, 125%, 150% và 200%. Thử cả hai theme. Khi cửa sổ hẹp hơn 850, Dashboard chuyển một cột, giữ kế hoạch hôm nay đầu tiên và thao tác chính trong tầm nhìn.
- Thử tên dài, tiếng Việt, bài trùng tên, nhiều môn, danh sách lớn, học kỳ trống, toàn bài đã xong và toàn bài quá hạn. Dùng virtualization cho danh sách dài. Kiểm tra cuộn, tìm kiếm và đổi trang liên tục.
- Kiểm tra Tab, Shift+Tab, Enter, Esc, phím tắt, focus sau khi đóng bảng, tên hỗ trợ đọc màn hình cho nút biểu tượng và khả năng hiểu trạng thái khi bỏ màu.
- Ghi ảnh giao diện so với mock và kết quả kiểm thử thủ công vào báo cáo trong `docs/reports/`. Nêu riêng mọi khác biệt cần giữ để bảo vệ dữ liệu hoặc tuân thủ hành vi WPF.

## Pre-edit checklist — Trước khi sửa từng phần

- [ ] Xác nhận nhánh nền đã có #118, kiểm tra thay đổi có sẵn và phạm vi dự kiến của phần đang làm.
- [ ] Dùng code-review-graph trước khi đọc mã, kiểm tra luồng ảnh hưởng và test hiện có. Kiểm tra thêm XAML binding, lệnh và trigger mà đồ thị không nhận diện.
- [ ] Chạy `gitnexus_impact` hướng `upstream` cho từng symbol sẽ sửa. Báo caller trực tiếp, luồng chịu ảnh hưởng và mức rủi ro trước khi sửa. Cảnh báo riêng nếu HIGH hoặc CRITICAL. Nếu UNKNOWN, đối chiếu tham chiếu thực tế. Làm mới chỉ mục khi cũ.
- [ ] Với S00, S01, S06, S07 và S09, thêm ca kiểm thử tái hiện lỗi hoặc hành vi cần bảo vệ trước khi thay đổi. Dùng dữ liệu thử nghiệm biệt lập.

## Acceptance gates — Điều kiện merge và phát hành

| Luồng | Mục tiêu |
|---|---|
| Dashboard → bắt đầu học bài tiếp theo | 1 lần bấm, đồng hồ chạy |
| Trang chính bất kỳ → mở form thêm bài | 1 lần bấm hoặc 1 phím tắt |
| Sidebar → bài tập một môn | 1 lần bấm |
| Dashboard → sửa bài hoặc lọc bài quá hạn | 1 lần bấm cho mỗi hành động |
| Danh sách → hoàn thành bài | 1 lần bấm |
| Biểu đồ tải → lịch chi tiết của ngày | 1 lần bấm |
| Mở tìm kiếm bằng bàn phím | 1 phím tắt |
| Bài quá hạn chưa xong bị gắn nhãn An toàn | 0 trên mọi màn hình |

Mục tiêu số lần bấm áp dụng khi đã có dữ liệu cần thiết và không có bản nháp cần xác nhận. Giữ xác nhận cho thao tác có thể làm mất dữ liệu.

- [ ] Mỗi phần đạt điều kiện tại bảng S00–S12. Test tập trung vào phần thay đổi chạy qua. Kiểm tra trang liên quan ở cả hai theme.
- [ ] Trên Windows có .NET 10, chạy `rtk dotnet build SmartStudyPlanner.slnx` và `rtk dotnet test SmartStudyPlanner.slnx --no-build`. Build thành công, toàn bộ test qua.
- [ ] Trước commit, chạy `gitnexus_detect_changes`, đối chiếu diff và các luồng ảnh hưởng với phạm vi dự kiến. Không kèm thay đổi ngoài phần đang xét.
- [ ] Trước mốc C, kiểm tra xuyên suốt nhập bài → xếp lịch → học → ghi nhận → Analytics, cùng các nhánh lỗi lưu, xung đột, qua ngày, đóng mở ứng dụng và khôi phục dữ liệu.
- [ ] Nếu phát hiện hồi quy, dừng phát hành phần lỗi, hoàn tác các phần phụ thuộc theo thứ tự ngược rồi kiểm tra lại mốc gần nhất. Giữ S01 khi hoàn tác bố cục mới.

## Out of scope — Ngoài phạm vi

- Đổi framework, nhúng HTML bằng WebView, thêm thư viện UI hoặc đưa dữ liệu mẫu và cơ chế lưu của trình duyệt vào WPF.
- Migration database, thay đổi giao thức đồng bộ, bỏ cơ chế bảo vệ giao dịch hoặc xung đột.
- Thay đổi thứ tự ưu tiên bài quá hạn, công thức điểm, Risk Engine, thuật toán xếp lịch, ML.NET, ngưỡng và quy trình huấn luyện.
- Xây dựng cơ chế hoàn tác thao tác xóa xuyên giao dịch hoặc mở rộng sang ứng dụng di động. S00 chỉ chuẩn bị token dùng chung.
