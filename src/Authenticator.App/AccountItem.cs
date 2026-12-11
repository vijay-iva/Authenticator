using System.ComponentModel;
using System.Runtime.CompilerServices;
using Authenticator.Core;

namespace Authenticator.App;

/// <summary>View model for one row in the account list.</summary>
public sealed class AccountItem : INotifyPropertyChanged
{
    private string _code = "";
    private int _secondsRemaining;
    private byte[]? _key;

    public AccountItem(Account model) => Model = model;

    public Account Model { get; private set; }

    public string Title => Model.Issuer.Length > 0 ? Model.Issuer : Model.Name;
    public string Subtitle => Model.Issuer.Length > 0 ? Model.Name : "";

    public string Code
    {
        get => _code;
        private set
        {
            if (_code == value) return;
            _code = value;
            OnChanged(nameof(Code));
            OnChanged(nameof(DisplayCode));
        }
    }
    public string DisplayCode => Code.Length < 6 ? Code : Code.Insert(Code.Length / 2, " ");

    public int SecondsRemaining
    {
        get => _secondsRemaining;
        private set
        {
            if (_secondsRemaining == value) return;
            _secondsRemaining = value;
            OnChanged(nameof(SecondsRemaining));
            OnChanged(nameof(Progress));
            OnChanged(nameof(IsExpiring));
        }
    }
    public double Progress => 100.0 * SecondsRemaining / Model.Period;
    public bool IsExpiring => SecondsRemaining <= 5;

    public void Update(Account model)
    {
        Model = model;
        _key = null;
        _code = "";
        OnChanged(nameof(Title));
        OnChanged(nameof(Subtitle));
        Refresh(DateTimeOffset.UtcNow);
    }

    public void Refresh(DateTimeOffset now)
    {
        try
        {
            _key ??= Base32.Decode(Model.Secret);
            Code = Totp.Compute(_key, now, Model.Period, Model.Digits, Model.Algorithm);
        }
        catch (FormatException)
        {
            Code = new string('-', Model.Digits);
        }
        SecondsRemaining = Totp.SecondsRemaining(now, Model.Period);
    }

    public bool Matches(string filter)
        => filter.Length == 0
           || Title.Contains(filter, StringComparison.OrdinalIgnoreCase)
           || Subtitle.Contains(filter, StringComparison.OrdinalIgnoreCase);

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
