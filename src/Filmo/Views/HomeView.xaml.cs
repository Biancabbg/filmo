using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Filmo.Views;

public partial class HomeView : UserControl
{
    private const string All = "\u0001todas";
    private const string KidsKey = "\u0001infantil";
    /// <summary>Minha Lista: grupos pessoais do perfil no lugar das categorias.</summary>
    private List<(string Key, string Label, List<MediaItem> Items)> _groups = new();
    private readonly MainWindow _main;
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private List<MediaItem> _allowed = new();
    private List<MediaItem> _filtered = new();
    /// <summary>null = Início; "fav" = Minha Lista; "kids" = Infantil; "search" = busca; senão o tipo.</summary>
    private string? _section;
    private bool _updating;
    private int _columns;

    public HomeView(MainWindow main)
    {
        _main = main;
        InitializeComponent();
        var p = main.Profile!;
        ProfileButton.Content = $"{p.Name}  •  {Classifier.Label(main.Limit)}";
        ProfileButton.Background = Ui.Brush(p.Color);

        _updating = true;
        KindFilter.ItemsSource = new[] { "Todos os tipos", "Canais de TV", "Filmes", "Séries" };
        SortFilter.ItemsSource = new[] { "Ordem da lista", "Nome A–Z", "Nome Z–A", "Mais recentes" };
        RatingFilter.ItemsSource = new[] { "Qualquer idade" }
            .Concat(Classifier.Ratings.Where(r => r <= main.Limit).Select(r => r == 0 ? "Somente Livre" : $"Até {r} anos")).ToList();
        ResetFilters();

        _debounce.Tick += (_, _) => { _debounce.Stop(); ApplySearch(); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { Search.Focus(); e.Handled = true; }
        };
        BuildNav();
        Loaded += async (_, _) => { if (_main.Library.Items.Count == 0) await Load(false); else Reload(); };
    }

    private async Task Load(bool refresh)
    {
        Status.Text = "Carregando listas… (listas grandes podem demorar na primeira vez)";
        IsEnabled = false;
        try { await _main.Library.LoadAsync(refresh); }
        finally { IsEnabled = true; }
        Reload();
    }

    /// <summary>Reaplica o limite de idade e redesenha a seção atual.</summary>
    public void Reload()
    {
        _allowed = _main.Library.Items.Where(i => Classifier.Allowed(i, _main.Limit)).ToList();
        Status.Text = _main.Library.Errors.Count > 0 ? "⚠ " + string.Join("   ", _main.Library.Errors)
            : $"Canais: {_allowed.Count(i => i.Kind == MediaKind.Live)}  •  Filmes: {_allowed.Count(i => i.Kind == MediaKind.Movie)}  •  Séries: {_allowed.Count(i => i.Kind == MediaKind.Series)}";
        Show(_section, keepCategory: true);
    }

    private void BuildNav()
    {
        Nav.Children.Clear();
        foreach (var (label, section) in new (string, string?)[]
                 { ("Início", null), ("TV ao Vivo", "Live"), ("Filmes", "Movie"), ("Séries", "Series"), ("Infantil", "kids"), ("Minha Lista", "fav") })
        {
            var b = Ui.Button(label, () => { Search.Text = ""; _debounce.Stop(); Show(section); }, "Flat");
            b.FontWeight = section == _section ? FontWeights.Bold : FontWeights.Normal;
            b.Foreground = Ui.Res(section == _section ? "Text" : "Muted");
            Nav.Children.Add(b);
        }
    }

    public void Show(string? section, bool keepCategory = false, string? category = null)
    {
        if (keepCategory && section == _section) category ??= Categories.SelectedValue as string;
        else if (section != _section) ResetFilters();
        _section = section;
        BuildNav();
        var home = section == null;
        RowsScroll.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
        Browse.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        if (home) { BuildRows(); return; }

        _updating = true;
        KindFilter.Visibility = section is "fav" or "search" or "kids" ? Visibility.Visible : Visibility.Collapsed;
        FavoritesOnly.Visibility = section == "fav" ? Visibility.Collapsed : Visibility.Visible;
        RatingFilter.Visibility = section == "kids" ? Visibility.Collapsed : Visibility.Visible;
        SidebarTitle.Text = section == "fav" ? "Minhas listas" : "Categorias";
        _groups = section == "fav" ? PersonalGroups() : new();

        var scope = Scope().ToList();
        var categories = new List<KeyValuePair<string, string>> { new(All, $"Todas  ({scope.Count})") };
        if (section == "fav")
            categories.AddRange(_groups.Select(g => new KeyValuePair<string, string>(g.Key, $"{g.Label}  ({g.Items.Count})")));
        else
        {
            var kids = scope.Count(i => i.IsKids);
            if (section != "kids" && kids > 0) categories.Add(new(KidsKey, $"Infantil  ({kids})"));
            categories.AddRange(scope.GroupBy(i => i.Category).Select(g => new KeyValuePair<string, string>(g.Key, $"{g.Key}  ({g.Count()})")));
        }
        Categories.DisplayMemberPath = "Value";
        Categories.SelectedValuePath = "Key";
        Categories.ItemsSource = categories;
        Categories.SelectedValue = category != null && categories.Any(c => c.Key == category) ? category : All;

        var years = new[] { "Qualquer ano" }.Concat(scope.Where(i => i.Year != null).Select(i => i.Year!.Value.ToString()).Distinct().OrderDescending()).ToList();
        var year = YearFilter.SelectedItem as string;
        YearFilter.ItemsSource = years;
        YearFilter.SelectedItem = year != null && years.Contains(year) ? year : years[0];
        YearFilter.Visibility = years.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _updating = false;
        ApplyFilters();
    }

    private IEnumerable<MediaItem> Scope()
    {
        if (_section == "fav") return _groups.SelectMany(g => g.Items).Distinct();
        if (_section == "kids") return _allowed.Where(i => i.IsKids);
        if (_section != "search") return _allowed.Where(i => i.Kind.ToString() == _section);
        var text = Classifier.Fold(Search.Text.Trim());
        return _allowed.Where(i => Classifier.Fold(i.Name).Contains(text));
    }

    /// <summary>Converte chaves guardadas no perfil nos itens que a sessão pode ver.</summary>
    private List<MediaItem> Resolve(IEnumerable<string> keys)
    {
        var byKey = new Dictionary<string, MediaItem>();
        foreach (var i in _allowed) byKey.TryAdd(i.Key, i);
        return keys.Distinct().Where(byKey.ContainsKey).Select(k => byKey[k]).ToList();
    }

    private List<(string Key, string Label, List<MediaItem> Items)> PersonalGroups()
    {
        var p = _main.Profile!;
        var favorites = _allowed.Where(i => p.Favorites.Contains(i.Key)).ToList();
        return new()
        {
            ("continue", "Continuar assistindo", Resolve(WatchHistory.Continue(p).Select(e => e.TitleKey))),
            ("next", "Próximos a assistir", Resolve(WatchHistory.UpNext(p))),
            ("fav-movie", "Filmes favoritos", favorites.Where(i => i.Kind == MediaKind.Movie).ToList()),
            ("fav-series", "Séries favoritas", favorites.Where(i => i.Kind == MediaKind.Series).ToList()),
            ("fav-live", "Canais favoritos", favorites.Where(i => i.Kind == MediaKind.Live).ToList()),
            ("channels", "Canais recentes", Resolve(WatchHistory.Channels(p))),
            ("watched", "Já assistidos", Resolve(WatchHistory.Watched(p))),
        };
    }

    private void ApplyFilters()
    {
        var q = Scope();
        if (Categories.SelectedValue is string c && c != All)
            q = _section == "fav" ? _groups.First(g => g.Key == c).Items
                : c == KidsKey ? q.Where(i => i.IsKids)
                : q.Where(i => i.Category == c);
        if (KindFilter.Visibility == Visibility.Visible && KindFilter.SelectedIndex > 0)
        {
            var kind = (MediaKind)(KindFilter.SelectedIndex - 1);
            q = q.Where(i => i.Kind == kind);
        }
        if (YearFilter.SelectedIndex > 0 && int.TryParse(YearFilter.SelectedItem as string, out var year)) q = q.Where(i => i.Year == year);
        if (RatingFilter.SelectedIndex > 0)
        {
            var max = Classifier.Ratings[RatingFilter.SelectedIndex - 1];
            q = q.Where(i => i.Rating <= max);
        }
        if (FavoritesOnly.IsChecked == true && _section != "fav") q = q.Where(i => _main.Profile!.Favorites.Contains(i.Key));
        q = SortFilter.SelectedIndex switch
        {
            1 => q.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase),
            2 => q.OrderByDescending(i => i.Name, StringComparer.CurrentCultureIgnoreCase),
            3 => q.OrderByDescending(i => i.Year ?? 0),
            _ => q,
        };
        _filtered = q.ToList();
        CountText.Text = _filtered.Count == 0 ? "Nada encontrado" : $"{_filtered.Count} títulos";
        BuildGrid();
    }

    private void Grid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged && ColumnCount() != _columns) BuildGrid();
    }

    // Canais e capas têm larguras diferentes; usa a do maior presente.
    private int ColumnCount()
    {
        var width = _filtered.Any(i => i.Kind == MediaKind.Live) ? Cards.Size(MediaKind.Live).W : Cards.Size(MediaKind.Movie).W;
        return Math.Max(1, (int)((CardGrid.ActualWidth - 30) / (width + 14)));
    }

    private void BuildGrid()
    {
        _columns = ColumnCount();
        CardGrid.ItemTemplate ??= new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(CardRow)) };
        CardGrid.ItemsSource = _filtered.Chunk(_columns).ToList();
    }

    internal Button GridCard(MediaItem item)
    {
        var group = _section == "fav" ? Categories.SelectedValue as string : null;
        return Card(item, _filtered, resume: group is "continue" or "next");
    }

    /// <param name="resume">Toca direto de onde parou, em vez de abrir a ficha.</param>
    private Button Card(MediaItem item, IReadOnlyList<MediaItem> queue, bool resume = false)
    {
        var p = _main.Profile!;
        var last = item.Kind == MediaKind.Live ? null : WatchHistory.Latest(p, item.Key);
        var favorite = p.Favorites.Contains(item.Key);
        var actions = new List<(string, Action)> { (favorite ? "Remover de Minha Lista" : "Adicionar à Minha Lista", () => ToggleFavorite(item)) };
        if (item.Kind != MediaKind.Live)
        {
            actions.Add((WatchHistory.InQueue(p, item.Key) ? "Remover de Próximos" : "Adicionar a Próximos",
                () => Change(() => WatchHistory.ToggleQueue(p, item.Key))));
            actions.Add(("Ver detalhes", () => Details.Show(_main, item, () => ToggleFavorite(item))));
        }
        if (WatchHistory.Latest(p, item.Key) != null)
            actions.Add(("Remover do histórico", () => Change(() => WatchHistory.Forget(p, item.Key))));

        string? caption = null;
        if (item.Kind == MediaKind.Series && last != null && !(last.Done && last.NextKey == null))
            caption = last.Done ? $"Próximo: T{last.NextSeason} E{last.NextNumber}" : $"T{last.Season} E{last.Number}";
        return Cards.Create(item, favorite,
            () => { if (resume && item.Kind != MediaKind.Live) Details.Resume(_main, item, () => ToggleFavorite(item)); else Open(item, queue); },
            actions, WatchHistory.Fraction(last), caption);
    }

    private void ToggleFavorite(MediaItem item)
    {
        var p = _main.Profile!;
        Change(() => { if (!p.Favorites.Remove(item.Key)) p.Favorites.Add(item.Key); });
    }

    private void Change(Action change)
    {
        change();
        _main.Store.Save();
        var offset = RowsScroll.VerticalOffset;
        Show(_section, keepCategory: true);
        RowsScroll.ScrollToVerticalOffset(offset);
    }

    private void Open(MediaItem item, IReadOnlyList<MediaItem> queue)
    {
        if (item.Kind == MediaKind.Live) _main.Play(item, queue.Where(i => i.Kind == MediaKind.Live).ToList());
        else Details.Show(_main, item, () => ToggleFavorite(item));
    }

    // ---------- Início ----------

    private void BuildRows()
    {
        Rows.Children.Clear();
        var p = _main.Profile!;
        if (_allowed.Count == 0)
        {
            Rows.Children.Add(Empty());
            return;
        }

        var featured = _allowed.Where(i => i.Kind != MediaKind.Live && i.Logo.Length > 0).Take(30).ToList();
        if (featured.Count == 0) featured = _allowed.Take(30).ToList();
        Rows.Children.Add(Hero(featured[DateTime.Now.DayOfYear % featured.Count]));

        AddRow("Continuar assistindo", Resolve(WatchHistory.Continue(p).Select(e => e.TitleKey)).Take(20).ToList(), "fav", resume: true, category: "continue");
        AddRow("Próximos a assistir", Resolve(WatchHistory.UpNext(p)).Take(20).ToList(), "fav", resume: true, category: "next");
        AddRow("Minha Lista", _allowed.Where(i => p.Favorites.Contains(i.Key)).Take(30).ToList(), "fav");
        AddRow("Canais recentes", Resolve(WatchHistory.Channels(p)).Take(20).ToList(), "fav", category: "channels");
        // No perfil infantil tudo já é infantil.
        if (_main.Limit > 0) AddRow("Infantil", _allowed.Where(i => i.IsKids).Take(30).ToList(), "kids");
        foreach (var (kind, label) in new[] { (MediaKind.Movie, "Filmes"), (MediaKind.Series, "Séries"), (MediaKind.Live, "Ao vivo") })
            foreach (var g in _allowed.Where(i => i.Kind == kind).GroupBy(i => i.Category).Take(6))
                AddRow($"{label}  ›  {g.Key}", g.Take(30).ToList(), kind.ToString(), category: g.Key);
    }

    private UIElement Empty()
    {
        var panel = new StackPanel { Margin = new Thickness(32, 80, 32, 0), HorizontalAlignment = HorizontalAlignment.Center };
        var none = _main.Store.Settings.Playlists.Count == 0;
        panel.Children.Add(Ui.Text(none ? "Nenhuma lista configurada" : "Nada disponível para este perfil", 26, true));
        panel.Children.Add(Ui.Text(none ? "Adicione sua lista IPTV (M3U ou Xtream) para começar." : "Confira as listas nas configurações ou troque de perfil.",
            color: "Muted", margin: new Thickness(0, 8, 0, 16)));
        if (_main.Limit >= 18)
        {
            var b = Ui.Button("Configurar listas", () => _main.ShowSettings(Back), "Primary");
            b.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Children.Add(b);
        }
        return panel;
    }

    private UIElement Hero(MediaItem item)
    {
        var poster = new Image { Height = 260, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 40, 0) };
        ImageLoader.SetUrl(poster, item.Logo);
        var title = Ui.Text(item.Name, 40, true);
        title.MaxHeight = 120;
        var info = string.Join("  •  ", new[]
        {
            item.Kind == MediaKind.Series ? "Série" : item.Kind == MediaKind.Movie ? "Filme" : "Ao vivo",
            item.Category, item.Year?.ToString(), "Classificação " + Classifier.Label(item.Rating),
        }.Where(s => !string.IsNullOrEmpty(s)));
        var buttons = Ui.Row(Ui.Button("▶  Assistir", () => Open(item, _allowed), "Primary"));
        if (item.Kind != MediaKind.Live)
        {
            var fav = Ui.Button("★  Minha Lista", () => ToggleFavorite(item));
            fav.Margin = new Thickness(10, 0, 0, 0);
            buttons.Children.Add(fav);
        }
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 560,
            Margin = new Thickness(40, 0, 0, 30),
            Children = { title, Ui.Text(info, color: "Muted", margin: new Thickness(0, 8, 0, 16)), buttons },
        };
        return new Border
        {
            Height = 320, Margin = new Thickness(0, 0, 0, 8),
            Background = new LinearGradientBrush(Color.FromRgb(0x3A, 0x0D, 0x11), Color.FromRgb(0x14, 0x14, 0x14), 90),
            Child = new Grid { Children = { poster, text } },
        };
    }

    private void AddRow(string title, List<MediaItem> items, string? section, bool resume = false, string? category = null)
    {
        if (items.Count == 0) return;
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(32, 0, 32, 0) };
        foreach (var item in items) strip.Children.Add(Card(item, items, resume));
        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = strip,
        };
        // Roda do mouse rola a página; Shift + roda rola a linha.
        scroll.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            if (Keyboard.Modifiers == ModifierKeys.Shift) scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta * 2);
            else RowsScroll.ScrollToVerticalOffset(RowsScroll.VerticalOffset - e.Delta);
        };

        var header = new DockPanel { Margin = new Thickness(32, 10, 32, 0) };
        var arrows = Ui.Row(
            Ui.Button("‹", () => scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - scroll.ViewportWidth * 0.8), "Flat"),
            Ui.Button("›", () => scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset + scroll.ViewportWidth * 0.8), "Flat"));
        DockPanel.SetDock(arrows, Dock.Right);
        header.Children.Add(arrows);
        var name = Ui.Text(title, 18, true);
        name.VerticalAlignment = VerticalAlignment.Center;
        if (section != null)
        {
            var more = Ui.Button("Ver tudo", () => Show(section, category: category), "Flat");
            more.Foreground = Ui.Res("Muted");
            header.Children.Add(Ui.Row(name, more));
        }
        else header.Children.Add(name);

        Rows.Children.Add(header);
        Rows.Children.Add(scroll);
    }

    // ---------- Eventos ----------

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (!_updating && IsInitialized && Categories.ItemsSource != null && Browse.Visibility == Visibility.Visible) ApplyFilters();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        ResetFilters();
        _updating = true;
        Categories.SelectedValue = All;
        _updating = false;
        ApplyFilters();
    }

    private void ResetFilters()
    {
        var was = _updating;
        _updating = true;
        KindFilter.SelectedIndex = SortFilter.SelectedIndex = RatingFilter.SelectedIndex = 0;
        if (YearFilter.Items.Count > 0) YearFilter.SelectedIndex = 0;
        FavoritesOnly.IsChecked = false;
        _updating = was && Categories.ItemsSource != null;
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _debounce.Stop();
        _debounce.Start();
    }

    private void ApplySearch()
    {
        if (Search.Text.Trim().Length >= 2) Show("search");
        else if (_section == "search") Show(null);
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await Load(true);
    private void Profile_Click(object sender, RoutedEventArgs e) => _main.ShowProfiles();

    private void Back() => _main.EnterProfile(_main.Profile!, _main.Limit);

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (_main.Limit >= 18) _main.ShowSettings(Back);
        else MessageBox.Show("As configurações só estão disponíveis em um perfil adulto verificado.", "Filmo");
    }
}
