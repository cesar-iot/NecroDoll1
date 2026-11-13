
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public class StartPlayTimeHover : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private GameObject tooltipObject;
    [SerializeField] private TMP_Text tooltipText;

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

        tooltipText.text = PlayTimeManager.Instance.GetFormattedPlayTime();
        tooltipObject.SetActive(true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (tooltipObject != null)
            tooltipObject.SetActive(false);
    }
}
