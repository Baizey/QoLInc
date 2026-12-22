using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace QoLInc
{
    internal abstract class MarketWindow
    {
        protected GUIWindow window;
        public abstract void Open();
        public abstract void Update();

        public bool Visible()
        {
            return window != null && window.Shown;
        }

        public void Close()
        {
            if (window != null) window.Close();
            window = null;
        }
    }

    internal class MarketTool
    {
        private readonly string title;
        private readonly string description;
        private readonly Func<MarketWindow> create;
        private HUD hud;
        private MainBottomButton launcher;
        private MarketWindow manager;

        public MarketTool(string title, string description, Func<MarketWindow> create)
        {
            this.title = title;
            this.description = description;
            this.create = create;
        }

        public void Update(HUD current)
        {
            if (hud != current)
            {
                Detach();
                if (current.BottomPanels.Count == 0 || current.SearchPanel == null)
                    return;
                Attach(current);
            }
            if (manager != null && manager.Visible())
                manager.Update();
            else
                manager = null;
        }

        private static string MarketPanel(HUD current)
        {
            string fallback = null;
            foreach (KeyValuePair<string, RectTransform> panel in current.BottomPanels)
            {
                if (panel.Key.IndexOf("Market", StringComparison.OrdinalIgnoreCase) >= 0)
                    fallback = panel.Key;
                foreach (MainBottomButton entry in panel.Value.GetComponentsInChildren<MainBottomButton>(true))
                {
                    GUIToolTipper tip = entry.GetComponent<GUIToolTipper>();
                    if (tip != null && tip.ToolTipValue == "MainPlayerRelease")
                        return panel.Key;
                    if (entry.Button == null)
                        continue;
                    Button.ButtonClickedEvent click = entry.Button.onClick;
                    for (int i = 0; i < click.GetPersistentEventCount(); i++)
                        if (click.GetPersistentMethodName(i) == "MyReleasesButton")
                            return panel.Key;
                }
            }
            return fallback;
        }

        private void Attach(HUD current)
        {
            hud = current;
            string panel = MarketPanel(hud);
            Sprite icon = ObjectDatabase.GetIcon("Software", true);
            if (panel == null)
            {
                // Don't create an extra bottom panel on an unfamiliar HUD.
                hud.SearchPanel.AddSearchItem(this, title, Toggle, icon, false, false);
                return;
            }
            launcher = hud.AddBottomButton(panel, title, description, icon);
            launcher.Button.onClick.AddListener(Toggle);
            GUIToolTipper tip = launcher.GetComponent<GUIToolTipper>();
            tip.Localize = false;
            tip.OnlyLocalizeDescription = false;
            tip.UpdateTip();
        }

        private void Toggle()
        {
            if (!QoLMeta.Playing() || HUD.Instance != hud)
                return;
            if (manager != null && manager.Visible())
            {
                manager.Close();
                return;
            }
            manager = create();
            manager.Open();
        }

        public void Detach()
        {
            if (manager != null)
                manager.Close();
            manager = null;
            if (hud != null)
            {
                if (hud.SearchPanel != null)
                    hud.SearchPanel.RemoveSearchItem(launcher == null ? (object)this : launcher);
                if (launcher != null)
                {
                    hud.BottomButtons.Remove(launcher);
                    launcher.Button.onClick.RemoveListener(Toggle);
                    launcher.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(launcher.gameObject);
                    if (hud.isActiveAndEnabled)
                        hud.UpdateButtonCounterPositions();
                }
            }
            launcher = null;
            hud = null;
        }
    }
}
