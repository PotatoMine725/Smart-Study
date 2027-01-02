using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace SmartStudyPlanner
{
    public partial class AnalyticsPage : Page
    {
        private const double OneColumnBelow = 850; // width of the window

        private readonly AnalyticsViewModel _vm;

        public AnalyticsPage(HocKy hocKy)
        {
            InitializeComponent();
            _vm = new AnalyticsViewModel(hocKy)
            {
                OnNavigate = request => ServiceLocator.Get<INavigationService>().Navigate(request)
            };
            DataContext = _vm;
            void Refresh() => _ = _vm.LoadAsync(); // LoadAsync tự báo lỗi trên trang
            PageEditRefresh.Attach(this, ServiceLocator.Get<TaskEditorHost>(), Refresh);
            PageDayRefresh.Attach(this, ServiceLocator.Get<IClock>(), Refresh);
            Loaded += (_, _) => { Arrange(); Refresh(); };
            SizeChanged += (_, _) => Arrange();
        }

        // Cửa sổ hẹp: tổng kết ở trên, điểm năng suất xuống dưới.
        private void Arrange()
        {
            bool oneColumn = (Window.GetWindow(this)?.ActualWidth ?? ActualWidth) < OneColumnBelow;
            Grid.SetColumnSpan(StoryCard, oneColumn ? 2 : 1);
            Grid.SetColumn(ScoreCard, oneColumn ? 0 : 1);
            Grid.SetColumnSpan(ScoreCard, oneColumn ? 2 : 1);
            Grid.SetRow(ScoreCard, oneColumn ? 1 : 0);
            ScoreCard.Margin = oneColumn ? new Thickness(0, 16, 0, 0) : new Thickness(16, 0, 0, 0);
        }

        private void Weights_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.OpenWeights();
    }
}
