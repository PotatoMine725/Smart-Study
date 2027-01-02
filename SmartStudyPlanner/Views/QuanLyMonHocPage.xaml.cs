using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.ViewModels;

namespace SmartStudyPlanner
{
    public partial class QuanLyMonHocPage : Page
    {
        private readonly INavigationService _navigation = ServiceLocator.Get<INavigationService>();
        private readonly QuanLyMonHocViewModel _viewModel;

        public QuanLyMonHocPage(HocKy hocKy)
        {
            InitializeComponent();
            _viewModel = new QuanLyMonHocViewModel(hocKy)
            {
                OnNavigateToTask = mon => _navigation.Navigate(new NavigationRequest(AppPage.Tasks, mon.MaMonHoc)),
                OnSubjectEdited = _navigation.NotifySemesterEdited,
                OnNotice = ServiceLocator.Get<ShellViewModel>().ShowNotice,
                Confirm = ConfirmDelete.Ask
            };
            _viewModel.PropertyChanged += FocusFormWhenOpened;
            DataContext = _viewModel;
            Loaded += (_, _) => _viewModel.Refresh(); // số bài có thể đã đổi khi quay lại trang
            PageEditRefresh.Attach(this, ServiceLocator.Get<TaskEditorHost>(), _viewModel.Refresh);
        }

        private void FocusFormWhenOpened(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(QuanLyMonHocViewModel.IsFormOpen) && _viewModel.IsFormOpen)
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Form.FocusName());
        }

        private void TasksTab_Click(object sender, RoutedEventArgs e) => _navigation.Navigate(new NavigationRequest(AppPage.Tasks));
    }
}
