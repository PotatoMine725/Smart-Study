using System.Windows;

namespace SmartStudyPlanner.Services
{
    /// <summary>Hỏi trước khi xóa. Nút mặc định là Không, nên Enter vô ý không xóa gì.</summary>
    public static class ConfirmDelete
    {
        public static bool Ask(string question)
            => System.Windows.MessageBox.Show(question, "Xác nhận xóa", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }
}
