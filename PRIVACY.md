# Privacy

Glass Desk is designed to work without an account or telemetry.

## Data stored locally

The following may be stored in `%LOCALAPPDATA%\GlassDesk\glass-settings.json`:

- Widget layout and appearance preferences
- Notes, tasks, countdowns, timer preferences, and water-tracking history
- The selected city, latitude, and longitude used for weather
- The local path of a user-selected photo

This file is not encrypted. Anyone or any program with access to the Windows user account may be able to read it. Avoid putting highly sensitive information in dashboard notes or tasks.

## Network requests

When weather is enabled, Glass Desk sends latitude and longitude to `api.open-meteo.com` to retrieve a forecast. Searching for a city sends the entered search text to `geocoding-api.open-meteo.com`. Both requests use HTTPS.

Glass Desk does not upload the selected photo, notes, tasks, water history, or other dashboard content.

## Removing local data

Close Glass Desk and delete `%LOCALAPPDATA%\GlassDesk` to remove its stored settings and dashboard content.
