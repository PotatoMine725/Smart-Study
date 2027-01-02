namespace SmartStudyPlanner.Controls
{
    /// <summary>The add and edit form of one subject. Its data context is a QuanLyMonHocViewModel.</summary>
    public partial class SubjectForm : System.Windows.Controls.UserControl
    {
        public SubjectForm() => InitializeComponent();

        public void FocusName() => NameBox.Focus();
    }
}
