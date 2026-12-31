# مين عمل كده؟ | Who Did That?

برنامج ويندوز مجاني يقولك مين خطف الشاشة، ومين فتح الشباك الأسود، ومين صحّى الجهاز أو مانعه ينام.

A free Windows app that tells you which program took the screen, flashed a black window, woke the PC or keeps it awake.

![مين عمل كده؟](design/screens/ar-dark-1-latest.png)

## التحميل | Download

نسخة تجريبية من [صفحة النسخ](https://github.com/Alizx123/who-did-that/releases). اقرأ [دليل التجربة](TESTERS.md) الأول.

A test version is on the [releases page](https://github.com/Alizx123/who-did-that/releases).

- البرنامج لسه مش موقّع، فالويندوز ممكن يحذّرك أول مرة. | It is not signed yet, so Windows may warn you the first time.
- مش بيلمس ملفات الألعاب ولا بيدخل جواها، بس **ما اتجربش مع Anti-Cheat ومش بنضمنه**. | It never touches or injects into games, but it is **untested with anti-cheat and comes without a guarantee**.
- Windows 11, 64-bit. Windows 10 should work but is untested.
- [Privacy](PRIVACY.md) · [Changes](CHANGELOG.md) · [GPL-3.0](LICENSE)

## Build

Needs the .NET 10 SDK.

```powershell
.\build.ps1
```

The installer is written to `release\WhoDidThat-Setup.exe`. Tests: `dotnet test tests/Tests.csproj`, then `dotnet build tools/Troublemaker` and `dotnet test tests/Ui`.
