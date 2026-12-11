using System.Windows;
using System.Windows.Controls;
using Authenticator.Core;

namespace Authenticator.App;

public partial class AccountDialog : Window
{
    private bool _loading;

    public Account Result { get; private set; }

    /// <param name="account">An account to edit, or a pre-filled one (e.g. from a QR scan). Null for a blank form.</param>
    /// <param name="isEdit">True when editing an existing account (hides the setup-link field).</param>
    public AccountDialog(Account? account = null, bool isEdit = false)
    {
        InitializeComponent();
        AlgorithmBox.ItemsSource = Enum.GetValues<OtpAlgorithm>();
        DigitsBox.ItemsSource = new[] { 6, 7, 8 };

        Result = account?.Clone() ?? new Account();
        if (isEdit)
        {
            Title = "Edit account";
            UriPanel.Visibility = Visibility.Collapsed;
        }
        Fill(Result);
        Loaded += (_, _) => (isEdit || account is not null ? IssuerBox : UriBox).Focus();
    }

    private void Fill(Account a)
    {
        _loading = true;
        IssuerBox.Text = a.Issuer;
        NameBox.Text = a.Name;
        SecretBox.Text = a.Secret;
        AlgorithmBox.SelectedItem = a.Algorithm;
        DigitsBox.SelectedItem = a.Digits;
        PeriodBox.Text = a.Period.ToString();
        if (a.Algorithm != OtpAlgorithm.Sha1 || a.Digits != 6 || a.Period != 30) AdvancedExpander.IsExpanded = true;
        _loading = false;
        UpdatePreview();
    }

    private void UriBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var text = UriBox.Text.Trim();
        if (text.Length == 0) { UpdatePreview(); return; }
        try
        {
            var parsed = OtpAuthUri.Parse(text);
            parsed.Id = Result.Id;
            Fill(parsed);
        }
        catch (FormatException ex)
        {
            ShowError(ex.Message);
        }
    }

    private void Field_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loading && IsInitialized) UpdatePreview();
    }

    private bool TryBuild(out Account account, out string error)
    {
        account = Result.Clone();
        account.Issuer = IssuerBox.Text;
        account.Name = NameBox.Text;
        account.Secret = SecretBox.Text;
        account.Algorithm = AlgorithmBox.SelectedItem is OtpAlgorithm alg ? alg : OtpAlgorithm.Sha1;
        account.Digits = DigitsBox.SelectedItem is int d ? d : 6;
        error = "";
        if (!int.TryParse(PeriodBox.Text, out var period)) { error = "Period must be a whole number of seconds."; return false; }
        account.Period = period;
        try
        {
            account.Validate();
            return true;
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private void UpdatePreview()
    {
        if (SecretBox.Text.Trim().Length == 0)
        {
            PreviewText.ClearValue(TextBlock.ForegroundProperty);
            PreviewText.Text = "Enter a secret key to see the current code.";
            SaveButton.IsEnabled = false;
            return;
        }
        if (TryBuild(out var account, out var error))
        {
            PreviewText.ClearValue(TextBlock.ForegroundProperty);
            PreviewText.Text = $"Current code: {account.GenerateCode(DateTimeOffset.UtcNow)}  — check it matches what the website expects.";
            SaveButton.IsEnabled = true;
        }
        else
        {
            ShowError(error);
        }
    }

    private void ShowError(string message)
    {
        PreviewText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
        PreviewText.Text = message;
        SaveButton.IsEnabled = false;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBuild(out var account, out var error)) { ShowError(error); return; }
        Result = account;
        DialogResult = true;
    }
}
