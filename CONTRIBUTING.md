# Contributing to DuoListen

Thanks for helping make movie nights better! Every kind of contribution counts: bug reports, ideas,
documentation, translations, testing with your headphones, and code.

By taking part you agree to follow our [Code of Conduct](CODE_OF_CONDUCT.md).

## Ways to help

- **Report a bug.** Use the [bug report form](../../issues/new?template=bug_report.yml). The most useful reports
  say which headphones and Bluetooth adapter you use, what you expected, and what happened.
- **Suggest a feature.** Use the [feature request form](../../issues/new?template=feature_request.yml) and explain
  the problem it solves.
- **Test headphones.** Tell us which earbuds work well (or badly) together. That helps everyone.
- **Improve the docs or the website.** Everything lives in [`docs/`](docs).
- **Write code.** Look for issues labelled
  [`good first issue`](../../issues?q=is%3Aissue+is%3Aopen+label%3A%22good+first+issue%22) or
  [`help wanted`](../../issues?q=is%3Aissue+is%3Aopen+label%3A%22help+wanted%22).

Before starting on something big, please open an issue first so we can agree on the approach.

## Development setup

You need Windows 10/11, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (or newer) and
ideally two pairs of Bluetooth headphones.

```powershell
git clone https://github.com/<your-fork>/DuoListen.git
cd DuoListen
./eng/get-scrcpy.ps1              # downloads + verifies scrcpy into vendor/ (needed for the USB phone feature)
dotnet run --project src/DuoListen
```

Build the full installer with `./build.ps1`; the result is `artifacts/DuoListen-Setup.exe`.
Build the Microsoft Store package with `./eng/build-msix.ps1` (add `-Sign` for a self-signed test package).

Keep the clone at a short path such as `C:\src\DuoListen`: the .NET launcher fails when an exe's full path
is longer than 260 characters.

Read [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for how the audio pipeline works.

## Pull requests

1. Fork the repository and create a branch from `main` (`fix/usb-reconnect`, `feature/per-app-source`…).
2. Keep each pull request focused on one change.
3. Follow the existing style. [`.editorconfig`](.editorconfig) has the basics: 4-space indents, file-scoped
   namespaces, nullable reference types on.
4. Make sure `./build.ps1` succeeds and test with real headphones when you touch audio code.
5. Update the docs and [CHANGELOG.md](CHANGELOG.md) (under *Unreleased*) when behaviour changes.
6. Open the pull request and fill in the template.

### Commit messages

Use short, imperative subjects, optionally with a [Conventional Commits](https://www.conventionalcommits.org/)
prefix:

```
fix: keep the source silent when the volume keys are pressed
feat: show the phone's name in the USB row
docs: explain the Call outputs switch
```

## Licensing of contributions

DuoListen is licensed under the [PolyForm Noncommercial License 1.0.0](LICENSE.md). By submitting a
contribution, you agree that it is licensed under the same terms, and you confirm that you have the right
to submit it.
