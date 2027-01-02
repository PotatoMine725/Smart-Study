namespace SmartStudyPlanner.Controls
{
    /// <summary>The add and edit form of one task. Its data context is a QuanLyTaskViewModel.</summary>
    public partial class TaskEditorForm : System.Windows.Controls.UserControl
    {
        public TaskEditorForm() => InitializeComponent();

        public void FocusName() => NameBox.Focus();
    }
}
