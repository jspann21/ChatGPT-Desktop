# Changelog

## [1.1.0] - 2026-12-12

### Settings are easier to find and use

- Press **Ctrl+,** to open Settings. Preferences are grouped under General, Page and zoom, Downloads, Privacy, and Storage. The footer shows pending edits, and invalid values come with an explanation next to the field.
- See how much disk space the browser cache is using, when it was last checked, and what clearing it will remove.
- Set page zoom directly in Settings, switch between desktop and mobile views, and toggle the browser right-click menu without reloading the page.

### Downloads are easier to manage

- Open **Downloads** any time with **Ctrl+J**, the title-bar download button, or the system tray menu. Each file shows its status and has its own controls to pause, resume, cancel, open, or show it in File Explorer.
- **Save link as** keeps the filename and folder you choose. Automatic downloads give duplicate filenames a number, and **Use Downloads** restores your Windows Downloads folder.
- **Clear finished** removes entries from the list while keeping files on disk. Closing the Downloads window keeps transfers available. The app asks before you close the main window with active or paused downloads.
- Fixed an issue where an older entry could open a newer file that reused the same save location.

### Window, keyboard, and privacy fixes

- Open multiple app windows, resize them from the edges and corners, and recover window placement after disconnecting a display. The title bar stays usable while the page loads.
- Use **Ctrl+Tab** to move through Settings and **Ctrl+Plus**, **Ctrl+Minus**, and **Ctrl+0** to zoom in, zoom out, or reset. Settings has clearer focus indicators and screen reader labels.
- Changes saved in one window preserve unrelated edits from other windows. Closing or restarting waits for any browsing-data cleanup already in progress.

### Download for Windows

Download `ChatGPT-Desktop-1.1.0-win-x64.exe` from Assets below. The app includes .NET and uses the [Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/#download).

[View all changes since 1.0.1](https://github.com/jspann21/ChatGPT-Desktop/compare/v1.0.1...v1.1.0)

## [1.0.1] - 2026-07-22

### Changed

- Reduced the Windows executable size to improve first-launch startup after downloading.

### Fixed

- Prevented the application from crashing when the downloads window opens after choosing where to save a file.
- Added automatic recovery from transient ChatGPT gateway errors during startup.
- Improved settings persistence and migration, including safer handling of settings files and directories.

[1.0.1]: https://github.com/jspann21/ChatGPT-Desktop/compare/v1.0.0...v1.0.1
