using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Events;

namespace Project.CharacterCreator
{
    [DisallowMultipleComponent]
    public sealed class CharacterCreatorController : MonoBehaviour
    {
        public enum PartSlotGroup
        {
            Appearance = 0,
            Clothing = 1
        }

        public enum ClothingSlotType
        {
            None = 0,
            Shoes = 1,
            Bottom = 2,
            Top = 3,
            Outfit = 4,
            Accessories = 5
        }

        [Serializable]
        public sealed class BlendShapeTarget
        {
            public SkinnedMeshRenderer renderer;
            [Tooltip("Nom exact du BlendShape dans le mesh.")]
            public string blendShapeName;
        }

        [Serializable]
        public sealed class BlendShapeControl
        {
            [Tooltip("Identifiant stable, sans espace. Il est utilisé par les sliders et la sauvegarde.")]
            public string id;
            public string displayName;
            public float minValue;
            public float maxValue = 100f;
            public float defaultValue;
            public List<BlendShapeTarget> targets = new List<BlendShapeTarget>();
        }

        [Serializable]
        public sealed class PartOption
        {
            [Tooltip("Identifiant stable utilisé par les boutons et la sauvegarde.")]
            public string id;
            public string displayName;
            public GameObject prefab;
            public Sprite icon;
        }

        [Serializable]
        public sealed class PartSlot
        {
            [Tooltip("Identifiant unique et stable, utilisé par les boutons UGUI et la sauvegarde.")]
            public string id;
            public string displayName;
            [Tooltip("Permet de séparer les slots d'apparence (cheveux/yeux) des slots de vêtements dans l'Inspector.")]
            public PartSlotGroup group = PartSlotGroup.Appearance;
            [Tooltip("Catégorie utilisée pour organiser le deuxième onglet Vêtements.")]
            public ClothingSlotType clothingType = ClothingSlotType.None;
            [Tooltip("Quand une option de ce slot est sélectionnée, les slots listés ici sont vidés. Exemple : Outfits vide Tops et Bottoms.")]
            public string[] clearOtherSlotIdsWhenSelected;
            [Tooltip("Point d'attache du mesh ou prefab sélectionné.")]
            public Transform mount;
            [Tooltip("Objets déjà présents dans le prefab Princess et remplacés par les options de ce slot.")]
            public GameObject[] originalPartsToDisable;
            [Tooltip("Objets originaux à réactiver si l'option sélectionnée est vide ou vaut None.")]
            public bool restoreOriginalPartsWhenEmpty = true;
            [Tooltip("Propriété couleur utilisée si un canal de couleur cible ce slot.")]
            public string colorPropertyName = "_BaseColor";
            [Min(-1)] public int colorMaterialIndex = -1;
            public string defaultOptionId;
            public List<PartOption> options = new List<PartOption>();
        }

        [Serializable]
        public sealed class ColorTarget
        {
            public Renderer renderer;
            [Tooltip("Nom de propriété shader, par exemple _BaseColor ou _Color.")]
            public string propertyName = "_BaseColor";
            [Tooltip("-1 applique le bloc à tout le renderer ; sinon index du matériau.")]
            public int materialIndex = -1;
        }

        [Serializable]
        public sealed class ColorChannel
        {
            [Tooltip("Identifiant stable : Skin, Hair, Eyes...")]
            public string id;
            public string displayName;
            public Color defaultColor = Color.white;
            [Tooltip("Si désactivé, conserve la couleur originale du matériau au démarrage. La roue peut ensuite appliquer une nouvelle teinte.")]
            public bool applyDefaultColorOnInitialize;
            public List<ColorTarget> explicitTargets = new List<ColorTarget>();
            [Tooltip("Les renderers des slots actifs recevront aussi cette couleur. Configurer le nom du slot, pas son nom affiché.")]
            public string[] applyToPartSlotIds;
            [Tooltip("Propriété shader utilisée pour les renderers des slots listés ci-dessus.")]
            public string partSlotColorPropertyName = "_BaseColor";
            [Min(-1)] public int partSlotMaterialIndex = -1;
        }

        [Header("Character")]
        [SerializeField] private Transform characterRoot;
        [SerializeField] private Transform skeletonRoot;
        [SerializeField] private bool applyDefaultsOnStart = true;

        [Header("Modular parts")]
        [SerializeField] private List<PartSlot> partSlots = new List<PartSlot>();

        [Header("BlendShapes (add as many as needed)")]
        [SerializeField] private List<BlendShapeControl> blendShapeControls = new List<BlendShapeControl>();

        [Header("Colors")]
        [SerializeField] private List<ColorChannel> colorChannels = new List<ColorChannel>();

        [Header("Confirmation save")]
        [SerializeField] private string appearanceFileName = "character_appearance.json";
        [SerializeField] private UnityEvent onAppearanceConfirmed;
        [SerializeField] private bool logSaveOperations = true;

        private readonly Dictionary<string, GameObject> activePartInstances = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> currentPartIds = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, float> currentBlendShapeValues = new Dictionary<string, float>(StringComparer.Ordinal);
        private readonly Dictionary<string, Color> currentColors = new Dictionary<string, Color>(StringComparer.Ordinal);
        // Unity 6.4+ uses EntityId (64-bit) for runtime object identity.
        // Keep the full EntityId as the dictionary key; do not convert it to int or a hash.
        private readonly Dictionary<EntityId, Dictionary<int, MaterialPropertyBlock>> propertyBlockCache =
            new Dictionary<EntityId, Dictionary<int, MaterialPropertyBlock>>();
        private readonly Dictionary<EntityId, HashSet<string>> warnedColorTargets =
            new Dictionary<EntityId, HashSet<string>>();
        private readonly HashSet<string> explicitlySetColorChannels = new HashSet<string>(StringComparer.Ordinal);
        private bool initialized;

        public event Action<string, string> PartChanged;

        public Transform CharacterRoot { get { return characterRoot != null ? characterRoot : transform; } }
        public Transform SkeletonRoot { get { return skeletonRoot != null ? skeletonRoot : CharacterRoot; } }
        public IReadOnlyList<PartSlot> PartSlots { get { return partSlots; } }
        public IReadOnlyList<BlendShapeControl> BlendShapeControls { get { return blendShapeControls; } }
        public IReadOnlyList<ColorChannel> ColorChannels { get { return colorChannels; } }

        private void Awake()
        {
            Initialize();
        }

        private void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(appearanceFileName))
                appearanceFileName = "character_appearance.json";
            appearanceFileName = Path.GetFileName(appearanceFileName);
            SanitizeSerializedValues();
        }

        private void SanitizeSerializedValues()
        {
            if (partSlots == null) partSlots = new List<PartSlot>();
            if (blendShapeControls == null) blendShapeControls = new List<BlendShapeControl>();
            if (colorChannels == null) colorChannels = new List<ColorChannel>();

            for (int i = 0; i < blendShapeControls.Count; i++)
            {
                BlendShapeControl control = blendShapeControls[i];
                if (control == null) continue;

                // Mathf.Clamp does not repair NaN: reject non-finite serialized values first.
                if (!IsFinite(control.minValue)) control.minValue = -100f;
                control.minValue = Mathf.Clamp(control.minValue, -100f, 1000f);

                if (!IsFinite(control.maxValue)) control.maxValue = 100f;
                control.maxValue = Mathf.Clamp(control.maxValue, control.minValue, 1000f);

                if (!IsFinite(control.defaultValue)) control.defaultValue = 0f;
                control.defaultValue = Mathf.Clamp(control.defaultValue, control.minValue, control.maxValue);
            }

            for (int i = 0; i < colorChannels.Count; i++)
            {
                ColorChannel channel = colorChannels[i];
                if (channel != null && !IsFinite(channel.defaultColor))
                    channel.defaultColor = Color.white;
            }
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Color value)
        {
            return IsFinite(value.r) && IsFinite(value.g) && IsFinite(value.b) && IsFinite(value.a);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(Quaternion value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z) && IsFinite(value.w);
        }

        private static bool IsReasonable(Vector3 value)
        {
            const float maximumMagnitude = 1000000f;
            return IsFinite(value) && Mathf.Abs(value.x) <= maximumMagnitude &&
                   Mathf.Abs(value.y) <= maximumMagnitude && Mathf.Abs(value.z) <= maximumMagnitude;
        }

        /// <summary>
        /// Manual diagnostic for Invalid AABB / non-finite sorting assertions.
        /// Select this component's context menu and run the diagnostic; it never edits the model.
        /// </summary>
        [ContextMenu("Diagnostiquer les Transform et les Bounds")]
        private void DiagnoseCharacterGeometry()
        {
            Transform root = characterRoot != null ? characterRoot : transform;
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            int invalidCount = 0;

            for (int i = 0; i < transforms.Length; i++)
            {
                Transform current = transforms[i];
                if (current == null) continue;

                bool invalidTransform = !IsReasonable(current.localPosition) ||
                                        !IsReasonable(current.position) ||
                                        !IsReasonable(current.localScale) ||
                                        !IsFinite(current.localRotation) ||
                                        !IsFinite(current.lossyScale);
                if (invalidTransform)
                {
                    invalidCount++;
                    Debug.LogError("[Character Creator] Transform non fini ou démesuré : " + GetHierarchyPath(root, current), current);
                }
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                Bounds worldBounds = renderer.bounds;
                if (!IsReasonable(worldBounds.center) || !IsReasonable(worldBounds.extents))
                {
                    invalidCount++;
                    Debug.LogError("[Character Creator] Bounds monde invalides : " + GetHierarchyPath(root, renderer.transform), renderer);
                }

                SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
                if (skinned != null && skinned.sharedMesh != null)
                {
                    Bounds meshBounds = skinned.sharedMesh.bounds;
                    if (!IsReasonable(meshBounds.center) || !IsReasonable(meshBounds.extents))
                    {
                        invalidCount++;
                        Debug.LogError("[Character Creator] Bounds du mesh invalides : " + GetHierarchyPath(root, renderer.transform), renderer);
                    }
                }
            }

            if (invalidCount == 0)
                Debug.Log("[Character Creator] Diagnostic terminé : aucun Transform ou Bounds non fini/démesuré détecté sous '" + root.name + "'.", this);
            else
                Debug.LogError("[Character Creator] Diagnostic terminé : " + invalidCount + " anomalie(s) détectée(s). Corrige les Transform / meshes signalés avant de relancer la prévisualisation.", this);
        }

        private static string GetHierarchyPath(Transform root, Transform target)
        {
            if (root == null || target == null) return "<inconnu>";
            if (root == target) return root.name;
            List<string> segments = new List<string>();
            Transform current = target;
            while (current != null && current != root)
            {
                segments.Add(current.name);
                current = current.parent;
            }
            segments.Reverse();
            return root.name + "/" + string.Join("/", segments.ToArray());
        }

        public void Initialize()
        {
            if (initialized) return;
            SanitizeSerializedValues();
            initialized = true;

            if (applyDefaultsOnStart)
                ApplyDefaults();
            else
                RebuildRuntimeStateFromCurrentModel();
        }

        public void ApplyDefaults()
        {
            EnsureDictionaries();
            explicitlySetColorChannels.Clear();

            for (int i = 0; i < partSlots.Count; i++)
            {
                PartSlot slot = partSlots[i];
                if (slot == null || string.IsNullOrWhiteSpace(slot.id)) continue;

                if (!string.IsNullOrWhiteSpace(slot.defaultOptionId))
                    SetPart(slot.id, slot.defaultOptionId);
                else
                {
                    SetPart(slot.id, string.Empty);
                    currentPartIds[slot.id] = string.Empty;
                }
            }

            for (int i = 0; i < blendShapeControls.Count; i++)
            {
                BlendShapeControl control = blendShapeControls[i];
                if (control == null || string.IsNullOrWhiteSpace(control.id)) continue;
                SetBlendShape(control.id, control.defaultValue);
            }

            for (int i = 0; i < colorChannels.Count; i++)
            {
                ColorChannel channel = colorChannels[i];
                if (channel == null || string.IsNullOrWhiteSpace(channel.id)) continue;

                if (channel.applyDefaultColorOnInitialize)
                    SetColor(channel.id, channel.defaultColor);
                else
                    currentColors.Remove(channel.id);
            }
        }

        public bool SetPart(string slotId, string optionId)
        {
            return SetPartInternal(slotId, optionId, true);
        }

        private bool SetPartInternal(string slotId, string optionId, bool applyExclusions)
        {
            PartSlot slot = FindPartSlot(slotId);
            if (slot == null)
            {
                Debug.LogWarning("[Character Creator] Slot introuvable : " + slotId, this);
                return false;
            }

            PartOption option = null;
            if (!string.IsNullOrWhiteSpace(optionId))
            {
                option = FindPartOption(slot, optionId);
                if (option == null)
                {
                    Debug.LogWarning("[Character Creator] Option '" + optionId + "' introuvable dans le slot '" + slotId + "'.", this);
                    return false;
                }
            }

            // Instantiate and validate the new part before clearing any other slot.
            // If its mount is missing, the current outfit remains untouched.
            GameObject newInstance = null;
            if (option != null && option.prefab != null)
            {
                if (slot.mount == null)
                {
                    Debug.LogError("[Character Creator] Aucun mount assigné pour le slot '" + slot.id + "'.", this);
                    return false;
                }

                newInstance = Instantiate(option.prefab, slot.mount, false);
                newInstance.name = option.prefab.name + " (Character Creator)";
                RemapSkinnedMeshBones(newInstance);
            }

            // Outfit slots can clear tops and bottoms; selecting a top or bottom
            // can clear the outfit slot. The clear operation never recurses.
            if (applyExclusions && option != null && slot.clearOtherSlotIdsWhenSelected != null)
            {
                for (int i = 0; i < slot.clearOtherSlotIdsWhenSelected.Length; i++)
                {
                    string excludedSlotId = slot.clearOtherSlotIdsWhenSelected[i];
                    if (string.IsNullOrWhiteSpace(excludedSlotId) || string.Equals(excludedSlotId, slot.id, StringComparison.Ordinal))
                        continue;

                    PartSlot excludedSlot = FindPartSlot(excludedSlotId);
                    if (excludedSlot == null)
                    {
                        Debug.LogWarning("[Character Creator] Le slot exclusif '" + excludedSlotId + "' référencé par '" + slot.id + "' n'existe pas.", this);
                        continue;
                    }

                    SetPartInternal(excludedSlotId, string.Empty, false);
                }
            }

            GameObject previous;
            if (activePartInstances.TryGetValue(slot.id, out previous) && previous != null)
                Destroy(previous);

            if (newInstance != null)
            {
                activePartInstances[slot.id] = newInstance;
                SetOriginalPartsActive(slot, false);
                ApplyCurrentColorsToSlot(slot.id, newInstance);
            }
            else
            {
                activePartInstances.Remove(slot.id);
                SetOriginalPartsActive(slot, slot.restoreOriginalPartsWhenEmpty);
            }

            currentPartIds[slot.id] = option != null ? option.id : string.Empty;
            if (PartChanged != null) PartChanged(slot.id, currentPartIds[slot.id]);
            return true;
        }

        public bool IsPartSelected(string slotId, string optionId)
        {
            string current;
            return currentPartIds.TryGetValue(slotId, out current) && string.Equals(current, optionId, StringComparison.Ordinal);
        }

        public bool TryGetPartSlot(string slotId, out PartSlot slot)
        {
            slot = FindPartSlot(slotId);
            return slot != null;
        }

        public bool TryGetBlendShapeControl(string id, out BlendShapeControl control)
        {
            control = FindBlendShapeControl(id);
            return control != null;
        }

        public bool TryGetColorChannel(string id, out ColorChannel channel)
        {
            channel = FindColorChannel(id);
            return channel != null;
        }

        public bool SetBlendShape(string id, float value)
        {
            BlendShapeControl control = FindBlendShapeControl(id);
            if (control == null) return false;
            if (!IsFinite(value))
            {
                Debug.LogWarning("[Character Creator] Valeur BlendShape non finie ignorée pour '" + id + "'.", this);
                return false;
            }

            if (!IsFinite(control.minValue) || !IsFinite(control.maxValue) || control.maxValue < control.minValue)
            {
                Debug.LogWarning("[Character Creator] Limites invalides pour le BlendShape '" + id + "' : configuration réinitialisée.", this);
                control.minValue = -100f;
                control.maxValue = 100f;
            }
            float clamped = Mathf.Clamp(value, control.minValue, control.maxValue);
            bool appliedAtLeastOnce = false;
            if (control.targets == null) return false;
            for (int i = 0; i < control.targets.Count; i++)
            {
                BlendShapeTarget target = control.targets[i];
                if (target == null || target.renderer == null || target.renderer.sharedMesh == null) continue;
                int index = target.renderer.sharedMesh.GetBlendShapeIndex(target.blendShapeName);
                if (index < 0)
                {
                    Debug.LogWarning("[Character Creator] BlendShape '" + target.blendShapeName + "' absent du mesh '" + target.renderer.name + "'.", target.renderer);
                    continue;
                }

                target.renderer.SetBlendShapeWeight(index, clamped);
                appliedAtLeastOnce = true;
            }

            currentBlendShapeValues[id] = clamped;
            return appliedAtLeastOnce;
        }

        public float GetBlendShapeValue(string id)
        {
            float value;
            if (currentBlendShapeValues.TryGetValue(id, out value)) return value;

            BlendShapeControl control = FindBlendShapeControl(id);
            return control != null ? control.defaultValue : 0f;
        }

        public Color GetColor(string id)
        {
            Color color;
            if (currentColors.TryGetValue(id, out color)) return color;

            ColorChannel channel = FindColorChannel(id);
            if (channel == null) return Color.white;

            // When no tint has been chosen yet, initialize the wheel from the material's authored color.
            if (TryReadChannelMaterialColor(channel, out color)) return color;
            return channel.defaultColor;
        }

        private bool TryReadChannelMaterialColor(ColorChannel channel, out Color color)
        {
            color = Color.white;
            if (channel == null) return false;

            if (channel.explicitTargets != null)
            {
                for (int i = 0; i < channel.explicitTargets.Count; i++)
                {
                    ColorTarget target = channel.explicitTargets[i];
                    if (target != null && TryReadRendererColor(target.renderer, target.propertyName, target.materialIndex, out color))
                        return true;
                }
            }

            if (channel.applyToPartSlotIds != null)
            {
                for (int i = 0; i < channel.applyToPartSlotIds.Length; i++)
                {
                    PartSlot slot = FindPartSlot(channel.applyToPartSlotIds[i]);
                    if (slot == null) continue;

                    GameObject active;
                    if (activePartInstances.TryGetValue(slot.id, out active) && active != null &&
                        TryReadHierarchyColor(active, channel.partSlotColorPropertyName, channel.partSlotMaterialIndex, out color))
                        return true;

                    if (slot.originalPartsToDisable != null)
                    {
                        for (int p = 0; p < slot.originalPartsToDisable.Length; p++)
                        {
                            GameObject original = slot.originalPartsToDisable[p];
                            if (original != null && TryReadHierarchyColor(original, channel.partSlotColorPropertyName, channel.partSlotMaterialIndex, out color))
                                return true;
                        }
                    }
                }
            }

            return false;
        }

        private static bool TryReadHierarchyColor(GameObject root, string propertyName, int materialIndex, out Color color)
        {
            color = Color.white;
            if (root == null) return false;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (TryReadRendererColor(renderers[i], propertyName, materialIndex, out color))
                    return true;
            }
            return false;
        }

        private static bool TryReadRendererColor(Renderer renderer, string propertyName, int materialIndex, out Color color)
        {
            color = Color.white;
            if (renderer == null || string.IsNullOrWhiteSpace(propertyName)) return false;

            Material[] materials = renderer.sharedMaterials;
            if (materialIndex >= 0)
            {
                if (materialIndex >= materials.Length) return false;
                Material selected = materials[materialIndex];
                if (selected == null || !selected.HasProperty(propertyName)) return false;
                color = selected.GetColor(propertyName);
                return IsFinite(color);
            }

            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (material == null || !material.HasProperty(propertyName)) continue;
                Color candidate = material.GetColor(propertyName);
                if (!IsFinite(candidate)) continue;
                color = candidate;
                return true;
            }
            return false;
        }

        public bool SetColor(string id, Color color)
        {
            ColorChannel channel = FindColorChannel(id);
            if (channel == null) return false;
            if (!IsFinite(color))
            {
                Debug.LogWarning("[Character Creator] Couleur non finie ignorée pour le canal '" + id + "'.", this);
                return false;
            }

            currentColors[id] = color;
            explicitlySetColorChannels.Add(id);

            if (channel.explicitTargets != null)
            for (int i = 0; i < channel.explicitTargets.Count; i++)
            {
                ColorTarget target = channel.explicitTargets[i];
                if (target == null || target.renderer == null) continue;
                ApplyColorToRenderer(target.renderer, target.propertyName, target.materialIndex, color);
            }

            if (channel.applyToPartSlotIds != null)
            {
                for (int i = 0; i < channel.applyToPartSlotIds.Length; i++)
                {
                    PartSlot slot = FindPartSlot(channel.applyToPartSlotIds[i]);
                    if (slot == null) continue;

                    GameObject active;
                    if (activePartInstances.TryGetValue(slot.id, out active) && active != null)
                        ApplyColorToHierarchy(active, channel.partSlotColorPropertyName, channel.partSlotMaterialIndex, color);

                    // Original meshes can be restored when an empty option is selected.
                    if (slot.restoreOriginalPartsWhenEmpty && slot.originalPartsToDisable != null)
                    {
                        for (int p = 0; p < slot.originalPartsToDisable.Length; p++)
                        {
                            GameObject original = slot.originalPartsToDisable[p];
                            // Apply even while disabled: the original mesh may be re-enabled later.
                            if (original != null)
                                ApplyColorToHierarchy(original, channel.partSlotColorPropertyName, channel.partSlotMaterialIndex, color);
                        }
                    }
                }
            }

            return true;
        }

        public bool ConfirmAndSave()
        {
            CharacterAppearanceData data = CaptureAppearance();
            string path = GetAppearancePath();
            if (!TryWriteAppearance(path, data)) return false;

            if (logSaveOperations)
                Debug.Log("[Character Creator] Apparence confirmée et sauvegardée : " + path, this);

            if (onAppearanceConfirmed != null)
                onAppearanceConfirmed.Invoke();
            return true;
        }

        public bool LoadSavedAppearance()
        {
            string path = GetAppearancePath();
            if (!File.Exists(path))
            {
                if (logSaveOperations) Debug.Log("[Character Creator] Aucune apparence sauvegardée : " + path, this);
                return false;
            }

            try
            {
                string json = File.ReadAllText(path);
                CharacterAppearanceData data = JsonUtility.FromJson<CharacterAppearanceData>(json);
                if (data == null || data.version < 1)
                {
                    Debug.LogWarning("[Character Creator] Fichier d'apparence invalide ou version inconnue.", this);
                    return false;
                }

                ApplyAppearance(data);
                if (logSaveOperations) Debug.Log("[Character Creator] Apparence chargée : " + path, this);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError("[Character Creator] Impossible de charger l'apparence : " + exception.Message, this);
                return false;
            }
        }

        public CharacterAppearanceData CaptureAppearance()
        {
            CharacterAppearanceData data = new CharacterAppearanceData();
            data.parts = new CharacterAppearanceData.PartSelection[partSlots.Count];
            for (int i = 0; i < partSlots.Count; i++)
            {
                PartSlot slot = partSlots[i];
                if (slot == null)
                {
                    data.parts[i] = new CharacterAppearanceData.PartSelection();
                    continue;
                }
                string current;
                currentPartIds.TryGetValue(slot.id, out current);
                data.parts[i] = new CharacterAppearanceData.PartSelection { slotId = slot.id, optionId = current ?? string.Empty };
            }

            data.blendShapes = new CharacterAppearanceData.BlendShapeValue[blendShapeControls.Count];
            for (int i = 0; i < blendShapeControls.Count; i++)
            {
                BlendShapeControl control = blendShapeControls[i];
                if (control == null)
                {
                    data.blendShapes[i] = new CharacterAppearanceData.BlendShapeValue();
                    continue;
                }
                data.blendShapes[i] = new CharacterAppearanceData.BlendShapeValue
                {
                    id = control.id,
                    value = GetBlendShapeValue(control.id)
                };
            }

            List<CharacterAppearanceData.ColorValue> savedColors = new List<CharacterAppearanceData.ColorValue>();
            for (int i = 0; i < colorChannels.Count; i++)
            {
                ColorChannel channel = colorChannels[i];
                if (channel == null || string.IsNullOrWhiteSpace(channel.id)) continue;
                if (!explicitlySetColorChannels.Contains(channel.id) && !channel.applyDefaultColorOnInitialize) continue;
                savedColors.Add(CharacterAppearanceData.ColorValue.FromColor(channel.id, GetColor(channel.id)));
            }
            data.colors = savedColors.ToArray();
            return data;
        }

        public void ApplyAppearance(CharacterAppearanceData data)
        {
            if (data == null) return;
            Initialize();

            if (data.parts != null)
            {
                for (int i = 0; i < data.parts.Length; i++)
                {
                    CharacterAppearanceData.PartSelection selection = data.parts[i];
                    if (!string.IsNullOrWhiteSpace(selection.slotId))
                        SetPart(selection.slotId, selection.optionId);
                }
            }

            if (data.blendShapes != null)
            {
                for (int i = 0; i < data.blendShapes.Length; i++)
                    SetBlendShape(data.blendShapes[i].id, data.blendShapes[i].value);
            }

            if (data.colors != null)
            {
                for (int i = 0; i < data.colors.Length; i++)
                    SetColor(data.colors[i].id, data.colors[i].ToColor());
            }
        }

        private void RebuildRuntimeStateFromCurrentModel()
        {
            EnsureDictionaries();
            explicitlySetColorChannels.Clear();
            for (int i = 0; i < partSlots.Count; i++)
            {
                PartSlot slot = partSlots[i];
                if (slot != null && !string.IsNullOrWhiteSpace(slot.id))
                    currentPartIds[slot.id] = slot.defaultOptionId ?? string.Empty;
            }
            for (int i = 0; i < blendShapeControls.Count; i++)
            {
                BlendShapeControl control = blendShapeControls[i];
                if (control != null && !string.IsNullOrWhiteSpace(control.id))
                    currentBlendShapeValues[control.id] = control.defaultValue;
            }
            for (int i = 0; i < colorChannels.Count; i++)
            {
                ColorChannel channel = colorChannels[i];
                if (channel != null && !string.IsNullOrWhiteSpace(channel.id))
                {
                    if (channel.applyDefaultColorOnInitialize)
                        SetColor(channel.id, channel.defaultColor);
                    else
                        currentColors.Remove(channel.id);
                }
            }
        }

        private void EnsureDictionaries()
        {
            if (activePartInstances.Count == 0) activePartInstances.Clear();
            if (currentPartIds.Count == 0) currentPartIds.Clear();
            if (currentBlendShapeValues.Count == 0) currentBlendShapeValues.Clear();
            if (currentColors.Count == 0) currentColors.Clear();
        }

        private void SetOriginalPartsActive(PartSlot slot, bool active)
        {
            if (slot.originalPartsToDisable == null) return;
            for (int i = 0; i < slot.originalPartsToDisable.Length; i++)
            {
                GameObject original = slot.originalPartsToDisable[i];
                if (original != null) original.SetActive(active);
            }
        }

        private PartSlot FindPartSlot(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            for (int i = 0; i < partSlots.Count; i++)
                if (partSlots[i] != null && string.Equals(partSlots[i].id, id, StringComparison.Ordinal)) return partSlots[i];
            return null;
        }

        private static PartOption FindPartOption(PartSlot slot, string id)
        {
            if (slot.options == null) return null;
            for (int i = 0; i < slot.options.Count; i++)
                if (slot.options[i] != null && string.Equals(slot.options[i].id, id, StringComparison.Ordinal)) return slot.options[i];
            return null;
        }

        private BlendShapeControl FindBlendShapeControl(string id)
        {
            for (int i = 0; i < blendShapeControls.Count; i++)
                if (blendShapeControls[i] != null && string.Equals(blendShapeControls[i].id, id, StringComparison.Ordinal)) return blendShapeControls[i];
            return null;
        }

        private ColorChannel FindColorChannel(string id)
        {
            for (int i = 0; i < colorChannels.Count; i++)
                if (colorChannels[i] != null && string.Equals(colorChannels[i].id, id, StringComparison.Ordinal)) return colorChannels[i];
            return null;
        }

        private void ApplyCurrentColorsToSlot(string slotId, GameObject instance)
        {
            for (int i = 0; i < colorChannels.Count; i++)
            {
                ColorChannel channel = colorChannels[i];
                if (channel == null || channel.applyToPartSlotIds == null) continue;
                if (!explicitlySetColorChannels.Contains(channel.id) && !channel.applyDefaultColorOnInitialize) continue;
                for (int p = 0; p < channel.applyToPartSlotIds.Length; p++)
                {
                    if (string.Equals(channel.applyToPartSlotIds[p], slotId, StringComparison.Ordinal))
                    {
                        ApplyColorToHierarchy(instance, channel.partSlotColorPropertyName, channel.partSlotMaterialIndex, GetColor(channel.id));
                        break;
                    }
                }
            }
        }

        private void ApplyColorToHierarchy(GameObject root, string propertyName, int materialIndex, Color color)
        {
            if (root == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
                ApplyColorToRenderer(renderers[i], propertyName, materialIndex, color);
        }

        private void ApplyColorToRenderer(Renderer renderer, string propertyName, int materialIndex, Color color)
        {
            if (renderer == null || string.IsNullOrWhiteSpace(propertyName)) return;

            Material[] materials = renderer.sharedMaterials;
            bool hasProperty = false;
            if (materialIndex >= 0)
            {
                if (materialIndex >= materials.Length)
                {
                    WarnColorTargetOnce(renderer, propertyName, materialIndex,
                        "index matériau " + materialIndex + " inexistant (" + materials.Length + " matériau(x))");
                    return;
                }

                hasProperty = materials[materialIndex] != null && materials[materialIndex].HasProperty(propertyName);
            }
            else
            {
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] != null && materials[i].HasProperty(propertyName))
                    {
                        hasProperty = true;
                        break;
                    }
                }
            }

            if (!hasProperty)
            {
                WarnColorTargetOnce(renderer, propertyName, materialIndex,
                    "aucun matériau ciblé n'expose cette propriété shader");
                return;
            }

            // MaterialPropertyBlock keeps shared project materials untouched.
            // Use EntityId directly so different renderers cannot collide or truncate their identity.
            EntityId rendererId = renderer.GetEntityId();
            Dictionary<int, MaterialPropertyBlock> rendererBlocks;
            if (!propertyBlockCache.TryGetValue(rendererId, out rendererBlocks))
            {
                rendererBlocks = new Dictionary<int, MaterialPropertyBlock>();
                propertyBlockCache.Add(rendererId, rendererBlocks);
            }

            MaterialPropertyBlock block;
            if (!rendererBlocks.TryGetValue(materialIndex, out block))
            {
                block = new MaterialPropertyBlock();
                rendererBlocks.Add(materialIndex, block);
            }

            if (materialIndex >= 0)
                renderer.GetPropertyBlock(block, materialIndex);
            else
                renderer.GetPropertyBlock(block);

            block.SetColor(propertyName, color);
            if (materialIndex >= 0)
                renderer.SetPropertyBlock(block, materialIndex);
            else
                renderer.SetPropertyBlock(block);
        }

        private void WarnColorTargetOnce(Renderer renderer, string propertyName, int materialIndex, string reason)
        {
            if (renderer == null) return;

            EntityId rendererId = renderer.GetEntityId();
            HashSet<string> rendererWarnings;
            if (!warnedColorTargets.TryGetValue(rendererId, out rendererWarnings))
            {
                rendererWarnings = new HashSet<string>(StringComparer.Ordinal);
                warnedColorTargets.Add(rendererId, rendererWarnings);
            }

            string warningKey = propertyName + "|" + materialIndex;
            if (!rendererWarnings.Add(warningKey)) return;

            Debug.LogWarning(
                "[Character Creator] Couleur non appliquée sur '" + renderer.name + "' : " + reason +
                ". Vérifie le nom de propriété du shader (ex. _BaseColor ou _Color) et l'index matériau.", renderer);
        }

        private void RemapSkinnedMeshBones(GameObject instance)
        {
            Transform rig = SkeletonRoot;
            if (instance == null || rig == null) return;

            Transform[] allRigTransforms = rig.GetComponentsInChildren<Transform>(true);
            List<Transform> rigCandidates = new List<Transform>(allRigTransforms.Length);
            for (int i = 0; i < allRigTransforms.Length; i++)
            {
                Transform candidate = allRigTransforms[i];
                // Never map a skinned part back to its own cloned skeleton.
                if (candidate == instance.transform || candidate.IsChildOf(instance.transform)) continue;
                rigCandidates.Add(candidate);
            }

            SkinnedMeshRenderer[] skinnedRenderers = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int r = 0; r < skinnedRenderers.Length; r++)
            {
                SkinnedMeshRenderer skinned = skinnedRenderers[r];
                Transform[] oldBones = skinned.bones;
                Transform[] newBones = new Transform[oldBones.Length];
                bool changed = false;

                for (int b = 0; b < oldBones.Length; b++)
                {
                    Transform oldBone = oldBones[b];
                    if (oldBone == null) { newBones[b] = null; continue; }

                    Transform match = null;
                    if (oldBone == instance.transform || oldBone.IsChildOf(instance.transform))
                    {
                        string relativePath = GetRelativePath(instance.transform, oldBone);
                        match = FindByPath(rig, relativePath);
                        if (match == instance.transform || (match != null && match.IsChildOf(instance.transform)))
                            match = null;
                    }

                    if (match == null)
                    {
                        int matchCount = 0;
                        for (int t = 0; t < rigCandidates.Count; t++)
                        {
                            if (string.Equals(rigCandidates[t].name, oldBone.name, StringComparison.Ordinal))
                            {
                                match = rigCandidates[t];
                                matchCount++;
                            }
                        }
                        if (matchCount > 1)
                        {
                            Debug.LogWarning("[Character Creator] Os ambigu : '" + oldBone.name + "'. Vérifie le rig du prefab '" + instance.name + "'. Le bone d'origine est conservé.", instance);
                            match = null;
                        }
                    }

                    newBones[b] = match != null ? match : oldBone;
                    if (match != null && match != oldBone) changed = true;
                }

                if (changed) skinned.bones = newBones;

                if (skinned.rootBone != null)
                {
                    Transform rootMatch = null;
                    if (skinned.rootBone == instance.transform || skinned.rootBone.IsChildOf(instance.transform))
                    {
                        rootMatch = FindByPath(rig, GetRelativePath(instance.transform, skinned.rootBone));
                        if (rootMatch == instance.transform || (rootMatch != null && rootMatch.IsChildOf(instance.transform)))
                            rootMatch = null;
                    }

                    if (rootMatch == null)
                    {
                        for (int t = 0; t < rigCandidates.Count; t++)
                        {
                            if (string.Equals(rigCandidates[t].name, skinned.rootBone.name, StringComparison.Ordinal))
                            {
                                if (rootMatch != null) { rootMatch = null; break; }
                                rootMatch = rigCandidates[t];
                            }
                        }
                    }
                    if (rootMatch != null) skinned.rootBone = rootMatch;
                }
            }
        }

        private static string GetRelativePath(Transform root, Transform target)
        {
            if (root == null || target == null || (target != root && !target.IsChildOf(root))) return null;
            if (target == root) return string.Empty;
            List<string> segments = new List<string>();
            Transform current = target;
            while (current != null && current != root)
            {
                segments.Add(current.name);
                current = current.parent;
            }
            segments.Reverse();
            return string.Join("/", segments.ToArray());
        }

        private static Transform FindByPath(Transform root, string path)
        {
            if (root == null || path == null) return null;
            if (path.Length == 0) return root;

            string[] segments = path.Split('/');
            // Try the complete path first, then progressively remove leading prefab-root segments.
            // This also works when Skeleton Root is assigned to the Armature instead of the character root.
            for (int start = 0; start < segments.Length; start++)
            {
                Transform current = root;
                bool found = true;
                for (int i = start; i < segments.Length; i++)
                {
                    current = current.Find(segments[i]);
                    if (current == null)
                    {
                        found = false;
                        break;
                    }
                }
                if (found && current != null && current != root) return current;
            }
            return null;
        }

        private string GetAppearancePath()
        {
            string safeName = Path.GetFileName(appearanceFileName);
            if (string.IsNullOrWhiteSpace(safeName)) safeName = "character_appearance.json";
            return Path.Combine(Application.persistentDataPath, safeName);
        }

        private bool TryWriteAppearance(string path, CharacterAppearanceData data)
        {
            string tempPath = path + ".tmp";
            string backupPath = path + ".bak";
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(tempPath, JsonUtility.ToJson(data, true));

                if (File.Exists(path))
                {
                    try
                    {
                        if (File.Exists(backupPath)) File.Delete(backupPath);
                        File.Replace(tempPath, path, backupPath);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        File.Copy(path, backupPath, true);
                        File.Copy(tempPath, path, true);
                        File.Delete(tempPath);
                    }
                    catch (IOException)
                    {
                        File.Copy(path, backupPath, true);
                        File.Copy(tempPath, path, true);
                        File.Delete(tempPath);
                    }
                }
                else
                {
                    File.Move(tempPath, path);
                }
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError("[Character Creator] Échec de sauvegarde : " + exception.Message, this);
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                return false;
            }
        }
    }
}
