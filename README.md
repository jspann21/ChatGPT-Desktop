<p align="center">
  <img src="logo.ico" width="96" height="96" alt="ChatGPT Desktop icon">
</p>

<h1 align="center">ChatGPT Desktop for Windows</h1>

<p align="center">
  A focused, native-feeling home for ChatGPT—built to stay close, remember your workspace, and keep everyday desktop tasks out of the way.
</p>

## ChatGPT, without the browser clutter

ChatGPT Desktop gives ChatGPT its own streamlined Windows window. It keeps your session available between launches, restores the way you arranged it, and adds practical desktop controls for downloads, window behavior, storage, and privacy.

### Stay focused

- **Dedicated app window** — Keep ChatGPT separate from tabs, bookmarks, and browser chrome.
- **Always-on-top pin** — Float ChatGPT over notes, documents, code, or any other work when you need a persistent copilot.
- **Workspace memory** — Window size, position, zoom, and pin state are restored the next time you open the app.
- **Dark native shell** — A compact Windows interface keeps attention on the conversation.

### Keep your flow moving

- **Persistent sign-in** — Use the same ChatGPT session across launches.
- **Settings** — Press **Ctrl+,** or use the title-bar gear. Move between categories with Ctrl+Tab and Ctrl+Shift+Tab. Choose **Save changes** to apply edits, or Esc to discard them.
- **Page and zoom** — Choose the desktop or mobile site, configure the right-click menu, and set page zoom from 50% to 300%. Use Ctrl+Plus, Ctrl+Minus, Ctrl+0 or Ctrl with the mouse wheel. Pinching magnifies the page temporarily.
- **Launch with Windows** — Optionally make ChatGPT available as soon as you sign in.
- **Minimize to the tray** — Double-click the tray icon to restore the window. Right-click it to open Settings or Downloads, or to exit.
- **Lower background activity** — The embedded browser can suspend work while the window is minimized.
- **GPU troubleshooting fallback** — Hardware acceleration stays enabled for the best experience, with an opt-out for display-driver or rendering problems.

### Take control of downloads

- Open **Downloads** at any time with **Ctrl+J** or the title-bar arrow. The gear in the Downloads window goes straight to the save preferences.
- By default the app asks where to save each file. Choose **Use Downloads** to restore the Windows Downloads folder. Turn off **Ask where to save each file** for automatic saves with numbered names for duplicates.
- **Save link as** lets you pick a name and folder even when automatic saving is on. Saving an entire webpage uses the browser's own format options and progress panel.
- Each file has its own status and actions. Pause, resume or cancel transfers, then open a completed file or show it in File Explorer. You can also reveal completed files automatically. The app never opens them automatically.
- **Clear finished** removes entries from this window's list and leaves the files on disk. Closing Downloads hides the list. Closing the main window asks before stopping active or paused transfers.

### Built with sensible boundaries

- Only real ChatGPT and OpenAI HTTPS origins can navigate the in-app top-level page. Lookalike domains and non-web protocols are blocked.
- Pages with certificate errors are blocked.
- App data is kept in your per-user Windows Local AppData profile.
- Password saving and autofill are off by default. WebView2 manages saved information. Turning off password prompts leaves existing password suggestions available.
- Sensitive browser permissions are never auto-approved, and unneeded permissions are denied.
- Host objects, web messaging, developer tools, browser script dialogs, basic-auth prompts, and OS protocol launches are disabled.
- **Storage** shows the disk cache size and last automatic check. The app checks every 30 days by default and clears the disk cache when it exceeds 512 MB. Adjust both values or use **Clear cache** immediately.
- **Privacy** controls the shared browser profile. Clear site data when any main window closes, or use **Clear data…** to also remove locally saved passwords and form details. Other windows can lose their sign-in. Downloaded files and chats in your account stay in place.

See [SECURITY.md](SECURITY.md) for the complete authentication, cookie, storage, threat-model, and release-security details.

## Made for Windows

ChatGPT Desktop is designed for 64-bit Windows. Sign in with your existing ChatGPT account and use the service just as you would on the web, with a desktop-focused layer around it.

> [!NOTE]
> This is an independent, unofficial desktop client. It is not affiliated with, endorsed by, or sponsored by OpenAI. ChatGPT and OpenAI are trademarks of OpenAI.

## Download

Download the Windows x64 executable from the [latest GitHub release](https://github.com/jspann21/ChatGPT-Desktop/releases/latest). It includes .NET and uses the [Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/#download). If the app reports a missing or outdated runtime, install the Evergreen Runtime and reopen the app.
