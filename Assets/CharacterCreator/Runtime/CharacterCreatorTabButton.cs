using UnityEngine;
using UnityEngine.UI;

namespace Project.CharacterCreator
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public sealed class CharacterCreatorTabButton : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private GameObject[] panelsToShow;
        [SerializeField] private GameObject[] panelsToHide;

        private void Reset()
        {
            button = GetComponent<Button>();
        }

        private void OnEnable()
        {
            if (button == null) button = GetComponent<Button>();
            if (button != null)
            {
                button.onClick.RemoveListener(ShowTab);
                button.onClick.AddListener(ShowTab);
            }
        }

        private void OnDisable()
        {
            if (button != null) button.onClick.RemoveListener(ShowTab);
        }

        public void ShowTab()
        {
            if (panelsToHide != null)
            {
                for (int i = 0; i < panelsToHide.Length; i++)
                    if (panelsToHide[i] != null) panelsToHide[i].SetActive(false);
            }
            if (panelsToShow != null)
            {
                for (int i = 0; i < panelsToShow.Length; i++)
                    if (panelsToShow[i] != null) panelsToShow[i].SetActive(true);
            }
        }
    }
}
