using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QoLInc
{
    // Pointer-up may arrive after a market refresh or a pooled row rebind.
    // Never redirect a pending click to another product.
    internal class ReleasePress : MonoBehaviour, IPointerDownHandler
    {
        public ReleaseRow Target;
        private ReleaseRow pressed;

        public void OnPointerDown(PointerEventData data)
        {
            pressed = Target;
        }

        public bool Accept(ReleaseRow current)
        {
            ReleaseRow start = pressed;
            pressed = null;
            return current != null && (start == null || start.SameTarget(current));
        }
    }

    internal static class ManagerUI
    {
        public static RectTransform Panel(GameObject parent, string name)
        {
            RectTransform panel = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            panel.SetParent(parent.transform, false);
            panel.pivot = new Vector2(0, 1);
            return panel;
        }

        public static void Place(Component element, float x, float y, float width, float height)
        {
            WindowManager.SetElementDimension((RectTransform)element.transform,
                new Rect(x, y, width, height), Rect.zero);
        }

        public static Text Label(GameObject parent, int size, TextAnchor alignment)
        {
            Text label = WindowManager.SpawnLabel();
            label.transform.SetParent(parent.transform, false);
            label.alignment = alignment;
            label.supportRichText = false;
            label.fontSize = size;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 10;
            label.resizeTextMaxSize = size;
            label.raycastTarget = false;
            label.text = "";
            return label;
        }

        public static Button Button(GameObject parent, string title, UnityAction click)
        {
            Button button = WindowManager.SpawnButton();
            button.transform.SetParent(parent.transform, false);
            Text label = button.GetComponentInChildren<Text>(true);
            label.text = title;
            label.resizeTextForBestFit = true;
            label.resizeTextMaxSize = 14;
            label.resizeTextMinSize = 10;
            button.onClick.AddListener(click);
            return button;
        }

        public static Toggle Check(GameObject parent, string title)
        {
            Toggle check = WindowManager.SpawnCheckbox();
            check.transform.SetParent(parent.transform, false);
            Text label = check.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = title;
                label.fontSize = 13;
            }
            return check;
        }
    }

    internal class SalesBars
    {
        private readonly RectTransform root;
        private readonly Image[] bars = new Image[12];
        private readonly long[] samples = new long[12];

        public SalesBars(GameObject parent)
        {
            root = ManagerUI.Panel(parent, "Unit sales");
            for (int i = 0; i < bars.Length; i++)
            {
                bars[i] = ManagerUI.Panel(root.gameObject, "Month").gameObject.AddComponent<Image>();
                bars[i].raycastTarget = false;
            }
        }

        public void Bind(SoftwareProduct product, bool rival, float x, float y, float width, float height)
        {
            root.gameObject.SetActive(width > 0);
            if (width <= 0)
                return;
            ManagerUI.Place(root, x, y, width, height);
            Portfolio.Sales(product, samples);
            long peak = 1;
            foreach (long value in samples)
                peak = Math.Max(peak, value);
            float step = width / bars.Length;
            for (int i = 0; i < bars.Length; i++)
            {
                float h = samples[i] > 0 ? Math.Max(2, height * samples[i] / peak) : 1;
                bars[i].color = samples[i] == 0 ? new Color(0.45f, 0.49f, 0.46f, 0.5f) :
                    rival ? new Color(0.27f, 0.44f, 0.65f) : new Color(0.16f, 0.55f, 0.32f);
                ManagerUI.Place(bars[i], step * i, height - h, step - 1, h);
            }
        }
    }
}
