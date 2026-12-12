# Changelog

## Unreleased

### Changed

- Settings now groups controls under General, Page and zoom, Downloads, Privacy and Storage. Ctrl+, opens Settings. The footer shows pending changes, and invalid fields explain how to fix them.
- Storage shows the disk cache size and the last automatic check. The Privacy page explains how closing one window affects the shared sign-in.
- Ctrl+J, the title bar and the tray menu open Downloads even before the first transfer. Each file has its own progress, actions, destination and interruption details.

### Fixed

- Saving preferences in one window preserves unrelated changes from other windows. Failed saves leave the running settings intact.
- Ctrl+Tab and Ctrl+Shift+Tab move between Settings pages without crashing the app. The selected page's controls are available to screen readers.
- Closing or restarting waits for pending browser data removal. Clearing all data reloads the current page and removes finished entries from its download list.
- Automatic downloads avoid names already in use by another window. Invalid saved folders trigger a prompt, and long filenames retain complete Unicode characters.
- Save link as keeps the chosen filename and destination. The default folder follows Windows Downloads on a new profile. Settings rejects reserved folder names and paths blocked by files.
- Closing Downloads preserves paused transfers. Closing the main window asks before stopping active or paused downloads and handles repeated close requests safely.
- Keyboard zoom works with Ctrl+Plus, Ctrl+Minus, and Ctrl+0. Restoring a minimized window resumes browser activity.
- The right-click menu turns on or off as soon as you save the preference, without reloading the page.
- Window controls stay available during startup. A delayed retry can no longer interrupt a newer page load.
- The app brings clipped windows back into view after display changes and fits dialogs to smaller screens. Settings controls have screen reader labels and icons have a Windows 10 fallback.
- Periodic cache checks measure the browser's disk cache and retry after failures.
- Locked restores use the SDK recorded in `global.json`. The Windows file version now follows the release version.

## [1.0.1] - 2026-07-22

### Changed

- Reduced the Windows executable size to improve first-launch startup after downloading.

### Fixed

- Prevented the application from crashing when the downloads window opens after choosing where to save a file.
- Added automatic recovery from transient ChatGPT gateway errors during startup.
- Improved settings persistence and migration, including safer handling of settings files and directories.

[1.0.1]: https://github.com/jspann21/ChatGPT-Desktop/compare/v1.0.0...v1.0.1
