using clipper.Data;
using clipper.Services;

namespace clipper.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly Func<SettingsViewModel> editSettings;
    private readonly Func<ChatViewModel> createChat;
    private ChatViewModel? chat;
    private string status = "", speech = "";
    public CompanionSession Session { get; }
    public AppearanceViewModel Appearance { get; }
    public Command Speak { get; }
    public Command Describe { get; }
    public IReadOnlyList<CharacterPersona> Characters => CharacterPromptLibrary.All;
    public string CharacterId => Session.Selection.Settings.ArchetypeId;
    public string Status => status;
    public string Speech => speech;
    public bool ShowStatus => status.Length != 0;
    public bool ShowSpeech => speech.Length != 0 && !ShowStatus;
    public double CloudWidth => Status.Length <= 12 ? 155 : 260;
    public double CloudHeight => Status.Length <= 12 ? 84 : double.NaN;
    public event Action<bool>? AnimateSpeech;
    public event Action<bool>? SleepChanged;
    public event Action? CharacterChanged;

    public MainViewModel(CompanionSession session, IStyleStore styles, Func<Top, Headwear, Action> dress,
        Func<SettingsViewModel> editSettings, Func<ChatViewModel> createChat)
    {
        Session = session;
        this.createChat = createChat;
        this.editSettings = editSettings;
        Appearance = new(session, styles, dress, ShowMessage);
        Speak = new(async () => await session.SpeakAsync(), () => !session.ChatOpen);
        Describe = new(async () => await session.DescribeAsync(), () => !session.ChatOpen);
        session.Status += ShowMessage;
        session.Spoken += text =>
        {
            status = "";
            speech = text;
            Notify(null);
            AnimateSpeech?.Invoke(!session.Quiet);
        };
        session.SleepChanged += sleeping =>
        {
            if (sleeping) ClearBubble();
            SleepChanged?.Invoke(sleeping);
        };
        session.CharacterChanged += () =>
        {
            ClearBubble();
            UpdateChat();
            CharacterChanged?.Invoke();
        };
    }

    private void ShowMessage(string text)
    {
        status = text;
        if (text.Length != 0) speech = "";
        Notify(null);
    }

    private void ClearBubble()
    {
        speech = "";
        Notify(null);
    }

    public ChatViewModel BeginChat()
    {
        Session.BeginChat();
        chat = createChat();
        UpdateChat();
        Speak.Refresh();
        Describe.Refresh();
        return chat;
    }

    private void UpdateChat()
    {
        var current = Session.Selection;
        chat?.Refresh(current.Character.Current.DisplayName,
            current.Settings.IsConfigured ? current.Settings.Provider : null);
    }

    public void EndChat()
    {
        chat = null;
        Session.EndChat();
        Speak.Refresh();
        Describe.Refresh();
    }

    public SettingsViewModel BeginSettings()
    {
        Session.BeginSettings();
        return editSettings();
    }
}
