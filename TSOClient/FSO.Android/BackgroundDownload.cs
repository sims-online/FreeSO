using Android.App;
using Android.Content;
using FSO.Common.Utils;

namespace FSO.Android
{
    /// <summary>
    /// sims-online: game file download through the system DownloadManager. It keeps going when the game
    /// is in the background or closed, resumes after network drops and shows a notification with progress.
    /// The download id and url are kept in a file, so a later start of the game finds the download again.
    /// The file goes to the app's external files dir (DownloadManager cannot write to internal storage).
    /// </summary>
    internal class BackgroundDownload : IBackgroundDownload
    {
        private readonly Context Ctx;
        private readonly DownloadManager Manager;
        private readonly string StateFile;
        private const string FileName = "TSO.zip";

        public BackgroundDownload(Context ctx)
        {
            Ctx = ctx;
            Manager = (DownloadManager)ctx.GetSystemService(Context.DownloadService);
            StateFile = Path.Combine(ctx.FilesDir.AbsolutePath, "background-download.txt");
        }

        private string FilePath => Path.Combine(Ctx.GetExternalFilesDir(null).AbsolutePath, FileName);

        private (long id, string url)? Saved()
        {
            try
            {
                var lines = File.ReadAllLines(StateFile);
                if (lines.Length >= 2 && long.TryParse(lines[0], out var id)) return (id, lines[1]);
            }
            catch { }
            return null;
        }

        public void Start(string url, string title, string description)
        {
            var current = Status();
            if (current != null && current.Url == url && current.State != BackgroundDownloadState.Failed) return;
            Forget();

            var request = new DownloadManager.Request(global::Android.Net.Uri.Parse(url));
            request.SetTitle(title);
            request.SetDescription(description);
            request.SetNotificationVisibility(DownloadVisibility.Visible);
            request.SetDestinationInExternalFilesDir(Ctx, null, FileName);
            request.SetAllowedOverMetered(true);
            request.SetAllowedOverRoaming(true);
            var id = Manager.Enqueue(request);
            File.WriteAllLines(StateFile, new[] { id.ToString(), url });
        }

        public BackgroundDownloadStatus Status()
        {
            var saved = Saved();
            if (saved == null) return null;

            using var cursor = Manager.InvokeQuery(new DownloadManager.Query().SetFilterById(saved.Value.id));
            if (cursor == null || !cursor.MoveToFirst())
            {
                // the system forgot it (cleared downloads, reinstall...)
                try { File.Delete(StateFile); } catch { }
                return null;
            }

            var status = (DownloadStatus)cursor.GetInt(cursor.GetColumnIndex(DownloadManager.ColumnStatus));
            var reason = cursor.GetInt(cursor.GetColumnIndex(DownloadManager.ColumnReason));
            var result = new BackgroundDownloadStatus
            {
                Url = saved.Value.url,
                Path = FilePath,
                Bytes = cursor.GetLong(cursor.GetColumnIndex(DownloadManager.ColumnBytesDownloadedSoFar)),
                Total = cursor.GetLong(cursor.GetColumnIndex(DownloadManager.ColumnTotalSizeBytes)),
            };
            switch (status)
            {
                case DownloadStatus.Successful:
                    result.State = File.Exists(FilePath) ? BackgroundDownloadState.Done : BackgroundDownloadState.Failed;
                    break;
                case DownloadStatus.Failed:
                    result.State = BackgroundDownloadState.Failed;
                    result.Reason = "error " + reason;
                    break;
                case DownloadStatus.Paused:
                    result.State = BackgroundDownloadState.Waiting;
                    result.Reason = PausedReason(reason);
                    break;
                default: // pending, running
                    result.State = BackgroundDownloadState.Running;
                    break;
            }
            return result;
        }

        private static string PausedReason(int reason)
        {
            var ru = FSO.Client.UI.Controls.UILanguageButton.IsRussian;
            switch ((DownloadPausedReason)reason)
            {
                case DownloadPausedReason.WaitingForNetwork: return ru ? "Ждём интернет" : "Waiting for network";
                case DownloadPausedReason.QueuedForWifi: return ru ? "Ждём Wi-Fi" : "Waiting for Wi-Fi";
                case DownloadPausedReason.WaitingToRetry: return ru ? "Связь прервалась, повтор…" : "Connection lost, retrying…";
                default: return ru ? "Пауза" : "Paused";
            }
        }

        public void Forget()
        {
            var saved = Saved();
            if (saved != null)
            {
                try { Manager.Remove(saved.Value.id); } catch { }
            }
            try { File.Delete(StateFile); } catch { }
            try { File.Delete(FilePath); } catch { }
        }
    }
}
