using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Filmo;
using Filmo.Views;

// uso: dotnet run --project tests/Filmo.Tests -- <lista.m3u> [pasta-para-imagens]
var sample = Path.GetFullPath(args.Length > 0 ? args[0] : "samples/exemplo.m3u");
var shots = Path.GetFullPath(args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "filmo-shots"));
var data = Path.Combine(Path.GetTempPath(), "filmo-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(shots);
Environment.SetEnvironmentVariable("FILMO_DATA", data);

var failures = 0;
void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "OK     " : "FALHA  ") + what);
    if (!ok) failures++;
}

// Medição opcional com lista grande: -- --carga 50000
if (args.Length > 1 && args[0] == "--carga")
{
    var n = int.Parse(args[1]);
    var text = new System.Text.StringBuilder("#EXTM3U\n");
    for (var i = 0; i < n; i++)
    {
        var (group, url) = (i % 3) switch
        {
            0 => ($"Canais | Grupo {i % 40}", $"http://exemplo.invalid/live/{i}.ts"),
            1 => ($"Filmes | Grupo {i % 40}", $"http://exemplo.invalid/movie/{i}.mp4"),
            _ => ($"Séries | Grupo {i % 40}", $"http://exemplo.invalid/series/{i}.mp4"),
        };
        var name = i % 3 == 2 ? $"Serie {i % 900} S01E{i % 50 + 1:00}" : $"Item {i} (2020)";
        text.Append($"#EXTINF:-1 group-title=\"{group}\",{name}\n{url}\n");
    }
    var watch = System.Diagnostics.Stopwatch.StartNew();
    var parsed = M3uParser.Parse(new StringReader(text.ToString()));
    Console.WriteLine($"leitura de {n} entradas: {watch.ElapsedMilliseconds} ms ({parsed.Count} itens)");
    var store = new Store(data);
    var list = new Playlist { Name = "carga" };
    watch.Restart(); store.SaveCache(list, parsed); Console.WriteLine($"gravar cache: {watch.ElapsedMilliseconds} ms");
    watch.Restart(); store.LoadCache(list); Console.WriteLine($"ler cache: {watch.ElapsedMilliseconds} ms");
    sample = Path.Combine(data, "carga.m3u");
    File.WriteAllText(sample, text.ToString());
    var bench = new Thread(() =>
    {
        var a = new Application();
        a.Resources = (ResourceDictionary)Application.LoadComponent(new Uri("/Filmo;component/Theme.xaml", UriKind.Relative));
        _ = a.Dispatcher.InvokeAsync(async () =>
        {
            var w = new MainWindow();
            w.Store.Settings.Playlists.Clear();
            w.Store.Settings.Playlists.Add(new Playlist { Name = "carga", Type = PlaylistType.M3uFile, Source = sample });
            w.Show();
            var t = System.Diagnostics.Stopwatch.StartNew();
            w.EnterProfile(w.Store.Settings.Profiles[0], 18);
            while (w.Library.Items.Count == 0 && t.Elapsed.TotalSeconds < 90) await Task.Delay(50);
            await a.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Console.WriteLine($"abrir Início: {t.ElapsedMilliseconds} ms");
            var home = (HomeView)((ContentControl)w.FindName("Page")).Content;
            foreach (var section in new[] { "Movie", "Live" })
            {
                t.Restart();
                home.Show(section);
                await a.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Console.WriteLine($"abrir {section}: {t.ElapsedMilliseconds} ms, cartões criados: {Find<Button>((ListBox)home.FindName("CardGrid")).Count()}");
            }
            a.Shutdown();
        });
        a.Run();
    });
    bench.SetApartmentState(ApartmentState.STA);
    bench.Start();
    bench.Join();
    return 0;
}

// ---------- Regras ----------
var items = M3uParser.Parse(new StreamReader(sample));
Check(items.Count(i => i.Kind == MediaKind.Live) == 3, "3 canais ao vivo");
Check(items.Count(i => i.Kind == MediaKind.Movie) == 4, "4 filmes");
var show = items.Single(i => i.Kind == MediaKind.Series);
Check(show.Name == "Série Exemplo" && show.Episodes!.Count == 3 && show.Episodes[2].Season == 2, "episódios agrupados por série e temporada");
Check(items.Single(i => i.Name.Contains("[16]")).Rating == 16, "marcação [16] reconhecida");
Check(items.Single(i => i.Category.StartsWith("Adultos")).Rating == 18, "categoria adulta = 18");
Check(items.Single(i => i.Name.StartsWith("Big Buck")) is { IsKids: true, Year: 2008 }, "infantil e ano reconhecidos");
var quoted = M3uParser.Parse(new StringReader("#EXTINF:-1 group-title=\"A, B\",Nome, com vírgula\nhttp://x/live/1.ts"));
Check(quoted[0].Name == "Nome, com vírgula" && quoted[0].Category == "A, B" && quoted[0].Kind == MediaKind.Live, "vírgulas no título e na categoria");
Check(items.Count(i => Classifier.Allowed(i, 0)) == 2, "perfil infantil vê só conteúdo infantil");
Check(!items.Where(i => Classifier.Allowed(i, 14)).Any(i => i.Rating > 14), "limite 14 esconde 16 e 18");
Check(Classifier.AgeOn(new DateTime(2008, 12, 14), new DateTime(2026, 12, 13)) == 17, "idade na véspera do aniversário");
Check(Classifier.EffectiveLimit(18, 15) == 14 && Classifier.EffectiveLimit(12, 40) == 12 && Classifier.EffectiveLimit(18, 8) == 0, "limite efetivo da sessão");

// ---------- Pastas locais ----------
// Os "vídeos" são áudio WAV com extensão de vídeo: o VLC identifica pelo conteúdo.
var videos = Path.Combine(data, "Videos");
void Fake(string relative, int seconds)
{
    var path = Path.Combine(videos, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    using var w = new BinaryWriter(File.Create(path));
    var bytes = seconds * 16000;
    w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
    w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(bytes); w.Write(new byte[bytes]);
}
Fake("Gravação #1 100%.mp4", 60);
Fake(@"Desenhos\Turma.ts", 2);
Fake(@"Minha Série\Temporada 1\01.mkv", 3);
Fake(@"Minha Série\Temporada 1\02.mkv", 30);
Fake(@"Adultos\Privado.avi", 2);
File.WriteAllText(Path.Combine(videos, "leia.txt"), "não é vídeo");

var local = LocalScanner.Scan(new[] { videos }, true);
Check(local.Count == 4 && local.Count(i => i.Kind == MediaKind.Movie) == 3, "pasta: 3 filmes e 1 série, .txt ignorado");
var folderShow = local.FirstOrDefault(i => i.Kind == MediaKind.Series);
Check(folderShow?.Name == "Minha Série" && folderShow.Episodes!.Select(e => e.Number).Order().SequenceEqual(new[] { 1, 2 }), "pasta: temporada vira série");
Check(local.Single(i => i.Name == "Turma") is { IsKids: true, Kind: MediaKind.Movie }, "pasta Desenhos = infantil, .ts é filme");
Check(local.Single(i => i.Name == "Privado").Rating == 18, "pasta Adultos = 18");

// ---------- Histórico por perfil ----------
var adult = new Profile();
var child = new Profile { MaxRating = 0 };
var ep1 = new MediaItem { Url = "a", Kind = MediaKind.Series, ShowKey = "S", Season = 1, Number = 1 };
var ep2 = new MediaItem { Url = "b", Kind = MediaKind.Series, ShowKey = "S", Season = 1, Number = 2 };
WatchHistory.Start(adult, ep1, ep2);
WatchHistory.Record(adult, ep1, 50_000, 100_000);
Check(WatchHistory.Continue(adult).Count == 1 && WatchHistory.Start(adult, ep1, ep2) == 50_000, "retoma de onde parou");
Check(child.History.Count == 0 && WatchHistory.Start(child, ep1, ep2) == 0, "histórico não passa de um perfil para outro");
WatchHistory.Record(adult, ep1, 99_000, 100_000);
Check(WatchHistory.UpNext(adult).SequenceEqual(new[] { "S" }) && WatchHistory.Continue(adult).Count == 0, "episódio terminado vai para Próximos");
var old = Path.Combine(data, "antigo");
Directory.CreateDirectory(old);
File.WriteAllText(Path.Combine(old, "settings.json"),
    """{"Profiles":[{"Id":"1","Name":"Antigo","MaxRating":18,"Favorites":["F"],"Progress":{"K":20000},"Recent":["K"]}],"Playlists":[{"Id":"2","Name":"L","Type":1,"Enabled":true}]}""");
var migrated = new Store(old).Settings;
Check(migrated.Profiles[0].Favorites.Contains("F") && migrated.Profiles[0].History.Single().Position == 20000
    && migrated.Playlists[0] is { Rating: -1, Type: PlaylistType.M3uFile }, "configurações da versão anterior continuam abrindo");

// ---------- App real ----------
// O WPF exige uma thread STA.
var ui = new Thread(() =>
{
var app = new Application();
app.Resources = (ResourceDictionary)Application.LoadComponent(new Uri("/Filmo;component/Theme.xaml", UriKind.Relative));
app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

_ = app.Dispatcher.InvokeAsync(async () =>
{
    try
    {
        var window = new MainWindow();
        var settings = window.Store.Settings;
        settings.Playlists.Add(new Playlist { Name = "Exemplo", Type = PlaylistType.M3uFile, Source = sample });
        settings.Volume = 0;
        window.Store.Save();
        window.Show();

        await Wait(800);
        Snapshot(window, "1-perfis");

        // Menor de idade no perfil Adulto: digita a data e confirma.
        Click(Find<Button>(window).First());
        await Wait(400);
        var boxes = Find<TextBox>((Grid)((ContentControl)window.FindName("Overlay")).Content).ToList();
        Check(boxes.Count == 3, "perfil adulto pede data de nascimento");
        boxes[0].Text = "01"; boxes[1].Text = "01"; boxes[2].Text = (DateTime.Today.Year - 13).ToString();
        Snapshot(window, "2-idade");
        Click(Find<Button>(window).First(b => b.Content as string == "Entrar"));
        await Wait(1500);
        Check(window.Profile?.Name == "Adulto" && window.Limit == 12, $"quem tem 13 anos entra limitado a 12 (limite = {window.Limit})");

        window.EnterProfile(settings.Profiles[0], 18);
        await Wait(2000);
        Check(window.Library.Items.Count == 8 && window.Library.Errors.Count == 0, "lista carregada no app");
        Snapshot(window, "3-inicio");

        var home = (HomeView)((ContentControl)window.FindName("Page")).Content;
        home.Show("Movie");
        await Wait(800);
        Check(Find<CardRow>(home).Sum(r => r.Children.Count) == 4, "catálogo de filmes mostra 4 capas");
        Snapshot(window, "4-filmes");

        // A lista suspensa é uma janela à parte: fotografa o conteúdo dela.
        var sortBox = (ComboBox)home.FindName("SortFilter");
        sortBox.IsDropDownOpen = true;
        await Wait(500);
        var popup = (FrameworkElement)((Popup)sortBox.Template.FindName("PART_Popup", sortBox)).Child;
        var shot = new RenderTargetBitmap((int)popup.ActualWidth, (int)popup.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        shot.Render(popup);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(shot));
        using (var file = File.Create(Path.Combine(shots, "4b-lista-aberta.png"))) encoder.Save(file);
        sortBox.IsDropDownOpen = false;

        ((ComboBox)home.FindName("RatingFilter")).SelectedIndex = 1;
        await Wait(500);
        Check(Find<CardRow>(home).Sum(r => r.Children.Count) == 2, "filtro Somente Livre");

        home.Show("Live");
        await Wait(800);
        Check(Find<CardRow>(home).Sum(r => r.Children.Count) == 3, "3 canais na grade");
        Snapshot(window, "5-canais");

        home.Show("kids");
        await Wait(800);
        Check(Find<CardRow>(home).Sum(r => r.Children.Count) == 2, "seção Infantil mostra o canal e o filme infantis");
        Snapshot(window, "5b-secao-infantil");

        // Histórico, próximos e favoritos deste perfil.
        var adultProfile = window.Profile!;
        var movie = window.Library.Items.First(i => i.Name.StartsWith("Big Buck"));
        var series = window.Library.Items.Single(i => i.Kind == MediaKind.Series);
        WatchHistory.Start(adultProfile, movie, null);
        WatchHistory.Record(adultProfile, movie, 240_000, 600_000);
        WatchHistory.Start(adultProfile, window.Library.Items.First(i => i.Kind == MediaKind.Live), null);
        WatchHistory.ToggleQueue(adultProfile, series.Key);
        adultProfile.Favorites.Add(movie.Key);
        window.Store.Save();
        home.Show(null);
        await Wait(800);
        Snapshot(window, "5c-inicio-com-historico");
        home.Show("fav");
        await Wait(800);
        var side = (ListBox)home.FindName("Categories");
        Check(side.Items.Cast<KeyValuePair<string, string>>().Any(c => c.Value == "Continuar assistindo  (1)")
            && side.Items.Cast<KeyValuePair<string, string>>().Any(c => c.Value == "Próximos a assistir  (1)")
            && side.Items.Cast<KeyValuePair<string, string>>().Any(c => c.Value == "Canais recentes  (1)"), "Minha Lista separa os grupos");
        Snapshot(window, "5d-minha-lista");

        window.ShowSettings(() => { });
        await Wait(500);
        Snapshot(window, "6-configuracoes");
        Click(Find<Button>(window).First(b => (b.Content as string)?.Contains("Adicionar lista") == true));
        await Wait(500);
        Snapshot(window, "7-nova-lista");
        window.CloseOverlay();

        window.EnterProfile(settings.Profiles[1], 0);
        await Wait(1500);
        Snapshot(window, "8-infantil");

        window.EnterProfile(settings.Profiles[0], 18);
        await Wait(1500);
        Details.Show(window, window.Library.Items.Single(i => i.Kind == MediaKind.Series), () => { });
        await Wait(800);
        Snapshot(window, "9-serie");
        window.CloseOverlay();

        // Reprodução de verdade (precisa de internet).
        window.Play(window.Library.Items.First(i => i.Name.StartsWith("Sintel")));
        var view = (PlayerView)((ContentControl)window.FindName("Player")).Content;
        var player = (LibVLCSharp.Shared.MediaPlayer)typeof(PlayerView).GetField("_player", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(view)!;
        for (var i = 0; i < 60 && player.Time < 2000; i++) await Wait(500);
        Check(player.Time >= 2000, $"filme MP4 tocando ({player.Time} ms, estado {player.State})");
        window.ClosePlayer();
        view.Shutdown();

        window.Play(window.Library.Items.First(i => i.Name == "Canal Teste HLS"));
        view = (PlayerView)((ContentControl)window.FindName("Player")).Content;
        player = (LibVLCSharp.Shared.MediaPlayer)typeof(PlayerView).GetField("_player", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(view)!;
        for (var i = 0; i < 60 && !(player.IsPlaying && player.Time > 1000); i++) await Wait(500);
        Check(player.IsPlaying && player.Time > 1000, $"canal HLS tocando (estado {player.State})");
        view.Shutdown();
        window.ClosePlayer();
        await Wait(1500);

        // Pasta local de verdade, do cadastro até retomar.
        settings.Playlists.Add(new Playlist { Name = "Pasta", Type = PlaylistType.Folder, Source = videos });
        window.Store.Save();
        window.Library.Items.Clear();
        window.EnterProfile(settings.Profiles[0], 18);
        await Wait(2500);
        Check(window.Library.Items.Count == 12, $"lista M3U e pasta juntas ({window.Library.Items.Count})");

        async Task<LibVLCSharp.Shared.MediaPlayer> Playing(int minimum)
        {
            var v = (PlayerView)((ContentControl)window.FindName("Player")).Content;
            var pl = (LibVLCSharp.Shared.MediaPlayer)typeof(PlayerView).GetField("_player", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(v)!;
            for (var i = 0; i < 40 && pl.Time < minimum; i++) await Wait(500);
            return pl;
        }
        void CloseVideo() => typeof(PlayerView).GetMethod("Close", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(((ContentControl)window.FindName("Player")).Content, null);

        var odd = window.Library.Items.First(i => i.Name.StartsWith("Gravação"));
        window.Play(odd);
        var audio = await Playing(1000);
        Check(audio.Time >= 1000, $"arquivo com # e % no nome toca ({audio.State})");
        audio.Time = 25_000;
        await Wait(1500);
        CloseVideo();
        await Wait(1000);
        window.Play(odd);
        audio = await Playing(20_000);
        Check(audio.Time >= 24_000, $"reabre onde parou ({audio.Time} ms)");
        CloseVideo();
        await Wait(1000);

        var local2 = window.Library.Items.First(i => i.Name == "Minha Série");
        var episodes = await window.Library.EpisodesAsync(local2);
        window.Play(episodes[0], episodes);
        for (var i = 0; i < 30 && WatchHistory.Latest(adultProfile = window.Profile!, local2.Key)?.Number != 2; i++) await Wait(500);
        var latest = WatchHistory.Latest(adultProfile, local2.Key);
        Check(latest is { Number: 2 } && WatchHistory.Find(adultProfile, episodes[0].Key)!.Done, "ao terminar, passa para o próximo episódio");
        CloseVideo();
        await Wait(1000);
        Check(settings.Profiles[1].History.Count == 0, "perfil Infantil continua sem histórico");

        var saved = File.ReadAllText(Path.Combine(data, "settings.json"));
        Check(!saved.Contains("blender.org") && !saved.Contains("exemplo.m3u") && !saved.Contains("Minha Série"), "configurações não gravam endereços em texto puro");
        window.Close();
    }
    catch (Exception e) { Check(false, e.ToString()); }
    finally { app.Shutdown(); }
});
app.Run();
});
ui.SetApartmentState(ApartmentState.STA);
ui.Start();
ui.Join();

try { Directory.Delete(data, true); } catch (IOException) { }
Console.WriteLine(failures == 0 ? "TUDO OK" : $"{failures} falha(s)");
Console.WriteLine("Imagens em " + shots);
return failures;

static Task Wait(int ms) => Task.Delay(ms);
static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
{
    for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
    {
        var child = VisualTreeHelper.GetChild(root, i);
        if (child is T match) yield return match;
        foreach (var deeper in Find<T>(child)) yield return deeper;
    }
}

void Snapshot(Window window, string name)
{
    var content = (FrameworkElement)window.Content;
    var size = new Rect(0, 0, content.ActualWidth, content.ActualHeight);
    var visual = new DrawingVisual();
    using (var dc = visual.RenderOpen())
    {
        dc.DrawRectangle(window.Background, null, size);
        dc.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
            ViewboxUnits = BrushMappingMode.Absolute, Viewbox = size }, null, size);
    }
    var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
    bitmap.Render(visual);
    var png = new PngBitmapEncoder();
    png.Frames.Add(BitmapFrame.Create(bitmap));
    using var file = File.Create(Path.Combine(shots, name + ".png"));
    png.Save(file);
}
