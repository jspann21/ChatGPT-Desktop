using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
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

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                return;
            }

            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

        private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

        public void TrackDownload(CoreWebView2DownloadOperation op)
        {
            var item = new DownloadItem
            {
                FileName = Path.GetFileName(op.ResultFilePath),
                FilePath = op.ResultFilePath,
                Status = op.State.ToString(),
                Progress = op.TotalBytesToReceive.HasValue && op.TotalBytesToReceive.Value > 0 ?
                           (double)op.BytesReceived / op.TotalBytesToReceive.Value : 0,
                Operation = op
            };
            Items.Add(item);

            var progressTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            progressTimer.Tick += (_, __) =>
            {
                progressTimer.Stop();
                ApplyDownloadUpdate(item, op);
                if (op.State != CoreWebView2DownloadState.InProgress)
                {
                    progressTimer.IsEnabled = false;
                }
            };

            op.BytesReceivedChanged += (_, __) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!progressTimer.IsEnabled)
                    {
                        progressTimer.Start();
                    }
                }));
            };

            op.StateChanged += (_, __) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    progressTimer.Stop();
                    ApplyDownloadUpdate(item, op);
                    if (op.State != CoreWebView2DownloadState.InProgress)
                    {
                        progressTimer.IsEnabled = false;
                    }
                }));
            };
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
            try
            {
                var startInfo = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                startInfo.ArgumentList.Add("/select,");
                startInfo.ArgumentList.Add(s.FilePath);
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


