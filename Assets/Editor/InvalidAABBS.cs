// Unity 6 Editor diagnostic for Invalid AABB / NaN bounds in SkinnedMeshRenderer and rig transforms.
// Install: rename to InvalidAABBScanner.cs and place in Assets/Editor/.
// Menu: Tools > Diagnostics > Scan Rig Rotations, Mesh and Skinned Bounds
// This tool is READ-ONLY. It does not change scenes, prefabs, meshes, bones or bounds.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class InvalidAABBScanner
{
    private const float SuspiciousMagnitude = 10000000f;
    private const string ReportPath = "Assets/InvalidAABBScanReport.txt";
    private static readonly List<string> reportLines = new List<string>();
    private static readonly HashSet<string> uniqueIssues = new HashSet<string>();
    private static int scannedObjects;
    private static int issueCount;

    [MenuItem("Tools/Diagnostics/Scan Rig Rotations, Mesh and Skinned Bounds")]
    public static void ScanOpenScenesAndPrefabs()
    {
        reportLines.Clear();
        uniqueIssues.Clear();
        scannedObjects = 0;
        issueCount = 0;
        reportLines.Add("Invalid AABB / Skinned Rig Diagnostic (READ-ONLY)");
        reportLines.Add("Date: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        reportLines.Add("Checks Transform position/scale/rotation/matrices, Renderer bounds, SkinnedMeshRenderer local bounds, mesh bounds, bone references and (when bounds are bad) mesh vertices/bindposes.");
        reportLines.Add("");

        for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            Scene scene = SceneManager.GetSceneAt(sceneIndex);
            if (!scene.IsValid() || !scene.isLoaded) continue;
            foreach (GameObject root in scene.GetRootGameObjects())
                ScanHierarchy(root, "Scene '" + scene.name + "'");
        }

        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
        foreach (string guid in prefabGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid).Replace('\\', '/');
            if (IsLegacyExample(path)) continue;

            GameObject prefabRoot = null;
            try
            {
                prefabRoot = PrefabUtility.LoadPrefabContents(path);
                if (prefabRoot != null) ScanHierarchy(prefabRoot, "Prefab '" + path + "'");
            }
            catch (Exception ex)
            {
                Report("Prefab '" + path + "'", "Could not scan prefab: " + ex.Message);
            }
            finally
            {
                if (prefabRoot != null) PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        string summary = "Finished: " + issueCount + " unique suspicious item(s), " + scannedObjects + " objects scanned. See " + ReportPath + ".";
        reportLines.Insert(3, summary);
        try
        {
            File.WriteAllLines(ReportPath, reportLines, Encoding.UTF8);
            AssetDatabase.Refresh();
            Debug.Log("[InvalidAABBScanner] " + summary + " Full report: " + ReportPath);
        }
        catch (Exception ex)
        {
            Debug.LogError("[InvalidAABBScanner] Unable to write report: " + ex.Message);
            Debug.Log("[InvalidAABBScanner] " + summary);
        }
    }

    private static bool IsLegacyExample(string path)
    {
        return path.IndexOf("/Examples & Extras/", StringComparison.OrdinalIgnoreCase) >= 0 ||
               path.IndexOf("/TextMesh Pro/Examples", StringComparison.OrdinalIgnoreCase) >= 0 ||
               path.IndexOf("/Samples/", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static void ScanHierarchy(GameObject root, string ownerLabel)
    {
        if (root == null) return;
        var stack = new Stack<Transform>();
        stack.Push(root.transform);
        while (stack.Count > 0)
        {
            Transform t = stack.Pop();
            if (t == null) continue;
            scannedObjects++;
            string label = ownerLabel + " / " + BuildPath(t);

            CheckVector(label, "Transform.localPosition", t.localPosition);
            CheckVector(label, "Transform.position", t.position);
            CheckVector(label, "Transform.localScale", t.localScale);
            CheckVector(label, "Transform.lossyScale", t.lossyScale);
            CheckQuaternion(label, "Transform.localRotation", t.localRotation);
            CheckQuaternion(label, "Transform.rotation", t.rotation);
            CheckMatrix(label, "Transform.localToWorldMatrix", t.localToWorldMatrix);

            foreach (Renderer renderer in t.GetComponents<Renderer>())
            {
                if (renderer == null) continue;
                Bounds worldBounds = renderer.bounds;
                bool worldBad = CheckBounds(label + " / " + renderer.GetType().Name, "Renderer.bounds", worldBounds);

                SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
                if (skinned != null)
                {
                    Bounds localBounds = skinned.localBounds;
                    bool localBad = CheckBounds(label + " / SkinnedMeshRenderer", "SkinnedMeshRenderer.localBounds", localBounds);
                    Mesh mesh = skinned.sharedMesh;
                    if (mesh == null)
                    {
                        Report(label + " / SkinnedMeshRenderer", "sharedMesh is NULL.");
                    }
                    else
                    {
                        bool meshBad = CheckBounds(label + " / SkinnedMeshRenderer", "sharedMesh.bounds", mesh.bounds);
                        if (worldBad || localBad || meshBad)
                            ScanMeshData(label + " / SkinnedMeshRenderer / Mesh '" + mesh.name + "'", mesh);
                    }

                    if (skinned.rootBone == null)
                        Report(label + " / SkinnedMeshRenderer", "rootBone is NULL.");
                    else
                    {
                        CheckQuaternion(label + " / rootBone '" + BuildPath(skinned.rootBone) + "'", "Transform.localRotation", skinned.rootBone.localRotation);
                        CheckVector(label + " / rootBone '" + BuildPath(skinned.rootBone) + "'", "Transform.localPosition", skinned.rootBone.localPosition);
                        CheckVector(label + " / rootBone '" + BuildPath(skinned.rootBone) + "'", "Transform.lossyScale", skinned.rootBone.lossyScale);
                        CheckMatrix(label + " / rootBone '" + BuildPath(skinned.rootBone) + "'", "Transform.localToWorldMatrix", skinned.rootBone.localToWorldMatrix);
                    }

                    Transform[] bones = skinned.bones;
                    int nullBones = 0;
                    for (int i = 0; i < bones.Length; i++)
                    {
                        Transform bone = bones[i];
                        if (bone == null)
                        {
                            nullBones++;
                            continue;
                        }
                        string boneLabel = label + " / bone[" + i + "] '" + BuildPath(bone) + "'";
                        if (!IsFinite(bone.localRotation) || bone.localRotation.x * bone.localRotation.x + bone.localRotation.y * bone.localRotation.y + bone.localRotation.z * bone.localRotation.z + bone.localRotation.w * bone.localRotation.w < 1e-10f)
                            CheckQuaternion(boneLabel, "Transform.localRotation", bone.localRotation);
                        CheckVector(boneLabel, "Transform.localPosition", bone.localPosition);
                        CheckVector(boneLabel, "Transform.localScale", bone.localScale);
                        CheckMatrix(boneLabel, "Transform.localToWorldMatrix", bone.localToWorldMatrix);
                    }
                    if (nullBones > 0) Report(label + " / SkinnedMeshRenderer", "bones array has " + nullBones + " NULL reference(s) out of " + bones.Length + ".");
                }
            }

            for (int i = t.childCount - 1; i >= 0; i--) stack.Push(t.GetChild(i));
        }
    }

    private static void ScanMeshData(string label, Mesh mesh)
    {
        try
        {
            Bounds b = mesh.bounds;
            CheckBounds(label, "Mesh.bounds", b);
            Vector3[] vertices = mesh.vertices;
            int badVertices = 0;
            Vector3 firstBad = Vector3.zero;
            int firstIndex = -1;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 v = vertices[i];
                if (!IsFinite(v) || Mathf.Abs(v.x) > SuspiciousMagnitude || Mathf.Abs(v.y) > SuspiciousMagnitude || Mathf.Abs(v.z) > SuspiciousMagnitude)
                {
                    if (badVertices == 0) { firstBad = v; firstIndex = i; }
                    badVertices++;
                }
            }
            if (badVertices > 0) Report(label, "Mesh vertices contain " + badVertices + " suspicious value(s); first vertex[" + firstIndex + "]=" + firstBad + ".");

            Matrix4x4[] bindposes = mesh.bindposes;
            for (int i = 0; i < bindposes.Length; i++)
                if (!IsFinite(bindposes[i])) Report(label, "Mesh bindpose[" + i + "] contains NaN/Infinity.");
        }
        catch (Exception ex)
        {
            Report(label, "Could not read mesh vertices/bindposes (mesh may not be readable): " + ex.Message);
        }
    }

    private static bool CheckBounds(string label, string property, Bounds b)
    {
        bool bad = !IsFinite(b.center) || !IsFinite(b.size) || IsSuspicious(b.extents.x) || IsSuspicious(b.extents.y) || IsSuspicious(b.extents.z);
        if (bad) Report(label + " / " + property, "center=" + b.center + ", size=" + b.size + ", extents=" + b.extents + ".");
        return bad;
    }

    private static void CheckVector(string label, string property, Vector3 v)
    {
        if (!IsFinite(v)) Report(label + " / " + property, "Contains NaN/Infinity: " + v);
        else if (IsSuspicious(v.x) || IsSuspicious(v.y) || IsSuspicious(v.z)) Report(label + " / " + property, "Contains unusually large values: " + v);
    }

    private static void CheckQuaternion(string label, string property, Quaternion q)
    {
        bool finite = IsFinite(q.x) && IsFinite(q.y) && IsFinite(q.z) && IsFinite(q.w);
        float sqr = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
        if (!finite || sqr < 1e-10f) Report(label + " / " + property, "Invalid quaternion: " + q + " (sqrMagnitude=" + sqr + ").");
    }

    private static void CheckMatrix(string label, string property, Matrix4x4 m)
    {
        if (!IsFinite(m)) Report(label + " / " + property, "Contains NaN/Infinity.");
    }

    private static bool IsFinite(Vector3 v) => IsFinite(v.x) && IsFinite(v.y) && IsFinite(v.z);
    private static bool IsFinite(Quaternion q) => IsFinite(q.x) && IsFinite(q.y) && IsFinite(q.z) && IsFinite(q.w);
    private static bool IsFinite(Matrix4x4 m)
    {
        for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) if (!IsFinite(m[r, c])) return false;
        return true;
    }
    private static bool IsFinite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    private static bool IsSuspicious(float f) => !IsFinite(f) || Mathf.Abs(f) > SuspiciousMagnitude;

    private static void Report(string key, string details)
    {
        string line = key + ": " + details;
        if (!uniqueIssues.Add(line)) return;
        issueCount++;
        reportLines.Add(line);
        Debug.LogError("[InvalidAABBScanner] " + line);
    }

    private static string BuildPath(Transform t)
    {
        if (t == null) return "<null>";
        string path = t.name;
        Transform parent = t.parent;
        while (parent != null) { path = parent.name + "/" + path; parent = parent.parent; }
        return path;
    }
}
#endif
