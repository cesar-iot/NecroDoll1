using UnityEngine;

namespace Project.CharacterCreator
{
    /// <summary>Attach to the gameplay Princess root and assign the same appearance controller/configuration.</summary>
    [DisallowMultipleComponent]
    public sealed class CharacterAppearanceRuntimeLoader : MonoBehaviour
    {
        [SerializeField] private CharacterCreatorController appearanceController;
        [SerializeField] private bool loadOnStart = true;

        private void Start()
        {
            if (loadOnStart)
                LoadAppearance();
        }

        public void LoadAppearance()
        {
            if (appearanceController == null)
                appearanceController = GetComponent<CharacterCreatorController>();

            if (appearanceController == null)
            {
                Debug.LogWarning("[Character Creator] CharacterCreatorController manquant sur le personnage.", this);
                return;
            }

            appearanceController.LoadSavedAppearance();
        }
    }
}
