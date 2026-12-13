using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Filmo.Views;

/// <summary>Verificação de idade (data de nascimento) e PIN opcional.</summary>
public static class AgeGate
{
    public static void Show(MainWindow main, string title, string hint, string? pinHash, string salt, Action<int> accepted)
    {
        var day = Box(2, 54);
        var month = Box(2, 54);
        var year = Box(4, 84);
        var pin = new PasswordBox { MaxLength = 8, Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
        var error = Ui.Text("", 13, color: "Accent", margin: new Thickness(0, 10, 0, 0));

        void Confirm()
        {
            var text = $"{day.Text.PadLeft(2, '0')}/{month.Text.PadLeft(2, '0')}/{year.Text}";
            if (!DateTime.TryParseExact(text, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var birth)
                || birth > DateTime.Today || birth.Year < 1900)
            {
                error.Text = "Informe uma data de nascimento válida.";
                return;
            }
            if (pinHash != null && Secret.HashPin(pin.Password, salt) != pinHash)
            {
                error.Text = "PIN incorreto.";
                pin.Clear();
                return;
            }
            main.CloseOverlay();
            accepted(Classifier.AgeOn(birth, DateTime.Today));
        }

        day.TextChanged += (_, _) => { if (day.Text.Length == 2) month.Focus(); };
        month.TextChanged += (_, _) => { if (month.Text.Length == 2) year.Focus(); };

        var panel = new StackPanel();
        panel.Children.Add(Ui.Text(title, 22, true));
        panel.Children.Add(Ui.Text(hint, color: "Muted", margin: new Thickness(0, 6, 0, 18)));
        panel.Children.Add(Ui.Text("Data de nascimento (dia / mês / ano)", margin: new Thickness(0, 0, 0, 6)));
        panel.Children.Add(Ui.Row(day, month, year));
        if (pinHash != null)
        {
            panel.Children.Add(Ui.Text("PIN do perfil", margin: new Thickness(0, 14, 0, 6)));
            panel.Children.Add(pin);
        }
        panel.Children.Add(error);
        var buttons = Ui.Row(Ui.Button("Entrar", Confirm, "Primary"), Ui.Button("Cancelar", main.CloseOverlay));
        buttons.Margin = new Thickness(0, 18, 0, 0);
        panel.Children.Add(buttons);
        panel.KeyDown += (_, e) => { if (e.Key == Key.Enter && e.OriginalSource is not Button) Confirm(); };
        panel.Loaded += (_, _) => day.Focus();
        main.ShowOverlay(Ui.Modal(panel, 420));
    }

    private static TextBox Box(int length, double width)
    {
        var box = new TextBox { MaxLength = length, Width = width, HorizontalContentAlignment = HorizontalAlignment.Center };
        box.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
        return box;
    }
}
