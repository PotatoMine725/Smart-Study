using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Models.Telemetry;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.ML;
using SmartStudyPlanner.Services.Telemetry;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace SmartStudyPlanner.ViewModels
{
    public partial class FocusViewModel : ObservableObject
    {
        private DispatcherTimer _timer;
        private int _thoiGianConLai;

        // BIẾN MỚI: Đếm tổng số giây THỰC TẾ đã ngồi học
        private int _tongGiayDaHoc = 0;

        private readonly IStudyLogRepository _studyLogRepository;
        private readonly IStudyTelemetry _telemetry;
        private readonly IStudyTimeOutcomeLogRepository _outcomeLogRepo;
        private readonly IStreakManager _streak;

        // StudyLog.DeviceId = thiết bị TẠO log (khác ModifiedByDeviceId do SyncStamper
        // đóng dấu). Cùng một row mà hai trường mang hai danh tính khác nhau sau khi
        // user đổi hostname thì Epic 2 không cách nào hoà giải, nên nó cũng phải đi qua
        // DeviceIdentity. Default là DeviceHelper.GetId — thuần tính toán, không I/O —
        // để các ctor test-facing giữ đúng cam kết "không chạm đĩa" ở trên.
        private readonly Func<string> _deviceIdProvider;

        public TaskDashboardItem TaskHienTai { get; set; }

        [ObservableProperty] private string tieuDeTask;
        [ObservableProperty] private string thoiGianHienThi;
        [ObservableProperty] private string trangThaiText;
        [ObservableProperty] private string tienDoText;

        /// <summary>Đang trong giờ học. False là giờ nghỉ.</summary>
        [ObservableProperty] private bool dangHoc = true;
        [ObservableProperty] private bool dangChay;

        /// <summary>Kết quả phiên đã chốt: chỉ còn thử lưu lại hoặc thoát, không học tiếp.</summary>
        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(TamDungTiepTucCommand))]
        private bool daChot;

        [ObservableProperty] private string? ghiChu;
        public ObservableCollection<TaskReferenceLinkItemVm> TaiLieu { get; } = new();

        public Action OnKetThuc { get; set; }

        // A6/R5: fires when an autosave fails after being caught in HoanThanh/ThoatKhanCap.
        // Defaults to a no-op so test-facing ctors never pop a real dialog; the production
        // ctor below overrides it with a real MessageBox.
        public Action<string> NotifyUser { get; set; } = _ => { };

        // Production: resolve streak thật (disk-backed) qua ServiceLocator.
        public FocusViewModel(TaskDashboardItem task, bool autoStart = false)
            : this(task, ServiceLocator.Get<IStudyLogRepository>(), ServiceLocator.Get<IStudyTelemetry>(), ServiceLocator.Get<IStudyTimeOutcomeLogRepository>(), ServiceLocator.Get<IStreakManager>(), ServiceLocator.Get<DeviceIdentity>().GetId, autoStart)
        {
            NotifyUser = message => System.Windows.MessageBox.Show(message, "Lỗi lưu dữ liệu", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }
        // Các ctor test-facing default về NullStreakManager để không chạm đĩa (mirror NullStudyTelemetry).
        public FocusViewModel(TaskDashboardItem task, IStudyLogRepository studyLogRepository)
            : this(task, studyLogRepository, new NullStudyTelemetry(), new NullStudyTimeOutcomeLogRepository(), new NullStreakManager()) { }
        public FocusViewModel(TaskDashboardItem task, IStudyLogRepository studyLogRepository, IStudyTelemetry telemetry)
            : this(task, studyLogRepository, telemetry, new NullStudyTimeOutcomeLogRepository(), new NullStreakManager()) { }
        public FocusViewModel(TaskDashboardItem task, IStudyLogRepository studyLogRepository, IStudyTelemetry telemetry, IStudyTimeOutcomeLogRepository outcomeLogRepo)
            : this(task, studyLogRepository, telemetry, outcomeLogRepo, new NullStreakManager()) { }

        public FocusViewModel(TaskDashboardItem task, IStudyLogRepository studyLogRepository, IStudyTelemetry telemetry, IStudyTimeOutcomeLogRepository outcomeLogRepo, IStreakManager streak, Func<string>? deviceIdProvider = null, bool autoStart = false)
        {
            TaskHienTai = task;
            _studyLogRepository = studyLogRepository;
            _telemetry = telemetry;
            _outcomeLogRepo = outcomeLogRepo;
            _streak = streak;
            _deviceIdProvider = deviceIdProvider ?? DeviceHelper.GetId;
            TieuDeTask = task.TenTask;

            ThietLapPomodoro(true);

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += Timer_Tick;
            CapNhatTienDo();
            if (autoStart) Chay(true);
        }

        /// <summary>Đọc ghi chú và liên kết để xem trong lúc học. Lỗi đọc không được cản phiên học.</summary>
        public async Task TaiNoiDungAsync(ITaskEditorRepository repository)
        {
            try
            {
                var bundle = await repository.GetBundleAsync(TaskHienTai.TaskGoc.MaTask);
                GhiChu = string.IsNullOrWhiteSpace(bundle?.Note?.Content) ? null : bundle.Note.Content;
                TaiLieu.Clear();
                foreach (var link in bundle?.Links ?? new List<TaskReferenceLink>()) TaiLieu.Add(TaskReferenceLinkItemVm.FromModel(link));
            }
            catch (Exception ex)
            {
                _telemetry.Track("focus_content_failed", new Dictionary<string, string> { ["error"] = ex.Message });
                GhiChu = "Không tải được ghi chú và tài liệu của bài.";
            }
        }

        private void Chay(bool chay)
        {
            if (chay) _timer.Start();
            else _timer.Stop();
            DangChay = chay;
            CapNhatTrangThai();
        }

        private void CapNhatTrangThai() => TrangThaiText = !DangChay ? "Đã tạm dừng" : DangHoc ? "Tập trung 25 phút" : "Nghỉ 5 phút";

        private void CapNhatTienDo()
        {
            int phien = _tongGiayDaHoc / 60;
            TienDoText = $"Đã học {TaskHienTai.TaskGoc.ThoiGianDaHoc + phien} phút · Phiên này {phien} phút";
        }

        public void SimulateStudySeconds(int seconds) => _tongGiayDaHoc += seconds;

        private void ThietLapPomodoro(bool laHoc)
        {
            DangHoc = laHoc;
            _thoiGianConLai = laHoc ? 25 * 60 : 5 * 60;
            CapNhatGiaoDienThoiGian();
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            _thoiGianConLai--;

            // NẾU ĐANG LÀ CHẾ ĐỘ HỌC THÌ CỘNG DỒN THỜI GIAN ĐÃ NGỒI
            if (DangHoc)
            {
                _tongGiayDaHoc++;
                CapNhatTienDo();
            }

            CapNhatGiaoDienThoiGian();

            if (_thoiGianConLai <= 0)
            {
                _timer.Stop();
                System.Media.SystemSounds.Exclamation.Play();
                ThietLapPomodoro(!DangHoc);
                CapNhatTrangThai();
                _timer.Start();
            }
        }

        private void CapNhatGiaoDienThoiGian()
        {
            int phut = _thoiGianConLai / 60;
            int giay = _thoiGianConLai % 60;
            ThoiGianHienThi = $"{phut:D2}:{giay:D2}";
        }

        // --- KẾT THÚC VÀ LƯU DỮ LIỆU ---

        /// <summary>
        /// Kết quả của phiên, chốt đúng một lần. ID cố định và các cờ cho biết bước nào đã xong, nên thử lại
        /// chỉ chạy phần còn thiếu và không cộng phút hai lần.
        /// </summary>
        private sealed class KetQuaPhien
        {
            public required int SoPhut { get; init; }
            // T1: value before this session, so it matches the feature the predictor saw.
            public required int DaHocTruoc { get; init; }
            public required DateTime Ngay { get; init; }
            public DateTime LucUtc { get; } = DateTime.UtcNow;
            public Guid IdOutcome { get; } = Guid.NewGuid();
            public Guid IdLog { get; } = Guid.NewGuid();
            public bool DaGhiOutcome { get; set; }
            public bool DaGhiLog { get; set; }
            public bool DaCongPhut { get; set; }
            public bool DaCapNhatChuoi { get; set; }
        }

        private KetQuaPhien? _ketQua;

        // A6: awaited (not fire-and-forget) so a write failure surfaces instead of being silently discarded.
        private async Task LuuKetQua(bool daHoanThanh)
        {
            var kq = _ketQua ??= new KetQuaPhien
            {
                SoPhut = _tongGiayDaHoc / 60,
                DaHocTruoc = TaskHienTai.TaskGoc.ThoiGianDaHoc,
                Ngay = DateTime.Today
            };
            DaChot = true;

            if (kq.SoPhut > 0 && !kq.DaGhiOutcome)
            {
                await _outcomeLogRepo.AddAsync(new StudyTimeOutcomeLog
                {
                    Id                  = kq.IdOutcome,
                    CreatedUtc          = kq.LucUtc,
                    MaTask              = TaskHienTai.TaskGoc.MaTask,
                    TaskType            = (int)TaskHienTai.TaskGoc.LoaiTask,
                    Difficulty          = TaskHienTai.TaskGoc.DoKho,
                    Credits             = (float)(TaskHienTai.MonHocGoc?.SoTinChi ?? 0),
                    DaysLeft            = (float)(TaskHienTai.TaskGoc.HanChot - kq.Ngay).TotalDays,
                    StudiedMinutesSoFar = kq.DaHocTruoc,
                    ActualMinutes       = kq.SoPhut,
                    // DFD-9a: log what was predicted, not merely that a prediction happened. A row with an
                    // outcome and no prediction can never produce an error term. Values come from TaskHienTai
                    // (what the user was actually shown): predicting again here would score a different number.
                    PredictedMinutes    = TaskHienTai.PredictedMinutes,
                    WasMlPrediction     = TaskHienTai.IsMLPrediction,
                    Confidence          = TaskHienTai.Confidence,
                });
                kq.DaGhiOutcome = true;
            }

            // Thoát trước khi đủ một phút thì không có gì để ghi. Bấm Xong bài vẫn ghi log 0 phút để Analytics
            // có dấu hoàn thành.
            if ((kq.SoPhut > 0 || daHoanThanh) && !kq.DaGhiLog)
            {
                await _studyLogRepository.AddAsync(new StudyLog
                {
                    Id           = kq.IdLog,
                    CreatedAtUtc = kq.LucUtc,
                    MaTask       = TaskHienTai.TaskGoc.MaTask,
                    NgayHoc      = kq.Ngay,
                    SoPhutHoc    = kq.SoPhut,
                    SoPhutDuKien = 0,
                    DaHoanThanh  = daHoanThanh,
                    DeviceId     = _deviceIdProvider(),
                });
                kq.DaGhiLog = true;
            }

            if (kq.SoPhut == 0) return;
            if (!kq.DaCongPhut)
            {
                TaskHienTai.TaskGoc.ThoiGianDaHoc += kq.SoPhut;
                kq.DaCongPhut = true;
            }
            if (!kq.DaCapNhatChuoi)
            {
                _streak.UpdateStreak();
                kq.DaCapNhatChuoi = true;
            }
        }

        private bool ConHocDuoc => !DaChot;

        [RelayCommand(CanExecute = nameof(ConHocDuoc))]
        private void TamDungTiepTuc() => Chay(!DangChay);

        [RelayCommand]
        private void MoTaiLieu(TaskReferenceLinkItemVm link) => LinkOpener.Open(link.Url);

        private bool _daKetThuc;
        private bool DangLuu => HoanThanhCommand.IsRunning || ThoatKhanCapCommand.IsRunning;

        [RelayCommand(FlowExceptionsToTaskScheduler = true)]
        private async Task HoanThanh()
        {
            if (_daKetThuc || ThoatKhanCapCommand.IsRunning) return;
            Chay(false);
            if (!await TryLuuKetQua(true, nameof(HoanThanh))) return;
            _telemetry.Track("focus_complete", new Dictionary<string, string> { ["task"] = TaskHienTai.TenTask });
            TaskHienTai.TaskGoc.NgayHoanThanh = DateTime.Today;
            TaskHienTai.TaskGoc.TrangThai = StudyTaskStatus.HoanThanh;
            _daKetThuc = true;
            OnKetThuc?.Invoke();
        }

        // "Thoát khẩn cấp" must always be able to close the window: unlike HoanThanh, a failed autosave
        // here must not trap the user.
        [RelayCommand(FlowExceptionsToTaskScheduler = true)]
        private async Task ThoatKhanCap()
        {
            if (_daKetThuc || HoanThanhCommand.IsRunning) return;
            Chay(false);
            await TryLuuKetQua(false, nameof(ThoatKhanCap));
            // Tracked unconditionally: "the user hit emergency exit" is true regardless of
            // whether the autosave succeeded — a failed save is a separate fact (autosave_failed).
            _telemetry.Track("focus_abort", new Dictionary<string, string> { ["task"] = TaskHienTai.TenTask });
            _daKetThuc = true;
            OnKetThuc?.Invoke();
        }

        /// <summary>Đóng bằng X hoặc Alt+F4: giống Thoát khẩn cấp. Đang lưu dở thì lần bấm này không làm gì.</summary>
        public void KetThucTuCuaSo()
        {
            if (!DangLuu) ThoatKhanCapCommand.Execute(null);
        }

        // A6/R5: an autosave failure must reach the user (not just be swallowed or left
        // as an unobserved ExecutionTask fault) — logs telemetry and shows a notice, then
        // tells the caller to stop instead of marking the task complete on a failed save.
        private async Task<bool> TryLuuKetQua(bool daHoanThanh, string commandName)
        {
            try
            {
                await LuuKetQua(daHoanThanh);
                return true;
            }
            catch (Exception ex)
            {
                _telemetry.Track("autosave_failed", new System.Collections.Generic.Dictionary<string, string>
                {
                    ["task"] = TaskHienTai.TenTask,
                    ["command"] = commandName,
                    ["error"] = ex.Message,
                });
                NotifyUser(daHoanThanh
                    ? "Chưa lưu được phiên học. Bấm Xong bài để thử lại, số phút không bị cộng hai lần."
                    : $"Chưa lưu được phiên học. {_ketQua?.SoPhut ?? 0} phút của phiên này có thể chưa được ghi.");
                return false;
            }
        }

        private sealed class NullStudyTelemetry : IStudyTelemetry
        {
            public void Track(string eventName, IDictionary<string, string>? properties = null) { }
        }

        // No-op streak: dùng cho ctor test-facing để không ghi streak_data.json.
        private sealed class NullStreakManager : IStreakManager
        {
            public UserStreakData GetCurrentStreak() => new UserStreakData();
            public void UpdateStreak() { }
        }

        private sealed class NullStudyTimeOutcomeLogRepository : IStudyTimeOutcomeLogRepository
        {
            public static readonly NullStudyTimeOutcomeLogRepository Instance = new();
            public Task AddAsync(StudyTimeOutcomeLog entry, System.Threading.CancellationToken ct = default) => Task.CompletedTask;
            public Task<IReadOnlyList<StudyTimeOutcomeLog>> GetAllAsync(System.Threading.CancellationToken ct = default)
                => Task.FromResult<IReadOnlyList<StudyTimeOutcomeLog>>(Array.Empty<StudyTimeOutcomeLog>());
            public Task<IReadOnlyList<StudyTimeOutcomeLog>> GetSinceAsync(DateTime since, System.Threading.CancellationToken ct = default)
                => Task.FromResult<IReadOnlyList<StudyTimeOutcomeLog>>(Array.Empty<StudyTimeOutcomeLog>());
            public Task<int> CountAsync(System.Threading.CancellationToken ct = default) => Task.FromResult(0);
        }
    }
}
