
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using TMPro;
using UnityEngine.Events;
using UnityEngine.EventSystems;

[DisallowMultipleComponent]
public class CathedralMenuUI : MonoBehaviour
{
    private static CathedralMenuUI activeInstance;
    public static bool IsOpen { get; private set; }
    public Transform InteractionTarget => interactionPoint != null ? interactionPoint : transform;
    public float InteractionRange => interactionRange;
    public float VerticalInteractionRange => verticalInteractionRange;

    [Header("Interaction")]
    [SerializeField] private Transform player;
    [Tooltip("Centre unique de la portée. Le joueur est à portée si le centre de son CharacterController (ou son Transform si aucun CharacterController n'existe) se trouve dans le cylindre dessiné. Vide = position du GameObject du Core. Aucun calcul de collider ou point automatique n'est appliqué.")]
    [SerializeField] private Transform interactionPoint;
    [Tooltip("Utilise le CapsuleCollider du mesh Core comme volume de référence.")]
    [SerializeField] private bool useColliderAsInteractionVolume = true;
    [SerializeField, Min(0f)] private float colliderHorizontalPadding = 2f;
    [SerializeField, Min(0f)] private float colliderVerticalPadding = 1.5f;
    [SerializeField, Min(0f)] private float interactionRange = 3f;
    [SerializeField, Min(0f)] private float verticalInteractionRange = 1.25f;
    [SerializeField] private Collider interactionReferenceCollider;

    [Header("CUSTOM UI — NO RUNTIME-GENERATED CONTROLS")]
    [Tooltip("Racine de ton menu Core déjà construit dans le prefab. Doit être sous un Canvas actif. Le script la masque via CanvasGroup, sans désactiver ses boutons.")]
    [SerializeField] private GameObject customMenuPanel;
    [Tooltip("Texte TMP commun facultatif. Utilisé seulement si aucun panel séparé n'est assigné ; sinon, assigne le TMP propre à chaque page.")]
    [SerializeField] private TMP_Text customContentText;
    [Tooltip("Bouton de fermeture déjà dessiné dans ton prefab.")]
    [SerializeField] private Button customCloseButton;

    private class TabPanelBinding
    {
        public string tabId;
        public GameObject panel;
        public TMP_Text infoText;
        public CanvasGroup runtimeCanvasGroup;
    }

    [Header("BOUTONS DE NAVIGATION — ASSIGNER TES BOUTONS EXISTANTS")]
    [SerializeField] private Button coreTabButton;
    [SerializeField] private Button craftTabButton;
    [SerializeField] private Button mansionTabButton;
    [FormerlySerializedAs("princessTabButton")]
    [SerializeField] private Button dollTabButton;
    [SerializeField] private Button productionTabButton;
    [Tooltip("Optionnel : conserve l'onglet du corbeau/serviteurs historique.")]
    [SerializeField] private Button servantsTabButton;

    [Header("PANELS SÉPARÉS — ASSIGNER LES ENFANTS DE CUSTOM MENU PANEL")]
    [SerializeField] private GameObject coreTabPanel;
    [SerializeField] private TMP_Text coreInfoText;
    [SerializeField] private GameObject craftTabPanel;
    [SerializeField] private TMP_Text craftInfoText;
    [SerializeField] private GameObject mansionTabPanel;
    [SerializeField] private TMP_Text mansionInfoText;
    [FormerlySerializedAs("princessTabPanel")]
    [SerializeField] private GameObject dollTabPanel;
    [FormerlySerializedAs("princessInfoText")]
    [SerializeField] private TMP_Text dollInfoText;
    [SerializeField] private GameObject productionTabPanel;
    [SerializeField] private TMP_Text productionInfoText;
    [SerializeField] private GameObject servantsTabPanel;
    [SerializeField] private TMP_Text servantsInfoText;

    [Header("BOUTONS D'ACTION PERSONNALISÉS — GLISSER LES BUTTONS EXISTANTS")]
    [SerializeField] private Button healCoreButton;
    [SerializeField] private Button upgradeCoreHealthButton;
    [SerializeField] private Button reinforceWallsButton;
    [SerializeField] private Button upgradeProductionButton;
    [SerializeField] private Button collectStoredFleshButton;
    [SerializeField] private Button craftAxeBodyButton;
    [SerializeField] private Button craftShovelBodyButton;
    [SerializeField] private Button craftUmbrellaBodyButton;
    [FormerlySerializedAs("upgradePrincessDamageButton")]
    [SerializeField] private Button upgradeDollDamageButton;
    [FormerlySerializedAs("upgradePrincessHealthButton")]
    [SerializeField] private Button upgradeDollHealthButton;
    [SerializeField] private Button upgradeServantDamageButton;
    [SerializeField] private Button upgradeServantHealthButton;
    [SerializeField] private Button upgradeServantCapacityButton;
    [FormerlySerializedAs("healPrincessButton")]
    [SerializeField] private Button healDollButton;
    [SerializeField] private Button unlockCrowButton;
    [Tooltip("Désactivé par défaut : laisse tes libellés personnalisés intacts. Si activé, le script remplace seulement le texte TMP des boutons par les coûts/états dynamiques, sans changer la mise en forme.")]
    [SerializeField] private bool updateActionButtonLabelsWithCosts = false;
    [Header("AUDIO MENU — FACULTATIF")]
    [SerializeField] private AudioSource uiAudioSource;
    [SerializeField] private AudioClip uiClickSound;
    [SerializeField, Range(0f, 1f)] private float uiClickVolume = 0.65f;

    [Header("Crow")]
    [SerializeField] private int crowUnlockCost = 250;

    [Header("CORE UPGRADES")]
    [SerializeField] private int coreHealCost = 25;
    [SerializeField] private float coreHealAmount = 100f;

    [Header("DOLL HEALING — FLESH COST") ]
    [FormerlySerializedAs("princessHealCost")]
    [SerializeField, Min(1)] private int dollHealCost = 25;
    [FormerlySerializedAs("princessHealAmount")]
    [SerializeField, Min(1f)] private float dollHealAmount = 50f;
    [SerializeField] private int coreUpgradeBaseCost = 100;
    [SerializeField] private float coreHealthPerUpgrade = 100f;
    [SerializeField] private int wallUpgradeBaseCost = 150;
    [SerializeField, Range(0f, 0.75f)] private float damageReductionPerUpgrade = 0.05f;
    [SerializeField] private int productionUpgradeBaseCost = 75;

    [Header("CORE UPGRADE PROGRESSION")]
    [SerializeField] private int coreHealthUpgradeLevel;
    [SerializeField] private int wallUpgradeLevel;
    [SerializeField] private int productionUpgradeLevel;
    [SerializeField] private float bonusCoreMaxHealth;
    [SerializeField, Range(0f, 0.75f)] private float currentDamageReduction;

    private CanvasGroup mainPanelCanvasGroup;
    private TMP_Text contentText;
    private bool interfaceReady;
    private readonly List<KeyValuePair<Button, UnityAction>> customButtonListeners = new List<KeyValuePair<Button, UnityAction>>();
    private readonly HashSet<Button> alreadyWiredButtons = new HashSet<Button>();
    private readonly List<TabPanelBinding> tabPanelsRuntime = new List<TabPanelBinding>();
    private CathedralCore cathedralCore;
    private string currentTab = "CORE";
    private bool crowUnlocked;
    private bool progressLoaded;
    [Header("INTERACTION DIAGNOSTICS")]
    [SerializeField] private bool debugInteraction = false;

    [Header("CORE INTERACTION RANGE — GAME VIEW")]
    [Tooltip("Affiche en Play Mode le même cylindre que le gizmo orange de la Scene View.")]
    [SerializeField] private bool showInteractionRangeInGame = true;
    [Tooltip("Si activé, le cylindre n'apparaît que lorsque Doll se trouve dans sa portée. Désactivé = toujours visible en jeu.")]
    [SerializeField] private bool showInteractionRangeOnlyWhenPlayerNearby = false;
    [Tooltip("Couleur des lignes du cylindre visible en jeu.")]
    [SerializeField] private Color interactionRangeLineColor = new Color(1f, 0.58f, 0.08f, 1f);
    [Tooltip("Épaisseur des lignes du cylindre visible en jeu, en unités monde.")]
    [SerializeField, Min(0.001f)] private float interactionRangeLineWidth = 0.035f;
    [Tooltip("Nombre de segments pour chaque cercle. Le gizmo de l'éditeur utilise 48 segments.")]
    [SerializeField, Range(16, 128)] private int interactionRangeLineSegments = 48;
    [Tooltip("Matériau optionnel pour les lignes. Laisse vide pour créer un matériau Unlit adapté automatiquement.")]
    [SerializeField] private Material interactionRangeLineMaterial;

    private GameObject interactionRangeVisualRoot;
    private LineRenderer interactionRangeTopLine;
    private LineRenderer interactionRangeBottomLine;
    private readonly LineRenderer[] interactionRangeVerticalLines = new LineRenderer[4];
    private Material runtimeInteractionRangeMaterial;
    private bool interactionRangeMaterialWarningLogged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        activeInstance = null;
        IsOpen = false;
    }

    private void Awake()
    {
        if(customMenuPanel!=null)UIPanelVisibility.Prepare(customMenuPanel,ref mainPanelCanvasGroup,false);
        ResolveInteractionReferenceCollider();

        if (activeInstance != null && activeInstance != this && activeInstance.isActiveAndEnabled)
        {
            bool thisOwnsCore = GetComponent<CathedralCore>() != null;
            bool existingOwnsCore = activeInstance.GetComponent<CathedralCore>() != null;
            if (!thisOwnsCore || existingOwnsCore)
            {
                Debug.LogError("CathedralMenuUI : instance en doublon sur '" + name + "'. Garde un seul CathedralMenuUI, de préférence celui placé sur le GameObject du Core.", this);
                enabled = false;
                return;
            }

            // Prefer the instance on the real Core, but don't create/destroy any UI here.
            CathedralMenuUI previous = activeInstance;
            previous.CloseMenu();
            previous.enabled = false;
        }
        activeInstance = this;
    }

    private void Start()
    {
        if (activeInstance != this) return;

        IsOpen = false;
        ResolvePlayerTransform();

        cathedralCore = GetComponent<CathedralCore>();
        if (cathedralCore == null)
            cathedralCore = FindAnyObjectByType<CathedralCore>();

        if (SaveManager.Instance != null && SaveManager.Instance.HasSave && SaveManager.Instance.CurrentSave != null)
            LoadFromSave(SaveManager.Instance.CurrentSave);
        else
        {
            ResetMenuProgress();
            progressLoaded = true;
        }

        if (cathedralCore != null)
        {
            cathedralCore.SetBonusMaxHealth(bonusCoreMaxHealth);
            cathedralCore.SetDamageReduction(currentDamageReduction);
        }

        interfaceReady = CreateInterface();
        SetVisible(false);
        RefreshButtonAvailability();
    }


    public void LoadFromSave(SaveData data)
    {
        if (data == null || progressLoaded)
            return;

        if (data.hasCathedralMenuProgress)
        {
            coreHealthUpgradeLevel = Mathf.Max(0, data.coreHealthUpgradeLevel);
            wallUpgradeLevel = Mathf.Max(0, data.coreWallUpgradeLevel);
            productionUpgradeLevel = Mathf.Max(0, data.coreProductionUpgradeLevel);
            bonusCoreMaxHealth = Mathf.Max(0f, data.bonusCoreMaxHealth);
            currentDamageReduction = Mathf.Clamp(data.currentDamageReduction, 0f, 0.75f);
            crowUnlocked = data.crowUnlocked;
        }
        else
        {
            ResetMenuProgress();
        }

        progressLoaded = true;
    }

    public void WriteToSave(SaveData data)
    {
        if (data == null || !progressLoaded)
            return;

        data.hasCathedralMenuProgress = true;
        data.coreHealthUpgradeLevel = coreHealthUpgradeLevel;
        data.coreWallUpgradeLevel = wallUpgradeLevel;
        data.coreProductionUpgradeLevel = productionUpgradeLevel;
        data.bonusCoreMaxHealth = bonusCoreMaxHealth;
        data.currentDamageReduction = currentDamageReduction;
        data.crowUnlocked = crowUnlocked;
    }

    private void ResetMenuProgress()
    {
        coreHealthUpgradeLevel = 0;
        wallUpgradeLevel = 0;
        productionUpgradeLevel = 0;
        bonusCoreMaxHealth = 0f;
        currentDamageReduction = 0f;
        crowUnlocked = false;
    }

    private void SaveMenuProgress()
    {
        if (SaveManager.Instance != null && SaveManager.Instance.HasSave)
            SaveManager.Instance.SaveGame();
    }

    private void Update()
    {
        if (activeInstance != this || !isActiveAndEnabled) return;

        ResolvePlayerTransform();

        if (IsOpen)
        {
            PickupPrompt.HideHintFor(this);

            if (GameInputBindings.WasPausePressedThisFrame())
            {
                CloseMenu();
                MenuInputController.MarkEscapeConsumedThisFrame();
                return;
            }

            if (GameInputBindings.WasPressedThisFrame(GameplayAction.OpenCore))
            {
                CloseMenu();
                return;
            }

            RefreshVisibleTabText();
            RefreshButtonAvailability();
            return;
        }

        bool pressedOpen = GameInputBindings.WasPressedThisFrame(GameplayAction.OpenCore);
        if (IsOtherOverlayOpen() || !MenuInputController.CanUseWorldInteractions)
        {
            PickupPrompt.HideHintFor(this);
            if (debugInteraction && pressedOpen)
                Debug.LogWarning("CathedralMenuUI : ouverture bloquée. Cause : " + GetInteractionBlockReason(), this);
            return;
        }

        bool inRange = IsPlayerWithinInteractionRange();
        RefreshInteractionPrompt(inRange);
        if (pressedOpen)
        {
            if (inRange) OpenMenu();
            else if (debugInteraction)
            {
                Vector3 playerPoint = GetPlayerRangePoint();
                Vector3 targetPoint = GetInteractionCenter();
                Vector3 delta = playerPoint - targetPoint;
                float horizontal = new Vector2(delta.x, delta.z).magnitude;
                float vertical = Mathf.Abs(delta.y);
                Debug.LogWarning("CathedralMenuUI : Doll est hors du cylindre orange. " +
                    "Point utilisé=" + (interactionPoint != null ? interactionPoint.name : transform.name) +
                    "; horizontal=" + horizontal.ToString("0.00") + "/" + interactionRange.ToString("0.00") +
                    " m; vertical=" + vertical.ToString("0.00") + "/" + verticalInteractionRange.ToString("0.00") +
                    " m; point Doll testé=" + playerPoint.ToString("F2") + "; centre du cylindre=" + targetPoint.ToString("F2") + ".", this);
            }
        }
    }

    private bool IsOtherOverlayOpen()
    {
        return PauseManager.IsPaused || InventoryUI.IsOpen || BedSleepInteraction.IsMenuOpen ||
               CoffinResourceInvestment.IsMenuOpen || ServantSystem.IsCommandMode ||
               WorldMapOverlay.IsOpen || GameOverManager.IsGameOver;
    }

    private string GetInteractionBlockReason()
    {
        if (PauseManager.IsPaused) return "le menu Pause est ouvert";
        if (InventoryUI.IsOpen) return "l'inventaire est ouvert";
        if (BedSleepInteraction.IsMenuOpen) return "le menu du lit est ouvert";
        if (CoffinResourceInvestment.IsMenuOpen) return "le menu du cercueil est ouvert";
        if (ServantSystem.IsCommandMode) return "le mode de commande des serviteurs est actif";
        if (WorldMapOverlay.IsOpen) return "la carte est ouverte";
        if (GameOverManager.IsGameOver) return "l'écran de Game Over est actif";
        if (SettingsControlsUI.IsWaitingForRebind) return "une capture de touche est en cours dans les réglages";
        if (Time.timeScale <= 0f) return "Time.timeScale est à zéro";
        if (MenuInputController.ShouldBlockPlayerControls) return "MenuInputController bloque les contrôles";
        return "état d'interface ou de temps non disponible";
    }

    private void LateUpdate()
    {
        if (!Application.isPlaying)
            return;

        if (activeInstance != this || !isActiveAndEnabled || !showInteractionRangeInGame)
        {
            SetInteractionRangeVisualVisible(false);
            return;
        }

        if(useColliderAsInteractionVolume&&interactionReferenceCollider!=null){SetInteractionRangeVisualVisible(false);return;}
        Vector3 center=GetInteractionCenter();
        bool visible = !showInteractionRangeOnlyWhenPlayerNearby || IsPlayerWithinInteractionRange();

        if (!visible)
        {
            SetInteractionRangeVisualVisible(false);
            return;
        }

        if (!EnsureInteractionRangeVisual())
            return;

        SetInteractionRangeVisualVisible(true);
        UpdateInteractionRangeVisualGeometry(center);
    }

    private bool EnsureInteractionRangeVisual()
    {
        if (interactionRangeVisualRoot != null)
            return true;

        Material materialToUse = interactionRangeLineMaterial;
        if (materialToUse == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null)
            {
                if (!interactionRangeMaterialWarningLogged)
                {
                    Debug.LogWarning("CathedralMenuUI : aucun shader Unlit disponible pour dessiner la portée du Core en jeu. Assigne un matériau Unlit au champ 'Interaction Range Line Material'.", this);
                    interactionRangeMaterialWarningLogged = true;
                }
                return false;
            }

            runtimeInteractionRangeMaterial = new Material(shader);
            runtimeInteractionRangeMaterial.name = "Core Interaction Range (Runtime)";
            // The line color is supplied by LineRenderer vertex colors, so keep the base white.
            if (runtimeInteractionRangeMaterial.HasProperty("_Color"))
                runtimeInteractionRangeMaterial.SetColor("_Color", Color.white);
            if (runtimeInteractionRangeMaterial.HasProperty("_BaseColor"))
                runtimeInteractionRangeMaterial.SetColor("_BaseColor", Color.white);
            materialToUse = runtimeInteractionRangeMaterial;
        }

        interactionRangeVisualRoot = new GameObject("Core Interaction Range (Runtime)");
        interactionRangeVisualRoot.hideFlags = HideFlags.DontSave;
        interactionRangeTopLine = CreateInteractionRangeLine("Top Ring", materialToUse, interactionRangeLineSegments + 1);
        interactionRangeBottomLine = CreateInteractionRangeLine("Bottom Ring", materialToUse, interactionRangeLineSegments + 1);
        for (int i = 0; i < interactionRangeVerticalLines.Length; i++)
            interactionRangeVerticalLines[i] = CreateInteractionRangeLine("Vertical " + i, materialToUse, 2);
        return true;
    }

    private LineRenderer CreateInteractionRangeLine(string lineName, Material material, int positionCount)
    {
        GameObject lineObject = new GameObject(lineName);
        lineObject.hideFlags = HideFlags.DontSave;
        lineObject.transform.SetParent(interactionRangeVisualRoot.transform, false);

        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.loop = false;
        line.positionCount = positionCount;
        line.sharedMaterial = material;
        line.startColor = interactionRangeLineColor;
        line.endColor = interactionRangeLineColor;
        line.startWidth = Mathf.Max(0.001f, interactionRangeLineWidth);
        line.endWidth = Mathf.Max(0.001f, interactionRangeLineWidth);
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Stretch;
        line.numCapVertices = 2;
        line.numCornerVertices = 0;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.generateLightingData = false;
        return line;
    }

    private void UpdateInteractionRangeVisualGeometry(Vector3 center)
    {
        if (interactionRangeTopLine == null || interactionRangeBottomLine == null)
            return;

        int segments = Mathf.Clamp(interactionRangeLineSegments, 16, 128);
        int ringPoints = segments + 1;
        if (interactionRangeTopLine.positionCount != ringPoints)
            interactionRangeTopLine.positionCount = ringPoints;
        if (interactionRangeBottomLine.positionCount != ringPoints)
            interactionRangeBottomLine.positionCount = ringPoints;

        float radius = Mathf.Max(0f, interactionRange);
        float halfHeight = Mathf.Max(0f, verticalInteractionRange);
        Vector3 topCenter = center + Vector3.up * halfHeight;
        Vector3 bottomCenter = center - Vector3.up * halfHeight;

        for (int i = 0; i <= segments; i++)
        {
            float angle = (i / (float)segments) * Mathf.PI * 2f;
            Vector3 offset = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            interactionRangeTopLine.SetPosition(i, topCenter + offset);
            interactionRangeBottomLine.SetPosition(i, bottomCenter + offset);
        }

        for (int i = 0; i < interactionRangeVerticalLines.Length; i++)
        {
            LineRenderer line = interactionRangeVerticalLines[i];
            if (line == null) continue;
            float angle = i * Mathf.PI * 0.5f;
            Vector3 offset = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            line.SetPosition(0, topCenter + offset);
            line.SetPosition(1, bottomCenter + offset);
        }

        // Keep styling live-editable during Play Mode from the Inspector.
        Color color = interactionRangeLineColor;
        float width = Mathf.Max(0.001f, interactionRangeLineWidth);
        ApplyInteractionRangeLineStyle(interactionRangeTopLine, color, width);
        ApplyInteractionRangeLineStyle(interactionRangeBottomLine, color, width);
        for (int i = 0; i < interactionRangeVerticalLines.Length; i++)
            ApplyInteractionRangeLineStyle(interactionRangeVerticalLines[i], color, width);
    }

    private static void ApplyInteractionRangeLineStyle(LineRenderer line, Color color, float width)
    {
        if (line == null) return;
        line.startColor = color;
        line.endColor = color;
        line.startWidth = width;
        line.endWidth = width;
    }

    private void SetInteractionRangeVisualVisible(bool visible)
    {
        if (interactionRangeVisualRoot != null && interactionRangeVisualRoot.activeSelf != visible)
            interactionRangeVisualRoot.SetActive(visible);
    }

    private void DestroyInteractionRangeVisual()
    {
        if (interactionRangeVisualRoot != null)
        {
            interactionRangeVisualRoot.SetActive(false);
            if (Application.isPlaying) Destroy(interactionRangeVisualRoot);
            else DestroyImmediate(interactionRangeVisualRoot);
        }

        interactionRangeVisualRoot = null;
        interactionRangeTopLine = null;
        interactionRangeBottomLine = null;
        for (int i = 0; i < interactionRangeVerticalLines.Length; i++)
            interactionRangeVerticalLines[i] = null;

        if (runtimeInteractionRangeMaterial != null)
        {
            if (Application.isPlaying) Destroy(runtimeInteractionRangeMaterial);
            else DestroyImmediate(runtimeInteractionRangeMaterial);
            runtimeInteractionRangeMaterial = null;
        }
    }

    private void ResolvePlayerTransform()
    {
        // If an Inspector reference points to a Doll child (or other object under its rig),
        // normalize it back to the controller root so the interaction position is predictable.
        if (player != null)
        {
            DollController assignedController = player.GetComponent<DollController>();
            if (assignedController == null) assignedController = player.GetComponentInParent<DollController>();
            if (assignedController != null)
            {
                player = assignedController.transform;
                return;
            }
        }

        // Prefer DollController over the generic Player tag, which may belong to a camera/child.
        DollController doll = FindAnyObjectByType<DollController>();
        if (doll != null)
        {
            player = doll.transform;
            return;
        }

        if (player != null) return;
        GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
        if (playerObject != null) player = playerObject.transform;
    }

    private void ResolveInteractionReferenceCollider()
    {
        if(interactionReferenceCollider!=null)return;
        interactionReferenceCollider=GetComponent<CapsuleCollider>();
        if(interactionReferenceCollider==null)interactionReferenceCollider=GetComponent<Collider>();
        if(interactionReferenceCollider==null)
        {
            Collider[] all=GetComponentsInChildren<Collider>(true);
            for(int i=0;i<all.Length;i++)if(all[i]!=null&&!all[i].isTrigger){interactionReferenceCollider=all[i];break;}
        }
    }
    private Vector3 GetInteractionCenter()
    {
        if(interactionPoint!=null)return interactionPoint.position;
        if(useColliderAsInteractionVolume&&interactionReferenceCollider!=null)return interactionReferenceCollider.bounds.center;
        return transform.position;
    }

    private Vector3 GetPlayerRangePoint()
    {
        if (player == null)
            return Vector3.zero;

        // Use the player's capsule/controller center so the tested point matches the visible
        // character volume instead of its feet, which can sit below the Core's cylinder.
        CharacterController controller = player.GetComponent<CharacterController>();
        if (controller == null)
            controller = player.GetComponentInChildren<CharacterController>(true);
        if (controller != null && controller.enabled && controller.gameObject.activeInHierarchy)
            return controller.bounds.center;

        CapsuleCollider capsule = player.GetComponent<CapsuleCollider>();
        if (capsule == null)
            capsule = player.GetComponentInChildren<CapsuleCollider>(true);
        if (capsule != null && capsule.enabled && capsule.gameObject.activeInHierarchy)
            return capsule.bounds.center;

        return player.position;
    }

    private bool IsPointInsideInteractionCylinder(Vector3 point)
    {
        if(useColliderAsInteractionVolume&&interactionReferenceCollider!=null)
        {
            Bounds b=interactionReferenceCollider.bounds;
            float dx=point.x<b.min.x?b.min.x-point.x:point.x>b.max.x?point.x-b.max.x:0f;
            float dz=point.z<b.min.z?b.min.z-point.z:point.z>b.max.z?point.z-b.max.z:0f;
            float dy=point.y<b.min.y?b.min.y-point.y:point.y>b.max.y?point.y-b.max.y:0f;
            float pad=Mathf.Max(0f,colliderHorizontalPadding);
            return dx*dx+dz*dz<=pad*pad&&dy<=Mathf.Max(0f,colliderVerticalPadding);
        }
        Vector3 delta=point-GetInteractionCenter();float radius=Mathf.Max(0f,interactionRange),height=Mathf.Max(0f,verticalInteractionRange);
        return delta.x*delta.x+delta.z*delta.z<=radius*radius&&Mathf.Abs(delta.y)<=height;
    }

    public bool IsPlayerWithinInteractionRange()
    {
        ResolvePlayerTransform();
        if (player == null)
            return false;

        // The exact same cylinder is drawn in Scene View and Game View.
        return IsPointInsideInteractionCylinder(GetPlayerRangePoint());
    }

    public Vector3 GetInteractionDeltaForDebug()
    {
        ResolvePlayerTransform();
        if (player == null)
            return Vector3.zero;

        return GetInteractionCenter() - GetPlayerRangePoint();
    }

    private void RefreshInteractionPrompt(bool inRange)
    {
        if (inRange)
        {
            string keyName = GameInputBindings.GetKeyDisplayName(
                GameInputBindings.GetKey(GameplayAction.OpenCore));
            string message = "[" + keyName + "] OUVRIR LE CORE";
            if (!interfaceReady || customMenuPanel == null) message += " (UI NON CONFIGURÉE)";
            // The shared prompt manager displays only the closest registered interaction.
            PickupPrompt.ShowHintFor(this, message, 5, InteractionTarget, true);
        }
        else
        {
            PickupPrompt.HideHintFor(this);
        }
    }

    private void OnDrawGizmosSelected()
    {
        if(useColliderAsInteractionVolume)
        {
            Collider c=interactionReferenceCollider!=null?interactionReferenceCollider:GetComponent<Collider>();
            if(c==null)c=GetComponentInChildren<Collider>(true);
            if(c!=null)
            {
                Bounds b=c.bounds;b.Expand(new Vector3(colliderHorizontalPadding*2f,colliderVerticalPadding*2f,colliderHorizontalPadding*2f));
                Gizmos.color=new Color(1f,0.65f,0.2f,0.85f);Gizmos.DrawWireCube(b.center,b.size);return;
            }
        }
        DrawInteractionCylinder(GetInteractionCenter(),Mathf.Max(0f,interactionRange),Mathf.Max(0f,verticalInteractionRange));
    }

    private static void DrawInteractionCylinder(Vector3 center, float radius, float halfHeight)
    {
        const int segments = 48;
        Gizmos.color = new Color(1f, 0.65f, 0.2f, 0.85f);
        Vector3 topCenter = center + Vector3.up * halfHeight;
        Vector3 bottomCenter = center - Vector3.up * halfHeight;
        Vector3 previousTop = topCenter + new Vector3(radius, 0f, 0f);
        Vector3 previousBottom = bottomCenter + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            Vector3 offset = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            Vector3 nextTop = topCenter + offset;
            Vector3 nextBottom = bottomCenter + offset;
            Gizmos.DrawLine(previousTop, nextTop);
            Gizmos.DrawLine(previousBottom, nextBottom);
            if (i % (segments / 4) == 0) Gizmos.DrawLine(nextTop, nextBottom);
            previousTop = nextTop;
            previousBottom = nextBottom;
        }
        Gizmos.DrawLine(topCenter, bottomCenter);
    }

    private void OpenMenu()
    {
        // No fallback Canvas, generated controls, forced prefab reconstruction or automatic tab generation.
        if (!interfaceReady || customMenuPanel == null)
        {
            Debug.LogError("CathedralMenuUI : menu non ouvert. Assigne Custom Menu Panel sous un Canvas actif, puis configure les boutons et pages dans l'Inspector.", this);
            return;
        }

        PickupPrompt.HideHintFor(this);

        // Preserve the project's existing deposit-on-open gameplay rule.
        if (cathedralCore == null) cathedralCore = FindAnyObjectByType<CathedralCore>();
        if (cathedralCore != null) cathedralCore.DepositMaterialsFromInventory();

        IsOpen = true;
        SetVisible(true);
        ShowTab(currentTab);

        // Reuse the project's shared cursor/time policy. The Core does not create an EventSystem or manager.
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }

    private void CloseMenu()
    {
        if (!IsOpen && !interfaceReady) return;
        IsOpen = false;
        SetVisible(false);
        SetTabPanelsVisible(currentTab, false);
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }

    private void SetVisible(bool visible)
    {
        if (customMenuPanel == null) return;
        UIPanelVisibility.SetVisible(customMenuPanel, ref mainPanelCanvasGroup, visible);
    }

    private bool CreateInterface()
    {
        if (customMenuPanel == null)
        {
            Debug.LogError("CathedralMenuUI : Custom Menu Panel n'est pas assigné. Aucun Canvas, panneau, texte ni bouton ne sera créé automatiquement.", this);
            return false;
        }

        Canvas panelCanvas = customMenuPanel.GetComponentInParent<Canvas>(true);
        if (panelCanvas == null)
        {
            Debug.LogError("CathedralMenuUI : Custom Menu Panel doit être enfant d'un Canvas. Assigne ton panneau existant dans l'Inspector.", this);
            return false;
        }
        if (!panelCanvas.gameObject.activeInHierarchy)
        {
            Debug.LogError("CathedralMenuUI : le Canvas contenant Custom Menu Panel est inactif dans la Hierarchy. Active le Canvas ; le menu sera masqué via CanvasGroup.", this);
            return false;
        }

        UIPanelVisibility.Prepare(customMenuPanel, ref mainPanelCanvasGroup, false);
        if (customMenuPanel.GetComponent<CanvasGroup>() == null)
            mainPanelCanvasGroup = customMenuPanel.AddComponent<CanvasGroup>();

        if (EventSystem.current == null)
            Debug.LogWarning("CathedralMenuUI : aucun EventSystem actif. Les boutons UI ne recevront pas les clics. Ajoute/active un seul EventSystem dans la scène ; le script n'en crée pas.", this);
        if (FindAnyObjectByType<MenuInputController>() == null)
            Debug.LogWarning("CathedralMenuUI : aucun MenuInputController dans la scène. Le menu ne créera pas de gestionnaire automatiquement ; ajoute le contrôleur global utilisé par Pause/Bed pour gérer le curseur.", this);

        contentText = customContentText;
        tabPanelsRuntime.Clear();
        RegisterTabPanel("CORE", coreTabPanel, coreInfoText);
        RegisterTabPanel("CRAFT", craftTabPanel, craftInfoText);
        RegisterTabPanel("MANSION", mansionTabPanel, mansionInfoText);
        RegisterTabPanel("DOLL", dollTabPanel, dollInfoText);
        RegisterTabPanel("PRODUCTION", productionTabPanel, productionInfoText);
        RegisterTabPanel("SERVANTS", servantsTabPanel, servantsInfoText);
        EnsureActionButtonsExist();

        alreadyWiredButtons.Clear();
        customButtonListeners.Clear();
        BindButton(customCloseButton, CloseMenu, "Close Menu");
        BindButton(coreTabButton, () => ShowTab("CORE"), "Navigation CORE");
        BindButton(craftTabButton, () => ShowTab("CRAFT"), "Navigation CRAFT");
        BindButton(mansionTabButton, () => ShowTab("MANSION"), "Navigation MANSION");
        BindButton(dollTabButton, () => ShowTab("DOLL"), "Navigation DOLL");
        BindButton(productionTabButton, () => ShowTab("PRODUCTION"), "Navigation PRODUCTION");
        BindButton(servantsTabButton, () => ShowTab("SERVANTS"), "Navigation SERVANTS");

        BindButton(healCoreButton, HealCore, "Heal Core");
        BindButton(upgradeCoreHealthButton, UpgradeCoreHealth, "Upgrade Core Health");
        BindButton(reinforceWallsButton, ReinforceWalls, "Reinforce Walls");
        BindButton(upgradeProductionButton, UpgradeProduction, "Upgrade Production");
        BindButton(collectStoredFleshButton, CollectStoredFlesh, "Collect Stored Flesh");
        BindButton(craftAxeBodyButton, CraftAxeBody, "Craft Axe Body");
        BindButton(craftShovelBodyButton, CraftRangeBody, "Craft Shovel Body");
        BindButton(craftUmbrellaBodyButton, CraftHealBody, "Craft Umbrella Body");
        BindButton(upgradeDollDamageButton, BuyDollDamage, "Upgrade Doll Damage");
        BindButton(upgradeDollHealthButton, BuyDollHealth, "Upgrade Doll Health");
        BindButton(upgradeServantDamageButton, BuyServantDamage, "Upgrade Servant Damage");
        BindButton(upgradeServantHealthButton, BuyServantHealth, "Upgrade Servant Health");
        BindButton(upgradeServantCapacityButton, BuyServantCapacity, "Upgrade Servant Capacity");
        BindButton(healDollButton, HealDoll, "Heal Doll");
        BindButton(unlockCrowButton, UnlockCrow, "Unlock Crow");

        if (coreTabButton == null && craftTabButton == null && mansionTabButton == null && dollTabButton == null && productionTabButton == null)
            Debug.LogWarning("CathedralMenuUI : aucun bouton de navigation assigné. Glisse tes boutons dans les champs Core/Craft/Mansion/Doll/Production Tab Button.", this);
        if (tabPanelsRuntime.Count == 0)
            Debug.LogWarning("CathedralMenuUI : aucun panel d'onglet assigné. Glisse tes objets dans Core Tab Panel, Craft Tab Panel, Mansion Tab Panel, Doll Tab Panel et Production Tab Panel.", this);

        return true;
    }

    private void RegisterTabPanel(string tabId, GameObject panel, TMP_Text infoText)
    {
        if (panel == null) return;
        if (panel == customMenuPanel || !panel.transform.IsChildOf(customMenuPanel.transform))
        {
            Debug.LogWarning("CathedralMenuUI : " + tabId + " Tab Panel doit être un enfant de Custom Menu Panel, et ne peut pas être le panneau racine.", panel);
            return;
        }

        for (int i = 0; i < tabPanelsRuntime.Count; i++)
        {
            if (tabPanelsRuntime[i] != null && tabPanelsRuntime[i].panel == panel)
            {
                Debug.LogWarning("CathedralMenuUI : le même Panel est assigné à plusieurs onglets (" +
                    tabPanelsRuntime[i].tabId + " et " + tabId + "). Chaque onglet doit avoir son propre GameObject Panel.", panel);
                return;
            }
        }

        TabPanelBinding binding = new TabPanelBinding
        {
            tabId = tabId,
            panel = panel,
            infoText = infoText,
            runtimeCanvasGroup = panel.GetComponent<CanvasGroup>()
        };
        UIPanelVisibility.Prepare(panel, ref binding.runtimeCanvasGroup, false);
        tabPanelsRuntime.Add(binding);
    }

    private void EnsureActionButtonsExist()
    {
        // Reuse the two duplicate servant buttons already present in the prefab before creating new ones.
        if (upgradeServantDamageButton == null)
            upgradeServantDamageButton = FindButtonInPanel(servantsTabPanel, "UnLockCrow (1)");
        if (upgradeServantHealthButton == null)
            upgradeServantHealthButton = FindButtonInPanel(servantsTabPanel, "UnLockCrow (2)");

        if (upgradeCoreHealthButton == null && coreTabPanel != null)
            upgradeCoreHealthButton = CreateRuntimeActionButton(coreTabPanel, "Upgrade Core Health", new Vector2(372f, 240f));
        if (reinforceWallsButton == null && coreTabPanel != null)
            reinforceWallsButton = CreateRuntimeActionButton(coreTabPanel, "Reinforce Walls", new Vector2(372f, 0f));
        if (collectStoredFleshButton == null && coreTabPanel != null)
            collectStoredFleshButton = CreateRuntimeActionButton(coreTabPanel, "Collect Stored Flesh", new Vector2(372f, -430f));

        if (upgradeProductionButton == null && productionTabPanel != null)
            upgradeProductionButton = CreateRuntimeActionButton(productionTabPanel, "Upgrade Production", new Vector2(372f, 0f));

        if (upgradeDollDamageButton == null && dollTabPanel != null)
            upgradeDollDamageButton = CreateRuntimeActionButton(dollTabPanel, "Upgrade Doll Damage", new Vector2(372f, -70f));
        if (upgradeDollHealthButton == null && dollTabPanel != null)
            upgradeDollHealthButton = CreateRuntimeActionButton(dollTabPanel, "Upgrade Doll Health", new Vector2(372f, -290f));

        if (upgradeServantDamageButton == null && servantsTabPanel != null)
            upgradeServantDamageButton = CreateRuntimeActionButton(servantsTabPanel, "Upgrade Servant Damage", new Vector2(372f, 0f));
        if (upgradeServantHealthButton == null && servantsTabPanel != null)
            upgradeServantHealthButton = CreateRuntimeActionButton(servantsTabPanel, "Upgrade Servant Health", new Vector2(372f, -200f));
        if (upgradeServantCapacityButton == null && servantsTabPanel != null)
            upgradeServantCapacityButton = CreateRuntimeActionButton(servantsTabPanel, "Upgrade Servant Capacity", new Vector2(372f, -400f));

        // Keep the four servant controls in a deliberate vertical stack.
        SetRuntimeButtonPosition(unlockCrowButton, new Vector2(372f, 200f));
        SetRuntimeButtonPosition(upgradeServantDamageButton, new Vector2(372f, 0f));
        SetRuntimeButtonPosition(upgradeServantHealthButton, new Vector2(372f, -200f));
        SetRuntimeButtonPosition(upgradeServantCapacityButton, new Vector2(372f, -400f));
    }

    private Button FindButtonInPanel(GameObject panel, string objectName)
    {
        if (panel == null) return null;
        Button[] buttons = panel.GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
            if (button != null && string.Equals(button.gameObject.name, objectName, StringComparison.OrdinalIgnoreCase))
                return button;
        return null;
    }

    private void SetRuntimeButtonPosition(Button button, Vector2 position)
    {
        if (button == null) return;
        RectTransform rect = button.GetComponent<RectTransform>();
        if (rect == null) return;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(1056f, 156f);
    }

    private Button CreateRuntimeActionButton(GameObject panel, string objectName, Vector2 position)
    {
        if (panel == null) return null;

        GameObject buttonObject = new GameObject(objectName,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(panel.transform, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(1056f, 156f);

        Image image = buttonObject.GetComponent<Image>();
        image.sprite = RuntimeUISprite.GetWhiteSprite();
        image.type = Image.Type.Sliced;
        image.color = new Color(0.17f, 0.14f, 0.13f, 0.96f);
        image.raycastTarget = true;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = image.color;
        colors.highlightedColor = new Color(0.27f, 0.22f, 0.18f, 1f);
        colors.pressedColor = new Color(0.11f, 0.09f, 0.09f, 1f);
        button.colors = colors;

        GameObject labelObject = new GameObject("Label",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(buttonObject.transform, false);
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(16f, 8f);
        labelRect.offsetMax = new Vector2(-16f, -8f);

        TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null)
            label.font = TMP_Settings.defaultFontAsset;
        label.text = objectName.ToUpperInvariant();
        label.fontSize = 48f;
        label.color = new Color(0.94f, 0.86f, 0.75f, 1f);
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Bold;
        label.raycastTarget = false;

        Outline outline = buttonObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.55f, 0.39f, 0.24f, 1f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        outline.useGraphicAlpha = true;
        return button;
    }

    private void BindButton(Button button, UnityAction action, string label)
    {
        if (button == null || action == null) return;
        if (!alreadyWiredButtons.Add(button))
        {
            Debug.LogWarning("CathedralMenuUI : le même Button est assigné à plusieurs rôles (" + label + "). Chaque action/navigation doit avoir son propre Button.", button);
            return;
        }
        if (button.onClick.GetPersistentEventCount() > 0)
        {
            Debug.LogWarning("CathedralMenuUI : '" + button.name + "' possède aussi des actions dans Button > On Click. Vide ces entrées pour éviter une double action : le script relie déjà ce bouton à '" + label + "'.", button);
        }
        UnityAction wrappedAction = () =>
        {
            PlayUiClick();
            action();
        };
        button.onClick.AddListener(wrappedAction);
        customButtonListeners.Add(new KeyValuePair<Button, UnityAction>(button, wrappedAction));
    }

    private void PlayUiClick()
    {
        if (uiClickSound == null || uiClickVolume <= 0f) return;
        if (uiAudioSource != null) uiAudioSource.PlayOneShot(uiClickSound, uiClickVolume);
        else AudioSource.PlayClipAtPoint(uiClickSound, transform.position, uiClickVolume);
    }

    private static string NormalizeTabId(string tab)
    {
        string id = string.IsNullOrWhiteSpace(tab) ? "CORE" : tab.Trim().ToUpperInvariant();
        switch (id)
        {
            case "NOYAU": return "CORE";
            case "CRAFTING": return "CRAFT";
            case "MANOIR": return "MANSION";
            case "DOLLE": return "DOLL";
            case "PROD": return "PRODUCTION";
            case "SERVITEURS": return "SERVANTS";
            default: return id;
        }
    }

    private TabPanelBinding FindTabPanel(string tabId)
    {
        string wanted = NormalizeTabId(tabId);
        foreach (TabPanelBinding binding in tabPanelsRuntime)
            if (binding != null && binding.panel != null && NormalizeTabId(binding.tabId) == wanted &&
                binding.panel.transform.IsChildOf(customMenuPanel.transform))
                return binding;
        return null;
    }

    private void SetTabPanelsVisible(string selectedTab, bool visible)
    {
        string wanted = NormalizeTabId(selectedTab);
        foreach (TabPanelBinding binding in tabPanelsRuntime)
        {
            if (binding == null || binding.panel == null || binding.panel == customMenuPanel ||
                !binding.panel.transform.IsChildOf(customMenuPanel.transform)) continue;
            bool show = visible && NormalizeTabId(binding.tabId) == wanted;
            UIPanelVisibility.SetVisible(binding.panel, ref binding.runtimeCanvasGroup, show);
        }
    }

    private void ShowTab(string tab)
    {
        currentTab = NormalizeTabId(tab);
        SetTabPanelsVisible(currentTab, IsOpen);

        TabPanelBinding page = FindTabPanel(currentTab);
        if (page != null)
            contentText = page.infoText;
        else
            contentText = tabPanelsRuntime.Count == 0 ? customContentText : null;

        if (page == null && tabPanelsRuntime.Count > 0)
            Debug.LogWarning("CathedralMenuUI : aucun panel assigné pour l'onglet " + currentTab + ". Assigne le champ correspondant (ex. Craft Tab Panel).", this);
        else if (page != null && page.infoText == null && customContentText == null)
            contentText = null; // A page is allowed to be entirely visual, with no automatically written text.

        RefreshVisibleTabText();
        RefreshButtonAvailability();
    }

    private void ShowCoreTab()
    {
        if (cathedralCore == null) cathedralCore = FindAnyObjectByType<CathedralCore>();
        if (contentText == null) return;
        if (cathedralCore == null)
        {
            contentText.text = "NOYAU DE LA CATHÉDRALE\n\nLe composant CathedralCore est absent de cette scène.";
            return;
        }
        contentText.text = BuildCoreSummary();
    }

    private void ShowProductionTab()
    {
        if (cathedralCore == null) cathedralCore = FindAnyObjectByType<CathedralCore>();
        if (contentText == null) return;
        if (cathedralCore == null)
        {
            contentText.text = "PRODUCTION\n\nLe composant CathedralCore est absent de cette scène.";
            return;
        }
        contentText.text = "PRODUCTION DE CHAIR\n" +
            "Ferme niveau " + cathedralCore.GetFarmLevel() + " • Production : " + cathedralCore.GetProductionPerSecond().ToString("0.0") + " chair/s\n" +
            "Réserve stockée : " + Mathf.FloorToInt(cathedralCore.GetStoredFlesh()) + "/" + cathedralCore.GetStorageCapacity() + "\n" +
            "Chair disponible : " + (FleshManager.Instance != null ? FleshManager.Instance.GetFlesh() : 0) + "\n\n" +
            "Améliore la ferme pour augmenter sa production, ou récupère la chair stockée.";
    }

    private void ShowCraftingTab()
    {
        if (cathedralCore == null) cathedralCore = FindAnyObjectByType<CathedralCore>();
        if (contentText == null) return;
        if (cathedralCore == null)
        {
            contentText.text = "CRAFTING\n\nLe composant CathedralCore est absent de cette scène.";
            return;
        }
        contentText.text = BuildCraftingSummary();
    }

    private string BuildCraftingSummary()
    {
        if (cathedralCore == null) return "CRAFTING INDISPONIBLE";
        return "FABRICATION DE CORPS INERTES\n" +
            "Réserve du Core : Axe " + cathedralCore.GetCoreStoredMaterial(MaterialType.AxeMaterial) +
            "  •  Shovel " + cathedralCore.GetCoreStoredMaterial(MaterialType.ShovelMaterial) +
            "  •  Umbrella " + cathedralCore.GetCoreStoredMaterial(MaterialType.UmbrellaMaterial) + "\n\n" +
            "Choisis un type pour dépenser ses matériaux et faire apparaître son corps correspondant.\n" +
            "La fabrication ne crée PAS directement un serviteur vivant : approche-toi du corps et appuie sur G pour le corrompre en dépensant la chair indiquée.";
    }

    private string BuildCoreSummary()
    {
        if (cathedralCore == null) return "NOYAU INDISPONIBLE";
        int flesh = FleshManager.Instance != null ? FleshManager.Instance.GetFlesh() : 0;
        return "NOYAU DE LA CATHÉDRALE  •  FERME NIV. " + cathedralCore.GetFarmLevel() + "\n" +
            "PV : " + Mathf.CeilToInt(cathedralCore.GetCurrentHealth()) + "/" + Mathf.CeilToInt(cathedralCore.GetEffectiveMaxHealth()) +
            "  •  Chair disponible : " + flesh + "  •  Réserve : " + Mathf.FloorToInt(cathedralCore.GetStoredFlesh()) + "/" + cathedralCore.GetStorageCapacity() +
            "  •  Production : " + cathedralCore.GetProductionPerSecond().ToString("0.0") + "/s\n" +
            "AMÉLIORATIONS : PV max niv. " + coreHealthUpgradeLevel + " (coût " + GetCoreUpgradeCost() + ")  •  Murs : -" + Mathf.RoundToInt(currentDamageReduction * 100f) + "% dégâts reçus (coût " + GetWallUpgradeCost() + ")  •  Ferme : prochain niveau " + GetProductionUpgradeCost() + " chair.\n" +
            "RÉSERVE DU NOYAU : AXE " + cathedralCore.GetCoreStoredMaterial(MaterialType.AxeMaterial) +
            "  |  SHOVEL " + cathedralCore.GetCoreStoredMaterial(MaterialType.ShovelMaterial) +
            "  |  UMBRELLA " + cathedralCore.GetCoreStoredMaterial(MaterialType.UmbrellaMaterial) + "\n" +
            "Les matériaux portés sont transférés automatiquement à l'ouverture du menu.\n" +
            "La fabrication des corps inertes est disponible dans l'onglet CRAFTING.";
    }

    private bool CanHealCore()
    {
        if (cathedralCore == null || cathedralCore.IsDestroyed()) return false;
        int flesh = FleshManager.Instance != null ? FleshManager.Instance.GetFlesh() : 0;
        return flesh >= coreHealCost && cathedralCore.GetCurrentHealth() < cathedralCore.GetEffectiveMaxHealth() - 0.01f;
    }

    private bool CanUpgradeCoreHealth()
    {
        int flesh = FleshManager.Instance != null ? FleshManager.Instance.GetFlesh() : 0;
        return cathedralCore != null && !cathedralCore.IsDestroyed() && flesh >= GetCoreUpgradeCost();
    }

    private bool CanReinforceWalls()
    {
        int flesh = FleshManager.Instance != null ? FleshManager.Instance.GetFlesh() : 0;
        return cathedralCore != null && !cathedralCore.IsDestroyed() && currentDamageReduction < 0.75f && flesh >= GetWallUpgradeCost();
    }

    private bool CanUpgradeProduction()
    {
        int flesh = FleshManager.Instance != null ? FleshManager.Instance.GetFlesh() : 0;
        return cathedralCore != null && !cathedralCore.IsDestroyed() && flesh >= GetProductionUpgradeCost();
    }

    private void RefreshVisibleTabText()
    {
        if (contentText == null) return;
        switch (NormalizeTabId(currentTab))
        {
            case "CORE": ShowCoreTab(); break;
            case "CRAFT": ShowCraftingTab(); break;
            case "PRODUCTION": ShowProductionTab(); break;
            case "DOLL": ShowDollTab(); break;
            case "SERVANTS": ShowServantsTab(); break;
            case "MANSION":
                contentText.text = "LE MANOIR\n\nLa gestion des bâtiments sera ajoutée plus tard.\n\nGRANDE SALLE | CHAMBRE DES SERVITEURS | CIMETIÈRE | ATELIER";
                break;
            default:
                contentText.text = string.Empty;
                break;
        }
    }

    private void RefreshButtonAvailability()
    {
        int flesh = FleshManager.Instance != null ? FleshManager.Instance.GetFlesh() : 0;
        UpgradeManager upgrades = UpgradeManager.Instance;

        SetActionButton(healCoreButton, CanHealCore(), "RÉPARER +" + Mathf.CeilToInt(coreHealAmount) + " PV — " + coreHealCost + " CHAIR");
        SetActionButton(upgradeCoreHealthButton, CanUpgradeCoreHealth(), "+" + Mathf.CeilToInt(coreHealthPerUpgrade) + " PV MAX — " + GetCoreUpgradeCost() + " CHAIR");
        SetActionButton(reinforceWallsButton, CanReinforceWalls(), currentDamageReduction >= 0.75f ? "RÉSISTANCE MAXIMALE 75%" : "RENFORCER LES MURS — " + GetWallUpgradeCost() + " CHAIR");
        SetActionButton(upgradeProductionButton, CanUpgradeProduction(), "AMÉLIORER LA FERME — " + GetProductionUpgradeCost() + " CHAIR");
        SetActionButton(collectStoredFleshButton, cathedralCore != null && cathedralCore.CanCollectStoredFlesh(), "RÉCUPÉRER LA CHAIR STOCKÉE");
        SetActionButton(craftAxeBodyButton, cathedralCore != null && cathedralCore.CanCraftAxeObject(), "CRÉER UN CORPS AXE — " + (cathedralCore != null ? cathedralCore.GetAxeBodyCost() : 0) + " MATÉRIAUX");
        SetActionButton(craftShovelBodyButton, cathedralCore != null && cathedralCore.CanCraftRangeObject(), "CRÉER UN CORPS SHOVEL — " + (cathedralCore != null ? cathedralCore.GetRangeBodyCost() : 0) + " MATÉRIAUX");
        SetActionButton(craftUmbrellaBodyButton, cathedralCore != null && cathedralCore.CanCraftHealObject(), "CRÉER UN CORPS UMBRELLA — " + (cathedralCore != null ? cathedralCore.GetHealBodyCost() : 0) + " MATÉRIAUX");
        SetActionButton(upgradeDollDamageButton, upgrades != null && flesh >= upgrades.GetDollDamageCost(), upgrades != null ? "DÉGÂTS DE DOLL — " + upgrades.GetDollDamageCost() + " CHAIR" : "DÉGÂTS DE DOLL");
        SetActionButton(upgradeDollHealthButton, upgrades != null && flesh >= upgrades.GetDollHealthCost(), upgrades != null ? "VIE DE DOLL — " + upgrades.GetDollHealthCost() + " CHAIR" : "VIE DE DOLL");
        SetActionButton(upgradeServantDamageButton, upgrades != null && flesh >= upgrades.GetServantDamageCost(), upgrades != null ? "DÉGÂTS SERVITEURS — " + upgrades.GetServantDamageCost() + " CHAIR" : "DÉGÂTS SERVITEURS");
        SetActionButton(upgradeServantHealthButton, upgrades != null && flesh >= upgrades.GetServantHealthCost(), upgrades != null ? "VIE SERVITEURS — " + upgrades.GetServantHealthCost() + " CHAIR" : "VIE SERVITEURS");
        SetActionButton(upgradeServantCapacityButton, upgrades != null && flesh >= upgrades.GetServantCapacityCost(), upgrades != null ? "CAPACITÉ SERVITEURS — " + upgrades.GetServantCapacityCost() + " CHAIR" : "CAPACITÉ SERVITEURS");
        SetActionButton(healDollButton, CanHealDoll(), GetDollHealLabel());
        SetActionButton(unlockCrowButton, !crowUnlocked && flesh >= crowUnlockCost, crowUnlocked ? "CORBEAU DÉBLOQUÉ" : "DÉBLOQUER LE CORBEAU — " + crowUnlockCost + " CHAIR");
    }

    private void SetActionButton(Button button, bool canUse, string dynamicLabel)
    {
        if (button == null) return;
        if (button.interactable != canUse) button.interactable = canUse;
        if (!updateActionButtonLabelsWithCosts) return;
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label != null && !string.IsNullOrEmpty(dynamicLabel) && label.text != dynamicLabel)
            label.text = dynamicLabel;
    }

    private void RefreshCurrentTab()
    {
        if (IsOpen) ShowTab(currentTab);
        else
        {
            RefreshVisibleTabText();
            RefreshButtonAvailability();
        }
    }

    private int GetCoreUpgradeCost() => Mathf.CeilToInt(coreUpgradeBaseCost * Mathf.Pow(1.5f, coreHealthUpgradeLevel));
    private int GetWallUpgradeCost() => Mathf.CeilToInt(wallUpgradeBaseCost * Mathf.Pow(1.5f, wallUpgradeLevel));
    private int GetProductionUpgradeCost() => cathedralCore != null ? cathedralCore.GetUpgradeCost() : productionUpgradeBaseCost;

    private bool TrySpendFlesh(int amount)
    {
        if (FleshManager.Instance == null)
            return false;
        if (FleshManager.Instance.GetFlesh() < amount)
        {
            Debug.Log("Not enough Flesh. Required: " + amount + ".");
            return false;
        }
        return FleshManager.Instance.RemoveFlesh(amount);
    }

    private void CraftAxeBody()
    {
        if (cathedralCore != null) cathedralCore.TryCraftAxeObject();
        RefreshCurrentTab();
    }

    private void CraftRangeBody()
    {
        if (cathedralCore != null) cathedralCore.TryCraftRangeObject();
        RefreshCurrentTab();
    }

    private void CraftHealBody()
    {
        if (cathedralCore != null) cathedralCore.TryCraftHealObject();
        RefreshCurrentTab();
    }

    private void CollectStoredFlesh()
    {
        if (cathedralCore != null) cathedralCore.CollectStoredFleshFromMenu();
        RefreshCurrentTab();
    }

    private void HealCore()
    {
        if (cathedralCore == null || cathedralCore.IsDestroyed()) return;
        float maximum = cathedralCore.GetEffectiveMaxHealth();
        if (cathedralCore.GetCurrentHealth() >= maximum)
        {
            Debug.Log("The Cathedral Core is already at full health.");
            RefreshCurrentTab();
            return;
        }
        if (TrySpendFlesh(coreHealCost))
            cathedralCore.Heal(coreHealAmount);
        RefreshCurrentTab();
    }

    private void UpgradeCoreHealth()
    {
        if (cathedralCore == null || cathedralCore.IsDestroyed()) return;
        int cost = GetCoreUpgradeCost();
        if (TrySpendFlesh(cost))
        {
            coreHealthUpgradeLevel++;
            bonusCoreMaxHealth += coreHealthPerUpgrade;
            cathedralCore.IncreaseBonusMaxHealth(coreHealthPerUpgrade, true);
            SaveMenuProgress();
        }
        RefreshCurrentTab();
    }

    private void ReinforceWalls()
    {
        if (cathedralCore == null || cathedralCore.IsDestroyed()) return;
        if (currentDamageReduction >= 0.75f)
        {
            Debug.Log("Wall damage reduction is already at its maximum.");
            RefreshCurrentTab();
            return;
        }
        int cost = GetWallUpgradeCost();
        if (TrySpendFlesh(cost))
        {
            wallUpgradeLevel++;
            currentDamageReduction = Mathf.Min(0.75f, currentDamageReduction + damageReductionPerUpgrade);
            cathedralCore.SetDamageReduction(currentDamageReduction);
            SaveMenuProgress();
        }
        RefreshCurrentTab();
    }

    private void UpgradeProduction()
    {
        if (cathedralCore == null || cathedralCore.IsDestroyed()) return;
        int cost = GetProductionUpgradeCost();
        if (TrySpendFlesh(cost))
        {
            productionUpgradeLevel++;
            cathedralCore.TryUpgradeFarmWithoutPayment();
            SaveMenuProgress();
        }
        RefreshCurrentTab();
    }

    private void ShowDollTab()
    {
        if (contentText == null) return;
        UpgradeManager upgrades = UpgradeManager.Instance;
        if (upgrades == null)
        {
            contentText.text = "AMÉLIORATIONS\n\nUpgradeManager est absent de la scène.";
            return;
        }
        int flesh = FleshManager.Instance != null ? FleshManager.Instance.GetFlesh() : 0;
        DollHealth hp = FindAnyObjectByType<DollHealth>();
        DollExperience xp = FindAnyObjectByType<DollExperience>();
        contentText.text = "DOLL\n" +
            "Niveau " + (xp != null ? xp.GetLevel().ToString() : "1") +
            " • PV " + (hp != null ? Mathf.CeilToInt(hp.GetCurrentHealth()) + "/" + Mathf.CeilToInt(hp.GetMaxHealth()) : "—") +
            " • Chair : " + flesh + "\n" +
            "Dégâts niv. " + upgrades.GetDollDamageLevel() +
            " | Vie niv. " + upgrades.GetDollHealthLevel() +
            " | Serviteurs : dégâts niv. " + upgrades.GetServantDamageLevel() +
            " / vie niv. " + upgrades.GetServantHealthLevel() +
            " / capacité niv. " + upgrades.GetServantCapacityLevel();
    }

    private bool CanHealDoll()
    {
        DollHealth hp = FindAnyObjectByType<DollHealth>();
        int flesh = FleshManager.Instance != null ? FleshManager.Instance.GetFlesh() : 0;
        return hp != null && !hp.IsDead() && hp.GetCurrentHealth() < hp.GetMaxHealth() - 0.01f && flesh >= dollHealCost;
    }

    private string GetDollHealLabel()
    {
        DollHealth hp = FindAnyObjectByType<DollHealth>();
        int flesh = FleshManager.Instance != null ? FleshManager.Instance.GetFlesh() : 0;
        float missing = hp != null ? Mathf.Max(0f, hp.GetMaxHealth() - hp.GetCurrentHealth()) : 0f;
        float actualHeal = Mathf.Min(dollHealAmount, missing);
        if (hp == null || hp.IsDead() || missing <= 0.01f)
            return "DOLL EST DÉJÀ EN PLEINE SANTÉ";
        return "SOIGNER DOLL +" + Mathf.CeilToInt(actualHeal) + " PV — " + dollHealCost + " CHAIR (dispo : " + flesh + ")";
    }

    private void HealDoll()
    {
        DollHealth hp = FindAnyObjectByType<DollHealth>();
        if (hp == null || hp.IsDead() || hp.GetCurrentHealth() >= hp.GetMaxHealth() - 0.01f)
        {
            RefreshCurrentTab();
            return;
        }

        if (FleshManager.Instance == null || FleshManager.Instance.GetFlesh() < dollHealCost)
        {
            RefreshCurrentTab();
            return;
        }

        if (FleshManager.Instance.RemoveFlesh(dollHealCost))
        {
            hp.Heal(dollHealAmount);
            if (SaveManager.Instance != null && SaveManager.Instance.HasSave) SaveManager.Instance.SaveGame();
        }
        RefreshCurrentTab();
    }

    private void BuyDollDamage() { if (UpgradeManager.Instance != null) UpgradeManager.Instance.BuyDollDamage(); RefreshCurrentTab(); }
    private void BuyDollHealth() { if (UpgradeManager.Instance != null) UpgradeManager.Instance.BuyDollHealth(); RefreshCurrentTab(); }
    private void BuyServantDamage() { if (UpgradeManager.Instance != null) UpgradeManager.Instance.BuyServantDamage(); RefreshCurrentTab(); }
    private void BuyServantHealth() { if (UpgradeManager.Instance != null) UpgradeManager.Instance.BuyServantHealth(); RefreshCurrentTab(); }
    private void BuyServantCapacity() { if (UpgradeManager.Instance != null) UpgradeManager.Instance.BuyServantCapacity(); RefreshCurrentTab(); }

    private void ShowServantsTab()
    {
        if (contentText == null) return;
        int flesh = FleshManager.Instance != null ? FleshManager.Instance.GetFlesh() : 0;
        if (cathedralCore == null) cathedralCore = FindAnyObjectByType<CathedralCore>();
        int axeBodyCost = cathedralCore != null ? cathedralCore.GetAxeBodyCost() : 10;
        int shovelBodyCost = cathedralCore != null ? cathedralCore.GetRangeBodyCost() : 10;
        int umbrellaBodyCost = cathedralCore != null ? cathedralCore.GetHealBodyCost() : 10;

        contentText.text = "ATELIER DES SERVITEURS\n\n" +
            "Fabrique un corps inerte dans l'onglet CRAFT :\n" +
            "AXE : " + axeBodyCost + " matériaux Axe • SHOVEL : " + shovelBodyCost +
            " matériaux Shovel • UMBRELLA : " + umbrellaBodyCost + " matériaux Umbrella.\n" +
            "Nourris ensuite le corps avec de la chair (G) pour recruter le serviteur.\n\n" +
            "CORBEAU : " + (crowUnlocked ? "DÉBLOQUÉ" : "VERROUILLÉ") + "\n" +
            "Coût de déblocage : " + crowUnlockCost + " chair\n" +
            "Chair disponible : " + flesh;
    }

    private void UnlockCrow()
    {
        if (crowUnlocked || FleshManager.Instance == null)
            return;

        if (FleshManager.Instance.GetFlesh() < crowUnlockCost)
        {
            RefreshCurrentTab();
            return;
        }

        FleshManager.Instance.RemoveFlesh(crowUnlockCost);
        crowUnlocked = true;
        SaveMenuProgress();

        Debug.Log("Plan du corbeau débloqué.");

        RefreshCurrentTab();
    }

    private void OnDisable()
    {
        DestroyInteractionRangeVisual();
        if (activeInstance != this) return;
        PickupPrompt.HideHintFor(this);
        if (IsOpen) CloseMenu();
        else SetVisible(false);
        SetTabPanelsVisible(currentTab, false);
    }

    private void OnDestroy()
    {
        DestroyInteractionRangeVisual();
        bool wasActiveInstance = activeInstance == this;
        PickupPrompt.HideHintFor(this);
        IsOpen = wasActiveInstance ? false : IsOpen;

        foreach (KeyValuePair<Button, UnityAction> entry in customButtonListeners)
            if (entry.Key != null) entry.Key.onClick.RemoveListener(entry.Value);
        customButtonListeners.Clear();
        alreadyWiredButtons.Clear();

        // The UI belongs to the prefab/scene. Never destroy panels or buttons from this script.
        if (wasActiveInstance && customMenuPanel != null && mainPanelCanvasGroup != null)
        {
            mainPanelCanvasGroup.alpha = 0f;
            mainPanelCanvasGroup.interactable = false;
            mainPanelCanvasGroup.blocksRaycasts = false;
        }
        if (wasActiveInstance) activeInstance = null;
        if (wasActiveInstance && Application.isPlaying)
        {
            MenuInputController.RefreshTimeScalePolicy();
            MenuInputController.RefreshCursorPolicy();
        }
    }
}
