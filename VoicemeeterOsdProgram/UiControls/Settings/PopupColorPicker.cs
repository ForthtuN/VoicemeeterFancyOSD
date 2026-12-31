using System.Windows;
using System.Windows.Input;

namespace VoicemeeterOsdProgram.UiControls.Settings;

// The picker is a modal WPF window only when the user explicitly clicks a color swatch.
internal sealed class PopupColorPicker
{
    public string Pick(Window owner, string title, string effective, string themeColor, bool currentUsesTheme)
    {
        var view = new PopupColorPickerView(title, effective, themeColor, currentUsesTheme);
        var dialog = new Window
        {
            Title = title,
            Content = view,
            Owner = owner,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            ShowInTaskbar = false
        };
        view.AcceptRequested += (_, _) => dialog.DialogResult = true;
        view.CancelRequested += (_, _) => dialog.DialogResult = false;
        view.DragRequested += (_, _) => dialog.DragMove();
        dialog.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                dialog.DialogResult = false;
            }
        };
        return dialog.ShowDialog() == true ? view.SelectedColor : null;
    }
}
