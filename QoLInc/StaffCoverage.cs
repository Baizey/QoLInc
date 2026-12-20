using System;
using UnityEngine;
using UnityEngine.UI;

namespace QoLInc
{
    public class StaffCoverage : ModBehaviour
    {
        private const float BarHeight = 30f;
        private StaffWindow staff;
        private RectTransform list;
        private Button open;
        private CoverageEditor editor;

        public override void OnActivate()
        {
            GameSettings.OnQuit += Quit;
        }

        public override void OnDeactivate()
        {
            GameSettings.OnQuit -= Quit;
            Detach();
        }

        private void Quit(object sender, EventArgs args)
        {
            Detach();
        }

        private void LateUpdate()
        {
            if (!QoLMeta.Playing() || HUD.Instance == null)
                return;
            StaffWindow current = HUD.Instance.staffWindow;
            if (current != staff)
                Detach();
            if (current != null && current.Window.Shown && open == null)
                Attach(current);
            if (editor != null && (staff == null || !staff.Window.Shown || !editor.IsVisible()))
                CloseEditor();
        }

        private void Attach(StaffWindow current)
        {
            // Reserve a strip inside Manage Staff. Keep the title bar and
            // existing hiring/selection controls untouched as the window resizes.
            staff = current;
            list = staff.StaffList.rectTransform;
            open = WindowManager.SpawnButton();
            open.GetComponentInChildren<Text>().text = "Staff coverage…";
            open.onClick.AddListener(OpenEditor);
            RectTransform button = open.GetComponent<RectTransform>();
            button.SetParent(list.parent, false);
            button.anchorMin = new Vector2(list.anchorMin.x, list.anchorMax.y);
            button.anchorMax = list.anchorMax;
            button.offsetMin = new Vector2(list.offsetMin.x, list.offsetMax.y - 25f);
            button.offsetMax = list.offsetMax;
            list.offsetMax -= Vector2.up * BarHeight;
        }

        private void OpenEditor()
        {
            if (editor != null || !QoLMeta.Playing() || staff.Window.Child != null)
                return;
            editor = new CoverageEditor();
            editor.Open(staff);
        }

        private void CloseEditor()
        {
            if (editor != null)
                editor.Close();
            editor = null;
        }

        private void Detach()
        {
            CloseEditor();
            if (open != null)
                Destroy(open.gameObject);
            if (list != null)
                list.offsetMax += Vector2.up * BarHeight;
            open = null;
            list = null;
            staff = null;
        }
    }
}
