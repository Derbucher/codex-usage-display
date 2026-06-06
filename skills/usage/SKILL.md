---
name: usage
description: Show or hide the floating Codex usage display overlay.
---

# Usage Display Toggle

Use this skill when the user invokes `$usage`, `/usage`, or asks to show or hide the Codex usage display.

Resolve the repo root from this skill file path:

- Start at this `SKILL.md`.
- Go up three folders: `usage` -> `skills` -> repo root.
- Run the repo-local toggle script:

```powershell
powershell -ExecutionPolicy Bypass -File "<repo-root>\UsageDisplayOverlay\toggle-usage-display.ps1"
```

The script toggles the display:

- If the usage badge is hidden, it starts the Windows overlay.
- If the usage badge is visible, it stops the Windows overlay.

After running it, report whether the command said the display was shown or hidden.
