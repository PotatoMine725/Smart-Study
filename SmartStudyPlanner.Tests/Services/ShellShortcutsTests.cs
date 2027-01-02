using System.Windows.Input;
using SmartStudyPlanner.Services;
using Xunit;

namespace SmartStudyPlanner.Tests.Services
{
    public class ShellShortcutsTests
    {
        [Theory]
        [InlineData(Key.OemQuestion, ModifierKeys.None, ShellShortcut.Search)]
        [InlineData(Key.Divide, ModifierKeys.None, ShellShortcut.Search)]
        [InlineData(Key.K, ModifierKeys.Control, ShellShortcut.Search)]
        [InlineData(Key.N, ModifierKeys.None, ShellShortcut.NewTask)]
        [InlineData(Key.N, ModifierKeys.Shift, ShellShortcut.NewTask)]
        [InlineData(Key.N, ModifierKeys.Control, ShellShortcut.NewTask)]
        [InlineData(Key.S, ModifierKeys.Control, ShellShortcut.Save)]
        [InlineData(Key.Enter, ModifierKeys.Control, ShellShortcut.Submit)]
        [InlineData(Key.Escape, ModifierKeys.None, ShellShortcut.Close)]
        [InlineData(Key.OemQuestion, ModifierKeys.Shift, ShellShortcut.None)] // "?"
        [InlineData(Key.N, ModifierKeys.Alt, ShellShortcut.None)]
        [InlineData(Key.S, ModifierKeys.None, ShellShortcut.None)]
        [InlineData(Key.S, ModifierKeys.Control | ModifierKeys.Shift, ShellShortcut.None)]
        public void OutsideInputs(Key key, ModifierKeys modifiers, ShellShortcut expected)
            => Assert.Equal(expected, ShellShortcuts.Resolve(key, modifiers, typing: false));

        [Theory]
        [InlineData(Key.OemQuestion, ModifierKeys.None, ShellShortcut.None)]
        [InlineData(Key.N, ModifierKeys.None, ShellShortcut.None)]
        [InlineData(Key.N, ModifierKeys.Shift, ShellShortcut.None)]
        [InlineData(Key.N, ModifierKeys.Control, ShellShortcut.NewTask)]
        [InlineData(Key.S, ModifierKeys.Control, ShellShortcut.Save)]
        [InlineData(Key.Enter, ModifierKeys.Control, ShellShortcut.Submit)]
        [InlineData(Key.Escape, ModifierKeys.None, ShellShortcut.Close)]
        public void WhileTyping_SingleKeysBelongToTheInput(Key key, ModifierKeys modifiers, ShellShortcut expected)
            => Assert.Equal(expected, ShellShortcuts.Resolve(key, modifiers, typing: true));
    }
}
