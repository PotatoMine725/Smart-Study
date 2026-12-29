using System;
using System.Windows.Controls;
using SmartStudyPlanner.ViewModels;

namespace SmartStudyPlanner.Services
{
    /// <summary>Lists a page again after the side panel closed, only while the page is on screen.</summary>
    public static class PageEditRefresh
    {
        public static void Attach(Page page, TaskEditorHost editor, Action refresh)
        {
            page.Loaded += (_, _) =>
            {
                editor.Changed -= refresh; // Loaded can come twice without Unloaded
                editor.Changed += refresh;
            };
            page.Unloaded += (_, _) => editor.Changed -= refresh;
        }
    }
}
