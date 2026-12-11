using System.Windows;

namespace Authenticator.App;

public partial class PasswordDialog : Window
{
    private readonly bool _confirm;

    public string Password { get; private set; } = "";

    public PasswordDialog(string prompt, bool confirm)
    {
        InitializeComponent();
        _confirm = confirm;
        PromptText.Text = prompt;
        if (!confirm) ConfirmPanel.Visibility = Visibility.Collapsed;
        Loaded += (_, _) => PasswordBox1.Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var pw = PasswordBox1.Password;
        string? error = null;
        if (pw.Length == 0) error = "Enter a password.";
        else if (_confirm && pw.Length < 8) error = "Use at least 8 characters.";
        else if (_confirm && pw != PasswordBox2.Password) error = "The passwords don't match.";

        if (error is not null)
        {
            ErrorText.Text = error;
            ErrorText.Visibility = Visibility.Visible;
            return;
        }
        Password = pw;
        DialogResult = true;
    }
}
