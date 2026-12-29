using System.Windows;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.ViewModels;

namespace SmartStudyPlanner.Views
{
    public partial class FocusWindow : Window
    {
        public FocusWindow(TaskDashboardItem task, bool autoStart = false)
        {
            InitializeComponent();
            var main = System.Windows.Application.Current.MainWindow;
            if (main is { IsVisible: true } && main != this) Owner = main;

            var vm = new FocusViewModel(task, autoStart);
            SessionCloseGuard.Attach(this, vm);
            DataContext = vm;
            Loaded += async (_, _) => await vm.TaiNoiDungAsync(ServiceLocator.Get<ITaskEditorRepository>());
        }
    }
}
