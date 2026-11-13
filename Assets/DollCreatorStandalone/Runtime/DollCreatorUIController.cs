using UnityEngine;
using UnityEngine.UI;

namespace Project.DollCreatorStandalone
{
    public sealed class DollCreatorUIController : MonoBehaviour
    {
        public DollRigMorphController rigController;
        public GameObject bodyPanel;
        public GameObject facePanel;
        public Text statusText;
        public DollCreatorOrbitCamera orbitCamera;

        public void ShowBody()
        {
            if (bodyPanel != null) bodyPanel.SetActive(true);
            if (facePanel != null) facePanel.SetActive(false);
        }

        public void ShowFace()
        {
            if (bodyPanel != null) bodyPanel.SetActive(false);
            if (facePanel != null) facePanel.SetActive(true);
            RefreshStatus();
        }

        public void ResetAll()
        {
            if (rigController != null) rigController.ResetToDefaults();
            if (orbitCamera != null) orbitCamera.ResetView();
            RefreshAllSliderWidgets();
            RefreshStatus("Morphologie réinitialisée.");
        }

        public void ConfirmAndSave()
        {
            if (rigController == null)
            {
                RefreshStatus("Erreur : contrôleur Doll manquant.");
                return;
            }

            try
            {
                rigController.SaveAppearance();
                RefreshStatus("Apparence validée et sauvegardée.\n" + rigController.LastSavedPath);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception, this);
                RefreshStatus("Échec de sauvegarde : " + exception.Message);
            }
        }

        private void RefreshAllSliderWidgets()
        {
            RefreshPanelSliders(bodyPanel);
            RefreshPanelSliders(facePanel);
        }

        private void RefreshPanelSliders(GameObject panel)
        {
            if (panel == null) return;
            DollCreatorSliderBinding[] bindings = panel.GetComponentsInChildren<DollCreatorSliderBinding>(true);
            for (int i = 0; i < bindings.Length; i++)
                if (bindings[i] != null) bindings[i].RefreshFromController();
        }

        public void RefreshStatus(string message = null)
        {
            if (statusText == null) return;
            if (!string.IsNullOrEmpty(message))
            {
                statusText.text = message;
                return;
            }

            statusText.text = rigController == null
                ? "Doll Rig : contrôleur non assigné"
                : "Doll Rig : prêt. Les contrôles du visage s'activent lorsque les bones DEF_* existent dans le FBX.";
        }
    }
}
