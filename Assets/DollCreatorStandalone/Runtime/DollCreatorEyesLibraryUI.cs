using UnityEngine;
using UnityEngine.UI;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Adds a Settings / Eyelashes subcategory switch to the existing Eyes page.
    /// The original morph sliders and iris color wheel remain intact.
    /// </summary>
    internal static class DollCreatorEyesLibraryUI
    {
        private static readonly Color ButtonColor = new Color(0.16f, 0.19f, 0.23f, 1f);
        private static readonly Color ActiveButtonColor = new Color(0.25f, 0.39f, 0.38f, 1f);
        private static readonly Color PanelColor = new Color(0.025f, 0.03f, 0.04f, 0.28f);

        public static void EnsureCreated(DollCreatorManager manager)
        {
            if (manager == null || manager.eyesPage == null) return;
            Transform page = manager.eyesPage.transform;
            if (page.Find("SUBTAB_EYES_SETTINGS") != null)
            {
                ApplyVisibility(manager);
                return;
            }

            Transform sliders = FindDescendant(page, "EYES_SLIDERS");
            if (sliders == null)
            {
                Debug.LogWarning("[Doll Creator] EYES_SLIDERS introuvable : la sous-catégorie Cils ne peut pas être créée.", manager);
                return;
            }

            manager.eyesSettingsPanel = sliders.gameObject;
            RectTransform slidersRect = sliders as RectTransform;
            if (slidersRect != null)
            {
                slidersRect.anchorMin = new Vector2(slidersRect.anchorMin.x, 0.43f);
                slidersRect.anchorMax = new Vector2(slidersRect.anchorMax.x, 0.875f);
                slidersRect.offsetMin = Vector2.zero;
                slidersRect.offsetMax = Vector2.zero;
            }

            CreateSubTab(manager, page, "SUBTAB_EYES_SETTINGS", "RÉGLAGES",
                new Vector2(0.035f, 0.905f), new Vector2(0.49f, 0.985f), false);
            CreateSubTab(manager, page, "SUBTAB_EYES_EYELASHES", "CILS",
                new Vector2(0.51f, 0.905f), new Vector2(0.965f, 0.985f), true);

            CreateEyelashesPanel(manager, page);
            ApplyVisibility(manager);
            if (manager.uiTheme != null) manager.uiTheme.ApplyThemeNow();
        }

        public static void ApplyVisibility(DollCreatorManager manager)
        {
            if (manager == null) return;
            if (manager.eyesSettingsPanel != null)
                manager.eyesSettingsPanel.SetActive(!manager.IsEyelashesSubTabActive);
            if (manager.eyelashesInventoryPanel != null)
                manager.eyelashesInventoryPanel.SetActive(manager.IsEyelashesSubTabActive);

            Transform page = manager.eyesPage != null ? manager.eyesPage.transform : null;
            if (page == null) return;
            SetButtonState(page.Find("SUBTAB_EYES_SETTINGS"), !manager.IsEyelashesSubTabActive);
            SetButtonState(page.Find("SUBTAB_EYES_EYELASHES"), manager.IsEyelashesSubTabActive);
        }

        private static void SetButtonState(Transform buttonTransform, bool active)
        {
            if (buttonTransform == null) return;
            Image image = buttonTransform.GetComponent<Image>();
            if (image != null) image.color = active ? ActiveButtonColor : ButtonColor;
        }

        private static void CreateSubTab(DollCreatorManager manager, Transform parent, string name, string label,
            Vector2 anchorMin, Vector2 anchorMax, bool eyelashes)
        {
            GameObject tabObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            tabObject.transform.SetParent(parent, false);

            RectTransform rect = tabObject.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image image = tabObject.GetComponent<Image>();
            image.color = eyelashes ? ButtonColor : ActiveButtonColor;

            Button button = tabObject.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => manager.ShowEyesSubTab(eyelashes));

            GameObject textObject = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            textObject.transform.SetParent(tabObject.transform, false);
            RectTransform textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(5f, 2f);
            textRect.offsetMax = new Vector2(-5f, -2f);

            Text text = textObject.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 12;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.text = label;
            text.raycastTarget = false;
        }

        private static void CreateEyelashesPanel(DollCreatorManager manager, Transform parent)
        {
            GameObject panelObject = new GameObject("EYELASHES_INVENTORY_PANEL",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            panelObject.transform.SetParent(parent, false);

            RectTransform panelRect = panelObject.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.035f, 0.43f);
            panelRect.anchorMax = new Vector2(0.965f, 0.875f);
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
            panelRect.localScale = Vector3.one;

            panelObject.GetComponent<Image>().color = PanelColor;
            manager.eyelashesInventoryPanel = panelObject;

            GameObject scrollObject = new GameObject("EyelashesScroll",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ScrollRect));
            scrollObject.transform.SetParent(panelObject.transform, false);
            RectTransform scrollRect = scrollObject.GetComponent<RectTransform>();
            Stretch(scrollRect, 4f, 4f, 4f, 4f);
            scrollObject.GetComponent<Image>().color = new Color(0.02f, 0.025f, 0.035f, 0.32f);

            GameObject viewportObject = new GameObject("Viewport",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
            viewportObject.transform.SetParent(scrollObject.transform, false);
            RectTransform viewport = viewportObject.GetComponent<RectTransform>();
            Stretch(viewport, 3f, 3f, 3f, 3f);
            viewportObject.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
            viewportObject.GetComponent<Mask>().showMaskGraphic = false;

            GameObject contentObject = new GameObject("Content",
                typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            contentObject.transform.SetParent(viewportObject.transform, false);
            RectTransform content = contentObject.GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            GridLayoutGroup gridLayout = contentObject.GetComponent<GridLayoutGroup>();
            gridLayout.padding = new RectOffset(10, 10, 10, 10);
            gridLayout.spacing = new Vector2(8f, 8f);
            gridLayout.cellSize = new Vector2(manager.inventoryCardWidth, manager.inventoryCardHeight);
            gridLayout.startCorner = GridLayoutGroup.Corner.UpperLeft;
            gridLayout.startAxis = GridLayoutGroup.Axis.Horizontal;
            gridLayout.childAlignment = TextAnchor.UpperCenter;
            gridLayout.constraint = GridLayoutGroup.Constraint.Flexible;

            ContentSizeFitter fitter = contentObject.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scroll = scrollObject.GetComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 22f;
            manager.eyelashesInventoryGrid = content;

            GameObject emptyObject = new GameObject("EyelashesEmptyState",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            emptyObject.transform.SetParent(viewportObject.transform, false);
            RectTransform emptyRect = emptyObject.GetComponent<RectTransform>();
            Stretch(emptyRect, 12f, 12f, 12f, 12f);

            Text empty = emptyObject.GetComponent<Text>();
            empty.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            empty.fontSize = 14;
            empty.alignment = TextAnchor.MiddleCenter;
            empty.color = new Color(0.72f, 0.75f, 0.78f);
            empty.text = "Aucun cil dans la bibliothèque.\nAjoute les prefabs dans DollCreatorManager > Bibliothèque d’assets > Cils.";
            empty.raycastTarget = false;
            manager.eyelashesEmptyState = empty;
        }

        private static Transform FindDescendant(Transform root, string name)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child.name == name) return child;
                Transform nested = FindDescendant(child, name);
                if (nested != null) return nested;
            }
            return null;
        }

        private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }
    }
}
