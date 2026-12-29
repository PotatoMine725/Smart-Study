using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.ViewModels;

namespace SmartStudyPlanner
{
    public partial class QuanLyTaskPage : Page, ITaskPage, IFormPage
    {
        private readonly INavigationService _navigation = ServiceLocator.Get<INavigationService>();
        private readonly TaskListViewModel _viewModel;

        /// <param name="maMonHoc">Null thì liệt kê bài của cả học kỳ.</param>
        public QuanLyTaskPage(HocKy hocKy, Guid? maMonHoc)
        {
            InitializeComponent();
            var clock = ServiceLocator.Get<IClock>();
            _viewModel = new TaskListViewModel(hocKy, maMonHoc, ServiceLocator.Get<IHocKyRepository>(), ServiceLocator.Get<IDecisionEngine>(), clock,
                mon => new QuanLyTaskViewModel(hocKy, mon))
            {
                OnNavigate = request => _navigation.Navigate(request),
                OnNotice = ServiceLocator.Get<ShellViewModel>().ShowNotice,
                Confirm = ConfirmDelete.Ask
            };
            _viewModel.PropertyChanged += FocusFormWhenOpened;
            DataContext = _viewModel;
            Loaded += (_, _) => _viewModel.Refresh(); // dữ liệu có thể đã đổi khi quay lại trang
            PageDayRefresh.Attach(this, clock, _viewModel.Refresh);
        }

        public bool HasDraft => _viewModel.Editor?.CoNhapLieu == true;

        public void Submit() => _viewModel.Editor?.ThemTaskCommand.Execute(null);

        public void Open(NavigationRequest request)
        {
            _viewModel.Open(request);
            if (request.TaskId == null || request.Intent != TaskIntent.Show) return;

            // Trang mới mở chưa có dòng nào được vẽ, nên chờ dàn trang xong rồi mới cuộn.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                if (_viewModel.SelectedRow is not { } row) return;
                TaskList.ScrollIntoView(row);
                TaskList.UpdateLayout();
                if (TaskList.ItemContainerGenerator.ContainerFromItem(row) is ListBoxItem item)
                    item.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            });
        }

        private void FocusFormWhenOpened(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TaskListViewModel.Editor) && _viewModel.Editor != null)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => EditorForm.FocusName());
        }

        private void SubjectsTab_Click(object sender, RoutedEventArgs e) => _navigation.Navigate(new NavigationRequest(AppPage.Subjects));
    }
}
