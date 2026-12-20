using System;
using UnityEngine;
using UnityEngine.UI;

namespace QoLInc
{
    public class StaffCoverage : ModBehaviour
    {
        private const float ButtonWidth = 92f;
        private const float ToggleWidth = 170f;
        private const float Gap = 4f;
        private StaffWindow staff;
        private RectTransform leave;
        private RectTransform button;
        private float originalRight;
        private float lastWidth;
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
            if (staff != null && (current != staff || button == null))
                Detach();
            if (current != null && current.Window.Shown)
            {
                if (button == null)
                    Attach(current);
                LayoutButton();
            }
            if (editor != null && (staff == null || !staff.Window.Shown || !editor.IsVisible()))
                CloseEditor();
        }

        private void Attach(StaffWindow current)
        {
            staff = current;
            // The leave toggle stretches from Apply to Schedule. Its right
            // edge locates Schedule even when the toggle itself is hidden.
            leave = staff.LeaveWhenDone.GetComponent<RectTransform>();
            originalRight = leave.offsetMax.x;
            lastWidth = -1f;
            Button open = WindowManager.SpawnButton();
            open.GetComponentInChildren<Text>().text = "Coverage";
            open.onClick.AddListener(OpenEditor);
            button = open.GetComponent<RectTransform>();
            button.SetParent(leave.parent, false);
            button.anchorMin = button.anchorMax = leave.anchorMax;
            button.pivot = Vector2.one;
        }

        private void LayoutButton()
        {
            float width = ((RectTransform)leave.parent).rect.width;
            if (width == lastWidth)
                return;
            lastWidth = width;
            float available = width + originalRight - leave.offsetMin.x;
            float reserve = ButtonWidth + 2f * Gap;
            bool inline = available >= ToggleWidth + reserve;
            leave.offsetMax = new Vector2(originalRight - (inline ? reserve : 0f), leave.offsetMax.y);
            if (inline)
            {
                button.sizeDelta = new Vector2(ButtonWidth, leave.rect.height);
                button.anchoredPosition = new Vector2(originalRight - Gap, leave.offsetMax.y);
            }
            else
            {
                // At minimum width, use the right end of the Permanent label row.
                button.sizeDelta = new Vector2(ButtonWidth, 24f);
                button.anchoredPosition = new Vector2(staff.StaffList.rectTransform.offsetMax.x, leave.offsetMin.y - 2f);
            }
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
            if (button != null)
                Destroy(button.gameObject);
            if (leave != null)
                leave.offsetMax = new Vector2(originalRight, leave.offsetMax.y);
            button = null;
            leave = null;
            staff = null;
        }
    }
}
