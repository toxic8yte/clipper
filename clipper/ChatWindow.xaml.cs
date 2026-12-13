using clipper.Services;
using clipper.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Brushes = System.Windows.Media.Brushes;
using TextBox = System.Windows.Controls.TextBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace clipper;

public partial class ChatWindow : Window
{
    private readonly ChatViewModel model;
    private readonly Action openSettings;
    private readonly IMicrophone microphone;
    private readonly ITranscriber recognizer;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? recording;
    private int conversation;

    internal ChatWindow(ChatViewModel model, Action openSettings, IMicrophone microphone, ITranscriber recognizer)
    {
        this.model = model;
        this.openSettings = openSettings;
        this.microphone = microphone;
        this.recognizer = recognizer;
        InitializeComponent();
        DataContext = model;
        Loaded += (_, _) => Input.Focus();
        Closed += (_, _) => { lifetime.Cancel(); recording?.Cancel(); model.Dispose(); };
    }

    internal void Refresh(string name, Visual image, string? provider)
    {
        if (Character.Text != name)
        {
            if (model.Transcribing) { Close(); return; }
            Input.Clear();
        }
        Reset();
        Title = $"Чат · {name}";
        Character.Text = name;
        Avatar.Background = new VisualBrush(image) { Stretch = Stretch.Uniform };
        Provider.Text = provider ?? "Без подключения";
        Configure.Visibility = provider == null ? Visibility.Visible : Visibility.Collapsed;
        Hint.Text = provider == null ? "Для ответа нужен API-ключ. Диктовка работает локально." : "Enter — отправить · Shift+Enter — новая строка";
    }

    private void Reset()
    {
        conversation++;
        model.Clear();
        Messages.Children.Clear();
    }

    private void ConfigureChat(object sender, RoutedEventArgs e) => openSettings();
    private void ClearChat(object sender, RoutedEventArgs e)
    {
        Reset();
        if (!model.Transcribing) Hint.Text = "История очищена.";
    }

    private void Add(string text, bool mine)
    {
        Messages.Children.Add(new Border
        {
            Background = mine ? Brushes.Lavender : Brushes.LemonChiffon,
            HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            CornerRadius = mine ? new(16, 16, 3, 16) : new(16, 16, 16, 3),
            Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 5, 0, 5),
            MaxWidth = 300,
            Child = new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                BorderThickness = new Thickness(0), Background = Brushes.Transparent }
        });
        Scroll.ScrollToEnd();
    }

    private void KeyPressed(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        Submit(sender, e);
    }

    private async void Submit(object sender, RoutedEventArgs e)
    {
        var question = Input.Text.Trim();
        if (question.Length == 0 || !model.CanSend) return;
        int startedIn = conversation;
        Input.Clear();
        Add(question, true);
        Hint.Text = "Думаю…";
        try
        {
            string answer = await model.SubmitAsync(question);
            if (startedIn != conversation) return;
            Add(answer, false);
            if (!model.Transcribing) Hint.Text = "Enter — отправить · Shift+Enter — новая строка";
        }
        catch (OperationCanceledException) { }
        catch (LlmException ex)
        {
            if (startedIn != conversation) return;
            Hint.Text = ex.Message;
            if (Input.Text.Length == 0) Input.Text = question;
            Messages.Children.RemoveAt(Messages.Children.Count - 1);
        }
    }

    private async void Dictate(object sender, RoutedEventArgs e)
    {
        if (recording != null) { recording.Cancel(); return; }
        if (model.Transcribing) return;
        var token = lifetime.Token;
        model.Transcribing = true;
        Mic.IsEnabled = false;
        Hint.Text = recognizer.Installed ? "Подготовка микрофона…" : "Загрузка русской модели Vosk…";
        try
        {
            await Task.Run(() => recognizer.PrepareAsync(token), token);
            token.ThrowIfCancellationRequested();
            using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            recording = stop;
            Mic.IsEnabled = true;
            Mic.Content = "\uE71A";
            Mic.Background = Brushes.LightCoral;
            Mic.ToolTip = "Остановить запись";
            Hint.Text = "Слушаю до 60 секунд. Нажмите ещё раз для остановки.";
            byte[] audio = await microphone.RecordAsync(stop.Token);
            recording = null;
            token.ThrowIfCancellationRequested();
            Mic.IsEnabled = false;
            Hint.Text = "Распознаю речь…";
            string text = await Task.Run(() => recognizer.Recognize(audio, token), token);
            if (token.IsCancellationRequested) return;
            Hint.Text = text.Length == 0 ? "Не расслышал. Попробуйте ещё раз." : "Проверьте текст и нажмите Enter.";
            if (text.Length != 0) Input.Text = (Input.Text.TrimEnd() + " " + text).TrimStart();
            Input.CaretIndex = Input.Text.Length;
        }
        catch (OperationCanceledException) { Hint.Text = "Диктовка прервана."; }
        catch (Exception ex) { Hint.Text = "Диктовка недоступна. " + ex.Message; }
        finally
        {
            recording = null;
            model.Transcribing = false;
            Mic.Content = "\uE720";
            Mic.ToolTip = "Начать диктовку на русском";
            Mic.Background = Brushes.White;
            Mic.IsEnabled = true;
            Input.Focus();
        }
    }
}
