using FSO.Client.UI.Framework;

namespace FSO.Client.UI.Controls
{
    /// <summary>
    /// sims-online: switches the game language (UI string tables and object strings) between Russian and English.
    /// Takes effect after restarting the game.
    /// </summary>
    public static class UILanguageButton
    {
        public static bool IsRussian => (GlobalSettings.Default.UILanguage ?? GlobalSettings.Default.CurrentLang ?? "").ToLowerInvariant() != "english";

        public static UIButton Create()
        {
            var btn = new UIButton()
            {
                Caption = IsRussian ? "Язык: Русский" : "Language: English",
                Tooltip = IsRussian ? "Switch to English" : "Переключить на русский",
            };
            btn.OnButtonClick += (b) =>
            {
                var toRussian = !IsRussian;
                GlobalSettings.Default.UILanguage = toRussian ? "russian" : "english";
                GlobalSettings.Default.Save();
                btn.Caption = toRussian ? "Язык: Русский" : "Language: English";
                btn.Tooltip = toRussian ? "Switch to English" : "Переключить на русский";
                UIAlert alert = null;
                alert = UIScreen.GlobalShowAlert(new UIAlertOptions()
                {
                    Title = toRussian ? "Язык" : "Language",
                    Message = toRussian
                        ? "Игра переключится на русский язык после перезапуска.\n\nThe game will switch to Russian after a restart."
                        : "The game will switch to English after a restart.\n\nИгра переключится на английский язык после перезапуска.",
                    Buttons = UIAlertButton.Ok(x => UIScreen.RemoveDialog(alert))
                }, true);
            };
            return btn;
        }
    }
}
