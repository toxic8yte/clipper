using clipper.ViewModels;
using System.Diagnostics;
using System.Windows;

namespace clipper;

public partial class SettingsWindow : Window
{
    internal SettingsViewModel Model { get; }

    internal SettingsWindow(SettingsViewModel model)
    {
        Model = model;
        InitializeComponent();
        DataContext = model;
        // PasswordBox.Password is intentionally not a dependency property.
        KeyBox.Password = model.Connection.ApiKey;
        model.Connection.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ConnectionViewModel.ApiKey) && KeyBox.Password != model.Connection.ApiKey)
                KeyBox.Password = model.Connection.ApiKey;
        };
        model.Saved += () => DialogResult = true;
        Loaded += async (_, _) => await model.Connection.StartAsync();
        Closed += (_, _) => model.Dispose();
    }

    private void Key_Changed(object sender, RoutedEventArgs e) => Model.Connection.ApiKey = KeyBox.Password;

    private void OpenKeyPage_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(Model.Connection.Info.KeyUrl) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        { Model.Connection.Status = "Не удалось открыть браузер."; }
    }
}
