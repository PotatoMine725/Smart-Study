using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.ViewModels;
using System.Windows.Controls;

namespace SmartStudyPlanner
{
    public partial class QuanLyMonHocPage : Page
    {
        private QuanLyMonHocViewModel _viewModel;

        public QuanLyMonHocPage(HocKy hocKyTruyenSang)
        {
            InitializeComponent();

            _viewModel = new QuanLyMonHocViewModel(hocKyTruyenSang);

            var navigation = ServiceLocator.Get<INavigationService>();

            // 1. Lắng nghe chuyển trang
            _viewModel.OnGoBack = navigation.GoBack;

            _viewModel.OnNavigateToTask = (hk, mh) =>
                navigation.Navigate(new NavigationRequest(AppPage.Tasks, mh.MaMonHoc));

            // 2. Lắng nghe lệnh vẽ lại bảng khi sửa dữ liệu
            _viewModel.OnRefreshGrid = () =>
            {
                dgDanhSachMon.Items.Refresh();
                navigation.NotifySemesterEdited(); // tên môn không tự báo thay đổi
            };

            // 3. Loa thông báo (vd: cảnh báo trùng môn học ở prevent-at-source)
            _viewModel.OnThongBao = msg =>
                System.Windows.MessageBox.Show(msg, "Trùng môn học", System.Windows.MessageBoxButton.OK);

            this.DataContext = _viewModel;
        }
    }
}