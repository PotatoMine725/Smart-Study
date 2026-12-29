using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.ML;
using System;
using System.Threading.Tasks;

namespace SmartStudyPlanner.ViewModels
{
    /// <summary>
    /// Huấn luyện lại mô hình dự đoán thời lượng. Có hai điều kiện khác nhau: số phiên học của học kỳ
    /// quyết định nút có bật không, số dòng kết quả thật quyết định học từ dữ liệu thật hay giả lập.
    /// </summary>
    public partial class ModelTrainingViewModel : ObservableObject
    {
        public const int MinSessions = 50;

        private readonly HocKy _hocKy;
        private readonly IStudyLogRepository _logs;
        private readonly IStudyTimeOutcomeLogRepository _outcomes;
        private readonly IStudyTimeTrainingDataSource _source;
        private readonly Func<IMLModelManager> _model;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RetrainModelCommand))]
        private bool hasEnoughSessions;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ButtonText))]
        private bool usesSyntheticData = true;

        [ObservableProperty] private string sessionLine = string.Empty;
        [ObservableProperty] private string dataLine = string.Empty;
        [ObservableProperty] private string resultMessage = string.Empty;

        public string ButtonText => UsesSyntheticData ? "Huấn luyện bằng dữ liệu giả lập" : "Huấn luyện lại";

        public ModelTrainingViewModel(HocKy hocKy)
            : this(hocKy, ServiceLocator.Get<IStudyLogRepository>(), ServiceLocator.Get<IStudyTimeOutcomeLogRepository>(),
                ServiceLocator.Get<IStudyTimeTrainingDataSource>(), ServiceLocator.Get<IMLModelManager>) { }

        public ModelTrainingViewModel(HocKy hocKy, IStudyLogRepository logs, IStudyTimeOutcomeLogRepository outcomes,
            IStudyTimeTrainingDataSource source, Func<IMLModelManager> model)
        {
            _hocKy = hocKy;
            _logs = logs;
            _outcomes = outcomes;
            _source = source;
            _model = model;
        }

        public async Task LoadAsync()
        {
            try
            {
                int sessions = (await _logs.GetForHocKyAsync(_hocKy)).Count;
                int rows = await _outcomes.CountAsync();
                UsesSyntheticData = rows < StudyTimeTrainingDataSource.MinRows;
                SessionLine = sessions >= MinSessions
                    ? $"Học kỳ này có {sessions} phiên học, đủ điều kiện để huấn luyện."
                    : $"Học kỳ này có {sessions}/{MinSessions} phiên học, còn thiếu {MinSessions - sessions} phiên.";
                DataLine = UsesSyntheticData
                    ? $"Mới có {rows}/{StudyTimeTrainingDataSource.MinRows} kết quả học thật. Nếu huấn luyện bây giờ, ứng dụng dùng dữ liệu giả lập, không phải dữ liệu của bạn."
                    : $"Mô hình sẽ học từ {rows} kết quả học thật của bạn.";
                HasEnoughSessions = sessions >= MinSessions;
            }
            catch (Exception)
            {
                HasEnoughSessions = false;
                DataLine = string.Empty;
                SessionLine = "Không đọc được dữ liệu học. Bấm Làm mới để thử lại.";
            }
        }

        [RelayCommand(CanExecute = nameof(HasEnoughSessions))]
        private async Task RetrainModel()
        {
            if (!HasEnoughSessions) return;
            ResultMessage = "Đang huấn luyện...";
            try
            {
                var real = await _source.BuildAsync();
                bool synthetic = real.Count < StudyTimeTrainingDataSource.MinRows;
                if (synthetic && !UsesSyntheticData)
                {
                    // Người dùng vừa được báo là học từ dữ liệu thật. Không lặng lẽ đổi sang dữ liệu giả lập.
                    await LoadAsync();
                    ResultMessage = "Dữ liệu vừa thay đổi. Hãy kiểm tra lại trước khi huấn luyện.";
                    return;
                }
                bool replaced = await _model().RetrainAsync(synthetic ? SeedDataGenerator.Generate() : real);
                ResultMessage = !replaced ? "Kết quả huấn luyện chưa đủ tốt nên ứng dụng giữ mô hình cũ."
                    : synthetic ? "Đã huấn luyện xong bằng dữ liệu giả lập."
                    : $"Đã huấn luyện xong từ {real.Count} kết quả học thật.";
            }
            catch (Exception)
            {
                ResultMessage = "Không huấn luyện được. Hãy thử lại sau.";
            }
        }
    }
}
