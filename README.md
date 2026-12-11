# Glass Desk

Glass Desk is a lightweight Windows desktop dashboard built with WPF. It provides separate, movable glass-style widgets for a clock, calendar, tasks, focus timer, water tracking, weather, notes, countdowns, and a local photo.

![Glass Desk running on Windows](docs/screenshots/glass-desk-desktop.png)

## Privacy at a glance

- No account, advertising, analytics, telemetry, or API key is used.
- Notes, tasks, preferences, approximate weather location, and the selected photo path remain on the computer.
- Runtime data is stored in `%LOCALAPPDATA%\GlassDesk\glass-settings.json`.
- Weather and city search contact the Open-Meteo services over HTTPS. See [PRIVACY.md](PRIVACY.md) for the exact behavior.
- Glass Desk reads a photo only after the user selects it. It does not upload the photo.

## Requirements

- Windows 10 or newer
- .NET 10 SDK for building from source

## Build

```powershell
dotnet build .\src\GlassDesk\GlassDesk.csproj -c Release
```

The build output is placed under `src\GlassDesk\bin\Release\net10.0-windows\`.

## Test

The built-in smoke test exercises rendering, persistence, layout, weather parsing, local photo rendering, tasks, the focus timer, and preferences without contacting the weather service.

```powershell
dotnet run --project .\src\GlassDesk\GlassDesk.csproj -c Release -- --self-test
```

The test writes its result under `%TEMP%\GlassDesk.Tests\`.

## Run

```powershell
dotnet run --project .\src\GlassDesk\GlassDesk.csproj -c Release
```

Right-click a widget to open its menu and customize the dashboard.

## Contributing

Please open an issue before making a large change. Do not commit personal settings, generated binaries, certificates, private photos, or secrets. Security reports should follow [SECURITY.md](SECURITY.md).

Every push and pull request is compiled on a clean Windows runner. CodeQL also scans the C# source on changes and weekly.

## License

[MIT](LICENSE)
