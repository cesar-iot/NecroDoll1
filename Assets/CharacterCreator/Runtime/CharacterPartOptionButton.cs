using UnityEngine;
using UnityEngine.UI;

namespace Project.CharacterCreator
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public sealed class CharacterPartOptionButton : MonoBehaviour
    {
        [SerializeField] private CharacterCreatorController controller;
        [SerializeField] private Button button;
        [SerializeField] private string slotId;
        [SerializeField] private string optionId;
        [SerializeField] private GameObject selectedIndicator;

        private void Reset()
        {
            button = GetComponent<Button>();
        }

        private void OnEnable()
        {
            if (button == null) button = GetComponent<Button>();
            if (button != null)
            {
                button.onClick.RemoveListener(SelectOption);
                button.onClick.AddListener(SelectOption);
            }
            if (controller != null) controller.PartChanged += OnPartChanged;
            RefreshSelectedIndicator();
        }

        private void Start()
        {
            // Refresh after all scene objects have completed Awake/initialization.
            RefreshSelectedIndicator();
        }

        private void OnDisable()
        {
            if (button != null) button.onClick.RemoveListener(SelectOption);
            if (controller != null) controller.PartChanged -= OnPartChanged;
        }

        private void OnPartChanged(string changedSlotId, string changedOptionId)
        {
            if (string.Equals(changedSlotId, slotId, System.StringComparison.Ordinal))
                RefreshSelectedIndicator();
        }

        public void SelectOption()
        {
            if (controller == null) return;
            if (controller.SetPart(slotId, optionId))
                RefreshSelectedIndicator();
        }

        public void RefreshSelectedIndicator()
        {
            if (selectedIndicator != null && controller != null)
                selectedIndicator.SetActive(controller.IsPartSelected(slotId, optionId));
        }
    }
}
