using clipper.Services;
using clipper.ViewModels;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Application = System.Windows.Application;
using Point = System.Windows.Point;

namespace clipper;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer appWatcherTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer idleTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer speechTimer = new() { Interval = AnimationService.SpeechAnimationDuration };
    private readonly CursorTrackingService cursorTrackingService;
    private readonly DesktopUpdates? updates;
    private readonly TrayService trayService;
    private readonly BlinkService blinkService;
    private readonly MainViewModel model;
    private SettingsWindow? settingsWindow;
    private Point? pressPoint;
    private bool dragging;
    private bool reallyExit;

    internal MainWindow(Func<CharacterSpriteService, WardrobeRenderer, MainViewModel> createModel, DesktopUpdates? updates = null)
    {
        InitializeComponent();
        var sprites = new CharacterSpriteService(CharacterCanvas, EyesCanvas, ClippyImage);
        model = createModel(sprites, new WardrobeRenderer(Wardrobe));
        DataContext = model;
        ResizeCharacter(model.Appearance.Scale);
        model.Appearance.Resized += ResizeCharacter;
        this.updates = updates;
        trayService = new TrayService();
        if (updates != null)
        {
            trayService.AddUpdates(updates);
            updates.ExitRequested += ExitFromTray;
        }
        trayService.ShowRequested += ShowFromTray;
        trayService.SettingsRequested += OpenSettings;
        trayService.ExitRequested += ExitFromTray;
        blinkService = new BlinkService(value => sprites.SetBlinking(value && model.Session.CanBlink));
        cursorTrackingService = new CursorTrackingService(CharacterCanvas, sprites);
        appWatcherTimer.Tick += async (_, _) => await model.Session.PollAsync();
        idleTimer.Tick += async (_, _) => await model.Session.CheckIdleAsync();
        speechTimer.Tick += (_, _) => { speechTimer.Stop(); model.Session.EndSpeech(); };
        model.AnimateSpeech += AnimateSpeech;
        model.SleepChanged += sleeping =>
        {
            speechTimer.Stop();
            blinkService.Stop();
            sprites.SetSleeping(sleeping);
            if (!sleeping) blinkService.Start();
        };
        model.CharacterChanged += () =>
        {
            speechTimer.Stop();
            ResizeCharacter(model.Appearance.Scale);
            blinkService.Start();
        };
        IsVisibleChanged += (_, _) => model.Session.SetVisible(IsVisible);
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        MoveToBottomRight();
        AnimationService.StartIdle(ClippyTranslate, ClippyRotate, ClippyScale);
        blinkService.Start();
        idleTimer.Start();
        appWatcherTimer.Start();
        cursorTrackingService.Start();
        await model.Session.StartAsync();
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

    private void AnimateSpeech(bool react)
    {
        if (react) AnimationService.React(ClippyTranslate);
        AnimationService.AnimateSpeechBubble(SpeechBubble);
        speechTimer.Stop();
        speechTimer.Start();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        model.Session.SetVisible(false);
        blinkService.Stop();
        appWatcherTimer.Stop();
        idleTimer.Stop();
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
        model.Session.SetVisible(false);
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
        await model.Session.PokeAsync();
    }

    private async void OpenSettings()
    {
        if (reallyExit) return;
        if (settingsWindow != null) { settingsWindow.Activate(); return; }
        settingsWindow = new SettingsWindow(model.BeginSettings());
        if (IsVisible) settingsWindow.Owner = (Window?)chat ?? this;
        bool saved = settingsWindow.ShowDialog() == true;
        settingsWindow = null;
        if (!reallyExit) await model.Session.EndSettingsAsync(saved);
    }

    internal Task ChangeArchetypeAsync(string id) => model.Session.SelectAsync(id);
}
