using System.Windows;
using System.Windows.Input;
using MenuItem = System.Windows.Controls.MenuItem;

namespace clipper;

public partial class MainWindow
{
    private ChatWindow? chat;

    private void ResizeCharacter(int percent)
    {
        double bottom = Top + Height;
        double right = Left + Width;
        CharacterView.Width = 2.4 * percent;
        CharacterView.Height = CharacterView.Width * CharacterCanvas.Height / CharacterCanvas.Width;
        Width = Math.Max(280, CharacterView.Width + 10);
        Height = 225 + CharacterView.Height;
        if (!IsLoaded) return;
        Left = right - Width;
        Top = bottom - Height;
        var monitor = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        var bounds = monitor.WorkingArea;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        Left = Math.Clamp(Left, bounds.Left / dpi.DpiScaleX, Math.Max(bounds.Left / dpi.DpiScaleX, bounds.Right / dpi.DpiScaleX - Width));
        Top = Math.Clamp(Top, bounds.Top / dpi.DpiScaleY, Math.Max(bounds.Top / dpi.DpiScaleY, bounds.Bottom / dpi.DpiScaleY - Height));
    }

    private void ScaleWheel(object sender, MouseWheelEventArgs e)
    {
        model.Appearance.ScaleBy(e.Delta);
        e.Handled = true;
    }

    private MenuItem SizeMenu()
    {
        var menu = new MenuItem { Header = $"Масштаб · {model.Appearance.Scale}%" };
        foreach (var size in ViewModels.AppearanceViewModel.Sizes)
        {
            var item = new MenuItem { Header = $"{size}%", IsChecked = size == model.Appearance.Scale };
            item.Click += (_, _) => model.Appearance.Resize(size);
            menu.Items.Add(item);
        }
        return menu;
    }

    private void OpenBubbleChat(object sender, MouseButtonEventArgs e) => OpenChat();

    private void OpenChat()
    {
        if (chat == null)
        {
            chat = new ChatWindow(model.BeginChat(), OpenSettings, CharacterCanvas) { Owner = this };
            chat.Closed += (_, _) => { chat = null; model.EndChat(); };
            chat.Show();
        }
        chat.WindowState = WindowState.Normal;
        chat.Activate();
    }
}
