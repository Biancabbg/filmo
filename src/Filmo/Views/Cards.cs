using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Filmo.Views;

/// <summary>Cartões de capa (filmes e séries) e de logo (canais).</summary>
public static class Cards
{
    public static (double W, double H) Size(MediaKind kind) => kind == MediaKind.Live ? (220, 124) : (158, 232);

    public static Button Create(MediaItem item, bool favorite, Action click, IEnumerable<(string Label, Action Action)> actions,
        double progress = 0, string? caption = null)
    {
        var (w, h) = Size(item.Kind);
        var grid = new Grid { Width = w, Height = h };
        var title = Ui.Text(item.Name, 13);
        title.TextAlignment = TextAlignment.Center;
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(8);
        title.MaxHeight = h - 16;
        grid.Children.Add(title);

        var image = new Image { Stretch = item.Kind == MediaKind.Live ? Stretch.Uniform : Stretch.UniformToFill };
        if (item.Kind == MediaKind.Live) image.Margin = new Thickness(18, 10, 18, 28);
        ImageLoader.SetUrl(image, item.Logo);
        // Com capa carregada, o título central fica escondido atrás dela.
        var cover = new Border { Child = image, ClipToBounds = true };
        cover.SetBinding(UIElement.VisibilityProperty, new Binding("Source") { Source = image, Converter = new NullToCollapsed() });
        cover.Background = item.Kind == MediaKind.Live ? Ui.Res("Panel") : null;
        grid.Children.Add(cover);

        if (item.Kind == MediaKind.Live || caption != null)
            grid.Children.Add(new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom, Background = Ui.Brush("#CC000000"), Padding = new Thickness(6, 3, 6, 5),
                Child = new TextBlock { Text = caption ?? item.Name, FontSize = 12, Foreground = Brushes.White, TextAlignment = TextAlignment.Center },
            });
        if (progress > 0)
            grid.Children.Add(new Grid
            {
                Height = 4, VerticalAlignment = VerticalAlignment.Bottom, Background = Ui.Brush("#88FFFFFF"),
                Children = { new Border { Width = w * progress, HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.Res("Accent") } },
            });
        if (item.Rating > 0)
            grid.Children.Add(Badge(Classifier.Label(item.Rating), item.Rating >= 18 ? "#C00000" : "#C77700", HorizontalAlignment.Left));
        if (favorite) grid.Children.Add(Badge("★", "#AA000000", HorizontalAlignment.Right));

        var b = new Button
        {
            Style = (Style)Application.Current.FindResource("Card"), Content = grid, ToolTip = item.Name,
            // Em grades mistas, o canal (mais baixo) não estica até a altura das capas.
            VerticalAlignment = VerticalAlignment.Top,
        };
        b.Click += (_, _) => click();
        var menu = new ContextMenu();
        foreach (var (label, action) in actions)
        {
            var entry = new MenuItem { Header = label };
            entry.Click += (_, _) => action();
            menu.Items.Add(entry);
        }
        b.ContextMenu = menu;
        return b;
    }

    private static Border Badge(string text, string color, HorizontalAlignment side) => new()
    {
        Background = Ui.Brush(color), CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(5),
        HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Top,
        Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Brushes.White },
    };

    private class NullToCollapsed : IValueConverter
    {
        public object Convert(object? value, Type t, object? p, System.Globalization.CultureInfo c) =>
            value == null ? Visibility.Collapsed : Visibility.Visible;
        public object ConvertBack(object? value, Type t, object? p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
    }
}
