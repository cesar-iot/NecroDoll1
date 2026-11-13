using UnityEngine;
using UnityEngine.UI;

namespace Project.CharacterCreator
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public sealed class CharacterCreatorConfirmButton : MonoBehaviour
    {
        [SerializeField] private CharacterCreatorController controller;
        [SerializeField] private Button button;

        private void Reset()
        {
            button = GetComponent<Button>();
        }

        private void OnEnable()
        {
            if (button == null) button = GetComponent<Button>();
            if (button != null)
            {
                button.onClick.RemoveListener(Confirm);
                button.onClick.AddListener(Confirm);
            }
        }

        private void OnDisable()
        {
            if (button != null) button.onClick.RemoveListener(Confirm);
        }

        public void Confirm()
        {
            if (controller != null) controller.ConfirmAndSave();
            else Debug.LogWarning("[Character Creator UI] Aucun CharacterCreatorController assigné.", this);
        }
    }
}
