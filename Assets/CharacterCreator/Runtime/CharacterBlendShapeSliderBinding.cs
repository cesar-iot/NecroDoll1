using UnityEngine;
using UnityEngine.UI;

namespace Project.CharacterCreator
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Slider))]
    public sealed class CharacterBlendShapeSliderBinding : MonoBehaviour
    {
        [SerializeField] private CharacterCreatorController controller;
        [SerializeField] private Slider slider;
        [SerializeField] private string blendShapeId;
        [SerializeField] private bool initializeSliderFromCharacter = true;

        private void Reset()
        {
            slider = GetComponent<Slider>();
        }

        private void OnEnable()
        {
            if (slider == null) slider = GetComponent<Slider>();
            if (slider == null || controller == null) return;

            CharacterCreatorController.BlendShapeControl control;
            if (!controller.TryGetBlendShapeControl(blendShapeId, out control))
            {
                Debug.LogWarning("[Character Creator UI] BlendShape ID introuvable : " + blendShapeId, this);
                return;
            }

            slider.minValue = control.minValue;
            slider.maxValue = control.maxValue;
            slider.onValueChanged.RemoveListener(OnSliderChanged);
            slider.onValueChanged.AddListener(OnSliderChanged);

            if (initializeSliderFromCharacter)
                slider.SetValueWithoutNotify(controller.GetBlendShapeValue(blendShapeId));
        }

        private void OnDisable()
        {
            if (slider != null) slider.onValueChanged.RemoveListener(OnSliderChanged);
        }

        private void OnSliderChanged(float value)
        {
            if (controller != null) controller.SetBlendShape(blendShapeId, value);
        }
    }
}
