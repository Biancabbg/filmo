using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Filmo.Views;

/// <summary>Ficha do filme ou série, com temporadas e episódios.</summary>
public static class Details
{
    /// <summary>Continua de onde o perfil parou (ou toca o próximo episódio).</summary>
    public static async void Resume(MainWindow main, MediaItem item, Action toggleFavorite)
    {
        if (item.Kind != MediaKind.Series) { main.Play(item); return; }
        var profile = main.Profile!;
        try
        {
            var all = await main.Library.EpisodesAsync(item);
            // O perfil pode ter mudado enquanto os episódios carregavam.
            if (main.Profile != profile) return;
            var last = WatchHistory.Latest(profile, item.Key);
            var target = last == null ? all.FirstOrDefault()
                : all.FirstOrDefault(e => e.Key == (last.Done ? last.NextKey : last.Key)) ?? all.FirstOrDefault();
            if (target != null) main.Play(target, all);
            else Show(main, item, toggleFavorite);
        }
        catch (Exception) { Show(main, item, toggleFavorite); }
    }

    public static void Show(MainWindow main, MediaItem item, Action toggleFavorite)
    {
        var profile = main.Profile!;
        var last = WatchHistory.Latest(profile, item.Key);
        var panel = new DockPanel { MaxHeight = 560 };
        if (item.Logo.Length > 0)
        {
            var poster = new Image { Width = 180, Height = 270, Margin = new Thickness(0, 0, 22, 0), VerticalAlignment = VerticalAlignment.Top };
            ImageLoader.SetUrl(poster, item.Logo);
            DockPanel.SetDock(poster, Dock.Left);
            panel.Children.Add(poster);
        }

        var head = new StackPanel();
        head.Children.Add(Ui.Text(item.Name, 26, true));
        head.Children.Add(Ui.Text(string.Join("  •  ", new[]
            { item.Year?.ToString(), "Classificação " + Classifier.Label(item.Rating), item.Category }.Where(s => !string.IsNullOrEmpty(s))),
            color: "Muted", margin: new Thickness(0, 6, 0, 12)));
        if (!string.IsNullOrWhiteSpace(item.Plot))
        {
            var plot = Ui.Text(item.Plot, margin: new Thickness(0, 0, 0, 12));
            plot.MaxHeight = 80;
            head.Children.Add(plot);
        }

        void Refresh(Action change)
        {
            change();
            main.Store.Save();
            (main.CurrentHome)?.Reload();
            Show(main, item, toggleFavorite);
        }

        var buttons = new WrapPanel();
        var started = last != null && (last.ShowKey != null || (!last.Done && last.Position > 0));
        var play = !started ? "▶  Assistir"
            : item.Kind == MediaKind.Series
                ? $"▶  Continuar T{(last!.Done ? last.NextSeason : last.Season)} E{(last.Done ? last.NextNumber : last.Number)}"
                : "▶  Continuar";
        if (item.Kind == MediaKind.Series && last is { Done: true, NextKey: null }) play = "▶  Assistir";
        buttons.Children.Add(Ui.Button(play, () => Resume(main, item, toggleFavorite), "Primary"));
        if (item.Kind == MediaKind.Movie && started)
            buttons.Children.Add(Ui.Button("↺  Do início", () => { WatchHistory.Forget(profile, item.Key); main.Play(item); }));
        buttons.Children.Add(Ui.Button(profile.Favorites.Contains(item.Key) ? "✓  Na Minha Lista" : "★  Minha Lista",
            () => { toggleFavorite(); Show(main, item, toggleFavorite); }));
        buttons.Children.Add(Ui.Button(WatchHistory.InQueue(profile, item.Key) ? "✓  Em Próximos" : "+  Próximos a assistir",
            () => Refresh(() => WatchHistory.ToggleQueue(profile, item.Key))));
        buttons.Children.Add(Ui.Button("Fechar", main.CloseOverlay));
        foreach (FrameworkElement b in buttons.Children) b.Margin = new Thickness(0, 0, 10, 8);
        head.Children.Add(buttons);
        DockPanel.SetDock(head, Dock.Top);
        panel.Children.Add(head);

        if (item.Kind == MediaKind.Series) panel.Children.Add(Episodes(main, item));
        main.ShowOverlay(Ui.Modal(panel, 780));
    }

    private static UIElement Episodes(MainWindow main, MediaItem show)
    {
        var status = Ui.Text("Carregando episódios…", color: "Muted");
        var seasons = new ComboBox { Width = 200, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 6) };
        var list = new ListBox { Height = 230 };
        var root = new StackPanel { Children = { status, seasons, list } };

        async void Load()
        {
            try
            {
                var all = await main.Library.EpisodesAsync(show);
                status.Text = all.Count == 0 ? "Nenhum episódio disponível." : $"{all.Count} episódios — clique para assistir";
                seasons.SelectionChanged += (_, _) =>
                {
                    list.Items.Clear();
                    foreach (var ep in all.Where(e => $"Temporada {e.Season}" == (string?)seasons.SelectedItem))
                    {
                        var seen = main.Profile is { } p ? WatchHistory.Find(p, ep.Key) : null;
                        var mark = seen?.Done == true ? "✓ " : WatchHistory.Fraction(seen) is > 0 and var f ? $"▶ {f:P0}  " : "";
                        var row = new ListBoxItem { Content = $"{mark}{ep.Number}.  {ep.Name}" };
                        row.PreviewMouseLeftButtonUp += (_, _) => main.Play(ep, all);
                        row.KeyDown += (_, e) => { if (e.Key == Key.Enter) main.Play(ep, all); };
                        list.Items.Add(row);
                    }
                };
                seasons.ItemsSource = all.Select(e => $"Temporada {e.Season}").Distinct().ToList();
                var current = main.Profile is { } profile ? WatchHistory.Latest(profile, show.Key) : null;
                seasons.SelectedItem = current == null ? null : $"Temporada {current.Season}";
                if (seasons.SelectedIndex < 0 && all.Count > 0) seasons.SelectedIndex = 0;
            }
            catch (Exception) { status.Text = "Não foi possível carregar os episódios. Verifique a conexão."; }
        }
        Load();
        return root;
    }
}
