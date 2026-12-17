using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

namespace Project.DollCreatorStandalone
{
    public enum DollCreatorMainTab { Face = 0, Eyes = 1, Body = 2, Hairstyle = 3, ClothingAccessories = 4, Presets = 5 }
    public enum DollCreatorInventoryCategory { Outfit, Bottom, Top, Shoes, Hair, Accessory, Eyelashes }
    public enum DollCreatorRigBindingMode
    {
        Automatic = 0,
        AttachToBone = 1,
        RemapToDollRig = 2,
        FollowDollRigWithSecondaryBones = 3
    }
    public enum DollCreatorColorMaskMode { GrayscaleBands = 0, RGBChannels = 1 }
    public enum DollCreatorColorZone { X = 0, Y = 1, Z = 2 }

    [Serializable]
    public sealed class DollCreatorMaterialProfile
    {
        [Header("Material")]
        [Tooltip("Matériau utilisant Doll/MultiColor Lit. Si vide, les matériaux du prefab sont conservés.")]
        public Material materialTemplate;
        [Tooltip("Matériau facultatif réservé aux assets de cheveux. Si vide, materialTemplate est utilisé.")]
        public Material hairMaterialTemplate;
        [Tooltip("Optionnel : matériaux par slot (index de sous-matériau). Un élément vide conserve le matériau déjà assigné au prefab. Prioritaire sur materialTemplate pour le slot concerné.")]
        public List<Material> materialTemplates = new List<Material>();

        [Header("Textures — UV communs")]
        public Texture2D baseColor;
        public Texture2D colorMaskXYZ;
        public Texture2D normal;
        public Texture2D roughness;
        public Texture2D metallic;
        public Texture2D ambientOcclusion;

        [Header("Masque XYZ")]
        public DollCreatorColorMaskMode maskMode = DollCreatorColorMaskMode.GrayscaleBands;
        [Range(0.001f, 0.25f)] public float grayscaleTransition = 0.04f;
        [Range(0f, 0.25f)] public float grayscaleBandWidth = 0.05f;
        public bool enableColorX = true;
        public bool enableColorY = true;
        public bool enableColorZ = true;
        [Tooltip("Conserve la BaseColor originale pour la zone concernée, sans appliquer la teinte de la roue.")]
        public bool keepOriginalX;
        public bool keepOriginalY;
        public bool keepOriginalZ;
        [Tooltip("Les zones sans override utilisent la palette globale de leur catégorie. Désactive pour utiliser les couleurs ci-dessous.")]
        public bool useGlobalPaletteAsDefault = true;
        public Color defaultColorX = Color.white;
        public Color defaultColorY = Color.white;
        public Color defaultColorZ = Color.white;

        [Header("Hair — réglages dédiés")]
        public Color defaultHairTint = Color.white;
        public Color hairRootColor = Color.white;
        public Color hairTipColor = Color.white;
        [Range(0f, 1f)] public float hairGradientStrength;
        [Range(0.1f, 8f)] public float hairGradientPower = 1f;
        [Range(0f, 1f)] public float hairCutoff = 0.35f;

        [Header("Surface")]
        [Tooltip("Désactivé par défaut : les valeurs Surface du .mat restent intactes. Active pour remplacer roughness/metallic/normal/AO avec les multiplicateurs du profil.")]
        public bool overrideSurfaceSettings;
        [Range(0f, 1f)] public float roughnessMultiplier = 1f;
        [Range(0f, 1f)] public float metallicMultiplier = 1f;
        [Range(0f, 2f)] public float normalStrength = 1f;
        [Range(0f, 1f)] public float aoStrength = 1f;

        public Color GetDefaultColor(DollCreatorColorZone zone)
        {
            switch (zone)
            {
                case DollCreatorColorZone.X: return defaultColorX;
                case DollCreatorColorZone.Y: return defaultColorY;
                default: return defaultColorZ;
            }
        }
    }

    [Serializable]
    public sealed class DollCreatorInventoryItem
    {
        [Tooltip("Identifiant stable utilisé pour sauvegarder la sélection.")]
        public string id;
        public string displayName;
        [Tooltip("Élément équipé automatiquement lorsqu'aucun élément n'est choisi dans cette catégorie.")]
        public bool isDefault;
        public DollCreatorInventoryCategory category;
        public Sprite preview;
        public GameObject prefab;
        [Tooltip("Automatic : mesh statique attaché à un os ; mesh skinné : conserve son squelette et synchronise ses bones correspondants avec Doll, puis tente un remap direct en secours. Attach To Bone : conserve le rig propre. Remap To Doll Rig : relie directement le SkinnedMeshRenderer aux bones Doll. Follow Doll + Secondary Bones : synchronise les bones Doll du rig de l'asset et conserve ses bones supplémentaires pour la physique/jiggle.")]
        public DollCreatorRigBindingMode rigBindingMode = DollCreatorRigBindingMode.Automatic;
        [Tooltip("Os d'attache propre à cet asset. Vide = os d'attache statique par défaut du Doll Creator (root). Pour un accessoire, indique par exemple l'os de tête ou de main.")]
        public string attachBoneName;
        [Tooltip("Emplacement exclusif. Exemples : Hair, Shoes, Necklace, Earrings_L. Deux accessoires avec le même slot se remplacent.")]
        public string equipSlotId;
        [Tooltip("Canal couleur utilisé : hair, clothing ou accessories. Vide = choix automatique.")]
        public string colorChannelId;
        [Tooltip("Décalage local ajouté à la transform d'origine du prefab. Vector3.zero conserve sa position importée.")]
        public Vector3 localPosition;
        [Tooltip("Rotation supplémentaire appliquée à la rotation d'origine du prefab. Zero conserve sa correction d'axe FBX.")]
        public Vector3 localEulerAngles;
        [Tooltip("Multiplicateur appliqué à l'échelle d'origine du prefab. One conserve son échelle importée.")]
        public Vector3 localScale = Vector3.one;
        [Tooltip("Profil de matériau entièrement assigné manuellement pour cet asset.")]
        public DollCreatorMaterialProfile materialProfile = new DollCreatorMaterialProfile();
        [Tooltip("Accès optionnel, indépendant du plugin physique. Les adaptateurs éventuels de ce prefab recevront les CapsuleColliders Doll autorisés.")]
        public DollCreatorPhysicsAssetProfile physicsProfile = new DollCreatorPhysicsAssetProfile();
    }

    [Serializable]
    public sealed class DollCreatorColorTarget
    {
        public string channelId = "skin";
        public Renderer renderer;
        [Min(0)] public int materialIndex;
        [Tooltip("Propriété couleur du shader. URP Lit : _BaseColor. Standard : _Color.")]
        public string colorProperty = "_BaseColor";
    }

    [Serializable]
    public sealed class DollCreatorSavedItem
    {
        public string slotId;
        public string itemId;
    }

    [Serializable]
    public sealed class DollCreatorSavedColor
    {
        public string channelId;
        public Color color = Color.white;
    }

    [Serializable]
    public sealed class DollCreatorSavedItemColors
    {
        public string itemId;
        public bool overrideX;
        public bool overrideY;
        public bool overrideZ;
        public bool overrideHair;
        public Color colorX = Color.white;
        public Color colorY = Color.white;
        public Color colorZ = Color.white;
        public Color hairColor = Color.white;
    }

    [Serializable]
    public sealed class DollCreatorAppearanceFile
    {
        public string schemaVersion = "2.0";
        public string characterId;
        public string characterName;
        public string savedUtc;
        public List<DollCreatorSavedItem> equippedItems = new List<DollCreatorSavedItem>();
        public List<DollCreatorSavedColor> colors = new List<DollCreatorSavedColor>();
        public List<DollCreatorSavedItemColors> itemColors = new List<DollCreatorSavedItemColors>();
        public List<DollSavedRigValue> rigValues = new List<DollSavedRigValue>();
    }

    [Serializable]
    internal sealed class DollCreatorRuntimeItemColors
    {
        public bool overrideX;
        public bool overrideY;
        public bool overrideZ;
        public bool overrideHair;
        public Color colorX = Color.white;
        public Color colorY = Color.white;
        public Color colorZ = Color.white;
        public Color hairColor = Color.white;
    }

    /// <summary>Standalone creator manager. All assets remain explicitly assigned in the Inspector.</summary>
    [DisallowMultipleComponent]
    public sealed class DollCreatorManager : MonoBehaviour
    {
        [Header("Character & rig")]
        public Transform dollRoot;
        [Tooltip("Active uniquement sur les instances utilisées en gameplay. Le Character Creator laisse cette option désactivée.")]
        public bool isGameplayCharacter;
        [Tooltip("Os parent par défaut des assets rigides ou en mode Attach To Bone. root est le root principal du rig Doll. Un asset peut remplacer ce choix via son champ Attach Bone Name.")]
        public string defaultStaticAttachBoneName = "root";
        [Header("Physics bridge — indépendant du moteur choisi")]
        [Tooltip("Composant DollCreatorPhysicsRig posé manuellement sur Doll Root. Il référence les CapsuleColliders du personnage par IDs stables. Laisse vide si aucun asset n'utilise de physique pour le moment.")]
        public DollCreatorPhysicsRig physicsRig;
        public DollRigMorphController rigController;
        public DollCreatorOrbitCamera previewCamera;
        [Tooltip("Réglages centralisés de l'interface. Le composant applique les styles aux sliders, textes et boutons existants et aux cartes d'inventaire créées en runtime.")]
        public DollCreatorUITheme uiTheme;
        [Range(-180f, 180f)] public float previewFrontYaw = 180f;

        [Header("ONGLETS PRINCIPAUX")]
        public GameObject facePage;
        public GameObject eyesPage;
        public GameObject bodyPage;
        public GameObject clothingPage;
        public GameObject accessoriesPage;
        public Text statusText;
        public DollCreatorColorWheelUI eyesColorWheel;
        public DollCreatorColorWheelUI skinColorWheel;
        public DollCreatorColorWheelUI clothingColorWheel;
        public DollCreatorColorWheelUI accessoriesColorWheel;

        [Header("Clothing inventory UI")]
        public RectTransform clothingInventoryGrid;
        public Text clothingEmptyState;

        [Header("Hair inventory UI")]
        public RectTransform accessoriesInventoryGrid;
        public Text accessoriesEmptyState;

        // Runtime UI references for the Eyes > Eyelashes subcategory.
        [NonSerialized] internal GameObject eyesSettingsPanel;
        [NonSerialized] internal GameObject eyelashesInventoryPanel;
        [NonSerialized] internal RectTransform eyelashesInventoryGrid;
        [NonSerialized] internal Text eyelashesEmptyState;

        [Header("BIBLIOTHÈQUE D’ASSETS — catalogue partagé")]
        [Tooltip("Catalogue commun utilisé par le prefab Doll unique. Lorsqu'il est assigné, les entrées sont chargées depuis les définitions de chaque prefab.")]
        public DollCreatorAssetCatalog assetCatalog;
        [Tooltip("Liste de secours utilisée uniquement si aucun catalogue partagé n'est assigné.")]
        public List<DollCreatorInventoryItem> inventoryItems = new List<DollCreatorInventoryItem>();
        [Min(60f)] public float inventoryCardWidth = 112f;
        [Min(70f)] public float inventoryCardHeight = 126f;
        public Color inventoryCardColor = new Color(0.15f, 0.16f, 0.19f, 1f);
        public Color inventorySelectedColor = new Color(0.28f, 0.43f, 0.43f, 1f);

        [Header("Color targets — assign Doll renderers manually")]
        public List<DollCreatorColorTarget> colorTargets = new List<DollCreatorColorTarget>();
        public Color defaultSkinColor = new Color(1f, 0.78f, 0.67f, 1f);
        public Color defaultEyeColor = new Color(0.25f, 0.48f, 0.32f, 1f);
        public Color defaultHairColor = new Color(0.18f, 0.11f, 0.08f, 1f);
        public Color defaultClothingColor = Color.white;
        public Color defaultAccessoryColor = Color.white;
        [Tooltip("Palette globale par défaut des trois zones XYZ. Chaque asset peut créer ses propres overrides.")]
        public Color defaultColorX = Color.white;
        public Color defaultColorY = Color.white;
        public Color defaultColorZ = Color.white;

        [Header("Color editing")]
        [Tooltip("La roue existante modifie la zone sélectionnée du vêtement/accessoire sélectionné. Les méthodes SelectColorZoneX/Y/Z peuvent être reliées à des boutons si tu en ajoutes plus tard.")]
        public DollCreatorColorZone activeColorZone = DollCreatorColorZone.X;
        public bool editGlobalPalette;

        [Header("Character save / export")]
        public string saveFolderName = "DollCreatorStandalone";
        public string saveFileName = "doll_appearance_v2.json";
        public string characterName = "Doll";
        [SerializeField] private string characterId = "";

        private readonly Dictionary<string, Color> colors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, GameObject> equippedBySlot = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> equippedItemIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Transform> uniqueBones = new Dictionary<string, Transform>(StringComparer.Ordinal);
        private readonly HashSet<string> ambiguousBones = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, DollCreatorRuntimeItemColors> itemColorOverrides = new Dictionary<string, DollCreatorRuntimeItemColors>(StringComparer.Ordinal);
        private readonly Dictionary<GameObject, List<MonoBehaviour>> boundPhysicsAdapters = new Dictionary<GameObject, List<MonoBehaviour>>();
        private DollCreatorMainTab activeTab = DollCreatorMainTab.Body;
        private DollCreatorInventoryCategory activeInventoryCategory = DollCreatorInventoryCategory.Outfit;
        private DollCreatorInventoryItem selectedItem;
        private bool eyelashesSubTabActive;
        internal bool IsEyelashesSubTabActive => eyelashesSubTabActive;
        [NonSerialized] internal GameObject presetsPage;
        [NonSerialized] internal RectTransform presetsListRoot;
        [NonSerialized] internal InputField presetNameInput;
        [NonSerialized] internal Text presetsStatusText;
        [NonSerialized] private bool currentAppearanceHasPoolIdentity;
        [SerializeField, Min(1f)] private float appearanceDraftAutoSaveIntervalSeconds = 10f;
        private float appearanceDraftAutoSaveTimer;
        private string lastAppearanceDraftFingerprint;
        private DateTime activeAppearanceSavedUtc = DateTime.MinValue;
        private bool suppressAppearanceDraftSave;
        public string LastSavedPath { get; private set; }
        public string SelectedItemId => selectedItem != null ? selectedItem.id : string.Empty;
        public bool IsEditingGlobalColor(string channelId)
        {
            if (editGlobalPalette || selectedItem == null || string.IsNullOrWhiteSpace(channelId)) return true;
            string normalized = channelId.Trim().ToLowerInvariant();
            return !string.Equals(GetItemColorChannel(selectedItem), normalized, StringComparison.OrdinalIgnoreCase);
        }

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int ColorMaskId = Shader.PropertyToID("_ColorMaskXYZ");
        private static readonly int NormalMapId = Shader.PropertyToID("_BumpMap");
        private static readonly int RoughnessMapId = Shader.PropertyToID("_RoughnessMap");
        private static readonly int MetallicMapId = Shader.PropertyToID("_MetallicMap");
        private static readonly int AoMapId = Shader.PropertyToID("_OcclusionMap");

        // Built-in Doll.fbx color targets. These are resolved by exact renderer name at runtime,
        // rather than serialized prefab-child file IDs in the standalone scene YAML.
        private const string DefaultSkinRendererObjectName = "Doll";
        private const string DefaultEyesRendererObjectName = "Doll.001";
        private const int DefaultSkinMaterialIndex = 0;
        private const int DefaultEyesMaterialIndex = 2;
        private const string DefaultDollColorProperty = "_BaseColor";

        private void Awake()
        {
            if (dollRoot == null && rigController != null) dollRoot = rigController.DollRoot;
            if (rigController == null && dollRoot != null) rigController = dollRoot.GetComponent<DollRigMorphController>();
            if (physicsRig == null && dollRoot != null) physicsRig = dollRoot.GetComponent<DollCreatorPhysicsRig>();
            if (uiTheme == null) uiTheme = FindFirstObjectByType<DollCreatorUITheme>();
            RebuildBoneLookup();
            DollCreatorLibraryManager libraryManager = FindFirstObjectByType<DollCreatorLibraryManager>();
            if (libraryManager != null && libraryManager.catalog != null)
            {
                assetCatalog = libraryManager.catalog;
                inventoryItems = libraryManager.BuildInventoryItems();
            }
            else if (assetCatalog != null)
            {
                inventoryItems = assetCatalog.BuildInventoryItems();
            }
            EnsureInventoryProfiles();
            EnsureDefaultDollColorTargets();
            InitializeColors();
        }

        private void Start()
        {
            // The rig controller migrates its profile in Awake. Rebind the existing scene
            // rows before ensuring any newly introduced controls exist.
            MigrateLegacyMorphSliderRows();
            EnsureRuntimeMorphSlider("SliderRow_face.noseHeight", "SliderRow_face.jawWidth", facePage,
                "face.jawWidth", "Largeur de la mâchoire", false);
            EnsureRuntimeMorphSlider("SliderRow_body.legThickness", "SliderRow_body.armLength", bodyPage,
                "body.armLength", "Longueur des bras", false);
            EnsureRuntimeMorphSlider("SliderRow_body.legThickness", "SliderRow_body.legLength", bodyPage,
                "body.legLength", "Longueur des jambes", false);
            EnsureRuntimeMorphSlider("SliderRow_body.legThickness", "SliderRow_body.armThickness", bodyPage,
                "body.armThickness", "Épaisseur des bras", false);
            EnsureRuntimeMorphSlider("SliderRow_body.legThickness", "SliderRow_body.legThickness", bodyPage,
                "body.legThickness", "Épaisseur des jambes", false);
            EnsureRuntimeMorphSlider("SliderRow_body.legThickness", "SliderRow_body.overallVolume", bodyPage,
                "body.overallVolume", "Gabarit du corps entier", false);
            EnsureRuntimeMorphSlider("SliderRow_face.noseHeight", "SliderRow_face.jawProjection", facePage,
                "face.jawProjection", "Projection de la mâchoire", false);
            EnsureRuntimeMorphSlider("SliderRow_face.noseHeight", "SliderRow_face.browHeight", facePage,
                "face.browHeight", "Hauteur des sourcils", false);
            EnsureRuntimeMorphSlider("SliderRow_face.noseHeight", "SliderRow_face.earSize", facePage,
                "face.earSize", "Taille des oreilles", false);

            if (uiTheme == null) uiTheme = FindFirstObjectByType<DollCreatorUITheme>();
            if (uiTheme != null) uiTheme.ApplyThemeNow();

            // The shared catalog is authoritative. Re-read it before equipping defaults so
            // the Doll prefab also works when the scene-level library helper is absent.
            if ((inventoryItems == null || inventoryItems.Count == 0) && assetCatalog != null)
            {
                inventoryItems = assetCatalog.BuildInventoryItems();
                EnsureInventoryProfiles();
            }

            if (isGameplayCharacter)
            {
                LoadActiveAppearance();
                EnsureDefaultItemsEquipped();
                EnsureGameplayBodyRendererVisible();
            }
            else if (dollRoot != null)
            {
                // A creator preview always loads the confirmed look and then a newer draft.
                LoadActiveAppearance();
                EnsureStarterPoolPreset();
                LoadAppearanceDraft();
                EnsureDefaultItemsEquipped();
                DollCreatorEyesLibraryUI.EnsureCreated(this);
                DollCreatorPresetLibraryUI.EnsureCreated(this);
                UpdateCameraFocusForTab(activeTab);
                lastAppearanceDraftFingerprint = BuildAppearanceDraftFingerprint();
            }

            if (activeTab == DollCreatorMainTab.Hairstyle ||
                activeTab == DollCreatorMainTab.ClothingAccessories ||
                (activeTab == DollCreatorMainTab.Eyes && eyelashesSubTabActive))
                RebuildInventoryGrid();
        }

        private void MigrateLegacyMorphSliderRows()
        {
            if (bodyPage == null || rigController == null) return;
            DollCreatorSliderBinding[] bindings = bodyPage.GetComponentsInChildren<DollCreatorSliderBinding>(true);
            HashSet<string> migratedIds = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < bindings.Length; i++)
            {
                DollCreatorSliderBinding binding = bindings[i];
                if (binding == null || string.IsNullOrWhiteSpace(binding.parameterId)) continue;

                string newId = null;
                string newLabel = null;
                switch (binding.parameterId)
                {
                    case "body.upperArmLength": newId = "body.armLength"; newLabel = "Longueur des bras"; break;
                    case "body.thighLength": newId = "body.legLength"; newLabel = "Longueur des jambes"; break;
                    case "body.upperArmThickness": newId = "body.armThickness"; newLabel = "Épaisseur des bras"; break;
                    case "body.thighThickness": newId = "body.legThickness"; newLabel = "Épaisseur des jambes"; break;
                    case "body.abdomenVolume": newId = "body.overallVolume"; newLabel = "Gabarit du corps entier"; break;
                    case "body.forearmLength":
                    case "body.calfLength":
                    case "body.forearmThickness":
                    case "body.calfThickness":
                    case "body.chestVolume":
                        SetMorphSliderRowActive(binding, false);
                        continue;
                    default:
                        continue;
                }

                if (!rigController.ContainsParameter(newId) || !migratedIds.Add(newId))
                {
                    SetMorphSliderRowActive(binding, false);
                    continue;
                }

                Transform row = binding.transform;
                while (row != null && !row.name.StartsWith("SliderRow_", StringComparison.Ordinal))
                    row = row.parent;
                if (row != null) row.name = "SliderRow_" + newId;

                if (row != null)
                {
                    Text[] texts = row.GetComponentsInChildren<Text>(true);
                    for (int t = 0; t < texts.Length; t++)
                    {
                        if (texts[t] != null && texts[t].gameObject.name == "Label")
                        {
                            texts[t].text = newLabel;
                            break;
                        }
                    }
                }

                binding.Bind(rigController, newId);
            }
        }

        private static void SetMorphSliderRowActive(DollCreatorSliderBinding binding, bool active)
        {
            if (binding == null) return;
            Transform row = binding.transform;
            while (row != null && !row.name.StartsWith("SliderRow_", StringComparison.Ordinal))
                row = row.parent;
            if (row != null) row.gameObject.SetActive(active);
        }

        private void EnsureGameplayBodyRendererVisible()
        {
            if (dollRoot == null) return;

            SkinnedMeshRenderer bodyRenderer = null;
            SkinnedMeshRenderer[] renderers = dollRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SkinnedMeshRenderer candidate = renderers[i];
                if (candidate == null || !string.Equals(candidate.gameObject.name, "Doll", StringComparison.Ordinal))
                    continue;

                if (bodyRenderer != null)
                {
                    Debug.LogWarning("[Doll Creator] Plusieurs SkinnedMeshRenderer nommés 'Doll' sont présents ; le corps n'a pas été modifié.", this);
                    return;
                }
                bodyRenderer = candidate;
            }

            if (bodyRenderer == null || bodyRenderer.sharedMesh == null)
            {
                Debug.LogWarning("[Doll Creator] Le SkinnedMeshRenderer du corps 'Doll' ou son mesh est absent.", this);
                return;
            }

            // The player appearance can scale the rig bones after the prefab's bounds
            // were authored. Keep the body from being culled while those morphs settle.
            bodyRenderer.gameObject.SetActive(true);
            bodyRenderer.enabled = true;
            bodyRenderer.forceRenderingOff = false;
            bodyRenderer.updateWhenOffscreen = true;

            Bounds bounds = bodyRenderer.localBounds;
            if (!IsFinite(bounds.center.x) || !IsFinite(bounds.center.y) || !IsFinite(bounds.center.z) ||
                !IsFinite(bounds.size.x) || !IsFinite(bounds.size.y) || !IsFinite(bounds.size.z) || bounds.size.sqrMagnitude < 0.0001f)
                bounds = bodyRenderer.sharedMesh.bounds;
            bounds.size = Vector3.Max(bounds.size * 1.5f, Vector3.one);
            bodyRenderer.localBounds = bounds;
        }

        private void Update()
        {
            if (dollRoot == null || dollRoot == transform || suppressAppearanceDraftSave)
                return;

            appearanceDraftAutoSaveTimer += Time.unscaledDeltaTime;
            if (appearanceDraftAutoSaveTimer < Mathf.Max(1f, appearanceDraftAutoSaveIntervalSeconds))
                return;

            appearanceDraftAutoSaveTimer = 0f;
            SaveAppearanceDraftIfChanged();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveAppearanceDraftIfChanged();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) SaveAppearanceDraftIfChanged();
        }

        private void OnApplicationQuit()
        {
            SaveAppearanceDraftIfChanged();
        }

        private void EnsureRuntimeMorphSlider(string templateName, string rowName, GameObject page,
            string parameterId, string displayLabel, bool placeFirst)
        {
            if (page == null || rigController == null || !rigController.ContainsParameter(parameterId)) return;
            Transform existing = FindDescendantByName(page.transform, rowName);
            if (existing != null) return;
            Transform template = FindDescendantByName(page.transform, templateName);
            if (template == null)
            {
                Debug.LogWarning("[Doll Creator] Impossible de créer le slider '" + displayLabel + "' : template '" + templateName + "' introuvable sous " + page.name + ".", this);
                return;
            }

            GameObject rowObject = Instantiate(template.gameObject, template.parent, false);
            rowObject.name = rowName;
            DollCreatorSliderBinding binding = rowObject.GetComponentInChildren<DollCreatorSliderBinding>(true);
            if (binding == null)
            {
                Destroy(rowObject);
                Debug.LogWarning("[Doll Creator] Le template " + templateName + " ne contient pas de DollCreatorSliderBinding.", this);
                return;
            }

            binding.Bind(rigController, parameterId);
            Slider slider = binding.GetComponent<Slider>();
            if (slider != null)
            {
                slider.minValue = 0f;
                slider.maxValue = 100f;
                slider.wholeNumbers = true;
            }

            Text[] texts = rowObject.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] == null || texts[i] == binding.valueLabel || texts[i] == binding.availabilityLabel) continue;
                if (texts[i].gameObject.name == "Label")
                {
                    texts[i].text = displayLabel;
                    break;
                }
            }

            if (placeFirst) rowObject.transform.SetAsFirstSibling();
            binding.RefreshFromController();
        }

        private static Transform FindDescendantByName(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName)) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child.name == targetName) return child;
                Transform nested = FindDescendantByName(child, targetName);
                if (nested != null) return nested;
            }
            return null;
        }

        private void OnValidate()
        {
            inventoryCardWidth = Mathf.Clamp(IsFinite(inventoryCardWidth) ? inventoryCardWidth : 112f, 60f, 400f);
            inventoryCardHeight = Mathf.Clamp(IsFinite(inventoryCardHeight) ? inventoryCardHeight : 126f, 70f, 500f);
            if (!IsFinite(previewFrontYaw)) previewFrontYaw = 180f;
            previewFrontYaw = Mathf.Clamp(previewFrontYaw, -180f, 180f);
            if (string.IsNullOrWhiteSpace(saveFolderName)) saveFolderName = "DollCreatorStandalone";
            if (string.IsNullOrWhiteSpace(saveFileName)) saveFileName = "doll_appearance_v2.json";
            if (string.IsNullOrWhiteSpace(characterName)) characterName = "Doll";
            if (string.IsNullOrWhiteSpace(characterId)) characterId = Guid.NewGuid().ToString("N");
            EnsureInventoryProfiles();
        }

        // Existing scenes may have been serialized before materialProfile existed.
        // Initialize only the profile data container; never discover or add assets/textures.
        private void EnsureInventoryProfiles()
        {
            if (inventoryItems == null) inventoryItems = new List<DollCreatorInventoryItem>();
            if (colorTargets == null) colorTargets = new List<DollCreatorColorTarget>();
            for (int i = 0; i < inventoryItems.Count; i++)
            {
                DollCreatorInventoryItem item = inventoryItems[i];
                if (item == null) continue;
                if (item.materialProfile == null) item.materialProfile = new DollCreatorMaterialProfile();
                else if (item.materialProfile.materialTemplates == null) item.materialProfile.materialTemplates = new List<Material>();
                if (item.physicsProfile == null) item.physicsProfile = new DollCreatorPhysicsAssetProfile();
                else if (item.physicsProfile.exposedColliderIds == null) item.physicsProfile.exposedColliderIds = new List<string>();
            }
        }

        public void ShowFace() => ShowMainTab(DollCreatorMainTab.Face);
        public void ShowEyes() => ShowMainTab(DollCreatorMainTab.Eyes);
        public void ShowBody() => ShowMainTab(DollCreatorMainTab.Body);
        public void ShowHair() => ShowMainTab(DollCreatorMainTab.Hairstyle);
        public void ShowClothingAccessories() => ShowMainTab(DollCreatorMainTab.ClothingAccessories);
        public void ShowClothing() => ShowClothingAccessories();
        public void ShowAccessories() => ShowHair();

        public void ShowMainTab(DollCreatorMainTab tab)
        {
            activeTab = tab;
            SetActive(facePage, tab == DollCreatorMainTab.Face);
            SetActive(eyesPage, tab == DollCreatorMainTab.Eyes);
            SetActive(bodyPage, tab == DollCreatorMainTab.Body);
            SetActive(clothingPage, tab == DollCreatorMainTab.ClothingAccessories);
            SetActive(accessoriesPage, tab == DollCreatorMainTab.Hairstyle);
            SetActive(presetsPage, tab == DollCreatorMainTab.Presets);

            if (tab == DollCreatorMainTab.Body)
            {
                if (skinColorWheel != null) skinColorWheel.SetChannel("skin");
            }
            else if (tab == DollCreatorMainTab.Eyes)
            {
                if (eyesColorWheel != null) eyesColorWheel.SetChannel("eyes");
                DollCreatorEyesLibraryUI.ApplyVisibility(this);
                if (eyelashesSubTabActive) RebuildInventoryGrid();
            }
            else if (tab == DollCreatorMainTab.Hairstyle)
            {
                activeInventoryCategory = DollCreatorInventoryCategory.Hair;
                EnsureDefaultItemEquipped(activeInventoryCategory);
                if (accessoriesColorWheel != null) accessoriesColorWheel.SetChannel("hair");
                RebuildInventoryGrid();
            }
            else if (tab == DollCreatorMainTab.ClothingAccessories)
            {
                if (!IsWardrobeCategory(activeInventoryCategory)) activeInventoryCategory = DollCreatorInventoryCategory.Outfit;
                EnsureDefaultItemEquipped(activeInventoryCategory);
                UpdateWardrobeColorWheelChannel();
                RebuildInventoryGrid();
            }
            else if (tab == DollCreatorMainTab.Presets)
            {
                DollCreatorPresetLibraryUI.Refresh(this);
            }
            UpdateCameraFocusForTab(tab);
            if (statusText != null) statusText.text = GetTabStatus(tab);
        }

        /// <summary>Switches between the existing eye controls and the eyelash asset library.</summary>
        public void ShowEyesSubTab(bool showEyelashes)
        {
            eyelashesSubTabActive = showEyelashes;
            selectedItem = null;
            if (showEyelashes) activeInventoryCategory = DollCreatorInventoryCategory.Eyelashes;
            DollCreatorEyesLibraryUI.ApplyVisibility(this);
            if (activeTab == DollCreatorMainTab.Eyes)
            {
                if (showEyelashes) RebuildInventoryGrid();
                UpdateCameraFocusForTab(DollCreatorMainTab.Eyes);
            }
            if (statusText != null)
                statusText.text = showEyelashes
                    ? "Yeux — bibliothèque de cils."
                    : GetTabStatus(DollCreatorMainTab.Eyes);
        }

        private void UpdateCameraFocusForTab(DollCreatorMainTab tab)
        {
            if (previewCamera == null || dollRoot == null) return;

            Transform head = FindUniqueBone("head");
            Transform focus = dollRoot;
            Vector3 localOffset = new Vector3(0f, 0.88f, 0f);
            float targetDistance = 2.8f;
            float targetPitch = 5f;

            switch (tab)
            {
                case DollCreatorMainTab.Eyes:
                    focus = head != null ? head : dollRoot;
                    localOffset = head != null ? new Vector3(0f, 0.025f, 0f) : new Vector3(0f, 1.45f, 0f);
                    targetDistance = 0.86f;
                    targetPitch = 5f;
                    break;
                case DollCreatorMainTab.Face:
                    focus = head != null ? head : dollRoot;
                    localOffset = head != null ? new Vector3(0f, 0.02f, 0f) : new Vector3(0f, 1.45f, 0f);
                    targetDistance = 1.12f;
                    targetPitch = 5f;
                    break;
                case DollCreatorMainTab.Hairstyle:
                    focus = head != null ? head : dollRoot;
                    localOffset = head != null ? new Vector3(0f, 0.12f, 0f) : new Vector3(0f, 1.55f, 0f);
                    targetDistance = 1.75f;
                    targetPitch = 7f;
                    break;
                case DollCreatorMainTab.Body:
                case DollCreatorMainTab.ClothingAccessories:
                case DollCreatorMainTab.Presets:
                    focus = dollRoot;
                    localOffset = new Vector3(0f, 0.88f, 0f);
                    targetDistance = tab == DollCreatorMainTab.Body ? 2.85f : 2.7f;
                    targetPitch = 5f;
                    break;
            }

            previewCamera.FocusOn(focus, localOffset, targetDistance, targetPitch);
        }

        public void ShowClothingCategory(DollCreatorInventoryCategory category)
        {
            if (!IsWardrobeCategory(category)) return;
            activeInventoryCategory = category;
            selectedItem = null;
            EnsureDefaultItemEquipped(category);
            UpdateWardrobeColorWheelChannel();
            RebuildInventoryGrid();
            SetStatus(GetTabStatus(DollCreatorMainTab.ClothingAccessories));
        }

        public void ShowAccessoryCategory(DollCreatorInventoryCategory category)
        {
            if (category == DollCreatorInventoryCategory.Hair) { ShowHair(); return; }
            if (category == DollCreatorInventoryCategory.Accessory)
            {
                ShowClothingAccessories();
                ShowClothingCategory(DollCreatorInventoryCategory.Accessory);
            }
        }

        private void UpdateWardrobeColorWheelChannel()
        {
            if (clothingColorWheel != null)
                clothingColorWheel.SetChannel(activeInventoryCategory == DollCreatorInventoryCategory.Accessory ? "accessories" : "clothing");
        }

        /// <summary>
        /// Equips one explicitly marked default per category when no item from that
        /// category is already equipped. Creator and gameplay use the same Doll inventory data.
        /// </summary>
        private void EnsureDefaultItemsEquipped()
        {
            if (inventoryItems == null) return;
            HashSet<DollCreatorInventoryCategory> categories = new HashSet<DollCreatorInventoryCategory>();
            for (int i = 0; i < inventoryItems.Count; i++)
            {
                DollCreatorInventoryItem item = inventoryItems[i];
                if (item == null || !item.isDefault || item.prefab == null || !categories.Add(item.category))
                    continue;
                EnsureDefaultItemEquipped(item.category);
            }

            if (activeTab == DollCreatorMainTab.Hairstyle)
                SelectDefaultItemForCategory(DollCreatorInventoryCategory.Hair);
            else if (activeTab == DollCreatorMainTab.ClothingAccessories)
                SelectDefaultItemForCategory(activeInventoryCategory);
        }

        private void EnsureDefaultItemEquipped(DollCreatorInventoryCategory category)
        {
            if (inventoryItems == null) return;
            foreach (string equippedId in equippedItemIds.Values)
            {
                DollCreatorInventoryItem equipped = FindInventoryItem(equippedId);
                if (equipped != null && equipped.category == category)
                {
                    selectedItem = equipped;
                    return;
                }
            }

            for (int i = 0; i < inventoryItems.Count; i++)
            {
                DollCreatorInventoryItem candidate = inventoryItems[i];
                if (candidate == null || candidate.category != category || !candidate.isDefault || candidate.prefab == null) continue;
                EquipItem(candidate);
                return;
            }
        }

        private void SelectDefaultItemForCategory(DollCreatorInventoryCategory category)
        {
            if (inventoryItems == null) return;
            for (int i = 0; i < inventoryItems.Count; i++)
            {
                DollCreatorInventoryItem item = inventoryItems[i];
                if (item != null && item.category == category && item.isDefault)
                {
                    selectedItem = item;
                    return;
                }
            }
        }

        private static bool IsWardrobeCategory(DollCreatorInventoryCategory category)
        {
            return category == DollCreatorInventoryCategory.Outfit || category == DollCreatorInventoryCategory.Bottom ||
                   category == DollCreatorInventoryCategory.Top || category == DollCreatorInventoryCategory.Shoes ||
                   category == DollCreatorInventoryCategory.Accessory;
        }

        public Color GetColor(string channelId)
        {
            if (string.IsNullOrEmpty(channelId)) return Color.white;
            string normalized = channelId.Trim().ToLowerInvariant();
            if (normalized == "clothing" || normalized == "accessories")
            {
                if (!editGlobalPalette && selectedItem != null && string.Equals(GetItemColorChannel(selectedItem), normalized, StringComparison.OrdinalIgnoreCase))
                    return GetEffectiveItemZoneColor(selectedItem, activeColorZone);
                return GetGlobalZoneColor(normalized, activeColorZone);
            }
            if (normalized == "hair" && !editGlobalPalette && selectedItem != null && selectedItem.category == DollCreatorInventoryCategory.Hair)
            {
                DollCreatorRuntimeItemColors state = GetItemColorState(selectedItem.id);
                return state.overrideHair ? state.hairColor : GetHairDefault(selectedItem);
            }
            Color color;
            if (colors.TryGetValue(normalized, out color)) return color;
            return Color.white;
        }

        public void SetColor(string channelId, Color color)
        {
            if (string.IsNullOrWhiteSpace(channelId) || !IsFinite(color)) return;
            string normalized = channelId.Trim().ToLowerInvariant();
            if (normalized == "clothing" || normalized == "accessories")
            {
                if (!editGlobalPalette && selectedItem != null && string.Equals(GetItemColorChannel(selectedItem), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    DollCreatorRuntimeItemColors state = GetItemColorState(selectedItem.id);
                    SetItemZoneOverride(state, activeColorZone, color);
                    ApplyItemAppearance(selectedItem);
                }
                else
                {
                    colors[GetZoneKey(normalized, activeColorZone)] = color;
                    ReapplyEquippedCategory(normalized);
                }
                RefreshColorWheels();
                return;
            }
            if (normalized == "hair")
            {
                if (!editGlobalPalette && selectedItem != null && selectedItem.category == DollCreatorInventoryCategory.Hair)
                {
                    DollCreatorRuntimeItemColors state = GetItemColorState(selectedItem.id);
                    state.overrideHair = true;
                    state.hairColor = color;
                    ApplyItemAppearance(selectedItem);
                }
                else
                {
                    colors["hair"] = color;
                    ReapplyEquippedCategory("hair");
                }
                RefreshColorWheels();
                return;
            }
            colors[normalized] = color;
            ApplyColorChannel(normalized, color);
            RefreshColorWheels();
        }

        public void SelectColorZone(DollCreatorColorZone zone)
        {
            activeColorZone = zone;
            RefreshColorWheels();
        }
        public void SelectColorZoneX() => SelectColorZone(DollCreatorColorZone.X);
        public void SelectColorZoneY() => SelectColorZone(DollCreatorColorZone.Y);
        public void SelectColorZoneZ() => SelectColorZone(DollCreatorColorZone.Z);
        public void CycleColorZone()
        {
            activeColorZone = (DollCreatorColorZone)(((int)activeColorZone + 1) % 3);
            RefreshColorWheels();
            SetStatus("Zone de couleur " + activeColorZone.ToString() + " sélectionnée.");
        }
        public void SetGlobalPaletteEditing(bool enabled)
        {
            editGlobalPalette = enabled;
            RefreshColorWheels();
        }
        public void ToggleGlobalPaletteEditing()
        {
            SetGlobalPaletteEditing(!editGlobalPalette);
            SetStatus(editGlobalPalette ? "Édition de la palette globale." : "Édition des couleurs de l'asset sélectionné.");
        }

        public void ClearSelectedItemColorOverride()
        {
            if (selectedItem == null) return;
            DollCreatorRuntimeItemColors state = GetItemColorState(selectedItem.id);
            if (selectedItem.category == DollCreatorInventoryCategory.Hair)
            {
                state.overrideHair = false;
            }
            else
            {
                switch (activeColorZone)
                {
                    case DollCreatorColorZone.X: state.overrideX = false; break;
                    case DollCreatorColorZone.Y: state.overrideY = false; break;
                    case DollCreatorColorZone.Z: state.overrideZ = false; break;
                }
            }
            ApplyItemAppearance(selectedItem);
            RefreshColorWheels();
        }

        public void ResetAll()
        {
            if (rigController != null) rigController.ResetToDefaults();
            colors["skin"] = ReadInitialMaterialColor("skin", defaultSkinColor);
            colors["eyes"] = ReadInitialMaterialColor("eyes", defaultEyeColor);
            colors["hair"] = defaultHairColor;
            colors["clothing.x"] = defaultColorX;
            colors["clothing.y"] = defaultColorY;
            colors["clothing.z"] = defaultColorZ;
            colors["accessories.x"] = defaultColorX;
            colors["accessories.y"] = defaultColorY;
            colors["accessories.z"] = defaultColorZ;
            foreach (DollCreatorRuntimeItemColors state in itemColorOverrides.Values)
            {
                state.overrideX = state.overrideY = state.overrideZ = state.overrideHair = false;
            }
            foreach (KeyValuePair<string, Color> pair in colors) ApplyColorChannel(pair.Key, pair.Value);
            foreach (KeyValuePair<string, GameObject> pair in equippedBySlot)
            {
                DollCreatorInventoryItem item = FindInventoryItem(equippedItemIds.ContainsKey(pair.Key) ? equippedItemIds[pair.Key] : string.Empty);
                if (item != null) ApplyItemAppearance(item);
            }
            RefreshColorWheels();
            if (previewCamera != null)
            {
                previewCamera.ResetView();
                UpdateCameraFocusForTab(activeTab);
            }
            RefreshAllSliderWidgets();
            SetStatus("Morphologie et couleurs réinitialisées. Les vêtements équipés sont conservés.");
        }

        public void ConfirmAndSave()
        {
            try
            {
                if (currentAppearanceHasPoolIdentity) SaveCharacter();
                else SaveAsNewCharacter();
                SetStatus("Doll enregistrée dans le pool : " + LastSavedPath);
                Debug.Log("[Doll Creator] Personnage sauvegardé : " + LastSavedPath, this);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                SetStatus("Échec de sauvegarde : " + exception.Message);
            }
        }

        /// <summary>
        /// Confirms the current appearance, writes the stable gameplay appearance snapshot,
        /// then enters the Main scene. This is the action used by the creator's final button.
        /// </summary>
        public void ConfirmAndStartGame()
        {
            try
            {
                if (currentAppearanceHasPoolIdentity) SaveCharacter();
                else SaveAsNewCharacter();
                if (!SaveActiveAppearance())
                    throw new IOException("Impossible d'écrire l'apparence active du joueur.");

                const string gameplaySceneName = "Main";
                if (!Application.CanStreamedLevelBeLoaded(gameplaySceneName))
                    throw new InvalidOperationException("La scène '" + gameplaySceneName + "' n'est pas dans les Build Settings.");

                suppressAppearanceDraftSave = true;
                DeleteAppearanceDraftFiles();
                Time.timeScale = 1f;
                SceneManager.LoadScene(gameplaySceneName);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                SetStatus("Impossible de lancer la partie : " + exception.Message);
            }
        }

        /// <summary>Copies the last saved character into a stable file read by the gameplay Doll instance.</summary>
        public bool SaveActiveAppearance()
        {
            if (string.IsNullOrWhiteSpace(LastSavedPath) || !File.Exists(LastSavedPath))
                return false;

            string path = GetActiveAppearancePath();
            try
            {
                string json = File.ReadAllText(LastSavedPath);
                WriteTextWithBackup(path, json);
                DollCreatorAppearanceFile file = JsonUtility.FromJson<DollCreatorAppearanceFile>(json);
                activeAppearanceSavedUtc = file != null ? ParseAppearanceSavedUtc(file.savedUtc) : DateTime.MinValue;
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError("[Doll Creator] Impossible de sauvegarder l'apparence active : " + exception.Message, this);
                return false;
            }
        }

        /// <summary>Loads the active character snapshot on the gameplay Doll instance.</summary>
        public bool LoadActiveAppearance()
        {
            string path = GetActiveAppearancePath();
            DollCreatorAppearanceFile file;
            string loadedFrom;
            if (!TryReadAppearanceFile(path, out file, out loadedFrom))
                return false;
            if (!string.Equals(loadedFrom, path, StringComparison.OrdinalIgnoreCase))
                Debug.LogWarning("[Doll Creator] Apparence active récupérée depuis le fichier de secours.", this);

            try
            {
                ApplyAppearanceFile(file);
                LastSavedPath = path;
                currentAppearanceHasPoolIdentity = false;
                activeAppearanceSavedUtc = ParseAppearanceSavedUtc(file.savedUtc);
                SetStatus("Apparence du joueur chargée.");
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError("[Doll Creator] Impossible de charger l'apparence active : " + exception.Message, this);
                return false;
            }
        }

        private bool LoadAppearanceDraft()
        {
            string path = GetAppearanceDraftPath();
            DollCreatorAppearanceFile file;
            string loadedFrom;
            if (!TryReadAppearanceFile(path, out file, out loadedFrom))
                return false;
            if (!string.Equals(loadedFrom, path, StringComparison.OrdinalIgnoreCase))
                Debug.LogWarning("[Doll Creator] Brouillon récupéré depuis le fichier de secours.", this);

            DateTime draftSavedUtc = ParseAppearanceSavedUtc(file.savedUtc);
            if (activeAppearanceSavedUtc != DateTime.MinValue &&
                draftSavedUtc != DateTime.MinValue &&
                draftSavedUtc <= activeAppearanceSavedUtc)
                return false;

            try
            {
                ApplyAppearanceFile(file);
                characterId = Guid.NewGuid().ToString("N");
                LastSavedPath = string.Empty;
                currentAppearanceHasPoolIdentity = false;
                SetStatus("Brouillon d'apparence récupéré.");
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Doll Creator] Brouillon d'apparence illisible : " + exception.Message, this);
                return false;
            }
        }

        private bool SaveAppearanceDraftIfChanged()
        {
            if (dollRoot == null || dollRoot == transform || suppressAppearanceDraftSave)
                return false;

            try
            {
                DollCreatorAppearanceFile file = BuildAppearanceFile();
                file.savedUtc = string.Empty;
                string fingerprint = JsonUtility.ToJson(file, false);
                if (string.Equals(fingerprint, lastAppearanceDraftFingerprint, StringComparison.Ordinal))
                    return true;

                file.savedUtc = DateTime.UtcNow.ToString("o");
                WriteTextWithBackup(GetAppearanceDraftPath(), JsonUtility.ToJson(file, true));
                lastAppearanceDraftFingerprint = fingerprint;
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Doll Creator] Autosauvegarde du brouillon impossible : " + exception.Message, this);
                return false;
            }
        }

        private string BuildAppearanceDraftFingerprint()
        {
            DollCreatorAppearanceFile file = BuildAppearanceFile();
            file.savedUtc = string.Empty;
            return JsonUtility.ToJson(file, false);
        }

        private void DeleteAppearanceDraftFiles()
        {
            string path = GetAppearanceDraftPath();
            try
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
                if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Doll Creator] Impossible de nettoyer le brouillon : " + exception.Message, this);
            }
        }

        private string GetAppearanceDraftPath()
        {
            string safeFolder = SafeFilePart(saveFolderName);
            return Path.Combine(Application.persistentDataPath, safeFolder, "appearance_draft.json");
        }

        private static bool TryReadAppearanceFile(string path, out DollCreatorAppearanceFile file, out string loadedFrom)
        {
            file = null;
            loadedFrom = null;
            string[] candidates = { path, path + ".bak" };
            for (int i = 0; i < candidates.Length; i++)
            {
                string candidate = candidates[i];
                if (!File.Exists(candidate)) continue;

                try
                {
                    DollCreatorAppearanceFile parsed = JsonUtility.FromJson<DollCreatorAppearanceFile>(File.ReadAllText(candidate));
                    if (parsed == null) throw new InvalidDataException("Le JSON ne contient pas d'apparence.");
                    file = parsed;
                    loadedFrom = candidate;
                    if (!string.Equals(candidate, path, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Copy(candidate, path, true); }
                        catch (Exception repairError) { Debug.LogWarning("[Doll Creator] Récupération du fichier de secours incomplète : " + repairError.Message); }
                    }
                    return true;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Doll Creator] Fichier d'apparence illisible (" + candidate + ") : " + exception.Message);
                }
            }
            return false;
        }

        private static DateTime ParseAppearanceSavedUtc(string value)
        {
            DateTime parsed;
            return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed)
                ? parsed
                : DateTime.MinValue;
        }

        private static void WriteTextWithBackup(string path, string contents)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temporaryPath = path + ".tmp";
            string backupPath = path + ".bak";

            try
            {
                File.WriteAllText(temporaryPath, contents);
                if (File.Exists(path))
                {
                    File.Copy(path, backupPath, true);
                    try
                    {
                        File.Replace(temporaryPath, path, null);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        File.Copy(temporaryPath, path, true);
                        File.Delete(temporaryPath);
                    }
                    catch (IOException)
                    {
                        File.Copy(temporaryPath, path, true);
                        File.Delete(temporaryPath);
                    }
                }
                else
                {
                    File.Move(temporaryPath, path);
                }
            }
            catch
            {
                try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }
                throw;
            }
        }

        private string GetActiveAppearancePath()
        {
            string safeFolder = SafeFilePart(saveFolderName);
            return Path.Combine(Application.persistentDataPath, safeFolder, "active_character.json");
        }

        public string SaveCharacter()
        {
            if (string.IsNullOrWhiteSpace(characterId)) characterId = Guid.NewGuid().ToString("N");
            DollCreatorAppearanceFile file = BuildAppearanceFile();
            string safeFolder = SafeFilePart(saveFolderName);
            string directory = Path.Combine(Application.persistentDataPath, safeFolder, "Characters");
            Directory.CreateDirectory(directory);
            string safeId = Guid.TryParse(characterId, out Guid parsedId) ? parsedId.ToString("N") : Guid.NewGuid().ToString("N");
            characterId = safeId;
            file.characterId = safeId;
            string filename = SafeFilePart(characterName) + "_" + safeId + ".json";
            LastSavedPath = Path.Combine(directory, filename);
            WriteTextWithBackup(LastSavedPath, JsonUtility.ToJson(file, true));
            currentAppearanceHasPoolIdentity = true;
            return LastSavedPath;
        }

        /// <summary>Stores the current appearance as a separate character entry with a new stable ID.</summary>
        public string SaveAsNewCharacter()
        {
            currentAppearanceHasPoolIdentity = false;
            characterId = Guid.NewGuid().ToString("N");
            LastSavedPath = string.Empty;
            return SaveCharacter();
        }

        public string ExportCharacter(string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(destinationPath)) throw new ArgumentException("Destination d'export vide.", nameof(destinationPath));
            string sourcePath = SaveCharacter();
            string fullDestination = Path.GetFullPath(destinationPath);
            string sourceFullPath = Path.GetFullPath(sourcePath);
            if (!string.Equals(sourceFullPath, fullDestination, StringComparison.OrdinalIgnoreCase))
            {
                string directory = Path.GetDirectoryName(fullDestination);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.Copy(sourceFullPath, fullDestination, true);
            }
            return fullDestination;
        }

        public bool LoadCharacter(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                SetStatus("Fichier de personnage introuvable.");
                return false;
            }
            try
            {
                DollCreatorAppearanceFile file;
                string loadedFrom;
                if (!TryReadAppearanceFile(sourcePath, out file, out loadedFrom))
                    throw new InvalidDataException("Le fichier JSON ne contient pas de personnage valide.");
                if (!string.Equals(loadedFrom, sourcePath, StringComparison.OrdinalIgnoreCase))
                    Debug.LogWarning("[Doll Creator] Preset récupéré depuis son fichier de secours.", this);
                ApplyAppearanceFile(file);
                LastSavedPath = Path.GetFullPath(sourcePath);
                currentAppearanceHasPoolIdentity = true;
                SetStatus("Personnage chargé : " + characterName);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                SetStatus("Échec du chargement : " + exception.Message);
                return false;
            }
        }

        /// <summary>
        /// Loads a pool preset as a starting point for a new character.
        /// The source entry keeps its original ID and is never overwritten by this draft.
        /// </summary>
        public bool LoadPresetAsNewCharacter(string sourcePath)
        {
            if (!LoadCharacter(sourcePath)) return false;

            characterId = Guid.NewGuid().ToString("N");
            LastSavedPath = string.Empty;
            currentAppearanceHasPoolIdentity = false;
            return true;
        }

        public bool ImportCharacter(string sourcePath)
        {
            if (!LoadCharacter(sourcePath)) return false;
            try
            {
                // An import creates a new local entry instead of replacing a character
                // that happens to carry the same ID as the external JSON file.
                characterId = Guid.NewGuid().ToString("N");
                LastSavedPath = string.Empty;
                SaveCharacter();
                SetStatus("Personnage importé : " + characterName);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                SetStatus("Import chargé, mais copie locale impossible : " + exception.Message);
                return false;
            }
        }

        public List<string> GetSavedCharacterFiles()
        {
            string directory = Path.Combine(Application.persistentDataPath, SafeFilePart(saveFolderName), "Characters");
            if (!Directory.Exists(directory)) return new List<string>();
            return new List<string>(Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly));
        }

        /// <summary>
        /// The Characters folder is also the curated appearance pool. Normal saves and
        /// completed characters enter it; generated ragdoll copies never call this method.
        /// </summary>
        private void EnsureStarterPoolPreset()
        {
            if (dollRoot == null || GetSavedCharacterFiles().Count > 0) return;

            try
            {
                DollCreatorAppearanceFile file = BuildAppearanceFile();
                string id = Guid.NewGuid().ToString("N");
                file.characterId = id;
                file.characterName = "Default Doll";
                file.savedUtc = DateTime.UtcNow.ToString("o");

                string directory = Path.Combine(Application.persistentDataPath, SafeFilePart(saveFolderName), "Characters");
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "Default_Doll_" + id + ".json");
                WriteTextWithBackup(path, JsonUtility.ToJson(file, true));
                Debug.Log("[Doll Creator] Preset de départ ajouté au pool : " + path, this);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Doll Creator] Impossible de créer le preset de départ : " + exception.Message, this);
            }
        }

        /// <summary>Adds the current finished appearance to the pool under a new unique ID.</summary>
        public string AddCurrentAppearanceToPool(string presetName)
        {
            if (!string.IsNullOrWhiteSpace(presetName))
                characterName = presetName.Trim();
            return SaveAsNewCharacter();
        }

        /// <summary>
        /// Chooses one saved appearance at random and applies its rig, colors and compatible
        /// inventory assets to a cloned Doll. The temporary manager is disabled immediately
        /// after applying so it cannot save or load gameplay state.
        /// </summary>
        public bool TryApplyRandomSavedAppearance(GameObject targetDoll, System.Random random, out string presetName)
        {
            presetName = string.Empty;
            if (targetDoll == null) return false;

            List<string> files = GetSavedCharacterFiles();
            if (files == null || files.Count == 0) return false;
            if (random == null) random = new System.Random();

            int first = random.Next(files.Count);
            for (int i = 0; i < files.Count; i++)
            {
                string path = files[(first + i) % files.Count];
                try
                {
                    if (!File.Exists(path)) continue;
                    DollCreatorAppearanceFile file = JsonUtility.FromJson<DollCreatorAppearanceFile>(File.ReadAllText(path));
                    if (file == null) continue;
                    if (!ApplyAppearanceToRuntimeClone(targetDoll, file)) continue;

                    presetName = string.IsNullOrWhiteSpace(file.characterName)
                        ? Path.GetFileNameWithoutExtension(path)
                        : file.characterName;
                    return true;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Doll Creator] Preset ignoré (" + Path.GetFileName(path) + ") : " + exception.Message, this);
                }
            }

            return false;
        }

        private bool ApplyAppearanceToRuntimeClone(GameObject targetDoll, DollCreatorAppearanceFile file)
        {
            if (targetDoll == null || file == null) return false;

            // The source Doll is cloned from the live Creator preview. Remove its currently
            // equipped assets before applying the selected pool entry to avoid stacked outfits.
            Transform[] existingChildren = targetDoll.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < existingChildren.Length; i++)
            {
                Transform child = existingChildren[i];
                if (child == null || child == targetDoll.transform ||
                    !child.name.StartsWith("Equipped_", StringComparison.Ordinal)) continue;
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }

            DollCreatorManager applier = targetDoll.GetComponent<DollCreatorManager>();
            if (applier == null) applier = targetDoll.AddComponent<DollCreatorManager>();

            try
            {
                applier.enabled = true;
                applier.dollRoot = targetDoll.transform;
                applier.rigController = targetDoll.GetComponent<DollRigMorphController>();
                applier.physicsRig = null;
                applier.previewCamera = null;
                applier.uiTheme = null;
                applier.facePage = null;
                applier.eyesPage = null;
                applier.bodyPage = null;
                applier.clothingPage = null;
                applier.accessoriesPage = null;
                applier.presetsPage = null;
                applier.statusText = null;
                applier.eyesColorWheel = null;
                applier.skinColorWheel = null;
                applier.clothingColorWheel = null;
                applier.accessoriesColorWheel = null;
                applier.clothingInventoryGrid = null;
                applier.accessoriesInventoryGrid = null;
                applier.clothingEmptyState = null;
                applier.accessoriesEmptyState = null;
                applier.inventoryItems = inventoryItems;
                applier.colorTargets = new List<DollCreatorColorTarget>();
                applier.saveFolderName = saveFolderName;
                applier.saveFileName = saveFileName;
                applier.defaultStaticAttachBoneName = defaultStaticAttachBoneName;
                applier.defaultSkinColor = defaultSkinColor;
                applier.defaultEyeColor = defaultEyeColor;
                applier.defaultHairColor = defaultHairColor;
                applier.defaultClothingColor = defaultClothingColor;
                applier.defaultAccessoryColor = defaultAccessoryColor;
                applier.defaultColorX = defaultColorX;
                applier.defaultColorY = defaultColorY;
                applier.defaultColorZ = defaultColorZ;

                applier.EnsureInventoryProfiles();
                applier.RebuildBoneLookup();
                applier.EnsureDefaultDollColorTargets();
                applier.InitializeColors();
                applier.ApplyAppearanceFile(file);
                applier.enabled = false;
                return true;
            }
            catch (Exception exception)
            {
                applier.enabled = false;
                Debug.LogWarning("[Doll Creator] Impossible d'appliquer un preset à une Doll générée : " + exception.Message, targetDoll);
                return false;
            }
        }

        private DollCreatorAppearanceFile BuildAppearanceFile()
        {
            DollCreatorAppearanceFile file = new DollCreatorAppearanceFile
            {
                characterId = characterId,
                characterName = characterName,
                savedUtc = DateTime.UtcNow.ToString("o")
            };
            foreach (KeyValuePair<string, string> pair in equippedItemIds)
                file.equippedItems.Add(new DollCreatorSavedItem { slotId = pair.Key, itemId = pair.Value });
            foreach (KeyValuePair<string, Color> pair in colors)
                file.colors.Add(new DollCreatorSavedColor { channelId = pair.Key, color = pair.Value });
            foreach (KeyValuePair<string, DollCreatorRuntimeItemColors> pair in itemColorOverrides)
            {
                DollCreatorRuntimeItemColors state = pair.Value;
                file.itemColors.Add(new DollCreatorSavedItemColors
                {
                    itemId = pair.Key,
                    overrideX = state.overrideX, overrideY = state.overrideY, overrideZ = state.overrideZ, overrideHair = state.overrideHair,
                    colorX = state.colorX, colorY = state.colorY, colorZ = state.colorZ, hairColor = state.hairColor
                });
            }
            if (rigController != null) file.rigValues = rigController.CaptureAppearanceValues();
            return file;
        }

        private void ApplyAppearanceFile(DollCreatorAppearanceFile file)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            ClearAllEquippedItems();
            selectedItem = null;
            if (!string.IsNullOrWhiteSpace(file.characterId) && Guid.TryParse(file.characterId, out Guid importedId))
                characterId = importedId.ToString("N");
            else
                characterId = Guid.NewGuid().ToString("N");
            if (!string.IsNullOrWhiteSpace(file.characterName)) characterName = file.characterName;

            colors.Clear();
            if (file.colors != null)
            {
                for (int i = 0; i < file.colors.Count; i++)
                {
                    DollCreatorSavedColor saved = file.colors[i];
                    if (saved != null && !string.IsNullOrWhiteSpace(saved.channelId) && IsFinite(saved.color)) colors[saved.channelId] = saved.color;
                }
            }
            // Migration from schema 1.x: the former single clothing/accessory tint becomes the three zone defaults.
            Color legacy;
            if (colors.TryGetValue("clothing", out legacy))
                for (int i = 0; i < 3; i++) colors[GetZoneKey("clothing", (DollCreatorColorZone)i)] = legacy;
            if (colors.TryGetValue("accessories", out legacy))
                for (int i = 0; i < 3; i++) colors[GetZoneKey("accessories", (DollCreatorColorZone)i)] = legacy;
            EnsureDefaultColorEntries();

            itemColorOverrides.Clear();
            if (file.itemColors != null)
            {
                for (int i = 0; i < file.itemColors.Count; i++)
                {
                    DollCreatorSavedItemColors saved = file.itemColors[i];
                    if (saved == null || string.IsNullOrWhiteSpace(saved.itemId)) continue;
                    itemColorOverrides[saved.itemId] = new DollCreatorRuntimeItemColors
                    {
                        overrideX = saved.overrideX, overrideY = saved.overrideY, overrideZ = saved.overrideZ, overrideHair = saved.overrideHair,
                        colorX = saved.colorX, colorY = saved.colorY, colorZ = saved.colorZ, hairColor = saved.hairColor
                    };
                }
            }

            if (rigController != null)
            {
                rigController.ResetToDefaults();
                if (file.rigValues != null) rigController.ApplyAppearanceValues(file.rigValues);
            }

            if (file.equippedItems != null)
            {
                for (int i = 0; i < file.equippedItems.Count; i++)
                {
                    DollCreatorSavedItem saved = file.equippedItems[i];
                    if (saved == null) continue;
                    DollCreatorInventoryItem item = FindInventoryItem(saved.itemId);
                    if (item == null)
                    {
                        Debug.LogWarning("[Doll Creator] Asset non disponible dans la bibliothèque : " + saved.itemId, this);
                        continue;
                    }
                    EquipItem(item);
                }
            }

            foreach (KeyValuePair<string, Color> pair in colors) ApplyColorChannel(pair.Key, pair.Value);
            RefreshColorWheels();
            RefreshAllSliderWidgets();
            RebuildInventoryGrid();
        }

        private void ClearAllEquippedItems()
        {
            foreach (GameObject instance in equippedBySlot.Values)
            {
                if (instance == null) continue;
                UnbindPhysicsAdapters(instance);
                Destroy(instance);
            }
            equippedBySlot.Clear();
            equippedItemIds.Clear();
        }

        /// <summary>Equipe un asset de la bibliothèque en conservant son rig et ses offsets configurés.</summary>
        public void EquipItem(DollCreatorInventoryItem item)
        {
            if (item == null || item.prefab == null)
            {
                SetStatus("Cet élément n'a pas de prefab assigné dans la bibliothèque d'assets.");
                return;
            }
            if (dollRoot == null)
            {
                SetStatus("Doll Root n'est pas assigné dans DollCreatorManager.");
                return;
            }
            if (string.IsNullOrWhiteSpace(item.id))
            {
                SetStatus("Chaque élément d'inventaire doit avoir un ID stable.");
                return;
            }

            selectedItem = item;
            string slot = GetSlotId(item);
            string alreadyEquipped;
            if (equippedItemIds.TryGetValue(slot, out alreadyEquipped) &&
                string.Equals(alreadyEquipped, item.id, StringComparison.Ordinal))
            {
                ApplyItemAppearance(item);
                RefreshColorWheels();
                SetStatus(item.displayName + " sélectionné pour personnalisation.");
                return;
            }

            if (item.category == DollCreatorInventoryCategory.Outfit)
                RemoveEquippedCategories(DollCreatorInventoryCategory.Outfit, DollCreatorInventoryCategory.Top, DollCreatorInventoryCategory.Bottom);
            else if (item.category == DollCreatorInventoryCategory.Top || item.category == DollCreatorInventoryCategory.Bottom)
                RemoveEquippedCategories(DollCreatorInventoryCategory.Outfit);
            RemoveEquippedSlot(slot);

            GameObject instance = Instantiate(item.prefab, dollRoot, false);
            instance.name = "Equipped_" + (string.IsNullOrWhiteSpace(item.displayName) ? item.id : item.displayName);
            string error;
            if (!TryAttachAndRemap(instance, item, out error))
            {
                Destroy(instance);
                SetStatus("Impossible d'équiper " + item.displayName + " : " + error);
                return;
            }

            equippedBySlot[slot] = instance;
            equippedItemIds[slot] = item.id;
            BindPhysicsAdapters(instance, item);
            ApplyItemAppearance(item);
            RefreshColorWheels();
            SetStatus(item.displayName + " équipé et sélectionné.");
        }

        /// <summary>Sélectionne un asset déjà connu pour éditer ses couleurs sans le rééquiper.</summary>
        public void SelectItemForColorEditing(string itemId)
        {
            DollCreatorInventoryItem item = FindInventoryItem(itemId);
            if (item == null) return;
            selectedItem = item;
            RefreshColorWheels();
        }

        private void RemoveEquippedCategories(params DollCreatorInventoryCategory[] categories)
        {
            if (categories == null || categories.Length == 0) return;
            List<string> slotsToRemove = new List<string>();
            foreach (KeyValuePair<string, string> pair in equippedItemIds)
            {
                DollCreatorInventoryItem existing = FindInventoryItem(pair.Value);
                if (existing == null) continue;
                for (int i = 0; i < categories.Length; i++)
                {
                    if (existing.category == categories[i])
                    {
                        slotsToRemove.Add(pair.Key);
                        break;
                    }
                }
            }
            for (int i = 0; i < slotsToRemove.Count; i++) RemoveEquippedSlot(slotsToRemove[i]);
        }

        public void RemoveEquippedSlot(string slotId)
        {
            if (string.IsNullOrWhiteSpace(slotId)) return;
            GameObject instance;
            if (equippedBySlot.TryGetValue(slotId, out instance))
            {
                equippedBySlot.Remove(slotId);
                if (instance != null)
                {
                    UnbindPhysicsAdapters(instance);
                    Destroy(instance);
                }
            }

            string itemId;
            if (equippedItemIds.TryGetValue(slotId, out itemId) && selectedItem != null &&
                string.Equals(selectedItem.id, itemId, StringComparison.Ordinal))
                selectedItem = null;
            equippedItemIds.Remove(slotId);
        }

        private void OnDestroy()
        {
            if (!suppressAppearanceDraftSave) SaveAppearanceDraftIfChanged();
            if (boundPhysicsAdapters == null) return;
            List<GameObject> instances = new List<GameObject>(boundPhysicsAdapters.Keys);
            for (int i = 0; i < instances.Count; i++) UnbindPhysicsAdapters(instances[i]);
        }

        private void BindPhysicsAdapters(GameObject instance, DollCreatorInventoryItem item)
        {
            if (instance == null || item == null || item.physicsProfile == null || !item.physicsProfile.bindAdaptersOnEquip)
                return;

            // EZSoftBone is optional. Detect its runtime component by its public full type name
            // and add our adapter only to this equipped instance (never to the source prefab).
            // The adapter uses reflection, so the core Creator has no compile-time package dependency.
            if (DollCreatorEZSoftBoneAdapter.HasEZSoftBone(instance) &&
                instance.GetComponent<DollCreatorEZSoftBoneAdapter>() == null)
                instance.AddComponent<DollCreatorEZSoftBoneAdapter>();

            MonoBehaviour[] behaviours = instance.GetComponentsInChildren<MonoBehaviour>(true);
            List<MonoBehaviour> bound = new List<MonoBehaviour>();
            DollCreatorPhysicsContext context = new DollCreatorPhysicsContext(dollRoot, instance, item, physicsRig, item.physicsProfile);
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour == null || !behaviour.enabled || !behaviour.gameObject.activeInHierarchy) continue;
                IDollCreatorPhysicsAdapter adapter = behaviour as IDollCreatorPhysicsAdapter;
                if (adapter == null) continue;
                bound.Add(behaviour);
                try
                {
                    adapter.BindPhysics(context);
                }
                catch (Exception exception)
                {
                    Debug.LogError("[Doll Creator] L'adaptateur physique de '" + item.displayName + "' a échoué pendant BindPhysics : " + exception.Message, behaviour);
                }
            }

            if (bound.Count > 0) boundPhysicsAdapters[instance] = bound;
            if (bound.Count > 0 && physicsRig == null)
                Debug.LogWarning("[Doll Creator] '" + item.displayName + "' possède un adaptateur physique, mais aucun DollCreatorPhysicsRig n'est assigné. L'asset reste équipé ; ses références de collision Doll seront nulles.", instance);
        }

        private void UnbindPhysicsAdapters(GameObject instance)
        {
            if (instance == null || boundPhysicsAdapters == null) return;
            List<MonoBehaviour> bound;
            if (!boundPhysicsAdapters.TryGetValue(instance, out bound)) return;
            boundPhysicsAdapters.Remove(instance);
            for (int i = 0; i < bound.Count; i++)
            {
                MonoBehaviour behaviour = bound[i];
                if (behaviour == null) continue;
                IDollCreatorPhysicsAdapter adapter = behaviour as IDollCreatorPhysicsAdapter;
                if (adapter == null) continue;
                try { adapter.UnbindPhysics(); }
                catch (Exception exception)
                {
                    Debug.LogError("[Doll Creator] L'adaptateur physique de '" + instance.name + "' a échoué pendant UnbindPhysics : " + exception.Message, behaviour);
                }
            }
        }

        private bool CanRemapToDollRig(GameObject prefab, out string reason)
        {
            reason = string.Empty;
            if (prefab == null)
            {
                reason = "prefab manquant";
                return false;
            }

            SkinnedMeshRenderer[] renderers = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                reason = "aucun SkinnedMeshRenderer";
                return false;
            }

            for (int r = 0; r < renderers.Length; r++)
            {
                SkinnedMeshRenderer renderer = renderers[r];
                if (renderer == null || renderer.sharedMesh == null)
                {
                    reason = "SkinnedMeshRenderer sans mesh";
                    return false;
                }

                Transform[] sourceBones = renderer.bones;
                if (sourceBones == null || sourceBones.Length == 0)
                {
                    reason = "liste de bones vide";
                    return false;
                }

                for (int i = 0; i < sourceBones.Length; i++)
                {
                    Transform sourceBone = sourceBones[i];
                    if (sourceBone == null) continue;
                    if (FindUniqueBone(sourceBone.name) == null)
                    {
                        reason = "bone absent ou ambigu dans Doll : " + sourceBone.name;
                        return false;
                    }
                }

                if (renderer.rootBone != null && FindUniqueBone(renderer.rootBone.name) == null)
                {
                    reason = "rootBone absent ou ambigu dans Doll : " + renderer.rootBone.name;
                    return false;
                }
            }
            return true;
        }

        private bool TryAttachAndRemap(GameObject instance, DollCreatorInventoryItem item, out string error)
        {
            error = string.Empty;
            // Rebuild immediately before binding so equipment always targets the current Doll
            // skeleton, including when a rig prefab was replaced after this manager was created.
            RebuildBoneLookup();
            SkinnedMeshRenderer[] skinned = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            DollCreatorRigBindingMode mode = item.rigBindingMode;
            if (mode == DollCreatorRigBindingMode.Automatic)
            {
                // Rigid meshes attach to one Doll bone. Skinned assets first try the hybrid
                // path: it preserves their own bindposes and extra twist/jiggle bones while
                // synchronizing matching base bones with the Doll. Direct remapping is only a
                // fallback for assets that cannot provide a self-contained rig hierarchy.
                if (skinned.Length == 0)
                {
                    mode = DollCreatorRigBindingMode.AttachToBone;
                }
                else
                {
                    List<KeyValuePair<Transform, Transform>> autoBindings;
                    int autoSecondaryCount;
                    string hybridReason;
                    bool canFollow = TryBuildHybridRigBoneBindings(instance, skinned,
                        out autoBindings, out autoSecondaryCount, out hybridReason);

                    if (canFollow)
                    {
                        mode = DollCreatorRigBindingMode.FollowDollRigWithSecondaryBones;
                    }
                    else
                    {
                        string compatibilityMessage;
                        bool canDirectRemap = CanRemapToDollRig(item.prefab, out compatibilityMessage);
                        mode = canDirectRemap
                            ? DollCreatorRigBindingMode.RemapToDollRig
                            : DollCreatorRigBindingMode.AttachToBone;
                        if (!canDirectRemap)
                            Debug.LogWarning("[Doll Creator] '" + item.displayName +
                                "' ne peut pas suivre automatiquement le rig Doll (" + hybridReason +
                                "). L'asset sera attaché à un seul os ; vérifie son rig/skinning ou utilise Follow Doll + Secondary Bones.", instance);
                    }
                }
            }

            if (mode == DollCreatorRigBindingMode.FollowDollRigWithSecondaryBones)
            {
                List<KeyValuePair<Transform, Transform>> bindings;
                int secondaryBoneCount;
                if (!TryBuildHybridRigBoneBindings(instance, skinned, out bindings, out secondaryBoneCount, out error))
                    return false;

                // Keep the complete imported accessory/garment skeleton under its prefab root.
                // Matching Doll bones are followed at runtime; unmatched branches remain local
                // to the asset and are available to its jiggle/cloth physics components.
                instance.transform.SetParent(dollRoot, false);
                ApplyPrefabRootOffsets(instance.transform, item);
                DollCreatorHybridRigFollower follower = instance.GetComponent<DollCreatorHybridRigFollower>();
                if (follower == null) follower = instance.AddComponent<DollCreatorHybridRigFollower>();
                follower.Initialize(bindings);
                return true;
            }

            if (mode == DollCreatorRigBindingMode.RemapToDollRig)
            {
                if (skinned.Length == 0)
                {
                    error = "le mode Remap To Doll Rig nécessite au moins un SkinnedMeshRenderer. Pour un mesh rigide ou avec son propre rig, choisis Attach To Bone.";
                    return false;
                }

                // Keep the FBX/prefab-authored root transform. The per-item values are offsets,
                // not replacements, so axis conversion and scale stored in the prefab are preserved.
                instance.transform.SetParent(dollRoot, false);
                ApplyPrefabRootOffsets(instance.transform, item);

                for (int r = 0; r < skinned.Length; r++)
                {
                    SkinnedMeshRenderer renderer = skinned[r];
                    Transform[] sourceBones = renderer.bones;
                    Transform[] mappedBones = new Transform[sourceBones.Length];
                    for (int i = 0; i < sourceBones.Length; i++)
                    {
                        if (sourceBones[i] == null) continue;
                        Transform mapped = FindUniqueBone(sourceBones[i].name);
                        if (mapped == null)
                        {
                            error = "bone manquant ou ambigu dans le rig Doll : " + sourceBones[i].name + ". Vérifie les noms ou choisis Attach To Bone pour conserver le rig propre du prefab.";
                            return false;
                        }
                        mappedBones[i] = mapped;
                    }

                    Transform mappedRoot = renderer.rootBone != null ? FindUniqueBone(renderer.rootBone.name) : null;
                    if (renderer.rootBone != null && mappedRoot == null)
                    {
                        error = "rootBone manquant ou ambigu dans le rig Doll : " + renderer.rootBone.name + ". Vérifie les noms ou choisis Attach To Bone pour conserver le rig propre du prefab.";
                        return false;
                    }
                    renderer.bones = mappedBones;
                    if (mappedRoot != null) renderer.rootBone = mappedRoot;
                }
                return true;
            }

            // Rigid assets and assets using their own internal skeleton are parented as a whole
            // beneath a selected Doll bone. Their local bone hierarchy is deliberately preserved.
            Transform parent = dollRoot;
            string targetBoneName = !string.IsNullOrWhiteSpace(item.attachBoneName)
                ? item.attachBoneName.Trim()
                : defaultStaticAttachBoneName;
            if (!string.IsNullOrWhiteSpace(targetBoneName))
            {
                parent = FindUniqueBone(targetBoneName);
                if (parent == null)
                {
                    error = "os d'attache introuvable ou ambigu : " + targetBoneName + ". Vérifie son nom dans le rig Doll ou renseigne un autre Attach Bone Name.";
                    return false;
                }
            }

            // The prefab was first instantiated under DollRoot, so its world pose is already
            // the intended imported/authored pose. Preserve that world pose when parenting it
            // under a non-root bone, then apply user offsets in the new bone-local space.
            instance.transform.SetParent(parent, true);
            ApplyPrefabRootOffsets(instance.transform, item);
            return true;
        }

        private bool TryBuildHybridRigBoneBindings(GameObject sourceRoot, SkinnedMeshRenderer[] renderers,
            out List<KeyValuePair<Transform, Transform>> bindings, out int secondaryBoneCount, out string error)
        {
            bindings = new List<KeyValuePair<Transform, Transform>>();
            secondaryBoneCount = 0;
            error = string.Empty;
            if (sourceRoot == null || renderers == null || renderers.Length == 0)
            {
                error = "Follow Doll + Secondary Bones nécessite un prefab avec au moins un SkinnedMeshRenderer.";
                return false;
            }

            // The manager lookup is captured from the Doll rig before any equipment is
            // instantiated. Do not rebuild it here: hybrid prefabs contain duplicate bone
            // names and must not make the Doll's own lookup ambiguous.
            if (uniqueBones.Count == 0 && ambiguousBones.Count == 0) RebuildBoneLookup();
            HashSet<Transform> sourceBones = new HashSet<Transform>();
            HashSet<Transform> allSourceCandidates = new HashSet<Transform>();
            for (int r = 0; r < renderers.Length; r++)
            {
                SkinnedMeshRenderer renderer = renderers[r];
                if (renderer == null || renderer.sharedMesh == null)
                {
                    error = "Un SkinnedMeshRenderer du prefab n'a pas de mesh.";
                    return false;
                }
                if (renderer.bones == null || renderer.bones.Length == 0)
                {
                    error = "Un SkinnedMeshRenderer du prefab n'a pas de bones.";
                    return false;
                }

                for (int i = 0; i < renderer.bones.Length; i++)
                {
                    Transform sourceBone = renderer.bones[i];
                    if (sourceBone == null)
                    {
                        error = "Un SkinnedMeshRenderer contient une référence de bone nulle.";
                        return false;
                    }
                    sourceBones.Add(sourceBone);
                    AddSourceBoneAndAncestors(sourceBone, sourceRoot.transform, allSourceCandidates);
                }
                if (renderer.rootBone != null)
                {
                    sourceBones.Add(renderer.rootBone);
                    AddSourceBoneAndAncestors(renderer.rootBone, sourceRoot.transform, allSourceCandidates);
                }
            }

            Dictionary<Transform, Transform> map = new Dictionary<Transform, Transform>();
            foreach (Transform source in allSourceCandidates)
            {
                if (source == null) continue;
                if (IsAmbiguousDollBoneName(source.name))
                {
                    if (sourceBones.Contains(source))
                    {
                        error = "Le bone '" + source.name + "' correspond à un nom ambigu dans le rig Doll. Ce bone ne peut pas être lié sans ambiguïté.";
                        return false;
                    }
                    continue;
                }
                Transform target = FindUniqueBone(source.name);
                if (target != null)
                {
                    map[source] = target;
                }
                else if (sourceBones.Contains(source) &&
                         !string.Equals(GetCanonicalBoneName(source.name), source.name, StringComparison.Ordinal))
                {
                    error = "L'ancien bone '" + source.name + "' n'a pas d'équivalent unique dans le rig Doll actuel ('" +
                        GetCanonicalBoneName(source.name) + "').";
                    return false;
                }
            }

            foreach (Transform sourceBone in sourceBones)
            {
                if (map.ContainsKey(sourceBone)) continue;

                // An unmatched bone is considered an asset-specific secondary/jiggle bone
                // only when it remains below a source bone that can be matched to Doll.
                Transform ancestor = sourceBone.parent;
                while (ancestor != null && ancestor != sourceRoot.transform && !map.ContainsKey(ancestor))
                    ancestor = ancestor.parent;
                if (ancestor == null || !map.ContainsKey(ancestor))
                {
                    error = "Le bone secondaire '" + sourceBone.name + "' n'est pas rattaché à un bone Doll reconnu. Garde le rig complet sous Attach To Bone ou rattache ce bone à un parent du rig Doll dans Blender.";
                    return false;
                }
                secondaryBoneCount++;
            }

            if (map.Count == 0)
            {
                error = "Aucun bone du prefab ne correspond au rig Doll. Vérifie les noms Auto-Rig Pro et la pose de repos.";
                return false;
            }

            foreach (KeyValuePair<Transform, Transform> pair in map)
                bindings.Add(pair);

            return true;
        }

        private static void AddSourceBoneAndAncestors(Transform bone, Transform sourceRoot, HashSet<Transform> output)
        {
            if (bone == null || sourceRoot == null || (bone != sourceRoot && !bone.IsChildOf(sourceRoot))) return;
            Transform current = bone;
            while (current != null)
            {
                output.Add(current);
                if (current == sourceRoot) break;
                current = current.parent;
            }
        }

        private static void ApplyPrefabRootOffsets(Transform target, DollCreatorInventoryItem item)
        {
            if (target == null || item == null) return;

            // Zero position/rotation and unit scale mean "no extra offset". The transform authored
            // on the prefab root (e.g. FBX axis correction and import scale) remains untouched.
            target.localPosition += item.localPosition;
            target.localRotation = target.localRotation * Quaternion.Euler(item.localEulerAngles);
            target.localScale = Vector3.Scale(target.localScale, item.localScale);
        }

        private void RebuildInventoryGrid()
        {
            bool hairPage = activeTab == DollCreatorMainTab.Hairstyle;
            bool eyelashesPage = activeTab == DollCreatorMainTab.Eyes && eyelashesSubTabActive;
            if (activeTab == DollCreatorMainTab.Eyes && !eyelashesPage) return;

            RectTransform grid = eyelashesPage ? eyelashesInventoryGrid : (hairPage ? accessoriesInventoryGrid : clothingInventoryGrid);
            Text empty = eyelashesPage ? eyelashesEmptyState : (hairPage ? accessoriesEmptyState : clothingEmptyState);
            if (grid == null) return;
            for (int i = grid.childCount - 1; i >= 0; i--) Destroy(grid.GetChild(i).gameObject);

            int count = 0;
            if (inventoryItems != null)
            {
                for (int i = 0; i < inventoryItems.Count; i++)
                {
                    DollCreatorInventoryItem item = inventoryItems[i];
                    if (item == null || item.category != activeInventoryCategory || item.prefab == null) continue;
                    CreateInventoryCard(grid, item);
                    count++;
                }
            }
            if (empty != null)
            {
                empty.gameObject.SetActive(count == 0);
                empty.text = count == 0
                    ? (eyelashesPage
                        ? "Aucun cil dans la bibliothèque.\nAjoute les prefabs et miniatures dans DollCreatorManager > Bibliothèque d’assets > Cils."
                        : "Aucun élément dans cette catégorie.\nAjoute les prefabs et miniatures dans DollCreatorManager > Bibliothèque d’assets.")
                    : string.Empty;
            }
            if (eyelashesPage)
            {
                GridLayoutGroup layout = grid.GetComponent<GridLayoutGroup>();
                if (layout != null) layout.cellSize = new Vector2(inventoryCardWidth, inventoryCardHeight);
            }
            if (uiTheme != null) uiTheme.ApplyThemeNow();
        }

        private void CreateInventoryCard(RectTransform parent, DollCreatorInventoryItem item)
        {
            GameObject card = new GameObject("Inventory_" + item.id, typeof(RectTransform), typeof(Image), typeof(Button), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            card.transform.SetParent(parent, false);
            Image background = card.GetComponent<Image>();
            background.color = inventoryCardColor;
            Button button = card.GetComponent<Button>();
            button.targetGraphic = background;
            ColorBlock buttonColors = button.colors;
            buttonColors.highlightedColor = inventorySelectedColor;
            buttonColors.pressedColor = Color.Lerp(inventorySelectedColor, Color.black, 0.2f);
            button.colors = buttonColors;
            LayoutElement element = card.GetComponent<LayoutElement>();
            element.preferredWidth = inventoryCardWidth;
            element.preferredHeight = inventoryCardHeight;
            VerticalLayoutGroup layout = card.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(5, 5, 5, 5);
            layout.spacing = 3f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            GameObject previewObject = new GameObject("Preview", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            previewObject.transform.SetParent(card.transform, false);
            Image preview = previewObject.GetComponent<Image>();
            preview.sprite = item.preview;
            preview.color = item.preview != null ? Color.white : new Color(0.28f, 0.29f, 0.32f, 1f);
            preview.preserveAspect = true;
            LayoutElement previewLayout = previewObject.GetComponent<LayoutElement>();
            previewLayout.preferredHeight = inventoryCardHeight - 35f;
            previewLayout.flexibleHeight = 1f;

            GameObject labelObject = new GameObject("Name", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            labelObject.transform.SetParent(card.transform, false);
            Text label = labelObject.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 12;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.text = (string.IsNullOrWhiteSpace(item.displayName) ? item.id : item.displayName) +
                (item.isDefault ? " (Default)" : string.Empty);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            LayoutElement labelLayout = labelObject.GetComponent<LayoutElement>();
            labelLayout.preferredHeight = 28f;
            button.onClick.AddListener(() => EquipItem(item));
        }

        private void ApplyItemAppearance(DollCreatorInventoryItem item)
        {
            if (item == null) return;
            GameObject instance = GetEquippedInstance(item.id);
            if (instance == null) return;

            DollCreatorMaterialProfile profile = item.materialProfile;
            if (profile == null)
            {
                ApplyColorToHierarchy(instance, GetItemColorChannel(item), GetItemFallbackColor(item));
                return;
            }

            bool isHair = item.category == DollCreatorInventoryCategory.Hair;
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;

                // Assign only the slots explicitly configured by the user. Empty slots keep
                // the prefab's authored materials; no Material is cloned or mutated.
                Material[] currentMaterials = renderer.sharedMaterials;
                bool materialsChanged = false;
                for (int m = 0; m < currentMaterials.Length; m++)
                {
                    Material selectedTemplate = null;
                    bool hasExplicitSlotEntry = profile.materialTemplates != null && m < profile.materialTemplates.Count;
                    if (hasExplicitSlotEntry)
                    {
                        // A null entry is intentional: keep that sub-material from the prefab.
                        selectedTemplate = profile.materialTemplates[m];
                    }
                    else
                    {
                        if (isHair && profile.hairMaterialTemplate != null)
                            selectedTemplate = profile.hairMaterialTemplate;
                        if (selectedTemplate == null) selectedTemplate = profile.materialTemplate;
                    }
                    if (selectedTemplate != null && currentMaterials[m] != selectedTemplate)
                    {
                        currentMaterials[m] = selectedTemplate;
                        materialsChanged = true;
                    }
                }
                if (materialsChanged) renderer.sharedMaterials = currentMaterials;
                currentMaterials = renderer.sharedMaterials;
                for (int m = 0; m < currentMaterials.Length; m++)
                {
                    Material material = currentMaterials[m];
                    if (material == null) continue;
                    MaterialPropertyBlock block = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block, m);
                    SetTextureIfAvailable(block, material, BaseMapId, profile.baseColor);
                    SetTextureIfAvailable(block, material, ColorMaskId, profile.colorMaskXYZ);
                    SetTextureIfAvailable(block, material, NormalMapId, profile.normal);
                    SetTextureIfAvailable(block, material, RoughnessMapId, profile.roughness);
                    SetTextureIfAvailable(block, material, MetallicMapId, profile.metallic);
                    SetTextureIfAvailable(block, material, AoMapId, profile.ambientOcclusion);

                    if (isHair)
                    {
                        Color hairColor = GetHairEffectiveColor(item);
                        bool hasHairShader = material.HasProperty("_HairTint");
                        if (hasHairShader)
                        {
                            SetColorIfAvailable(block, material, "_HairTint", hairColor);
                            SetColorIfAvailable(block, material, "_HairRootColor", profile.hairRootColor);
                            SetColorIfAvailable(block, material, "_HairTipColor", profile.hairTipColor);
                            SetFloatIfAvailable(block, material, "_HairGradientStrength", profile.hairGradientStrength);
                            SetFloatIfAvailable(block, material, "_HairGradientPower", profile.hairGradientPower);
                            SetFloatIfAvailable(block, material, "_Cutoff", profile.hairCutoff);
                        }
                        else
                        {
                            // Compatibility fallback for existing manually-assigned materials.
                            SetColorIfAvailable(block, material, "_BaseColor", hairColor);
                            SetColorIfAvailable(block, material, "_Color", hairColor);
                        }
                    }
                    else
                    {
                        bool hasXyzShader = material.HasProperty("_ColorX") && material.HasProperty("_ColorY") && material.HasProperty("_ColorZ");
                        // The shader's default texture can be a built-in black texture even
                        // when the user did not assign a mask. Use the explicit shader toggle
                        // for masks stored directly in a .mat; a profile texture enables it too.
                        bool hasColorMask = profile.colorMaskXYZ != null ||
                            (material.HasProperty("_UseColorMask") && material.GetFloat("_UseColorMask") > 0.5f);
                        if (hasXyzShader)
                        {
                            // Without a mask, the selected wheel zone tints the entire asset.
                            // With a grayscale/RGB mask, each zone is independent.
                            DollCreatorColorZone singleZone = activeColorZone;
                            Color colorX = hasColorMask ? GetEffectiveItemZoneColor(item, DollCreatorColorZone.X) : GetEffectiveItemZoneColor(item, singleZone);
                            Color colorY = GetEffectiveItemZoneColor(item, DollCreatorColorZone.Y);
                            Color colorZ = GetEffectiveItemZoneColor(item, DollCreatorColorZone.Z);
                            bool keepSingleZone = singleZone == DollCreatorColorZone.X ? profile.keepOriginalX :
                                (singleZone == DollCreatorColorZone.Y ? profile.keepOriginalY : profile.keepOriginalZ);
                            bool enableSingleZone = singleZone == DollCreatorColorZone.X ? profile.enableColorX :
                                (singleZone == DollCreatorColorZone.Y ? profile.enableColorY : profile.enableColorZ);
                            SetColorIfAvailable(block, material, "_ColorX", colorX);
                            SetColorIfAvailable(block, material, "_ColorY", colorY);
                            SetColorIfAvailable(block, material, "_ColorZ", colorZ);
                            SetFloatIfAvailable(block, material, "_UseColorMask", hasColorMask ? 1f : 0f);
                            if (profile.colorMaskXYZ != null)
                            {
                                // A mask assigned in the item profile uses the profile's settings.
                                SetFloatIfAvailable(block, material, "_MaskMode", (float)profile.maskMode);
                                SetFloatIfAvailable(block, material, "_MaskTransition", profile.grayscaleTransition);
                                SetFloatIfAvailable(block, material, "_MaskBandWidth", profile.grayscaleBandWidth);
                                SetFloatIfAvailable(block, material, "_EnableX", profile.enableColorX ? 1f : 0f);
                                SetFloatIfAvailable(block, material, "_EnableY", profile.enableColorY ? 1f : 0f);
                                SetFloatIfAvailable(block, material, "_EnableZ", profile.enableColorZ ? 1f : 0f);
                                SetFloatIfAvailable(block, material, "_KeepOriginalX", profile.keepOriginalX ? 1f : 0f);
                                SetFloatIfAvailable(block, material, "_KeepOriginalY", profile.keepOriginalY ? 1f : 0f);
                                SetFloatIfAvailable(block, material, "_KeepOriginalZ", profile.keepOriginalZ ? 1f : 0f);
                            }
                            else if (!hasColorMask)
                            {
                                // Without a mask, only the currently selected zone is routed to X.
                                // Other shader values authored in the .mat remain untouched.
                                SetFloatIfAvailable(block, material, "_EnableX", enableSingleZone ? 1f : 0f);
                                SetFloatIfAvailable(block, material, "_EnableY", 0f);
                                SetFloatIfAvailable(block, material, "_EnableZ", 0f);
                                SetFloatIfAvailable(block, material, "_KeepOriginalX", keepSingleZone ? 1f : 0f);
                                SetFloatIfAvailable(block, material, "_KeepOriginalY", 0f);
                                SetFloatIfAvailable(block, material, "_KeepOriginalZ", 0f);
                            }
                            // If the mask lives directly in the .mat, its mode, transitions,
                            // enabled zones and original-colour flags remain fully material-owned.
                        }
                        else
                        {
                            // Existing URP/Lit materials remain usable as a one-zone tint.
                            Color fallbackTint = GetEffectiveItemZoneColor(item, activeColorZone);
                            SetColorIfAvailable(block, material, "_BaseColor", fallbackTint);
                            SetColorIfAvailable(block, material, "_Color", fallbackTint);
                        }
                    }
                    if (profile.overrideSurfaceSettings)
                    {
                        SetFloatIfAvailable(block, material, "_Roughness", profile.roughnessMultiplier);
                        SetFloatIfAvailable(block, material, "_Metallic", profile.metallicMultiplier);
                        SetFloatIfAvailable(block, material, "_BumpScale", profile.normalStrength);
                        SetFloatIfAvailable(block, material, "_OcclusionStrength", profile.aoStrength);
                    }
                    renderer.SetPropertyBlock(block, m);
                }
            }
        }

        private GameObject GetEquippedInstance(string itemId)
        {
            foreach (KeyValuePair<string, string> pair in equippedItemIds)
            {
                if (!string.Equals(pair.Value, itemId, StringComparison.Ordinal)) continue;
                GameObject instance;
                if (equippedBySlot.TryGetValue(pair.Key, out instance)) return instance;
            }
            return null;
        }

        private Color GetEffectiveItemZoneColor(DollCreatorInventoryItem item, DollCreatorColorZone zone)
        {
            if (item == null) return Color.white;
            DollCreatorRuntimeItemColors state = GetItemColorState(item.id);
            bool hasOverride = zone == DollCreatorColorZone.X ? state.overrideX : (zone == DollCreatorColorZone.Y ? state.overrideY : state.overrideZ);
            if (hasOverride) return zone == DollCreatorColorZone.X ? state.colorX : (zone == DollCreatorColorZone.Y ? state.colorY : state.colorZ);
            DollCreatorMaterialProfile profile = item.materialProfile;
            if (profile != null && !profile.useGlobalPaletteAsDefault) return profile.GetDefaultColor(zone);
            return GetGlobalZoneColor(GetItemColorChannel(item), zone);
        }

        private Color GetHairEffectiveColor(DollCreatorInventoryItem item)
        {
            DollCreatorRuntimeItemColors state = GetItemColorState(item.id);
            if (state.overrideHair) return state.hairColor;
            return GetHairDefault(item);
        }

        private Color GetHairDefault(DollCreatorInventoryItem item)
        {
            DollCreatorMaterialProfile profile = item != null ? item.materialProfile : null;
            if (profile != null && !profile.useGlobalPaletteAsDefault) return profile.defaultHairTint;
            Color global;
            return colors.TryGetValue("hair", out global) ? global : defaultHairColor;
        }

        private Color GetItemFallbackColor(DollCreatorInventoryItem item)
        {
            if (item.category == DollCreatorInventoryCategory.Hair) return GetHairEffectiveColor(item);
            return GetEffectiveItemZoneColor(item, activeColorZone);
        }

        private DollCreatorRuntimeItemColors GetItemColorState(string itemId)
        {
            DollCreatorRuntimeItemColors state;
            if (!itemColorOverrides.TryGetValue(itemId ?? string.Empty, out state))
            {
                state = new DollCreatorRuntimeItemColors();
                itemColorOverrides[itemId ?? string.Empty] = state;
            }
            return state;
        }

        private static void SetItemZoneOverride(DollCreatorRuntimeItemColors state, DollCreatorColorZone zone, Color color)
        {
            if (state == null) return;
            switch (zone)
            {
                case DollCreatorColorZone.X: state.overrideX = true; state.colorX = color; break;
                case DollCreatorColorZone.Y: state.overrideY = true; state.colorY = color; break;
                case DollCreatorColorZone.Z: state.overrideZ = true; state.colorZ = color; break;
            }
        }

        private Color GetGlobalZoneColor(string channel, DollCreatorColorZone zone)
        {
            Color color;
            string key = GetZoneKey(channel, zone);
            if (colors.TryGetValue(key, out color)) return color;
            if (zone == DollCreatorColorZone.X) return defaultColorX;
            if (zone == DollCreatorColorZone.Y) return defaultColorY;
            return defaultColorZ;
        }

        private static string GetZoneKey(string channel, DollCreatorColorZone zone)
        {
            return channel + "." + zone.ToString().ToLowerInvariant();
        }

        private void ReapplyEquippedCategory(string channel)
        {
            foreach (KeyValuePair<string, string> pair in equippedItemIds)
            {
                DollCreatorInventoryItem item = FindInventoryItem(pair.Value);
                if (item != null && string.Equals(GetItemColorChannel(item), channel, StringComparison.OrdinalIgnoreCase)) ApplyItemAppearance(item);
            }
        }

        private void RefreshColorWheels()
        {
            if (eyesColorWheel != null) eyesColorWheel.RefreshFromManager();
            if (skinColorWheel != null) skinColorWheel.RefreshFromManager();
            if (clothingColorWheel != null) clothingColorWheel.RefreshFromManager();
            if (accessoriesColorWheel != null) accessoriesColorWheel.RefreshFromManager();
        }


        /// <summary>
        /// Resolves the two built-in Doll.fbx color targets before InitializeColors reads
        /// their source material colors. The mesh renderers are children of dollRoot, so
        /// runtime lookup avoids fragile prefab-instance child file IDs in scene YAML.
        /// Existing manually assigned targets always take precedence.
        /// </summary>
        private void EnsureDefaultDollColorTargets()
        {
            EnsureDefaultDollColorTarget("skin", DefaultSkinRendererObjectName, DefaultSkinMaterialIndex);
            EnsureDefaultDollColorTarget("eyes", DefaultEyesRendererObjectName, DefaultEyesMaterialIndex);
        }

        private void EnsureDefaultDollColorTarget(string channelId, string rendererObjectName, int materialIndex)
        {
            if (colorTargets == null) colorTargets = new List<DollCreatorColorTarget>();

            DollCreatorColorTarget emptyTarget = null;
            bool hasConfiguredTarget = false;
            for (int i = 0; i < colorTargets.Count; i++)
            {
                DollCreatorColorTarget existing = colorTargets[i];
                if (existing == null || !string.Equals(existing.channelId, channelId, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (existing.renderer != null)
                {
                    hasConfiguredTarget = true;
                    ValidateColorTargetConfiguration(existing);
                }
                else if (emptyTarget == null)
                {
                    emptyTarget = existing;
                }
            }

            // Do not replace explicit Inspector assignments, including intentionally custom targets.
            if (hasConfiguredTarget) return;

            if (dollRoot == null) return;

            SkinnedMeshRenderer[] renderers = dollRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            SkinnedMeshRenderer resolvedRenderer = null;
            int rendererMatches = 0;

            if (string.Equals(channelId, "eyes", StringComparison.OrdinalIgnoreCase))
            {
                // The renderer's GameObject name is not stable across model reimports.
                // Identify the iris target by its material name, which is the stable asset contract.
                for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
                {
                    SkinnedMeshRenderer candidate = renderers[rendererIndex];
                    if (candidate == null) continue;

                    Material[] candidateMaterials = candidate.sharedMaterials;
                    for (int slot = 0; slot < candidateMaterials.Length; slot++)
                    {
                        Material candidateMaterial = candidateMaterials[slot];
                        if (candidateMaterial == null ||
                            !string.Equals(candidateMaterial.name.Replace(" (Instance)", string.Empty),
                                "IrisColor", StringComparison.OrdinalIgnoreCase))
                            continue;

                        resolvedRenderer = candidate;
                        materialIndex = slot;
                        rendererMatches++;
                    }
                }

                if (rendererMatches != 1)
                {
                    Debug.LogWarning("[Doll Creator] Cible couleur 'eyes' non configurée : " +
                        rendererMatches + " slot(s) de matériau 'IrisColor' trouvé(s) sous '" +
                        dollRoot.name + "' ; un seul est attendu.", this);
                    return;
                }
            }
            else
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    SkinnedMeshRenderer candidate = renderers[i];
                    if (candidate == null || !string.Equals(candidate.gameObject.name, rendererObjectName, StringComparison.Ordinal))
                        continue;

                    resolvedRenderer = candidate;
                    rendererMatches++;
                }

                if (rendererMatches != 1)
                {
                    Debug.LogWarning("[Doll Creator] Cible couleur '" + channelId + "' non configurée : " +
                        rendererMatches + " SkinnedMeshRenderer nommé '" + rendererObjectName +
                        "' trouvé(s) sous '" + dollRoot.name + "' ; un seul est attendu.", this);
                    return;
                }
            }

            Material[] materials = resolvedRenderer.sharedMaterials;

            if (materialIndex < 0 || materialIndex >= materials.Length)
            {
                Debug.LogWarning("[Doll Creator] Cible couleur '" + channelId + "' invalide sur '" +
                    rendererObjectName + "' : material index " + materialIndex +
                    " hors limites (matériaux disponibles : " + materials.Length + ").", resolvedRenderer);
                return;
            }

            Material material = materials[materialIndex];
            if (material == null)
            {
                Debug.LogWarning("[Doll Creator] Cible couleur '" + channelId + "' invalide : le matériau " +
                    materialIndex + " de '" + rendererObjectName + "' est absent.", resolvedRenderer);
                return;
            }

            string resolvedColorProperty = material.HasProperty("_BaseColor") ? "_BaseColor" :
                (material.HasProperty("_Color") ? "_Color" : string.Empty);
            if (string.IsNullOrEmpty(resolvedColorProperty))
            {
                Debug.LogWarning("[Doll Creator] Cible couleur '" + channelId + "' invalide : le matériau '" +
                    material.name + "' ne possède ni _BaseColor ni _Color.", material);
                return;
            }

            DollCreatorColorTarget target = emptyTarget;
            if (target == null)
            {
                target = new DollCreatorColorTarget();
                colorTargets.Add(target);
            }

            target.channelId = channelId;
            target.renderer = resolvedRenderer;
            target.materialIndex = materialIndex;
            target.colorProperty = resolvedColorProperty;

            Debug.Log("[Doll Creator] Cible couleur '" + channelId + "' reliée à '" +
                rendererObjectName + "', matériau " + materialIndex + " (" + material.name +
                "), propriété " + resolvedColorProperty + ".", this);
        }

        private bool ValidateColorTargetConfiguration(DollCreatorColorTarget target)
        {
            if (target == null) return false;
            if (target.renderer == null)
            {
                Debug.LogWarning("[Doll Creator] Color Target '" + target.channelId + "' sans Renderer.", this);
                return false;
            }

            Material[] materials = target.renderer.sharedMaterials;
            if (target.materialIndex < 0 || target.materialIndex >= materials.Length)
            {
                Debug.LogWarning("[Doll Creator] Color Target '" + target.channelId + "' : material index " +
                    target.materialIndex + " hors limites sur '" + target.renderer.name +
                    "' (matériaux disponibles : " + materials.Length + ").", target.renderer);
                return false;
            }

            Material material = materials[target.materialIndex];
            if (material == null)
            {
                Debug.LogWarning("[Doll Creator] Color Target '" + target.channelId + "' : matériau " +
                    target.materialIndex + " absent sur '" + target.renderer.name + "'.", target.renderer);
                return false;
            }

            if (string.IsNullOrWhiteSpace(target.colorProperty) || !material.HasProperty(target.colorProperty))
            {
                Debug.LogWarning("[Doll Creator] Color Target '" + target.channelId + "' : le matériau '" +
                    material.name + "' ne possède pas la propriété shader '" + target.colorProperty + "'.", material);
                return false;
            }

            return true;
        }

        private void InitializeColors()
        {
            colors["skin"] = ReadInitialMaterialColor("skin", defaultSkinColor);
            colors["eyes"] = ReadInitialMaterialColor("eyes", defaultEyeColor);
            colors["hair"] = defaultHairColor;
            colors["clothing.x"] = defaultColorX;
            colors["clothing.y"] = defaultColorY;
            colors["clothing.z"] = defaultColorZ;
            colors["accessories.x"] = defaultColorX;
            colors["accessories.y"] = defaultColorY;
            colors["accessories.z"] = defaultColorZ;
        }

        private void EnsureDefaultColorEntries()
        {
            if (!colors.ContainsKey("skin")) colors["skin"] = ReadInitialMaterialColor("skin", defaultSkinColor);
            if (!colors.ContainsKey("eyes")) colors["eyes"] = ReadInitialMaterialColor("eyes", defaultEyeColor);
            if (!colors.ContainsKey("hair")) colors["hair"] = defaultHairColor;
            for (int i = 0; i < 3; i++)
            {
                DollCreatorColorZone zone = (DollCreatorColorZone)i;
                string clothingKey = GetZoneKey("clothing", zone);
                string accessoriesKey = GetZoneKey("accessories", zone);
                if (!colors.ContainsKey(clothingKey)) colors[clothingKey] = zone == DollCreatorColorZone.X ? defaultColorX : (zone == DollCreatorColorZone.Y ? defaultColorY : defaultColorZ);
                if (!colors.ContainsKey(accessoriesKey)) colors[accessoriesKey] = zone == DollCreatorColorZone.X ? defaultColorX : (zone == DollCreatorColorZone.Y ? defaultColorY : defaultColorZ);
            }
        }

        private Color ReadInitialMaterialColor(string channelId, Color fallback)
        {
            if (colorTargets == null) return fallback;
            for (int i = 0; i < colorTargets.Count; i++)
            {
                DollCreatorColorTarget target = colorTargets[i];
                if (target == null || target.renderer == null || !string.Equals(target.channelId, channelId, StringComparison.OrdinalIgnoreCase)) continue;
                Material[] materials = target.renderer.sharedMaterials;
                if (target.materialIndex < 0 || target.materialIndex >= materials.Length) continue;
                Material material = materials[target.materialIndex];
                if (material != null && material.HasProperty(target.colorProperty)) return material.GetColor(target.colorProperty);
            }
            return fallback;
        }

        private void ApplyColorChannel(string channelId, Color color)
        {
            if (colorTargets != null)
            {
                for (int i = 0; i < colorTargets.Count; i++)
                {
                    DollCreatorColorTarget target = colorTargets[i];
                    if (target == null || target.renderer == null || !string.Equals(target.channelId, channelId, StringComparison.OrdinalIgnoreCase)) continue;
                    ApplyColorToRenderer(target.renderer, target.materialIndex, target.colorProperty, color);
                }
            }

            string normalized = channelId != null ? channelId.Trim().ToLowerInvariant() : string.Empty;
            if (normalized == "hair" || normalized == "clothing" || normalized == "accessories") ReapplyEquippedCategory(normalized);
        }

        private static void ApplyColorToHierarchy(GameObject root, string channelId, Color color)
        {
            if (root == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                Material[] materials = renderer.sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    Material material = materials[m];
                    if (material == null) continue;
                    string property = material.HasProperty("_BaseColor") ? "_BaseColor" : (material.HasProperty("_Color") ? "_Color" : string.Empty);
                    if (!string.IsNullOrEmpty(property)) ApplyColorToRenderer(renderer, m, property, color);
                }
            }
        }

        private static void ApplyColorToRenderer(Renderer renderer, int materialIndex, string propertyName, Color color)
        {
            if (renderer == null || string.IsNullOrWhiteSpace(propertyName)) return;
            Material[] materials = renderer.sharedMaterials;
            if (materialIndex < 0 || materialIndex >= materials.Length || materials[materialIndex] == null) return;
            Material material = materials[materialIndex];
            if (!material.HasProperty(propertyName)) return;
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block, materialIndex);
            block.SetColor(propertyName, color);
            renderer.SetPropertyBlock(block, materialIndex);
        }

        private static void SetTextureIfAvailable(MaterialPropertyBlock block, Material material, int propertyId, Texture texture)
        {
            if (block != null && material != null && texture != null && material.HasProperty(propertyId)) block.SetTexture(propertyId, texture);
        }
        private static void SetColorIfAvailable(MaterialPropertyBlock block, Material material, string property, Color value)
        {
            if (block != null && material != null && material.HasProperty(property)) block.SetColor(property, value);
        }
        private static void SetFloatIfAvailable(MaterialPropertyBlock block, Material material, string property, float value)
        {
            if (block != null && material != null && material.HasProperty(property)) block.SetFloat(property, value);
        }

        private string GetItemColorChannel(DollCreatorInventoryItem item)
        {
            if (item == null) return "clothing";
            if (!string.IsNullOrWhiteSpace(item.colorChannelId)) return item.colorChannelId.Trim().ToLowerInvariant();
            switch (item.category)
            {
                case DollCreatorInventoryCategory.Hair: return "hair";
                case DollCreatorInventoryCategory.Accessory:
                case DollCreatorInventoryCategory.Eyelashes: return "accessories";
                default: return "clothing";
            }
        }

        private static string GetSlotId(DollCreatorInventoryItem item)
        {
            if (!string.IsNullOrWhiteSpace(item.equipSlotId)) return item.equipSlotId.Trim();
            switch (item.category)
            {
                case DollCreatorInventoryCategory.Outfit: return "Outfit";
                case DollCreatorInventoryCategory.Bottom: return "Bottom";
                case DollCreatorInventoryCategory.Top: return "Top";
                case DollCreatorInventoryCategory.Shoes: return "Shoes";
                case DollCreatorInventoryCategory.Hair: return "Hair";
                case DollCreatorInventoryCategory.Eyelashes: return "Eyelashes";
                default: return "Accessory_" + item.id;
            }
        }

        private DollCreatorInventoryItem FindInventoryItem(string id)
        {
            if (string.IsNullOrEmpty(id) || inventoryItems == null) return null;
            for (int i = 0; i < inventoryItems.Count; i++)
                if (inventoryItems[i] != null && string.Equals(inventoryItems[i].id, id, StringComparison.Ordinal)) return inventoryItems[i];
            return null;
        }

        private Transform FindUniqueBone(string boneName)
        {
            if (string.IsNullOrWhiteSpace(boneName) || dollRoot == null) return null;
            if (uniqueBones.Count == 0 && ambiguousBones.Count == 0) RebuildBoneLookup();

            string requestedName = boneName.Trim();
            if (ambiguousBones.Contains(requestedName)) return null;
            Transform result;
            if (uniqueBones.TryGetValue(requestedName, out result)) return result;

            string canonicalName = GetCanonicalBoneName(requestedName);
            if (string.Equals(canonicalName, requestedName, StringComparison.Ordinal) ||
                ambiguousBones.Contains(canonicalName))
                return null;

            return uniqueBones.TryGetValue(canonicalName, out result) ? result : null;
        }

        private static string GetCanonicalBoneName(string boneName)
        {
            if (string.IsNullOrWhiteSpace(boneName)) return boneName;

            switch (boneName.Trim())
            {
                case "root.x": return "root";
                case "pelvis.x": return "pelvis";
                case "spine_01.x": return "spine_01";
                case "spine_02.x": return "spine_02";
                case "neck.x": return "neck";
                case "head.x": return "head";

                case "thigh_stretch.l": return "thigh_l";
                case "thigh_stretch.r": return "thigh_r";
                case "leg_stretch.l": return "calf_l";
                case "leg_stretch.r": return "calf_r";
                case "foot.l":
                case "foot_l": return "feet_l";
                case "foot.r":
                case "foot_r": return "feet_r";
                case "toes_01.l":
                case "toe_l": return "feet_l_end";
                case "toes_01.r":
                case "toe_r": return "feet_r_end";

                case "shoulder.l":
                case "shoulder_l": return "clavicle_l";
                case "shoulder.r":
                case "shoulder_r": return "clavicle_r";
                case "arm_stretch.l": return "upperarm_l";
                case "arm_stretch.r": return "upperarm_r";
                case "forearm_stretch.l":
                case "forearm_l": return "lowerarm_l";
                case "forearm_stretch.r":
                case "forearm_r": return "lowerarm_r";
                case "hand.l": return "hand_l";
                case "hand.r": return "hand_r";

                // Facial names retained by older Auto-Rig Pro clothing/eyelash assets.
                case "c_eye.l":
                case "c_eye_offset.l": return "eye_l";
                case "c_eye.r":
                case "c_eye_offset.r": return "eye_r";
                case "eyelid_top.l": return "eyelid_upper_l";
                case "eyelid_top.r": return "eyelid_upper_r";
                case "eyelid_bot.l": return "eyelid_lower_l";
                case "eyelid_bot.r": return "eyelid_lower_r";
                case "c_eyebrow_01.l":
                case "c_eyebrow_full.l": return "eyebrow_l";
                case "c_eyebrow_01.r":
                case "c_eyebrow_full.r": return "eyebrow_r";
                case "c_ear_01.l": return "ear_l";
                case "c_ear_01.r": return "ear_r";
                case "c_cheek.l": return "cheek_l";
                case "c_cheek.r": return "cheek_r";
                case "c_jawbone.x": return "chin";
                case "c_nose.x": return "nose";
                case "c_nose_tip.x": return "nose_tip";

                case "c_thumb1.l": return "thumb1_l";
                case "c_thumb1.r": return "thumb1_r";
                case "c_thumb2.l": return "thumb2_l";
                case "c_thumb2.r": return "thumb2_r";
                case "c_index1.l": return "index1_l";
                case "c_index1.r": return "index1_r";
                case "c_index2.l": return "index2_l";
                case "c_index2.r": return "index2_r";
                case "c_index3.l": return "index3_l";
                case "c_index3.r": return "index3_r";
                case "c_middle1.l": return "middle1_l";
                case "c_middle1.r": return "middle1_r";
                case "c_middle2.l": return "middle2_l";
                case "c_middle2.r": return "middle2_r";
                case "c_middle3.l": return "middle3_l";
                case "c_middle3.r": return "middle3_r";
                case "c_ring1.l": return "ring1_l";
                case "c_ring1.r": return "ring1_r";
                case "c_ring2.l": return "ring2_l";
                case "c_ring2.r": return "ring2_r";
                case "c_ring3.l": return "ring3_l";
                case "c_ring3.r": return "ring3_r";
                case "c_pinky1.l": return "pinky1_l";
                case "c_pinky1.r": return "pinky1_r";
                case "c_pinky2.l": return "pinky2_l";
                case "c_pinky2.r": return "pinky2_r";
                case "c_pinky3.l": return "pinky3_l";
                case "c_pinky3.r": return "pinky3_r";

                default: return boneName.Trim();
            }
        }

        private bool IsAmbiguousDollBoneName(string boneName)
        {
            if (string.IsNullOrWhiteSpace(boneName)) return false;
            return ambiguousBones.Contains(boneName.Trim()) ||
                   ambiguousBones.Contains(GetCanonicalBoneName(boneName));
        }

        private void RebuildBoneLookup()
        {
            uniqueBones.Clear();
            ambiguousBones.Clear();
            if (dollRoot == null) return;
            Transform[] all = dollRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform candidate = all[i];
                if (candidate == null || IsInsideEquippedAsset(candidate)) continue;
                if (uniqueBones.ContainsKey(candidate.name))
                {
                    uniqueBones.Remove(candidate.name);
                    ambiguousBones.Add(candidate.name);
                }
                else if (!ambiguousBones.Contains(candidate.name)) uniqueBones.Add(candidate.name, candidate);
            }
        }

        private bool IsInsideEquippedAsset(Transform candidate)
        {
            Transform current = candidate;
            while (current != null && current != dollRoot)
            {
                if (current.name.StartsWith("Equipped_", StringComparison.Ordinal)) return true;
                current = current.parent;
            }
            return false;
        }

        private void RefreshAllSliderWidgets()
        {
            DollCreatorSliderBinding[] bindings = GetComponentsInChildren<DollCreatorSliderBinding>(true);
            for (int i = 0; i < bindings.Length; i++) if (bindings[i] != null) bindings[i].RefreshFromController();
        }

        private string GetTabStatus(DollCreatorMainTab tab)
        {
            switch (tab)
            {
                case DollCreatorMainTab.Face: return "Visage — personnalisation par bones Auto-Rig Pro du rig Doll.";
                case DollCreatorMainTab.Eyes: return "Yeux — réglages des paupières, couleur des iris et bibliothèque de cils.";
                case DollCreatorMainTab.Body: return "Corps — proportions du rig et couleur de peau.";
                case DollCreatorMainTab.Hairstyle: return "Coiffure — inventaire et couleur dédiée des cheveux.";
                case DollCreatorMainTab.ClothingAccessories: return "Vêtements & accessoires — ensembles, bas, hauts, chaussures et accessoires.";
                case DollCreatorMainTab.Presets: return "Presets — apparences terminées et sauvegardées dans le pool de Dolls.";
                default: return "Doll Creator autonome.";
            }
        }

        /// <summary>Reports missing manual references and asset authoring issues without modifying the library.</summary>
        public string GetSetupReport()
        {
            System.Text.StringBuilder report = new System.Text.StringBuilder();
            report.AppendLine("DOLL CREATOR — CONFIGURATION REPORT");
            report.AppendLine("Doll Root: " + (dollRoot != null ? dollRoot.name : "MISSING"));
            report.AppendLine("Rig Controller: " + (rigController != null ? "assigned" : "MISSING"));
            report.AppendLine("Preview Camera: " + (previewCamera != null ? "assigned" : "MISSING"));
            report.AppendLine("UI Theme Settings: " + (uiTheme != null ? "assigned" : "MISSING — add DollCreatorUITheme to DollCreator_UI_Settings"));
            report.AppendLine("Physics collider registry: " + (physicsRig != null ? (physicsRig.ColliderCount + " exposed collider(s)") : "not assigned (optional)"));
            report.AppendLine("Asset catalog: " + (assetCatalog != null
                ? "assigned (" + (assetCatalog.itemPrefabs != null ? assetCatalog.itemPrefabs.Count : 0) + " prefab(s))"
                : "MISSING"));
            report.AppendLine("Inventory entries: " + (inventoryItems != null ? inventoryItems.Count : 0));
            if (physicsRig != null)
            {
                report.AppendLine();
                report.AppendLine(physicsRig.GetValidationReport());
            }
            report.AppendLine();

            if (inventoryItems == null || inventoryItems.Count == 0)
                report.AppendLine("[INFO] La bibliothèque est vide. Les assets sont à ajouter manuellement dans l'Inspector.");

            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            if (inventoryItems != null)
            {
                for (int i = 0; i < inventoryItems.Count; i++)
                {
                    DollCreatorInventoryItem item = inventoryItems[i];
                    if (item == null) { report.AppendLine("[ERROR] Entrée " + i + " nulle."); continue; }
                    string itemName = string.IsNullOrWhiteSpace(item.displayName) ? "Entrée " + i : item.displayName;
                    if (string.IsNullOrWhiteSpace(item.id)) report.AppendLine("[ERROR] " + itemName + " : ID stable manquant.");
                    else if (!ids.Add(item.id)) report.AppendLine("[ERROR] ID dupliqué : " + item.id);
                    if (item.prefab == null) report.AppendLine("[ERROR] " + itemName + " : prefab non assigné.");
                    if (item.preview == null) report.AppendLine("[WARN] " + itemName + " : miniature non assignée.");

                    if (item.prefab != null)
                    {
                        MonoBehaviour[] assetBehaviours = item.prefab.GetComponentsInChildren<MonoBehaviour>(true);
                        int physicsAdapterCount = 0;
                        for (int componentIndex = 0; componentIndex < assetBehaviours.Length; componentIndex++)
                            if (assetBehaviours[componentIndex] is IDollCreatorPhysicsAdapter) physicsAdapterCount++;
                        bool hasEZSoftBone = DollCreatorEZSoftBoneAdapter.HasEZSoftBone(item.prefab);
                        if (physicsAdapterCount > 0 || hasEZSoftBone)
                        {
                            string detectedPhysics = physicsAdapterCount + (hasEZSoftBone ? 1 : 0) + " adaptateur(s)/système(s) physique(s) détecté(s)";
                            if (item.physicsProfile == null || !item.physicsProfile.bindAdaptersOnEquip)
                                report.AppendLine("[WARN] " + itemName + " : " + detectedPhysics + ", mais le binding est désactivé pour cet asset.");
                            else if (physicsRig == null)
                                report.AppendLine("[WARN] " + itemName + " : " + detectedPhysics + ", mais DollCreatorPhysicsRig n'est pas assigné.");
                            else if (item.physicsProfile != null && !item.physicsProfile.exposeAllDollColliders && item.physicsProfile.exposedColliderIds != null)
                            {
                                for (int colliderIndex = 0; colliderIndex < item.physicsProfile.exposedColliderIds.Count; colliderIndex++)
                                {
                                    string colliderId = item.physicsProfile.exposedColliderIds[colliderIndex];
                                    if (!physicsRig.HasColliderId(colliderId))
                                        report.AppendLine("[WARN] " + itemName + " : collider ID non résolu dans le profil physique : " + colliderId);
                                }
                            }
                            if (hasEZSoftBone)
                                report.AppendLine("[OK] " + itemName + " : EZSoftBone détecté automatiquement ; les CapsuleColliders Doll autorisés seront ajoutés à Extra Colliders au runtime.");
                            if (physicsAdapterCount > 0)
                                report.AppendLine("[INFO] " + itemName + " : " + physicsAdapterCount + " adaptateur(s) provider-agnostic détecté(s).");
                        }
                        bool hasSkinned = item.prefab.GetComponentInChildren<SkinnedMeshRenderer>(true) != null;
                        bool garment = item.category == DollCreatorInventoryCategory.Outfit || item.category == DollCreatorInventoryCategory.Top ||
                                       item.category == DollCreatorInventoryCategory.Bottom || item.category == DollCreatorInventoryCategory.Shoes;
                        if (garment && !hasSkinned)
                            report.AppendLine("[WARN] " + itemName + " : aucun SkinnedMeshRenderer. Un vêtement statique ne suivra pas la morphologie Doll.");

                        if (!hasSkinned)
                        {
                            string attachName = !string.IsNullOrWhiteSpace(item.attachBoneName)
                                ? item.attachBoneName.Trim()
                                : defaultStaticAttachBoneName;
                            Transform attachBone = FindUniqueBone(attachName);
                            report.AppendLine((attachBone != null ? "[OK] " : "[ERROR] ") + itemName +
                                " : mesh statique, attache sur '" + attachName + "'" +
                                (attachBone != null ? "." : " introuvable ou ambigu."));
                        }
                        // Automatic mode prefers the hybrid copy when EZSoftBone is present,
                        // preserving the exact transforms serialized in its Root Bones list.
                        string autoRemapReason = "remappage automatique non évalué";
                        bool isAutomatic = item.rigBindingMode == DollCreatorRigBindingMode.Automatic && hasSkinned;
                        bool automaticCanRemap = isAutomatic && CanRemapToDollRig(item.prefab, out autoRemapReason);
                        bool automaticHybrid = false;
                        string autoHybridReason = "liaison hybride non évaluée";
                        bool preferHybrid = isAutomatic && (hasEZSoftBone || !automaticCanRemap);
                        if (preferHybrid)
                        {
                            List<KeyValuePair<Transform, Transform>> autoHybridBindings;
                            int autoSecondaryCount;
                            automaticHybrid = TryBuildHybridRigBoneBindings(item.prefab,
                                item.prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                                out autoHybridBindings, out autoSecondaryCount, out autoHybridReason);
                        }
                        bool remapToDollRig = item.rigBindingMode == DollCreatorRigBindingMode.RemapToDollRig || (automaticCanRemap && !automaticHybrid);
                        bool hybridRig = item.rigBindingMode == DollCreatorRigBindingMode.FollowDollRigWithSecondaryBones || automaticHybrid;
                        bool attachToBone = item.rigBindingMode == DollCreatorRigBindingMode.AttachToBone ||
                                            (item.rigBindingMode == DollCreatorRigBindingMode.Automatic && !automaticCanRemap && !automaticHybrid);
                        if (item.rigBindingMode == DollCreatorRigBindingMode.Automatic && automaticHybrid)
                            report.AppendLine("[OK] " + itemName + " : le mode Automatic choisira Follow Doll + Secondary Bones pour conserver les bones spécifiques de l'asset.");
                        else if (item.rigBindingMode == DollCreatorRigBindingMode.Automatic && hasSkinned && !automaticCanRemap)
                            report.AppendLine("[INFO] " + itemName + " : aucun remappage direct ou hybride possible (" + autoRemapReason + " / " + autoHybridReason + "). Le prefab sera attaché au bone Doll indiqué et conservera son rig propre.");
                        if (remapToDollRig)
                        {
                            if (!hasSkinned)
                                report.AppendLine("[ERROR] " + itemName + " : mode Remap To Doll Rig sans SkinnedMeshRenderer.");
                            SkinnedMeshRenderer[] skinnedRenderers = item.prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                            HashSet<string> missingBones = new HashSet<string>(StringComparer.Ordinal);
                            HashSet<string> ambiguousNames = new HashSet<string>(StringComparer.Ordinal);
                            for (int r = 0; r < skinnedRenderers.Length; r++)
                            {
                                SkinnedMeshRenderer skinnedRenderer = skinnedRenderers[r];
                                if (skinnedRenderer == null || skinnedRenderer.sharedMesh == null)
                                {
                                    report.AppendLine("[ERROR] " + itemName + " : SkinnedMeshRenderer sans mesh.");
                                    continue;
                                }
                                Transform[] sourceBones = skinnedRenderer.bones;
                                for (int b = 0; b < sourceBones.Length; b++)
                                {
                                    if (sourceBones[b] == null) continue;
                                    if (FindUniqueBone(sourceBones[b].name) == null)
                                    {
                                        if (IsAmbiguousDollBoneName(sourceBones[b].name)) ambiguousNames.Add(sourceBones[b].name);
                                        else missingBones.Add(sourceBones[b].name);
                                    }
                                }
                                if (skinnedRenderer.rootBone != null)
                                {
                                    if (FindUniqueBone(skinnedRenderer.rootBone.name) == null)
                                    {
                                        if (IsAmbiguousDollBoneName(skinnedRenderer.rootBone.name)) ambiguousNames.Add(skinnedRenderer.rootBone.name);
                                        else missingBones.Add(skinnedRenderer.rootBone.name);
                                    }
                                }
                            }
                            if (missingBones.Count > 0) report.AppendLine("[ERROR] " + itemName + " : bones absents du rig Doll : " + string.Join(", ", new List<string>(missingBones).ToArray()));
                            if (ambiguousNames.Count > 0) report.AppendLine("[WARN] " + itemName + " : noms de bones ambigus dans Doll : " + string.Join(", ", new List<string>(ambiguousNames).ToArray()));
                        }
                        if (hybridRig)
                        {
                            List<KeyValuePair<Transform, Transform>> hybridBindings;
                            int secondaryCount;
                            string hybridError;
                            if (!TryBuildHybridRigBoneBindings(item.prefab, item.prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                                out hybridBindings, out secondaryCount, out hybridError))
                                report.AppendLine("[ERROR] " + itemName + " : liaison hybride impossible — " + hybridError);
                            else
                                report.AppendLine("[OK] " + itemName + " : " + hybridBindings.Count + " bones Doll suivis + " + secondaryCount + " bones secondaires conservés pour la physique.");
                        }
                        if (attachToBone)
                        {
                            string targetBone = !string.IsNullOrWhiteSpace(item.attachBoneName) ? item.attachBoneName.Trim() : defaultStaticAttachBoneName;
                            if (!string.IsNullOrWhiteSpace(targetBone))
                            {
                                Transform resolvedAttachBone = FindUniqueBone(targetBone);
                                if (resolvedAttachBone == null && IsAmbiguousDollBoneName(targetBone))
                                    report.AppendLine("[WARN] " + itemName + " : nom d'os d'attache ambigu : " + targetBone);
                                else if (resolvedAttachBone == null)
                                    report.AppendLine("[ERROR] " + itemName + " : os d'attache absent du rig Doll : " + targetBone);
                                else
                                    report.AppendLine("[OK] " + itemName + " : attaché au bone Doll '" + resolvedAttachBone.name + "'.");
                            }
                            else report.AppendLine("[WARN] " + itemName + " : aucun bone d'attache configuré ; l'asset restera sous Doll Root.");
                        }
                    }

                    DollCreatorMaterialProfile profile = item.materialProfile;
                    if (profile == null)
                        report.AppendLine("[WARN] " + itemName + " : profil matériau absent.");
                    else
                    {
                        bool isHair = item.category == DollCreatorInventoryCategory.Hair;
                        List<Material> templatesToCheck = new List<Material>();
                        Material defaultTemplate = isHair && profile.hairMaterialTemplate != null ? profile.hairMaterialTemplate : profile.materialTemplate;
                        if (defaultTemplate != null) templatesToCheck.Add(defaultTemplate);
                        if (profile.materialTemplates != null)
                        {
                            for (int materialIndex = 0; materialIndex < profile.materialTemplates.Count; materialIndex++)
                            {
                                Material slotMaterial = profile.materialTemplates[materialIndex];
                                if (slotMaterial != null && !templatesToCheck.Contains(slotMaterial)) templatesToCheck.Add(slotMaterial);
                            }
                        }
                        if (templatesToCheck.Count == 0)
                            report.AppendLine("[WARN] " + itemName + " : aucun matériau-template assigné ; les matériaux du prefab seront conservés.");
                        else
                        {
                            string expectedShader = isHair ? "Doll/Hair Lit" : "Doll/MultiColor Lit";
                            for (int materialIndex = 0; materialIndex < templatesToCheck.Count; materialIndex++)
                            {
                                Material materialToCheck = templatesToCheck[materialIndex];
                                if (materialToCheck.shader == null || materialToCheck.shader.name != expectedShader)
                                    report.AppendLine("[WARN] " + itemName + " : matériau '" + materialToCheck.name + "' — shader attendu '" + expectedShader + "'.");
                            }
                        }
                        if (!isHair)
                        {
                            bool hasMaskInMaterial = false;
                            for (int materialIndex = 0; materialIndex < templatesToCheck.Count; materialIndex++)
                            {
                                Material slotMaterial = templatesToCheck[materialIndex];
                                if (slotMaterial.HasProperty("_UseColorMask") && slotMaterial.GetFloat("_UseColorMask") > 0.5f)
                                {
                                    hasMaskInMaterial = true;
                                    break;
                                }
                            }
                            if (profile.colorMaskXYZ == null && !hasMaskInMaterial)
                                report.AppendLine("[INFO] " + itemName + " : aucun masque XYZ ; la roue applique alors une teinte uniforme à tout l'asset via la zone sélectionnée.");
                        }
                        if (profile.baseColor == null)
                            report.AppendLine("[INFO] " + itemName + " : BaseColor non assignée ; le shader utilisera sa texture par défaut.");
                    }
                }
            }

            report.AppendLine();
            report.AppendLine("Color targets: " + (colorTargets != null ? colorTargets.Count : 0));
            if (colorTargets == null || colorTargets.Count == 0)
                report.AppendLine("[INFO] Les cibles intégrées peau/iris sont résolues au démarrage Play Mode sur les SkinnedMeshRenderer Doll (matériau 0) et Doll.001 (matériau 2). Voir la Console pour les avertissements de validation.");
            if (rigController != null)
            {
                report.AppendLine();
                report.AppendLine(rigController.GetRigReport());
            }
            return report.ToString();
        }

        private void SetStatus(string message) { if (statusText != null) statusText.text = message; }
        private static void SetActive(GameObject target, bool active) { if (target != null && target.activeSelf != active) target.SetActive(active); }
        private static string SafeFilePart(string value)
        {
            string safe = string.IsNullOrWhiteSpace(value) ? "Doll" : value.Trim();
            foreach (char invalid in Path.GetInvalidFileNameChars()) safe = safe.Replace(invalid, '_');
            safe = safe.Replace(' ', '_').Replace('/', '_').Replace('\\', '_');
            if (safe == "." || safe == "..") safe = "Doll";
            return safe;
        }
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool IsFinite(Color value) => IsFinite(value.r) && IsFinite(value.g) && IsFinite(value.b) && IsFinite(value.a);
    }
}
