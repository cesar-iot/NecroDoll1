using UnityEngine;
using UnityEngine.UI;

namespace Project.CharacterCreator
{
    /// <summary>Optional UGUI button that retargets a shared color wheel to a channel.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public sealed class CharacterColorChannelButton : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private CharacterColorWheelUI targetWheel;
        [SerializeField] private string colorChannelId;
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
                button.onClick.RemoveListener(SelectChannel);
                button.onClick.AddListener(SelectChannel);
            }

            if (targetWheel != null) targetWheel.ColorChannelChanged += OnColorChannelChanged;
            RefreshSelectedIndicator();
        }

        private void Start()
        {
            RefreshSelectedIndicator();
        }

        private void OnDisable()
        {
            if (button != null) button.onClick.RemoveListener(SelectChannel);
            if (targetWheel != null) targetWheel.ColorChannelChanged -= OnColorChannelChanged;
        }

        public void SelectChannel()
        {
            if (targetWheel == null || string.IsNullOrWhiteSpace(colorChannelId)) return;
            targetWheel.SetColorChannelId(colorChannelId);
            RefreshSelectedIndicator();
        }

        private void OnColorChannelChanged(string changedId)
        {
            RefreshSelectedIndicator();
        }

        private void RefreshSelectedIndicator()
        {
            if (selectedIndicator != null)
                selectedIndicator.SetActive(targetWheel != null && targetWheel.ColorChannelId == colorChannelId);
        }
    }
}
