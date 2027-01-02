using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.ViewModels;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SmartStudyPlanner
{
    public partial class QuanLyTaskPage : Page, ITaskPage
    {
        private QuanLyTaskViewModel _viewModel;

        public QuanLyTaskPage(HocKy hocKy, MonHoc monHoc)
        {
            InitializeComponent();

            _viewModel = new QuanLyTaskViewModel(hocKy, monHoc);

            // Bắt sự kiện lùi trang
            _viewModel.OnGoBack = ServiceLocator.Get<INavigationService>().GoBack;

            // Bắt sự kiện vẽ lại bảng khi sửa hoặc đánh dấu Hoàn thành
            _viewModel.OnRefreshGrid = () => dgDanhSachTask.Items.Refresh();

            this.DataContext = _viewModel;

            PageDayRefresh.Attach(this, ServiceLocator.Get<IClock>(), LamMoiTheoNgay);
        }

        public bool ShowTask(Guid taskId)
        {
            var task = _viewModel.MonHocHienTai.DanhSachTask.FirstOrDefault(t => t.MaTask == taskId);
            if (task == null) return false;

            dgDanhSachTask.SelectedItem = task;
            // Trang mới mở chưa có dòng nào được vẽ, nên chờ dàn trang xong rồi mới cuộn.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                dgDanhSachTask.UpdateLayout();
                dgDanhSachTask.ScrollIntoView(task);
                (dgDanhSachTask.ItemContainerGenerator.ContainerFromItem(task) as FrameworkElement)?.BringIntoView();
            });
            return true;
        }

        // Danh sách được nạp lại theo điểm mới nên phải chọn lại dòng đang chọn.
        private void LamMoiTheoNgay()
        {
            var selected = dgDanhSachTask.SelectedItem;
            _viewModel.LamMoiTheoNgay();
            dgDanhSachTask.SelectedItem = selected;
        }
    }
}
