using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Filmo;

/// <summary>Capas e logos carregados em segundo plano: &lt;Image local:ImageLoader.Url="..."/&gt;</summary>
public static class ImageLoader
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly SemaphoreSlim Gate = new(6);
    private static readonly Dictionary<string, ImageSource?> Cache = new();

    public static readonly DependencyProperty UrlProperty = DependencyProperty.RegisterAttached(
        "Url", typeof(string), typeof(ImageLoader), new PropertyMetadata(null, Changed));
    public static void SetUrl(DependencyObject o, string value) => o.SetValue(UrlProperty, value);
    public static string GetUrl(DependencyObject o) => (string)o.GetValue(UrlProperty);

    private static async void Changed(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        var image = (Image)o;
        image.Source = null;
        if (e.NewValue is not string url || url.Length == 0) return;
        var web = url.StartsWith("http", StringComparison.OrdinalIgnoreCase);
        // Capas de pastas locais (folder.jpg etc.).
        if (!web && !File.Exists(url)) return;
        if (Cache.TryGetValue(url, out var cached)) { image.Source = cached; return; }

        ImageSource? result = null;
        await Gate.WaitAsync();
        try
        {
            // O item pode ter saído da tela enquanto esperava.
            if (GetUrl(image) != url) return;
            var bytes = web ? await Http.GetByteArrayAsync(url) : await File.ReadAllBytesAsync(url);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 320;
            bmp.StreamSource = new MemoryStream(bytes);
            bmp.EndInit();
            bmp.Freeze();
            result = bmp;
        }
        catch (Exception) { /* capa quebrada: o card mostra o título */ }
        finally { Gate.Release(); }

        if (Cache.Count > 600) Cache.Clear();
        Cache[url] = result;
        if (GetUrl(image) == url) image.Source = result;
    }
}
