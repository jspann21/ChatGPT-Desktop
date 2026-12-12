using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;
using Microsoft.Web.WebView2.Core;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading;
using System.Windows.Media.Animation;
using System.Windows.Interop;
using Key = System.Windows.Input.Key;
using ModifierKeys = System.Windows.Input.ModifierKeys;

namespace ChatGPTDesktop;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001",
	Justification = "WPF owns the window lifetime. OnClosed releases resources after any asynchronous profile cleanup.")]
public partial class MainWindow : Window
{
	private const string ChatGptUrl = "https://chatgpt.com/";
	private const string PersistentDataFolderName = "ChatGPTDesktop.WebView2";
	private const int MinimumSplashDurationMilliseconds = 350;
	private const CoreWebView2BrowsingDataKinds ExitBrowsingDataKinds =
		CoreWebView2BrowsingDataKinds.Cookies |
		CoreWebView2BrowsingDataKinds.AllDomStorage |
		CoreWebView2BrowsingDataKinds.DiskCache |
		CoreWebView2BrowsingDataKinds.BrowsingHistory |
		CoreWebView2BrowsingDataKinds.DownloadHistory |
		CoreWebView2BrowsingDataKinds.Settings |
		CoreWebView2BrowsingDataKinds.ServiceWorkers;
	private AppSettings _appSettings = AppSettings.Load();
	private bool _zoomSavePending;
	private bool _handlesContextMenus;
	private bool _fileContextMenu;
	private DownloadDestination? _pendingSaveAs;
	private readonly System.Windows.Threading.DispatcherTimer _saveAsTimer = new() { Interval = TimeSpan.FromSeconds(30) };
	private string? _desktopUserAgent;
	private DownloadManager? _downloadManager;
	private NotifyIcon? _trayIcon;
	private System.Drawing.Icon? _trayIconImage;
	private bool _isHiddenToTray;
	private bool _hasShownTrayTip;
	private WindowState _lastVisibleWindowState = WindowState.Normal;
	private Rect _lastNormalBounds = Rect.Empty;
	private Task? _webViewInitialization;
	private EventWaitHandle? _sessionHardwareAcceleration;
	internal bool HardwareRestartRequired =>
		_sessionHardwareAcceleration != null && _sessionHardwareAcceleration.WaitOne(0) != _appSettings.HardwareAccelerationEnabled;
	private bool _closing;
	private bool _confirmingClose;
	private bool _exitCleanupPending;
	private bool _restartRequested;
	private bool _checkingCache;
	private readonly SemaphoreSlim _profileCleanup = new(1, 1);
	private bool _didShowAfterInit;
	private int _startupNavigationRetryCount;
	private ulong? _currentNavigationId;
	private readonly Stopwatch _startupStopwatch = new();
	private readonly System.Windows.Threading.DispatcherTimer _zoomSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
	private readonly System.Windows.Threading.DispatcherTimer _windowSettingsSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
	private readonly System.Windows.Threading.DispatcherTimer _cacheTimer = new() { Interval = TimeSpan.FromHours(1) };

	public MainWindow(WindowSettings? savedSettings = null)
	{
		InitializeComponent();
		ApplyInitialWindowPlacement(savedSettings);
		ApplyResizeMode();

		Loaded += MainWindow_Loaded;
		Closing += MainWindow_Closing;
		SourceInitialized += MainWindow_SourceInitialized;
		StateChanged += MainWindow_StateChanged;
		LocationChanged += MainWindow_BoundsChanged;
		SizeChanged += MainWindow_BoundsChanged;
		_cacheTimer.Tick += (_, _) => _ = MaybeRunPeriodicCleanupAsync();
		_saveAsTimer.Tick += (_, _) => ClearPendingSaveAs();
		_zoomSaveTimer.Tick += (_, __) =>
		{
			_zoomSaveTimer.Stop();
			SaveZoomFactor();
		};
		_windowSettingsSaveTimer.Tick += (_, __) =>
		{
			_windowSettingsSaveTimer.Stop();
			SaveWindowSettings();
		};
	}

	private void ApplyInitialWindowPlacement(WindowSettings? savedSettings)
	{
		if (savedSettings == null)
		{
			WindowSettings.FitToWorkArea(this);
			WindowStartupLocation = WindowStartupLocation.CenterScreen;
			return;
		}

		Left = savedSettings.Left;
		Top = savedSettings.Top;
		Width = savedSettings.Width;
		Height = savedSettings.Height;
		Topmost = savedSettings.IsTopmost;
		PinButton.IsChecked = Topmost;
		_lastNormalBounds = new Rect(Left, Top, Width, Height);
		if (_appSettings.ResizableWindow && savedSettings.WindowState == WindowState.Maximized)
			_lastVisibleWindowState = WindowState.Maximized;
	}

	private async void ShowAppAfterInitSafely()
	{
		if (!Dispatcher.CheckAccess())
		{
			_ = Dispatcher.BeginInvoke(new Action(ShowAppAfterInitSafely));
			return;
		}

		if (_didShowAfterInit) return;
		_didShowAfterInit = true;

		int remainingMilliseconds = MinimumSplashDurationMilliseconds - (int)_startupStopwatch.ElapsedMilliseconds;
		if (remainingMilliseconds > 0)
		{
			await Task.Delay(remainingMilliseconds);
		}

		if (_closing || !IsLoaded) return;

		try
		{
			var animation = new DoubleAnimation(0, TimeSpan.FromMilliseconds(140))
			{
				EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
			};
			animation.Completed += (_, __) => HideStartupOverlay();
			StartupOverlay.BeginAnimation(UIElement.OpacityProperty, animation);
		}
		catch
		{
			HideStartupOverlay();
		}
	}

	private void HideStartupOverlay()
	{
		StartupOverlay.Visibility = Visibility.Collapsed;
		LoadingDotsAnimation.Storyboard.Remove(StartupOverlay);
	}

	private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
	{
		Loaded -= MainWindow_Loaded;
		_startupStopwatch.Restart();
		CaptureNormalBounds();

		// Let WPF render the branded first frame before WebView2 and profile work begin.
		await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
		if (_closing) return;
		try
		{
			await (_webViewInitialization ??= InitializeWebViewAsync());
		}
		catch (Exception ex)
		{
			if (_closing) return;
			System.Windows.MessageBox.Show(
				this,
				GetStartupErrorMessage(ex),
				"ChatGPT Desktop could not start",
				MessageBoxButton.OK,
				MessageBoxImage.Error);
			Close();
			return;
		}
		if (_closing) return;
		_ = UpdateBrowserActivityAsync();
		_cacheTimer.Start();
		_ = MaybeRunPeriodicCleanupAsync();
	}

	private static string GetStartupErrorMessage(Exception error) => error switch
	{
		WebView2RuntimeNotFoundException or NotImplementedException =>
			"Install or update the Microsoft Edge WebView2 Evergreen Runtime, then reopen ChatGPT Desktop.",
		UnauthorizedAccessException =>
			"Windows denied access during browser setup. Check that your account can write to its Local AppData folder.",
		_ => $"The secure browser could not start (0x{error.HResult:X8}). Close all ChatGPT Desktop windows and try again."
	};

	private async Task InitializeWebViewAsync()
	{
		string userDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
			PersistentDataFolderName);

		// LocalAppData has a per-Windows-user ACL. Refuse a redirected profile directory so
		// cookies and site data cannot be silently written somewhere else.
		LocalDataSecurity.EnsurePrivateDirectory(userDataFolder);

		var environmentOptions = new CoreWebView2EnvironmentOptions
		{
			// Let separately launched app windows share the browser process and signed-in profile.
			ExclusiveUserDataFolderAccess = false,
			AllowSingleSignOnUsingOSPrimaryAccount = false,
			// Keep scrollable content centered even when the page reserves a scrollbar gutter.
			ScrollBarStyle = CoreWebView2ScrollbarStyle.FluentOverlay,
			EnableTrackingPrevention = true
		};
		// WebViews using one browser process must agree on startup arguments. The first
		// window sets the mode. The named event retains that bit until the last window exits.
		_sessionHardwareAcceleration = new EventWaitHandle(
			_appSettings.HardwareAccelerationEnabled, EventResetMode.ManualReset,
			"ChatGPTDesktop.BrowserHardwareAcceleration",
			new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });
		if (!_sessionHardwareAcceleration.WaitOne(0))
		{
			environmentOptions.AdditionalBrowserArguments = "--disable-gpu";
		}

		CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(
			userDataFolder: userDataFolder,
			options: environmentOptions);
		if (_closing && !_exitCleanupPending) return;
		await WebView.EnsureCoreWebView2Async(env);
		if (_closing) return;

		_desktopUserAgent = WebView.CoreWebView2.Settings.UserAgent;
		WebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
		WebView.CoreWebView2.Settings.AreDevToolsEnabled = false;
		WebView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
		WebView.CoreWebView2.Settings.AreDefaultScriptDialogsEnabled = false;
		WebView.CoreWebView2.Settings.AreHostObjectsAllowed = false;
		WebView.CoreWebView2.Settings.IsWebMessageEnabled = false;

		// Include iframe and worker requests as well as the top-level document.
		WebView.CoreWebView2.AddWebResourceRequestedFilter("http://*",
			CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
		WebView.CoreWebView2.WebResourceRequested += (_, e) =>
		{
			e.Response = env.CreateWebResourceResponse(
				Stream.Null,
				403,
				"Blocked insecure transport",
				"Content-Type: text/plain\r\nCache-Control: no-store");
		};
		
		AttachContextMenu();
		ApplyBrowserPreferences(_appSettings.UserAgent == UserAgentMode.Mobile);

		// A cold launch can occasionally be redirected to the root of an internal
		// gateway, which returns a terminal 404. Do not reveal that page as a
		// successful startup; retry from the public entry point instead.
		WebView.CoreWebView2.NavigationCompleted += CoreWebView2_NavigationCompleted;

		// Permission requests are origin-checked and shown to the user; nothing is auto-approved.
		WebView.CoreWebView2.PermissionRequested += CoreWebView2_PermissionRequested;

		// Main-frame navigation fails closed. Only exact OpenAI/ChatGPT domains and their
		// real subdomains are allowed in-app; same-window external redirects are blocked.
		WebView.CoreWebView2.NavigationStarting += (s, e) =>
		{
			if (_closing || !WebSecurityPolicy.IsTrustedHttpsUri(e.Uri))
			{
				e.Cancel = true;
				return;
			}

			// The error page's Refresh button reloads its current gateway URL. Turn
			// that explicit retry into a fresh navigation to chatgpt.com.
			if (e.NavigationKind == CoreWebView2NavigationKind.Reload &&
				StartupNavigationRecoveryPolicy.IsTransientGatewayRoot(e.Uri))
			{
				e.Cancel = true;
				_startupNavigationRetryCount = 0;
				_currentNavigationId = null;
				_ = Dispatcher.InvokeAsync(() =>
				{
					if (_currentNavigationId == null) NavigateToChatGpt(bypassCache: true);
				});
				return;
			}

			// A redirect keeps its navigation ID. A different ID supersedes any
			// scheduled retry immediately, even if the new page takes a while to load.
			_currentNavigationId = e.NavigationId;
			if (e.IsUserInitiated && !e.IsRedirected) _startupNavigationRetryCount = 0;
		};

		// Block sites with TLS errors
		WebView.CoreWebView2.ServerCertificateErrorDetected += (s, e) =>
		{
			e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
		};

		// Custom OS protocol handlers can execute privileged native applications. Never launch them.
		WebView.CoreWebView2.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
		WebView.CoreWebView2.BasicAuthenticationRequested += (_, e) => e.Cancel = true;

		// User-clicked HTTPS links may open in the system browser. Popups, HTTP, file URLs,
		// script URLs, and custom schemes are blocked.
		WebView.CoreWebView2.NewWindowRequested += (s, e) =>
		{
			e.Handled = true;
			if (e.IsUserInitiated && WebSecurityPolicy.TryGetSafeExternalHttpsUri(e.Uri, out Uri? safeUri))
			{
				try { using var process = Process.Start(new ProcessStartInfo(safeUri!.AbsoluteUri) { UseShellExecute = true }); } catch { }
			}
		};

		// Explicit file saves from the browser's context menu prompt before DownloadStarting.
		try { WebView.CoreWebView2.SaveAsUIShowing += CoreWebView2_SaveAsUIShowing; }
		catch (NotImplementedException) { /* Older runtimes keep their own Save As UI. */ }
		WebView.CoreWebView2.DownloadStarting += CoreWebView2_DownloadStarting;

		// Apply zoom factor after WebView is initialized
		WebView.ZoomFactor = _appSettings.ZoomFactor;
		
		// Set up zoom factor change handler after initial zoom is set
		WebView.ZoomFactorChanged += (_, _) => ScheduleZoomSave();
		
		NavigateToChatGpt(bypassCache: false);
	}

	private static string CreateMobileUserAgent(string browserVersion)
	{
		string version = new(browserVersion.TakeWhile(character => char.IsDigit(character) || character == '.').ToArray());
		if (string.IsNullOrWhiteSpace(version)) version = "1.0.0.0";
		return $"Mozilla/5.0 (Linux; Android 16; Mobile) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/{version} Mobile Safari/537.36 EdgA/{version}";
	}

	protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
	{
		base.OnPreviewKeyDown(e);
		if (e.Handled || _closing) return;

		var modifiers = e.KeyboardDevice.Modifiers;
		if (modifiers == ModifierKeys.Control && e.Key is Key.J or Key.OemComma)
		{
			// Let the WebView2 key callback unwind before opening an owned window.
			e.Handled = true;
			bool downloads = e.Key == Key.J;
			if (!e.IsRepeat) _ = Dispatcher.InvokeAsync(() =>
			{
				if (_closing || !IsEnabled) return;
				if (downloads) ShowDownloadManager();
				else ShowSettingsWindow();
			});
			return;
		}

		// Keep browser accelerators disabled. WebView2 forwards shortcut keys to WPF.
		if (!_appSettings.KeyboardZoomEnabled) return;
		if (modifiers != ModifierKeys.Control &&
			!(modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.OemPlus)) return;

		int? direction = e.Key switch
		{
			Key.OemPlus or Key.Add => 1,
			Key.OemMinus or Key.Subtract => -1,
			Key.D0 or Key.NumPad0 => 0,
			_ => null
		};
		if (direction is not int step) return;

		e.Handled = true;
		_ = Dispatcher.InvokeAsync(() => ChangeZoom(step));
	}

	private void ChangeZoom(int direction)
	{
		if (_closing || WebView.CoreWebView2 == null) return;
		WebView.ZoomFactor = direction == 0 ? 1.0 :
			AppSettings.ClampZoom(WebView.ZoomFactor + direction * _appSettings.ZoomStep);
		// Host-initiated updates do not reliably raise ZoomFactorChanged.
		ScheduleZoomSave();
	}

	private void ScheduleZoomSave()
	{
		if (_closing) return;
		_zoomSavePending = true;
		_zoomSaveTimer.Stop();
		_zoomSaveTimer.Start();
	}

	private void SaveZoomFactor()
	{
		if (!_zoomSavePending) return;
		try
		{
			double zoomFactor = AppSettings.ClampZoom(WebView.ZoomFactor);
			// User-driven WebView2 zoom is page-specific. Applying the same value from the
			// host promotes it to the default used across navigation as well as restarts.
			WebView.ZoomFactor = zoomFactor;
			if (AppSettings.Update(settings => settings.ZoomFactor = zoomFactor) != null)
			{
				_appSettings.ZoomFactor = zoomFactor;
				_zoomSavePending = false;
			}
		}
		catch { }
	}

	private void AttachContextMenu()
	{
		var env = WebView.CoreWebView2.Environment;
		try
		{
			// WebView2 limits the number of live custom items per environment.
			var zoomIn = env.CreateContextMenuItem("Zoom in", null, CoreWebView2ContextMenuItemKind.Command);
			var zoomOut = env.CreateContextMenuItem("Zoom out", null, CoreWebView2ContextMenuItemKind.Command);
			var reset = env.CreateContextMenuItem("Reset zoom", null, CoreWebView2ContextMenuItemKind.Command);
			var separator = env.CreateContextMenuItem(string.Empty, null, CoreWebView2ContextMenuItemKind.Separator);
			zoomIn.CustomItemSelected += (_, _) => ChangeZoom(1);
			zoomOut.CustomItemSelected += (_, _) => ChangeZoom(-1);
			reset.CustomItemSelected += (_, _) => ChangeZoom(0);

			WebView.CoreWebView2.ContextMenuRequested += (_, e) =>
			{
				_fileContextMenu = e.ContextMenuTarget.HasLinkUri || e.ContextMenuTarget.HasSourceUri;
				if (_closing || !_appSettings.DefaultContextMenuEnabled)
				{
					e.Handled = true;
					return;
				}
				if (!_appSettings.CustomZoomMenuEnabled) return;
				try
				{
					if (e.MenuItems.Count > 0) e.MenuItems.Insert(0, separator);
					e.MenuItems.Insert(0, reset);
					e.MenuItems.Insert(0, zoomOut);
					e.MenuItems.Insert(0, zoomIn);
				}
				catch (COMException) { /* The browser dismissed the menu. */ }
			};
			_handlesContextMenus = true;
		}
		catch (Exception ex) when (ex is NotImplementedException or COMException)
		{
			// An unavailable custom menu should not prevent browser startup.
		}
	}

	private async void CoreWebView2_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
	{
		ulong navigationId = e.NavigationId;
		if (_closing || _currentNavigationId != navigationId) return;
		string? source = WebView.CoreWebView2?.Source;
		if (StartupNavigationRecoveryPolicy.ShouldAutomaticallyRetry(source, e.HttpStatusCode) &&
			_startupNavigationRetryCount < StartupNavigationRecoveryPolicy.MaximumAutomaticRetries)
		{
			int retryNumber = ++_startupNavigationRetryCount;
			await Task.Delay(StartupNavigationRecoveryPolicy.GetRetryDelay(retryNumber));
			if (!_closing && IsLoaded && _currentNavigationId == navigationId)
				NavigateToChatGpt(bypassCache: true);
			return;
		}

		_startupNavigationRetryCount = 0;
		ShowAppAfterInitSafely();
	}

	private void NavigateToChatGpt(bool bypassCache)
	{
		if (_closing || WebView.CoreWebView2 == null) return;

		if (!bypassCache)
		{
			WebView.CoreWebView2.Navigate(ChatGptUrl);
			return;
		}

		CoreWebView2WebResourceRequest request = WebView.CoreWebView2.Environment.CreateWebResourceRequest(
			ChatGptUrl,
			"GET",
			Stream.Null,
			"Cache-Control: no-cache\r\nPragma: no-cache");
		WebView.CoreWebView2.NavigateWithWebResourceRequest(request);
	}

	private void MainWindow_BoundsChanged(object? sender, EventArgs e)
	{
		if (_closing || WindowState != WindowState.Normal || _isHiddenToTray) return;

		CaptureNormalBounds();
		if (!IsLoaded) return;

		_windowSettingsSaveTimer.Stop();
		_windowSettingsSaveTimer.Start();
	}

	private void CaptureNormalBounds()
	{
		if (WindowState != WindowState.Normal || _isHiddenToTray) return;

		double width = ActualWidth > 0 ? ActualWidth : Width;
		double height = ActualHeight > 0 ? ActualHeight : Height;
		if (!WindowSettings.IsValidSize(width, height)) return;
		if (!double.IsFinite(Left) || !double.IsFinite(Top)) return;

		_lastNormalBounds = new Rect(Left, Top, width, height);
	}

	private void SaveWindowSettings()
	{
		if (_lastNormalBounds.IsEmpty) CaptureNormalBounds();
		if (_lastNormalBounds.IsEmpty) return;

		WindowState state = WindowState;
		if (_isHiddenToTray || state == WindowState.Minimized)
		{
			state = _lastVisibleWindowState == WindowState.Maximized
				? WindowState.Maximized
				: WindowState.Normal;
		}

		WindowSettings.Save(new WindowSettings
		{
			Left = _lastNormalBounds.Left,
			Top = _lastNormalBounds.Top,
			Width = _lastNormalBounds.Width,
			Height = _lastNormalBounds.Height,
			WindowState = state,
			IsTopmost = Topmost
		});
	}

	private void MainWindow_StateChanged(object? sender, EventArgs e)
	{
		if (_closing) return;
		if (WindowState == WindowState.Minimized)
		{
			if (_appSettings.MinimizeToTray) HideToTray();
		}
		else
		{
			_lastVisibleWindowState = WindowState;
			if (WindowState == WindowState.Normal) CaptureNormalBounds();
			_windowSettingsSaveTimer.Stop();
			_windowSettingsSaveTimer.Start();
		}
		_ = UpdateBrowserActivityAsync();
	}

	private bool ShouldSuspendBrowser =>
		WindowState == WindowState.Minimized && _appSettings.ReduceActivityWhenMinimized;

	private async Task UpdateBrowserActivityAsync()
	{
		if (_closing || WebView.CoreWebView2 is not { } browser) return;
		try
		{
			// Minimizing the native window alone does not hide a WPF control.
			// WebView2 requires an invisible controller before accepting TrySuspendAsync.
			WebView.Visibility = ShouldSuspendBrowser ? Visibility.Hidden : Visibility.Visible;
			if (!ShouldSuspendBrowser)
			{
				if (browser.IsSuspended) browser.Resume();
				return;
			}

			await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
			if (_closing || !ShouldSuspendBrowser) return;
			if (await browser.TrySuspendAsync() && !_closing && !ShouldSuspendBrowser)
				browser.Resume(); // Restored while the suspension was in flight.
		}
		catch (Exception ex) when (ex is InvalidOperationException or COMException or NotImplementedException)
		{
			// Suspension is best effort, including during browser shutdown.
		}
	}

	internal async Task<long> MeasureDiskCacheAsync(long stopAbove, CancellationToken cancellationToken = default)
	{
		if (WebView.CoreWebView2 == null)
			await (_webViewInitialization ??= InitializeWebViewAsync()).WaitAsync(cancellationToken);
		if (_closing || WebView.CoreWebView2 == null) throw new InvalidOperationException("Browser unavailable.");
		// Read the WebView2 profile on the UI thread, then measure only its HTTP cache off-thread.
		string directory = Path.Combine(WebView.CoreWebView2.Profile.ProfilePath, "Cache");
		return await Task.Run(() => BrowserCache.MeasureBytes(directory, stopAbove, cancellationToken), cancellationToken);
	}

	private async Task MaybeRunPeriodicCleanupAsync()
	{
		if (_closing || _checkingCache) return;
		_checkingCache = true;
		try
		{
			var settings = AppSettings.LoadOrDefault(_appSettings);
			if (!BrowserCache.IsCheckDue(settings, DateTime.UtcNow)) return;

			long limitBytes = settings.CacheSizeCapMB * 1024L * 1024L;
			bool overLimit = await MeasureDiskCacheAsync(limitBytes) > limitBytes;
			if (_closing) return;

			// The scan can outlive a settings change or a successful check in another window.
			var latest = AppSettings.LoadOrDefault(_appSettings);
			if (latest.CacheSizeCapMB != settings.CacheSizeCapMB ||
				!BrowserCache.IsCheckDue(latest, DateTime.UtcNow)) return;
			if (overLimit)
				await ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache);

			if (_closing) return;
			var saved = AppSettings.Update(current =>
			{
				if (current.CacheSizeCapMB == settings.CacheSizeCapMB)
					current.LastCleanupUtc = DateTime.UtcNow;
			});
			if (saved != null) _appSettings.LastCleanupUtc = saved.LastCleanupUtc;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
			or COMException or NotImplementedException)
		{
			// Leave the timestamp unchanged so the next tick retries failed checks.
		}
		finally { _checkingCache = false; }
	}

	internal async Task ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds kinds)
	{
		// Do not race manual profile deletion with an automatic cache check or exit.
		await _profileCleanup.WaitAsync();
		try
		{
			// Settings can be opened from the title bar before the first page loads.
			if (WebView.CoreWebView2 == null)
				await (_webViewInitialization ??= InitializeWebViewAsync());
			var browser = WebView.CoreWebView2 ?? throw new InvalidOperationException("Browser unavailable.");
			if (_closing)
			{
				Hide();
				try { browser.Stop(); } catch { }
			}
			await browser.Profile.ClearBrowsingDataAsync(kinds);
			if (kinds == CoreWebView2BrowsingDataKinds.AllProfile && !_closing)
			{
				_downloadManager?.ClearFinishedDownloads();
				ApplyBrowserPreferences(updateUserAgent: false);
				// Deleting cookies does not replace the signed-in document already on screen.
				NavigateToChatGpt(bypassCache: true);
			}
		}
		finally { _profileCleanup.Release(); }
	}

	private void CoreWebView2_PermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
	{
		try
		{
			bool isTrustedOrigin = WebSecurityPolicy.IsTrustedHttpsUri(e.Uri);
			if (isTrustedOrigin &&
				e.PermissionKind is CoreWebView2PermissionKind.Microphone or
					CoreWebView2PermissionKind.Camera or
					CoreWebView2PermissionKind.Notifications or
					CoreWebView2PermissionKind.ClipboardRead)
			{
				e.State = CoreWebView2PermissionState.Default;
				e.SavesInProfile = true;
				return;
			}

			e.State = CoreWebView2PermissionState.Deny;
			e.SavesInProfile = false;
		}
		catch
		{
			e.State = CoreWebView2PermissionState.Deny;
		}
	}

	private string? ChooseDownloadPath(string folder, string suggestedName)
	{
		string extension = Path.GetExtension(suggestedName).TrimStart('.');
		const string allFiles = "All files (*.*)|*.*";
		var dialog = new Microsoft.Win32.SaveFileDialog
		{
			FileName = suggestedName,
			InitialDirectory = Directory.Exists(folder) ? folder : string.Empty,
			Filter = extension.Length is > 0 and <= 12 && extension.All(char.IsAsciiLetterOrDigit)
				? $"{extension.ToUpperInvariant()} file (*.{extension})|*.{extension}|{allFiles}" : allFiles,
			AddExtension = false,
			OverwritePrompt = true,
			RestoreDirectory = true
		};
		return dialog.ShowDialog(this) == true && !_closing ? dialog.FileName : null;
	}

	private void ClearPendingSaveAs()
	{
		_saveAsTimer.Stop();
		_pendingSaveAs?.Dispose();
		_pendingSaveAs = null;
	}

	private void ReportDownloadFailure()
	{
		if (!_closing)
			ActionDialog.Inform(this, "Download canceled",
				"The download could not be saved. Choose a different name or check access to the download folder.");
	}

	private async void CoreWebView2_SaveAsUIShowing(object? sender, CoreWebView2SaveAsUIShowingEventArgs e)
	{
		// Leave whole-page saves (including their HTML format selector) to the browser.
		if (!_fileContextMenu) return;
		_fileContextMenu = false;
		using var deferral = e.GetDeferral();
		await System.Windows.Threading.Dispatcher.Yield();
		DownloadDestination? destination = null;
		try
		{
			string folder = AppSettings.LoadOrDefault(_appSettings).DefaultDownloadFolder;
			string name = WebSecurityPolicy.SanitizeDownloadFileName(e.SaveAsFilePath);
			if (_closing || ChooseDownloadPath(folder, name) is not string path)
			{
				e.Cancel = true;
				return;
			}

			destination = DownloadDestination.Reserve(path, userSelected: true);
			e.SaveAsFilePath = destination.FilePath;
			e.AllowReplace = File.Exists(path); // The owned picker already confirmed replacement.
			e.SuppressDefaultDialog = true;
			// The browser may abandon a save without ever raising DownloadStarting.
			ClearPendingSaveAs();
			_pendingSaveAs = destination;
			_saveAsTimer.Start();
		}
		catch
		{
			destination?.Dispose();
			e.Cancel = true;
			ReportDownloadFailure();
		}
	}

	private async void CoreWebView2_DownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
	{
		e.Handled = true;
		if (_closing)
		{
			e.Cancel = true;
			return;
		}
		using var deferral = e.GetDeferral();
		// Claim only the exact destination chosen for this Save As. Other downloads
		// must still use a sanitized name and the normal prompt or automatic folder.
		DownloadDestination? destination = null;
		if (_pendingSaveAs is { } selected &&
			string.Equals(selected.FilePath, e.ResultFilePath, StringComparison.OrdinalIgnoreCase))
		{
			_saveAsTimer.Stop();
			destination = selected;
			_pendingSaveAs = null;
		}

		// Opening a modal file picker inside a WebView2 callback creates a nested message loop.
		await System.Windows.Threading.Dispatcher.Yield();
		if (_closing)
		{
			destination?.Dispose();
			e.Cancel = true;
			return;
		}

		try
		{
			var op = e.DownloadOperation;
			var settings = AppSettings.LoadOrDefault(_appSettings);
			string folder = settings.DefaultDownloadFolder;
			string suggestedName = WebSecurityPolicy.SanitizeDownloadFileName(e.ResultFilePath);

			if (destination == null && !settings.AskWhereToSaveDownloads)
			{
				try
				{
					Directory.CreateDirectory(folder);
					destination = DownloadDestination.Reserve(Path.Combine(folder, suggestedName), userSelected: false);
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
				{
					// A full, disconnected or inaccessible destination needs a new user choice.
				}
			}
			if (destination == null)
			{
				if (ChooseDownloadPath(folder, suggestedName) is not string path)
				{
					e.Cancel = true;
					return;
				}
				destination = DownloadDestination.Reserve(path, userSelected: true);
			}

			e.ResultFilePath = destination.FilePath;
			ShowDownloadManager().TrackDownload(op, destination, settings.OpenFolderWhenDone);
		}
		catch
		{
			// A download whose destination cannot be validated must not fall back to an unknown path.
			destination?.Dispose();
			e.Cancel = true;
			ReportDownloadFailure();
		}
	}

	private DownloadManager ShowDownloadManager()
	{
		_downloadManager ??= new DownloadManager { Owner = this };
		if (!_downloadManager.IsVisible)
		{
			WindowSettings.FitToWorkArea(_downloadManager);
			_downloadManager.Show();
		}
		if (_downloadManager.WindowState == WindowState.Minimized) _downloadManager.WindowState = WindowState.Normal;
		_downloadManager.Activate();
		return _downloadManager;
	}

	private void DownloadsButton_Click(object sender, RoutedEventArgs e) => ShowDownloadManager();

	private void MinButton_Click(object sender, RoutedEventArgs e)
	{
		WindowState = WindowState.Minimized;
	}

	private void MaximizeRestoreButton_Click(object sender, RoutedEventArgs e)
	{
		WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
	}

	private void HideToTray()
	{
		if (_isHiddenToTray) return;

		_windowSettingsSaveTimer.Stop();
		SaveWindowSettings();
		try
		{
			EnsureTrayIcon();
			if (_trayIcon == null) return;
			_trayIcon.Visible = true;
		}
		catch
		{
			// Keep the minimized taskbar button if the notification area is unavailable.
			return;
		}
		_isHiddenToTray = true;
		ShowInTaskbar = false;
		Hide();

		if (!_hasShownTrayTip)
		{
			_hasShownTrayTip = true;
			_trayIcon.BalloonTipTitle = "ChatGPT Desktop";
			_trayIcon.BalloonTipText = "ChatGPT is still running in the notification area.";
			_trayIcon.ShowBalloonTip(2000);
		}
	}

	private void RestoreFromTray()
	{
		if (_closing) return;
		if (!Dispatcher.CheckAccess())
		{
			Dispatcher.BeginInvoke(new Action(RestoreFromTray));
			return;
		}

		WindowState restoreState = _lastVisibleWindowState;
		_isHiddenToTray = false;
		if (_trayIcon != null) _trayIcon.Visible = false;
		ShowInTaskbar = true;
		Show();
		WindowState = restoreState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
		Activate();
	}

	private void EnsureTrayIcon()
	{
		if (_trayIcon != null) return;

		var menu = new ContextMenuStrip();
		menu.Items.Add("Open ChatGPT", null, (_, __) => Dispatcher.BeginInvoke(new Action(RestoreFromTray)));
		menu.Items.Add("Downloads", null, (_, __) => Dispatcher.BeginInvoke(new Action(() =>
		{
			RestoreFromTray();
			if (!_closing) ShowDownloadManager();
		})));
		menu.Items.Add("Settings", null, (_, __) => Dispatcher.BeginInvoke(new Action(() =>
		{
			RestoreFromTray();
			ShowSettingsWindow();
		})));
		menu.Items.Add(new ToolStripSeparator());
		menu.Items.Add("Exit", null, (_, __) => Dispatcher.BeginInvoke(new Action(Close)));

		_trayIconImage = CreateTrayIcon();
		_trayIcon = new NotifyIcon
		{
			Text = "ChatGPT Desktop",
			Icon = _trayIconImage,
			ContextMenuStrip = menu,
			Visible = false
		};
		_trayIcon.DoubleClick += (_, __) => Dispatcher.BeginInvoke(new Action(RestoreFromTray));
	}

	private static System.Drawing.Icon CreateTrayIcon()
	{
		try
		{
			if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
			{
				using var extracted = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath);
				if (extracted != null) return (System.Drawing.Icon)extracted.Clone();
			}
		}
		catch { }

		return (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
	}

	private void CloseButton_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void PinButton_Click(object sender, RoutedEventArgs e)
	{
		if (sender is ToggleButton toggle)
		{
			Topmost = toggle.IsChecked == true;
			_windowSettingsSaveTimer.Stop();
			_windowSettingsSaveTimer.Start();
		}
	}

	private async void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
	{
		if (_confirmingClose || _closing)
		{
			e.Cancel = _confirmingClose || _exitCleanupPending;
			return;
		}

		bool deferredForDownloads = _downloadManager?.HasActiveDownloads == true;
		if (deferredForDownloads)
		{
			// WPF forbids Show (including restoring from the tray) and a second Close
			// inside Closing. Unwind it before opening a modal dispatcher loop.
			e.Cancel = true;
			_confirmingClose = true;
			await System.Windows.Threading.Dispatcher.Yield();
			if (_isHiddenToTray) RestoreFromTray();
			if (WindowState == WindowState.Minimized) WindowState = _lastVisibleWindowState;
			bool stop = ActionDialog.Ask(this, "Stop downloads and close?",
				"Closing this window will stop its active and paused downloads. You may have to start them again.",
				"Stop and close", "Keep open", destructive: true);
			_confirmingClose = false;
			if (!stop)
			{
				_restartRequested = false;
				ShowDownloadManager();
				return;
			}
		}

		_closing = true;
		_currentNavigationId = null;
		_cacheTimer.Stop();
		_zoomSaveTimer.Stop();
		_windowSettingsSaveTimer.Stop();
		SaveZoomFactor();
		SaveWindowSettings();

		// Other app windows can change the shared profile's exit preference.
		bool clearOnExit = AppSettings.LoadOrDefault(_appSettings).ClearBrowsingDataOnExit;
		if (!clearOnExit && _profileCleanup.CurrentCount > 0)
		{
			if (deferredForDownloads) Close();
			return;
		}
		e.Cancel = true;
		_exitCleanupPending = true;

		// Always unwind the first Closing event, even if startup failed or cleanup completes inline.
		await System.Windows.Threading.Dispatcher.Yield();
		try
		{
			if (!clearOnExit)
			{
				// An explicit clear can outlive the settings dialog. Let it finish
				// before disposing the WebView even if automatic clearing is off.
				Hide();
				await _profileCleanup.WaitAsync();
				_profileCleanup.Release();
				return;
			}

			await ClearBrowsingDataAsync(ExitBrowsingDataKinds);
		}
		catch
		{
			System.Windows.MessageBox.Show(
				"ChatGPT Desktop could not clear private browsing data. Your session may still be signed in.",
				"Could not clear private data",
				MessageBoxButton.OK,
				MessageBoxImage.Warning);
		}
		finally
		{
			_exitCleanupPending = false;
			Close();
		}
	}

	protected override void OnClosed(EventArgs e)
	{
		DisposeTrayIcon();
		ClearPendingSaveAs();
		try { WebView.Dispose(); } catch { }
		_profileCleanup.Dispose();
		_sessionHardwareAcceleration?.Dispose();
		if (_restartRequested) StartReplacementProcess();
		base.OnClosed(e);
	}

	private void DisposeTrayIcon()
	{
		if (_trayIcon != null)
		{
			_trayIcon.Visible = false;
			_trayIcon.ContextMenuStrip?.Dispose();
			_trayIcon.Dispose();
			_trayIcon = null;
		}

		_trayIconImage?.Dispose();
		_trayIconImage = null;
	}

	private void ApplyResizeMode()
	{
		if (!_appSettings.ResizableWindow && WindowState == WindowState.Maximized)
		{
			WindowState = WindowState.Normal;
		}
		ResizeMode = _appSettings.ResizableWindow ? ResizeMode.CanResize : ResizeMode.CanMinimize;
	}

	private void ApplyBrowserPreferences(bool updateUserAgent)
	{
		var browser = WebView.CoreWebView2;
		var preferences = browser.Settings;
		// A second window may have changed the shared profile while WebView2 started.
		var shared = AppSettings.LoadOrDefault(_appSettings);
		preferences.IsPasswordAutosaveEnabled = shared.EnablePasswordAutosave;
		preferences.IsGeneralAutofillEnabled = shared.EnableGeneralAutofill;
		browser.Profile.PreferredTrackingPreventionLevel = CoreWebView2TrackingPreventionLevel.Balanced;
		// WebView2 applies this setting on navigation. Keep requests flowing so the
		// handler can honor a toggle immediately, even with an unsent draft.
		preferences.AreDefaultContextMenusEnabled = _handlesContextMenus || _appSettings.DefaultContextMenuEnabled;
		preferences.IsZoomControlEnabled = _appSettings.KeyboardZoomEnabled;
		preferences.IsPinchZoomEnabled = _appSettings.PinchZoomEnabled;
		if (updateUserAgent)
		{
			preferences.UserAgent = _appSettings.UserAgent == UserAgentMode.Mobile
				? CreateMobileUserAgent(browser.Environment.BrowserVersionString)
				: _desktopUserAgent;
		}
	}

	internal double PageZoom => WebView.CoreWebView2 == null ? _appSettings.ZoomFactor : AppSettings.ClampZoom(WebView.ZoomFactor);

	internal bool ApplySettings(AppSettings settings, bool zoomEdited)
	{
		bool presentationChanged = settings.UserAgent != _appSettings.UserAgent;
		bool zoomControlsChanged = settings.KeyboardZoomEnabled != _appSettings.KeyboardZoomEnabled ||
			settings.PinchZoomEnabled != _appSettings.PinchZoomEnabled;
		_appSettings = settings;
		ApplyResizeMode();
		if (!settings.MinimizeToTray && _isHiddenToTray) RestoreFromTray();

		if (WebView.CoreWebView2 == null) return false;
		if (zoomEdited)
		{
			_zoomSaveTimer.Stop();
			_zoomSavePending = false;
			WebView.ZoomFactor = settings.ZoomFactor;
		}
		_ = UpdateBrowserActivityAsync();
		_ = MaybeRunPeriodicCleanupAsync();
		ApplyBrowserPreferences(presentationChanged);
		return presentationChanged || zoomControlsChanged;
	}

	public void RestartApplication()
	{
		_restartRequested = true;
		Close();
	}

	private static void StartReplacementProcess()
	{
		try
		{
			string executable = Environment.ProcessPath ?? throw new InvalidOperationException();
			using var replacement = Process.Start(new ProcessStartInfo(executable)
			{
				Arguments = $"--wait-for-exit {Environment.ProcessId}",
				UseShellExecute = false,
				WorkingDirectory = AppContext.BaseDirectory
			}) ?? throw new InvalidOperationException();
		}
		catch
		{
			System.Windows.MessageBox.Show(
				"ChatGPT Desktop could not restart automatically. Reopen the app to apply the hardware acceleration change.",
				"Restart required",
				MessageBoxButton.OK,
				MessageBoxImage.Information);
		}
	}

	private void SettingsButton_Click(object sender, RoutedEventArgs e)
	{
		ShowSettingsWindow();
	}

	internal void ShowSettingsWindow(bool openDownloads = false)
	{
		if (_closing || !IsEnabled) return;
		var win = new SettingsWindow(this, AppSettings.LoadOrDefault(_appSettings))
		{
			Owner = openDownloads && _downloadManager is { IsVisible: true } ? _downloadManager : this
		};
		if (openDownloads) win.DownloadsTab.IsSelected = true;
		WindowSettings.FitToWorkArea(win);
		win.ShowDialog();
	}

	private void MainWindow_SourceInitialized(object? sender, EventArgs e)
	{
		NativeWindowStyle.Apply(this);
		// Create the native window at its saved normal bounds before maximizing on that monitor.
		if (_lastVisibleWindowState == WindowState.Maximized) WindowState = WindowState.Maximized;
		try
		{
			var src = (HwndSource?)PresentationSource.FromVisual(this);
			if (src?.CompositionTarget != null)
			{
				src.CompositionTarget.BackgroundColor = System.Windows.Media.Color.FromRgb(0x0F, 0x10, 0x11);
			}
		}
		catch { }
	}
}
