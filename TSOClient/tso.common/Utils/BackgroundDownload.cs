namespace FSO.Common.Utils
{
    public enum BackgroundDownloadState { Running, Waiting, Done, Failed }

    public class BackgroundDownloadStatus
    {
        public BackgroundDownloadState State;
        public string Url;
        /// <summary>Where the file is (or will be) once the download is done.</summary>
        public string Path;
        public long Bytes;
        /// <summary>-1 while the size is not known yet.</summary>
        public long Total = -1;
        /// <summary>Why the download waits or failed, for the player (may be null).</summary>
        public string Reason;
    }

    /// <summary>
    /// sims-online: a download run by the platform rather than the game (Android: the system
    /// DownloadManager). It goes on when the game is in the background or closed, survives network
    /// drops and shows its progress in a notification. One download at a time.
    /// </summary>
    public interface IBackgroundDownload
    {
        /// <summary>Starts downloading url, or keeps the download of the same url that already exists.</summary>
        void Start(string url, string title, string description);
        /// <summary>The current download, or null if there is none.</summary>
        BackgroundDownloadStatus Status();
        /// <summary>Cancels the download and deletes its file.</summary>
        void Forget();
    }
}
