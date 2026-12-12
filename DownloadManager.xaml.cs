using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace ChatGPTDesktop
{
    public partial class DownloadManager : Window
    {
        private readonly ObservableCollection<DownloadItem> _items = [];
        internal bool HasActiveDownloads => _items.Any(item => item.CanCancel);

        public DownloadManager()
        {
            InitializeComponent();
            SourceInitialized += (_, _) => NativeWindowStyle.Apply(this);
            DownloadList.ItemsSource = _items;
            UpdateSummary();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // The main window owns this session's transfers. Closing the manager only
            // hides it, so reopening it still offers Resume and Cancel.
            if (Owner != null)
            {
                e.Cancel = true;
                Hide();
            }
            base.OnClosing(e);
        }

        private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

        private void DownloadRow_Focused(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
        {
            // A button can be visible while the filename or the destination is still clipped.
            if (sender is FrameworkElement row && row.ActualHeight <= DownloadList.ActualHeight)
                row.BringIntoView();
        }

        protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || e.Key != System.Windows.Input.Key.Escape) return;
            e.Handled = true;
            Close();
        }

        internal void ClearFinishedDownloads()
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                if (!_items[i].CanCancel) _items.RemoveAt(i);
            }
            UpdateSummary();
        }

        private void UpdateSummary()
        {
            Summary.Text = _items.Count == 1 ? "1 download in this window" : $"{_items.Count} downloads in this window";
            ClearFinishedButton.Visibility = _items.Any(item => !item.CanCancel) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ClearFinished_Click(object sender, RoutedEventArgs e) => ClearFinishedDownloads();

        private void DownloadSettings_Click(object sender, RoutedEventArgs e)
        {
            if (Owner is MainWindow main) main.ShowSettingsWindow(openDownloads: true);
        }

        internal void TrackDownload(CoreWebView2DownloadOperation op, DownloadDestination destination, bool revealOnCompletion)
        {
            var item = new DownloadItem
            {
                FilePath = destination.FilePath,
                Operation = op
            };
            var progressTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };

            // WebView2 raises these events on the UI thread. Coalesce progress updates
            // without enqueueing a dispatcher callback for every chunk of data.
            void OnBytesReceived(object? sender, object args)
            {
                if (item.Operation != null && !progressTimer.IsEnabled) progressTimer.Start();
            }

            void StopTracking(object? sender, EventArgs args)
            {
                progressTimer.Stop();
                progressTimer.Tick -= OnStateChanged;
                destination.Dispose();
                Closed -= StopTracking;
                item.Operation = null;
                try
                {
                    op.BytesReceivedChanged -= OnBytesReceived;
                    op.StateChanged -= OnStateChanged;
                }
                catch (Exception ex) when (ex is InvalidOperationException or COMException)
                {
                    // The browser process may already be gone during shutdown.
                }
            }

            void OnStateChanged(object? sender, object args)
            {
                progressTimer.Stop();
                if (item.Operation == null) return;
                try
                {
                    var state = op.State;
                    bool interrupted = state == CoreWebView2DownloadState.Interrupted;
                    item.Update(state, interrupted ? op.InterruptReason : default,
                        interrupted && op.CanResume, op.BytesReceived, op.TotalBytesToReceive);
                }
                catch (Exception ex) when (ex is InvalidOperationException or COMException)
                {
                    item.Update(CoreWebView2DownloadState.Interrupted,
                        CoreWebView2DownloadInterruptReason.DownloadProcessCrashed, false, 0, null);
                }
                if (item.CanCancel) return;

                StopTracking(null, EventArgs.Empty);
                UpdateSummary();
                if (revealOnCompletion && item.CanOpen)
                {
                    // A shell failure must never open a modal dialog inside a browser callback.
                    _ = Dispatcher.InvokeAsync(() =>
                    {
                        if (IsLoaded && _items.Contains(item)) RevealFile(item.FilePath);
                    });
                }
            }

            try
            {
                Closed += StopTracking;
                progressTimer.Tick += OnStateChanged;
                op.BytesReceivedChanged += OnBytesReceived;
                op.StateChanged += OnStateChanged;
                _items.Insert(0, item);
                OnStateChanged(null, EventArgs.Empty);
                UpdateSummary();
                DownloadList.ScrollIntoView(item);
            }
            catch
            {
                if (item.Operation != null) StopTracking(null, EventArgs.Empty);
                _items.Remove(item);
                UpdateSummary();
                throw;
            }
        }

        // Resolve actions against the clicked row, even when a different file has focus.
        private static DownloadItem? Row(object sender) => (sender as FrameworkElement)?.DataContext as DownloadItem;

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            if (Row(sender) is not { CanOpen: true } item || !CheckFile(item.FilePath)) return;
            if (WebSecurityPolicy.IsPotentiallyExecutableDownload(item.FilePath) &&
                System.Windows.MessageBox.Show(
                    this,
                    $"“{item.FileName}” can run code or change your computer. Open it only if you trust its source. Continue?",
                    "Potentially unsafe download",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                return;
            }
            try { using var process = Process.Start(new ProcessStartInfo(item.FilePath) { UseShellExecute = true }); }
            catch { System.Windows.MessageBox.Show(this, "Windows could not open this file.", "Open download"); }
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (Row(sender) is { CanOpen: true } item) RevealFile(item.FilePath);
        }

        private bool CheckFile(string path)
        {
            if (File.Exists(path)) return true;
            System.Windows.MessageBox.Show(IsVisible ? this : Owner,
                $"Windows could not find “{Path.GetFileName(path)}”. It may have been moved or deleted.",
                "File unavailable", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        private void RevealFile(string path)
        {
            if (!CheckFile(path)) return;
            try
            {
                var startInfo = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                startInfo.ArgumentList.Add("/select,");
                startInfo.ArgumentList.Add(path);
                using var process = Process.Start(startInfo);
            }
            catch
            {
                System.Windows.MessageBox.Show(IsVisible ? this : Owner,
                    "Windows could not show the downloaded file in File Explorer.", "Show in folder");
            }
        }

        private void Pause_Click(object sender, RoutedEventArgs e)
        {
            if (Row(sender) is { CanPause: true, Operation: { } op }) RunDownloadAction(op.Pause);
        }

        private void Resume_Click(object sender, RoutedEventArgs e)
        {
            if (Row(sender) is { CanResume: true, Operation: { } op }) RunDownloadAction(op.Resume);
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (Row(sender) is { CanCancel: true, Operation: { } op }) RunDownloadAction(op.Cancel);
        }

        private void RunDownloadAction(Action action)
        {
            try { action(); }
            catch (Exception ex) when (ex is InvalidOperationException or COMException or NotImplementedException)
            {
                System.Windows.MessageBox.Show(this, "This download could not be updated. Try again.", "Downloads",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
