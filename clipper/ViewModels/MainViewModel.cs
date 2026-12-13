using System.ComponentModel;
using System.Windows;

namespace clipper.ViewModels;

internal sealed class MainViewModel : INotifyPropertyChanged
{
    private string status = "";
    private string speech = "";
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Status
    {
        get => status;
        set
        {
            status = value;
            PropertyChanged?.Invoke(this, new(null));
        }
    }
    public string Speech
    {
        get => speech;
        set { speech = value; PropertyChanged?.Invoke(this, new(nameof(Speech))); }
    }
    public Visibility StatusVisibility => Status.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    public double CloudWidth => Status.Length <= 12 ? 155 : 260;
    public double CloudHeight => Status.Length <= 12 ? 84 : double.NaN;
}
