using FSO.Client.UI.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using FSO.Common;

namespace FSO.Client.UI.Framework
{
    public class UIScreen : UIContainer
    {
        public UIScreen() : base()
        {
            ScaleX = ScaleY = FSOEnvironment.DPIScaleFactor;
            ApplyInset();
        }

        /// <summary>
        /// sims-online: keeps the UI away from the screen edges by FSOEnvironment.UIInset* pixels.
        /// </summary>
        public void ApplyInset()
        {
            X = FSOEnvironment.UIInsetLeft;
            Y = FSOEnvironment.UIInsetTop;
        }

        public virtual void OnShow()
        {
        }

        public virtual void OnHide()
        {

        }

        public static UIScreen Current
        {
            get
            {
                return GameFacade.Screens.CurrentUIScreen;
            }
        }

        public static UIAlert GlobalShowAlert(UIAlertOptions options, bool modal, bool focus = false)
        {
            var alert = new UIAlert(options);
            GlobalShowDialog(alert, modal, focus);
            alert.CenterAround(UIScreen.Current);
            return alert;
        }

        /// <summary>
        /// Adds a popup dialog
        /// </summary>
        /// <param name="dialog"></param>
        public static void GlobalShowDialog(UIElement dialog, bool modal, bool focus = false)
        {
            GlobalShowDialog(new DialogReference
            {
                Dialog = dialog,
                Modal = modal,
                Focus = focus
            });
        }

        public static void GlobalShowDialog(DialogReference dialog)
        {
            GameFacade.Screens.AddDialog(dialog);

            if (dialog.Dialog is UIDialog)
            {
                ((UIDialog)dialog.Dialog).CenterAround(UIScreen.Current);
            }
        }

        /// <summary>
        /// Adds a popup dialog
        /// </summary>
        /// <param name="dialog"></param>
        public static void ShowDialog(UIElement dialog, bool modal)
        {
            GameFacade.Screens.AddDialog(new DialogReference
            {
                Dialog = dialog,
                Modal = modal
            });

            if (dialog is UIDialog)
            {
                ((UIDialog)dialog).CenterAround(UIScreen.Current, -(int)UIScreen.Current.X*2, -(int)UIScreen.Current.Y * 2);
            }
        }

        public virtual void DeviceReset(GraphicsDevice Device) { }

        /// <summary>
        /// Removes a previously shown dialog
        /// </summary>
        /// <param name="dialog"></param>
        public static void RemoveDialog(UIElement dialog)
        {
            GameFacade.Screens.RemoveDialog(dialog);
        }

        public override Rectangle GetBounds()
        {
            return new Rectangle(0, 0, ScreenWidth, ScreenHeight);
        }

        public virtual bool CloseAttempt()
        {
            return true;
        }

        public int ScreenWidth
        {
            get
            {
                return GlobalSettings.Default.GraphicsWidth - (int)((FSOEnvironment.UIInsetLeft + FSOEnvironment.UIInsetRight) / FSOEnvironment.DPIScaleFactor);
            }
        }

        public int ScreenHeight
        {
            get
            {
                return GlobalSettings.Default.GraphicsHeight - (int)((FSOEnvironment.UIInsetTop + FSOEnvironment.UIInsetBottom) / FSOEnvironment.DPIScaleFactor);
            }
        }
    }
}
