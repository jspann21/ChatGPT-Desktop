using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace ChatGPTDesktop
{
    public class DownloadItem : System.ComponentModel.INotifyPropertyChanged
    {
        private string _fileName = string.Empty;
        private string _filePath = string.Empty;
        private string _status = "Pending";
        private double _progress = 0.0;

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public string FileName
        {
            get => _fileName;
            set => SetField(ref _fileName, value);
        }

        public string FilePath
        {
            get => _filePath;
            set => SetField(ref _filePath, value);
        }

        public string Status
        {
            get => _status;
            set => SetField(ref _status, value);
        }

        public double Progress
        {
            get => _progress;
            set
            {
                if (SetField(ref _progress, value))
                {
                    OnPropertyChanged(nameof(ProgressText));
                }
            }
        }

        public string ProgressText => Progress <= 0 || Progress >= 1 ? "" : (int)(Progress * 100) + "%";
        public CoreWebView2DownloadOperation? Operation { get; set; }

        private bool SetField<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
        {
            if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        private void OnPropertyChanged(string? propertyName)
        {
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
        }
    }

    public partial class DownloadManager : Window
    {
        public ObservableCollection<DownloadItem> Items { get; } = new();

        public DownloadManager()
        {
            InitializeComponent();
            SourceInitialized += (_, _) => NativeWindowStyle.Apply(this);
            DownloadList.ItemsSource = Items;
        }

        private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

        internal void TrackDownload(CoreWebView2DownloadOperation op, DownloadDestination destination, bool revealOnCompletion)
        {
            var item = new DownloadItem
            {
                FileName = Path.GetFileName(destination.FilePath),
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

            void OnStateChanged(object? sender, object args)
            {
                progressTimer.Stop();
                ApplyDownloadUpdate(item, op);
                if (op.State == CoreWebView2DownloadState.InProgress ||
                    (op.State == CoreWebView2DownloadState.Interrupted &&
                     (op.CanResume || op.InterruptReason == CoreWebView2DownloadInterruptReason.UserPaused))) return;

                destination.Dispose();
                op.BytesReceivedChanged -= OnBytesReceived;
                op.StateChanged -= OnStateChanged;
                item.Operation = null;
                if (revealOnCompletion && op.State == CoreWebView2DownloadState.Completed)
                    RevealFile(item.FilePath);
            }

            progressTimer.Tick += OnStateChanged;
            op.BytesReceivedChanged += OnBytesReceived;
            op.StateChanged += OnStateChanged;
            OnStateChanged(null, EventArgs.Empty);
            Items.Add(item);
        }

        private static void ApplyDownloadUpdate(DownloadItem item, CoreWebView2DownloadOperation op)
        {
            item.Progress = op.TotalBytesToReceive.HasValue && op.TotalBytesToReceive.Value > 0 ?
                           (double)op.BytesReceived / op.TotalBytesToReceive.Value : 0;
            item.Status = op.State.ToString();
        }

        private DownloadItem? Selected => DownloadList.SelectedItem as DownloadItem;

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            var s = Selected; if (s == null) return;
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
            try { Process.Start(new ProcessStartInfo(s.FilePath) { UseShellExecute = true }); } catch { }
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            var s = Selected; if (s == null) return;
            RevealFile(s.FilePath);
        }

        private static void RevealFile(string path)
        {
            try
            {
                var startInfo = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                startInfo.ArgumentList.Add("/select,");
                startInfo.ArgumentList.Add(path);
                Process.Start(startInfo);
            }
            catch { }
        }

        private void Pause_Click(object sender, RoutedEventArgs e)
        {
            var s = Selected; if (s?.Operation == null) return;
            try { s.Operation.Pause(); } catch { }
        }

        private void Resume_Click(object sender, RoutedEventArgs e)
        {
            var s = Selected; if (s?.Operation == null) return;
            try { s.Operation.Resume(); } catch { }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            var s = Selected; if (s?.Operation == null) return;
            try { s.Operation.Cancel(); } catch { }
        }
    }
}


