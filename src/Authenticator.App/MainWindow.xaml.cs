using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Authenticator.Core;
using Microsoft.Win32;

namespace Authenticator.App;

public partial class MainWindow : Window
{
    private static readonly TimeSpan ClipboardLifetime = TimeSpan.FromSeconds(30);

    private readonly VaultStore _store = new();
    private readonly ObservableCollection<AccountItem> _items = new();
    private readonly ICollectionView _view;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _clipboardTimer = new() { Interval = ClipboardLifetime };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private string? _copiedCode;
    private ContextMenu? _moreMenu;

    public MainWindow()
    {
        InitializeComponent();

        _view = CollectionViewSource.GetDefaultView(_items);
        _view.SortDescriptions.Add(new SortDescription(nameof(AccountItem.Title), ListSortDirection.Ascending));
        _view.SortDescriptions.Add(new SortDescription(nameof(AccountItem.Subtitle), ListSortDirection.Ascending));
        _view.Filter = o => o is AccountItem item && item.Matches(SearchBox.Text.Trim());
        AccountList.ItemsSource = _view;
        AccountList.ContextMenu = new ContextMenu(); // placeholder; real menu built per item on open

        _tick.Tick += (_, _) => RefreshCodes();
        _clipboardTimer.Tick += (_, _) => ClearCopiedCode();
        _statusTimer.Tick += (_, _) => { StatusText.Text = ""; _statusTimer.Stop(); };

        LoadVault();
        RefreshCodes();
        _tick.Start();
        Closing += OnClosing;
    }

    // ---------- tray ----------

    internal IReadOnlyList<AccountItem> Accounts => _items;

    private static App CurrentApp => (App)Application.Current;

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!CurrentApp.IsExiting)
        {
            // The X button keeps the app running in the notification area.
            e.Cancel = true;
            HideToTray();
            return;
        }
        ClearCopiedCode();
    }

    private void HideToTray()
    {
        Hide();
        CurrentApp.Tray?.ShowHiddenHint();
    }

    internal void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        // Nudge to the foreground even if another app currently has focus.
        Topmost = !Topmost;
        Topmost = !Topmost;
        RefreshCodes();
    }

    internal void ScanFromTray() => Scan_Click(this, new RoutedEventArgs());

    // ---------- storage ----------

    private void LoadVault()
    {
        try
        {
            foreach (var account in _store.Load()) _items.Add(new AccountItem(account));
        }
        catch (Exception ex) when (ex is CryptographicException or System.Text.Json.JsonException)
        {
            // Don't overwrite a vault we can't read (e.g. copied from another PC/user): set it aside.
            var aside = _store.FilePath + $".unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(_store.FilePath, aside);
            MessageBox.Show(this,
                $"Your saved accounts couldn't be decrypted. This happens if the vault came from another Windows user or PC.\n\nThe file was moved to:\n{aside}\n\nRestore your accounts from an encrypted backup (⋯ → Import backup).",
                "Authenticator", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        UpdateEmptyState();
    }

    private void Save()
    {
        try
        {
            _store.Save(_items.Select(i => i.Model));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            MessageBox.Show(this, "Couldn't save your accounts: " + ex.Message, "Authenticator", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        UpdateEmptyState();
    }

    private void UpdateEmptyState()
        => EmptyState.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void RefreshCodes()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var item in _items) item.Refresh(now);
    }

    // ---------- adding accounts ----------

    /// <summary>Adds accounts parsed from QR/link text. A single account opens the dialog for review first.</summary>
    private void AddFromTexts(IReadOnlyList<string> texts, string source)
    {
        var accounts = new List<Account>();
        var errors = new List<string>();
        foreach (var text in texts)
        {
            try { accounts.Add(OtpAuthUri.Parse(text)); }
            catch (FormatException ex) { errors.Add(ex.Message); }
        }

        if (accounts.Count == 0)
        {
            var message = texts.Count == 0
                ? $"No QR code found {source}."
                : $"Found a QR code {source}, but it isn't a 2FA setup code.\n\n{string.Join("\n", errors.Distinct())}";
            MessageBox.Show(this, message, "Authenticator", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (accounts.Count == 1)
        {
            OpenAccountDialog(accounts[0], isEdit: false);
            return;
        }

        int added = accounts.Count(TryAdd);
        Save();
        SetStatus($"Added {added} of {accounts.Count} accounts {source}" + (added < accounts.Count ? " (duplicates skipped)." : "."));
    }

    private bool TryAdd(Account account)
    {
        if (_items.Any(i => i.Model.Secret == account.Secret && i.Model.Issuer == account.Issuer && i.Model.Name == account.Name))
            return false;
        var item = new AccountItem(account);
        item.Refresh(DateTimeOffset.UtcNow);
        _items.Add(item);
        return true;
    }

    private void OpenAccountDialog(Account? account, bool isEdit, AccountItem? existing = null)
    {
        var dialog = new AccountDialog(account, isEdit) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        if (existing is not null)
        {
            existing.Update(dialog.Result);
            _view.Refresh();
            Save();
            SetStatus($"Updated {existing.Title}.");
        }
        else if (TryAdd(dialog.Result))
        {
            Save();
            var added = _items[^1];
            AccountList.ScrollIntoView(added);
            SetStatus($"Added {added.Title}.");
        }
        else
        {
            SetStatus("That account is already in the list.");
        }
    }

    private void Add_Click(object sender, RoutedEventArgs e) => OpenAccountDialog(null, isEdit: false);

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        IReadOnlyList<string> texts;
        var wasTopmost = Topmost;
        try
        {
            // Get our own window out of the way so it doesn't cover the QR code.
            Hide();
            await Task.Delay(300);
            var screenshot = QrScanner.CaptureScreen();
            Show();
            Activate();
            Mouse.OverrideCursor = Cursors.Wait;
            texts = await Task.Run(() => QrScanner.Decode(screenshot));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Screen scan failed: " + ex.Message, "Authenticator", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        finally
        {
            if (!IsVisible) Show();
            Topmost = wasTopmost;
            Mouse.OverrideCursor = null;
        }
        AddFromTexts(texts, "on screen");
    }

    private async void ImportImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose an image containing a QR code",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|All files|*.*",
        };
        if (dialog.ShowDialog(this) != true) return;
        await ImportImageFile(dialog.FileName);
    }

    private async Task ImportImageFile(string path)
    {
        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            var image = QrScanner.LoadImage(path);
            var texts = await Task.Run(() => QrScanner.Decode(image));
            Mouse.OverrideCursor = null;
            AddFromTexts(texts, "in the image");
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or FileFormatException or UnauthorizedAccessException)
        {
            Mouse.OverrideCursor = null;
            MessageBox.Show(this, "Couldn't open that image: " + ex.Message, "Authenticator", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }



    private async Task PasteFromClipboard()
    {
        if (Clipboard.ContainsImage() && Clipboard.GetImage() is BitmapSource image)
        {
            image.Freeze();
            var texts = await Task.Run(() => QrScanner.Decode(image));
            AddFromTexts(texts, "in the pasted image");
        }
        else if (Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList() is { Count: > 0 } files)
        {
            await ImportImageFile(files[0]!);
        }
        else if (Clipboard.ContainsText() && Clipboard.GetText().Trim() is var text && text.StartsWith("otpauth", StringComparison.OrdinalIgnoreCase))
        {
            AddFromTexts(new[] { text }, "in the pasted link");
        }
        else
        {
            SetStatus("Clipboard has no QR image or otpauth:// link.");
        }
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
            await ImportImageFile(files[0]);
        else if (e.Data.GetData(DataFormats.UnicodeText) is string text)
            AddFromTexts(new[] { text.Trim() }, "in the dropped text");
    }

    // ---------- list actions ----------

    // Menus are built in code: WPF's XAML compiler mis-wires Click handlers inside
    // ContextMenus nested in styles/buttons ("Set connectionId threw an exception").
    private static MenuItem Menu(string header, Action onClick, bool checkable = false)
    {
        var item = new MenuItem { Header = header, IsCheckable = checkable };
        item.Click += (_, _) => onClick();
        return item;
    }

    private ContextMenu BuildMoreMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(Menu("Import QR from image file…", () => ImportImage_Click(this, new RoutedEventArgs())));
        menu.Items.Add(Menu("Paste QR image or link (Ctrl+V)", () => _ = PasteFromClipboard()));
        menu.Items.Add(new Separator());
        menu.Items.Add(Menu("Export encrypted backup…", ExportBackup));
        menu.Items.Add(Menu("Import backup…", ImportBackup));
        menu.Items.Add(new Separator());
        MenuItem? topmost = null;
        topmost = Menu("Keep on top", () => Topmost = topmost!.IsChecked, checkable: true);
        menu.Items.Add(topmost);
        menu.Items.Add(Menu("Open data folder", OpenDataFolder));
        return menu;
    }

    private void AccountList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var container = ItemsControl.ContainerFromElement(AccountList, (DependencyObject)e.OriginalSource) as ListBoxItem;
        if (container?.DataContext is not AccountItem item) { e.Handled = true; return; }
        AccountList.SelectedItem = item;
        var menu = new ContextMenu();
        menu.Items.Add(Menu("Copy code", () => CopyCode(item)));
        menu.Items.Add(Menu("Edit…", () => OpenAccountDialog(item.Model, isEdit: true, existing: item)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Menu("Delete…", () => DeleteItem(item)));
        AccountList.ContextMenu = menu;
    }

    private void Item_Click(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is AccountItem item) CopyCode(item);
    }

    private void DeleteItem(AccountItem item)
    {
        var name = item.Subtitle.Length > 0 ? $"{item.Title} ({item.Subtitle})" : item.Title;
        var answer = MessageBox.Show(this,
            $"Delete {name}?\n\nIf two-factor sign-in is still turned on for this account, you'll need another way to sign in (like recovery codes). This can't be undone.",
            "Delete account", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;
        _items.Remove(item);
        Save();
        SetStatus($"Deleted {name}.");
    }

    internal void CopyCode(AccountItem item)
    {
        item.Refresh(DateTimeOffset.UtcNow);
        var code = item.Code;
        var data = new DataObject();
        data.SetText(code);
        // Keep one-time codes out of Windows clipboard history and cloud clipboard sync.
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));

        for (int attempt = 0; ; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(data, copy: true);
                break;
            }
            catch (System.Runtime.InteropServices.COMException) when (attempt < 4)
            {
                Thread.Sleep(50); // clipboard briefly locked by another app
            }
        }

        _copiedCode = code;
        _clipboardTimer.Stop();
        _clipboardTimer.Start();
        SetStatus($"Copied {item.Title} code — clipboard clears in {ClipboardLifetime.TotalSeconds:0}s.");
    }

    private void ClearCopiedCode()
    {
        _clipboardTimer.Stop();
        if (_copiedCode is null) return;
        try
        {
            if (Clipboard.ContainsText() && Clipboard.GetText() == _copiedCode) Clipboard.Clear();
        }
        catch (System.Runtime.InteropServices.COMException) { /* clipboard busy; not critical */ }
        _copiedCode = null;
    }

    // ---------- backup ----------

    private void ExportBackup()
    {
        if (_items.Count == 0) { SetStatus("Nothing to back up yet."); return; }
        var pw = new PasswordDialog(
            "Choose a password for this backup. You'll need it to restore — it can't be recovered if forgotten.", confirm: true) { Owner = this };
        if (pw.ShowDialog() != true) return;

        var save = new SaveFileDialog
        {
            Title = "Save encrypted backup",
            FileName = $"authenticator-backup-{DateTime.Now:yyyy-MM-dd}.authbackup",
            Filter = "Authenticator backup|*.authbackup|All files|*.*",
        };
        if (save.ShowDialog(this) != true) return;

        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            File.WriteAllText(save.FileName, Backup.Export(_items.Select(i => i.Model), pw.Password));
            SetStatus($"Backed up {_items.Count} accounts to {Path.GetFileName(save.FileName)}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "Couldn't write the backup: " + ex.Message, "Authenticator", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { Mouse.OverrideCursor = null; }
    }

    private void ImportBackup()
    {
        var open = new OpenFileDialog
        {
            Title = "Open backup",
            Filter = "Authenticator backup|*.authbackup|All files|*.*",
        };
        if (open.ShowDialog(this) != true) return;

        var pw = new PasswordDialog($"Enter the password for {Path.GetFileName(open.FileName)}.", confirm: false) { Owner = this };
        if (pw.ShowDialog() != true) return;

        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            var accounts = Backup.Import(File.ReadAllText(open.FileName), pw.Password);
            int added = accounts.Count(TryAdd);
            Save();
            SetStatus($"Restored {added} accounts" + (added < accounts.Count ? $", skipped {accounts.Count - added} already present." : "."));
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            Mouse.OverrideCursor = null;
            MessageBox.Show(this, ex.Message, "Import backup", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { Mouse.OverrideCursor = null; }
    }

    // ---------- misc ----------

    private void More_Click(object sender, RoutedEventArgs e)
    {
        _moreMenu ??= BuildMoreMenu();
        _moreMenu.PlacementTarget = MoreButton;
        _moreMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        _moreMenu.IsOpen = true;
    }

    private void OpenDataFolder()
    {
        var dir = Path.GetDirectoryName(_store.FilePath)!;
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _view.Refresh();
    }

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        if (ctrl && e.Key == Key.F) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
        else if (ctrl && e.Key == Key.N) { e.Handled = true; Add_Click(this, e); }
        else if (ctrl && e.Key == Key.S) { e.Handled = true; Scan_Click(this, e); }
        else if (ctrl && e.Key == Key.V && !SearchBox.IsKeyboardFocused) { e.Handled = true; await PasteFromClipboard(); }
        else if (e.Key == Key.Escape && SearchBox.Text.Length > 0) { SearchBox.Clear(); e.Handled = true; }
        else if (e.Key == Key.Enter && AccountList.SelectedItem is AccountItem selected) { CopyCode(selected); e.Handled = true; }
        else if (e.Key == Key.Down && SearchBox.IsKeyboardFocused && !AccountList.Items.IsEmpty)
        {
            AccountList.SelectedIndex = 0;
            (AccountList.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
            e.Handled = true;
        }
    }

    private void SetStatus(string text)
    {
        StatusText.Text = text;
        _statusTimer.Stop();
        _statusTimer.Start();
    }
}
