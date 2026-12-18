using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common;
using FSO.Common.Utils;
using FSO.Common.Rendering.Framework.Model;

namespace FSO.Client.UI.Panels
{
    /// <summary>
    /// sims-online: progress of a download run by the platform (FSOEnvironment.BackgroundDownload).
    /// The player can leave the game meanwhile; when they come back the dialog picks up where the
    /// download is. OnComplete gets the path of the downloaded file.
    /// </summary>
    public class UIBackgroundDownloadDialog : UILoginProgress
    {
        public event Action<bool, string> OnComplete;
        private readonly IBackgroundDownload Download;
        private DateTime NextPoll = DateTime.MinValue;
        private bool Finished;

        public static string Hint => UILanguageButton.IsRussian
            ? "Можно свернуть игру — загрузка продолжится"
            : "You can leave the game, the download goes on";

        public UIBackgroundDownloadDialog(string title, string url) : base()
        {
            Caption = title ?? GameFacade.Strings.GetString("f101", "9");
            ProgressCaption = "";
            SetSize(400, 210);
            Add(new UILabel { Caption = Hint, X = 20, Y = 156, Size = new Microsoft.Xna.Framework.Vector2(360, 20), Wrapped = true });
            Download = FSOEnvironment.BackgroundDownload;
            var name = UILanguageButton.IsRussian ? "Sims Online — файлы игры" : "Sims Online — game files";
            Download.Start(url, name, Hint);
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (Finished || DateTime.UtcNow < NextPoll) return;
            NextPoll = DateTime.UtcNow.AddSeconds(1);

            var s = Download.Status();
            if (s == null || s.State == BackgroundDownloadState.Failed)
            {
                Finished = true;
                Download.Forget();
                OnComplete?.Invoke(false, null);
                return;
            }
            if (s.State == BackgroundDownloadState.Done)
            {
                Finished = true;
                Progress = 100;
                OnComplete?.Invoke(true, s.Path);
                return;
            }

            var mb = (s.Bytes / 1000000f).ToString("0");
            if (s.Total > 0)
            {
                Progress = (float)(100.0 * s.Bytes / s.Total);
                mb += " / " + (s.Total / 1000000f).ToString("0") + " MB";
            }
            else mb += " MB";
            ProgressCaption = (s.State == BackgroundDownloadState.Waiting && s.Reason != null)
                ? s.Reason + " (" + mb + ")"
                : mb;
        }
    }
}
