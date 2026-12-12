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
- **Flexible viewing** — Resize the window, pinch to zoom, or use Ctrl+Plus, Ctrl+Minus, and Ctrl+0 to zoom in, zoom out, and reset. Switch between desktop and mobile presentation in Settings.
- **Launch with Windows** — Optionally make ChatGPT available as soon as you sign in.
- **Minimize to the tray** — Keep ChatGPT running quietly in the notification area, with quick actions to restore it, open settings, or exit.
- **Lower background activity** — The embedded browser can suspend work while the window is minimized.
- **GPU troubleshooting fallback** — Hardware acceleration stays enabled for the best experience, with an opt-out for display-driver or rendering problems.

### Take control of downloads

- Choose a default download folder or ask where to save each file.
- Track progress in the download manager. After the first download, use the Downloads button in the title bar to reopen it, including while a transfer is paused.
- Pause, resume, cancel, open, or reveal downloaded files.
- Optionally reveal its folder when the download finishes. Files are never auto-executed.

### Built with sensible boundaries

- Only real ChatGPT and OpenAI HTTPS origins can navigate the in-app top-level page. Lookalike domains and non-web protocols are blocked.
- Pages with certificate errors are blocked.
- App data is kept in your per-user Windows Local AppData profile.
- Password saving and autofill are off by default. If enabled, WebView2 owns that storage; the app never receives password values.
- Sensitive browser permissions are never auto-approved, and unneeded permissions are denied.
- Host objects, web messaging, developer tools, browser script dialogs, basic-auth prompts, and OS protocol launches are disabled.
- Clear cached files or all browsing data whenever you want.
- Optionally clear cookies, site storage, cache, history, and saved permissions every time the app exits.
- Set a cache limit and periodic cleanup interval for long-running installs.

See [SECURITY.md](SECURITY.md) for the complete authentication, cookie, storage, threat-model, and release-security details.

## Made for Windows

ChatGPT Desktop is designed for 64-bit Windows. Sign in with your existing ChatGPT account and use the service just as you would on the web, with a desktop-focused layer around it.

> [!NOTE]
> This is an independent, unofficial desktop client. It is not affiliated with, endorsed by, or sponsored by OpenAI. ChatGPT and OpenAI are trademarks of OpenAI.

## Download

Download the Windows x64 executable from the [latest GitHub release](https://github.com/jspann21/ChatGPT-Desktop/releases/latest). It includes .NET and uses the [Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/#download). If the app reports a missing or outdated runtime, install the Evergreen Runtime and reopen the app.
