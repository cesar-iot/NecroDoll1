using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Project.DollCreatorStandalone
{
    public enum DollFaceRegion
    {
        None,
        Eyes,
        UpperEyelids,
        LowerEyelids,
        Forehead,
        Nose,
        Mouth,
        Chin
    }

    [Serializable]
    public sealed class DollRigBoneTarget
    {
        [Tooltip("Bone cible. Selon le mode, il peut être une articulation déplacée ou le bone du segment qui sera scalé dans son axe longitudinal.")]
        public string boneName;

        [Tooltip("Bone du segment précédent. boneName doit être son enfant direct. Vide uniquement pour les réglages de scale ou pour conserver une ancienne configuration.")]
        public string segmentBoneName;

        [Tooltip("Décalage local ajouté à la pose neutre quand le slider est à 0.")]
        public Vector3 positionOffsetAtMin;

        [Tooltip("Décalage local ajouté à la pose neutre quand le slider est à 100.")]
        public Vector3 positionOffsetAtMax;

        [Tooltip("Multiplicateur de scale local quand le slider est à 0. Laisser (1,1,1) pour ne pas changer le scale.")]
        public Vector3 scaleMultiplierAtMin = Vector3.one;

        [Tooltip("Multiplicateur de scale local quand le slider est à 100. Laisser (1,1,1) pour ne pas changer le scale.")]
        public Vector3 scaleMultiplierAtMax = Vector3.one;

        [Tooltip("Région faciale utilisée par les limites anatomiques. Les bones faciaux ciblés sont rattachés à head selon la hiérarchie attendue.")]
        public DollFaceRegion faceRegion = DollFaceRegion.None;

        [Tooltip("Allonge/raccourcit ce bone le long de son axe réel, déduit de la position locale du bone enfant. Plus propre qu'un déplacement artificiel du joint.")]
        public bool useSegmentLengthScale;
        [Tooltip("Bone enfant direct qui définit l'axe longitudinal du segment.")]
        public string segmentEndBoneName;
        [Tooltip("Facteur de longueur au minimum du slider. 1 = longueur importée.")]
        public float segmentLengthMultiplierAtMin = 1f;
        [Tooltip("Facteur de longueur au maximum du slider. 1 = longueur importée.")]
        public float segmentLengthMultiplierAtMax = 1f;
    }

    [Serializable]
    public sealed class DollRigMorphParameter
    {
        public string id;
        public string label;
        public string category;
        [Range(0f, 100f)] public float value = 50f;
        [Range(0f, 100f)] public float defaultValue = 50f;
        public List<DollRigBoneTarget> targets = new List<DollRigBoneTarget>();
    }

    [Serializable]
    public sealed class DollSavedRigValue
    {
        public string id;
        public float value;
    }

    [Serializable]
    public sealed class DollRigAppearanceSave
    {
        public string schemaVersion = "1";
        public string characterId = "Doll";
        public string savedUtc;
        public List<DollSavedRigValue> rigValues = new List<DollSavedRigValue>();
    }

    /// <summary>
    /// Shared skeletal morph engine for the single Doll prefab in both Character Creator and gameplay.
    /// DollCreatorManager owns the UI, wardrobe and appearance snapshots; this component applies rig changes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DollRigMorphController : MonoBehaviour
    {
        [Header("Character")]
        [SerializeField] private Transform dollRoot;
        [SerializeField] private bool logMissingBones = true;
        [SerializeField, HideInInspector] private int rigProfileVersion;

        [Header("Face constraints")]
        [SerializeField] private string faceRootBoneName = "head";
        [SerializeField] private bool enforceFaceLandmarkOrder = true;
        [SerializeField, Min(0f)] private float faceLandmarkGap = 0.00001f;

        [Header("Pieds au sol / compensation de hauteur")]
        [Tooltip("Quand les jambes changent de longueur, root compense la hauteur du bassin/torse puis les chevilles sont verrouillées à leur hauteur monde de référence. L'échelle des pieds reste indépendante.")]
        [SerializeField] private bool keepFeetAtReferenceHeight = true;
        [SerializeField] private string rootMotionBoneName = "root";
        [SerializeField] private string leftFootBoneName = "feet_l";
        [SerializeField] private string rightFootBoneName = "feet_r";

        [Header("Rig parameters")]
        [SerializeField] private List<DollRigMorphParameter> parameters = new List<DollRigMorphParameter>();

        [Header("Optional legacy standalone save API")]
        [SerializeField] private string saveFolderName = "DollCreatorStandalone";
        [SerializeField] private string saveFileName = "doll_rig_appearance_v1.json";

        [NonSerialized] private readonly Dictionary<string, DollRigMorphParameter> parameterById = new Dictionary<string, DollRigMorphParameter>(StringComparer.Ordinal);
        [NonSerialized] private readonly Dictionary<string, Transform> boneByName = new Dictionary<string, Transform>(StringComparer.Ordinal);
        [NonSerialized] private readonly HashSet<string> ambiguousBoneNames = new HashSet<string>(StringComparer.Ordinal);
        [NonSerialized] private readonly Dictionary<Transform, Vector3> neutralPositions = new Dictionary<Transform, Vector3>();
        [NonSerialized] private readonly Dictionary<Transform, Vector3> neutralScales = new Dictionary<Transform, Vector3>();
        [NonSerialized] private readonly Dictionary<Transform, DollFaceRegion> faceRegionByTransform = new Dictionary<Transform, DollFaceRegion>();
        [NonSerialized] private Transform rootMotionBone;
        [NonSerialized] private Transform leftFootAnchor;
        [NonSerialized] private Transform rightFootAnchor;
        [NonSerialized] private Transform headAnchor;
        [NonSerialized] private float neutralRigHeight;
        [NonSerialized] private float baseCharacterControllerHeight;
        [NonSerialized] private Vector3 baseCharacterControllerCenter;
        [NonSerialized] private bool hasCharacterControllerBaseline;
        [NonSerialized] private Vector3 neutralLeftFootWorldPosition;
        [NonSerialized] private Vector3 neutralRightFootWorldPosition;
        [NonSerialized] private bool hasFootReference;
        [NonSerialized] private bool initialized;

        public Transform DollRoot => dollRoot != null ? dollRoot : transform;
        public IReadOnlyList<DollRigMorphParameter> Parameters => parameters;
        public string LastSavedPath { get; private set; }

        private void Reset()
        {
            dollRoot = transform;
        }

        private const int CurrentRigProfileVersion = 10;

        private void Awake()
        {
            if (rigProfileVersion < CurrentRigProfileVersion)
                ConfigureAutoRigProDollProfile(true);
            else
            {
                InitializeRig();
                ApplyAllParameters();
            }
        }

        private void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(saveFolderName)) saveFolderName = "DollCreatorStandalone";
            if (string.IsNullOrWhiteSpace(saveFileName)) saveFileName = "doll_rig_appearance_v1.json";
            if (string.IsNullOrWhiteSpace(faceRootBoneName)) faceRootBoneName = "head";
            if (string.IsNullOrWhiteSpace(rootMotionBoneName)) rootMotionBoneName = "root";
            if (string.IsNullOrWhiteSpace(leftFootBoneName)) leftFootBoneName = "feet_l";
            if (string.IsNullOrWhiteSpace(rightFootBoneName)) rightFootBoneName = "feet_r";
            if (!IsFinite(faceLandmarkGap) || faceLandmarkGap < 0f) faceLandmarkGap = 0.00001f;

            if (parameters == null) return;
            for (int i = 0; i < parameters.Count; i++)
            {
                DollRigMorphParameter parameter = parameters[i];
                if (parameter == null) continue;
                if (!IsFinite(parameter.value)) parameter.value = 50f;
                if (!IsFinite(parameter.defaultValue)) parameter.defaultValue = 50f;
                parameter.value = Mathf.Clamp(parameter.value, 0f, 100f);
                parameter.defaultValue = Mathf.Clamp(parameter.defaultValue, 0f, 100f);
                if (parameter.targets == null) parameter.targets = new List<DollRigBoneTarget>();

                for (int j = 0; j < parameter.targets.Count; j++)
                {
                    DollRigBoneTarget target = parameter.targets[j];
                    if (target == null) continue;
                    if (!IsFinite(target.positionOffsetAtMin)) target.positionOffsetAtMin = Vector3.zero;
                    if (!IsFinite(target.positionOffsetAtMax)) target.positionOffsetAtMax = Vector3.zero;
                    if (!IsFinite(target.scaleMultiplierAtMin)) target.scaleMultiplierAtMin = Vector3.one;
                    if (!IsFinite(target.scaleMultiplierAtMax)) target.scaleMultiplierAtMax = Vector3.one;
                    target.scaleMultiplierAtMin = ClampScale(target.scaleMultiplierAtMin);
                    target.scaleMultiplierAtMax = ClampScale(target.scaleMultiplierAtMax);
                    if (!IsFinite(target.segmentLengthMultiplierAtMin)) target.segmentLengthMultiplierAtMin = 1f;
                    if (!IsFinite(target.segmentLengthMultiplierAtMax)) target.segmentLengthMultiplierAtMax = 1f;
                    target.segmentLengthMultiplierAtMin = Mathf.Clamp(target.segmentLengthMultiplierAtMin, 0.1f, 4f);
                    target.segmentLengthMultiplierAtMax = Mathf.Clamp(target.segmentLengthMultiplierAtMax, 0.1f, 4f);
                }
            }
        }

        public void SetDollRoot(Transform root)
        {
            dollRoot = root;
            initialized = false;
            InitializeRig(forceRecapture: true);
            if (Application.isPlaying) ApplyAllParameters();
            else RestoreCachedNeutralPose();
        }

        /// <summary>
        /// Configures the sliders for the agreed Doll rig naming scheme.
        /// Bone names are deform targets that must exist in the imported skeleton and have appropriate skin weights.
        /// Existing values are preserved by parameter ID.
        /// </summary>
        private static bool TryGetAverageLegacyMorphValue(Dictionary<string, float> values, out float average, params string[] legacyIds)
        {
            average = 0f;
            if (values == null || legacyIds == null) return false;
            float total = 0f;
            int count = 0;
            for (int i = 0; i < legacyIds.Length; i++)
            {
                float value;
                if (!values.TryGetValue(legacyIds[i], out value) || !IsFinite(value)) continue;
                total += Mathf.Clamp(value, 0f, 100f);
                count++;
            }
            if (count == 0) return false;
            average = total / count;
            return true;
        }

        private static bool TryGetMigratedMorphValue(Dictionary<string, float> values, string parameterId, out float value)
        {
            switch (parameterId)
            {
                case "body.armLength":
                    return TryGetAverageLegacyMorphValue(values, out value, "body.upperArmLength", "body.forearmLength");
                case "body.legLength":
                    return TryGetAverageLegacyMorphValue(values, out value, "body.thighLength", "body.calfLength");
                case "body.armThickness":
                    return TryGetAverageLegacyMorphValue(values, out value, "body.upperArmThickness", "body.forearmThickness");
                case "body.legThickness":
                    return TryGetAverageLegacyMorphValue(values, out value, "body.thighThickness", "body.calfThickness");
                default:
                    value = 50f;
                    return false;
            }
        }

        public void ConfigureAutoRigProDollProfile(bool preserveValues = true)
        {
            Dictionary<string, float> previousValues = new Dictionary<string, float>(StringComparer.Ordinal);
            if (preserveValues && parameters != null)
            {
                for (int i = 0; i < parameters.Count; i++)
                {
                    DollRigMorphParameter oldParameter = parameters[i];
                    if (oldParameter == null || string.IsNullOrWhiteSpace(oldParameter.id)) continue;
                    previousValues[oldParameter.id] = oldParameter.value;
                }
            }

            // Old profiles may contain bone names that no longer exist. Capture only
            // the neutral transforms that are still resolvable, without flooding the Console
            // with expected migration warnings for every removed legacy target.
            bool previousLogMissingBones = logMissingBones;
            logMissingBones = false;
            try
            {
                InitializeRig();
            }
            finally
            {
                logMissingBones = previousLogMissingBones;
            }
            RestoreCachedNeutralPose();
            parameters = CreateDefaultParameters();
            for (int i = 0; i < parameters.Count; i++)
            {
                DollRigMorphParameter parameter = parameters[i];
                float oldValue;
                if (parameter == null) continue;
                if (previousValues.TryGetValue(parameter.id, out oldValue) && IsFinite(oldValue))
                    parameter.value = Mathf.Clamp(oldValue, 0f, 100f);
                else if (TryGetMigratedMorphValue(previousValues, parameter.id, out oldValue))
                    parameter.value = Mathf.Clamp(oldValue, 0f, 100f);
            }

            faceRootBoneName = "head";
            rootMotionBoneName = "root";
            leftFootBoneName = "feet_l";
            rightFootBoneName = "feet_r";
            rigProfileVersion = CurrentRigProfileVersion;
            initialized = false;
            InitializeRig(forceRecapture: true);
            // Avoid baking slider deformation into the scene when the Inspector migration
            // button is pressed outside Play Mode. The values remain serialized and are
            // applied once the Character Creator runs.
            if (Application.isPlaying) ApplyAllParameters();
            else RestoreCachedNeutralPose();
        }

        /// <summary>Compatibility alias for older Inspector buttons.</summary>
        public void ConfigureDefaultRigProfile()
        {
            ConfigureAutoRigProDollProfile(false);
        }

        public int RigProfileVersion => rigProfileVersion;

        public void CaptureNeutralPose()
        {
            InitializeRig(forceRecapture: true);
            // In Edit Mode, keep the authored FBX pose untouched. Runtime sliders apply
            // the stored values when Play Mode starts.
            if (Application.isPlaying) ApplyAllParameters();
            else RestoreCachedNeutralPose();
        }

        /// <summary>
        /// One-time migration for scenes created before endpoint-joint metadata and foot anchoring.
        /// Existing slider values are preserved; positional targets receive their current parent bone
        /// as segmentBoneName, and the obsolete Doll upper-torso target is remapped to Doll's neck.
        /// </summary>
        public void UpgradeTargetsToEndpointJointModel()
        {
            ConfigureAutoRigProDollProfile(true);
            Debug.Log("[Doll Creator] Profil migré vers la nouvelle nomenclature du rig Doll. Valeurs des sliders conservées.", this);
        }

        public void InitializeRig()
        {
            InitializeRig(forceRecapture: false);
        }

        private void RestoreCachedNeutralPose()
        {
            foreach (KeyValuePair<Transform, Vector3> pair in neutralPositions)
                if (pair.Key != null && IsFinite(pair.Value)) pair.Key.localPosition = pair.Value;
            foreach (KeyValuePair<Transform, Vector3> pair in neutralScales)
                if (pair.Key != null && IsFinite(pair.Value)) pair.Key.localScale = pair.Value;
        }

        private void InitializeRig(bool forceRecapture)
        {
            if (initialized && !forceRecapture) return;

            Transform root = DollRoot;
            if (string.IsNullOrWhiteSpace(rootMotionBoneName)) rootMotionBoneName = "root";
            if (string.IsNullOrWhiteSpace(leftFootBoneName)) leftFootBoneName = "feet_l";
            if (string.IsNullOrWhiteSpace(rightFootBoneName)) rightFootBoneName = "feet_r";
            if (root == null)
            {
                Debug.LogError("[Doll Creator] Doll Root est manquant.", this);
                initialized = false;
                return;
            }

            boneByName.Clear();
            ambiguousBoneNames.Clear();
            neutralPositions.Clear();
            neutralScales.Clear();
            faceRegionByTransform.Clear();
            parameterById.Clear();
            rootMotionBone = null;
            leftFootAnchor = null;
            rightFootAnchor = null;
            headAnchor = null;
            neutralRigHeight = 0f;
            neutralLeftFootWorldPosition = Vector3.zero;
            neutralRightFootWorldPosition = Vector3.zero;
            hasFootReference = false;

            Transform[] allTransforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform candidate = allTransforms[i];
                if (candidate == null || IsInsideEquippedAsset(candidate, root)) continue;
                if (boneByName.ContainsKey(candidate.name))
                {
                    ambiguousBoneNames.Add(candidate.name);
                    boneByName.Remove(candidate.name);
                }
                else if (!ambiguousBoneNames.Contains(candidate.name))
                {
                    boneByName.Add(candidate.name, candidate);
                }
            }

            if (parameters == null) parameters = new List<DollRigMorphParameter>();
            for (int i = 0; i < parameters.Count; i++)
            {
                DollRigMorphParameter parameter = parameters[i];
                if (parameter == null || string.IsNullOrWhiteSpace(parameter.id)) continue;
                if (!parameterById.ContainsKey(parameter.id)) parameterById.Add(parameter.id, parameter);
                if (parameter.targets == null) continue;

                for (int j = 0; j < parameter.targets.Count; j++)
                {
                    DollRigBoneTarget target = parameter.targets[j];
                    if (target == null || string.IsNullOrWhiteSpace(target.boneName)) continue;
                    Transform bone = FindUniqueBoneInternal(target.boneName);
                    if (bone == null) continue;

                    if (!neutralPositions.ContainsKey(bone))
                    {
                        neutralPositions.Add(bone, bone.localPosition);
                        neutralScales.Add(bone, bone.localScale);
                    }
                    if (target.faceRegion != DollFaceRegion.None)
                        faceRegionByTransform[bone] = target.faceRegion;

                    if (target.useSegmentLengthScale && !string.IsNullOrWhiteSpace(target.segmentEndBoneName))
                    {
                        Transform segmentEnd = FindUniqueBoneInternal(target.segmentEndBoneName);
                        if (segmentEnd != null)
                        {
                            if (!neutralPositions.ContainsKey(segmentEnd)) neutralPositions.Add(segmentEnd, segmentEnd.localPosition);
                            if (!neutralScales.ContainsKey(segmentEnd)) neutralScales.Add(segmentEnd, segmentEnd.localScale);
                        }
                    }
                }
            }

            // root is the shared parent of the leg chains and the torso. It is the
            // correct transform to move when leg length changes: the whole upper body
            // rises/falls while both feet remain planted. Capture it as part of the neutral
            // pose so each slider update starts from the same baseline (no accumulation).
            rootMotionBone = FindUniqueBoneInternal(rootMotionBoneName);
            if (rootMotionBone != null)
            {
                if (!neutralPositions.ContainsKey(rootMotionBone)) neutralPositions.Add(rootMotionBone, rootMotionBone.localPosition);
                if (!neutralScales.ContainsKey(rootMotionBone)) neutralScales.Add(rootMotionBone, rootMotionBone.localScale);
            }

            // Capture the head and both feet in the neutral pose. Their vertical span
            // is used to keep the gameplay CharacterController aligned with leg-length morphs.
            headAnchor = FindUniqueBoneInternal(faceRootBoneName);
            leftFootAnchor = FindUniqueBoneInternal(leftFootBoneName);
            rightFootAnchor = FindUniqueBoneInternal(rightFootBoneName);
            if (leftFootAnchor != null)
            {
                if (!neutralPositions.ContainsKey(leftFootAnchor)) neutralPositions.Add(leftFootAnchor, leftFootAnchor.localPosition);
                if (!neutralScales.ContainsKey(leftFootAnchor)) neutralScales.Add(leftFootAnchor, leftFootAnchor.localScale);
            }
            if (rightFootAnchor != null)
            {
                if (!neutralPositions.ContainsKey(rightFootAnchor)) neutralPositions.Add(rightFootAnchor, rightFootAnchor.localPosition);
                if (!neutralScales.ContainsKey(rightFootAnchor)) neutralScales.Add(rightFootAnchor, rightFootAnchor.localScale);
            }

            bool feetValid = leftFootAnchor != null && rightFootAnchor != null && leftFootAnchor != rightFootAnchor;
            if (headAnchor != null && feetValid)
            {
                float headY = root.InverseTransformPoint(headAnchor.position).y;
                float feetY = (root.InverseTransformPoint(leftFootAnchor.position).y +
                               root.InverseTransformPoint(rightFootAnchor.position).y) * 0.5f;
                neutralRigHeight = headY - feetY;
            }

            // Capture the authored capsule before the first saved appearance is applied.
            if (!hasCharacterControllerBaseline)
            {
                CharacterController controller = root.GetComponent<CharacterController>();
                if (controller == null) controller = root.GetComponentInParent<CharacterController>();
                if (controller == null) controller = root.GetComponentInChildren<CharacterController>(true);
                if (controller != null)
                {
                    baseCharacterControllerHeight = controller.height;
                    baseCharacterControllerCenter = controller.center;
                    hasCharacterControllerBaseline = true;
                }
            }

            if (keepFeetAtReferenceHeight && rootMotionBone != null && feetValid && IsFinite(leftFootAnchor.position) && IsFinite(rightFootAnchor.position))
            {
                neutralLeftFootWorldPosition = leftFootAnchor.position;
                neutralRightFootWorldPosition = rightFootAnchor.position;
                hasFootReference = IsFinite(neutralLeftFootWorldPosition) && IsFinite(neutralRightFootWorldPosition);
            }
            else if (keepFeetAtReferenceHeight && logMissingBones)
            {
                Debug.LogWarning("[Doll Creator] Compensation de hauteur indisponible. Bones requis : '" + rootMotionBoneName + "', '" + leftFootBoneName + "' et '" + rightFootBoneName + "'.", this);
            }

            initialized = true;
            if (logMissingBones) LogRigAvailability();
        }

        public bool HasParameter(string id)
        {
            return string.IsNullOrEmpty(GetParameterAvailabilityMessage(id));
        }

        /// <summary>True when a slider definition exists, even if its required bone is not in the imported rig yet.</summary>
        public bool ContainsParameter(string id)
        {
            InitializeRig();
            return !string.IsNullOrWhiteSpace(id) && parameterById.ContainsKey(id);
        }

        public string GetParameterAvailabilityMessage(string id)
        {
            InitializeRig();
            DollRigMorphParameter parameter;
            if (!parameterById.TryGetValue(id, out parameter)) return "Paramètre introuvable";
            if (parameter.targets == null || parameter.targets.Count == 0)
            {
                if (parameter.id == "body.abdomenVolume" || parameter.id == "body.chestVolume")
                    return "Désactivé : le rig retenu n'utilise pas de bones auxiliaires pour le volume du torse.";
                if (parameter.id != null && (parameter.id.StartsWith("face.nose", StringComparison.Ordinal) ||
                    parameter.id.StartsWith("face.mouth", StringComparison.Ordinal) ||
                    parameter.id == "face.upperLipVolume" || parameter.id == "face.lowerLipVolume"))
                    return "Bones cibles nez/bouche/lèvres non configurés. Ajoute les bones de la nomenclature du rig, pondère les vertices concernés et réimporte Doll.fbx.";
                return "Non disponible sur ce rig : bones dédiés absents de Doll.fbx. À ajouter et pondérer dans Blender.";
            }

            for (int i = 0; i < parameter.targets.Count; i++)
            {
                DollRigBoneTarget target = parameter.targets[i];
                if (target == null || string.IsNullOrWhiteSpace(target.boneName)) return "Cible de bone non configurée";
                if (ambiguousBoneNames.Contains(target.boneName)) return "Nom de bone ambigu : " + target.boneName;
                Transform bone = FindUniqueBoneInternal(target.boneName);
                if (bone == null)
                {
                    return "Bone absent : " + target.boneName;
                }

                if (target.useSegmentLengthScale)
                {
                    if (string.IsNullOrWhiteSpace(target.segmentEndBoneName))
                        return target.boneName + " : bone enfant de fin de segment non configuré.";
                    Transform segmentEnd = FindUniqueBoneInternal(target.segmentEndBoneName);
                    if (segmentEnd == null) return "Bone de fin de segment absent : " + target.segmentEndBoneName;
                    if (segmentEnd.parent != bone)
                        return target.segmentEndBoneName + " doit être enfant direct de " + target.boneName + " pour calculer son axe de longueur.";
                    if (!IsFinite(segmentEnd.localPosition) || segmentEnd.localPosition.sqrMagnitude < 0.0000001f)
                        return "Axe du segment indéterminé entre " + target.boneName + " et " + target.segmentEndBoneName + ".";
                }

                bool hasPositionOffsets = target.positionOffsetAtMin.sqrMagnitude > 0.0000001f || target.positionOffsetAtMax.sqrMagnitude > 0.0000001f;
                if (hasPositionOffsets && string.IsNullOrWhiteSpace(target.segmentBoneName))
                    return target.boneName + " : renseigne le bone de départ. Un déplacement doit toujours cibler l'articulation d'arrivée (enfant direct).";

                if (!string.IsNullOrWhiteSpace(target.segmentBoneName))
                {
                    if (ambiguousBoneNames.Contains(target.segmentBoneName)) return "Nom de segment ambigu : " + target.segmentBoneName;
                    Transform segment = FindUniqueBoneInternal(target.segmentBoneName);
                    if (segment == null) return "Bone de départ absent : " + target.segmentBoneName;
                    if (bone.parent != segment) return target.boneName + " doit être l'articulation d'arrivée enfant direct de " + target.segmentBoneName;
                }

                // Facial targets are validated against their explicit exported parent bone above.
                // Facial bones are resolved by their exact transform names in the imported hierarchy.
            }
            return string.Empty;
        }

        public bool TryGetParameterValue(string id, out float value)
        {
            InitializeRig();
            DollRigMorphParameter parameter;
            if (parameterById.TryGetValue(id, out parameter))
            {
                value = parameter.value;
                return true;
            }
            value = 50f;
            return false;
        }

        public void SetParameterValue(string id, float value)
        {
            InitializeRig();
            if (!IsFinite(value)) return;
            DollRigMorphParameter parameter;
            if (!parameterById.TryGetValue(id, out parameter)) return;
            parameter.value = Mathf.Clamp(value, 0f, 100f);
            ApplyAllParameters();
        }

        public void ResetToDefaults()
        {
            InitializeRig();
            if (parameters == null) return;
            for (int i = 0; i < parameters.Count; i++)
            {
                DollRigMorphParameter parameter = parameters[i];
                if (parameter != null)
                    parameter.value = IsFinite(parameter.defaultValue) ? Mathf.Clamp(parameter.defaultValue, 0f, 100f) : 50f;
            }
            if (Application.isPlaying) ApplyAllParameters();
            else
            {
                // Editing default values in the Inspector must not deform and serialize
                // the FBX hierarchy itself.
                initialized = false;
                InitializeRig(forceRecapture: true);
                RestoreCachedNeutralPose();
            }
        }

        /// <summary>Captures the current rig values for the unified character JSON.</summary>
        public List<DollSavedRigValue> CaptureAppearanceValues()
        {
            InitializeRig();
            List<DollSavedRigValue> result = new List<DollSavedRigValue>();
            if (parameters == null) return result;
            for (int i = 0; i < parameters.Count; i++)
            {
                DollRigMorphParameter parameter = parameters[i];
                if (parameter == null || string.IsNullOrWhiteSpace(parameter.id)) continue;
                result.Add(new DollSavedRigValue { id = parameter.id, value = Mathf.Clamp(IsFinite(parameter.value) ? parameter.value : 50f, 0f, 100f) });
            }
            return result;
        }

        /// <summary>Applies rig values from the unified character JSON. Unknown parameter IDs are ignored for forward compatibility.</summary>
        public void ApplyAppearanceValues(List<DollSavedRigValue> savedValues)
        {
            InitializeRig();
            if (!initialized || savedValues == null || parameters == null) return;

            Dictionary<string, float> savedById = new Dictionary<string, float>(StringComparer.Ordinal);
            for (int i = 0; i < savedValues.Count; i++)
            {
                DollSavedRigValue saved = savedValues[i];
                if (saved == null || string.IsNullOrWhiteSpace(saved.id) || !IsFinite(saved.value)) continue;
                savedById[saved.id] = Mathf.Clamp(saved.value, 0f, 100f);
            }

            for (int i = 0; i < parameters.Count; i++)
            {
                DollRigMorphParameter parameter = parameters[i];
                if (parameter == null) continue;
                float value;
                if (savedById.TryGetValue(parameter.id, out value))
                    parameter.value = value;
                else if (TryGetMigratedMorphValue(savedById, parameter.id, out value))
                    parameter.value = value;
            }

            ApplyAllParameters();
        }

        public void ApplyAllParameters()
        {
            InitializeRig();
            if (!initialized) return;

            Dictionary<Transform, Vector3> desiredPositions = new Dictionary<Transform, Vector3>(neutralPositions);
            Dictionary<Transform, Vector3> desiredScales = new Dictionary<Transform, Vector3>(neutralScales);
            Dictionary<Transform, Vector3> desiredScalesWithoutLegLength = new Dictionary<Transform, Vector3>(neutralScales);

            for (int i = 0; i < parameters.Count; i++)
            {
                DollRigMorphParameter parameter = parameters[i];
                if (parameter == null || parameter.targets == null || !IsFinite(parameter.value)) continue;
                float t = Mathf.Clamp01(parameter.value / 100f);

                for (int j = 0; j < parameter.targets.Count; j++)
                {
                    DollRigBoneTarget target = parameter.targets[j];
                    if (target == null) continue;
                    Transform bone = FindUniqueBoneInternal(target.boneName);
                    if (bone == null || !desiredPositions.ContainsKey(bone)) continue;

                    Vector3 positionOffset = Vector3.Lerp(target.positionOffsetAtMin, target.positionOffsetAtMax, t);
                    Vector3 scaleMultiplier = EvaluateCenteredScale(target.scaleMultiplierAtMin, target.scaleMultiplierAtMax, t);
                    bool hasPositionOffsets = target.positionOffsetAtMin.sqrMagnitude > 0.0000001f || target.positionOffsetAtMax.sqrMagnitude > 0.0000001f;
                    bool validEndpoint = !hasPositionOffsets || IsValidEndpointTarget(target, bone);
                    if (validEndpoint && IsFinite(positionOffset)) desiredPositions[bone] = desiredPositions[bone] + positionOffset;
                    if (IsFinite(scaleMultiplier))
                    {
                        Vector3 multiplier = ClampScale(scaleMultiplier);
                        desiredScales[bone] = Vector3.Scale(desiredScales[bone], multiplier);
                        if (!IsLegLengthParameter(parameter.id))
                            desiredScalesWithoutLegLength[bone] = Vector3.Scale(desiredScalesWithoutLegLength[bone], multiplier);
                    }

                    if (target.useSegmentLengthScale && IsValidSegmentLengthTarget(target, bone))
                    {
                        Transform segmentEnd = FindUniqueBoneInternal(target.segmentEndBoneName);
                        int longitudinalAxis = GetDominantAxisIndex(segmentEnd.localPosition);
                        float lengthMultiplier = EvaluateCenteredMultiplier(target.segmentLengthMultiplierAtMin, target.segmentLengthMultiplierAtMax, t);
                        Vector3 segmentScale = desiredScales[bone];
                        segmentScale[longitudinalAxis] *= lengthMultiplier;
                        if (IsFinite(segmentScale)) desiredScales[bone] = ClampScale(segmentScale);

                        if (!IsLegLengthParameter(parameter.id))
                        {
                            Vector3 baselineSegmentScale = desiredScalesWithoutLegLength[bone];
                            baselineSegmentScale[longitudinalAxis] *= lengthMultiplier;
                            if (IsFinite(baselineSegmentScale)) desiredScalesWithoutLegLength[bone] = ClampScale(baselineSegmentScale);
                        }
                    }
                }
            }

            if (enforceFaceLandmarkOrder)
                ApplyFaceConstraints(desiredPositions);

            foreach (KeyValuePair<Transform, Vector3> pair in desiredPositions)
                if (pair.Key != null && IsFinite(pair.Value)) pair.Key.localPosition = pair.Value;

            // Establish the position the ankles should have after all non-leg-length
            // morphs (for example hip width). This becomes the exact contact reference.
            foreach (KeyValuePair<Transform, Vector3> pair in desiredScalesWithoutLegLength)
                if (pair.Key != null && IsFinite(pair.Value)) pair.Key.localScale = pair.Value;
            Vector3 leftFootBaseline = leftFootAnchor != null ? leftFootAnchor.position : Vector3.zero;
            Vector3 rightFootBaseline = rightFootAnchor != null ? rightFootAnchor.position : Vector3.zero;

            // Now apply the leg-length changes and compensate the upper body. Each foot
            // is returned to its own baseline in world space, so neither ankle drifts;
            // other morphs such as hip width remain free to change foot spacing.
            foreach (KeyValuePair<Transform, Vector3> pair in desiredScales)
                if (pair.Key != null && IsFinite(pair.Value)) pair.Key.localScale = pair.Value;

            ApplyLegLengthHeightCompensation(leftFootBaseline, rightFootBaseline);
            SyncCharacterControllerHeight();
        }

        private void SyncCharacterControllerHeight()
        {
            if (!Application.isPlaying || neutralRigHeight <= 0.000001f ||
                headAnchor == null || leftFootAnchor == null || rightFootAnchor == null) return;

            Transform root = DollRoot;
            if (root == null) return;
            CharacterController controller = root.GetComponent<CharacterController>();
            if (controller == null) controller = root.GetComponentInParent<CharacterController>();
            if (controller == null) controller = root.GetComponentInChildren<CharacterController>(true);
            if (controller == null) return;

            if (!hasCharacterControllerBaseline)
            {
                baseCharacterControllerHeight = controller.height;
                baseCharacterControllerCenter = controller.center;
                hasCharacterControllerBaseline = true;
            }

            float headY = root.InverseTransformPoint(headAnchor.position).y;
            float feetY = (root.InverseTransformPoint(leftFootAnchor.position).y +
                           root.InverseTransformPoint(rightFootAnchor.position).y) * 0.5f;
            float currentRigHeight = headY - feetY;
            if (!IsFinite(currentRigHeight) || currentRigHeight <= 0.000001f) return;

            float ratio = currentRigHeight / neutralRigHeight;
            float newHeight = Mathf.Max(controller.radius * 2f, baseCharacterControllerHeight * ratio);
            controller.height = newHeight;

            // Preserve the original capsule bottom so changing character height does not
            // make the feet sink or float relative to the floor.
            Vector3 center = baseCharacterControllerCenter;
            center.y += (newHeight - baseCharacterControllerHeight) * 0.5f;
            controller.center = center;
        }

        // Morph controls are centered: 50 is always the imported neutral pose, while
        // the two ends of the slider retain their independent minimum/maximum ranges.
        private static Vector3 EvaluateCenteredScale(Vector3 minimum, Vector3 maximum, float t)
        {
            if (t <= 0.5f) return Vector3.Lerp(minimum, Vector3.one, Mathf.Clamp01(t * 2f));
            return Vector3.Lerp(Vector3.one, maximum, Mathf.Clamp01((t - 0.5f) * 2f));
        }

        private static float EvaluateCenteredMultiplier(float minimum, float maximum, float t)
        {
            if (t <= 0.5f) return Mathf.Lerp(minimum, 1f, Mathf.Clamp01(t * 2f));
            return Mathf.Lerp(1f, maximum, Mathf.Clamp01((t - 0.5f) * 2f));
        }

        private static bool IsLegLengthParameter(string parameterId)
        {
            return string.Equals(parameterId, "body.legLength", StringComparison.Ordinal);
        }

        private void ApplyLegLengthHeightCompensation(Vector3 leftBaseline, Vector3 rightBaseline)
        {
            if (!keepFeetAtReferenceHeight || !hasFootReference || rootMotionBone == null ||
                leftFootAnchor == null || rightFootAnchor == null || !IsFinite(leftBaseline) || !IsFinite(rightBaseline)) return;

            float leftDeltaY = leftBaseline.y - leftFootAnchor.position.y;
            float rightDeltaY = rightBaseline.y - rightFootAnchor.position.y;
            float averageDeltaY = (leftDeltaY + rightDeltaY) * 0.5f;

            if (IsFinite(averageDeltaY) && Mathf.Abs(averageDeltaY) >= 0.000001f)
                rootMotionBone.position += Vector3.up * averageDeltaY;

            LockFootWorldPosition(leftFootAnchor, leftBaseline);
            LockFootWorldPosition(rightFootAnchor, rightBaseline);
        }

        private static void LockFootWorldPosition(Transform foot, Vector3 referenceWorldPosition)
        {
            if (foot == null || !IsFinite(referenceWorldPosition)) return;
            if (!IsFinite(foot.position)) return;
            foot.position = referenceWorldPosition;
        }

        private bool IsValidSegmentLengthTarget(DollRigBoneTarget target, Transform segment)
        {
            if (target == null || segment == null || string.IsNullOrWhiteSpace(target.segmentEndBoneName)) return false;
            Transform end = FindUniqueBoneInternal(target.segmentEndBoneName);
            return end != null && end.parent == segment && IsFinite(end.localPosition) && end.localPosition.sqrMagnitude > 0.0000001f;
        }

        private static int GetDominantAxisIndex(Vector3 localDirection)
        {
            float x = Mathf.Abs(localDirection.x);
            float y = Mathf.Abs(localDirection.y);
            float z = Mathf.Abs(localDirection.z);
            if (x >= y && x >= z) return 0;
            if (z >= x && z >= y) return 2;
            return 1;
        }

        private bool IsValidEndpointTarget(DollRigBoneTarget target, Transform endpoint)
        {
            if (target == null || endpoint == null || string.IsNullOrWhiteSpace(target.segmentBoneName)) return false;
            Transform uniqueSegment = FindUniqueBoneInternal(target.segmentBoneName);
            return uniqueSegment != null && endpoint.parent == uniqueSegment;
        }

        private void ApplyFaceConstraints(Dictionary<Transform, Vector3> desiredPositions)
        {
            Transform faceRoot = FindUniqueBoneInternal(faceRootBoneName);
            if (faceRoot == null) return;

            Transform upperLidLeft = FindUniqueBoneInternal("eyelid_upper_l");
            Transform upperLidRight = FindUniqueBoneInternal("eyelid_upper_r");
            Transform lowerLidLeft = FindUniqueBoneInternal("eyelid_lower_l");
            Transform lowerLidRight = FindUniqueBoneInternal("eyelid_lower_r");
            EnforceEyelidSeparation(upperLidLeft, lowerLidLeft, faceRoot, desiredPositions);
            EnforceEyelidSeparation(upperLidRight, lowerLidRight, faceRoot, desiredPositions);
        }

        private void ClampFaceLandmarkRegion(
            DollFaceRegion region,
            Transform faceRoot,
            Vector3 maximumNeutralDelta,
            Dictionary<Transform, Vector3> desiredPositions)
        {
            foreach (KeyValuePair<Transform, DollFaceRegion> pair in faceRegionByTransform)
            {
                Transform landmark = pair.Key;
                if (pair.Value != region || landmark == null || landmark.parent != faceRoot) continue;

                Vector3 neutral;
                Vector3 desired;
                if (!neutralPositions.TryGetValue(landmark, out neutral) ||
                    !desiredPositions.TryGetValue(landmark, out desired)) continue;

                desired.x = Mathf.Clamp(desired.x, neutral.x - maximumNeutralDelta.x, neutral.x + maximumNeutralDelta.x);
                desired.y = Mathf.Clamp(desired.y, neutral.y - maximumNeutralDelta.y, neutral.y + maximumNeutralDelta.y);
                desired.z = Mathf.Clamp(desired.z, neutral.z - maximumNeutralDelta.z, neutral.z + maximumNeutralDelta.z);
                desiredPositions[landmark] = desired;
            }
        }

        private void EnforceEyelidSeparation(Transform upperLid, Transform lowerLid, Transform faceRoot, Dictionary<Transform, Vector3> desiredPositions)
        {
            if (upperLid == null || lowerLid == null || faceRoot == null) return;
            if (upperLid.parent != faceRoot || lowerLid.parent != faceRoot) return;

            float upperY;
            float lowerY;
            if (!TryGetDesiredY(upperLid, desiredPositions, out upperY) ||
                !TryGetDesiredY(lowerLid, desiredPositions, out lowerY)) return;

            float minimumUpperY = lowerY + faceLandmarkGap;
            if (upperY < minimumUpperY)
            {
                Vector3 corrected = desiredPositions[upperLid];
                corrected.y = minimumUpperY;
                desiredPositions[upperLid] = corrected;
            }
        }

        private void ShiftRegionY(DollFaceRegion region, float deltaY, Dictionary<Transform, Vector3> desiredPositions)
        {
            if (!IsFinite(deltaY) || Mathf.Abs(deltaY) < 0.000001f) return;
            foreach (KeyValuePair<Transform, DollFaceRegion> pair in faceRegionByTransform)
            {
                if (pair.Value != region || pair.Key == null || pair.Key.parent != FindUniqueBoneInternal(faceRootBoneName)) continue;
                Vector3 position;
                if (!desiredPositions.TryGetValue(pair.Key, out position)) continue;
                position.y += deltaY;
                desiredPositions[pair.Key] = position;
            }
        }

        private bool TryGetDesiredY(Transform target, Dictionary<Transform, Vector3> desiredPositions, out float y)
        {
            Vector3 position;
            if (target != null && desiredPositions.TryGetValue(target, out position) && IsFinite(position.y))
            {
                y = position.y;
                return true;
            }
            y = 0f;
            return false;
        }

        public Transform FindBone(string boneName)
        {
            InitializeRig();
            return FindUniqueBoneInternal(boneName);
        }

        private Transform FindUniqueBoneInternal(string boneName)
        {
            if (string.IsNullOrWhiteSpace(boneName) || ambiguousBoneNames.Contains(boneName)) return null;
            Transform bone;
            return boneByName.TryGetValue(boneName, out bone) ? bone : null;
        }

        public void SaveAppearance()
        {
            InitializeRig();
            DollRigAppearanceSave save = new DollRigAppearanceSave();
            save.savedUtc = DateTime.UtcNow.ToString("o");
            for (int i = 0; i < parameters.Count; i++)
            {
                DollRigMorphParameter parameter = parameters[i];
                if (parameter == null || string.IsNullOrWhiteSpace(parameter.id)) continue;
                save.rigValues.Add(new DollSavedRigValue { id = parameter.id, value = parameter.value });
            }

            string safeFolder = string.IsNullOrWhiteSpace(saveFolderName) ? "DollCreatorStandalone" : saveFolderName;
            string safeFile = string.IsNullOrWhiteSpace(saveFileName) ? "doll_rig_appearance_v1.json" : saveFileName;
            string directory = Path.Combine(Application.persistentDataPath, safeFolder);
            Directory.CreateDirectory(directory);
            LastSavedPath = Path.Combine(directory, safeFile);
            File.WriteAllText(LastSavedPath, JsonUtility.ToJson(save, true));
            Debug.Log("[Doll Creator] Apparence enregistrée : " + LastSavedPath, this);
        }

        public string GetRigReport()
        {
            InitializeRig();
            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            builder.AppendLine("DOLL RIG REPORT");
            builder.AppendLine("Root: " + (DollRoot != null ? DollRoot.name : "<missing>"));
            builder.AppendLine("Unique transform names: " + boneByName.Count);
            builder.AppendLine("Ambiguous transform names: " + ambiguousBoneNames.Count);
            SkinnedMeshRenderer[] renderers = GetDollSkinnedMeshRenderers();
            builder.AppendLine("Facial bone check:");
            string[] facialChecks = { "head", "jaw_l", "jaw_r", "eye_l", "eye_r", "eyelid_upper_l", "eyelid_lower_l", "eyelid_upper_r", "eyelid_lower_r", "eye_corner_in_r", "eye_corner_out_r", "nose", "nose_tip", "lip_upper_l", "lip_upper_r", "lip_lower_l", "lip_lower_r", "mouth_corner_l", "mouth_corner_r", "cheek_l", "cheek_r", "chin", "forehead" };
            for (int i = 0; i < facialChecks.Length; i++)
                builder.AppendLine("    " + (FindUniqueBoneInternal(facialChecks[i]) != null ? "[FOUND] " : "[MISSING] ") + facialChecks[i]);
            builder.AppendLine("    Bones faciaux détectés par nom :");
            foreach (KeyValuePair<string, Transform> pair in boneByName)
            {
                string lower = pair.Key.ToLowerInvariant();
                if (lower.Contains("nose") || lower.Contains("lip") || lower.Contains("mouth") || lower.Contains("jaw") ||
                    lower.Contains("eye") || lower.Contains("eyelid") || lower.Contains("brow") || lower.Contains("cheek") || lower.Contains("ear"))
                    builder.AppendLine("      - " + pair.Key + " (weighted: " + IsBoneUsedBySkinnedMesh(pair.Value, renderers) + ")");
            }
            builder.AppendLine("    Vérifier les poids de skinning : un contrôleur c_* ou un bone *_ref ne déforme pas nécessairement le mesh.");
            builder.AppendLine("Volume du torse : désactivé dans ce profil (aucun bone auxiliaire de corps prévu).");

            builder.AppendLine("SkinnedMeshRenderers: " + renderers.Length);
            if (ambiguousBoneNames.Count > 0)
            {
                builder.AppendLine("AMBIGUOUS NAMES (targets using these names are disabled):");
                foreach (string name in ambiguousBoneNames) builder.AppendLine("    ! " + name);
            }

            Transform faceRoot = FindUniqueBoneInternal(faceRootBoneName);
            Transform reportLeftFoot = FindUniqueBoneInternal(leftFootBoneName);
            Transform reportRightFoot = FindUniqueBoneInternal(rightFootBoneName);
            bool anchorsValid = reportLeftFoot != null && reportRightFoot != null && reportLeftFoot != reportRightFoot;
            Transform reportRootMotion = FindUniqueBoneInternal(rootMotionBoneName);
            builder.AppendLine("Grounded feet / height compensation: " + (anchorsValid && reportRootMotion != null
                ? "found; root lifts/lowers pelvis + torso; left/right foot world positions locked independently"
                : "unavailable; check root-motion and foot bone names"));
            builder.AppendLine("Face root: " + (faceRoot != null ? "found" : "missing (facial controls disabled)"));
            if (faceRoot != null) builder.AppendLine("Face root path: " + GetHierarchyPath(faceRoot));
            builder.AppendLine();

            for (int i = 0; i < parameters.Count; i++)
            {
                DollRigMorphParameter parameter = parameters[i];
                if (parameter == null) continue;
                bool available = HasParameter(parameter.id);
                builder.Append(available ? "[AVAILABLE] " : "[DISABLED] ");
                builder.Append(parameter.label).Append(" (").Append(parameter.id).AppendLine(")");
                if (!available) builder.AppendLine("    ! " + GetParameterAvailabilityMessage(parameter.id));
                if (parameter.targets == null) continue;
                for (int j = 0; j < parameter.targets.Count; j++)
                {
                    DollRigBoneTarget target = parameter.targets[j];
                    if (target == null) continue;
                    Transform bone = FindUniqueBoneInternal(target.boneName);
                    builder.Append("    - ");
                    if (target.useSegmentLengthScale) builder.Append("segment longitudinal ");
                    else if (!string.IsNullOrWhiteSpace(target.segmentBoneName)) builder.Append(target.segmentBoneName).Append(" → articulation d'arrivée ");
                    builder.Append(target.boneName).Append(": ");
                    if (ambiguousBoneNames.Contains(target.boneName)) builder.AppendLine("nom ambigu (plusieurs Transform)");
                    else if (bone == null) builder.AppendLine("Transform absent");
                    else if (target.useSegmentLengthScale)
                    {
                        Transform endpoint = FindUniqueBoneInternal(target.segmentEndBoneName);
                        if (endpoint == null) builder.AppendLine("bone enfant de fin de segment absent : " + target.segmentEndBoneName);
                        else if (endpoint.parent != bone) builder.AppendLine("le bone enfant " + target.segmentEndBoneName + " n'est pas enfant direct");
                        else builder.AppendLine("axe local détecté depuis " + target.segmentEndBoneName + "; weighted: " + IsBoneUsedBySkinnedMesh(bone, renderers));
                    }
                    else if (!string.IsNullOrWhiteSpace(target.segmentBoneName))
                    {
                        Transform segment = FindUniqueBoneInternal(target.segmentBoneName);
                        if (segment == null) builder.AppendLine("bone de départ absent : " + target.segmentBoneName);
                        else if (bone.parent != segment) builder.AppendLine("articulation d'arrivée incorrecte : doit être enfant direct de " + target.segmentBoneName);
                        else builder.AppendLine(IsBoneUsedBySkinnedMesh(bone, renderers) ? "joint d'arrivée trouvé + référencé par SkinnedMeshRenderer" : "joint trouvé (vérifier ses Vertex Groups)");
                    }
                    else
                        builder.AppendLine(IsBoneUsedBySkinnedMesh(bone, renderers) ? "bone trouvé + référencé par SkinnedMeshRenderer" : "bone trouvé (vérifier qu'il influence le mesh ou ses enfants)");
                }
            }
            return builder.ToString();
        }

        public static List<DollRigMorphParameter> CreateDefaultParameters()
        {
            List<DollRigMorphParameter> list = new List<DollRigMorphParameter>();

            // Length controls derive each segment's local axis from its child bone.
            // Thickness controls use the rig's local X/Z axes. Values at 50 are neutral.
            AddParameter(list, "body.legLength", "Longueur des jambes", "Corps",
                SegmentLengthTarget("thigh_l", "calf_l", 0.78f, 1.28f),
                SegmentLengthTarget("thigh_r", "calf_r", 0.78f, 1.28f),
                SegmentLengthTarget("calf_l", "feet_l", 0.78f, 1.28f),
                SegmentLengthTarget("calf_r", "feet_r", 0.78f, 1.28f));

            // Scale both upper-arm and forearm segments along their own local axes.
            // One control moves the complete arm uniformly from shoulder to wrist.
            AddParameter(list, "body.armLength", "Longueur des bras", "Corps",
                SegmentLengthTarget("upperarm_l", "lowerarm_l", 0.75f, 1.25f),
                SegmentLengthTarget("upperarm_r", "lowerarm_r", 0.75f, 1.25f),
                SegmentLengthTarget("lowerarm_l", "hand_l", 0.75f, 1.25f),
                SegmentLengthTarget("lowerarm_r", "hand_r", 0.75f, 1.25f));

            AddParameter(list, "body.shoulderWidth", "Largeur des épaules", "Corps",
                EndpointTarget("spine_02", "clavicle_l", new Vector3(-0.00005f, 0f, 0f), new Vector3(0.00005f, 0f, 0f)),
                EndpointTarget("spine_02", "clavicle_r", new Vector3(0.00005f, 0f, 0f), new Vector3(-0.00005f, 0f, 0f)));
            AddParameter(list, "body.hipWidth", "Largeur du bassin", "Corps",
                EndpointTarget("pelvis", "thigh_l", new Vector3(-0.00015f, 0f, 0f), new Vector3(0.00015f, 0f, 0f)),
                EndpointTarget("pelvis", "thigh_r", new Vector3(0.00015f, 0f, 0f), new Vector3(-0.00015f, 0f, 0f)));

            AddParameter(list, "body.lowerTorsoLength", "Longueur du bas du torse", "Corps",
                EndpointTarget("spine_01", "spine_02", new Vector3(0f, -0.00012f, 0f), new Vector3(0f, 0.00012f, 0f)));
            AddParameter(list, "body.upperTorsoLength", "Longueur du haut du torse", "Corps",
                EndpointTarget("spine_02", "neck", new Vector3(0f, -0.00012f, 0f), new Vector3(0f, 0.00012f, 0f)));
            AddParameter(list, "body.neckLength", "Longueur du cou", "Corps",
                EndpointTarget("neck", "head", new Vector3(0f, -0.00010f, 0f), new Vector3(0f, 0.00010f, 0f)));
            AddParameter(list, "body.headSize", "Taille de la tête", "Corps",
                ScaleTarget("head", Vector3.one * 0.90f, Vector3.one * 1.10f));

            // Scale the complete deforming skeleton; no auxiliary abdomen/chest bones required.
            AddParameter(list, "body.overallVolume", "Gabarit du corps entier", "Corps",
                ScaleTarget("root", Vector3.one * 0.55f, Vector3.one * 2.40f));

            AddParameter(list, "body.armThickness", "Épaisseur des bras", "Corps",
                ScaleTarget("upperarm_l", new Vector3(0.62f, 1f, 0.62f), new Vector3(1.85f, 1f, 1.85f)),
                ScaleTarget("upperarm_r", new Vector3(0.62f, 1f, 0.62f), new Vector3(1.85f, 1f, 1.85f)),
                ScaleTarget("lowerarm_l", new Vector3(0.62f, 1f, 0.62f), new Vector3(1.85f, 1f, 1.85f)),
                ScaleTarget("lowerarm_r", new Vector3(0.62f, 1f, 0.62f), new Vector3(1.85f, 1f, 1.85f)));
            AddParameter(list, "body.legThickness", "Épaisseur des jambes", "Corps",
                ScaleTarget("thigh_l", new Vector3(0.62f, 1f, 0.62f), new Vector3(1.85f, 1f, 1.85f)),
                ScaleTarget("thigh_r", new Vector3(0.62f, 1f, 0.62f), new Vector3(1.85f, 1f, 1.85f)),
                ScaleTarget("calf_l", new Vector3(0.62f, 1f, 0.62f), new Vector3(1.85f, 1f, 1.85f)),
                ScaleTarget("calf_r", new Vector3(0.62f, 1f, 0.62f), new Vector3(1.85f, 1f, 1.85f)));
            AddParameter(list, "body.handSize", "Taille des mains", "Corps",
                ScaleTarget("hand_l", Vector3.one * 0.85f, Vector3.one * 1.15f),
                ScaleTarget("hand_r", Vector3.one * 0.85f, Vector3.one * 1.15f));
            AddParameter(list, "body.footSize", "Taille des pieds", "Corps",
                ScaleTarget("feet_l", Vector3.one * 0.85f, Vector3.one * 1.15f),
                ScaleTarget("feet_r", Vector3.one * 0.85f, Vector3.one * 1.15f));

            // Whole-body volume is applied to the top-level skeleton root above.

            // Facial deform targets expected by the agreed Doll naming scheme.
            AddParameter(list, "face.eyeSpacing", "Écartement des yeux", "Yeux",
                FaceTarget("eye_l", "head", new Vector3(-0.00010f, 0f, 0f), new Vector3(0.00010f, 0f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eye_r", "head", new Vector3(0.00010f, 0f, 0f), new Vector3(-0.00010f, 0f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_in_l", "head", new Vector3(-0.00010f, 0f, 0f), new Vector3(0.00010f, 0f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_out_l", "head", new Vector3(-0.00010f, 0f, 0f), new Vector3(0.00010f, 0f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_in_r", "head", new Vector3(0.00010f, 0f, 0f), new Vector3(-0.00010f, 0f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_out_r", "head", new Vector3(0.00010f, 0f, 0f), new Vector3(-0.00010f, 0f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eyelid_upper_l", "head", new Vector3(-0.00010f, 0f, 0f), new Vector3(0.00010f, 0f, 0f), DollFaceRegion.UpperEyelids),
                FaceTarget("eyelid_lower_l", "head", new Vector3(-0.00010f, 0f, 0f), new Vector3(0.00010f, 0f, 0f), DollFaceRegion.LowerEyelids),
                FaceTarget("eyelid_upper_r", "head", new Vector3(0.00010f, 0f, 0f), new Vector3(-0.00010f, 0f, 0f), DollFaceRegion.UpperEyelids),
                FaceTarget("eyelid_lower_r", "head", new Vector3(0.00010f, 0f, 0f), new Vector3(-0.00010f, 0f, 0f), DollFaceRegion.LowerEyelids));
            AddParameter(list, "face.eyeHeight", "Hauteur des yeux", "Yeux",
                FaceTarget("eye_l", "head", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eye_r", "head", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_in_l", "head", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_out_l", "head", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_in_r", "head", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_out_r", "head", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.Eyes),
                FaceTarget("eyelid_upper_l", "head", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.UpperEyelids),
                FaceTarget("eyelid_lower_l", "head", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.LowerEyelids),
                FaceTarget("eyelid_upper_r", "head", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.UpperEyelids),
                FaceTarget("eyelid_lower_r", "head", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.LowerEyelids));
            AddParameter(list, "face.eyeDepth", "Profondeur des yeux", "Yeux",
                FaceTarget("eye_l", "head", new Vector3(0f, 0f, -0.00006f), new Vector3(0f, 0f, 0.00006f), DollFaceRegion.Eyes),
                FaceTarget("eye_r", "head", new Vector3(0f, 0f, -0.00006f), new Vector3(0f, 0f, 0.00006f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_in_l", "head", new Vector3(0f, 0f, -0.00006f), new Vector3(0f, 0f, 0.00006f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_out_l", "head", new Vector3(0f, 0f, -0.00006f), new Vector3(0f, 0f, 0.00006f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_in_r", "head", new Vector3(0f, 0f, -0.00006f), new Vector3(0f, 0f, 0.00006f), DollFaceRegion.Eyes),
                FaceTarget("eye_corner_out_r", "head", new Vector3(0f, 0f, -0.00006f), new Vector3(0f, 0f, 0.00006f), DollFaceRegion.Eyes),
                FaceTarget("eyelid_upper_l", "head", new Vector3(0f, 0f, -0.00006f), new Vector3(0f, 0f, 0.00006f), DollFaceRegion.UpperEyelids),
                FaceTarget("eyelid_lower_l", "head", new Vector3(0f, 0f, -0.00006f), new Vector3(0f, 0f, 0.00006f), DollFaceRegion.LowerEyelids),
                FaceTarget("eyelid_upper_r", "head", new Vector3(0f, 0f, -0.00006f), new Vector3(0f, 0f, 0.00006f), DollFaceRegion.UpperEyelids),
                FaceTarget("eyelid_lower_r", "head", new Vector3(0f, 0f, -0.00006f), new Vector3(0f, 0f, 0.00006f), DollFaceRegion.LowerEyelids));
            // eye_l/r are direct deform targets in the agreed naming scheme.
            // Confirm their skin weights in the imported mesh before relying on these morphs.
            AddParameter(list, "face.eyeSize", "Taille des yeux", "Yeux",
                FaceScaleTarget("eye_l", "head", new Vector3(0.90f, 0.90f, 0.90f), new Vector3(1.10f, 1.10f, 1.10f), DollFaceRegion.Eyes),
                FaceScaleTarget("eye_r", "head", new Vector3(0.90f, 0.90f, 0.90f), new Vector3(1.10f, 1.10f, 1.10f), DollFaceRegion.Eyes));
            AddParameter(list, "eyes.upperEyelidHeight", "Hauteur des paupières supérieures", "Yeux",
                FaceTarget("eyelid_upper_l", "head", new Vector3(0f, -0.00004f, 0f), new Vector3(0f, 0.00004f, 0f), DollFaceRegion.UpperEyelids),
                FaceTarget("eyelid_upper_r", "head", new Vector3(0f, -0.00004f, 0f), new Vector3(0f, 0.00004f, 0f), DollFaceRegion.UpperEyelids));
            AddParameter(list, "eyes.lowerEyelidHeight", "Hauteur des paupières inférieures", "Yeux",
                FaceTarget("eyelid_lower_l", "head", new Vector3(0f, -0.00004f, 0f), new Vector3(0f, 0.00004f, 0f), DollFaceRegion.LowerEyelids),
                FaceTarget("eyelid_lower_r", "head", new Vector3(0f, -0.00004f, 0f), new Vector3(0f, 0.00004f, 0f), DollFaceRegion.LowerEyelids));

            AddParameter(list, "face.jawWidth", "Largeur de la mâchoire", "Visage",
                FaceScaleTarget("jaw_l", "head", new Vector3(0.80f, 1f, 0.80f), new Vector3(1.20f, 1f, 1.20f), DollFaceRegion.Chin),
                FaceScaleTarget("jaw_r", "head", new Vector3(0.80f, 1f, 0.80f), new Vector3(1.20f, 1f, 1.20f), DollFaceRegion.Chin));
            AddParameter(list, "face.jawProjection", "Projection de la mâchoire", "Visage",
                FaceTarget("jaw_l", "head", new Vector3(0f, 0f, -0.00007f), new Vector3(0f, 0f, 0.00007f), DollFaceRegion.Chin),
                FaceTarget("jaw_r", "head", new Vector3(0f, 0f, -0.00007f), new Vector3(0f, 0f, 0.00007f), DollFaceRegion.Chin));
            AddParameter(list, "face.browHeight", "Hauteur des sourcils", "Visage",
                FaceTarget("eyebrow_l", "head", new Vector3(0f, -0.00005f, 0f), new Vector3(0f, 0.00005f, 0f), DollFaceRegion.Forehead),
                FaceTarget("eyebrow_r", "head", new Vector3(0f, -0.00005f, 0f), new Vector3(0f, 0.00005f, 0f), DollFaceRegion.Forehead));
            AddParameter(list, "face.earSize", "Taille des oreilles", "Visage",
                FaceScaleTarget("ear_l", "head", Vector3.one * 0.80f, Vector3.one * 1.20f, DollFaceRegion.None),
                FaceScaleTarget("ear_r", "head", Vector3.one * 0.80f, Vector3.one * 1.20f, DollFaceRegion.None));

            // Dedicated facial targets use the agreed names; skin weights remain required
            // on the corresponding mesh vertices for these transforms to deform visible geometry.
            AddParameter(list, "face.noseHeight", "Hauteur du nez", "Visage",
                FaceTarget("nose", "head", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.None),
                FaceTarget("nose_tip", "nose", new Vector3(0f, -0.00006f, 0f), new Vector3(0f, 0.00006f, 0f), DollFaceRegion.None));
            AddParameter(list, "face.noseProjection", "Projection du nez", "Visage",
                FaceTarget("nose_tip", "nose", new Vector3(0f, 0f, -0.00007f), new Vector3(0f, 0f, 0.00007f), DollFaceRegion.None));
            AddParameter(list, "face.noseWidth", "Largeur du nez", "Visage",
                FaceScaleTarget("nose", "head", new Vector3(0.80f, 1f, 1f), new Vector3(1.20f, 1f, 1f), DollFaceRegion.None),
                FaceScaleTarget("nose_tip", "nose", new Vector3(0.80f, 1f, 1f), new Vector3(1.20f, 1f, 1f), DollFaceRegion.None));
            AddParameter(list, "face.noseBridgeWidth", "Largeur de l'arête du nez", "Visage",
                FaceScaleTarget("nose", "head", new Vector3(0.80f, 1f, 1f), new Vector3(1.20f, 1f, 1f), DollFaceRegion.None));
            AddParameter(list, "face.mouthHeight", "Hauteur de la bouche", "Visage",
                FaceTarget("lip_upper_l", "head", new Vector3(0f, -0.00004f, 0f), new Vector3(0f, 0.00004f, 0f), DollFaceRegion.None),
                FaceTarget("lip_upper_r", "head", new Vector3(0f, -0.00004f, 0f), new Vector3(0f, 0.00004f, 0f), DollFaceRegion.None),
                FaceTarget("lip_lower_l", "head", new Vector3(0f, -0.00004f, 0f), new Vector3(0f, 0.00004f, 0f), DollFaceRegion.None),
                FaceTarget("lip_lower_r", "head", new Vector3(0f, -0.00004f, 0f), new Vector3(0f, 0.00004f, 0f), DollFaceRegion.None));
            AddParameter(list, "face.mouthWidth", "Largeur de la bouche", "Visage",
                FaceScaleTarget("mouth_corner_l", "head", new Vector3(0.80f, 1f, 1f), new Vector3(1.20f, 1f, 1f), DollFaceRegion.None),
                FaceScaleTarget("mouth_corner_r", "head", new Vector3(0.80f, 1f, 1f), new Vector3(1.20f, 1f, 1f), DollFaceRegion.None));
            AddParameter(list, "face.mouthProjection", "Projection de la bouche", "Visage",
                FaceTarget("lip_upper_l", "head", new Vector3(0f, 0f, -0.00005f), new Vector3(0f, 0f, 0.00005f), DollFaceRegion.None),
                FaceTarget("lip_upper_r", "head", new Vector3(0f, 0f, -0.00005f), new Vector3(0f, 0f, 0.00005f), DollFaceRegion.None),
                FaceTarget("lip_lower_l", "head", new Vector3(0f, 0f, -0.00005f), new Vector3(0f, 0f, 0.00005f), DollFaceRegion.None),
                FaceTarget("lip_lower_r", "head", new Vector3(0f, 0f, -0.00005f), new Vector3(0f, 0f, 0.00005f), DollFaceRegion.None));
            AddParameter(list, "face.upperLipVolume", "Volume de la lèvre supérieure", "Visage",
                FaceScaleTarget("lip_upper_l", "head", new Vector3(1f, 1f, 0.75f), new Vector3(1f, 1f, 1.25f), DollFaceRegion.None),
                FaceScaleTarget("lip_upper_r", "head", new Vector3(1f, 1f, 0.75f), new Vector3(1f, 1f, 1.25f), DollFaceRegion.None));
            AddParameter(list, "face.lowerLipVolume", "Volume de la lèvre inférieure", "Visage",
                FaceScaleTarget("lip_lower_l", "head", new Vector3(1f, 1f, 0.75f), new Vector3(1f, 1f, 1.25f), DollFaceRegion.None),
                FaceScaleTarget("lip_lower_r", "head", new Vector3(1f, 1f, 0.75f), new Vector3(1f, 1f, 1.25f), DollFaceRegion.None));
            AddParameter(list, "face.foreheadHeight", "Hauteur du front", "Visage",
                FaceTarget("forehead", "head", new Vector3(0f, -0.00005f, 0f), new Vector3(0f, 0.00005f, 0f), DollFaceRegion.None));
            AddParameter(list, "face.chinHeight", "Hauteur du menton", "Visage",
                FaceTarget("chin", "head", new Vector3(0f, -0.00005f, 0f), new Vector3(0f, 0.00005f, 0f), DollFaceRegion.Chin));
            AddParameter(list, "face.chinProjection", "Projection du menton", "Visage",
                FaceTarget("chin", "head", new Vector3(0f, 0f, -0.00006f), new Vector3(0f, 0f, 0.00006f), DollFaceRegion.Chin));

            return list;
        }

        private static void AddPairedEndpointPosition(List<DollRigMorphParameter> list, string id, string label, string category,
            string leftSegment, string leftJoint, string rightSegment, string rightJoint, Vector3 min, Vector3 max, bool append = false)
        {
            DollRigMorphParameter parameter = list.Find(p => p != null && p.id == id);
            if (parameter == null)
            {
                AddParameter(list, id, label, category,
                    EndpointTarget(leftSegment, leftJoint, min, max),
                    EndpointTarget(rightSegment, rightJoint, min, max));
                return;
            }
            if (!append) return;
            parameter.targets.Add(EndpointTarget(leftSegment, leftJoint, min, max));
            parameter.targets.Add(EndpointTarget(rightSegment, rightJoint, min, max));
        }

        private static void AddParameter(List<DollRigMorphParameter> list, string id, string label, string category, params DollRigBoneTarget[] targets)
        {
            AddParameterAtDefault(list, id, label, category, 50f, targets);
        }

        private static void AddParameterAtDefault(List<DollRigMorphParameter> list, string id, string label, string category, float defaultValue, params DollRigBoneTarget[] targets)
        {
            list.Add(new DollRigMorphParameter
            {
                id = id,
                label = label,
                category = category,
                value = defaultValue,
                defaultValue = defaultValue,
                targets = new List<DollRigBoneTarget>(targets)
            });
        }

        private static DollRigBoneTarget FaceTarget(string name, string parentName, Vector3 min, Vector3 max, DollFaceRegion region)
        {
            return new DollRigBoneTarget { boneName = name, segmentBoneName = parentName, positionOffsetAtMin = min, positionOffsetAtMax = max, faceRegion = region };
        }

        private static DollRigBoneTarget EndpointTarget(string segmentName, string endpointJointName, Vector3 min, Vector3 max)
        {
            return new DollRigBoneTarget
            {
                boneName = endpointJointName,
                segmentBoneName = segmentName,
                positionOffsetAtMin = min,
                positionOffsetAtMax = max
            };
        }

        private static DollRigBoneTarget ScaleTarget(string name, Vector3 minMultiplier, Vector3 maxMultiplier)
        {
            return new DollRigBoneTarget { boneName = name, scaleMultiplierAtMin = minMultiplier, scaleMultiplierAtMax = maxMultiplier };
        }

        private static DollRigBoneTarget SegmentLengthTarget(string segmentName, string endpointName, float minMultiplier, float maxMultiplier)
        {
            return new DollRigBoneTarget
            {
                boneName = segmentName,
                segmentEndBoneName = endpointName,
                useSegmentLengthScale = true,
                segmentLengthMultiplierAtMin = minMultiplier,
                segmentLengthMultiplierAtMax = maxMultiplier
            };
        }

        private static DollRigBoneTarget FaceScaleTarget(string name, string parentName, Vector3 minMultiplier, Vector3 maxMultiplier, DollFaceRegion region)
        {
            return new DollRigBoneTarget { boneName = name, segmentBoneName = parentName, scaleMultiplierAtMin = minMultiplier, scaleMultiplierAtMax = maxMultiplier, faceRegion = region };
        }

        private SkinnedMeshRenderer[] GetDollSkinnedMeshRenderers()
        {
            if (DollRoot == null) return new SkinnedMeshRenderer[0];
            SkinnedMeshRenderer[] all = DollRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            List<SkinnedMeshRenderer> result = new List<SkinnedMeshRenderer>();
            for (int i = 0; i < all.Length; i++)
            {
                SkinnedMeshRenderer renderer = all[i];
                if (renderer != null && !IsInsideEquippedAsset(renderer.transform, DollRoot)) result.Add(renderer);
            }
            return result.ToArray();
        }

        private static bool IsInsideEquippedAsset(Transform candidate, Transform root)
        {
            Transform current = candidate;
            while (current != null && current != root)
            {
                if (current.name.StartsWith("Equipped_", StringComparison.Ordinal)) return true;
                current = current.parent;
            }
            return false;
        }

        private void LogRigAvailability()
        {
            Debug.Log(GetRigReport(), this);
        }

        private static bool IsBoneUsedBySkinnedMesh(Transform target, SkinnedMeshRenderer[] renderers)
        {
            if (target == null || renderers == null) return false;
            for (int i = 0; i < renderers.Length; i++)
            {
                SkinnedMeshRenderer renderer = renderers[i];
                if (renderer == null || renderer.bones == null) continue;
                for (int j = 0; j < renderer.bones.Length; j++)
                    if (renderer.bones[j] == target) return true;
            }
            return false;
        }

        private static string GetHierarchyPath(Transform target)
        {
            if (target == null) return "<null>";
            string path = target.name;
            Transform current = target.parent;
            while (current != null)
            {
                path = current.name + "/" + path;
                current = current.parent;
            }
            return path;
        }

        private static Vector3 ClampScale(Vector3 value)
        {
            // Prevent zero/negative or absurd local scales from collapsing/inverting the rig.
            return new Vector3(Mathf.Clamp(value.x, 0.25f, 2.5f), Mathf.Clamp(value.y, 0.25f, 2.5f), Mathf.Clamp(value.z, 0.25f, 2.5f));
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }
}
