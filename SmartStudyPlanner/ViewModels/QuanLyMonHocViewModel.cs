using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;

namespace SmartStudyPlanner.ViewModels
{
    /// <summary>Một dòng môn học. <paramref name="Progress"/> là phần trăm bài đã xong.</summary>
    public sealed record SubjectRowItem(MonHoc Subject, string Name, string Summary, double Progress);

    public partial class QuanLyMonHocViewModel : ObservableObject
    {
        public HocKy HocKyHienTai { get; }
        private MonHoc? _monDangSua;
        private readonly IHocKyRepository _hocKyRepository;

        [ObservableProperty] private string tenMon = string.Empty;
        [ObservableProperty] private string soTinChi = string.Empty;
        [ObservableProperty] private string tieuDeForm = "Thêm môn học";
        [ObservableProperty] private string textNutThem = "Thêm môn";
        [ObservableProperty] private bool isFormOpen;
        [ObservableProperty] private bool isEmpty;

        /// <summary>Lỗi nhập liệu, hiện ngay dưới các ô.</summary>
        [ObservableProperty] private string? loiNhap;

        /// <summary>Đóng form bây giờ sẽ mất chữ người dùng vừa gõ.</summary>
        public bool HasUnsavedInput => _monDangSua == null
            ? !string.IsNullOrWhiteSpace(TenMon) || !string.IsNullOrWhiteSpace(SoTinChi)
            : TenMon != _monDangSua.TenMonHoc || SoTinChi != _monDangSua.SoTinChi.ToString();

        public ObservableCollection<SubjectRowItem> Rows { get; } = new();

        public Action<MonHoc>? OnNavigateToTask { get; set; }

        /// <summary>Gọi sau khi sửa môn, vì tên môn không tự báo thay đổi.</summary>
        public Action? OnSubjectEdited { get; set; }
        public Action<string>? OnNotice { get; set; }

        /// <summary>Hỏi trước khi xóa. Không gắn thì không xóa.</summary>
        public Func<string, bool>? Confirm { get; set; }

        public QuanLyMonHocViewModel(HocKy hocKy)
            : this(hocKy, ServiceLocator.Get<IHocKyRepository>())
        {
        }

        public QuanLyMonHocViewModel(HocKy hocKy, IHocKyRepository hocKyRepository)
        {
            HocKyHienTai = hocKy;
            _hocKyRepository = hocKyRepository;
            Refresh();
        }

        public void Refresh()
        {
            Rows.Clear();
            foreach (var mon in HocKyHienTai.DanhSachMonHoc.Where(m => !m.IsDeleted))
            {
                var tasks = mon.DanhSachTask.Where(t => !t.IsDeleted).ToList();
                int done = tasks.Count(t => t.TrangThai == StudyTaskStatus.HoanThanh);
                Rows.Add(new SubjectRowItem(mon, mon.TenMonHoc, $"{mon.SoTinChi} tín chỉ · {tasks.Count} bài tập · {done} đã xong",
                    tasks.Count == 0 ? 0 : 100.0 * done / tasks.Count));
            }
            IsEmpty = Rows.Count == 0;
        }

        [RelayCommand]
        private void XemTask(SubjectRowItem row) => OnNavigateToTask?.Invoke(row.Subject);

        [RelayCommand]
        private void MoFormThem()
        {
            if (_monDangSua != null || !IsFormOpen) DonForm();
            IsFormOpen = true;
        }

        [RelayCommand]
        private void DongForm()
        {
            DonForm();
            IsFormOpen = false;
        }

        [RelayCommand]
        private void SuaMon(MonHoc mon)
        {
            _monDangSua = mon;
            TenMon = mon.TenMonHoc;
            SoTinChi = mon.SoTinChi.ToString();
            LoiNhap = null;
            TieuDeForm = "Sửa môn học";
            TextNutThem = "Lưu thay đổi";
            IsFormOpen = true;
        }

        [RelayCommand]
        private async Task XoaMon(SubjectRowItem row)
        {
            var mon = row.Subject;
            int soBai = mon.DanhSachTask.Count(t => !t.IsDeleted);
            string phamVi = soBai == 0 ? "Môn này chưa có bài tập." : $"{soBai} bài tập của môn, cùng ghi chú và liên kết của các bài đó, cũng bị xóa.";
            if (Confirm?.Invoke($"Xóa môn \"{mon.TenMonHoc}\"?\n{phamVi}") != true) return;

            var danhSach = HocKyHienTai.DanhSachMonHoc;
            int index = danhSach.IndexOf(mon);
            if (index < 0) return;
            danhSach.RemoveAt(index);
            try
            {
                await _hocKyRepository.LuuHocKyAsync(HocKyHienTai);
            }
            catch
            {
                // Lần lưu bị từ chối đã tự khôi phục môn này rồi.
                if (danhSach.All(m => m.MaMonHoc != mon.MaMonHoc)) danhSach.Insert(Math.Min(index, danhSach.Count), mon);
                Refresh();
                throw;
            }

            if (_monDangSua == mon) DongForm(); // lưu tiếp sẽ ghi lên môn đã xóa
            Refresh();
            OnNotice?.Invoke("Đã xóa môn học.");
        }

        [RelayCommand]
        private async Task ThemMon()
        {
            LoiNhap = KiemTra(out int tinChi);
            if (LoiNhap != null) return;

            bool laMonMoi = _monDangSua == null;
            var (sua, tenCu, tinChiCu) = (_monDangSua, _monDangSua?.TenMonHoc, _monDangSua?.SoTinChi);
            if (_monDangSua == null)
            {
                HocKyHienTai.DanhSachMonHoc.Add(new MonHoc(TenMon, tinChi));
            }
            else
            {
                _monDangSua.TenMonHoc = TenMon;
                _monDangSua.SoTinChi = tinChi;
            }

            // Q-1 (owner ruling 2026-10-03): leave edit mode only once the save succeeded, so a failed
            // or fence-rejected edit is re-submitted to the same MonHoc instead of creating a new one.
            try
            {
                await _hocKyRepository.LuuHocKyAsync(HocKyHienTai);
            }
            catch
            {
                // Closing the form now must drop the edit. A rejected save has already restored the subject.
                if (sua != null && sua.TenMonHoc == TenMon && sua.SoTinChi == tinChi)
                {
                    sua.TenMonHoc = tenCu!;
                    sua.SoTinChi = tinChiCu!.Value;
                }
                throw;
            }

            DongForm();
            Refresh();
            OnSubjectEdited?.Invoke();
            OnNotice?.Invoke(laMonMoi ? "Đã thêm môn học." : "Đã cập nhật môn học.");
        }

        private string? KiemTra(out int tinChi)
        {
            if (!int.TryParse(SoTinChi, out tinChi)) tinChi = 0;
            if (string.IsNullOrWhiteSpace(TenMon)) return "Nhập tên môn.";
            if (tinChi <= 0) return "Số tín chỉ là số nguyên từ 1.";

            // Epic 1 / M1.3: prevent-at-source -- không tạo hai môn chỉ khác hoa thường, khoảng trắng
            // hoặc cách ghép dấu trong cùng học kỳ, kể cả khi đổi tên.
            var trung = HocKyHienTai.DanhSachMonHoc.FirstOrDefault(m =>
                !m.IsDeleted && m != _monDangSua && MonHocIdentity.Normalize(m.TenMonHoc) == MonHocIdentity.Normalize(TenMon));
            return trung == null ? null : $"Môn \"{trung.TenMonHoc}\" đã tồn tại.";
        }

        private void DonForm()
        {
            _monDangSua = null;
            TenMon = string.Empty;
            SoTinChi = string.Empty;
            LoiNhap = null;
            TieuDeForm = "Thêm môn học";
            TextNutThem = "Thêm môn";
        }
    }
}
