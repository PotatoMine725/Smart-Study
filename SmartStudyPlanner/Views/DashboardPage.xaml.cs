using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.ViewModels;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SmartStudyPlanner
{
    public partial class DashboardPage : Page
    {
        private const double OneColumnBelow = 850; // width of the window

        private readonly DashboardViewModel _viewModel;
        private bool _daMo;

        public DashboardPage(HocKy hocKy)
        {
            InitializeComponent();
            var editor = ServiceLocator.Get<TaskEditorHost>();
            var shell = ServiceLocator.Get<ShellViewModel>();
            _viewModel = new DashboardViewModel(hocKy)
            {
                OnNavigate = request => ServiceLocator.Get<INavigationService>().Navigate(request),
                OnNewTask = () => editor.OpenNew(hocKy, null),
                OnOpenTask = taskId =>
                {
                    var mon = hocKy.DanhSachMonHoc.First(m => m.DanhSachTask.Any(t => t.MaTask == taskId));
                    editor.OpenTask(hocKy, mon, mon.DanhSachTask.First(t => t.MaTask == taskId));
                },
                OnNotice = shell.ShowNotice
            };
            DataContext = _viewModel;

            PageEditRefresh.Attach(this, editor, _viewModel.LamMoiTheoNgay);
            PageDayRefresh.Attach(this, ServiceLocator.Get<IClock>(), _viewModel.LamMoiTheoNgay);
        }

        // Quay lại trang này từ trang khác thì tính lại. Lần mở đầu, ViewModel vừa tính xong.
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (_daMo) _viewModel.LoadDuLieuDashboard();
            _daMo = true;
        }

        private void Page_SizeChanged(object sender, SizeChangedEventArgs e)
            => Arrange(oneColumn: (Window.GetWindow(this)?.ActualWidth ?? ActualWidth) < OneColumnBelow);

        private void Arrange(bool oneColumn)
        {
            SideColumn.Width = oneColumn ? new GridLength(0) : new GridLength(300);
            Grid.SetRow(Side, oneColumn ? 1 : 0);
            Grid.SetColumn(Side, oneColumn ? 0 : 1);
            Side.Margin = oneColumn ? new Thickness(0, 18, 0, 0) : new Thickness(20, 0, 0, 0);
        }
    }
}
