using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace SmartStudyPlanner
{
    public partial class DashboardPage : Page
    {
        private DashboardViewModel _viewModel;
        public HocKy HocKy { get; }

        public DashboardPage(HocKy hocKy)
        {
            InitializeComponent();
            HocKy = hocKy;

            // 1. Tạo "Bộ não"
            _viewModel = new DashboardViewModel(hocKy);

            // 2. Lắng nghe tiếng hét chuyển trang từ ViewModel
            var navigation = ServiceLocator.Get<INavigationService>();
            _viewModel.OnNavigateToMonHoc = () => navigation.Navigate(new NavigationRequest(AppPage.Subjects));
            _viewModel.OnNavigateToTask = (subjectId, taskId) =>
                navigation.Navigate(new NavigationRequest(AppPage.Tasks, subjectId, taskId));

            // 3. Gắn não vào Giao diện
            this.DataContext = _viewModel;

            PageEditRefresh.Attach(this, ServiceLocator.Get<TaskEditorHost>(), _viewModel.LamMoiTheoNgay);
            PageDayRefresh.Attach(this, ServiceLocator.Get<IClock>(), _viewModel.LamMoiTheoNgay);
        }

        // Hàm này vẫn cần thiết vì mỗi khi người dùng ấn nút "Back" từ trang khác về đây, 
        // ta phải bảo ViewModel cập nhật lại bảng xếp hạng Top 5.
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            _viewModel?.LoadDuLieuDashboard();
        }
    }
}