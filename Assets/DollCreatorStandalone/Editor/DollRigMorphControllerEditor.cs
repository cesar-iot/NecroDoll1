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
            if (GUILayout.Button("Adapter au rig Auto-Rig Pro (conserver les valeurs)"))
            {
                Undo.RecordObject(controller, "Adapt Doll Rig To Auto-Rig Pro");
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

            EditorGUILayout.HelpBox("Longueurs des cuisses, mollets, bras et avant-bras : le script scale le bone stretch sur l'axe longitudinal déduit de son bone enfant. Il ne pousse plus directement le coude, le poignet ou la cheville. Les deux chevilles sont ensuite verrouillées à leur hauteur de référence ; root.x compense pour faire monter/descendre le bassin et le buste.", MessageType.Info);
            EditorGUILayout.HelpBox("Le slider Poids général reste supprimé. Les volumes abdomen/poitrine ciblent cc_doll_abdomen et cc_doll_chest, bones auxiliaires à créer et pondérer dans Blender : ils ne scaleront ainsi ni les épaules, ni le cou, ni la tête.", MessageType.None);
            EditorGUILayout.HelpBox("Bones faciaux présents dans ce FBX : c_eye_offset.l/r, eyelid_top/bot.l/r, c_jawbone.x, c_eyebrow_full.l/r, c_ear_01/02.l/r. Aucun bone de déformation nose/lips/mouth n'a été exporté. Vérifie Facial et Mouth dans Auto-Rig Pro puis Game Engine Export > Humanoid > Full Facial. Le rapport liste les bones faciaux réellement détectés. Aucun os, mesh ou texture n'est créé automatiquement.", MessageType.Warning);
        }
    }
}
#endif
