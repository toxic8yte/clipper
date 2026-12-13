using clipper.ViewModels;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace clipper;

public partial class ChatWindow : Window
{
    private readonly ChatViewModel model;
    private readonly Action openSettings;

    internal ChatWindow(ChatViewModel model, Action openSettings, Visual image)
    {
        this.model = model;
        this.openSettings = openSettings;
        InitializeComponent();
        DataContext = model;
        Avatar.Background = new VisualBrush(image) { Stretch = Stretch.Uniform };
        model.Messages.CollectionChanged += (_, _) => Scroll.ScrollToEnd();
        model.Dictated += () =>
        {
            Input.CaretIndex = Input.Text.Length;
            if (IsActive) Input.Focus();
        };
        Loaded += (_, _) => Input.Focus();
        Closed += (_, _) => model.Dispose();
    }

    private void ConfigureChat(object sender, RoutedEventArgs e) => openSettings();

    private void KeyPressed(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        model.Send.Execute(null);
    }
}
