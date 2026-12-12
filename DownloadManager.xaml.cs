using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace ChatGPTDesktop
{
    public class DownloadItem : System.ComponentModel.INotifyPropertyChanged
    {
        private CoreWebView2DownloadState? _state;
        private CoreWebView2DownloadInterruptReason _reason;
        private double _progress;

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public required string FilePath { get; init; }
        public string FileName => Path.GetFileName(FilePath);
        public bool CanOpen => _state == CoreWebView2DownloadState.Completed;
        public bool CanPause => _state == CoreWebView2DownloadState.InProgress;
        public bool CanResume { get; private set; }
        public bool CanCancel => CanPause || CanResume;
        public string Status => _state switch
        {
            CoreWebView2DownloadState.InProgress => "Downloading",
            CoreWebView2DownloadState.Completed => "Completed",
            CoreWebView2DownloadState.Interrupted => _reason switch
            {
                CoreWebView2DownloadInterruptReason.UserPaused => "Paused",
                CoreWebView2DownloadInterruptReason.UserCanceled => CanResume ? "Paused" : "Canceled",
                _ => "Interrupted"
            },
            _ => "Pending"
        };

        public double Progress => _progress;
        public string ProgressText => Progress <= 0 || Progress >= 1 ? "" : (int)(Progress * 100) + "%";
        internal CoreWebView2DownloadOperation? Operation { get; set; }

        internal void Update(CoreWebView2DownloadState state, CoreWebView2DownloadInterruptReason reason,
            bool canResume, long received, ulong? total)
        {
            bool resumable = state == CoreWebView2DownloadState.Interrupted &&
                (canResume || reason == CoreWebView2DownloadInterruptReason.UserPaused);
            if (_state != state || _reason != reason || CanResume != resumable)
            {
                _state = state;
                _reason = reason;
                CanResume = resumable;
                OnPropertyChanged(nameof(Status));
                OnPropertyChanged(nameof(CanOpen));
                OnPropertyChanged(nameof(CanPause));
                OnPropertyChanged(nameof(CanResume));
                OnPropertyChanged(nameof(CanCancel));
            }

            double progress = CanOpen ? 1 : total > 0 ? Math.Clamp((double)received / total.Value, 0, 1) : 0;
            if (_progress == progress) return;
            _progress = progress;
            OnPropertyChanged(nameof(Progress));
            OnPropertyChanged(nameof(ProgressText));
        }

        private void OnPropertyChanged(string? propertyName)
        {
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
        }
    }

    public partial class DownloadManager : Window
    {
        public ObservableCollection<DownloadItem> Items { get; } = new();
        internal bool HasActiveDownloads => Items.Any(item => item.CanCancel);

        public DownloadManager()
        {
            InitializeComponent();
            SourceInitialized += (_, _) => NativeWindowStyle.Apply(this);
            DownloadList.ItemsSource = Items;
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

        protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || e.Key != System.Windows.Input.Key.Escape) return;
            e.Handled = true;
            Close();
        }

        internal void ClearFinishedDownloads()
        {
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                if (!Items[i].CanCancel) Items.RemoveAt(i);
            }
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
                if (!progressTimer.IsEnabled) progressTimer.Start();
            }

            void StopTracking(object? sender, EventArgs args)
            {
                progressTimer.Stop();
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
                if (revealOnCompletion && item.CanOpen) RevealFile(item.FilePath);
            }

            Closed += StopTracking;
            progressTimer.Tick += OnStateChanged;
            op.BytesReceivedChanged += OnBytesReceived;
            op.StateChanged += OnStateChanged;
            OnStateChanged(null, EventArgs.Empty);
            Items.Add(item);
            DownloadList.SelectedItem ??= item;
        }

        private DownloadItem? Selected => DownloadList.SelectedItem as DownloadItem;

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is not { CanOpen: true } s) return;
            if (!File.Exists(s.FilePath))
            {
                System.Windows.MessageBox.Show(this, "The downloaded file has been moved or deleted.", "File unavailable");
                return;
            }
            if (WebSecurityPolicy.IsPotentiallyExecutableDownload(s.FilePath) &&
                System.Windows.MessageBox.Show(
                    this,
                    "This file type can run code or change your computer. Open it only if you trust its source. Continue?",
                    "Potentially unsafe download",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }
            try { using var process = Process.Start(new ProcessStartInfo(s.FilePath) { UseShellExecute = true }); }
            catch { System.Windows.MessageBox.Show(this, "Windows could not open this file.", "Open download"); }
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is { CanOpen: true } item) RevealFile(item.FilePath);
        }

        private static void RevealFile(string path)
        {
            try
            {
                var startInfo = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                startInfo.ArgumentList.Add("/select,");
                startInfo.ArgumentList.Add(path);
                using var process = Process.Start(startInfo);
            }
            catch { }
        }

        private void Pause_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is { CanPause: true, Operation: { } op }) RunDownloadAction(op.Pause);
        }

        private void Resume_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is { CanResume: true, Operation: { } op }) RunDownloadAction(op.Resume);
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is { CanCancel: true, Operation: { } op }) RunDownloadAction(op.Cancel);
        }

        private void RunDownloadAction(Action action)
        {
            try { action(); }
            catch
            {
                System.Windows.MessageBox.Show(this, "This download could not be updated.", "Downloads",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}


