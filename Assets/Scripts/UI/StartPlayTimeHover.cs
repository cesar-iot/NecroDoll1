
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public class StartPlayTimeHover : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private GameObject tooltipObject;
    [SerializeField] private TMP_Text tooltipText;

    private void Awake()
    {
        // The tooltip is display-only; it must not intercept the pointer and
        // immediately trigger OnPointerExit on the hover target underneath.
        if (tooltipText != null)
            tooltipText.raycastTarget = false;

        if (tooltipObject != null)
            tooltipObject.SetActive(false);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (tooltipObject == null)
        {
            Debug.LogError("Tooltip Object n'est pas assigne !");
            return;
        }

        if (tooltipText == null)
        {
            Debug.LogError("Tooltip Text n'est pas assigne !");
            return;
        }

        if (PlayTimeManager.Instance == null)
        {
            Debug.LogError("PlayTimeManager est introuvable !");
            return;
        }

        int day = 1;
        if (SaveManager.Instance != null && SaveManager.Instance.CurrentSave != null)
        {
            SaveData save = SaveManager.Instance.CurrentSave;
            if (save.hasWorldDayCount)
                day = Mathf.Max(1, save.worldDayCount);
        }

        tooltipText.text = $"Day {day:00} - {PlayTimeManager.Instance.GetFormattedPlayTime()}";
        tooltipObject.SetActive(true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (tooltipObject != null)
            tooltipObject.SetActive(false);
    }
}
