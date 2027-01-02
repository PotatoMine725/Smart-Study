using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace SmartStudyPlanner.ViewModels
{
    public partial class SetupViewModel : ObservableObject
    {
        private readonly IHocKyRepository _hocKyRepository;

        [ObservableProperty]
        private string tenHocKy;

        [ObservableProperty]
        private DateTime? ngayBatDau = DateTime.Now;

        [ObservableProperty]
        private DateTime? ngayKetThuc;

        [ObservableProperty]
        private bool isNgayKetThucAuto = true;
        // DANH SÁCH HỌC KỲ CŨ ĐỂ CHỌN
        [ObservableProperty]
        private ObservableCollection<HocKy> danhSachHocKyCu = new ObservableCollection<HocKy>();

        [ObservableProperty]
        private HocKy hocKyDuocChon;

        [ObservableProperty]
        private bool coHocKyCu = false;

        public Action<HocKy> OnSetupCompleted { get; set; }
        public Action<string>? OnNotice { get; set; }

        public SetupViewModel() : this(ServiceLocator.Get<IHocKyRepository>()) { }

        public SetupViewModel(IHocKyRepository hocKyRepository)
        {
            _hocKyRepository = hocKyRepository;
            TaiDanhSachHocKy();
            CapNhatNgayKetThucMacDinh();
        }

        private async void TaiDanhSachHocKy() => HienDanhSach(await _hocKyRepository.LayDanhSachHocKyAsync());

        private void HienDanhSach(List<HocKy> list)
        {
            DanhSachHocKyCu = new ObservableCollection<HocKy>(list);
            CoHocKyCu = list.Count > 0;
            if (CoHocKyCu) HocKyDuocChon = list[0]; // Chọn sẵn mục đầu tiên
        }

        private void CapNhatNgayKetThucMacDinh()
        {
            if (NgayBatDau.HasValue)
            {
                if (IsNgayKetThucAuto || NgayKetThuc == null)
                {
                    NgayKetThuc = NgayBatDau.Value.AddDays(150);
                    IsNgayKetThucAuto = true;
                }
            }
        }

        [RelayCommand]
        private async Task TaoHocKy()
        {
            if (string.IsNullOrWhiteSpace(TenHocKy) || NgayBatDau == null || NgayKetThuc == null)
            {
                System.Windows.MessageBox.Show("Vui lòng nhập đầy đủ tên học kỳ, ngày bắt đầu và ngày kết thúc", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            HocKy hocKyMoi = new HocKy(TenHocKy, NgayBatDau.Value)
            {
                NgayKetThuc = NgayKetThuc.Value,
                IsNgayKetThucAuto = IsNgayKetThucAuto
            };

            await _hocKyRepository.LuuHocKyAsync(hocKyMoi); // Lưu DB ngay lập tức

            OnSetupCompleted?.Invoke(hocKyMoi);
        }

        /// <summary>Đọc lại học kỳ trước khi mở. Danh sách được nạp lúc mở trang, mà học kỳ vẫn sửa được trong lúc đó
        /// (Ctrl+N, tìm kiếm). Mở bản cũ thì lần lưu sau sẽ xóa phần vừa sửa.</summary>
        [RelayCommand]
        private async Task TiepTucHocKyCu()
        {
            if (HocKyDuocChon == null) return;
            var list = await _hocKyRepository.LayDanhSachHocKyAsync();
            // So sau khi đọc xong: người dùng có thể đã chọn học kỳ khác trong lúc chờ.
            var hocKy = list.FirstOrDefault(h => h.MaHocKy == HocKyDuocChon?.MaHocKy);
            if (hocKy != null)
            {
                OnSetupCompleted?.Invoke(hocKy);
                return;
            }
            HienDanhSach(list);
            OnNotice?.Invoke("Học kỳ này không còn nữa. Danh sách đã được nạp lại.");
        }

        partial void OnNgayBatDauChanged(DateTime? value)
        {
            if (IsNgayKetThucAuto)
                CapNhatNgayKetThucMacDinh();
        }

        partial void OnNgayKetThucChanged(DateTime? value)
        {
            if (value.HasValue && NgayBatDau.HasValue)
            {
                IsNgayKetThucAuto = value.Value.Date == NgayBatDau.Value.AddDays(150).Date;
            }
        }

        [RelayCommand]
        private void TuDongTinhLai()
        {
            IsNgayKetThucAuto = true;
            CapNhatNgayKetThucMacDinh();
        }
    }
}