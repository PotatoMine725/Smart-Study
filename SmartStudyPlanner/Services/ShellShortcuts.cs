using System.Windows.Input;

namespace SmartStudyPlanner.Services
{
    public enum ShellShortcut { None, Search, NewTask, Save, Submit, Close }

    /// <summary>Keyboard shortcuts of the main window.</summary>
    public static class ShellShortcuts
    {
        /// <param name="typing">Focus is in an input, which then keeps the single-letter keys.</param>
        public static ShellShortcut Resolve(Key key, ModifierKeys modifiers, bool typing) => (key, modifiers) switch
        {
            (Key.Escape, ModifierKeys.None) => ShellShortcut.Close,
            (Key.K, ModifierKeys.Control) => ShellShortcut.Search,
            (Key.N, ModifierKeys.Control) => ShellShortcut.NewTask,
            (Key.S, ModifierKeys.Control) => ShellShortcut.Save,
            (Key.Enter, ModifierKeys.Control) => ShellShortcut.Submit,
            _ when typing => ShellShortcut.None,
            (Key.OemQuestion or Key.Divide, ModifierKeys.None) => ShellShortcut.Search,
            (Key.N, ModifierKeys.None or ModifierKeys.Shift) => ShellShortcut.NewTask,
            _ => ShellShortcut.None
        };
    }
}
