#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Project.DollCreatorStandalone;

namespace Project.DollCreatorStandalone.Editor
{
    [CustomEditor(typeof(DollCreatorManager))]
    public sealed class DollCreatorManagerEditor : UnityEditor.Editor
    {
        private static readonly string[] CategoryNames =
        {
            "Ensembles",
            "Bas",
            "Hauts",
            "Chaussures",
            "Coiffures (onglet Coiffure)",
            "Accessoires (onglet Vêtements + accessoires)",
            "Cils (onglet Yeux)"
        };

        private static readonly string[] RigBindingModeNames =
        {
            "Automatic",
            "Attach To Bone",
            "Remap To Doll Rig",
            "Follow Doll + Secondary Bones"
        };

        private static readonly DollCreatorInventoryCategory[] Categories =
        {
            DollCreatorInventoryCategory.Outfit,
            DollCreatorInventoryCategory.Bottom,
            DollCreatorInventoryCategory.Top,
            DollCreatorInventoryCategory.Shoes,
            DollCreatorInventoryCategory.Hair,
            DollCreatorInventoryCategory.Accessory,
            DollCreatorInventoryCategory.Eyelashes
        };

        private readonly bool[] expanded = { true, false, false, false, true, false, false };
        private static readonly Dictionary<string, GUIContent> FriendlyLabels = new Dictionary<string, GUIContent>
        {
            { "dollRoot", new GUIContent("Doll Root", "Racine du personnage à personnaliser.") },
            { "defaultStaticAttachBoneName", new GUIContent("Bone parent par défaut", "Os utilisé pour les assets statiques ou en mode Attach To Bone lorsque l'entrée ne définit pas son propre bone. Le rig Doll utilise root.x.") },
            { "physicsRig", new GUIContent("Physics Collider Registry", "Registre manuel des CapsuleColliders du Doll. Aucun collider n'est créé ou déplacé automatiquement.") },
            { "rigController", new GUIContent("Rig Morph Controller", "Contrôleur des articulations et paramètres de morphologie.") },
            { "previewCamera", new GUIContent("Caméra d'aperçu", "Caméra utilisée pour l'orbit et le zoom.") },
            { "uiTheme", new GUIContent("Style global de l'interface", "Référence vers DollCreator_UI_Settings : typographie, taille des sliders, boutons et couleurs.") },
            { "facePage", new GUIContent("Page — Visage") },
            { "eyesPage", new GUIContent("Page — Yeux") },
            { "bodyPage", new GUIContent("Page — Corps") },
            { "accessoriesPage", new GUIContent("Page — Coiffure", "Ancien nom de champ conservé pour les scènes existantes. Cette page affiche uniquement les cheveux.") },
            { "clothingPage", new GUIContent("Page — Vêtements + accessoires", "Page commune aux ensembles, bas, hauts, chaussures et accessoires.") },
            { "accessoriesInventoryGrid", new GUIContent("Grille d'inventaire — Coiffure") },
            { "clothingInventoryGrid", new GUIContent("Grille d'inventaire — Vêtements + accessoires") },
            { "accessoriesColorWheel", new GUIContent("Color Wheel — Cheveux") },
            { "clothingColorWheel", new GUIContent("Color Wheel — Vêtements / accessoires") }
        };

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExceptLibrary();
            DrawRigUtilities();
            DrawCharacterUtilities((DollCreatorManager)target);
            EditorGUILayout.Space(10f);
            DrawAssetLibrary();
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawPropertiesExceptLibrary()
        {
            SerializedProperty iterator = serializedObject.GetIterator();
            bool enterChildren = true;
            while (iterator.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (iterator.name == "m_Script" || iterator.name == "inventoryItems" || iterator.name == "assetCatalog") continue;
                GUIContent label;
                if (!FriendlyLabels.TryGetValue(iterator.name, out label)) label = new GUIContent(iterator.displayName, iterator.tooltip);
                EditorGUILayout.PropertyField(iterator, label, true);
            }
        }

        private void DrawRigUtilities()
        {
            DollCreatorManager manager = (DollCreatorManager)target;
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("OUTILS DU PERSONNAGE", EditorStyles.boldLabel);
            if (GUILayout.Button("Contrôler toute la configuration Doll Creator"))
                Debug.Log(manager.GetSetupReport(), manager);
            using (new EditorGUI.DisabledScope(manager.physicsRig == null))
            {
                if (GUILayout.Button("Afficher le rapport des CapsuleColliders Doll"))
                    Debug.Log(manager.physicsRig.GetValidationReport(), manager.physicsRig);
            }
            if (GUILayout.Button("Vérifier les réglages d'import des textures"))
                Debug.Log(GetTextureImportReport(manager), manager);

            using (new EditorGUI.DisabledScope(manager.rigController == null))
            {
                if (GUILayout.Button("Afficher le rapport des bones et des sliders"))
                {
                    manager.rigController.InitializeRig();
                    Debug.Log(manager.rigController.GetRigReport(), manager.rigController);
                }
                if (GUILayout.Button("Adapter le profil au rig Auto-Rig Pro Doll.fbx (conserver les valeurs)"))
                {
                    Undo.RecordObject(manager.rigController, "Adapt Doll Morph Profile To Auto-Rig Pro");
                    manager.rigController.ConfigureAutoRigProDollProfile(true);
                    EditorUtility.SetDirty(manager.rigController);
                }
                EditorGUILayout.HelpBox(
                    "Le profil cible les bones réellement présents dans Doll.fbx. Le FBX actuel contient jaw, yeux, paupières, sourcils et oreilles, mais aucun bone de déformation du nez, de la bouche ou des lèvres. Dans Auto-Rig Pro, vérifie les options Facial/Mouth et exporte en Humanoid avec Full Facial activé, puis réimporte le FBX ; les contrôleurs c_ seuls ne suffisent pas, il faut les bones de déformation exportés.",
                    MessageType.Info);
            }
        }


        private static string GetTextureImportReport(DollCreatorManager manager)
        {
            System.Text.StringBuilder report = new System.Text.StringBuilder();
            report.AppendLine("DOLL CREATOR — TEXTURE IMPORT REPORT");
            if (manager == null || manager.inventoryItems == null || manager.inventoryItems.Count == 0)
            {
                report.AppendLine("Aucun asset en bibliothèque.");
                return report.ToString();
            }

            int checks = 0;
            for (int i = 0; i < manager.inventoryItems.Count; i++)
            {
                DollCreatorInventoryItem item = manager.inventoryItems[i];
                if (item == null || item.materialProfile == null) continue;
                DollCreatorMaterialProfile profile = item.materialProfile;
                string prefix = string.IsNullOrWhiteSpace(item.displayName) ? item.id : item.displayName;
                bool isHair = item.category == DollCreatorInventoryCategory.Hair;
                List<Material> materials = GetProfileMaterials(profile, isHair);
                Texture2D baseColor = profile.baseColor != null ? profile.baseColor : FindMaterialTexture(materials, "_BaseMap");
                Texture2D mask = profile.colorMaskXYZ != null ? profile.colorMaskXYZ : FindMaterialTexture(materials, "_ColorMaskXYZ");
                Texture2D normal = profile.normal != null ? profile.normal : FindMaterialTexture(materials, "_BumpMap");
                Texture2D roughness = profile.roughness != null ? profile.roughness : FindMaterialTexture(materials, "_RoughnessMap");
                Texture2D metallic = profile.metallic != null ? profile.metallic : FindMaterialTexture(materials, "_MetallicMap");
                Texture2D ao = profile.ambientOcclusion != null ? profile.ambientOcclusion : FindMaterialTexture(materials, "_OcclusionMap");
                CheckTexture(report, prefix, "BaseColor", baseColor, true, false); checks += baseColor != null ? 1 : 0;
                if (!isHair) { CheckTexture(report, prefix, "ColorMaskXYZ", mask, false, false); checks += mask != null ? 1 : 0; }
                CheckTexture(report, prefix, "Normal", normal, false, true); checks += normal != null ? 1 : 0;
                CheckTexture(report, prefix, "Roughness", roughness, false, false); checks += roughness != null ? 1 : 0;
                CheckTexture(report, prefix, "Metallic", metallic, false, false); checks += metallic != null ? 1 : 0;
                CheckTexture(report, prefix, "AO", ao, false, false); checks += ao != null ? 1 : 0;
            }
            report.AppendLine("Textures contrôlées : " + checks);
            report.AppendLine("Aucun réglage n'a été modifié automatiquement.");
            return report.ToString();
        }


        private static List<Material> GetProfileMaterials(DollCreatorMaterialProfile profile, bool isHair)
        {
            List<Material> result = new List<Material>();
            if (profile == null) return result;
            Material primary = isHair && profile.hairMaterialTemplate != null ? profile.hairMaterialTemplate : profile.materialTemplate;
            if (primary != null) result.Add(primary);
            if (profile.materialTemplates != null)
            {
                for (int i = 0; i < profile.materialTemplates.Count; i++)
                {
                    Material slot = profile.materialTemplates[i];
                    if (slot != null && !result.Contains(slot)) result.Add(slot);
                }
            }
            return result;
        }

        private static Texture2D FindMaterialTexture(List<Material> materials, string propertyName)
        {
            if (materials == null) return null;
            for (int i = 0; i < materials.Count; i++)
            {
                Material material = materials[i];
                if (material == null || !material.HasProperty(propertyName)) continue;
                Texture2D texture = material.GetTexture(propertyName) as Texture2D;
                if (texture != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(texture))) return texture;
            }
            return null;
        }

        private static void CheckTexture(System.Text.StringBuilder report, string itemName, string label, Texture2D texture, bool expectedSrgb, bool expectNormalMap)
        {
            if (texture == null) return;
            string path = AssetDatabase.GetAssetPath(texture);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                report.AppendLine("[INFO] " + itemName + "/" + label + " : importeur TextureImporter introuvable (" + path + ").");
                return;
            }
            if (expectNormalMap)
            {
                report.AppendLine(importer.textureType == TextureImporterType.NormalMap
                    ? "[OK] " + itemName + "/" + label + " : Type Normal Map."
                    : "[WARN] " + itemName + "/" + label + " : Type = " + importer.textureType + ", attendu Normal Map.");
                return;
            }
            report.AppendLine(importer.sRGBTexture == expectedSrgb
                ? "[OK] " + itemName + "/" + label + " : sRGB " + (expectedSrgb ? "activé" : "désactivé") + "."
                : "[WARN] " + itemName + "/" + label + " : sRGB incorrect, attendu " + (expectedSrgb ? "activé" : "désactivé") + ".");
        }

        private void DrawCharacterUtilities(DollCreatorManager manager)
        {
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("PERSONNAGE — SAUVEGARDE / IMPORT / EXPORT", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("La sauvegarde inclut le rig, les assets équipés, la palette globale et les overrides par asset. 'Sauvegarder' met à jour la fiche courante ; 'Enregistrer comme nouveau' crée une fiche indépendante avec un nouvel ID. Sur la roue vêtement/accessoire : clic gauche sur le titre = zone XYZ suivante ; clic droit = bascule palette globale / couleurs de l'asset. Sur la roue cheveux, clic droit bascule la palette cheveux globale / override de la coiffure.", MessageType.Info);

            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Sauvegarder"))
                {
                    try { Debug.Log("[Doll Creator] Personnage sauvegardé : " + manager.SaveCharacter(), manager); }
                    catch (Exception exception) { Debug.LogException(exception, manager); }
                }
                if (GUILayout.Button("Enregistrer comme nouveau"))
                {
                    try { Debug.Log("[Doll Creator] Nouvelle fiche créée : " + manager.SaveAsNewCharacter(), manager); }
                    catch (Exception exception) { Debug.LogException(exception, manager); }
                }
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Charger une sauvegarde locale…"))
                {
                    string folder = System.IO.Path.Combine(Application.persistentDataPath, manager.saveFolderName, "Characters");
                    string path = EditorUtility.OpenFilePanel("Charger un personnage Doll", folder, "json");
                    if (!string.IsNullOrEmpty(path))
                    {
                        if (manager.LoadCharacter(path)) Debug.Log("[Doll Creator] Personnage chargé : " + path, manager);
                    }
                }
                if (GUILayout.Button("Importer JSON…"))
                {
                    string path = EditorUtility.OpenFilePanel("Importer un personnage Doll", "", "json");
                    if (!string.IsNullOrEmpty(path) && manager.ImportCharacter(path))
                        Debug.Log("[Doll Creator] Personnage importé : " + path, manager);
                }
                EditorGUILayout.EndHorizontal();

                if (GUILayout.Button("Exporter JSON…"))
                {
                    string path = EditorUtility.SaveFilePanel("Exporter le personnage Doll", "", "Doll_Character.json", "json");
                    if (!string.IsNullOrEmpty(path))
                    {
                        try { Debug.Log("[Doll Creator] Export terminé : " + manager.ExportCharacter(path), manager); }
                        catch (Exception exception) { Debug.LogException(exception, manager); }
                    }
                }
            }
            if (!Application.isPlaying)
                EditorGUILayout.HelpBox("Les opérations sur les personnages sont disponibles en Play Mode afin de capturer les vêtements instanciés et l'apparence runtime.", MessageType.Warning);
        }

        private void DrawAssetLibrary()
        {
            EditorGUILayout.LabelField("BIBLIOTHÈQUE D'ASSETS", EditorStyles.boldLabel);
            SerializedProperty catalog = serializedObject.FindProperty("assetCatalog");
            if (catalog != null)
            {
                EditorGUILayout.PropertyField(catalog, new GUIContent("Catalogue partagé"));
                if (catalog.objectReferenceValue != null)
                {
                    EditorGUILayout.HelpBox("Les éléments sont chargés depuis les définitions posées sur chaque prefab de Assets/Prefab/Armoire. Le même catalogue est utilisé par Doll et DollPlayer. Pour ajouter un vêtement : crée son prefab dans Armoire, ajoute DollCreatorAssetItemDefinition, puis clique sur Rebuild Catalog dans l'asset catalogue.", MessageType.Info);
                    return;
                }
            }
            EditorGUILayout.HelpBox(
                "Mode manuel de secours : utilisé uniquement si aucun catalogue partagé n'est assigné. Pour le fonctionnement normal, utilise le catalogue commun et les définitions sur les prefabs.",
                MessageType.Info);
            EditorGUILayout.HelpBox(
                "Ajoute éventuellement DollCreatorPhysicsRig sur Doll Root et renseigne manuellement les colliders. Tant qu'aucun moteur physique n'est choisi, tu peux laisser ce registre vide : le Character Creator fonctionne normalement. Aucun collider, matériau, prefab ou texture n'est généré automatiquement.",
                MessageType.None);

            SerializedProperty items = serializedObject.FindProperty("inventoryItems");
            if (items == null)
            {
                EditorGUILayout.HelpBox("La liste inventoryItems est introuvable.", MessageType.Error);
                return;
            }

            for (int c = 0; c < Categories.Length; c++)
            {
                int count = CountCategory(items, Categories[c]);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                expanded[c] = EditorGUILayout.Foldout(expanded[c], CategoryNames[c] + "  (" + count + ")", true, EditorStyles.foldoutHeader);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("+ Ajouter", GUILayout.Width(82f)))
                    AddItem(items, Categories[c]);
                EditorGUILayout.EndHorizontal();

                if (expanded[c])
                {
                    bool any = false;
                    for (int i = 0; i < items.arraySize; i++)
                    {
                        SerializedProperty item = items.GetArrayElementAtIndex(i);
                        SerializedProperty category = item.FindPropertyRelative("category");
                        if (category == null || category.enumValueIndex != (int)Categories[c]) continue;
                        any = true;
                        DrawItem(item, i, items);
                    }
                    if (!any)
                        EditorGUILayout.LabelField("Aucun asset dans cette catégorie.", EditorStyles.miniLabel);
                }
                EditorGUILayout.EndVertical();
            }

            DrawDuplicateIdWarnings(items);
        }

        private static void DrawItem(SerializedProperty item, int index, SerializedProperty array)
        {
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.BeginHorizontal();
            SerializedProperty name = item.FindPropertyRelative("displayName");
            string title = name != null && !string.IsNullOrWhiteSpace(name.stringValue) ? name.stringValue : "Nouvel élément " + (index + 1);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Supprimer", GUILayout.Width(68f)))
            {
                array.DeleteArrayElementAtIndex(index);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                return;
            }
            EditorGUILayout.EndHorizontal();

            DrawRelative(item, "id", "ID stable");
            DrawRelative(item, "displayName", "Nom affiché");
            DrawRelative(item, "isDefault", "Élément par défaut de la catégorie");
            DrawRelative(item, "preview", "Miniature d'inventaire");
            DrawRelative(item, "prefab", "Prefab à équiper");
            SerializedProperty rigBindingMode = item.FindPropertyRelative("rigBindingMode");
            if (rigBindingMode != null)
                rigBindingMode.enumValueIndex = EditorGUILayout.Popup("Mode de liaison au rig", rigBindingMode.enumValueIndex, RigBindingModeNames);
            EditorGUILayout.HelpBox("Automatic : remappe directement si tous les bones correspondent à Doll ; sinon conserve le rig du prefab et l'attache à un bone, sans suivre toute la morphologie. Attach To Bone force l'attachement. Remap To Doll Rig force le remappage direct. Follow Doll + Secondary Bones conserve le rig du prefab, synchronise ses bones de base avec Doll et garde ses bones supplémentaires pour la physique/jiggle.", MessageType.None);
            EditorGUILayout.HelpBox("Vêtement standard : exporte le mesh avec l'armature Doll, mêmes noms et même pose de repos, puis choisis Remap To Doll Rig. Vêtement/accessoire avec bones secondaires : exporte la copie de l'armature Doll et les bones secondaires ensemble, puis choisis Follow Doll + Secondary Bones. Les scripts de physique pourront être connectés plus tard via IDollCreatorPhysicsAdapter ; aucun package n'est imposé.", MessageType.Info);
            DrawRelative(item, "equipSlotId", "Slot d'équipement (optionnel)");
            DrawRelative(item, "attachBoneName", "Bone d'attache (vide = root.x)");
            DrawRelative(item, "colorChannelId", "Canal couleur override (clothing / accessories / hair / accessories pour les cils)");
            SerializedProperty itemCategory = item.FindPropertyRelative("category");
            if (itemCategory != null && itemCategory.enumValueIndex == (int)DollCreatorInventoryCategory.Eyelashes)
                EditorGUILayout.HelpBox("Cils : ajoute un prefab complet (ou une paire) dans cette catégorie. Pour un mesh statique, indique un bone d'attache comme head.x ou eyelid_top.l. Un slot unique 'Eyelashes' garantit qu'un seul style est équipé à la fois.", MessageType.Info);
            SerializedProperty physicsProfile = item.FindPropertyRelative("physicsProfile");
            if (physicsProfile != null)
            {
                EditorGUILayout.Space(4f);
                EditorGUILayout.PropertyField(physicsProfile, new GUIContent("Accès aux colliders Doll (optionnel)"), true);
            }
            EditorGUILayout.LabelField("Offsets locaux (ajoutés au transform d'origine du prefab)", EditorStyles.miniBoldLabel);
            DrawRelative(item, "localPosition", "Position");
            DrawRelative(item, "localEulerAngles", "Rotation");
            DrawRelative(item, "localScale", "Échelle");
            SerializedProperty profile = item.FindPropertyRelative("materialProfile");
            if (profile != null)
            {
                EditorGUILayout.Space(4f);
                EditorGUILayout.PropertyField(profile, new GUIContent("Profil matériau / textures (XYZ ou cheveux)"), true);
            }
            EditorGUILayout.EndVertical();
        }

        private static void DrawRelative(SerializedProperty parent, string propertyName, string label)
        {
            SerializedProperty property = parent.FindPropertyRelative(propertyName);
            if (property != null) EditorGUILayout.PropertyField(property, new GUIContent(label), true);
        }

        private static int CountCategory(SerializedProperty array, DollCreatorInventoryCategory category)
        {
            int count = 0;
            for (int i = 0; i < array.arraySize; i++)
            {
                SerializedProperty value = array.GetArrayElementAtIndex(i).FindPropertyRelative("category");
                if (value != null && value.enumValueIndex == (int)category) count++;
            }
            return count;
        }

        private static void AddItem(SerializedProperty array, DollCreatorInventoryCategory category)
        {
            int index = array.arraySize;
            array.InsertArrayElementAtIndex(index);
            SerializedProperty item = array.GetArrayElementAtIndex(index);
            SetString(item, "id", category.ToString().ToLowerInvariant() + "_new_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            SetString(item, "displayName", "Nouvel élément");
            SerializedProperty categoryProperty = item.FindPropertyRelative("category");
            if (categoryProperty != null) categoryProperty.enumValueIndex = (int)category;
            SetString(item, "equipSlotId", string.Empty);
            SetString(item, "attachBoneName", string.Empty);
            SetString(item, "colorChannelId", string.Empty);
            SetEnum(item, "rigBindingMode", (int)DollCreatorRigBindingMode.Automatic);
            SerializedProperty preview = item.FindPropertyRelative("preview");
            if (preview != null) preview.objectReferenceValue = null;
            SerializedProperty prefab = item.FindPropertyRelative("prefab");
            if (prefab != null) prefab.objectReferenceValue = null;
            SerializedProperty localPosition = item.FindPropertyRelative("localPosition");
            if (localPosition != null) localPosition.vector3Value = Vector3.zero;
            SerializedProperty localEuler = item.FindPropertyRelative("localEulerAngles");
            if (localEuler != null) localEuler.vector3Value = Vector3.zero;
            SerializedProperty scale = item.FindPropertyRelative("localScale");
            if (scale != null) scale.vector3Value = Vector3.one;
            ResetMaterialProfile(item.FindPropertyRelative("materialProfile"));
            ResetPhysicsProfile(item.FindPropertyRelative("physicsProfile"));
        }

        private static void ResetPhysicsProfile(SerializedProperty profile)
        {
            if (profile == null) return;
            SetBool(profile, "bindAdaptersOnEquip", true);
            SetBool(profile, "exposeAllDollColliders", true);
            SerializedProperty ids = profile.FindPropertyRelative("exposedColliderIds");
            if (ids != null) ids.ClearArray();
        }

        private static void ResetMaterialProfile(SerializedProperty profile)
        {
            if (profile == null) return;
            SetObject(profile, "materialTemplate", null);
            SetObject(profile, "hairMaterialTemplate", null);
            SerializedProperty materialTemplates = profile.FindPropertyRelative("materialTemplates");
            if (materialTemplates != null) materialTemplates.ClearArray();
            SetObject(profile, "baseColor", null);
            SetObject(profile, "colorMaskXYZ", null);
            SetObject(profile, "normal", null);
            SetObject(profile, "roughness", null);
            SetObject(profile, "metallic", null);
            SetObject(profile, "ambientOcclusion", null);
            SetEnum(profile, "maskMode", 0);
            SetFloat(profile, "grayscaleTransition", 0.04f);
            SetFloat(profile, "grayscaleBandWidth", 0.05f);
            SetBool(profile, "enableColorX", true);
            SetBool(profile, "enableColorY", true);
            SetBool(profile, "enableColorZ", true);
            SetBool(profile, "keepOriginalX", false);
            SetBool(profile, "keepOriginalY", false);
            SetBool(profile, "keepOriginalZ", false);
            SetBool(profile, "useGlobalPaletteAsDefault", true);
            SetColor(profile, "defaultColorX", Color.white);
            SetColor(profile, "defaultColorY", Color.white);
            SetColor(profile, "defaultColorZ", Color.white);
            SetColor(profile, "defaultHairTint", Color.white);
            SetColor(profile, "hairRootColor", Color.white);
            SetColor(profile, "hairTipColor", Color.white);
            SetFloat(profile, "hairGradientStrength", 0f);
            SetFloat(profile, "hairGradientPower", 1f);
            SetFloat(profile, "hairCutoff", 0.35f);
            SetBool(profile, "overrideSurfaceSettings", false);
            SetFloat(profile, "roughnessMultiplier", 1f);
            SetFloat(profile, "metallicMultiplier", 1f);
            SetFloat(profile, "normalStrength", 1f);
            SetFloat(profile, "aoStrength", 1f);
        }

        private static void SetObject(SerializedProperty parent, string name, UnityEngine.Object value)
        {
            SerializedProperty property = parent.FindPropertyRelative(name);
            if (property != null) property.objectReferenceValue = value;
        }
        private static void SetEnum(SerializedProperty parent, string name, int value)
        {
            SerializedProperty property = parent.FindPropertyRelative(name);
            if (property != null) property.enumValueIndex = value;
        }
        private static void SetFloat(SerializedProperty parent, string name, float value)
        {
            SerializedProperty property = parent.FindPropertyRelative(name);
            if (property != null) property.floatValue = value;
        }
        private static void SetBool(SerializedProperty parent, string name, bool value)
        {
            SerializedProperty property = parent.FindPropertyRelative(name);
            if (property != null) property.boolValue = value;
        }
        private static void SetColor(SerializedProperty parent, string name, Color value)
        {
            SerializedProperty property = parent.FindPropertyRelative(name);
            if (property != null) property.colorValue = value;
        }

        private static void SetString(SerializedProperty parent, string name, string value)
        {
            SerializedProperty property = parent.FindPropertyRelative(name);
            if (property != null) property.stringValue = value;
        }

        private static void DrawDuplicateIdWarnings(SerializedProperty items)
        {
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < items.arraySize; i++)
            {
                SerializedProperty id = items.GetArrayElementAtIndex(i).FindPropertyRelative("id");
                if (id == null || string.IsNullOrWhiteSpace(id.stringValue)) continue;
                if (!ids.Add(id.stringValue))
                {
                    EditorGUILayout.HelpBox("ID d'asset dupliqué : " + id.stringValue + ". Chaque élément doit avoir un ID unique pour la sauvegarde.", MessageType.Warning);
                }
            }
        }
    }
}
#endif
