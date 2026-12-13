using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Filmo.Views;

/// <summary>Tela "Quem está assistindo?".</summary>
public class ProfilesView : UserControl
{
    private readonly MainWindow _main;

    public ProfilesView(MainWindow main)
    {
        _main = main;
        var tiles = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 900, Margin = new Thickness(0, 36, 0, 36) };
        foreach (var p in main.Store.Settings.Profiles) tiles.Children.Add(Tile(p));

        var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        root.Children.Add(new TextBlock
        {
            Text = "FILMO", FontSize = 44, FontWeight = FontWeights.Black, Foreground = Ui.Res("Accent"),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 30),
        });
        var question = Ui.Text("Quem está assistindo?", 30);
        question.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(question);
        root.Children.Add(tiles);
        var manage = Ui.Button("Gerenciar perfis e listas", Manage);
        manage.HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(manage);
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
        Loaded += (_, _) => (tiles.Children[0] as Button)?.Focus();
    }

    private Button Tile(Profile p)
    {
        var face = new Border
        {
            Width = 140, Height = 140, CornerRadius = new CornerRadius(6), Background = Ui.Brush(p.Color),
            Child = new TextBlock
            {
                Text = p.Name.Length > 0 ? p.Name[..1].ToUpper() : "?", FontSize = 64, FontWeight = FontWeights.Bold,
                Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var info = (p.MaxRating == 0 ? "Infantil" : p.MaxRating >= 18 ? "Adulto" : $"Até {p.MaxRating} anos") + (p.PinHash != null ? "  🔒" : "");
        var name = Ui.Text(p.Name, 16);
        var sub = Ui.Text(info, 12, color: "Muted");
        name.TextAlignment = sub.TextAlignment = TextAlignment.Center;
        var b = Ui.Button("", () => Enter(p), "Flat");
        b.Content = new StackPanel { Width = 140, Children = { face, name, sub } };
        b.Margin = new Thickness(8);
        return b;
    }

    private void Enter(Profile p)
    {
        // Perfil infantil entra direto, já no modo restrito.
        if (p.MaxRating == 0 && p.PinHash == null) { _main.EnterProfile(p, 0); return; }
        AgeGate.Show(_main, p.Name, "Confirme sua idade para entrar neste perfil.", p.PinHash, p.Id,
            age => _main.EnterProfile(p, Classifier.EffectiveLimit(p.MaxRating, age)));
    }

    private void Manage()
    {
        // Se houver perfil adulto com PIN, ele também protege as configurações.
        var guard = _main.Store.Settings.Profiles.FirstOrDefault(p => p.MaxRating >= 18 && p.PinHash != null);
        AgeGate.Show(_main, "Área do responsável", "Somente maiores de 18 anos podem alterar perfis e listas.",
            guard?.PinHash, guard?.Id ?? "", age =>
            {
                if (age >= 18) _main.ShowSettings(_main.ShowProfiles);
                else MessageBox.Show("Área restrita a maiores de 18 anos.", "Filmo");
            });
    }
}
