using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Project.CharacterCreator
{
    /// <summary>Optional TMP label that displays the value of a UGUI Slider.</summary>
    [DisallowMultipleComponent]
    public sealed class CharacterCreatorSliderValueLabel : MonoBehaviour
    {
        [SerializeField] private Slider sourceSlider;
        [SerializeField] private TMP_Text targetText;
        [SerializeField] private string prefix;
        [SerializeField] private string suffix;
        [SerializeField] private string numberFormat = "0";

        private void OnEnable()
        {
            if (sourceSlider != null)
            {
                sourceSlider.onValueChanged.RemoveListener(UpdateLabel);
                sourceSlider.onValueChanged.AddListener(UpdateLabel);
                UpdateLabel(sourceSlider.value);
            }
        }

        private void OnDisable()
        {
            if (sourceSlider != null) sourceSlider.onValueChanged.RemoveListener(UpdateLabel);
        }

        public void UpdateLabel(float value)
        {
            if (targetText == null) return;
            targetText.text = (prefix ?? string.Empty) + value.ToString(numberFormat) + (suffix ?? string.Empty);
        }
    }
}
