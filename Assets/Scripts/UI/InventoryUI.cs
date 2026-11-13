
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;
using UnityEngine.UI;

public class InventoryUI : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    [Header("PANEL")]
    [SerializeField] private GameObject inventoryPanel;

    [Header("TEXTS")]
    [SerializeField] private TMP_Text inventoryContents;
    [SerializeField] private TMP_Text fleshText;
    [Header("STARTUP / OWNERSHIP")]
    [SerializeField] private bool openOnStart = false;
    [Tooltip("Keep InventoryUI on an always-active manager/Canvas, not on InventoryPanel itself.")]
    [SerializeField] private CanvasGroup panelCanvasGroup;

    private void Awake()
    {
        ResolveScenePanelAndTexts();
    }

    private void Start()
    {
        IsOpen = openOnStart;
        ResolveScenePanelAndTexts();
        SetInventoryVisible(openOnStart);
        MenuInputController.EnsureExistsForMenus();
        RefreshInventory();
        if (inventoryPanel == null)
            Debug.LogError("InventoryUI : assigne le panneau existant Canvas/InventoryPanel dans l'Inspector. Aucun menu d'inventaire de remplacement ne sera créé.", this);
    }

    private void ResolveScenePanelAndTexts()
    {
        if (inventoryPanel == null)
        {
            Transform node = transform;
            while (node != null)
            {
                Transform candidate = node.Find("InventoryPanel");
                if (candidate != null) { inventoryPanel = candidate.gameObject; break; }
                node = node.parent;
            }
            if (inventoryPanel == null)
            {
                GameObject[] roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
                foreach (GameObject root in roots)
                {
                    Transform[] children = root.GetComponentsInChildren<Transform>(true);
                    foreach (Transform child in children)
                    {
                        if (string.Equals(child.name, "InventoryPanel", System.StringComparison.OrdinalIgnoreCase))
                        { inventoryPanel = child.gameObject; break; }
                    }
                    if (inventoryPanel != null) break;
                }
            }
        }

        if (inventoryPanel != null)
        {
            if (panelCanvasGroup == null) panelCanvasGroup = inventoryPanel.GetComponent<CanvasGroup>();
            if (panelCanvasGroup == null) panelCanvasGroup = inventoryPanel.AddComponent<CanvasGroup>();
        }

        Transform panelRoot = inventoryPanel != null ? inventoryPanel.transform : transform;
        if (inventoryContents == null) inventoryContents = FindText(panelRoot, "inventorycontents", "material", "inventory");
        if (fleshText == null) fleshText = FindText(panelRoot, "flesh", "chair");
    }

    private TMP_Text FindText(Transform root, params string[] keywords)
    {
        if (root == null) return null;
        TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
        foreach (TMP_Text text in texts)
        {
            string lower = text.name.ToLowerInvariant();
            foreach (string keyword in keywords)
                if (lower.Contains(keyword.ToLowerInvariant())) return text;
        }
        return null;
    }

    private void SetInventoryVisible(bool visible)
    {
        if (inventoryPanel == null) return;
        UIPanelVisibility.SetVisible(inventoryPanel, ref panelCanvasGroup, visible);
        IsOpen = visible;
    }

    private void Update()
    {
        if (IsOpen)
            RefreshInventory();

        if (Keyboard.current == null)
            return;

        if (IsOpen && GameInputBindings.WasPausePressedThisFrame())
        {
            CloseInventory();
            MenuInputController.MarkEscapeConsumedThisFrame();
            return;
        }

        if (!GameInputBindings.WasPressedThisFrame(GameplayAction.Inventory))
            return;

        if (PauseManager.IsPaused || CathedralMenuUI.IsOpen || BedSleepInteraction.IsMenuOpen || CoffinResourceInvestment.IsMenuOpen || ServantSystem.IsCommandMode || WorldMapOverlay.IsOpen || GameOverManager.IsGameOver)
            return;

        if (inventoryPanel == null)
            return;

        bool open = !IsOpen;
        SetInventoryVisible(open);
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
        if (open) RefreshInventory();
    }

    private void RefreshInventory()
    {
        InventoryManager inventory = InventoryManager.Instance;
        FleshManager flesh = FleshManager.Instance;

        if (inventoryContents != null)
        {
            if (inventory == null)
            {
                inventoryContents.text = "Inventaire indisponible";
            }
            else
            {
                inventoryContents.text =
                    "Matériaux\n\n" +
                    "Axe : " + inventory.GetAxeMaterial() + "\n" +
                    "Shovel : " + inventory.GetShovelMaterial() + "\n" +
                    "Umbrella : " + inventory.GetUmbrellaMaterial();
            }
        }

        if (fleshText != null)
        {
            int amount = flesh != null ? flesh.GetFlesh() : 0;
            fleshText.text = "Chair : " + amount;
        }
    }

    private void CloseInventory()
    {
        SetInventoryVisible(false);
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }

    private void OnDisable()
    {
        if (inventoryPanel != null) UIPanelVisibility.SetVisible(inventoryPanel, ref panelCanvasGroup, false);
        IsOpen = false;
        MenuInputController.RefreshTimeScalePolicy();
        MenuInputController.RefreshCursorPolicy();
    }
}
