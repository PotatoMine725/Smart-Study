using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SmartStudyPlanner.Views
{
    public partial class WorkloadBalancerPage : Page
    {
        private readonly WorkloadBalancerViewModel _viewModel;
        private bool _daMo;

        public WorkloadBalancerPage(HocKy hocKy)
        {
            InitializeComponent();
            var editor = ServiceLocator.Get<TaskEditorHost>();
            _viewModel = new WorkloadBalancerViewModel(hocKy)
            {
                OnNavigate = request => ServiceLocator.Get<INavigationService>().Navigate(request),
                OnOpenTask = taskId => editor.OpenTask(hocKy, taskId),
                OnNotice = message => ServiceLocator.Get<ShellViewModel>().ShowNotice(message)
            };
            DataContext = _viewModel;

            // Quay lại trang này từ trang khác thì dựng lại. Lần mở đầu, ViewModel vừa dựng xong.
            Loaded += (_, _) =>
            {
                if (_daMo) _viewModel.LamMoi();
                _daMo = true;
            };
            PageEditRefresh.Attach(this, editor, _viewModel.LamMoi);
            PageDayRefresh.Attach(this, ServiceLocator.Get<IClock>(), _viewModel.LamMoi);
        }

        // Bấm cột: cuộn tới ngày đó và đưa focus vào phần học đầu tiên.
        private void Day_Click(object sender, RoutedEventArgs e)
        {
            var item = (WorkloadDay)((FrameworkElement)sender).DataContext;
            _viewModel.ShowDays(_viewModel.Days.IndexOf(item) + 1);
            DayList.UpdateLayout(); // ngày vừa được thêm chưa có phần tử trên trang
            if (DayList.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement day) return;
            day.BringIntoView();
            day.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }
}
