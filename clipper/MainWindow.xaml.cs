using clipper.Data;
using clipper.Models;
using clipper.Services;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Application = System.Windows.Application;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;
using Separator = System.Windows.Controls.Separator;
using Point = System.Windows.Point;

namespace clipper;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer appWatcherTimer;
    private readonly DispatcherTimer speechTimer;
    private readonly CharacterSpriteService spriteService;
    private readonly CursorTrackingService cursorTrackingService;
    private readonly ClippyStateService stateService = new();
    private readonly TrayService trayService;
    private readonly BlinkService blinkService;
    private readonly SleepService sleepService = new();
    private readonly StyleStore styles;
    private readonly Personalization style;
    private readonly WardrobeRenderer wardrobe;
    private readonly CharacterSelection selection;
    private readonly DialogueService dialogue;
    private readonly ReactionCoordinator reactions;
    private readonly ITextGenerator generator;
    private readonly IModelSource models;
    private readonly IMicrophone microphone;
    private readonly ITranscriber recognizer;
    private readonly ViewModels.MainViewModel model = new();
    private LlmSettings settings => selection.Settings;
    private ArchetypeService archetypeService => selection.Character;
    private SettingsWindow? settingsWindow;
    private Point? pressPoint;
    private bool dragging;
    private bool reallyExit;

    internal MainWindow(ISettingsStore store, StyleStore styles, ITextGenerator generator, IModelSource models,
        IMicrophone microphone, ITranscriber recognizer, AppReactionService local, TimeProvider clock,
        Func<ActiveWindowInfo> foreground, Func<string, ArchetypeDefinition> loadCharacter)
    {
        InitializeComponent();
        DataContext = model;
        this.styles = styles;
        this.generator = generator;
        this.models = models;
        this.microphone = microphone;
        this.recognizer = recognizer;
        style = styles.Load();
        spriteService = new CharacterSpriteService(CharacterCanvas, EyesCanvas, ClippyImage);
        wardrobe = new WardrobeRenderer(Wardrobe);
        selection = new CharacterSelection(store, style, PrepareView, loadCharacter);
        selection.Initialize();
        ResizeCharacter(style.Scale);
        dialogue = new DialogueService(selection, style, generator, local, clock);
        dialogue.Status += SetStatus;
        dialogue.Spoken += Say;
        reactions = new ReactionCoordinator(local, clock, foreground);
        trayService = new TrayService();
        trayService.ShowRequested += ShowFromTray;
        trayService.SettingsRequested += OpenSettings;
        trayService.ExitRequested += ExitFromTray;
        sleepService.IdleReached += OnClippyFellAsleep;
        sleepService.ActivityDetected += OnUserActivityDetected;
        blinkService = new BlinkService(value => spriteService.SetBlinking(value && stateService.CanBlink));
        cursorTrackingService = new CursorTrackingService(CharacterCanvas, spriteService);
        appWatcherTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        appWatcherTimer.Tick += AppWatcherTimer_Tick;
        speechTimer = new DispatcherTimer { Interval = AnimationService.SpeechAnimationDuration };
        speechTimer.Tick += (_, _) =>
        {
            speechTimer.Stop();
            if (stateService.CurrentState == ClippyState.Speaking) stateService.TryTransition(ClippyState.Idle);
        };
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        MoveToBottomRight();
        AnimationService.StartIdle(ClippyTranslate, ClippyRotate, ClippyScale);
        blinkService.Start();
        sleepService.Start();
        appWatcherTimer.Start();
        cursorTrackingService.Start();
        if (selection.Warning != null) SetStatus(selection.Warning);
        else if (archetypeService.CanSpeakAutomatically())
            await GenerateSpeechAsync(settings.IsConfigured ? SpeechEvent.Greeting : SpeechEvent.SaySomething, automatic: true);
    }

    private Action PrepareView(ArchetypeDefinition definition)
    {
        var draw = spriteService.PrepareSprites(definition.Sprites);
        var dress = wardrobe.Prepare(definition.Id, style.Top, style.Head);
        return () => { draw(); dress(); };
    }

    private void SetStatus(string text)
    {
        model.Status = text;
        if (text.Length != 0) SpeechBubble.Visibility = Visibility.Collapsed;
    }

    private void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        MoveToBottomRight();
    }

    private void MoveToBottomRight()
    {
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 20;
        Top = workArea.Bottom - Height - 20;
    }

    private void Say(string text)
    {
        if (!IsVisible || !stateService.TryTransition(ClippyState.Speaking)) return;
        SetStatus("");
        model.Speech = text;
        SpeechBubble.Visibility = Visibility.Visible;
        if (!style.Current().Quiet) AnimationService.React(ClippyTranslate);
        AnimationService.AnimateSpeechBubble(SpeechBubble);
        speechTimer.Stop();
        speechTimer.Start();
    }

    private Task<bool> GenerateSpeechAsync(SpeechEvent speechEvent, bool automatic = false, ActiveWindowInfo? window = null)
    {
        if (reallyExit || !IsVisible || settingsWindow != null || stateService.IsSleeping || chat != null
            || (automatic && selection.RequiresRecovery))
            return Task.FromResult(false);
        return dialogue.SpeakAsync(speechEvent, automatic, window);
    }

    private void OnClippyFellAsleep()
    {
        if (settingsWindow != null || chat != null) return;
        dialogue.Cancel();
        speechTimer.Stop();
        if (!stateService.TryTransition(ClippyState.Sleeping)) return;
        blinkService.Stop();
        spriteService.SetSleeping(true);
        SpeechBubble.Visibility = Visibility.Collapsed;
    }

    private async void OnUserActivityDetected()
    {
        if (!stateService.IsSleeping) return;
        if (!reactions.CanWake(archetypeService)) return;
        WakeCharacter();
        await GenerateSpeechAsync(SpeechEvent.WakeUp, automatic: true);
    }

    private void WakeCharacter()
    {
        if (!stateService.TryTransition(ClippyState.WakingUp)) return;
        sleepService.ResetIdleCycle();
        spriteService.SetSleeping(false);
        stateService.TryTransition(ClippyState.Idle);
        blinkService.Start();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        dialogue.Cancel();
        blinkService.Stop();
        appWatcherTimer.Stop();
        sleepService.Stop();
        speechTimer.Stop();
        cursorTrackingService.Stop();
        trayService.Dispose();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (reallyExit) return;
        e.Cancel = true;
        HideToTray();
    }

    private void HideToTray()
    {
        chat?.Close();
        dialogue.Cancel();
        Hide();
    }

    internal void Exit()
    {
        reallyExit = true;
        Close();
    }

    private void ExitFromTray()
    {
        reallyExit = true;
        settingsWindow?.Close();
        dialogue.Cancel();
        Application.Current.Shutdown();
    }

    private void Clippy_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var position = System.Windows.Forms.Cursor.Position;
        pressPoint = new Point(position.X, position.Y);
        dragging = false;
        CharacterView.CaptureMouse();
        e.Handled = true;
    }

    // A movement threshold preserves dragging while a normal left click speaks.
    private void Clippy_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (pressPoint is not { } start || dragging || e.LeftButton != MouseButtonState.Pressed) return;
        var position = System.Windows.Forms.Cursor.Position;
        if (Math.Abs(position.X - start.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        dragging = true;
        CharacterView.ReleaseMouseCapture();
        try { DragMove(); }
        catch (InvalidOperationException) { }
        pressPoint = null;
    }

    private async void Clippy_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        bool clicked = pressPoint != null && !dragging;
        pressPoint = null;
        CharacterView.ReleaseMouseCapture();
        e.Handled = true;
        if (!clicked) return;
        if (chat != null) { OpenChat(); return; }
        if (stateService.IsSleeping) WakeCharacter();
        await GenerateSpeechAsync(SpeechEvent.Poked);
    }

    private async void AppWatcherTimer_Tick(object? sender, EventArgs e)
    {
        if (!IsVisible || settingsWindow != null || chat != null) return;
        if (selection.RequiresRecovery) return;
        await reactions.PollAsync(stateService, archetypeService, style.Current(), settings,
            window => GenerateSpeechAsync(SpeechEvent.AppChanged, true, window));
    }

    internal async void OpenSettings()
    {
        if (reallyExit) return;
        if (settingsWindow != null) { settingsWindow.Activate(); return; }
        dialogue.Cancel();
        if (stateService.IsSleeping) WakeCharacter();
        sleepService.Stop();
        settingsWindow = new SettingsWindow(new ViewModels.SettingsViewModel(settings, selection.Save, generator, models,
            selection.RequiresRecovery));
        if (IsVisible) settingsWindow.Owner = (Window?)chat ?? this;
        bool saved = settingsWindow.ShowDialog() == true;
        settingsWindow = null;
        if (reallyExit) return;
        sleepService.Start();
        if (!saved) { if (selection.Warning != null) SetStatus(selection.Warning); return; }
        OnCharacterChanged();
        if (chat == null) await GenerateSpeechAsync(SpeechEvent.Greeting, automatic: true);
    }

    private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu();
        var phraseItem = new MenuItem { Header = "Сказать что-нибудь" };
        phraseItem.Click += async (_, _) => await GenerateSpeechAsync(SpeechEvent.SaySomething);
        var currentWindowItem = new MenuItem { Header = "Что я сейчас вижу?" };
        currentWindowItem.Click += async (_, _) =>
        {
            if (!settings.IsConfigured)
            {
                Say(reactions.LastWindow is { } info ? $"{info.ProcessName}\n{info.Title}" : "Пока ничего не видел.");
                return;
            }
            if (!settings.ShareWindowContext)
            {
                SetStatus("Передача контекста выключена. Включите её в настройках LLM.");
                return;
            }
            await GenerateSpeechAsync(SpeechEvent.CurrentWindow, window: reactions.LastWindow);
        };
        var settingsItem = new MenuItem { Header = "Настройки LLM и промпты…" };
        settingsItem.Click += (_, _) => OpenSettings();
        var characters = new MenuItem { Header = "Персонаж" };
        foreach (var persona in CharacterPromptLibrary.All)
        {
            var item = new MenuItem
            {
                Header = persona.DisplayName, IsCheckable = true, IsChecked = settings.ArchetypeId == persona.Id
            };
            item.Click += async (_, _) => await ChangeArchetypeAsync(persona.Id);
            characters.Items.Add(item);
        }
        var resetItem = new MenuItem { Header = "Вернуться в угол" };
        resetItem.Click += (_, _) => MoveToBottomRight();
        var hideItem = new MenuItem { Header = "Спрятаться в трей" };
        hideItem.Click += (_, _) => HideToTray();
        var exitItem = new MenuItem { Header = "Выйти" };
        exitItem.Click += (_, _) => ExitFromTray();
        var chatItem = new MenuItem { Header = "Открыть чат…" };
        chatItem.Click += (_, _) => OpenChat();
        menu.Items.Add(chatItem);
        menu.Items.Add(SizeMenu());
        phraseItem.IsEnabled = currentWindowItem.IsEnabled = chat == null;
        menu.Items.Add(phraseItem);
        menu.Items.Add(currentWindowItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(characters);
        AddStyleMenus(menu);
        menu.Items.Add(new Separator());
        menu.Items.Add(resetItem);
        menu.Items.Add(hideItem);
        menu.Items.Add(exitItem);
        menu.IsOpen = true;
    }

    private void OnCharacterChanged()
    {
        dialogue.Reset();
        speechTimer.Stop();
        blinkService.Stop();
        ResizeCharacter(style.Scale);
        RefreshChat();
        if (stateService.IsSleeping) WakeCharacter();
        else
        {
            stateService.TryTransition(ClippyState.Idle);
            sleepService.ResetIdleCycle();
            blinkService.Start();
        }
        SpeechBubble.Visibility = Visibility.Collapsed;
        reactions.Reset();
    }

    internal Task ChangeArchetypeAsync(string id) => SelectCharacterAsync(id, greet: true);

    private async Task SelectCharacterAsync(string id, bool greet)
    {
        if (settingsWindow != null || (settings.ArchetypeId == id && selection.Warning == null)) return;
        var error = selection.Select(id);
        if (error != null) { SetStatus(error); return; }
        OnCharacterChanged();
        if (greet && chat == null) await GenerateSpeechAsync(SpeechEvent.Greeting);
    }
}
