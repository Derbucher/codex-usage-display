# Codex Usage Display

A compact floating Windows usage badge for Codex. It shows the current 5 hour and 7 day usage windows, can be dragged around the desktop, and includes a small color editor.

## Requirements

- Windows
- .NET 8 SDK for building from source
- Codex Desktop signed in on the same Windows account

The app reads your local Codex OAuth usage source. It does not include, commit, or share anyone's auth token.

## Run

```powershell
powershell -ExecutionPolicy Bypass -File .\UsageDisplayOverlay\toggle-usage-display.ps1
```

Run the same command again to hide the badge.

If the executable is missing, the toggle script builds the app first.

## Controls

- Drag the badge to move it.
- Click `SET` or press `Ctrl+Alt+E` to edit colors.
- Enter colors as `#RRGGBB`, then click `Save`.
- `Ctrl+Alt+Q` closes the overlay.

## Color Rules

- Above `25%` remaining, each bar uses its normal color.
- At or below `25%`, both bars use the warning color.
- At or below `10%`, both bars use the critical color.
- Colors are saved locally in `display-settings.json` next to the executable.

## Build

```powershell
dotnet build .\UsageDisplayOverlay\UsageDisplayOverlay.csproj
```

## Publish A Release Build

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish-win-x64.ps1
```

The script writes a portable release folder under `artifacts\publish\win-x64`.

## Optional Codex Skill

This repo is also shaped as a Codex plugin. If installed as a local/plugin repo, the included `usage` skill can toggle the same overlay from Codex.

## Troubleshooting

- If the badge shows `--`, make sure Codex Desktop is signed in and restart the overlay.
- If PowerShell blocks the script, run it with `-ExecutionPolicy Bypass` as shown above.
- If the app does not update immediately, wait for the next 60 second usage refresh.
- If the app cannot build, install the .NET 8 SDK and rerun the toggle command.
