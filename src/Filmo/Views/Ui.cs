using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Filmo.Views;

/// <summary>Pequenos construtores de elementos usados pelas telas.</summary>
public static class Ui
{
    public static Brush Brush(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    public static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    public static TextBlock Text(string text, double size = 14, bool bold = false, string color = "Text", Thickness? margin = null) => new()
    {
        Text = text, FontSize = size, Foreground = Res(color), Margin = margin ?? default,
        FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap,
    };

    public static Button Button(string text, Action click, string? style = null)
    {
        var b = new Button { Content = text };
        if (style != null) b.Style = (Style)Application.Current.FindResource(style);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Janela modal desenhada sobre a tela atual.</summary>
    public static FrameworkElement Modal(UIElement content, double width)
    {
        var card = new Border
        {
            Width = width, Background = Res("Panel"), CornerRadius = new CornerRadius(8), Padding = new Thickness(28),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(20), Child = content,
        };
        return new Grid { Background = Brush("#D9000000"), Children = { card } };
    }

    public static StackPanel Row(params UIElement[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children)
        {
            if (c is FrameworkElement f && p.Children.Count > 0) f.Margin = new Thickness(10, f.Margin.Top, 0, f.Margin.Bottom);
            p.Children.Add(c);
        }
        return p;
    }
}
