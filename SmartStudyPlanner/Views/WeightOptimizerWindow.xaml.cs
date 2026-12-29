using SmartStudyPlanner.Models;
using SmartStudyPlanner.ViewModels;
using System.Threading.Tasks;
using System.Windows;

namespace SmartStudyPlanner.Views
{
    public partial class WeightOptimizerWindow : Window
    {
        private readonly WeightOptimizerViewModel _weights = new();
        private readonly ModelTrainingViewModel? _training;

        public HocKy? Semester { get; }

        /// <param name="semester">Null: chưa mở học kỳ nào, phần huấn luyện bị ẩn.</param>
        public WeightOptimizerWindow(HocKy? semester)
        {
            InitializeComponent();
            Semester = semester;
            DataContext = _weights;
            if (semester != null) TrainingCard.DataContext = _training = new ModelTrainingViewModel(semester);
            else TrainingCard.Visibility = Visibility.Collapsed;
            Loaded += async (_, _) => await RefreshAsync();
        }

        private Task RefreshAsync() => Task.WhenAll(_weights.LoadSuggestionCommand.ExecuteAsync(null), _training?.LoadAsync() ?? Task.CompletedTask);

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            RefreshButton.IsEnabled = false;
            try { await RefreshAsync(); }
            finally { RefreshButton.IsEnabled = true; }
        }
    }
}
