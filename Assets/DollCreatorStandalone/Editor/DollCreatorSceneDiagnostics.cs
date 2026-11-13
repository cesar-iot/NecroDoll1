#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Project.DollCreatorStandalone.Editor
{
    /// <summary>
    /// Read-only scan for invalid inputs that can make Unity's selection bounds/AABB non-finite.
    /// It does not modify scene objects, meshes, prefabs or FBX assets.
    /// </summary>
    public static class DollCreatorSceneDiagnostics
    {
        private const float MaxAbsPosition = 10000f;
        private const float MaxAbsScale = 1000f;
        private const float MaxLocalBoundsCenter = 100f;
        private const float MaxLocalBoundsSize = 100f;
        private const float MaxWorldBounds = 100000f;

        [MenuItem("Tools/Doll Creator/Diagnostics/Scan Loaded Scene for Invalid AABB Inputs (Detailed)")]
        public static void ScanLoadedScenes()
        {
            Transform[] transforms = Resources.FindObjectsOfTypeAll<Transform>();
            int checkedObjects = 0;
            int problems = 0;
            int warnings = 0;
            List<string> report = new List<string>();

            for (int i = 0; i < transforms.Length; i++)
            {
                Transform item = transforms[i];
                if (item == null) continue;
                GameObject go = item.gameObject;
                if (EditorUtility.IsPersistent(go)) continue;
                Scene scene = go.scene;
                if (!scene.IsValid() || !scene.isLoaded) continue;

                checkedObjects++;
                string path = scene.name + ": " + GetHierarchyPath(item);

                if (!IsFinite(item.localPosition) || !IsFinite(item.localRotation) || !IsFinite(item.localScale))
                {
                    problems++;
                    report.Add("TRANSFORM NON FINI — " + path + " | position=" + item.localPosition +
                               " | rotation=" + item.localRotation + " | scale=" + item.localScale);
                }
                else
                {
                    if (MaxAbs(item.localPosition) > MaxAbsPosition || MaxAbs(item.localScale) > MaxAbsScale)
                    {
                        problems++;
                        report.Add("TRANSFORM DÉMESURÉ — " + path + " | position=" + item.localPosition + " | scale=" + item.localScale);
                    }

                    Vector3 worldPosition = item.position;
                    Vector3 lossyScale = item.lossyScale;
                    if (!IsFinite(worldPosition) || MaxAbs(worldPosition) > MaxAbsPosition || !IsFinite(lossyScale))
                    {
                        problems++;
                        report.Add("TRANSFORM MONDE INVALIDE — " + path + " | worldPosition=" + worldPosition + " | lossyScale=" + lossyScale);
                    }
                }

                Renderer renderer = go.GetComponent<Renderer>();
                if (renderer != null)
                {
                    Bounds localBounds = renderer.localBounds;
                    Bounds worldBounds = renderer.bounds;
                    if (!IsValidBounds(localBounds, MaxLocalBoundsCenter, MaxLocalBoundsSize))
                    {
                        problems++;
                        report.Add("RENDERER LOCAL BOUNDS INVALIDE — " + path + " | center=" + localBounds.center + " | size=" + localBounds.size);
                    }
                    if (!IsValidBounds(worldBounds, MaxWorldBounds, MaxWorldBounds))
                    {
                        problems++;
                        report.Add("RENDERER WORLD BOUNDS INVALIDE — " + path + " | center=" + worldBounds.center + " | size=" + worldBounds.size);
                    }
                }

                MeshFilter filter = go.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                    ScanMesh(filter.sharedMesh, path, report, ref problems, ref warnings);

                SkinnedMeshRenderer skinned = go.GetComponent<SkinnedMeshRenderer>();
                if (skinned != null)
                {
                    Mesh mesh = skinned.sharedMesh;
                    if (mesh == null)
                    {
                        problems++;
                        report.Add("SKINNED MESH SANS MESH — " + path);
                    }
                    else
                    {
                        ScanMesh(mesh, path, report, ref problems, ref warnings);
                        Transform[] bones = skinned.bones;
                        if (bones == null || bones.Length == 0)
                        {
                            problems++;
                            report.Add("SKINNED MESH SANS BONES — " + path);
                        }
                        else
                        {
                            for (int b = 0; b < bones.Length; b++)
                            {
                                if (bones[b] == null)
                                {
                                    problems++;
                                    report.Add("BONE NULL — " + path + " | index=" + b);
                                }
                                else if (!IsFinite(bones[b].position) || !IsFinite(bones[b].rotation) || !IsFinite(bones[b].lossyScale))
                                {
                                    problems++;
                                    report.Add("TRANSFORM DE BONE INVALIDE — " + path + " | bone=" + GetHierarchyPath(bones[b]));
                                }
                            }
                        }

                        if (skinned.rootBone == null)
                        {
                            warnings++;
                            report.Add("AVERTISSEMENT rootBone NULL — " + path);
                        }
                        if (mesh != null && mesh.bindposes != null && bones != null && mesh.bindposes.Length != bones.Length)
                        {
                            problems++;
                            report.Add("BINDPOSES/BONES INCOHÉRENTS — " + path + " | bindposes=" + mesh.bindposes.Length + " | bones=" + bones.Length);
                        }

                        // BakeMesh checks the evaluated skin result, not just the source mesh.
                        if (mesh != null && bones != null && bones.Length > 0 && AllBonesValid(bones))
                        {
                            Mesh baked = new Mesh { name = "__DollAABBDiagnostic_Temporary" };
                            try
                            {
                                skinned.BakeMesh(baked, true);
                                ScanMesh(baked, path + " [BakeMesh]", report, ref problems, ref warnings);
                            }
                            catch (System.Exception exception)
                            {
                                problems++;
                                report.Add("BAKEMESH ÉCHOUÉ — " + path + " | " + exception.GetType().Name + ": " + exception.Message);
                            }
                            finally
                            {
                                Object.DestroyImmediate(baked);
                            }
                        }
                    }
                }

                RectTransform rect = go.GetComponent<RectTransform>();
                if (rect != null && (!IsFinite(rect.anchoredPosition3D) || !IsFinite(rect.sizeDelta)))
                {
                    problems++;
                    report.Add("RECTTRANSFORM INVALIDE — " + path + " | anchoredPosition=" + rect.anchoredPosition3D + " | sizeDelta=" + rect.sizeDelta);
                }
            }

            for (int i = 0; i < report.Count; i++)
            {
                string message = "[Doll Creator Diagnostics] " + report[i];
                if (report[i].StartsWith("AVERTISSEMENT")) Debug.LogWarning(message);
                else Debug.LogError(message);
            }

            string summary = "Transform vérifiés : " + checkedObjects + "\nAnomalies : " + problems + "\nAvertissements : " + warnings;
            if (problems == 0)
            {
                Debug.Log("[Doll Creator Diagnostics] Aucun Transform, Renderer.bounds, mesh, bone ou bindpose invalide détecté. " + summary.Replace("\n", " | "));
                EditorUtility.DisplayDialog("Doll Creator — Diagnostic AABB", "Aucune anomalie bloquante détectée.\n" + summary + "\n\nSi l'erreur continue, lance le scan pendant Play Mode juste après avoir équipé l'asset concerné.", "OK");
            }
            else
            {
                Debug.LogError("[Doll Creator Diagnostics] " + summary + ". Les objets concernés sont attachés aux entrées Console.");
                EditorUtility.DisplayDialog("Doll Creator — Diagnostic AABB", summary + "\n\nConsulte la Console et clique sur les erreurs [Doll Creator Diagnostics] pour sélectionner les objets concernés.", "OK");
            }
        }

        private static void ScanMesh(Mesh mesh, string path, List<string> report, ref int problems, ref int warnings)
        {
            if (mesh == null) return;
            Bounds bounds = mesh.bounds;
            if (!IsValidBounds(bounds, MaxLocalBoundsCenter, MaxLocalBoundsSize))
            {
                problems++;
                report.Add("MESH BOUNDS INVALIDES — " + path + " | mesh=" + mesh.name + " | center=" + bounds.center + " | size=" + bounds.size);
            }

            if (!mesh.isReadable)
            {
                warnings++;
                report.Add("AVERTISSEMENT MESH NON READABLE — vertices non inspectables — " + path + " | mesh=" + mesh.name);
                return;
            }

            Vector3[] vertices;
            try { vertices = mesh.vertices; }
            catch (System.Exception exception)
            {
                warnings++;
                report.Add("AVERTISSEMENT LECTURE VERTICES IMPOSSIBLE — " + path + " | " + exception.Message);
                return;
            }

            for (int v = 0; v < vertices.Length; v++)
            {
                if (IsFinite(vertices[v])) continue;
                problems++;
                report.Add("VERTEX NON FINI — " + path + " | mesh=" + mesh.name + " | vertex=" + v + " | value=" + vertices[v]);
                break;
            }
        }

        private static bool AllBonesValid(Transform[] bones)
        {
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] == null || !IsFinite(bones[i].position) || !IsFinite(bones[i].rotation) || !IsFinite(bones[i].lossyScale)) return false;
            return true;
        }

        private static bool IsValidBounds(Bounds bounds, float maxCenter, float maxSize)
        {
            return IsFinite(bounds.center) && IsFinite(bounds.size) &&
                   MaxAbs(bounds.center) <= maxCenter && MaxAbs(bounds.size) <= maxSize &&
                   bounds.size.x >= 0f && bounds.size.y >= 0f && bounds.size.z >= 0f;
        }

        private static string GetHierarchyPath(Transform item)
        {
            string path = item != null ? item.name : "<null>";
            Transform parent = item != null ? item.parent : null;
            while (parent != null)
            {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }
            return path;
        }

        private static float MaxAbs(Vector3 value) => Mathf.Max(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        private static bool IsFinite(Quaternion value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z) && IsFinite(value.w);
    }
}
#endif
