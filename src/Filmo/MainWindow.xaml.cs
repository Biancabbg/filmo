using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Filmo.Views;

namespace Filmo;

public partial class MainWindow : Window
{
    public Store Store { get; }
    public Library Library { get; }
    public Profile? Profile { get; private set; }
    /// <summary>Classificação máxima liberada nesta sessão.</summary>
    public int Limit { get; private set; }

    public HomeView? CurrentHome => Page.Content as HomeView;

    public MainWindow()
    {
        InitializeComponent();
        Store = new Store();
        Library = new Library(Store);
        SourceInitialized += (_, _) =>
        {
            var on = 1; // barra de título escura (Windows 10 2004+ e 11)
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, sizeof(int));
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && Overlay.Visibility == Visibility.Visible && Player.Visibility != Visibility.Visible)
            {
                CloseOverlay();
                e.Handled = true;
            }
        };
        ShowProfiles();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public void ShowProfiles()
    {
        Profile = null;
        Limit = 0;
        CloseOverlay();
        Page.Content = new ProfilesView(this);
    }

    public void EnterProfile(Profile profile, int limit)
    {
        Profile = profile;
        Limit = limit;
        CloseOverlay();
        Page.Content = new HomeView(this);
    }

    public void ShowSettings(Action back)
    {
        CloseOverlay();
        Page.Content = new SettingsView(this, back);
    }

    public void ShowOverlay(UIElement content)
    {
        Overlay.Content = content;
        Overlay.Visibility = Visibility.Visible;
        // Impede o teclado de alcançar a tela de trás.
        Page.IsEnabled = false;
    }

    public void CloseOverlay()
    {
        Overlay.Content = null;
        Overlay.Visibility = Visibility.Collapsed;
        Page.IsEnabled = true;
    }

    public void Play(MediaItem item, IReadOnlyList<MediaItem>? queue = null)
    {
        if (Profile == null || !Classifier.Allowed(item, Limit)) return;
        CloseOverlay();
        var player = new PlayerView(this, item, queue ?? new[] { item });
        Page.Visibility = Visibility.Collapsed;
        Player.Content = player;
        Player.Visibility = Visibility.Visible;
    }

    public void ClosePlayer()
    {
        Player.Content = null;
        Player.Visibility = Visibility.Collapsed;
        Page.Visibility = Visibility.Visible;
        (Page.Content as HomeView)?.Reload();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        (Player.Content as PlayerView)?.Shutdown();
        base.OnClosing(e);
    }
}
