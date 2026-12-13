using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Filmo.Views;

/// <summary>Configurações: Listas IPTV, Perfis e Reprodução.</summary>
public class SettingsView : UserControl
{
    private static readonly string[] Palette = { "#E50914", "#2E9BD6", "#2EA85C", "#B657D6", "#E08A1E", "#D6577A" };
    private readonly MainWindow _main;
    private readonly ContentControl _body = new() { Focusable = false };
    private readonly ListBox _menu = new() { Width = 210, FontSize = 15 };
    private Settings S => _main.Store.Settings;

    public SettingsView(MainWindow main, Action back)
    {
        _main = main;
        foreach (var s in new[] { "📺  Listas IPTV", "👤  Perfis", "⚙  Reprodução" }) _menu.Items.Add(s);
        _menu.SelectionChanged += (_, _) => Render();
        _menu.SelectedIndex = 0;

        var title = Ui.Text("Configurações", 26, true);
        var top = Ui.Row(Ui.Button("←  Voltar", back), title);
        top.Margin = new Thickness(0, 0, 0, 20);
        var root = new DockPanel { Margin = new Thickness(32, 20, 32, 20) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_menu, Dock.Left);
        root.Children.Add(top);
        root.Children.Add(_menu);
        root.Children.Add(new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(24, 0, 0, 0) });
        Content = root;
    }

    private void Render() => _body.Content = _menu.SelectedIndex switch { 1 => Profiles(), 2 => Playback(), _ => Playlists() };

    private void Changed()
    {
        _main.Store.Save();
        _main.Library.Items.Clear(); // recarrega ao voltar ao catálogo
        Render();
    }

    private static bool Confirm(string text) =>
        MessageBox.Show(text, "Filmo", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    private static Border Item(string title, string subtitle, string color, params UIElement[] actions)
    {
        var buttons = Ui.Row(actions);
        DockPanel.SetDock(buttons, Dock.Right);
        var text = new StackPanel { Children = { Ui.Text(title, 16, true), Ui.Text(subtitle, 12, color: "Muted") } };
        return new Border
        {
            Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(6), Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 0, 0, 10), BorderBrush = Ui.Brush(color), BorderThickness = new Thickness(4, 0, 0, 0),
            Child = new DockPanel { Children = { buttons, text } },
        };
    }

    private static TextBlock Label(string text) => Ui.Text(text, margin: new Thickness(0, 12, 0, 5));

    // ---------- Listas ----------

    private UIElement Playlists()
    {
        var panel = new StackPanel { MaxWidth = 860 };
        panel.Children.Add(Ui.Text("Adicione listas M3U, uma conta Xtream Codes ou pastas e arquivos de vídeo do computador. O conteúdo vale para todos os perfis, respeitando a idade. Use apenas conteúdo que você tem direito de acessar.",
            color: "Muted", margin: new Thickness(0, 0, 0, 14)));
        foreach (var p in S.Playlists.ToList())
        {
            var type = p.Type switch
            {
                PlaylistType.Xtream => "Xtream Codes", PlaylistType.M3uFile => "Arquivo M3U",
                PlaylistType.Folder => "Pasta de vídeos", PlaylistType.Files => "Arquivos de vídeo", _ => "URL M3U",
            };
            var updated = p.UpdatedAt is { } d ? $"atualizada em {d:dd/MM/yyyy HH:mm}" : "ainda não carregada";
            var enabled = new CheckBox { Content = "Ativa", IsChecked = p.Enabled, VerticalAlignment = VerticalAlignment.Center };
            enabled.Click += (_, _) => { p.Enabled = enabled.IsChecked == true; Changed(); };
            panel.Children.Add(Item(p.Name, $"{type}  •  {updated}", p.Enabled ? "#2EA85C" : "#555555", enabled,
                Ui.Button("Atualizar", () => { _main.Store.DeleteCache(p); p.UpdatedAt = null; Changed(); }),
                Ui.Button("Editar", () => EditPlaylist(p)),
                Ui.Button("Excluir", () =>
                {
                    if (!Confirm($"Excluir a lista \"{p.Name}\"?")) return;
                    _main.Store.DeleteCache(p);
                    S.Playlists.Remove(p);
                    Changed();
                })));
        }
        var add = Ui.Button("+  Adicionar lista", () => EditPlaylist(null), "Primary");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(add);
        return panel;
    }

    private void EditPlaylist(Playlist? existing)
    {
        var name = new TextBox { Text = existing?.Name ?? "Minha lista" };
        var type = new ComboBox
        {
            ItemsSource = new[] { "Endereço (URL) de lista M3U", "Arquivo M3U no computador", "Xtream Codes (servidor, usuário e senha)",
                "Pasta de vídeos (inclui subpastas)", "Arquivos de vídeo escolhidos" },
        };
        var source = new TextBox { Text = existing?.Source ?? "", MaxHeight = 110, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var sourceLabel = Ui.Text("");
        var browse = Ui.Button("Procurar…", () =>
        {
            var t = (PlaylistType)type.SelectedIndex;
            string[] picked = Array.Empty<string>();
            if (t == PlaylistType.Folder)
            {
                var dialog = new OpenFolderDialog { Multiselect = true };
                if (dialog.ShowDialog() == true) picked = dialog.FolderNames;
            }
            else
            {
                var videos = string.Join(";", LocalScanner.Extensions.Select(e => "*" + e));
                var dialog = new OpenFileDialog
                {
                    Multiselect = t == PlaylistType.Files,
                    Filter = (t == PlaylistType.Files ? $"Vídeos|{videos}" : "Listas M3U|*.m3u;*.m3u8") + "|Todos os arquivos|*.*",
                };
                if (dialog.ShowDialog() == true) picked = dialog.FileNames;
            }
            if (picked.Length == 0) return;
            // Pastas e arquivos se acumulam, um por linha.
            source.Text = t == PlaylistType.M3uFile ? picked[0]
                : string.Join("\n", source.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Concat(picked).Distinct());
        });
        var rating = new ComboBox
        {
            ItemsSource = new[] { "Automática (pelo nome e pelas pastas)" }
                .Concat(Classifier.Ratings.Select(r => r == 0 ? "Tudo infantil" : $"Tudo {r} anos")).ToList(),
        };
        rating.SelectedIndex = existing == null || existing.Rating < 0 ? 0 : Array.IndexOf(Classifier.Ratings, existing.Rating) + 1;
        var user = new TextBox { Text = existing?.User ?? "" };
        var pass = new PasswordBox { Password = existing?.Password ?? "" };
        var account = new StackPanel { Children = { Label("Usuário"), user, Label("Senha"), pass } };
        var error = Ui.Text("", 13, color: "Accent", margin: new Thickness(0, 8, 0, 0));

        type.SelectionChanged += (_, _) =>
        {
            var t = (PlaylistType)type.SelectedIndex;
            sourceLabel.Text = t switch
            {
                PlaylistType.M3uFile => "Arquivo", PlaylistType.Xtream => "Servidor (ex.: http://servidor:porta)",
                PlaylistType.Folder => "Pastas (uma por linha)", PlaylistType.Files => "Arquivos (um por linha)", _ => "Endereço da lista",
            };
            browse.Visibility = t is PlaylistType.M3uFile or PlaylistType.Folder or PlaylistType.Files ? Visibility.Visible : Visibility.Collapsed;
            source.AcceptsReturn = t is PlaylistType.Folder or PlaylistType.Files;
            account.Visibility = t == PlaylistType.Xtream ? Visibility.Visible : Visibility.Collapsed;
        };
        type.SelectedIndex = (int)(existing?.Type ?? PlaylistType.M3uUrl);

        void Save()
        {
            var t = (PlaylistType)type.SelectedIndex;
            var lines = source.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(l => l.Trim('"')).Where(l => l.Length > 0).ToArray();
            var src = string.Join("\n", lines);
            if (name.Text.Trim().Length == 0 || src.Length == 0) { error.Text = "Preencha o nome e o endereço."; return; }
            if (t == PlaylistType.M3uUrl && !(Uri.TryCreate(src, UriKind.Absolute, out var u) && u.Scheme.StartsWith("http")))
            { error.Text = "O endereço deve começar com http:// ou https://."; return; }
            if (t == PlaylistType.M3uFile && !System.IO.File.Exists(src)) { error.Text = "Arquivo não encontrado."; return; }
            if (t == PlaylistType.Folder && lines.FirstOrDefault(l => !System.IO.Directory.Exists(l)) is { } missingFolder)
            { error.Text = "Pasta não encontrada: " + missingFolder; return; }
            if (t == PlaylistType.Files && lines.FirstOrDefault(l => !System.IO.File.Exists(l)) is { } missingFile)
            { error.Text = "Arquivo não encontrado: " + missingFile; return; }
            if (t == PlaylistType.Xtream && (user.Text.Trim().Length == 0 || pass.Password.Length == 0)) { error.Text = "Informe usuário e senha."; return; }

            var p = existing ?? new Playlist();
            if (existing == null) S.Playlists.Add(p);
            else _main.Store.DeleteCache(p);
            (p.Name, p.Type, p.Source, p.UpdatedAt) = (name.Text.Trim(), t, src, null);
            p.Rating = rating.SelectedIndex <= 0 ? -1 : Classifier.Ratings[rating.SelectedIndex - 1];
            p.User = t == PlaylistType.Xtream ? user.Text.Trim() : "";
            p.Password = t == PlaylistType.Xtream ? pass.Password : "";
            _main.CloseOverlay();
            Changed();
        }

        var line = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        line.Children.Add(browse);
        line.Children.Add(source);
        var actions = Ui.Row(Ui.Button("Salvar", Save, "Primary"), Ui.Button("Cancelar", _main.CloseOverlay));
        actions.Margin = new Thickness(0, 18, 0, 0);
        sourceLabel.Margin = new Thickness(0, 12, 0, 5);
        _main.ShowOverlay(Ui.Modal(new StackPanel
        {
            Children = { Ui.Text(existing == null ? "Adicionar lista" : "Editar lista", 22, true), Label("Nome"), name, Label("Tipo"), type, sourceLabel, line, account, Label("Classificação do conteúdo"), rating, error, actions },
        }, 520));
    }

    // ---------- Perfis ----------

    private UIElement Profiles()
    {
        var panel = new StackPanel { MaxWidth = 860 };
        panel.Children.Add(Ui.Text("A classificação vem do nome e da categoria na lista. O perfil Infantil mostra somente conteúdo marcado como infantil.",
            color: "Muted", margin: new Thickness(0, 0, 0, 14)));
        foreach (var p in S.Profiles.ToList())
        {
            var remove = Ui.Button("Excluir", () =>
            {
                if (!Confirm($"Excluir o perfil \"{p.Name}\"?")) return;
                S.Profiles.Remove(p);
                Changed();
            });
            // Sempre fica um perfil adulto para acessar as configurações.
            remove.IsEnabled = !(p.MaxRating >= 18 && S.Profiles.Count(x => x.MaxRating >= 18) == 1);
            var info = (p.MaxRating == 0 ? "Infantil" : $"Até {p.MaxRating} anos") + (p.PinHash != null ? "  •  com PIN" : "");
            panel.Children.Add(Item(p.Name, info, p.Color, Ui.Button("Editar", () => EditProfile(p)), remove));
        }
        var add = Ui.Button("+  Novo perfil", () => EditProfile(null), "Primary");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.IsEnabled = S.Profiles.Count < 6;
        panel.Children.Add(add);
        return panel;
    }

    private void EditProfile(Profile? existing)
    {
        var name = new TextBox { Text = existing?.Name ?? "", MaxLength = 20 };
        var rating = new ComboBox { ItemsSource = Classifier.Ratings.Select(r => r == 0 ? "Infantil (somente conteúdo infantil)" : $"Até {r} anos").ToList() };
        rating.SelectedIndex = Array.IndexOf(Classifier.Ratings, existing?.MaxRating ?? 18);
        var color = new ComboBox { ItemsSource = new[] { "Vermelho", "Azul", "Verde", "Roxo", "Laranja", "Rosa" } };
        color.SelectedIndex = Math.Max(0, Array.IndexOf(Palette, existing?.Color ?? Palette[0]));
        var pin = new PasswordBox { MaxLength = 8 };
        var removePin = new CheckBox { Content = "Remover o PIN atual", Margin = new Thickness(0, 8, 0, 0), Visibility = existing?.PinHash != null ? Visibility.Visible : Visibility.Collapsed };
        var error = Ui.Text("", 13, color: "Accent", margin: new Thickness(0, 8, 0, 0));

        void Save()
        {
            var max = Classifier.Ratings[Math.Max(0, rating.SelectedIndex)];
            if (name.Text.Trim().Length == 0) { error.Text = "Informe um nome."; return; }
            if (pin.Password.Length > 0 && (pin.Password.Length < 4 || !pin.Password.All(char.IsAsciiDigit)))
            { error.Text = "O PIN deve ter de 4 a 8 números."; return; }
            if (existing?.MaxRating >= 18 && max < 18 && S.Profiles.Count(x => x.MaxRating >= 18) == 1)
            { error.Text = "É preciso manter ao menos um perfil adulto."; return; }

            var p = existing ?? new Profile();
            if (existing == null) S.Profiles.Add(p);
            (p.Name, p.MaxRating, p.Color) = (name.Text.Trim(), max, Palette[Math.Max(0, color.SelectedIndex)]);
            if (pin.Password.Length > 0) p.PinHash = Secret.HashPin(pin.Password, p.Id);
            else if (removePin.IsChecked == true) p.PinHash = null;
            _main.CloseOverlay();
            Changed();
        }

        var actions = Ui.Row(Ui.Button("Salvar", Save, "Primary"), Ui.Button("Cancelar", _main.CloseOverlay));
        actions.Margin = new Thickness(0, 18, 0, 0);
        _main.ShowOverlay(Ui.Modal(new StackPanel
        {
            Children = { Ui.Text(existing == null ? "Novo perfil" : "Editar perfil", 22, true), Label("Nome"), name, Label("Classificação máxima"), rating,
                Label("Cor"), color, Label("PIN (opcional, 4 a 8 números — recomendado para adultos)"), pin, removePin, error, actions },
        }, 460));
    }

    // ---------- Reprodução ----------

    private UIElement Playback()
    {
        var buffers = new[] { 500, 1500, 3000, 6000 };
        var buffer = new ComboBox { ItemsSource = new[] { "Baixo (0,5 s)", "Normal (1,5 s)", "Alto (3 s)", "Muito alto (6 s) — conexões instáveis" }, Width = 340, HorizontalAlignment = HorizontalAlignment.Left };
        buffer.SelectedIndex = Math.Max(0, Array.IndexOf(buffers, S.BufferMs));
        buffer.SelectionChanged += (_, _) => { S.BufferMs = buffers[buffer.SelectedIndex]; _main.Store.Save(); };
        var hw = new CheckBox { Content = "Usar decodificação por hardware (desmarque se a imagem falhar)", IsChecked = S.HardwareDecoding, Margin = new Thickness(0, 18, 0, 0) };
        hw.Click += (_, _) => { S.HardwareDecoding = hw.IsChecked == true; _main.Store.Save(); };
        return new StackPanel
        {
            Children =
            {
                Label("Tamanho do buffer"), buffer, hw,
                Ui.Text("Atalhos no player: Espaço pausa • F tela cheia • Esc volta • ← → avança 10 s • ↑ ↓ volume • PageUp/PageDown troca de canal ou episódio • M mudo",
                    color: "Muted", margin: new Thickness(0, 24, 0, 0)),
            },
        };
    }
}
