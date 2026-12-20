using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework;

namespace FSO.Client.UI.Panels
{
    /// <summary>
    /// sims-online: while an object is held in build/buy mode, the desktop client uses Escape to put it
    /// back, I to send it to inventory and Delete to sell it. Touch screens have no keyboard, so this bar
    /// appears above the lot with the same three actions. Shown only on touch builds.
    /// </summary>
    public class UITouchHoldActions : UIContainer
    {
        public static bool Enabled =>
            FSOEnvironment.SoftwareKeyboard || System.Environment.GetEnvironmentVariable("FSO_TOUCH_UI") == "1";

        private readonly UILotControl Parent;
        private readonly UIButton CancelButton;
        private readonly UIButton InventoryButton;
        private readonly UIButton SellButton;
        private bool LastBought;

        public UITouchHoldActions(UILotControl parent)
        {
            Parent = parent;
            var ru = UILanguageButton.IsRussian;

            CancelButton = new UIButton
            {
                Caption = ru ? "Отмена" : "Cancel",
                Tooltip = ru ? "Вернуть предмет на место" : "Put the object back",
                Width = 120
            };
            InventoryButton = new UIButton
            {
                Caption = ru ? "В инвентарь" : "Inventory",
                Tooltip = ru ? "Убрать предмет в инвентарь" : "Send the object to your inventory",
                Width = 120,
                X = 126
            };
            SellButton = new UIButton
            {
                Caption = ru ? "Продать" : "Sell",
                Tooltip = ru ? "Продать предмет" : "Sell the object",
                Width = 120,
                X = 252
            };

            CancelButton.OnButtonClick += (btn) => Parent.ObjectHolder.ClearHeld();
            InventoryButton.OnButtonClick += (btn) => Parent.ObjectHolder.MoveToInventory(null);
            SellButton.OnButtonClick += (btn) => Parent.ObjectHolder.SellBack(null);

            Add(CancelButton);
            Add(InventoryButton);
            Add(SellButton);
            // match LastBought = false, so a catalog object held first shows only "put back"
            InventoryButton.Visible = SellButton.Visible = false;
            Visible = false;
            GameResized();
        }

        public override void Update(UpdateState state)
        {
            var holding = Parent.ObjectHolder?.Holding;
            var visible = holding != null;
            if (visible != Visible)
            {
                Visible = visible;
                if (visible) GameResized();
            }
            if (!visible) return;

            // a freshly bought object is not on the lot yet: it can only be put back, not sold or stored
            var bought = holding.IsBought && Parent.ObjectHolder.Roommate;
            if (bought != LastBought)
            {
                InventoryButton.Visible = bought;
                SellButton.Visible = bought;
                LastBought = bought;
                GameResized();
            }
            base.Update(state);
        }

        public override void GameResized()
        {
            base.GameResized();
            var screen = UIScreen.Current;
            var width = LastBought ? 372 : 120;
            Position = new Vector2((screen.ScreenWidth - width) / 2, 34); // below the lot name banner
        }
    }

    /// <summary>
    /// sims-online: build tools use Ctrl to delete walls, floors and roof and to lower terrain, and Shift to
    /// draw whole rooms, paint whole walls and step terrain finely. Touch screens have neither key, so this
    /// bar toggles them. It lives outside the catalog panel, which is a cached container and would clip it.
    /// </summary>
    public class UITouchBuildModifiers : UIContainer
    {
        private readonly UIButton DeleteButton;
        private readonly UIButton WholeButton;

        public UITouchBuildModifiers()
        {
            var ru = UILanguageButton.IsRussian;
            DeleteButton = new UIButton
            {
                Caption = ru ? "Удаление" : "Delete",
                Tooltip = ru ? "Сносить стены, пол и крышу, опускать землю (как Ctrl)" : "Remove walls, floors and roof, lower terrain (like Ctrl)",
                Width = 130
            };
            WholeButton = new UIButton
            {
                Caption = ru ? "Целиком" : "Whole",
                Tooltip = ru ? "Стены комнатой, покраска всей стены, мелкий шаг земли (как Shift)" : "Walls as a room, paint whole walls, fine terrain steps (like Shift)",
                Width = 130,
                X = 136
            };
            DeleteButton.OnButtonClick += (btn) => { UpdateState.TouchCtrl = !UpdateState.TouchCtrl; Refresh(); };
            WholeButton.OnButtonClick += (btn) => { UpdateState.TouchShift = !UpdateState.TouchShift; Refresh(); };
            Add(DeleteButton);
            Add(WholeButton);
            Refresh();
        }

        private void Refresh()
        {
            DeleteButton.Selected = UpdateState.TouchCtrl;
            WholeButton.Selected = UpdateState.TouchShift;
        }

        public override void Update(UpdateState state)
        {
            Refresh();
            base.Update(state);
        }
    }
}
