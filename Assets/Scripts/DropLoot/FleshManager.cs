using UnityEngine;

public class FleshManager : MonoBehaviour
{
    public static FleshManager Instance { get; private set; }

    [Header("FLESH")]
    [SerializeField, Min(0)] private int startingFlesh = 0;

    private int currentFlesh;
    private bool initialized;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        currentFlesh = Mathf.Max(0, startingFlesh);
    }

    private void Start()
    {
        // SaveManager is persistent from the menu in the normal game flow.
        if (SaveManager.Instance != null &&
            SaveManager.Instance.HasSave &&
            SaveManager.Instance.CurrentSave != null &&
            SaveManager.Instance.CurrentSave.hasFleshState)
        {
            currentFlesh = Mathf.Max(0, SaveManager.Instance.CurrentSave.flesh);
        }

        initialized = true;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void AddFlesh(int amount)
    {
        if (amount <= 0)
            return;

        currentFlesh += amount;
        UpdateSave();
        Debug.Log("Chair +" + amount + " | Total : " + currentFlesh);
    }

    /// <summary>Used by transactional systems that save all resource changes together.</summary>
    public void AddFleshWithoutImmediateSave(int amount)
    {
        if (amount > 0) currentFlesh += amount;
    }

    public bool RemoveFlesh(int amount) => RemoveFleshInternal(amount, true);

    /// <summary>Use for multi-object transactions which perform one authoritative save after completion.</summary>
    public bool RemoveFleshWithoutImmediateSave(int amount) => RemoveFleshInternal(amount, false);

    private bool RemoveFleshInternal(int amount, bool saveImmediately)
    {
        if (amount < 0) return false;
        if (amount == 0) return true;
        if (currentFlesh < amount)
        {
            Debug.Log("Pas assez de chair !");
            return false;
        }

        currentFlesh -= amount;
        if (saveImmediately) UpdateSave();
        Debug.Log("Chair -" + amount + " | Total : " + currentFlesh);
        return true;
    }

    public int GetFlesh()
    {
        return currentFlesh;
    }

    private void UpdateSave()
    {
        if (!initialized)
            return;

        if (SaveManager.Instance == null ||
            SaveManager.Instance.CurrentSave == null)
            return;

        SaveManager.Instance.CurrentSave.flesh = currentFlesh;
        SaveManager.Instance.CurrentSave.hasFleshState = true;
        SaveManager.Instance.RequestSave();
    }
}
