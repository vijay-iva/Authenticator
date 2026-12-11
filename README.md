# Authenticator

A Windows desktop TOTP (two-factor code) app, built with .NET 9 and WPF.

## Download

Get **`Authenticator-<version>-win-x64.exe`** from the [latest release](https://github.com/vijay-iva/Authenticator/releases/latest). It's one standalone file for Windows 10/11 (x64): nothing to install, and you don't need .NET. The exe isn't code-signed yet, so if SmartScreen warns you, choose **More info → Run anyway**. Each release includes a `SHA256SUMS.txt` you can check the download against.

## Features

- **Scan screen**: open a site's 2FA setup page so the QR code is visible, then click *Scan screen* (Ctrl+S). The app hides itself, scans every monitor, and fills in the account.
- Other ways to add an account: drop a QR image onto the window, paste a QR screenshot or `otpauth://` link (Ctrl+V), choose an image file, or type the secret key with **Add** (Ctrl+N).
- Supports SHA1/SHA256/SHA512, 6–8 digits, and any period. Checked against the RFC 6238 and RFC 4226 test vectors.
- Click a row (or press Enter) to copy its code. The code is kept out of Windows clipboard history and cloud sync, and the clipboard is cleared after 30 s.
- Search (Ctrl+F), edit and delete from the right-click menu, and a *Keep on top* option.
- **Runs in the notification area (system tray).** Closing the window (X) keeps the app running there. Click the tray icon to open the window. Right-click it to copy any account's code without opening the window, scan the screen, turn **Start with Windows** on or off, or **Exit**.
- Only one copy runs at a time: launching it again brings up the window that's already running. With *Start with Windows* on, the app starts hidden in the tray when you sign in (a per-user `HKCU\...\Run` entry, so no admin rights are needed).
- Follows the Windows light/dark theme (Fluent).

## Security

- Accounts are stored in `%APPDATA%\IvaAuthenticator\vault.dat`, encrypted with Windows DPAPI under your Windows user. Only you, on this PC, can decrypt it. The previous version is kept as `vault.dat.bak`.
- DPAPI ties the vault to this Windows account, so **export an encrypted backup** (⋯ → *Export encrypted backup*) to move to another PC or recover after a reinstall. Backups use PBKDF2-SHA256 (600k iterations) and AES-256-GCM, and they need the password you choose.
- If the vault can't be decrypted (for example, it was copied from another user), it is moved aside, not overwritten.

## Build and run

Needs the .NET 9 SDK. The quickest way is the build script, which stops a running copy, runs the tests and publishes to `publish\`:

```powershell
tools\build.bat                     # test + publish (needs .NET 9 Desktop Runtime to run)
tools\build.bat --run               # ...and start the app
tools\build.bat --self-contained    # single exe with the runtime bundled -> publish-standalone\
tools\build.bat --no-tests          # skip tests
```

Or run the steps by hand:

```powershell
dotnet test
dotnet run --project src\Authenticator.App -c Release
```

Publish a runnable folder (needs the .NET 9 Desktop Runtime on the target PC):

```powershell
dotnet publish src\Authenticator.App -c Release -o publish
```

## Layout

| Path | Contents |
|---|---|
| `src/Authenticator.Core` | TOTP/HOTP, Base32, `otpauth://` parsing, DPAPI vault, encrypted backup |
| `src/Authenticator.App` | WPF UI, QR scanning (ZXing.Net) |
| `tests/Authenticator.Tests` | xUnit tests, including the RFC vectors |

Not supported: HOTP (counter-based) accounts and Google Authenticator bulk-export (`otpauth-migration://`) QR codes.

## Licence

[MIT](LICENSE). Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
