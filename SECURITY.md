# Security model

This repository contains a Windows WebView2 client. It does not contain an application backend, an authentication server, an API proxy, or a password database. The in-app browser connects directly to ChatGPT over HTTPS.

## Authentication and passwords

- Sign-in is rendered and processed by `https://chatgpt.com` and trusted OpenAI HTTPS origins inside Microsoft Edge WebView2.
- This app does not intercept form fields, inject scripts, receive web messages, expose host objects, log credentials, or send credentials to a developer-controlled service.
- The ChatGPT service, not this app, validates the account password and controls MFA, account recovery, token issuance, and server-side session invalidation.
- WebView2 password autosave and general autofill are disabled by default. WebView2 owns the stored data. Turning off **Offer to save passwords** stops new prompts. [Previously saved passwords can still be suggested](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2settings.ispasswordautosaveenabled).

## Cookies, cache, and browsing data

WebView2 stores its profile beneath:

`%LOCALAPPDATA%\ChatGPTDesktop.WebView2`

That profile can contain cookies/session tokens, DOM storage, IndexedDB, service workers, permission decisions, browsing/download history, cache entries, and optional WebView2 password/autofill data. Microsoft documents these contents in [Manage user data folders](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/user-data-folder).

Application preferences and window placement are separate JSON files beneath:

`%LOCALAPPDATA%\ChatGPTDesktop`

These JSON files contain UI preferences and paths, not ChatGPT passwords, cookies, conversation content, or API keys. Writes are size-limited and atomic to reduce corruption risk.

The app gives the current user, `SYSTEM`, and local administrators access to these two directories and removes inherited access for other identities. It rejects symbolic links and junctions at the directory roots. Each app window runs in a separate process. Windows under the same Windows account share the WebView2 profile, sign-in, and saved preferences. Clearing browsing data affects the shared profile. Do not move these directories to a shared or network folder.

Settings distinguishes three cleanup actions.

- **Storage → Clear cache** removes the disk cache and CacheStorage immediately while keeping cookies. The automatic threshold applies only to the disk cache.
- **Privacy → Clear site data when any main window closes** removes cookies, site storage, service workers, cache, browsing and download history, and saved permission decisions. This can sign you out in other windows. Locally saved passwords and form details remain.
- **Privacy → Clear all browsing data** asks for confirmation and clears the shared WebView2 profile, including local passwords and autofill data. It reloads the current window and removes finished entries from its Downloads list. Downloaded files and active transfers stay in place. Other windows may still display previously loaded chats until refreshed or closed.

## Native/web trust boundary

The client follows Microsoft's [WebView2 security guidance](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security):

- Top-level in-app navigation is limited to HTTPS on `chatgpt.com`, `openai.com`, or a true subdomain boundary of either domain, on the standard HTTPS port.
- Lookalikes such as `evilchatgpt.com` and `chatgpt.com.example.org` are rejected.
- TLS certificate errors fail closed.
- Plaintext HTTP top-level navigation and subresources are blocked.
- Only user-initiated, standard-port HTTPS popup links may be handed to the system browser.
- `file:`, `javascript:`, `data:`, `mailto:`, custom OS URI schemes, HTTP, and basic/digest/NTLM authentication prompts are not launched by the native host.
- Host objects, web-to-native messages, DevTools, browser accelerator keys, and JavaScript alert/prompt dialogs are disabled.
- Microphone, camera, notification, and clipboard-read requests from trusted origins use the normal browser prompt. They are not silently approved. Other permission kinds and all untrusted-origin requests are denied.
- File downloads ask for a destination by default. Automatic saves use sanitized filenames and avoid existing and in-progress paths. Files never auto-open. The app warns before opening potentially executable file types from its Downloads window. WebView2 handles [whole-page saves separately](https://github.com/MicrosoftEdge/WebView2Feedback/issues/4562).
- **Clear finished** only affects the current window's in-memory list. WebView2 keeps separate browser download history until it is cleared.

The embedded page still loads the network resources that the ChatGPT website itself requires. The app does not act as a network firewall or inspect end-to-end account traffic.

## Dependency and runtime security

- The project targets .NET 10 LTS.
- It uses the current WebView2 SDK selected during this audit and the Evergreen WebView2 Runtime, whose browser engine updates independently.
- NuGet audit is enabled for direct and transitive dependencies.
- NuGet lock files pin the resolved dependency graph. The release workflow uses the SDK in `global.json` because the SDK selects the single-file linker package. Update the SDK pin and regenerate both lock files together when upgrading .NET.
- Security-policy regression tests cover trusted-domain boundaries, unsafe schemes, download filename handling, and executable-file detection.

## What this does not guarantee

No desktop client can be made impossible to hack. These controls substantially reduce the app-specific attack surface, but they cannot protect against:

- malware or an administrator already running under the same Windows account;
- compromise of the ChatGPT/OpenAI service or a trusted origin;
- an unpatched Windows or WebView2 Runtime;
- a maliciously modified or unsigned build;
- screen capture, keylogging, memory inspection, or physical access to an unlocked device;
- account takeover through phishing, password reuse, stolen recovery channels, or missing MFA.

The [release workflow](.github/workflows/release.yml) publishes an executable and its SHA-256 checksum for tagged builds. It does not sign the executable. You can [check the file's contents](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/get-filehash) against the checksum. Publisher identity requires a separate check.

For an [Authenticode-signed release](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/authenticode), use a protected code-signing certificate. `scripts\Sign-Release.ps1` signs and timestamps the executable with a supplied certificate thumbprint. `scripts\Verify-Release.ps1` rejects an invalid signature and reports the signer and SHA-256 hash. Generate the published checksum after signing.

## Verification

Install the exact SDK listed in `global.json`. Restoring the test project also restores its application project reference.

```powershell
dotnet restore tests\ChatGPTDesktop.SecurityTests\ChatGPTDesktop.SecurityTests.csproj --locked-mode
dotnet build ChatGPTDesktop.csproj -c Release --no-restore
dotnet test tests\ChatGPTDesktop.SecurityTests\ChatGPTDesktop.SecurityTests.csproj -c Release --no-restore
dotnet package list --project ChatGPTDesktop.csproj --vulnerable --include-transitive --no-restore
```
