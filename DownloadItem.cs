using System.ComponentModel;
using System.IO;
using Microsoft.Web.WebView2.Core;
using Reason = Microsoft.Web.WebView2.Core.CoreWebView2DownloadInterruptReason;
using State = Microsoft.Web.WebView2.Core.CoreWebView2DownloadState;

namespace ChatGPTDesktop;

internal sealed class DownloadItem : INotifyPropertyChanged
{
    private State? _state;
    private Reason _reason;
    private long _received;
    private ulong? _total;

    public event PropertyChangedEventHandler? PropertyChanged;

    public required string FilePath { get; init; }
    public string FileName => Path.GetFileName(FilePath);
    public string Folder
    {
        get
        {
            string directory = Path.GetDirectoryName(FilePath) ?? string.Empty;
            string leaf = Path.GetFileName(directory);
            return leaf.Length == 0 ? directory : leaf;
        }
    }
    public string FileType
    {
        get
        {
            string extension = Path.GetExtension(FilePath).TrimStart('.');
            return extension.Length is > 0 and <= 5 && extension.All(char.IsAsciiLetterOrDigit)
                ? extension.ToUpperInvariant() : "FILE";
        }
    }
    public bool CanOpen => _state == State.Completed;
    public bool CanPause => _state == State.InProgress;
    public bool CanResume { get; private set; }
    public bool CanCancel => CanPause || CanResume;
    public bool IsPaused => CanResume && _reason is Reason.UserPaused or Reason.UserCanceled;
    public bool HasError => _state == State.Interrupted && !IsPaused && _reason != Reason.UserCanceled;
    public bool IsIndeterminate => CanPause && _total is not > 0;
    public bool ShowProgress => IsIndeterminate || (CanCancel && _total > 0);
    public double Progress => _total > 0 ? Math.Clamp((double)_received / _total.Value, 0, 1) : 0;
    public string Status => _state switch
    {
        State.InProgress => "Downloading",
        State.Completed => "Completed",
        State.Interrupted when IsPaused => "Paused",
        State.Interrupted when _reason == Reason.UserCanceled => "Canceled",
        State.Interrupted => "Interrupted",
        _ => "Pending"
    };

    public string SizeText
    {
        get
        {
            // Canceled transfers can report zero bytes even after a partial download.
            if (!CanCancel && !CanOpen) return string.Empty;
            string size = FormatSize(_received);
            if (!CanCancel || _total is not > 0) return size;
            return $"{size} of {FormatSize(_total.Value)}  ·  {(int)(Progress * 100)}%";
        }
    }

    public string? ErrorText => !HasError ? null : _reason switch
    {
        Reason.FileNoSpace => "The drive is full. Free up space or choose a different drive.",
        Reason.FileAccessDenied => "Windows denied access to the download folder.",
        Reason.FileNameTooLong => "Choose a shorter file name or folder path.",
        Reason.FileTooLarge => "This file is too large for the destination drive.",
        Reason.FileTransientError => "The destination file is in use. Try again later.",
        Reason.FileBlockedByPolicy => "Your device policy blocked this file.",
        Reason.FileMalicious => "Windows detected a threat and blocked the download.",
        Reason.FileSecurityCheckFailed => "Windows could not complete the security check.",
        Reason.NetworkTimeout => "The connection timed out.",
        Reason.NetworkDisconnected or Reason.NetworkFailed or Reason.NetworkServerDown =>
            "The connection was lost. Check your network.",
        Reason.ServerUnauthorized or Reason.ServerForbidden => "The server denied access. Check your sign-in.",
        Reason.ServerCertificateProblem => "The server certificate could not be verified.",
        Reason.ServerBadContent or Reason.ServerFailed or Reason.ServerUnexpectedResponse =>
            "The server could not provide this file.",
        Reason.DownloadProcessCrashed => "The browser stopped during the transfer.",
        _ => CanResume ? "The transfer stopped. Try resuming it." : "Start the download again from the page."
    };

    public string AccessibleStatus => CanOpen
        ? $"{Status} {SizeText} in {Path.GetDirectoryName(FilePath)}"
        : $"{Status} {SizeText} {ErrorText}".TrimEnd();

    internal CoreWebView2DownloadOperation? Operation { get; set; }

    internal void Update(State state, Reason reason, bool canResume, long received, ulong? total)
    {
        // WebView2 can report a pause as UserCanceled with CanResume set.
        bool resumable = state == State.Interrupted && (canResume || reason == Reason.UserPaused);
        bool stateChanged = _state != state || _reason != reason || CanResume != resumable;
        if (!stateChanged && received == _received && total == _total) return;

        bool totalChanged = total != _total;
        _state = state;
        _reason = reason;
        CanResume = resumable;
        _received = received;
        _total = total;
        if (stateChanged)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
            return;
        }

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Progress)));
        if (totalChanged)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowProgress)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsIndeterminate)));
        }
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SizeText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AccessibleStatus)));
    }

    private static string FormatSize(double bytes) => bytes switch
    {
        < 1024 => $"{bytes:0} B",
        < 1024 * 1024 => $"{bytes / 1024:0.#} KB",
        < 1024 * 1024 * 1024 => $"{bytes / (1024 * 1024):0.#} MB",
        _ => $"{bytes / (1024 * 1024 * 1024):0.##} GB"
    };
}
