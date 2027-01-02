using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.ViewModels;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace SmartStudyPlanner
{
    public partial class QuanLyTaskPage : Page, ITaskPage, IFormPage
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

        public bool HasDraft => _viewModel.CoNhapLieu;

        public void Submit() => _viewModel.ThemTaskCommand.Execute(null);

        public void Open(Guid? taskId, TaskIntent intent)
        {
            var task = _viewModel.MonHocHienTai.DanhSachTask.FirstOrDefault(t => t.MaTask == taskId);
            if (task == null && intent != TaskIntent.New) return;

            if (task != null) dgDanhSachTask.SelectedItem = task;
            if (intent == TaskIntent.Edit) _viewModel.SuaTaskCommand.Execute(task);

            // Trang mới mở chưa có dòng nào được vẽ, nên chờ dàn trang xong rồi mới cuộn.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                if (intent != TaskIntent.Show)
                {
                    txtTenTask.BringIntoView();
                    txtTenTask.Focus();
                    return;
                }
                dgDanhSachTask.UpdateLayout();
                dgDanhSachTask.ScrollIntoView(task);
                if (dgDanhSachTask.ItemContainerGenerator.ContainerFromItem(task) is DataGridRow row)
                {
                    row.BringIntoView();
                    row.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                }
            });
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
