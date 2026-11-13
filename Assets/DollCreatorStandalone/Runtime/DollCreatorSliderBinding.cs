using UnityEngine;
using UnityEngine.UI;

namespace Project.DollCreatorStandalone
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Slider))]
    public sealed class DollCreatorSliderBinding : MonoBehaviour
    {
        public DollRigMorphController controller;
        public string parameterId;
        public Text valueLabel;
        public Text availabilityLabel;

        private Slider slider;
        private bool listenerRegistered;

        private void Awake()
        {
            slider = GetComponent<Slider>();
        }

        private void OnEnable()
        {
            CacheSlider();
            RegisterListener();
            RefreshFromController();
        }

        private void OnDisable()
        {
            UnregisterListener();
        }

        /// <summary>
        /// Rebinds a cloned UI row to a new rig parameter. This is intentionally explicit:
        /// a freshly-instantiated row can receive OnEnable before its parameter ID is changed.
        /// Removing then re-adding the callback prevents the cloned template from retaining
        /// a listener to its original parameter.
        /// </summary>
        public void Bind(DollRigMorphController newController, string newParameterId)
        {
            UnregisterListener();
            controller = newController;
            parameterId = newParameterId;
            CacheSlider();
            RegisterListener();
            RefreshFromController();
        }

        private void CacheSlider()
        {
            if (slider == null) slider = GetComponent<Slider>();
        }

        private void RegisterListener()
        {
            CacheSlider();
            if (slider == null || controller == null || string.IsNullOrEmpty(parameterId)) return;
            slider.onValueChanged.RemoveListener(OnValueChanged);
            slider.onValueChanged.AddListener(OnValueChanged);
            listenerRegistered = true;
        }

        private void UnregisterListener()
        {
            if (slider != null && listenerRegistered) slider.onValueChanged.RemoveListener(OnValueChanged);
            listenerRegistered = false;
        }

        public void RefreshFromController()
        {
            CacheSlider();
            if (slider == null || controller == null || string.IsNullOrEmpty(parameterId)) return;
            if (isActiveAndEnabled && !listenerRegistered) RegisterListener();

            float current;
            if (controller.TryGetParameterValue(parameterId, out current))
                slider.SetValueWithoutNotify(current);

            string reason = controller.GetParameterAvailabilityMessage(parameterId);
            bool available = string.IsNullOrEmpty(reason);
            slider.interactable = available;
            if (availabilityLabel != null)
                availabilityLabel.text = available ? string.Empty : reason;
            UpdateValueLabel(slider.value);
        }

        private void OnValueChanged(float value)
        {
            if (controller != null) controller.SetParameterValue(parameterId, value);
            UpdateValueLabel(value);
        }

        private void UpdateValueLabel(float value)
        {
            if (valueLabel != null) valueLabel.text = Mathf.RoundToInt(value).ToString();
        }
    }
}
