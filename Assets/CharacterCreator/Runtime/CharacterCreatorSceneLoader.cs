using UnityEngine;
using UnityEngine.SceneManagement;

namespace Project.CharacterCreator
{
    /// <summary>Optional helper to connect CharacterCreatorController.onAppearanceConfirmed to a scene transition.</summary>
    public sealed class CharacterCreatorSceneLoader : MonoBehaviour
    {
        [SerializeField] private string sceneName;

        public void LoadScene()
        {
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                Debug.LogWarning("[Character Creator] Aucun nom de scène renseigné.", this);
                return;
            }

            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError("[Character Creator] La scène '" + sceneName + "' n'est pas dans les Build Settings.", this);
                return;
            }

            SceneManager.LoadScene(sceneName);
        }
    }
}
