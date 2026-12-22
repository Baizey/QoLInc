using UnityEngine;
using UnityEngine.UI;

namespace QoLInc
{
    public class QoLMeta : ModMeta
    {
        public override string Name { get { return "QoLInc"; } }

        public override void ConstructOptionsScreen(RectTransform parent, bool inGame)
        {
            Text label = WindowManager.SpawnLabel();
            label.text = "Manage Teams → Shifts\nManage Staff → Coverage\nYour releases → Auto patch\nMarket → Product Manager\nMarket → Corporate Intrigue\nSingle-player only.";
            WindowManager.AddElementToElement(label.gameObject, parent.gameObject,
                new Rect(8, 8, 380, 120), Rect.zero);
        }

        internal static bool Playing()
        {
            GameSettings game = GameSettings.Instance;
            return game != null && !game.EditMode && !game.IsNetworkMode &&
                SelectorController.Instance != null && SelectorController.Instance.DoneLoading &&
                TimeOfDay.Instance != null && game.sActorManager != null;
        }
    }
}
