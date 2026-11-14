using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Adds a Presets tab and a small runtime library browser to the existing Creator UI.
    /// The appearance JSON format and storage location are shared with DollCreatorManager.
    /// </summary>
    internal static class DollCreatorPresetLibraryUI
    {
        private sealed class PresetRow
        {
            public string path;
            public string name;
            public string savedUtc;
        }

        private static readonly Color PageColor = new Color(0.055f, 0.065f, 0.075f, 0.97f);
        private static readonly Color ButtonColor = new Color(0.17f, 0.19f, 0.21f, 1f);
        private static readonly Color HighlightColor = new Color(0.29f, 0.43f, 0.42f, 1f);

        public static void EnsureCreated(DollCreatorManager manager)
        {
            if (manager == null || manager.presetsPage != null) return;

            Transform panel = manager.facePage != null
                ? manager.facePage.transform.parent
                : (manager.bodyPage != null ? manager.bodyPage.transform.parent : null);

            if (panel == null)
            {
                Debug.LogWarning("[Doll Creator] Impossible de créer l'onglet Presets : Customization Panel introuvable.", manager);
                return;
            }

            CreatePresetTab(manager, panel);
            CreatePresetPage(manager, panel);
            Refresh(manager);
        }

        public static void Refresh(DollCreatorManager manager)
        {
            if (manager == null || manager.presetsListRoot == null) return;

            for (int i = manager.presetsListRoot.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(manager.presetsListRoot.GetChild(i).gameObject);

            List<PresetRow> rows = ReadPresetRows(manager.GetSavedCharacterFiles());
            rows.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));

            if (manager.presetsStatusText != null)
            {
                manager.presetsStatusText.text = rows.Count == 0
                    ? "Le pool est vide. Termine une Doll puis ajoute-la ici."
                    : rows.Count + " preset(s) dans le pool. Clique sur une fiche pour l'appliquer au personnage.";
            }

            if (rows.Count == 0)
            {
                Text empty = CreateText("EmptyState", manager.presetsListRoot,
                    "Aucun preset disponible pour le moment.",
                    TextAnchor.MiddleCenter, 14, new Color(0.72f, 0.75f, 0.78f));
                LayoutElement emptyLayout = empty.gameObject.AddComponent<LayoutElement>();
                emptyLayout.preferredHeight = 72f;
                return;
            }

            for (int i = 0; i < rows.Count; i++)
                CreatePresetRow(manager, rows[i]);
        }

        private static List<PresetRow> ReadPresetRows(List<string> paths)
        {
            List<PresetRow> result = new List<PresetRow>();
            if (paths == null) return result;

            for (int i = 0; i < paths.Count; i++)
            {
                string path = paths[i];
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;

                try
                {
                    DollCreatorAppearanceFile file = JsonUtility.FromJson<DollCreatorAppearanceFile>(File.ReadAllText(path));
                    if (file == null) continue;

                    result.Add(new PresetRow
                    {
                        path = path,
                        name = string.IsNullOrWhiteSpace(file.characterName)
                            ? Path.GetFileNameWithoutExtension(path)
                            : file.characterName,
                        savedUtc = file.savedUtc
                    });
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Doll Creator] Fichier de preset ignoré : " + Path.GetFileName(path) + " — " + exception.Message);
                }
            }

            return result;
        }

        private static void CreatePresetTab(DollCreatorManager manager, Transform panel)
        {
            List<RectTransform> tabs = new List<RectTransform>();
            for (int i = 0; i < panel.childCount; i++)
            {
                Transform child = panel.GetChild(i);
                if (child == null || !child.name.StartsWith("TAB_", StringComparison.Ordinal)) continue;
                if (child.GetComponent<Button>() == null) continue;
                RectTransform rect = child as RectTransform;
                if (rect != null) tabs.Add(rect);
            }

            tabs.Sort((a, b) => a.anchorMin.x.CompareTo(b.anchorMin.x));
            if (tabs.Count == 0) return;

            RectTransform reference = tabs[0];
            Image sourceImage = reference.GetComponent<Image>();
            Button sourceButton = reference.GetComponent<Button>();
            Text sourceText = reference.GetComponentInChildren<Text>(true);

            const float left = 0.035f;
            const float right = 0.961f;
            const float gap = 0.008f;
            float width = (right - left - gap * 5f) / 6f;

            for (int i = 0; i < tabs.Count; i++)
            {
                SetTabRect(tabs[i], left + i * (width + gap), width);
                Text existingLabel = tabs[i].GetComponentInChildren<Text>(true);
                if (existingLabel != null && tabs[i].name.IndexOf("VÊTEMENTS", StringComparison.OrdinalIgnoreCase) >= 0)
                    existingLabel.text = "TENUES";
            }

            GameObject tabObject = new GameObject("TAB_PRESETS", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            tabObject.transform.SetParent(panel, false);
            RectTransform tabRect = tabObject.GetComponent<RectTransform>();
            SetTabRect(tabRect, left + 5f * (width + gap), width);

            Image image = tabObject.GetComponent<Image>();
            if (sourceImage != null)
            {
                image.sprite = sourceImage.sprite;
                image.type = sourceImage.type;
                image.color = sourceImage.color;
                image.material = sourceImage.material;
                image.preserveAspect = sourceImage.preserveAspect;
            }
            else
            {
                image.color = ButtonColor;
            }

            Button button = tabObject.GetComponent<Button>();
            button.targetGraphic = image;
            if (sourceButton != null)
            {
                button.transition = sourceButton.transition;
                button.colors = sourceButton.colors;
                button.navigation = sourceButton.navigation;
            }
            button.onClick.AddListener(() => manager.ShowMainTab(DollCreatorMainTab.Presets));

            GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            labelObject.transform.SetParent(tabObject.transform, false);
            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            Stretch(labelRect, 5f, 2f, 5f, 2f);

            Text label = labelObject.GetComponent<Text>();
            label.font = sourceText != null && sourceText.font != null
                ? sourceText.font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = sourceText != null ? Mathf.Min(sourceText.fontSize, 13) : 12;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.color = sourceText != null ? sourceText.color : Color.white;
            label.raycastTarget = false;
            label.text = "PRESETS";
        }

        private static void CreatePresetPage(DollCreatorManager manager, Transform panel)
        {
            GameObject pageObject = new GameObject("PRESETS_PAGE", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            pageObject.transform.SetParent(panel, false);
            RectTransform page = pageObject.GetComponent<RectTransform>();
            page.anchorMin = new Vector2(0.035f, 0.16f);
            page.anchorMax = new Vector2(0.965f, 0.82f);
            page.offsetMin = Vector2.zero;
            page.offsetMax = Vector2.zero;
            page.localScale = Vector3.one;
            page.localRotation = Quaternion.identity;

            Image background = pageObject.GetComponent<Image>();
            background.color = PageColor;

            manager.presetsPage = pageObject;
            manager.presetsPage.SetActive(false);

            CreateText("PresetsTitle", page, "DOLL PRESETS", TextAnchor.MiddleLeft, 18, Color.white,
                new Vector2(0.035f, 0.895f), new Vector2(0.965f, 0.985f), FontStyle.Bold);

            CreateText("PresetsDescription", page,
                "Les Dolls terminées sont enregistrées ici et peuvent réapparaître dans le décor.",
                TextAnchor.MiddleLeft, 11, new Color(0.73f, 0.77f, 0.79f),
                new Vector2(0.035f, 0.835f), new Vector2(0.965f, 0.895f));

            CreatePresetNameInput(manager, page);
            CreateActionButton("AddCurrentDollToPool", page, "AJOUTER AU POOL",
                new Vector2(0.69f, 0.755f), new Vector2(0.965f, 0.825f),
                () => AddCurrentAppearance(manager));

            manager.presetsStatusText = CreateText("PoolStatus", page, string.Empty,
                TextAnchor.MiddleLeft, 10, new Color(0.64f, 0.82f, 0.76f),
                new Vector2(0.035f, 0.695f), new Vector2(0.965f, 0.75f));

            GameObject scrollObject = new GameObject("PresetPoolScroll", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ScrollRect));
            scrollObject.transform.SetParent(page, false);
            RectTransform scrollRectTransform = scrollObject.GetComponent<RectTransform>();
            scrollRectTransform.anchorMin = new Vector2(0.035f, 0.035f);
            scrollRectTransform.anchorMax = new Vector2(0.965f, 0.685f);
            scrollRectTransform.offsetMin = Vector2.zero;
            scrollRectTransform.offsetMax = Vector2.zero;

            Image scrollBackground = scrollObject.GetComponent<Image>();
            scrollBackground.color = new Color(0.025f, 0.03f, 0.035f, 0.45f);

            GameObject viewportObject = new GameObject("Viewport", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
            viewportObject.transform.SetParent(scrollObject.transform, false);
            RectTransform viewport = viewportObject.GetComponent<RectTransform>();
            Stretch(viewport, 4f, 4f, 4f, 4f);
            Image viewportImage = viewportObject.GetComponent<Image>();
            viewportImage.color = new Color(1f, 1f, 1f, 0.015f);
            viewportObject.GetComponent<Mask>().showMaskGraphic = false;

            GameObject contentObject = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentObject.transform.SetParent(viewportObject.transform, false);
            RectTransform content = contentObject.GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            VerticalLayoutGroup layout = contentObject.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(7, 7, 7, 7);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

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

            manager.presetsListRoot = content;
        }

        private static void CreatePresetNameInput(DollCreatorManager manager, Transform parent)
        {
            GameObject fieldObject = new GameObject("PresetNameInput", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(InputField));
            fieldObject.transform.SetParent(parent, false);
            RectTransform rect = fieldObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.035f, 0.755f);
            rect.anchorMax = new Vector2(0.675f, 0.825f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image background = fieldObject.GetComponent<Image>();
            background.color = ButtonColor;

            GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            textObject.transform.SetParent(fieldObject.transform, false);
            RectTransform textRect = textObject.GetComponent<RectTransform>();
            Stretch(textRect, 8f, 3f, 8f, 3f);

            Text value = textObject.GetComponent<Text>();
            value.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            value.fontSize = 12;
            value.color = Color.white;
            value.alignment = TextAnchor.MiddleLeft;
            value.supportRichText = false;
            value.horizontalOverflow = HorizontalWrapMode.Wrap;
            value.verticalOverflow = VerticalWrapMode.Truncate;

            GameObject placeholderObject = new GameObject("Placeholder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            placeholderObject.transform.SetParent(fieldObject.transform, false);
            RectTransform placeholderRect = placeholderObject.GetComponent<RectTransform>();
            Stretch(placeholderRect, 8f, 3f, 8f, 3f);

            Text placeholder = placeholderObject.GetComponent<Text>();
            placeholder.font = value.font;
            placeholder.fontSize = value.fontSize;
            placeholder.fontStyle = FontStyle.Italic;
            placeholder.color = new Color(0.65f, 0.68f, 0.7f, 0.8f);
            placeholder.alignment = TextAnchor.MiddleLeft;
            placeholder.text = "Nom de la Doll";
            placeholder.raycastTarget = false;

            InputField input = fieldObject.GetComponent<InputField>();
            input.targetGraphic = background;
            input.textComponent = value;
            input.placeholder = placeholder;
            input.lineType = InputField.LineType.SingleLine;
            input.characterLimit = 48;
            input.text = string.IsNullOrWhiteSpace(manager.characterName) ? "Doll" : manager.characterName;
            manager.presetNameInput = input;
        }

        private static void AddCurrentAppearance(DollCreatorManager manager)
        {
            if (manager == null) return;
            string name = manager.presetNameInput != null ? manager.presetNameInput.text : manager.characterName;
            if (string.IsNullOrWhiteSpace(name)) name = "Doll";

            try
            {
                string path = manager.AddCurrentAppearanceToPool(name);
                Refresh(manager);
                if (manager.presetsStatusText != null)
                    manager.presetsStatusText.text = "Preset ajouté au pool : " + Path.GetFileName(path);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, manager);
                if (manager.presetsStatusText != null)
                    manager.presetsStatusText.text = "Échec de sauvegarde : " + exception.Message;
            }
        }

        private static void CreatePresetRow(DollCreatorManager manager, PresetRow row)
        {
            GameObject buttonObject = new GameObject("Preset_" + Path.GetFileNameWithoutExtension(row.path),
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
            buttonObject.transform.SetParent(manager.presetsListRoot, false);

            Image background = buttonObject.GetComponent<Image>();
            background.color = ButtonColor;

            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = background;
            ColorBlock colors = button.colors;
            colors.highlightedColor = HighlightColor;
            colors.pressedColor = Color.Lerp(HighlightColor, Color.black, 0.25f);
            button.colors = colors;

            LayoutElement layout = buttonObject.GetComponent<LayoutElement>();
            layout.minHeight = 54f;
            layout.preferredHeight = 58f;
            layout.flexibleWidth = 1f;

            string dateLabel = string.Empty;
            if (DateTime.TryParse(row.savedUtc, out DateTime saved))
                dateLabel = saved.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

            Text label = CreateText("Label", buttonObject.transform,
                string.IsNullOrEmpty(dateLabel) ? row.name : row.name + "   ·   " + dateLabel,
                TextAnchor.MiddleLeft, 12, Color.white,
                new Vector2(0.035f, 0.05f), new Vector2(0.965f, 0.95f), FontStyle.Normal);

            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            button.onClick.AddListener(() =>
            {
                bool loaded = manager.LoadPresetAsNewCharacter(row.path);
                if (loaded && manager.presetNameInput != null)
                    manager.presetNameInput.text = row.name;
                Refresh(manager);
                if (manager.presetsStatusText != null)
                    manager.presetsStatusText.text = loaded
                        ? "Preset chargé : " + row.name
                        : "Impossible de charger : " + row.name;
            });
        }

        private static void CreateActionButton(string name, Transform parent, string label,
            Vector2 anchorMin, Vector2 anchorMax, Action action)
        {
            GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            RectTransform rect = buttonObject.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image image = buttonObject.GetComponent<Image>();
            image.color = HighlightColor;

            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => action?.Invoke());

            Text text = CreateText("Label", buttonObject.transform, label,
                TextAnchor.MiddleCenter, 10, Color.white,
                Vector2.zero, Vector2.one, FontStyle.Bold);
            text.raycastTarget = false;
        }

        private static Text CreateText(string name, Transform parent, string value, TextAnchor alignment,
            int fontSize, Color color, Vector2? anchorMin = null, Vector2? anchorMax = null,
            FontStyle style = FontStyle.Normal)
        {
            GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            textObject.transform.SetParent(parent, false);
            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin ?? Vector2.zero;
            rect.anchorMax = anchorMax ?? Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Text text = textObject.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = alignment;
            text.color = color;
            text.text = value;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        private static void SetTabRect(RectTransform rect, float x, float width)
        {
            rect.anchorMin = new Vector2(x, 0.84f);
            rect.anchorMax = new Vector2(x + width, 0.91f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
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
