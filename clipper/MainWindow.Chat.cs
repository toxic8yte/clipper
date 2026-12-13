using clipper.Data;
using clipper.Services;
using System.Windows;
using System.Windows.Input;
using MenuItem = System.Windows.Controls.MenuItem;

namespace clipper;

public partial class MainWindow
{
    private ChatWindow? chat;
    private static readonly int[] Sizes = [30, 40, 50, 60, 75, 90, 100, 125, 150];
    internal bool CanChat => settings.IsConfigured;

    private void ResizeCharacter(int percent)
    {
        if (!Sizes.Contains(percent)) percent = 60;
        style.Scale = percent;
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
        int index = Math.Clamp(Array.IndexOf(Sizes, style.Scale) + Math.Sign(e.Delta), 0, Sizes.Length - 1);
        ResizeCharacter(Sizes[index]);
        style.Save();
        e.Handled = true;
    }

    private MenuItem SizeMenu()
    {
        var menu = new MenuItem { Header = $"Масштаб · {style.Scale}%" };
        foreach (var size in Sizes)
        {
            var item = new MenuItem { Header = $"{size}%", IsChecked = size == style.Scale };
            item.Click += (_, _) => { ResizeCharacter(size); style.Save(); };
            menu.Items.Add(item);
        }
        return menu;
    }

    private void OpenBubbleChat(object sender, MouseButtonEventArgs e) => OpenChat();

    private void OpenChat()
    {
        if (chat == null)
        {
            CancelSpeech();
            if (stateService.IsSleeping) WakeCharacter();
            chat = new ChatWindow(this) { Owner = this };
            chat.Closed += (_, _) => { chat = null; SetStatus(""); sleepService.ResetIdleCycle(); };
            RefreshChat();
            chat.Show();
        }
        chat.WindowState = WindowState.Normal;
        chat.Activate();
    }

    private void RefreshChat() => chat?.Refresh(archetypeService.Current.DisplayName,
        CharacterCanvas, CanChat ? settings.Provider.ToString() : null);

    internal async Task<string> AnswerAsync(List<string> history, string question, CancellationToken token)
    {
        CancelSpeech();
        if (stateService.IsSleeping) WakeCharacter();
        SetStatus("Думаю…");
        var snapshot = SettingsStore.Copy(settings);
        var system = snapshot.SystemPrompt.Replace(
            "Return only one fresh speech-bubble line: 1-2 short sentences, at most 180 characters.",
            "Answer naturally and concisely in the chat. Use history for context.")
            + "\n" + snapshot.CharacterPrompts[snapshot.ArchetypeId]
            + $"\nLanguage: {snapshot.Language}. Tone: {style.Current().Tone}. Reply to the latest message in this chat.";
        var user = System.Text.Json.JsonSerializer.Serialize(new {
            history = history.Chunk(2).Select(pair => new { user = pair[0], assistant = pair[1] }),
            message = question
        });
        try
        {
            var result = await llm.GenerateAsync(snapshot, system, user, token, chatMode: true);
            token.ThrowIfCancellationRequested();
            Say(LlmService.BubbleText(result));
            return result;
        }
        finally { if (!token.IsCancellationRequested) SetStatus(""); }
    }
}
