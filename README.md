# ReRun

Free RAM before launching a heavy program, then bring everything back afterwards.

![ReRun main window](docs/screenshot.png)

- Scans **applications** (programs with a window), **background processes** and **services**.
  Critical Windows, shell, audio and security processes/services are never listed.
- Select what to close and press **FREE RAM**. Apps are asked to close gracefully and are
  force-closed after a configurable timeout; services are stopped together with their dependents.
- Shows total RAM, available RAM and RAM freed (last run, this session and all time).
- Everything closed is remembered in `%LOCALAPPDATA%\ReRun\state.json`, even after restarting
  ReRun. **Restore** relaunches it (un-elevated, as the shell would), skipping anything already running.
- Your selection is remembered too, so next time you only need to press **FREE RAM**.

ReRun requires administrator rights (needed to stop services and close elevated programs).

## Build and run

```powershell
dotnet build ReRun.sln -c Release
dotnet test
.\src\ReRun\bin\Release\net9.0-windows\ReRun.exe
```

Single-file executable:

```powershell
dotnet publish src/ReRun/ReRun.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

## Layout

- `src/ReRun/Services` – scanning (`ProcessScanner`, `ServiceScanner`, `SafetyFilter`), closing (`Closer`),
  restoring (`Restorer`, `SystemLauncher`, `SystemRunningState`), persistence (`StateStore`), RAM info.
- `src/ReRun/ViewModels/MainViewModel.cs` – UI logic. `src/ReRun/Themes/Dark.xaml` – dark theme.
- `tests/ReRun.Tests` – unit tests plus a real scan on this machine and a UI smoke test.
