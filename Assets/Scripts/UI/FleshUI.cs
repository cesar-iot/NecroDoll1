using UnityEngine;
using TMPro;

public class FleshUI : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private TMP_Text fleshText;

    private void Start()
    {
        UpdateText();
    }

    private void Update()
    {
        UpdateText();
    }

    private void UpdateText()
    {
        if (FleshManager.Instance == null)
            return;

        if (fleshText == null)
            return;

        int flesh =
            FleshManager.Instance.GetFlesh();

        fleshText.text =
            " Flesh Collected: " + flesh;
    }
}
