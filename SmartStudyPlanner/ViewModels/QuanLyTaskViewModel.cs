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
        public MonHoc MonHocHienTai { get; set; }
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
        private string tenTask;

        [ObservableProperty]
        private DateTime? hanChot;

        [ObservableProperty]
        private int loaiTaskIndex = 0;

        [ObservableProperty]
        private string doKho;

        [ObservableProperty]
        private string textNutThem = "Thêm Deadline";

        [ObservableProperty]
        private string mauNutThem = "#9B59B6";

        [ObservableProperty]
        private string vanBanNhapNhanh;
        [ObservableProperty] private bool isLoading;
        [ObservableProperty] private bool hasData = true;
        [ObservableProperty] private bool hasError;
        [ObservableProperty] private string emptyStateMessage = "Chưa có task nào cho môn học này.";
        [ObservableProperty] private string quickInputHint = "Parser chỉ tự điền thông tin cốt lõi. Hãy thêm Notes/Links ở các vùng bên dưới.";

        // M6.1 — Notes & Links
        [ObservableProperty]
        private string? noteContent;

        [ObservableProperty]
        private string newLinkTitle = string.Empty;

        [ObservableProperty]
        private string newLinkUrl = string.Empty;

        public ObservableCollection<TaskReferenceLinkItemVm> StudyLinks { get; } = [];

        // 2. LOA THÔNG BÁO CHO VIEW
        public Action OnGoBack { get; set; }
        public Action OnRefreshGrid { get; set; }

        public QuanLyTaskViewModel(HocKy hocKy, MonHoc monHoc)
            : this(hocKy, monHoc, ServiceLocator.Get<IHocKyRepository>(), ServiceLocator.Get<ITaskEditorRepository>(), ServiceLocator.Get<IDecisionEngine>(), ServiceLocator.Get<IStudyTelemetry>(), ServiceLocator.Get<IParsingOrchestrator>(), ServiceLocator.Get<IDifficultyLabelLogRepository>(), ServiceLocator.Get<IClock>()) { }
        public QuanLyTaskViewModel(HocKy hocKy, MonHoc monHoc, IHocKyRepository hocKyRepository, ITaskEditorRepository taskEditorRepository, IDecisionEngine decisionEngine, IParsingOrchestrator parsingOrchestrator, IClock? clock = null)
            : this(hocKy, monHoc, hocKyRepository, taskEditorRepository, decisionEngine, new NullStudyTelemetry(), parsingOrchestrator, clock: clock) { }

        public QuanLyTaskViewModel(HocKy hocKy, MonHoc monHoc, IHocKyRepository hocKyRepository, ITaskEditorRepository taskEditorRepository, IDecisionEngine decisionEngine, IStudyTelemetry telemetry, IParsingOrchestrator parsingOrchestrator, IDifficultyLabelLogRepository? difficultyLogRepo = null, IClock? clock = null)
        {
            HocKyHienTai = hocKy;
            MonHocHienTai = monHoc;
            _hocKyRepository = hocKyRepository;
            _taskEditorRepository = taskEditorRepository;
            _decisionEngine = decisionEngine;
            _telemetry = telemetry;
            _parsingOrchestrator = parsingOrchestrator;
            _difficultyLogRepo = difficultyLogRepo;
            _clock = clock ?? new SystemClock();
            TieuDe = $"QUẢN LÝ DEADLINE - MÔN {MonHocHienTai.TenMonHoc.ToUpper()}";

            TinhDiemVaSapXep();
            HasData = MonHocHienTai.DanhSachTask.Count > 0;
        }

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

        /// <summary>Form đang có nội dung chưa lưu, hoặc đang sửa một bài.</summary>
        public bool CoNhapLieu => _taskDangSua != null || !string.IsNullOrWhiteSpace(TenTask);

        // 3. CÁC NÚT BẤM (COMMANDS)
        [RelayCommand]
        private void QuayLai() => OnGoBack?.Invoke();

        [RelayCommand]
        private async Task XoaTask(StudyTask taskCanXoa)
        {
            if (taskCanXoa != null)
            {
                if (System.Windows.MessageBox.Show($"Xóa bài tập '{taskCanXoa.TenTask}'?", "Xác nhận", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                    await XoaTaskDaXacNhanAsync(taskCanXoa);
            }
        }

        // XoaTask after the confirmation (internal: the MessageBox cannot run in a test).
        internal async Task XoaTaskDaXacNhanAsync(StudyTask taskCanXoa)
        {
            MonHocHienTai.DanhSachTask.Remove(taskCanXoa);
            await _hocKyRepository.LuuHocKyAsync(HocKyHienTai);
            HasData = MonHocHienTai.DanhSachTask.Count > 0;

            // Owner ruling Q-1 on review #114 (2026-10-16): deleting the task being edited leaves edit mode
            // and clears the form, as a successful ThemTask does -- otherwise the next click saves the
            // editor onto a deleted task. Only after the delete persisted: a failed or rejected delete
            // leaves the task live, and the form keeps editing it.
            if (_editingTaskId == taskCanXoa.MaTask)
                RoiCheDoSuaVaDonForm();
        }

        [RelayCommand]
        private async Task HoanThanhTask(StudyTask taskDaXong)
        {
            if (taskDaXong != null && taskDaXong.TrangThai != StudyTaskStatus.HoanThanh)
            {
                taskDaXong.TrangThai = StudyTaskStatus.HoanThanh;
                TinhDiemVaSapXep();
                OnRefreshGrid?.Invoke();
                await _hocKyRepository.LuuHocKyAsync(HocKyHienTai);
            }
        }

        [RelayCommand]
        private async Task SuaTask(StudyTask taskCanSua)
        {
            if (taskCanSua == null) return;

            _taskDangSua = taskCanSua;
            _editingTaskId = taskCanSua.MaTask;
            _telemetry.Track("task_click_edit", new System.Collections.Generic.Dictionary<string, string> { ["task"] = taskCanSua.TenTask });

            TenTask = _taskDangSua.TenTask;
            HanChot = _taskDangSua.HanChot;
            LoaiTaskIndex = (int)_taskDangSua.LoaiTask;
            DoKho = _taskDangSua.DoKho.ToString();

            TextNutThem = "Cập Nhật";
            MauNutThem = "#3498DB";

            // Load notes & links for the task being edited
            var bundle = await _taskEditorRepository.GetBundleAsync(taskCanSua.MaTask);
            NoteContent = bundle?.Note?.Content;
            StudyLinks.Clear();
            if (bundle?.Links is { Count: > 0 } links)
                foreach (var l in links)
                    StudyLinks.Add(TaskReferenceLinkItemVm.FromModel(l));
        }

        [RelayCommand]
        private async Task ThemTask()
        {
            if (string.IsNullOrWhiteSpace(TenTask) || HanChot == null)
            {
                System.Windows.MessageBox.Show("Vui lòng nhập Tên bài tập và Hạn chót!", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            int doKhoInt = int.TryParse(DoKho, out int parsedDoKho) ? parsedDoKho : 1;
            if (doKhoInt < 1 || doKhoInt > 5) doKhoInt = 1;

            LoaiCongViec loaiTask = (LoaiCongViec)LoaiTaskIndex;

            StudyTask savedTask;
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
            HasData = MonHocHienTai.DanhSachTask.Count > 0;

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
                TextNutThem = "Cập Nhật";
                MauNutThem = "#3498DB";
            }

            // Save notes & links (for both new and existing tasks): one fenced transaction (E2, owner
            // ruling 2026-10-16) -- all of it persists or none of it does.
            var taskId = _editingTaskId ?? savedTask.MaTask;
            if (!string.IsNullOrEmpty(NoteContent) || StudyLinks.Count > 0)
            {
                foreach (var (vm, i) in StudyLinks.Select((vm, i) => (vm, i)))
                {
                    vm.SortOrder = i;
                    vm.MaTask = taskId;
                }
                await _taskEditorRepository.SaveEditorAsync(taskId, NoteContent, StudyLinks.Select(vm => vm.ToModel()).ToList());
            }

            RoiCheDoSuaVaDonForm();
        }

        // Leave edit mode and clear the form: the end of a successful ThemTask, and XoaTask of the task
        // being edited.
        private void RoiCheDoSuaVaDonForm()
        {
            _taskDangSua = null;
            _editingTaskId = null;
            TextNutThem = "Thêm Deadline";
            MauNutThem = "#9B59B6";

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

            TextNutThem = "Lưu Deadline (Hãy kiểm tra lại)";
            MauNutThem = "#E67E22";
            QuickInputHint = ketQua is { Source: ParseSource.MlAugmented, Confidence: { } conf }
                ? $"AI gợi ý Loại: {loai} ({conf:P0}) — hãy kiểm tra lại. Bổ sung ghi chú/link bên dưới nếu cần."
                : "Đã điền nhanh xong. Tiếp theo: bổ sung ghi chú và link học tập bên dưới (nếu cần).";

            VanBanNhapNhanh = string.Empty;
        }

        // M6.1 — Note & Link commands

        [RelayCommand]
        private void AddLink()
        {
            if (string.IsNullOrWhiteSpace(NewLinkUrl)) return;
            if (!Uri.TryCreate(NewLinkUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                System.Windows.MessageBox.Show("URL chưa hợp lệ. Vui lòng nhập link bắt đầu bằng http:// hoặc https://", "URL không hợp lệ",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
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
