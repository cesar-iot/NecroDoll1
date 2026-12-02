#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Project.DollCreatorStandalone;

namespace Project.DollCreatorStandalone.Editor
{
    public sealed class DollCreatorSceneBuilder : EditorWindow
    {
        private GameObject dollModelAsset;
        private bool disableAnimators = true;
        private bool addFloor = true;
        private float previewFrontYaw = 180f;
        private string sceneFileName = "DollCreator_Standalone.unity";

        [MenuItem("Tools/Doll Creator/Advanced/Generate NEW Standalone Scene (One-Time)")]
        public static void OpenWindow()
        {
            DollCreatorSceneBuilder window = GetWindow<DollCreatorSceneBuilder>("Doll Creator Setup");
            window.minSize = new Vector2(440f, 350f);
            window.Show();
        }

        private void OnEnable()
        {
            if (dollModelAsset == null && Selection.activeObject is GameObject)
                dollModelAsset = Selection.activeObject as GameObject;
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("DOLL — Character Creator autonome", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Génère une NOUVELLE scène autonome, une seule fois. La scène DollCreator_Standalone fournie est déjà configurée : ouvre-la directement et ne relance pas ce générateur pour l'utilisation quotidienne.", MessageType.Info);

            dollModelAsset = (GameObject)EditorGUILayout.ObjectField("Doll FBX / Prefab", dollModelAsset, typeof(GameObject), false);
            sceneFileName = EditorGUILayout.TextField("Nom de scène", sceneFileName);
            disableAnimators = EditorGUILayout.ToggleLeft("Désactiver les Animator pour tester les articulations", disableAnimators);
            addFloor = EditorGUILayout.ToggleLeft("Ajouter un sol de présentation", addFloor);
            previewFrontYaw = EditorGUILayout.Slider("Angle frontal de Doll", previewFrontYaw, -180f, 180f);

            EditorGUILayout.Space(10f);
            using (new EditorGUI.DisabledScope(dollModelAsset == null))
            {
                if (GUILayout.Button("CRÉER LA SCÈNE DOLL CREATOR", GUILayout.Height(38f)))
                    BuildScene();
            }

            EditorGUILayout.Space(8f);
            EditorGUILayout.HelpBox("Usage normal : ouvrir Assets/DollCreatorStandalone/Scenes/DollCreator_Standalone.unity et appuyer sur Play. Le générateur n'est requis que si tu veux créer une seconde scène entièrement neuve.", MessageType.Warning);
            EditorGUILayout.HelpBox("Sélectionne le FBX racine de Doll dans le Project. Le générateur ajoute un contrôleur de rig, une caméra orbitale et une interface UGUI de test.", MessageType.None);
        }

        private void BuildScene()
        {
            if (dollModelAsset == null)
            {
                EditorUtility.DisplayDialog("Doll Creator", "Assigne le FBX ou prefab de Doll.", "OK");
                return;
            }

            EnsureFolder("Assets/DollCreatorStandalone");
            EnsureFolder("Assets/DollCreatorStandalone/Scenes");
            string safeName = string.IsNullOrWhiteSpace(sceneFileName) ? "DollCreator_Standalone.unity" : sceneFileName.Trim();
            if (!safeName.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)) safeName += ".unity";
            string scenePath = EditorUtility.SaveFilePanelInProject("Enregistrer la scène Doll Creator", safeName, "unity", "Choisis où enregistrer la scène de test.", "Assets/DollCreatorStandalone/Scenes");
            if (string.IsNullOrEmpty(scenePath)) return;

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                GameObject doll = InstantiateModel(dollModelAsset);
                if (doll == null) throw new InvalidOperationException("Impossible d'instancier le FBX / prefab Doll sélectionné.");
                doll.name = "Doll_Preview";
                doll.transform.position = Vector3.zero;
                doll.transform.rotation = Quaternion.identity;

                // Validate the imported hierarchy before asking Unity to calculate renderer bounds.
                // This catches corrupt FBX transforms early and prevents invalid AABB assertions.
                ValidatePreviewHierarchy(doll);

                DollCreatorRendererBoundsGuard boundsGuard = doll.GetComponent<DollCreatorRendererBoundsGuard>();
                if (boundsGuard == null) boundsGuard = doll.AddComponent<DollCreatorRendererBoundsGuard>();
                boundsGuard.SanitizeNow();

                SkinnedMeshRenderer[] importedSkins = doll.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (importedSkins.Length == 0)
                    Debug.LogWarning("[Doll Creator] Aucun SkinnedMeshRenderer trouvé. La scène sera créée, mais le mesh ne suivra pas les bones tant que le skinning ne sera pas configuré.", doll);

                if (disableAnimators)
                {
                    Animator[] animators = doll.GetComponentsInChildren<Animator>(true);
                    for (int i = 0; i < animators.Length; i++) animators[i].enabled = false;
                }

                DollRigMorphController rigController = doll.GetComponent<DollRigMorphController>();
                if (rigController == null) rigController = doll.AddComponent<DollRigMorphController>();
                rigController.ConfigureDefaultRigProfile();
                rigController.SetDollRoot(doll.transform);

                Bounds bounds = GetCharacterBounds(doll);
                if (!IsReasonableWorldBounds(bounds))
                {
                    Vector3 safeCenter = IsFinite(doll.transform.position) ? doll.transform.position + Vector3.up * 0.9f : Vector3.up * 0.9f;
                    bounds = new Bounds(safeCenter, new Vector3(0.6f, 1.8f, 0.6f));
                    Debug.LogWarning("[Doll Creator] Bounds du personnage invalides ou démesurés. Cadrage de secours utilisé.", doll);
                }

                GameObject pivotObject = new GameObject("Doll_Preview_Pivot");
                pivotObject.transform.SetParent(doll.transform, true);
                pivotObject.transform.position = bounds.center;

                GameObject cameraObject = new GameObject("Doll_Preview_Camera");
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.tag = "MainCamera";
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.075f, 0.075f, 0.09f, 1f);
                camera.fieldOfView = 34f;
                camera.nearClipPlane = 0.05f;
                camera.farClipPlane = 100f;
                float modelHeight = Mathf.Clamp(bounds.size.y, 0.5f, 10f);
                float previewDistance = Mathf.Clamp(modelHeight * 1.65f, 2.6f, 16f);

                DollCreatorOrbitCamera orbit = cameraObject.AddComponent<DollCreatorOrbitCamera>();
                orbit.targetCamera = camera;
                orbit.target = pivotObject.transform;
                orbit.distance = previewDistance;
                orbit.minDistance = Mathf.Clamp(modelHeight * 0.45f, 0.45f, 5f);
                orbit.maxDistance = Mathf.Clamp(modelHeight * 3.0f, orbit.minDistance + 0.5f, 30f);
                orbit.yaw = IsFinite(previewFrontYaw) ? Mathf.Clamp(previewFrontYaw, -180f, 180f) : 180f;
                orbit.pitch = 4f;
                orbit.ApplyPose();

                CreateLighting();
                // The floor is placed once during initial scene generation only.
                // No grounding component is attached: authors can move Doll and the floor freely.
                // Runtime morph sliders never translate the Doll root.
                if (addFloor) CreateFloor(bounds);
                BuildCanvas(rigController, orbit, doll.transform, previewFrontYaw);

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, scenePath);
                Selection.activeGameObject = doll;
                EditorGUIUtility.PingObject(doll);

                Debug.Log("[Doll Creator] Scène autonome créée : " + scenePath + "\n" + rigController.GetRigReport());
                EditorUtility.DisplayDialog("Doll Creator", "Scène créée. Ouvre-la et lance Play Mode. Les sliders faciaux resteront désactivés tant que les bones DEF_* ne sont pas présents dans le FBX.", "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Doll Creator — Erreur", exception.Message, "OK");
            }
        }


        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = System.IO.Path.GetDirectoryName(assetPath).Replace("\\", "/");
            string folderName = System.IO.Path.GetFileName(assetPath);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folderName);
        }

        private static GameObject InstantiateModel(GameObject modelAsset)
        {
            if (PrefabUtility.IsPartOfPrefabAsset(modelAsset))
            {
                GameObject instance = PrefabUtility.InstantiatePrefab(modelAsset) as GameObject;
                if (instance != null) return instance;
            }
            return UnityEngine.Object.Instantiate(modelAsset);
        }

        private static Bounds GetCharacterBounds(GameObject root)
        {
            Vector3 fallbackCenter = root != null && IsFinite(root.transform.position)
                ? root.transform.position + Vector3.up * 0.9f
                : Vector3.up * 0.9f;
            Bounds fallback = new Bounds(fallbackCenter, new Vector3(0.6f, 1.8f, 0.6f));
            if (root == null) return fallback;

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool found = false;
            Vector3 min = Vector3.zero;
            Vector3 max = Vector3.zero;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;

                Bounds worldBounds;
                if (!TryGetActualWorldBounds(renderer, out worldBounds))
                {
                    Debug.LogWarning("[Doll Creator] Renderer ignoré pour le calcul du sol/cadrage : " + GetHierarchyPath(renderer.transform), renderer);
                    continue;
                }

                if (!IsReasonableWorldBounds(worldBounds)) continue;
                Vector3 rendererMin = worldBounds.min;
                Vector3 rendererMax = worldBounds.max;
                if (!found)
                {
                    min = rendererMin;
                    max = rendererMax;
                    found = true;
                }
                else
                {
                    min = Vector3.Min(min, rendererMin);
                    max = Vector3.Max(max, rendererMax);
                }
            }

            if (!found) return fallback;
            Bounds combined = new Bounds((min + max) * 0.5f, max - min);
            return IsReasonableWorldBounds(combined) ? combined : fallback;
        }

        private static bool TryGetActualWorldBounds(Renderer renderer, out Bounds worldBounds)
        {
            worldBounds = new Bounds(Vector3.zero, Vector3.zero);
            if (renderer == null) return false;

            if (renderer is SkinnedMeshRenderer skinned)
            {
                Mesh baked = new Mesh();
                baked.name = "__DollCreatorBoundsBake_Temporary";
                try
                {
                    // Measure the actual deformed vertices rather than the corners of an AABB.
                    // This prevents an oversized/underestimated renderer bound from placing the floor incorrectly.
                    skinned.BakeMesh(baked, true);
                    Vector3[] vertices = baked.vertices;
                    if (vertices == null || vertices.Length == 0) return false;

                    Matrix4x4 localToWorld = skinned.transform.localToWorldMatrix;
                    Vector3 min = Vector3.zero;
                    Vector3 max = Vector3.zero;
                    bool foundVertex = false;
                    for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
                    {
                        Vector3 worldVertex = localToWorld.MultiplyPoint3x4(vertices[vertexIndex]);
                        if (!IsFinite(worldVertex) || MaxAbsComponent(worldVertex) > 10000f) continue;
                        if (!foundVertex)
                        {
                            min = max = worldVertex;
                            foundVertex = true;
                        }
                        else
                        {
                            min = Vector3.Min(min, worldVertex);
                            max = Vector3.Max(max, worldVertex);
                        }
                    }

                    if (!foundVertex) return false;
                    worldBounds = new Bounds((min + max) * 0.5f, max - min);
                    return IsReasonableWorldBounds(worldBounds);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Doll Creator] BakeMesh a échoué sur " + GetHierarchyPath(renderer.transform) + " : " + exception.Message, renderer);
                    return false;
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(baked);
                }
            }

            // Static renderers can use their calculated world bounds directly.
            worldBounds = renderer.bounds;
            return IsReasonableWorldBounds(worldBounds);
        }

        private static void ValidatePreviewHierarchy(GameObject root)
        {
            if (root == null) throw new InvalidOperationException("Le modèle Doll est absent.");
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform item = transforms[i];
                if (item == null) continue;

                if (!IsFinite(item.localPosition) || !IsFinite(item.localRotation) || !IsFinite(item.localScale))
                    throw new InvalidOperationException("Transform non fini dans le FBX Doll : " + GetHierarchyPath(item) + ". Vérifie position, rotation et scale dans Blender/Unity.");

                if (MaxAbsComponent(item.localPosition) > 10000f || MaxAbsComponent(item.localScale) > 1000f)
                    throw new InvalidOperationException("Transform démesuré dans le FBX Doll : " + GetHierarchyPath(item) + ". Position locale max 10000 et scale absolu max 1000 sont autorisés pour la scène de preview.");

                float rotationMagnitude = item.localRotation.x * item.localRotation.x + item.localRotation.y * item.localRotation.y + item.localRotation.z * item.localRotation.z + item.localRotation.w * item.localRotation.w;
                if (!IsFinite(rotationMagnitude) || rotationMagnitude < 0.000001f)
                    throw new InvalidOperationException("Rotation quaternion invalide sur : " + GetHierarchyPath(item));

                Vector3 worldScale = item.lossyScale;
                if (!IsFinite(item.position) || MaxAbsComponent(item.position) > 10000f ||
                    !IsFinite(worldScale) || MaxAbsComponent(worldScale) > 1000f)
                    throw new InvalidOperationException("Transform monde invalide ou trop éloigné : " + GetHierarchyPath(item));

                Matrix4x4 worldMatrix = item.localToWorldMatrix;
                for (int row = 0; row < 4; row++)
                {
                    for (int column = 0; column < 4; column++)
                    {
                        if (!IsFinite(worldMatrix[row, column]))
                            throw new InvalidOperationException("Matrice de transformation invalide : " + GetHierarchyPath(item));
                    }
                }
            }
        }

        private static bool IsReasonableLocalBounds(Bounds bounds)
        {
            if (!IsFinite(bounds.center) || !IsFinite(bounds.size)) return false;
            if (MaxAbsComponent(bounds.center) > 100f || MaxAbsComponent(bounds.size) > 50f) return false;
            return bounds.size.x >= 0f && bounds.size.y >= 0f && bounds.size.z >= 0f;
        }

        private static bool IsReasonableWorldBounds(Bounds bounds)
        {
            return IsFinite(bounds.center) && IsFinite(bounds.size) &&
                   MaxAbsComponent(bounds.center) <= 10000f &&
                   MaxAbsComponent(bounds.size) <= 50f &&
                   bounds.size.sqrMagnitude >= 0.0001f;
        }

        private static float MaxAbsComponent(Vector3 value)
        {
            return Mathf.Max(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        }

        private static string GetHierarchyPath(Transform item)
        {
            if (item == null) return "<null>";
            string path = item.name;
            Transform parent = item.parent;
            while (parent != null)
            {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }
            return path;
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(Quaternion value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z) && IsFinite(value.w);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void CreateLighting()
        {
            GameObject keyLight = new GameObject("Doll_Key_Light");
            Light key = keyLight.AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.25f;
            key.color = new Color(1f, 0.91f, 0.82f);
            keyLight.transform.rotation = Quaternion.Euler(35f, -28f, 0f);

            GameObject fillLight = new GameObject("Doll_Fill_Light");
            Light fill = fillLight.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.55f;
            fill.color = new Color(0.72f, 0.82f, 1f);
            fillLight.transform.rotation = Quaternion.Euler(20f, 145f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.28f, 0.28f, 0.32f);
        }

        private static GameObject CreateFloor(Bounds bounds)
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Doll_Preview_Floor";
            // Keep the primitive collider: the floor is both visible and physically solid.
            floor.transform.position = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            float size = Mathf.Max(2f, Mathf.Max(bounds.size.x, bounds.size.z) * 2.5f);
            floor.transform.localScale = new Vector3(size / 10f, 1f, size / 10f);
            floor.isStatic = true;
            Renderer renderer = floor.GetComponent<Renderer>();
            if (renderer != null)
            {
                Material material = GetOrCreateFloorMaterial();
                if (material != null) renderer.sharedMaterial = material;
            }
            return floor;
        }


        private static Material GetOrCreateFloorMaterial()
        {
            const string folder = "Assets/DollCreatorStandalone/Generated";
            const string path = folder + "/DollPreviewFloor.mat";
            if (!AssetDatabase.IsValidFolder(folder))
            {
                if (!AssetDatabase.IsValidFolder("Assets/DollCreatorStandalone"))
                    AssetDatabase.CreateFolder("Assets", "DollCreatorStandalone");
                AssetDatabase.CreateFolder("Assets/DollCreatorStandalone", "Generated");
            }

            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return null;

            Material material = new Material(shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", new Color(0.15f, 0.15f, 0.18f));
            else if (material.HasProperty("_Color")) material.SetColor("_Color", new Color(0.15f, 0.15f, 0.18f));
            AssetDatabase.CreateAsset(material, path);
            AssetDatabase.SaveAssets();
            return material;
        }

        private static void BuildCanvas(DollRigMorphController rigController, DollCreatorOrbitCamera orbit, Transform dollRoot, float frontYaw)
        {
            GameObject canvasObject = new GameObject("DollCreatorCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            EnsureEventSystem();
            Sprite backgroundSprite = GetUiSprite("UI/Skin/Background.psd");
            Sprite uiSprite = GetUiSprite("UI/Skin/UISprite.psd");
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
            {
                Debug.LogError("[Doll Creator] Impossible de charger LegacyRuntime.ttf. La scène est créée sans interface.");
                return;
            }

            GameObject previewArea = CreateUIObject("Preview_Orbit_Area", canvasObject.transform);
            RectTransform previewRect = previewArea.GetComponent<RectTransform>();
            previewRect.anchorMin = Vector2.zero;
            previewRect.anchorMax = new Vector2(0.68f, 1f);
            previewRect.offsetMin = Vector2.zero;
            previewRect.offsetMax = Vector2.zero;
            Image previewImage = previewArea.AddComponent<Image>();
            previewImage.sprite = uiSprite;
            previewImage.color = new Color(1f, 1f, 1f, 0.015f);
            previewImage.raycastTarget = true;
            DollCreatorOrbitInput orbitInput = previewArea.AddComponent<DollCreatorOrbitInput>();
            orbitInput.orbitCamera = orbit;

            Text title = CreateText("DOLL_TITLE", canvasObject.transform, font, 30, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
            SetRect(title.rectTransform, new Vector2(0.035f, 0.91f), new Vector2(0.62f, 0.99f), Vector2.zero, Vector2.zero);
            title.text = "D O L L   /   CHARACTER DESIGN";
            Text subtitle = CreateText("DOLL_SUBTITLE", canvasObject.transform, font, 15, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.76f, 0.78f, 0.82f));
            SetRect(subtitle.rectTransform, new Vector2(0.037f, 0.875f), new Vector2(0.62f, 0.925f), Vector2.zero, Vector2.zero);
            subtitle.text = "STANDALONE CHARACTER CREATOR";

            GameObject sidePanel = CreateUIObject("Customization_Panel", canvasObject.transform);
            RectTransform sideRect = sidePanel.GetComponent<RectTransform>();
            sideRect.anchorMin = new Vector2(0.68f, 0f);
            sideRect.anchorMax = Vector2.one;
            sideRect.offsetMin = Vector2.zero;
            sideRect.offsetMax = Vector2.zero;
            Image sideImage = sidePanel.AddComponent<Image>();
            sideImage.sprite = backgroundSprite;
            sideImage.color = new Color(0.055f, 0.06f, 0.075f, 0.97f);
            sideImage.raycastTarget = false;

            Text panelTitle = CreateText("PANEL_TITLE", sidePanel.transform, font, 23, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
            SetRect(panelTitle.rectTransform, new Vector2(0.045f, 0.92f), new Vector2(0.955f, 0.99f), Vector2.zero, Vector2.zero);
            panelTitle.text = "PERSONNALISATION";

            // Main pages. The requested order is important and is kept left-to-right.
            GameObject facePage = CreateScrollPage("FACE_PAGE", sidePanel.transform, backgroundSprite, uiSprite, font, rigController, "Visage");
            SetRect(facePage.GetComponent<RectTransform>(), new Vector2(0.035f, 0.16f), new Vector2(0.965f, 0.82f), Vector2.zero, Vector2.zero);

            GameObject eyesPage = CreateUIObject("EYES_PAGE", sidePanel.transform);
            Image eyesBg = eyesPage.AddComponent<Image>(); eyesBg.sprite = backgroundSprite; eyesBg.color = new Color(0.08f, 0.085f, 0.1f, 0.35f); eyesBg.raycastTarget = false;
            SetRect(eyesPage.GetComponent<RectTransform>(), new Vector2(0.035f, 0.16f), new Vector2(0.965f, 0.82f), Vector2.zero, Vector2.zero);
            GameObject eyesSliders = CreateScrollPage("EYES_SLIDERS", eyesPage.transform, backgroundSprite, uiSprite, font, rigController, "Yeux");
            SetRect(eyesSliders.GetComponent<RectTransform>(), new Vector2(0.015f, 0.43f), new Vector2(0.985f, 0.99f), Vector2.zero, Vector2.zero);
            GameObject eyesWheel = CreateColorWheelBlock("EYES_COLOR_WHEEL", eyesPage.transform, font, uiSprite, "eyes", "COULEUR DES IRIS");
            SetRect(eyesWheel.GetComponent<RectTransform>(), new Vector2(0.04f, 0.015f), new Vector2(0.96f, 0.415f), Vector2.zero, Vector2.zero);

            GameObject bodyPage = CreateUIObject("BODY_PAGE", sidePanel.transform);
            Image bodyBg = bodyPage.AddComponent<Image>(); bodyBg.sprite = backgroundSprite; bodyBg.color = new Color(0.08f, 0.085f, 0.1f, 0.35f); bodyBg.raycastTarget = false;
            SetRect(bodyPage.GetComponent<RectTransform>(), new Vector2(0.035f, 0.16f), new Vector2(0.965f, 0.82f), Vector2.zero, Vector2.zero);
            GameObject bodySliders = CreateScrollPage("BODY_SLIDERS", bodyPage.transform, backgroundSprite, uiSprite, font, rigController, "Corps");
            SetRect(bodySliders.GetComponent<RectTransform>(), new Vector2(0.015f, 0.39f), new Vector2(0.985f, 0.99f), Vector2.zero, Vector2.zero);
            GameObject bodyWheel = CreateColorWheelBlock("SKIN_COLOR_WHEEL", bodyPage.transform, font, uiSprite, "skin", "COULEUR DE PEAU");
            SetRect(bodyWheel.GetComponent<RectTransform>(), new Vector2(0.04f, 0.015f), new Vector2(0.96f, 0.375f), Vector2.zero, Vector2.zero);

            GameObject clothingPage = CreateInventoryPage("CLOTHING_PAGE", sidePanel.transform, backgroundSprite, font,
                out RectTransform clothingGrid, out Text clothingEmpty);
            SetRect(clothingPage.GetComponent<RectTransform>(), new Vector2(0.035f, 0.16f), new Vector2(0.965f, 0.82f), Vector2.zero, Vector2.zero);
            GameObject clothingWheel = CreateColorWheelBlock("CLOTHING_COLOR_WHEEL", clothingPage.transform, font, uiSprite, "clothing", "COULEUR VÊTEMENTS / ACCESSOIRES");
            SetRect(clothingWheel.GetComponent<RectTransform>(), new Vector2(0.04f, 0.015f), new Vector2(0.96f, 0.245f), Vector2.zero, Vector2.zero);

            GameObject accessoriesPage = CreateInventoryPage("ACCESSORIES_PAGE", sidePanel.transform, backgroundSprite, font,
                out RectTransform accessoriesGrid, out Text accessoriesEmpty);
            SetRect(accessoriesPage.GetComponent<RectTransform>(), new Vector2(0.035f, 0.16f), new Vector2(0.965f, 0.82f), Vector2.zero, Vector2.zero);
            GameObject accessoriesWheel = CreateColorWheelBlock("HAIR_COLOR_WHEEL", accessoriesPage.transform, font, uiSprite, "hair", "COULEUR DES CHEVEUX");
            SetRect(accessoriesWheel.GetComponent<RectTransform>(), new Vector2(0.04f, 0.015f), new Vector2(0.96f, 0.245f), Vector2.zero, Vector2.zero);

            // Keep the main manager on Doll itself so every scene-level setting is accessible from one Inspector.
            DollCreatorManager manager = dollRoot.GetComponent<DollCreatorManager>();
            if (manager == null) manager = dollRoot.gameObject.AddComponent<DollCreatorManager>();
            manager.dollRoot = dollRoot;
            manager.rigController = rigController;
            manager.previewCamera = orbit;
            manager.previewFrontYaw = IsFinite(frontYaw) ? Mathf.Clamp(frontYaw, -180f, 180f) : (orbit != null ? orbit.yaw : 180f);
            manager.facePage = facePage;
            manager.eyesPage = eyesPage;
            manager.bodyPage = bodyPage;
            manager.clothingPage = clothingPage;
            manager.accessoriesPage = accessoriesPage;
            manager.clothingInventoryGrid = clothingGrid;
            manager.clothingEmptyState = clothingEmpty;
            manager.accessoriesInventoryGrid = accessoriesGrid;
            manager.accessoriesEmptyState = accessoriesEmpty;

            // Color wheels use one reusable UI component; each page selects its channel.
            ConfigureColorWheel(eyesWheel, manager, "eyes");
            ConfigureColorWheel(bodyWheel, manager, "skin");
            ConfigureColorWheel(clothingWheel, manager, "clothing");
            ConfigureColorWheel(accessoriesWheel, manager, "hair");
            manager.eyesColorWheel = eyesWheel.GetComponent<DollCreatorColorWheelUI>();
            manager.skinColorWheel = bodyWheel.GetComponent<DollCreatorColorWheelUI>();
            manager.clothingColorWheel = clothingWheel.GetComponent<DollCreatorColorWheelUI>();
            manager.accessoriesColorWheel = accessoriesWheel.GetComponent<DollCreatorColorWheelUI>();

            GameObject[] mainTabs = new GameObject[5];
            string[] mainObjectNames = { "TAB_VISAGE", "TAB_YEUX", "TAB_CORPS", "TAB_COIFFURE", "TAB_VÊTEMENTS_ACCESSOIRES" };
            string[] mainLabels = { "VISAGE", "YEUX", "CORPS", "COIFFURE", "VÊTEMENTS + ACCESSOIRES" };
            for (int i = 0; i < mainTabs.Length; i++)
            {
                mainTabs[i] = CreateButton(mainObjectNames[i], sidePanel.transform, uiSprite, font, mainLabels[i], new Color(0.2f, 0.22f, 0.27f));
                Text tabLabel = mainTabs[i].GetComponentInChildren<Text>(true);
                if (tabLabel != null && i == 4) tabLabel.fontSize = 9;
                float left = 0.035f + i * 0.187f;
                SetRect(mainTabs[i].GetComponent<RectTransform>(), new Vector2(left, 0.84f), new Vector2(left + 0.178f, 0.91f), Vector2.zero, Vector2.zero);
            }
            // Do not call Button.onClick.AddListener from this Editor builder: runtime
            // listeners are not serialized into a saved scene. Store a binding component instead.
            BindButton(mainTabs[0], manager, DollCreatorButtonAction.ShowFace);
            BindButton(mainTabs[1], manager, DollCreatorButtonAction.ShowEyes);
            BindButton(mainTabs[2], manager, DollCreatorButtonAction.ShowBody);
            BindButton(mainTabs[3], manager, DollCreatorButtonAction.ShowHair);
            BindButton(mainTabs[4], manager, DollCreatorButtonAction.ShowClothingAccessories);

            // Wardrobe sub-tabs: clothing and accessories share one inventory page/grid.
            BindSubTab(clothingPage.transform, "SUBTAB_OUTFITS", "ENSEMBLES", 0, 5, uiSprite, font, manager, DollCreatorInventoryCategory.Outfit);
            BindSubTab(clothingPage.transform, "SUBTAB_BOTTOMS", "BAS", 1, 5, uiSprite, font, manager, DollCreatorInventoryCategory.Bottom);
            BindSubTab(clothingPage.transform, "SUBTAB_TOPS", "HAUTS", 2, 5, uiSprite, font, manager, DollCreatorInventoryCategory.Top);
            BindSubTab(clothingPage.transform, "SUBTAB_SHOES", "CHAUSSURES", 3, 5, uiSprite, font, manager, DollCreatorInventoryCategory.Shoes);
            BindSubTab(clothingPage.transform, "SUBTAB_WARDROBE_ACCESSORIES", "ACCESSOIRES", 4, 5, uiSprite, font, manager, DollCreatorInventoryCategory.Accessory);
            // The dedicated hairstyle page has no secondary tab: it shows only hair assets.


            Text statusText = CreateText("STATUS", sidePanel.transform, font, 11, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.72f, 0.75f, 0.8f));
            SetRect(statusText.rectTransform, new Vector2(0.05f, 0.105f), new Vector2(0.95f, 0.15f), Vector2.zero, Vector2.zero);
            statusText.text = "Doll Creator autonome — ajoute les bones DEF_* faciaux et les items dans DollCreatorManager.";
            statusText.horizontalOverflow = HorizontalWrapMode.Wrap;
            statusText.verticalOverflow = VerticalWrapMode.Truncate;
            manager.statusText = statusText;

            // The style controller is a separate empty scene object so the user can
            // manage typography, slider sizing and colors centrally in the Inspector.
            GameObject uiSettingsObject = new GameObject("DollCreator_UI_Settings");
            DollCreatorUITheme uiTheme = uiSettingsObject.AddComponent<DollCreatorUITheme>();
            uiTheme.SetTargetRoot(canvasObject.transform);
            manager.uiTheme = uiTheme;

            GameObject resetButton = CreateButton("RESET_BUTTON", sidePanel.transform, uiSprite, font, "RÉINITIALISER", new Color(0.22f, 0.23f, 0.27f));
            SetRect(resetButton.GetComponent<RectTransform>(), new Vector2(0.05f, 0.025f), new Vector2(0.48f, 0.09f), Vector2.zero, Vector2.zero);
            GameObject confirmButton = CreateButton("CONFIRM_BUTTON", sidePanel.transform, uiSprite, font, "VALIDER", new Color(0.27f, 0.43f, 0.34f));
            SetRect(confirmButton.GetComponent<RectTransform>(), new Vector2(0.52f, 0.025f), new Vector2(0.95f, 0.09f), Vector2.zero, Vector2.zero);
            BindButton(resetButton, manager, DollCreatorButtonAction.Reset);
            BindButton(confirmButton, manager, DollCreatorButtonAction.Confirm);

            manager.ShowBody();
        }

        private static GameObject CreateInventoryPage(string name, Transform parent, Sprite backgroundSprite, Font font,
            out RectTransform gridRoot, out Text emptyState)
        {
            GameObject page = CreateUIObject(name, parent);
            Image pageImage = page.AddComponent<Image>();
            pageImage.sprite = backgroundSprite;
            pageImage.color = new Color(0.08f, 0.085f, 0.1f, 0.35f);
            pageImage.raycastTarget = false;

            GameObject scroll = CreateUIObject(name + "_SCROLL", page.transform);
            SetRect(scroll.GetComponent<RectTransform>(), new Vector2(0.02f, 0.28f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero);
            scroll.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.08f);
            ScrollRect scrollRect = scroll.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;

            GameObject viewport = CreateUIObject(name + "_VIEWPORT", scroll.transform);
            RectTransform viewportRect = viewport.GetComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero; viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero; viewportRect.offsetMax = Vector2.zero;
            viewport.AddComponent<RectMask2D>();
            viewport.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.001f);

            GameObject grid = CreateUIObject(name + "_GRID", viewport.transform);
            gridRoot = grid.GetComponent<RectTransform>();
            gridRoot.anchorMin = new Vector2(0f, 1f);
            gridRoot.anchorMax = new Vector2(1f, 1f);
            gridRoot.pivot = new Vector2(0.5f, 1f);
            gridRoot.anchoredPosition = Vector2.zero;
            gridRoot.sizeDelta = new Vector2(0f, 100f);
            GridLayoutGroup gridLayout = grid.AddComponent<GridLayoutGroup>();
            gridLayout.cellSize = new Vector2(112f, 126f);
            gridLayout.spacing = new Vector2(8f, 8f);
            gridLayout.padding = new RectOffset(6, 6, 6, 6);
            gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gridLayout.constraintCount = 2;
            ContentSizeFitter fitter = grid.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scrollRect.viewport = viewportRect;
            scrollRect.content = gridRoot;

            emptyState = CreateText(name + "_EMPTY", page.transform, font, 13, FontStyle.Italic, TextAnchor.MiddleCenter, new Color(0.68f, 0.71f, 0.76f));
            SetRect(emptyState.rectTransform, new Vector2(0.06f, 0.43f), new Vector2(0.94f, 0.72f), Vector2.zero, Vector2.zero);
            emptyState.text = "Aucun élément dans cette catégorie.\nAjoute tes prefabs dans DollCreatorManager.";

            return page;
        }

        private static GameObject CreateColorWheelBlock(string name, Transform parent, Font font, Sprite uiSprite, string channel, string label)
        {
            GameObject block = CreateUIObject(name, parent);
            GameObject title = CreateText(name + "_TITLE", block.transform, font, 11, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.85f, 0.88f, 0.91f)).gameObject;
            SetRect(title.GetComponent<RectTransform>(), new Vector2(0.42f, 0.72f), new Vector2(0.98f, 0.98f), Vector2.zero, Vector2.zero);
            title.GetComponent<Text>().text = label;

            GameObject squareObject = CreateUIObject(name + "_SQUARE", block.transform);
            RectTransform squareRect = squareObject.GetComponent<RectTransform>();
            squareRect.anchorMin = new Vector2(0.04f, 0.02f);
            squareRect.anchorMax = new Vector2(0.40f, 0.98f);
            squareRect.offsetMin = Vector2.zero;
            squareRect.offsetMax = Vector2.zero;
            squareObject.AddComponent<RawImage>().raycastTarget = true;

            GameObject marker = CreateUIObject(name + "_MARKER", squareObject.transform);
            RectTransform markerRect = marker.GetComponent<RectTransform>();
            markerRect.anchorMin = new Vector2(0.5f, 0.5f);
            markerRect.anchorMax = new Vector2(0.5f, 0.5f);
            markerRect.sizeDelta = new Vector2(13f, 13f);
            Image markerImage = marker.AddComponent<Image>();
            markerImage.sprite = uiSprite;
            markerImage.color = Color.white;
            markerImage.raycastTarget = false;

            GameObject hueLabel = CreateText(name + "_HUE_LABEL", block.transform, font, 12, FontStyle.Normal, TextAnchor.MiddleLeft, Color.white).gameObject;
            SetRect(hueLabel.GetComponent<RectTransform>(), new Vector2(0.43f, 0.40f), new Vector2(0.95f, 0.62f), Vector2.zero, Vector2.zero);
            hueLabel.GetComponent<Text>().text = "TEINTE (HUE)";
            GameObject sliderObject = CreateUIObject(name + "_HUE_SLIDER", block.transform);
            SetRect(sliderObject.GetComponent<RectTransform>(), new Vector2(0.43f, 0.24f), new Vector2(0.95f, 0.40f), Vector2.zero, Vector2.zero);
            Slider slider = sliderObject.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = channel == "skin" ? 0.08f : 0f;
            slider.direction = Slider.Direction.LeftToRight;

            GameObject track = CreateUIObject("Track", sliderObject.transform);
            RectTransform trackRect = track.GetComponent<RectTransform>();
            trackRect.anchorMin = new Vector2(0f, 0.35f);
            trackRect.anchorMax = new Vector2(1f, 0.65f);
            trackRect.offsetMin = Vector2.zero;
            trackRect.offsetMax = Vector2.zero;
            Image trackImage = track.AddComponent<Image>();
            trackImage.sprite = uiSprite;
            trackImage.color = Color.white;
            trackImage.raycastTarget = false;

            GameObject fillArea = CreateUIObject("Fill Area", sliderObject.transform);
            RectTransform fillAreaRect = fillArea.GetComponent<RectTransform>();
            fillAreaRect.anchorMin = new Vector2(0f, 0.35f);
            fillAreaRect.anchorMax = new Vector2(1f, 0.65f);
            fillAreaRect.offsetMin = new Vector2(2f, 0f);
            fillAreaRect.offsetMax = new Vector2(-2f, 0f);
            GameObject fill = CreateUIObject("Fill", fillArea.transform);
            RectTransform fillRect = fill.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            Image fillImage = fill.AddComponent<Image>();
            fillImage.sprite = uiSprite;
            fillImage.color = new Color(0.95f, 0.55f, 0.38f);

            GameObject handleArea = CreateUIObject("Handle Slide Area", sliderObject.transform);
            RectTransform handleAreaRect = handleArea.GetComponent<RectTransform>();
            handleAreaRect.anchorMin = Vector2.zero;
            handleAreaRect.anchorMax = Vector2.one;
            handleAreaRect.offsetMin = new Vector2(8f, 0f);
            handleAreaRect.offsetMax = new Vector2(-8f, 0f);
            GameObject handle = CreateUIObject("Handle", handleArea.transform);
            RectTransform handleRect = handle.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(16f, 16f);
            Image handleImage = handle.AddComponent<Image>();
            handleImage.sprite = uiSprite;
            handleImage.color = new Color(0.9f, 0.92f, 0.94f);
            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImage;

            DollCreatorColorWheelUI colorPicker = block.AddComponent<DollCreatorColorWheelUI>();
            colorPicker.channelId = channel;
            colorPicker.wheelImage = squareObject.GetComponent<RawImage>();
            colorPicker.wheelRect = squareRect;
            colorPicker.marker = markerRect;
            colorPicker.hueSlider = slider;
            colorPicker.channelLabel = title.GetComponent<Text>();
            return block;
        }

        private static void ConfigureColorWheel(GameObject block, DollCreatorManager manager, string channel)
        {
            DollCreatorColorWheelUI wheel = block.GetComponent<DollCreatorColorWheelUI>();
            if (wheel == null) return;
            wheel.manager = manager;
            wheel.channelId = channel;
        }

        private static void BindSubTab(Transform parent, string objectName, string label, int index, int count, Sprite sprite, Font font, DollCreatorManager manager, DollCreatorInventoryCategory category)
        {
            GameObject button = CreateButton(objectName, parent, sprite, font, label, new Color(0.18f, 0.21f, 0.25f));
            float left = 0.025f + index * (0.95f / count);
            float right = 0.025f + (index + 1) * (0.95f / count) - 0.012f;
            SetRect(button.GetComponent<RectTransform>(), new Vector2(left, 0.89f), new Vector2(right, 0.98f), Vector2.zero, Vector2.zero);

            DollCreatorButtonAction action = category == DollCreatorInventoryCategory.Hair
                ? DollCreatorButtonAction.ShowHair
                : DollCreatorButtonAction.ShowClothingCategory;
            BindButton(button, manager, action, category);
        }

        private static void BindButton(GameObject buttonObject, DollCreatorManager manager, DollCreatorButtonAction action,
            DollCreatorInventoryCategory category = DollCreatorInventoryCategory.Outfit)
        {
            if (buttonObject == null || manager == null) return;
            DollCreatorUIButtonAction binding = buttonObject.GetComponent<DollCreatorUIButtonAction>();
            if (binding == null) binding = buttonObject.AddComponent<DollCreatorUIButtonAction>();
            binding.manager = manager;
            binding.uiController = null;
            binding.action = action;
            binding.inventoryCategory = category;

            Button button = buttonObject.GetComponent<Button>();
            if (button == null) return;

            // A saved scene must contain a serialized persistent callback. Runtime-only
            // AddListener subscriptions made by an Editor builder are lost on scene reload.
            UnityEventTools.AddPersistentListener(button.onClick, binding.InvokeAction);
            EditorUtility.SetDirty(binding);
            EditorUtility.SetDirty(button);
        }

        private static GameObject CreateScrollPage(string name, Transform parent, Sprite backgroundSprite, Sprite uiSprite, Font font, DollRigMorphController rigController, string category)
        {
            GameObject scrollObject = CreateUIObject(name, parent);
            Image scrollImage = scrollObject.AddComponent<Image>();
            scrollImage.sprite = backgroundSprite;
            scrollImage.color = new Color(0.08f, 0.085f, 0.1f, 0.35f);
            scrollImage.raycastTarget = true;
            ScrollRect scrollRect = scrollObject.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 30f;

            GameObject viewport = CreateUIObject(name + "_Viewport", scrollObject.transform);
            RectTransform viewportRect = viewport.GetComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;
            Image viewportImage = viewport.AddComponent<Image>();
            viewportImage.color = new Color(1f, 1f, 1f, 0.001f);
            viewportImage.raycastTarget = true;
            viewport.AddComponent<RectMask2D>();

            GameObject content = CreateUIObject(name + "_Content", viewport.transform);
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = new Vector2(0f, 100f);
            VerticalLayoutGroup layout = content.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.spacing = 7f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            IReadOnlyList<DollRigMorphParameter> parameters = rigController.Parameters;
            for (int i = 0; i < parameters.Count; i++)
            {
                DollRigMorphParameter parameter = parameters[i];
                if (parameter == null || !string.Equals(parameter.category, category, StringComparison.Ordinal)) continue;
                CreateSliderRow(content.transform, uiSprite, font, rigController, parameter);
            }

            scrollRect.viewport = viewportRect;
            scrollRect.content = contentRect;
            return scrollObject;
        }

        private static void CreateSliderRow(Transform parent, Sprite uiSprite, Font font, DollRigMorphController controller, DollRigMorphParameter parameter)
        {
            GameObject row = CreateUIObject("SliderRow_" + parameter.id, parent);
            LayoutElement rowLayout = row.AddComponent<LayoutElement>();
            rowLayout.preferredHeight = 70f;
            rowLayout.minHeight = 70f;

            Text label = CreateText("Label", row.transform, font, 15, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.9f, 0.91f, 0.94f));
            SetRect(label.rectTransform, new Vector2(0f, 0.53f), new Vector2(0.78f, 1f), Vector2.zero, Vector2.zero);
            label.text = parameter.label;

            Text valueLabel = CreateText("Value", row.transform, font, 14, FontStyle.Normal, TextAnchor.MiddleRight, new Color(0.72f, 0.82f, 0.82f));
            SetRect(valueLabel.rectTransform, new Vector2(0.8f, 0.53f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            valueLabel.text = Mathf.RoundToInt(parameter.value).ToString();

            Text availability = CreateText("Availability", row.transform, font, 10, FontStyle.Italic, TextAnchor.MiddleLeft, new Color(1f, 0.67f, 0.38f));
            SetRect(availability.rectTransform, new Vector2(0f, 0.28f), new Vector2(1f, 0.55f), Vector2.zero, Vector2.zero);
            availability.text = string.Empty;

            GameObject sliderObject = CreateUIObject("Slider", row.transform);
            RectTransform sliderRect = sliderObject.GetComponent<RectTransform>();
            SetRect(sliderRect, new Vector2(0.01f, 0.03f), new Vector2(0.99f, 0.36f), Vector2.zero, Vector2.zero);
            Slider slider = sliderObject.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 100f;
            slider.value = parameter.value;
            slider.wholeNumbers = false;
            slider.direction = Slider.Direction.LeftToRight;

            GameObject track = CreateUIObject("Track", sliderObject.transform);
            RectTransform trackRect = track.GetComponent<RectTransform>();
            trackRect.anchorMin = new Vector2(0f, 0.35f);
            trackRect.anchorMax = new Vector2(1f, 0.65f);
            trackRect.offsetMin = Vector2.zero;
            trackRect.offsetMax = Vector2.zero;
            Image trackImage = track.AddComponent<Image>();
            trackImage.sprite = uiSprite;
            trackImage.color = new Color(0.19f, 0.2f, 0.24f);

            GameObject fillArea = CreateUIObject("Fill Area", sliderObject.transform);
            RectTransform fillAreaRect = fillArea.GetComponent<RectTransform>();
            fillAreaRect.anchorMin = new Vector2(0f, 0.35f);
            fillAreaRect.anchorMax = new Vector2(1f, 0.65f);
            fillAreaRect.offsetMin = new Vector2(2f, 0f);
            fillAreaRect.offsetMax = new Vector2(-2f, 0f);

            GameObject fill = CreateUIObject("Fill", fillArea.transform);
            RectTransform fillRect = fill.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            Image fillImage = fill.AddComponent<Image>();
            fillImage.sprite = uiSprite;
            fillImage.color = new Color(0.38f, 0.68f, 0.65f);

            GameObject handleArea = CreateUIObject("Handle Slide Area", sliderObject.transform);
            RectTransform handleAreaRect = handleArea.GetComponent<RectTransform>();
            handleAreaRect.anchorMin = Vector2.zero;
            handleAreaRect.anchorMax = Vector2.one;
            handleAreaRect.offsetMin = new Vector2(8f, 0f);
            handleAreaRect.offsetMax = new Vector2(-8f, 0f);

            GameObject handle = CreateUIObject("Handle", handleArea.transform);
            RectTransform handleRect = handle.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(18f, 18f);
            Image handleImage = handle.AddComponent<Image>();
            handleImage.sprite = uiSprite;
            handleImage.color = new Color(0.88f, 0.9f, 0.92f);

            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImage;

            DollCreatorSliderBinding binding = sliderObject.AddComponent<DollCreatorSliderBinding>();
            binding.controller = controller;
            binding.parameterId = parameter.id;
            binding.valueLabel = valueLabel;
            binding.availabilityLabel = availability;
        }

        private static GameObject CreateButton(string name, Transform parent, Sprite sprite, Font font, string text, Color color)
        {
            GameObject buttonObject = CreateUIObject(name, parent);
            Image image = buttonObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            Button button = buttonObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = color;
            colors.highlightedColor = Color.Lerp(color, Color.white, 0.14f);
            colors.pressedColor = Color.Lerp(color, Color.black, 0.16f);
            colors.selectedColor = color;
            button.colors = colors;

            Text label = CreateText("Label", buttonObject.transform, font, 15, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            SetRect(label.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            label.text = text;
            label.raycastTarget = false;
            return buttonObject;
        }

        private static Text CreateText(string name, Transform parent, Font font, int fontSize, FontStyle style, TextAnchor alignment, Color color)
        {
            GameObject textObject = CreateUIObject(name, parent);
            Text text = textObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = alignment;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        private static GameObject CreateUIObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        private static Sprite GetUiSprite(string path)
        {
            Sprite sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>(path);
            if (sprite == null) sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            return sprite;
        }

        internal static void EnsureEventSystem()
        {
            EventSystem eventSystem = null;
            EventSystem[] sceneEventSystems = Resources.FindObjectsOfTypeAll<EventSystem>();
            Scene activeScene = SceneManager.GetActiveScene();
            for (int i = 0; i < sceneEventSystems.Length; i++)
            {
                EventSystem candidate = sceneEventSystems[i];
                if (candidate == null || candidate.gameObject.scene != activeScene) continue;
                if (eventSystem == null) eventSystem = candidate;
                else if (candidate.enabled)
                {
                    // The standalone preview needs one event router. Disable duplicate systems
                    // so they cannot compete for the same pointer events.
                    candidate.enabled = false;
                    EditorUtility.SetDirty(candidate);
                    Debug.LogWarning("[Doll Creator] EventSystem supplémentaire désactivé : " + candidate.name, candidate);
                }
            }

            if (eventSystem == null)
            {
                GameObject eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
                eventSystem = eventSystemObject.GetComponent<EventSystem>();
            }

            Type preferredModuleType = null;
#if ENABLE_INPUT_SYSTEM
            // Unity's Input System UI module is required when the new input backend is active.
            preferredModuleType = FindLoadedType("UnityEngine.InputSystem.UI.InputSystemUIInputModule");
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            // Use the legacy module only when the Input System module is unavailable or legacy-only is active.
            if (preferredModuleType == null)
                preferredModuleType = typeof(StandaloneInputModule);
#endif
#if !ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            // Fallback for projects whose active input backend cannot be inferred by compile symbols.
            preferredModuleType = FindLoadedType("UnityEngine.InputSystem.UI.InputSystemUIInputModule")
                                  ?? typeof(StandaloneInputModule);
#endif

            if (preferredModuleType == null)
            {
                Debug.LogError("[Doll Creator] Aucun module d'entrée UI disponible. Installe le package Input System ou active Input Manager (Old/Both) dans Project Settings > Player > Active Input Handling.", eventSystem);
                return;
            }

            BaseInputModule[] existingModules = eventSystem.GetComponents<BaseInputModule>();
            for (int i = 0; i < existingModules.Length; i++)
            {
                BaseInputModule module = existingModules[i];
                if (module == null || preferredModuleType.IsInstanceOfType(module)) continue;
                UnityEngine.Object.DestroyImmediate(module);
            }

            BaseInputModule selectedModule = eventSystem.GetComponent(preferredModuleType) as BaseInputModule;
            if (selectedModule == null)
                selectedModule = eventSystem.gameObject.AddComponent(preferredModuleType) as BaseInputModule;
            if (selectedModule != null)
            {
                selectedModule.enabled = true;

                // When the new Input System is active, make sure the uGUI module has
                // its default UI actions assigned. This is idempotent and only runs if empty.
                if (preferredModuleType.FullName == "UnityEngine.InputSystem.UI.InputSystemUIInputModule")
                {
                    System.Reflection.PropertyInfo actionsAssetProperty = preferredModuleType.GetProperty("actionsAsset");
                    object actionsAsset = actionsAssetProperty != null ? actionsAssetProperty.GetValue(selectedModule, null) : null;
                    if (actionsAsset == null)
                    {
                        System.Reflection.MethodInfo assignDefaults = preferredModuleType.GetMethod("AssignDefaultActions", Type.EmptyTypes);
                        if (assignDefaults != null) assignDefaults.Invoke(selectedModule, null);
                    }
                }
            }

            eventSystem.enabled = true;
            eventSystem.sendNavigationEvents = true;
            EditorUtility.SetDirty(eventSystem);
            Debug.Log("[Doll Creator] EventSystem configuré avec " + preferredModuleType.Name + ".");
        }

        private static Type FindLoadedType(string fullTypeName)
        {
            if (string.IsNullOrWhiteSpace(fullTypeName)) return null;
            System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type found = assemblies[i].GetType(fullTypeName, false);
                if (found != null && typeof(BaseInputModule).IsAssignableFrom(found)) return found;
            }
            return null;
        }
    }
}
#endif
