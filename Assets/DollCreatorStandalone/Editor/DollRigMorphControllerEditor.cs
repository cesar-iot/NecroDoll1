#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using Project.DollCreatorStandalone;

namespace Project.DollCreatorStandalone.Editor
{
    [CustomEditor(typeof(DollRigMorphController))]
    public sealed class DollRigMorphControllerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space(10f);
            DollRigMorphController controller = (DollRigMorphController)target;

            EditorGUILayout.LabelField("Outils Doll Rig", EditorStyles.boldLabel);
            if (GUILayout.Button("Adapter à la nouvelle nomenclature du rig (conserver les valeurs)"))
            {
                Undo.RecordObject(controller, "Adapt Doll Rig To New Naming");
                controller.ConfigureAutoRigProDollProfile(true);
                EditorUtility.SetDirty(controller);
            }

            if (GUILayout.Button("Valider les bones et afficher le rapport"))
            {
                controller.InitializeRig();
                Debug.Log(controller.GetRigReport(), controller);
            }

            if (GUILayout.Button("Recapturer la pose neutre"))
            {
                Undo.RecordObject(controller, "Capture Doll Neutral Rig Pose");
                controller.CaptureNeutralPose();
                EditorUtility.SetDirty(controller);
            }

            if (GUILayout.Button("Réinitialiser les sliders"))
            {
                Undo.RecordObject(controller, "Reset Doll Rig Sliders");
                controller.ResetToDefaults();
                EditorUtility.SetDirty(controller);
            }

            EditorGUILayout.HelpBox("Longueurs des cuisses, mollets, bras et avant-bras : le script ajuste chaque segment selon l'axe déduit de l'os enfant. Il ne pousse plus directement le coude, le poignet ou la cheville. Les deux pieds sont ensuite verrouillés à leur hauteur de référence ; root compense pour faire monter/descendre le bassin et le buste.", MessageType.Info);
            EditorGUILayout.HelpBox("Le slider Poids général reste supprimé. Les volumes abdomen/poitrine ciblent cc_doll_abdomen et cc_doll_chest, bones auxiliaires à créer et pondérer dans Blender : ils ne scaleront ainsi ni les épaules, ni le cou, ni la tête.", MessageType.None);
            EditorGUILayout.HelpBox("Bones attendus par le profil : eye_l/r, eyelid_upper/lower_l/r, jaw_l/r, eyebrow_l/r, ear_l/r, eye_corner_in_r et eye_corner_out_r, nose/nose_tip, lip_upper/lower_l/r, mouth_corner_l/r, cheek_l/r, chin et forehead. Les bones absents ou sans poids de skin ne déformeront pas le mesh ; le rapport liste leur présence et leur usage par les SkinnedMeshRenderer. Aucun os, mesh ou texture n'est créé automatiquement.", MessageType.Warning);
        }
    }
}
#endif
