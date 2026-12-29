using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartStudyPlanner.Core.Parsing.Contracts;
using SmartStudyPlanner.Core.Parsing.Models;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Models.Telemetry;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.Services.Telemetry;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Threading.Tasks;

namespace SmartStudyPlanner.ViewModels
{
    public partial class QuanLyTaskViewModel : ObservableObject
    {
        public HocKy HocKyHienTai { get; set; }

        /// <summary>Môn của bài. Khi thêm bài mới, người dùng chọn được môn khác.</summary>
        [ObservableProperty] private MonHoc monHocHienTai = null!;

        public IReadOnlyList<MonHoc> MonHocs { get; }
        private StudyTask? _taskDangSua;
        private Guid? _editingTaskId;

        private readonly IHocKyRepository _hocKyRepository;
        private readonly ITaskEditorRepository _taskEditorRepository;
        private readonly IDecisionEngine _decisionEngine;
        private readonly IStudyTelemetry _telemetry;
        private readonly IParsingOrchestrator _parsingOrchestrator;
        private readonly IDifficultyLabelLogRepository? _difficultyLogRepo;
        private readonly IClock _clock;

        // 1. DỮ LIỆU HIỂN THỊ (BINDING)
        [ObservableProperty]
        private string tieuDe;

        [ObservableProperty]
        private string tenTask = string.Empty;

        [ObservableProperty]
        private DateTime? hanChot;

        [ObservableProperty]
        private int loaiTaskIndex = 0;

        [ObservableProperty]
        private string doKho = string.Empty;

        [ObservableProperty]
        private string textNutThem = "Thêm bài";

        [ObservableProperty]
        private string vanBanNhapNhanh;
        [ObservableProperty] private bool laBaiMoi = true;
        [ObservableProperty] private string quickInputHint = "Nhận diện tên bài, hạn chót, loại sự kiện và độ khó. Kiểm tra lại trước khi lưu.";

        // M6.1 — Notes & Links
        [ObservableProperty]
        private string? noteContent;

        [ObservableProperty]
        private string newLinkTitle = string.Empty;

        [ObservableProperty]
        private string newLinkUrl = string.Empty;

        public ObservableCollection<TaskReferenceLinkItemVm> StudyLinks { get; } = [];

        // Lỗi hiện ngay cạnh trường sai
        [ObservableProperty] private string? loiTen;
        [ObservableProperty] private string? loiHan;
        [ObservableProperty] private string? loiLienKet;
        [ObservableProperty] private string? loiChung;

        /// <summary>Số phút đã học, điểm và trạng thái của bài đang sửa.</summary>
        [ObservableProperty] private string? thongTin;

        /// <summary>Bài đã có trong môn thì không đổi môn được nữa.</summary>
        [ObservableProperty] private bool choPhepChonMon = true;

        private string _moc = string.Empty;
        private bool _daTaiNoiDung = true;
        private (string Ten, DateTime Han, LoaiCongViec Loai, int DoKho) _giaTriDaLuu;

        // 2. LOA THÔNG BÁO CHO VIEW
        public Action? OnDong { get; set; }

        /// <summary>Gọi sau khi cả hai bước lưu thành công, kèm câu thông báo.</summary>
        public Action<string>? OnDaLuu { get; set; }
        public Action OnRefreshGrid { get; set; }

        public QuanLyTaskViewModel(HocKy hocKy, MonHoc monHoc)
            : this(hocKy, monHoc, ServiceLocator.Get<IHocKyRepository>(), ServiceLocator.Get<ITaskEditorRepository>(), ServiceLocator.Get<IDecisionEngine>(), ServiceLocator.Get<IStudyTelemetry>(), ServiceLocator.Get<IParsingOrchestrator>(), ServiceLocator.Get<IDifficultyLabelLogRepository>(), ServiceLocator.Get<IClock>()) { }
        public QuanLyTaskViewModel(HocKy hocKy, MonHoc monHoc, IHocKyRepository hocKyRepository, ITaskEditorRepository taskEditorRepository, IDecisionEngine decisionEngine, IParsingOrchestrator parsingOrchestrator, IClock? clock = null)
            : this(hocKy, monHoc, hocKyRepository, taskEditorRepository, decisionEngine, new NullStudyTelemetry(), parsingOrchestrator, clock: clock) { }

        public QuanLyTaskViewModel(HocKy hocKy, MonHoc monHoc, IHocKyRepository hocKyRepository, ITaskEditorRepository taskEditorRepository, IDecisionEngine decisionEngine, IStudyTelemetry telemetry, IParsingOrchestrator parsingOrchestrator, IDifficultyLabelLogRepository? difficultyLogRepo = null, IClock? clock = null)
        {
            HocKyHienTai = hocKy;
            MonHocs = hocKy.DanhSachMonHoc.Where(m => !m.IsDeleted).ToList();
            MonHocHienTai = monHoc;
            _hocKyRepository = hocKyRepository;
            _taskEditorRepository = taskEditorRepository;
            _decisionEngine = decisionEngine;
            _telemetry = telemetry;
            _parsingOrchestrator = parsingOrchestrator;
            _difficultyLogRepo = difficultyLogRepo;
            _clock = clock ?? new SystemClock();
            TieuDe = "Thêm bài tập";

            TinhDiemVaSapXep();
            _moc = NoiDungForm();
        }

        /// <summary>Điền giá trị mặc định cho form thêm bài.</summary>
        public void BatDauBaiMoi()
        {
            DoKho = "3";
            _moc = NoiDungForm();
        }

        private string NoiDungForm() => string.Join('\n', new object?[]
            {
                MonHocHienTai.MaMonHoc, TenTask, HanChot, LoaiTaskIndex, DoKho, NoteContent ?? string.Empty,
                NewLinkTitle, NewLinkUrl, VanBanNhapNhanh ?? string.Empty
            }.Concat(StudyLinks.SelectMany(l => new object?[] { l.Id, l.Title, l.Url })));

        /// <summary>Form khác với lúc mở.</summary>
        public bool CoThayDoi => NoiDungForm() != _moc;

        /// <summary>Bỏ thay đổi: trả bài về giá trị đã lưu gần nhất, phòng khi một lần lưu lỗi đã ghi
        /// giá trị mới lên bài trong bộ nhớ.</summary>
        public void HuyThayDoi()
        {
            if (_taskDangSua == null) return;
            (_taskDangSua.TenTask, _taskDangSua.HanChot, _taskDangSua.LoaiTask, _taskDangSua.DoKho) = _giaTriDaLuu;
        }

        private void GhiNhoGiaTriDaLuu(StudyTask task) => _giaTriDaLuu = (task.TenTask, task.HanChot, task.LoaiTask, task.DoKho);

        partial void OnTenTaskChanged(string value) => LoiTen = null;
        partial void OnHanChotChanged(DateTime? value) => LoiHan = null;
        partial void OnNewLinkUrlChanged(string value) => LoiLienKet = null;

        /// <summary>Tính lại điểm và nhãn khi sang ngày mới. Giữ nguyên form đang sửa, không lưu.</summary>
        public void LamMoiTheoNgay()
        {
            TinhDiemVaSapXep();
            OnRefreshGrid?.Invoke();
        }

        private void TinhDiemVaSapXep()
        {
            var today = _clock.Now.Date;
            foreach (var task in MonHocHienTai.DanhSachTask)
            {
                task.DiemUuTien = _decisionEngine.CalculatePriority(task, MonHocHienTai);
                task.MucDoCanhBao = TaskStatusPresentation.Label(TaskStatusEvaluator.Evaluate(task, today));
            }

            var danhSachDaSapXep = MonHocHienTai.DanhSachTask.OrderByDescending(t => t.DiemUuTien).ToList();
            MonHocHienTai.DanhSachTask.Clear();
            foreach (var task in danhSachDaSapXep)
                MonHocHienTai.DanhSachTask.Add(task);
        }

        /// <summary>Mã bài đang sửa, null khi đang thêm bài mới.</summary>
        public Guid? BaiDangSua => _editingTaskId;

        // 3. CÁC NÚT BẤM (COMMANDS)
        [RelayCommand]
        private void Dong() => OnDong?.Invoke();

        [RelayCommand]
        private async Task SuaTask(StudyTask taskCanSua)
        {
            if (taskCanSua == null) return;

            _taskDangSua = taskCanSua;
            _editingTaskId = taskCanSua.MaTask;
            GhiNhoGiaTriDaLuu(taskCanSua);
            _daTaiNoiDung = false;
            ChoPhepChonMon = false;
            _telemetry.Track("task_click_edit", new System.Collections.Generic.Dictionary<string, string> { ["task"] = taskCanSua.TenTask });

            NoteContent = null;
            TenTask = _taskDangSua.TenTask;
            HanChot = _taskDangSua.HanChot;
            LoaiTaskIndex = (int)_taskDangSua.LoaiTask;
            DoKho = _taskDangSua.DoKho.ToString();

            TextNutThem = "Lưu thay đổi";
            TieuDe = "Sửa bài tập";
            LaBaiMoi = false;

            ThongTin = $"Đã học {taskCanSua.ThoiGianDaHoc} phút · Ưu tiên {taskCanSua.DiemUuTien:0.##} · {taskCanSua.MucDoCanhBao}";
            _moc = NoiDungForm();

            // Load notes & links for the task being edited
            var bundle = await _taskEditorRepository.GetBundleAsync(taskCanSua.MaTask);
            bool daSua = CoThayDoi; // chữ gõ trong lúc chờ đọc dữ liệu
            NoteContent = string.IsNullOrEmpty(NoteContent) ? bundle?.Note?.Content : $"{bundle?.Note?.Content}\n{NoteContent}".TrimStart('\n');
            StudyLinks.Clear();
            if (bundle?.Links is { Count: > 0 } links)
                foreach (var l in links)
                    StudyLinks.Add(TaskReferenceLinkItemVm.FromModel(l));
            _daTaiNoiDung = true;
            _moc = daSua ? string.Empty : NoiDungForm();
        }

        [RelayCommand]
        private async Task ThemTask()
        {
            LoiTen = string.IsNullOrWhiteSpace(TenTask) ? "Nhập tên bài tập." : null;
            LoiHan = HanChot == null ? "Chọn hạn chót." : null;
            // Lưu khi chưa đọc được ghi chú cũ sẽ xóa mất ghi chú đó.
            LoiChung = _daTaiNoiDung ? null : "Chưa tải xong ghi chú và liên kết của bài. Đóng form rồi mở lại nếu vẫn thấy dòng này.";
            if (LoiTen != null || HanChot == null || LoiChung != null || !ThemLienKetDangNhap()) return;

            int doKhoInt = int.TryParse(DoKho, out int parsedDoKho) ? parsedDoKho : 1;
            if (doKhoInt < 1 || doKhoInt > 5) doKhoInt = 1;

            LoaiCongViec loaiTask = (LoaiCongViec)LoaiTaskIndex;

            StudyTask savedTask;
            bool themMoi = LaBaiMoi;
            if (_taskDangSua == null)
            {
                savedTask = new StudyTask(TenTask, HanChot.Value, loaiTask, doKhoInt)
                {
                    MaMonHoc = MonHocHienTai.MaMonHoc,
                };
                MonHocHienTai.DanhSachTask.Add(savedTask);
                _telemetry.Track("task_add");
            }
            else
            {
                _taskDangSua.TenTask = TenTask;
                _taskDangSua.HanChot = HanChot.Value;
                _taskDangSua.LoaiTask = loaiTask;
                _taskDangSua.DoKho = doKhoInt;
                savedTask = _taskDangSua;
                _telemetry.Track("task_update");
            }

            TinhDiemVaSapXep();
            OnRefreshGrid?.Invoke();
            await _hocKyRepository.LuuHocKyAsync(HocKyHienTai);
            GhiNhoGiaTriDaLuu(savedTask);

            // Ground-truth instrumentation: fire-and-forget, never blocks save
            _ = CrashLogger.Observe(LogDifficultyLabelAsync(loaiTask, doKhoInt, TenTask, savedTask.MaTask), "DifficultyLabelLog");

            // Q-1 (owner ruling 2026-10-03) read as the WHOLE command (Q-1′, owner ruling 2026-10-16):
            // edit mode is left, and the form cleared, only once the task save AND the editor save below
            // succeeded. Until then the form edits savedTask -- in create mode too (extension ruled
            // 2026-10-16), since its row now exists -- so a failed or fence-rejected step keeps the form
            // as typed (R-a, no reload, no catch) and the next click updates that task instead of
            // creating a second one.
            if (_taskDangSua == null)
            {
                _taskDangSua = savedTask;
                _editingTaskId = savedTask.MaTask;
                TextNutThem = "Lưu thay đổi";
                ChoPhepChonMon = false;
            }

            // Save notes & links (for both new and existing tasks): one fenced transaction (E2, owner
            // ruling 2026-10-16) -- all of it persists or none of it does. Always for an existing task: an
            // empty note and no links then means that the user removed them.
            var taskId = _editingTaskId ?? savedTask.MaTask;
            if (!themMoi || !string.IsNullOrEmpty(NoteContent) || StudyLinks.Count > 0)
            {
                foreach (var (vm, i) in StudyLinks.Select((vm, i) => (vm, i)))
                {
                    vm.SortOrder = i;
                    vm.MaTask = taskId;
                }
                await _taskEditorRepository.SaveEditorAsync(taskId, NoteContent, StudyLinks.Select(vm => vm.ToModel()).ToList());
            }

            RoiCheDoSuaVaDonForm();
            OnDaLuu?.Invoke(themMoi ? "Đã thêm bài." : "Đã lưu thay đổi.");
        }

        // Leave edit mode and clear the form: the end of a successful ThemTask.
        private void RoiCheDoSuaVaDonForm()
        {
            _taskDangSua = null;
            _editingTaskId = null;
            LaBaiMoi = true;
            ChoPhepChonMon = true;
            ThongTin = null;
            TextNutThem = "Thêm bài";
            TieuDe = "Thêm bài tập";

            // Dọn dẹp form
            TenTask = string.Empty;
            DoKho = string.Empty;
            HanChot = null;
            LoaiTaskIndex = 0;
            NoteContent = null;
            StudyLinks.Clear();
            NewLinkTitle = string.Empty;
            NewLinkUrl = string.Empty;
        }

        [RelayCommand]
        private void PhanTichNhapNhanh()
        {
            if (string.IsNullOrWhiteSpace(VanBanNhapNhanh)) return;

            // M8-A: ML-augmented orchestrator (heuristic + classifier) — always injected.
            ParseResult ketQua = _parsingOrchestrator.Parse(VanBanNhapNhanh);
            var (tenTask, hanChot, loai, doKho) = ketQua.ToLegacyTuple();

            // Parser chỉ điền vào core fields — không bao giờ chạm NoteContent/StudyLinks
            TenTask = tenTask;
            HanChot = hanChot;
            LoaiTaskIndex = (int)loai;
            DoKho = doKho.ToString();

            QuickInputHint = ketQua is { Source: ParseSource.MlAugmented, Confidence: { } conf }
                ? $"Đã điền. AI đoán loại sự kiện là {TaskKindLabels.Of(loai)} ({conf:P0}). Kiểm tra lại trước khi lưu."
                : "Đã điền. Kiểm tra lại trước khi lưu.";

            VanBanNhapNhanh = string.Empty;
        }

        // M6.1 — Note & Link commands

        [RelayCommand]
        private void AddLink() => ThemLienKetDangNhap();

        /// <summary>Thêm liên kết đang gõ dở. False khi địa chỉ chưa dùng được.</summary>
        private bool ThemLienKetDangNhap()
        {
            if (string.IsNullOrWhiteSpace(NewLinkUrl) && string.IsNullOrWhiteSpace(NewLinkTitle)) return true;
            if (!Uri.TryCreate(NewLinkUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                LoiLienKet = "Địa chỉ phải bắt đầu bằng http:// hoặc https://.";
                return false;
            }

            StudyLinks.Add(new TaskReferenceLinkItemVm
            {
                MaTask = _editingTaskId ?? Guid.Empty,
                Title = string.IsNullOrWhiteSpace(NewLinkTitle) ? uri.Host : NewLinkTitle,
                Url = uri.OriginalString,
                SortOrder = StudyLinks.Count,
            });
            _telemetry.Track("task_add_link");
            NewLinkTitle = string.Empty;
            NewLinkUrl = string.Empty;
            return true;
        }

        [RelayCommand]
        private void RemoveLink(TaskReferenceLinkItemVm item) => StudyLinks.Remove(item);

        [RelayCommand]
        private void OpenLink(TaskReferenceLinkItemVm item)
        {
            if (!string.IsNullOrWhiteSpace(item?.Url))
                Process.Start(new ProcessStartInfo(item.Url) { UseShellExecute = true });
        }

        [RelayCommand]
        private void CopyLink(TaskReferenceLinkItemVm item)
        {
            if (!string.IsNullOrWhiteSpace(item?.Url))
                System.Windows.Clipboard.SetText(item.Url);
        }

        [RelayCommand]
        private void ClearNote() => NoteContent = null;

        private async Task LogDifficultyLabelAsync(LoaiCongViec taskType, int finalDoKho, string inputText, Guid maTask)
        {
            if (_difficultyLogRepo == null) return;
            try
            {
                int suggested = DefaultDifficultyKeywordParser.PriorForTaskType(taskType);
                await _difficultyLogRepo.AddAsync(new DifficultyLabelLog
                {
                    Id = Guid.NewGuid(),
                    CreatedUtc = DateTime.UtcNow,
                    InputText = inputText,
                    TaskType = taskType,
                    SuggestedDoKho = suggested,
                    FinalDoKho = finalDoKho,
                    WasOverride = finalDoKho != suggested,
                    Source = "manual",
                    MaTask = maTask,
                });
            }
            catch
            {
                // Logging is an enhancement — never propagate errors to the save path.
            }
        }

        private sealed class NullStudyTelemetry : IStudyTelemetry
        {
            public void Track(string eventName, System.Collections.Generic.IDictionary<string, string>? properties = null) { }
        }
    }
}
