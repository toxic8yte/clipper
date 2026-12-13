using clipper.Services;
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
    private readonly MainWindow host;
    private readonly List<string> history = [];
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? recording;
    private CancellationTokenSource? reply;
    private bool transcribing;

    internal ChatWindow(MainWindow host)
    {
        this.host = host;
        InitializeComponent();
        Loaded += (_, _) => Input.Focus();
        Closed += (_, _) => { lifetime.Cancel(); recording?.Cancel(); reply?.Cancel(); };
    }

    internal void Refresh(string name, Visual image, string? provider)
    {
        if (Character.Text != name)
        {
            if (transcribing) { Close(); return; }
            Input.Clear();
        }
        Reset();
        Title = $"Чат · {name}";
        Character.Text = name;
        Avatar.Background = new VisualBrush(image) { Stretch = Stretch.Uniform };
        Provider.Text = provider ?? "Без подключения";
        Configure.Visibility = provider == null ? Visibility.Visible : Visibility.Collapsed;
        Hint.Text = provider == null ? "Для ответа нужен API-ключ. Диктовка работает локально." : "Enter — отправить · Shift+Enter — новая строка";
        Ready();
    }

    private void Ready()
    {
        Send.IsEnabled = host.CanChat && !transcribing && reply == null;
        Input.IsReadOnly = transcribing;
    }

    private void Reset()
    {
        reply?.Cancel();
        reply = null;
        history.Clear();
        Messages.Children.Clear();
        Ready();
    }

    private void ConfigureChat(object sender, RoutedEventArgs e) => host.OpenSettings();
    private void ClearChat(object sender, RoutedEventArgs e)
    {
        host.CancelSpeech();
        Reset();
        if (!transcribing) Hint.Text = "История очищена.";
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
        if (question.Length == 0 || !Send.IsEnabled) return;
        using var request = new CancellationTokenSource();
        reply = request;
        Ready();
        Input.Clear();
        Add(question, true);
        Hint.Text = "Думаю…";
        try
        {
            string answer = await host.AnswerAsync(history, question, request.Token);
            if (request.IsCancellationRequested) return;
            history.Add(question);
            history.Add(answer);
            if (history.Count > 12) history.RemoveRange(0, 2);
            Add(answer, false);
            if (!transcribing) Hint.Text = "Enter — отправить · Shift+Enter — новая строка";
        }
        catch (OperationCanceledException) { }
        catch (LlmException ex)
        {
            if (request.IsCancellationRequested) return;
            Hint.Text = ex.Message;
            if (Input.Text.Length == 0) Input.Text = question;
            Messages.Children.RemoveAt(Messages.Children.Count - 1);
        }
        finally
        {
            if (reply == request) { reply = null; Ready(); }
        }
    }

    private async void Dictate(object sender, RoutedEventArgs e)
    {
        if (recording != null) { recording.Cancel(); return; }
        if (transcribing) return;
        var token = lifetime.Token;
        transcribing = true;
        Ready();
        Mic.IsEnabled = false;
        Hint.Text = Dictation.Installed ? "Подготовка микрофона…" : "Загрузка русской модели Vosk…";
        try
        {
            await Task.Run(() => Dictation.PrepareAsync(token), token);
            token.ThrowIfCancellationRequested();
            using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            recording = stop;
            Mic.IsEnabled = true;
            Mic.Content = "\uE71A";
            Mic.Background = Brushes.LightCoral;
            Mic.ToolTip = "Остановить запись";
            Hint.Text = "Слушаю до 60 секунд. Нажмите ещё раз для остановки.";
            byte[] audio = await Dictation.RecordAsync(stop.Token);
            recording = null;
            token.ThrowIfCancellationRequested();
            Mic.IsEnabled = false;
            Hint.Text = "Распознаю речь…";
            string text = await Task.Run(() => Dictation.Recognize(audio, token), token);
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
            transcribing = false;
            Mic.Content = "\uE720";
            Mic.ToolTip = "Начать диктовку на русском";
            Mic.Background = Brushes.White;
            Mic.IsEnabled = true;
            Ready();
            Input.Focus();
        }
    }
}
