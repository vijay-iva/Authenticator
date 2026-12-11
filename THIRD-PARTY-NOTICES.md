# Third-party notices

Authenticator uses the following open-source packages. Their licences apply to those components and their copies in published builds.

| Package | Used for | Licence |
|---|---|---|
| [ZXing.Net](https://github.com/micjahn/ZXing.Net) 0.16.11 | Reading QR codes | [Apache License 2.0](https://www.apache.org/licenses/LICENSE-2.0) |
| [System.Security.Cryptography.ProtectedData](https://github.com/dotnet/runtime) 9.0.0 | Windows DPAPI encryption of the vault | [MIT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT), © .NET Foundation and Contributors |
| .NET runtime, WPF and Windows Forms (bundled only in `--self-contained` builds) | Application runtime | [MIT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT), © .NET Foundation and Contributors |

Test-only dependencies (xUnit, Microsoft.NET.Test.Sdk, coverlet) aren't shipped with the app.
