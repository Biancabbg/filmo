using System.Windows.Controls;

namespace Filmo.Views;

/// <summary>Uma linha da grade; é reaproveitada pela virtualização e se redesenha quando muda o conteúdo.</summary>
public class CardRow : StackPanel
{
    public CardRow()
    {
        Orientation = Orientation.Horizontal;
        DataContextChanged += (_, _) => Fill();
        Loaded += (_, _) => Fill();
    }

    private void Fill()
    {
        if (DataContext is not MediaItem[] row || ReferenceEquals(Tag, row)) return;
        System.Windows.DependencyObject? parent = this;
        while (parent != null && parent is not HomeView) parent = System.Windows.Media.VisualTreeHelper.GetParent(parent);
        if (parent is not HomeView home) return;
        Tag = row;
        Children.Clear();
        foreach (var item in row) Children.Add(home.GridCard(item));
    }
}
