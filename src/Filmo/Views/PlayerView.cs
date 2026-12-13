using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LibVLCSharp.Shared;
using LibVLCSharp.WPF;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace Filmo.Views;

public class PlayerView : UserControl
{
    private static LibVLC? _vlc;
    private readonly MainWindow _main;
    private readonly IReadOnlyList<MediaItem> _queue;
    private readonly MediaPlayer _player;
    private readonly VideoView _video = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly TextBlock _title = Ui.Text("", 15, true);
    private readonly TextBlock _time = Ui.Text("", 13, color: "Muted");
    private readonly TextBlock _message = Ui.Text("", 18);
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1, IsMoveToPointEnabled = true, Focusable = false };
    private readonly Slider _volume = new() { Width = 110, Maximum = 100, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
    private readonly Button _pause;
    private readonly ComboBox _audio = new() { Width = 130, Focusable = false, ToolTip = "Áudio", Visibility = Visibility.Collapsed };
    private readonly ComboBox _subs = new() { Width = 130, Focusable = false, ToolTip = "Legendas", Visibility = Visibility.Collapsed };
    private readonly Border _bar;
    private readonly Border _top;
    private int _index;
    private long _resume;
    private bool _syncing, _closed, _fullscreen, _started;
    private int _ticks;
    private WindowState _previousState;

    private MediaItem Current => _queue[_index];

    public PlayerView(MainWindow main, MediaItem item, IReadOnlyList<MediaItem> queue)
    {
        _main = main;
        _queue = queue;
        _index = Math.Max(0, queue.ToList().IndexOf(item));
        if (_vlc == null)
        {
            LibVLCSharp.Shared.Core.Initialize();
            _vlc = new LibVLC("--no-video-title-show");
        }
        _player = new MediaPlayer(_vlc) { EnableMouseInput = false, EnableKeyInput = false };
        _player.EnableHardwareDecoding = main.Store.Settings.HardwareDecoding;

        _pause = Ui.Button("⏸", TogglePause);
        var prev = Ui.Button("⏮", () => Step(-1));
        var next = Ui.Button("⏭", () => Step(1));
        prev.IsEnabled = next.IsEnabled = queue.Count > 1;
        foreach (var b in new[] { _pause, prev, next }) b.Focusable = false;

        _volume.Value = main.Store.Settings.Volume;
        _volume.ValueChanged += (_, _) => { _player.Volume = (int)_volume.Value; main.Store.Settings.Volume = (int)_volume.Value; };
        _seek.ValueChanged += (_, _) => { if (!_syncing && _player.IsSeekable) _player.Position = (float)_seek.Value; };
        _audio.SelectionChanged += (_, _) => { if (!_syncing && _audio.SelectedValue is int id) _player.SetAudioTrack(id); };
        _subs.SelectionChanged += (_, _) => { if (!_syncing && _subs.SelectedValue is int id) _player.SetSpu(id); };

        var full = Ui.Button("⛶ Tela cheia", ToggleFullscreen);
        full.Focusable = false;
        var controls = Ui.Row(prev, _pause, next, _time);
        var right = Ui.Row(_audio, _subs, Ui.Text("🔊"), _volume, full);
        foreach (FrameworkElement c in right.Children) c.VerticalAlignment = VerticalAlignment.Center;
        _time.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(right, Dock.Right);
        var line = new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { right, controls } };
        _bar = new Border { Background = Ui.Res("Panel"), Padding = new Thickness(16, 8, 16, 10), Child = new StackPanel { Children = { _seek, line } } };

        var back = Ui.Button("←  Voltar", Close);
        back.Focusable = false;
        _title.VerticalAlignment = VerticalAlignment.Center;
        _top = new Border { Background = Ui.Res("Panel"), Padding = new Thickness(16, 8, 16, 8), Child = Ui.Row(back, _title) };

        // O vídeo é uma janela nativa: cliques e mensagens precisam ficar no conteúdo do VideoView.
        _message.HorizontalAlignment = HorizontalAlignment.Center;
        _message.VerticalAlignment = VerticalAlignment.Center;
        _message.Foreground = Brushes.White;
        var surface = new Grid { Background = Ui.Brush("#01000000"), Children = { _message } };
        surface.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) ToggleFullscreen(); };
        surface.MouseWheel += (_, e) => _volume.Value += e.Delta > 0 ? 5 : -5;
        _video.Content = surface;

        var root = new DockPanel { Background = Brushes.Black };
        DockPanel.SetDock(_top, Dock.Top);
        DockPanel.SetDock(_bar, Dock.Bottom);
        root.Children.Add(_top);
        root.Children.Add(_bar);
        root.Children.Add(_video);
        Content = root;
        Focusable = true;

        _player.Playing += (_, _) => Post(OnPlaying);
        _player.Paused += (_, _) => Post(() => _pause.Content = "▶");
        _player.Buffering += (_, e) => { var cache = e.Cache; Post(() => _message.Text = cache < 100 ? $"Carregando… {cache:0}%" : ""); };
        _player.EncounteredError += (_, _) => Post(() => _message.Text = "Não foi possível reproduzir. O canal pode estar fora do ar.");
        _player.EndReached += (_, _) => Post(OnEnd);
        _timer.Tick += (_, _) => Tick();

        _video.Loaded += (_, _) =>
        {
            if (_started) return;
            _started = true;
            _video.MediaPlayer = _player;
            // Teclas chegam também pela janela transparente do vídeo.
            if (Window.GetWindow(surface) is { } overlay && overlay != _main) overlay.PreviewKeyDown += OnKey;
            Dispatcher.BeginInvoke(() => { if (!_closed) { Start(); Focus(); } });
        };
        _main.PreviewKeyDown += OnKey;
    }

    // BeginInvoke: chamar o VLC de dentro de um evento dele trava.
    private void Post(Action action) => Dispatcher.BeginInvoke(() => { if (!_closed) action(); });

    private void Start()
    {
        var item = Current;
        var profile = _main.Profile!;
        var live = item.Kind == MediaKind.Live;
        _title.Text = item.Name + (item.Episodes == null && item.Number > 0 ? $"  —  T{item.Season} E{item.Number}" : "");
        _message.Text = "Carregando…";
        _seek.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
        _audio.ItemsSource = _subs.ItemsSource = null;

        var next = item.Kind == MediaKind.Series && _index < _queue.Count - 1 ? _queue[_index + 1] : null;
        _resume = WatchHistory.Start(profile, item, next);
        _main.Store.Save();

        using var media = CreateMedia(_vlc!, item.Url);
        media.AddOption($":network-caching={_main.Store.Settings.BufferMs}");
        media.AddOption(":http-reconnect");
        _player.Play(media);
        _timer.Start();
    }

    /// <summary>Arquivos são abertos pelo caminho, para nomes com # ou % funcionarem.</summary>
    public static Media CreateMedia(LibVLC vlc, string url) =>
        System.IO.File.Exists(url) ? new Media(vlc, System.IO.Path.GetFullPath(url), FromType.FromPath) : new Media(vlc, new Uri(url));

    private void OnPlaying()
    {
        _pause.Content = "⏸";
        _message.Text = "";
        _player.Volume = (int)_volume.Value;
        if (_resume > 0) { _player.Time = _resume; _resume = 0; }
    }

    private void OnEnd()
    {
        if (Current.Kind == MediaKind.Live) { _message.Text = "A transmissão foi interrompida."; return; }
        WatchHistory.Finish(_main.Profile!, Current);
        if (Current.Kind == MediaKind.Series && _index < _queue.Count - 1) Step(1);
        else Close();
    }

    private void Step(int delta)
    {
        if (_queue.Count < 2) return;
        SaveProgress();
        _index = (_index + delta + _queue.Count) % _queue.Count;
        Start();
    }

    private void TogglePause()
    {
        if (_player.IsPlaying) _player.Pause();
        else _player.Play();
    }

    private void Skip(int seconds)
    {
        if (_player.IsSeekable && Current.Kind != MediaKind.Live)
            _player.Time = Math.Clamp(_player.Time + seconds * 1000L, 0, Math.Max(0, _player.Length - 1000));
    }

    private void Tick()
    {
        _syncing = true;
        if (Current.Kind == MediaKind.Live) _time.Text = "● AO VIVO";
        else
        {
            _seek.Value = Math.Clamp(_player.Position, 0, 1);
            _time.Text = $"{Format(_player.Time)} / {Format(_player.Length)}";
        }
        // As faixas aparecem alguns segundos depois do início.
        Tracks(_audio, _player.AudioTrackDescription, _player.AudioTrack);
        Tracks(_subs, _player.SpuDescription, _player.Spu);
        _syncing = false;
        if (++_ticks % 20 == 0) { SaveProgress(); _main.Store.Save(); }
    }

    private static void Tracks(ComboBox box, LibVLCSharp.Shared.Structures.TrackDescription[] tracks, int selected)
    {
        box.Visibility = tracks.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (box.Items.Count == tracks.Length || box.IsDropDownOpen) return;
        box.DisplayMemberPath = "Value";
        box.SelectedValuePath = "Key";
        box.ItemsSource = tracks.Select(t => new KeyValuePair<int, string>(t.Id, t.Name)).ToList();
        box.SelectedValue = selected;
    }

    private static string Format(long ms) => TimeSpan.FromMilliseconds(Math.Max(0, ms)).ToString(@"h\:mm\:ss");

    private void SaveProgress()
    {
        if (_main.Profile != null) WatchHistory.Record(_main.Profile, Current, _player.Time, _player.Length);
    }

    private void ToggleFullscreen()
    {
        _fullscreen = !_fullscreen;
        _top.Visibility = _bar.Visibility = _fullscreen ? Visibility.Collapsed : Visibility.Visible;
        if (_fullscreen)
        {
            _previousState = _main.WindowState;
            _main.WindowState = WindowState.Normal;
            _main.WindowStyle = WindowStyle.None;
            _main.ResizeMode = ResizeMode.NoResize;
            _main.WindowState = WindowState.Maximized;
        }
        else
        {
            _main.WindowStyle = WindowStyle.SingleBorderWindow;
            _main.ResizeMode = ResizeMode.CanResize;
            _main.WindowState = _previousState;
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_closed) return;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape: if (_fullscreen) ToggleFullscreen(); else Close(); break;
            case Key.F: ToggleFullscreen(); break;
            case Key.Space: case Key.MediaPlayPause: TogglePause(); break;
            case Key.Left: Skip(-10); break;
            case Key.Right: Skip(10); break;
            case Key.Up: _volume.Value += 5; break;
            case Key.Down: _volume.Value -= 5; break;
            case Key.M: _player.Mute = !_player.Mute; break;
            case Key.PageUp: case Key.MediaPreviousTrack: Step(-1); break;
            case Key.PageDown: case Key.MediaNextTrack: Step(1); break;
            default: e.Handled = false; break;
        }
    }

    private void Close()
    {
        if (_closed) return;
        if (_fullscreen) ToggleFullscreen();
        Shutdown();
        _main.ClosePlayer();
    }

    public void Shutdown()
    {
        if (_closed) return;
        _timer.Stop();
        SaveProgress();
        _closed = true;
        _main.PreviewKeyDown -= OnKey;
        _main.Store.Save();
        var player = _player;
        _video.MediaPlayer = null;
        // Stop pode bloquear com streams de rede.
        Task.Run(() => { player.Stop(); player.Dispose(); });
    }
}
