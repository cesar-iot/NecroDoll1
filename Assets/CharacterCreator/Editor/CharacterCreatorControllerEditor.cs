#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Project.CharacterCreator.Editor
{
    [CustomEditor(typeof(CharacterCreatorController))]
    public sealed class CharacterCreatorControllerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space(10f);
            EditorGUILayout.LabelField("Outils BlendShapes", EditorStyles.boldLabel);

            CharacterCreatorController controller = (CharacterCreatorController)target;
            using (new EditorGUI.DisabledScope(controller.CharacterRoot == null))
            {
                if (GUILayout.Button("Ajouter les BlendShapes manquants depuis le personnage"))
                {
                    Undo.RecordObject(controller, "Scan Character BlendShapes");
                    int added = AddMissingBlendShapes(controller);
                    EditorUtility.SetDirty(controller);
                    serializedObject.Update();
                    Debug.Log("[Character Creator] " + added + " contrôle(s) BlendShape ajouté(s). Tu peux maintenant renommer les sliders, modifier leurs limites et grouper plusieurs targets manuellement.", controller);
                }
            }

            EditorGUILayout.HelpBox(
                "Le scan crée un contrôle par BlendShape et par SkinnedMeshRenderer. Les contrôles sont indépendants par défaut : tu peux regrouper plusieurs targets dans une même entrée pour piloter plusieurs meshes avec un seul slider.",
                MessageType.Info);

            EditorGUILayout.Space(10f);
            EditorGUILayout.LabelField("Outils vêtements — deuxième onglet", EditorStyles.boldLabel);
            if (GUILayout.Button("Créer / configurer les 5 slots de vêtements"))
            {
                Undo.RecordObject(controller, "Create Character Clothing Slots");
                int configured = EnsureClothingSlots(controller);
                EditorUtility.SetDirty(controller);
                serializedObject.Update();
                Debug.Log("[Character Creator] " + configured + " slot(s) de vêtements créé(s) ou configuré(s). Assigne ensuite les mounts, meshes d'origine et options.", controller);
            }
            EditorGUILayout.HelpBox(
                "Crée les slots Shoes, Bottoms, Tops, Outfits et Accessories. Les ensembles (robes, salopettes, etc.) vident automatiquement les slots Tops et Bottoms. Choisir un haut ou un bas retire l'ensemble. Les chaussures et accessoires restent indépendants. Aucun prefab ni style UI n'est créé automatiquement.",
                MessageType.Info);

            EditorGUILayout.Space(10f);
            EditorGUILayout.LabelField("Outils couleurs — roues chromatiques", EditorStyles.boldLabel);
            if (GUILayout.Button("Créer les canaux de couleur pour tous les slots"))
            {
                Undo.RecordObject(controller, "Create Character Color Channels");
                int created = EnsureColorChannels(controller);
                EditorUtility.SetDirty(controller);
                serializedObject.Update();
                Debug.Log("[Character Creator] " + created + " nouveau(x) canal/canaux couleur. Les canaux existants ont été conservés et reliés aux slots correspondants. Assigne les renderers de peau et vérifie les propriétés shader.", controller);
            }
            EditorGUILayout.HelpBox(
                "Crée un canal Skin et un canal indépendant pour chaque slot (Hair, Eyes, Shoes, Bottoms, Tops, Outfits, Accessories et tes slots personnalisés). Une roue CharacterColorWheelUI peut piloter un canal ; CharacterColorChannelButton permet de réutiliser une seule roue pour plusieurs zones.",
                MessageType.Info);
        }

        private static int EnsureColorChannels(CharacterCreatorController controller)
        {
            SerializedObject serialized = new SerializedObject(controller);
            serialized.Update();

            SerializedProperty slots = serialized.FindProperty("partSlots");
            SerializedProperty channels = serialized.FindProperty("colorChannels");
            if (channels == null || !channels.isArray) return 0;

            int created = 0;
            // Skin is a direct-renderer channel; assign only actual skin renderers manually.
            if (EnsureColorChannel(channels, "Skin", "Peau", null, "_BaseColor", -1))
                created++;

            // Keep conventional identifiers for the two appearance slots, even if they are added later.
            if (EnsureColorChannel(channels, "Hair", "Cheveux", null, "_BaseColor", -1))
                created++;
            if (EnsureColorChannel(channels, "Eyes", "Yeux", null, "_BaseColor", -1))
                created++;

            if (slots != null && slots.isArray)
            {
                for (int i = 0; i < slots.arraySize; i++)
                {
                    SerializedProperty slot = slots.GetArrayElementAtIndex(i);
                    SerializedProperty idProperty = slot.FindPropertyRelative("id");
                    if (idProperty == null || string.IsNullOrWhiteSpace(idProperty.stringValue)) continue;

                    string slotId = idProperty.stringValue;
                    SerializedProperty labelProperty = slot.FindPropertyRelative("displayName");
                    string label = labelProperty != null && !string.IsNullOrWhiteSpace(labelProperty.stringValue)
                        ? labelProperty.stringValue
                        : slotId;
                    SerializedProperty propertyName = slot.FindPropertyRelative("colorPropertyName");
                    SerializedProperty materialIndex = slot.FindPropertyRelative("colorMaterialIndex");
                    string shaderProperty = propertyName != null && !string.IsNullOrWhiteSpace(propertyName.stringValue)
                        ? propertyName.stringValue
                        : "_BaseColor";
                    int index = materialIndex != null ? materialIndex.intValue : -1;

                    if (EnsureColorChannel(channels, slotId, "Couleur — " + label, slotId, shaderProperty, index))
                        created++;
                }
            }

            serialized.ApplyModifiedProperties();
            return created;
        }

        private static bool EnsureColorChannel(
            SerializedProperty channels,
            string channelId,
            string displayName,
            string slotId,
            string shaderProperty,
            int materialIndex)
        {
            SerializedProperty channel = FindColorChannelProperty(channels, channelId);
            bool created = channel == null;
            if (created)
            {
                int index = channels.arraySize;
                channels.InsertArrayElementAtIndex(index);
                channel = channels.GetArrayElementAtIndex(index);

                channel.FindPropertyRelative("id").stringValue = channelId;
                channel.FindPropertyRelative("displayName").stringValue = displayName;
                channel.FindPropertyRelative("defaultColor").colorValue = Color.white;
                channel.FindPropertyRelative("applyDefaultColorOnInitialize").boolValue = false;
                channel.FindPropertyRelative("explicitTargets").arraySize = 0;
                channel.FindPropertyRelative("applyToPartSlotIds").arraySize = 0;
                channel.FindPropertyRelative("partSlotColorPropertyName").stringValue = shaderProperty;
                channel.FindPropertyRelative("partSlotMaterialIndex").intValue = materialIndex;
            }
            else
            {
                SerializedProperty existingName = channel.FindPropertyRelative("displayName");
                if (existingName != null && string.IsNullOrWhiteSpace(existingName.stringValue))
                    existingName.stringValue = displayName;

                SerializedProperty existingProperty = channel.FindPropertyRelative("partSlotColorPropertyName");
                if (existingProperty != null && string.IsNullOrWhiteSpace(existingProperty.stringValue))
                    existingProperty.stringValue = shaderProperty;
            }

            if (!string.IsNullOrWhiteSpace(slotId))
            {
                SerializedProperty slotIds = channel.FindPropertyRelative("applyToPartSlotIds");
                if (slotIds != null && slotIds.isArray)
                    AddStringIfMissing(slotIds, slotId);

                // Existing custom material index/property values are intentionally preserved.
                if (created)
                {
                    channel.FindPropertyRelative("partSlotColorPropertyName").stringValue = shaderProperty;
                    channel.FindPropertyRelative("partSlotMaterialIndex").intValue = materialIndex;
                }
            }

            return created;
        }

        private static SerializedProperty FindColorChannelProperty(SerializedProperty channels, string id)
        {
            if (channels == null || !channels.isArray) return null;
            for (int i = 0; i < channels.arraySize; i++)
            {
                SerializedProperty channel = channels.GetArrayElementAtIndex(i);
                SerializedProperty channelId = channel.FindPropertyRelative("id");
                if (channelId != null && string.Equals(channelId.stringValue, id, StringComparison.Ordinal))
                    return channel;
            }
            return null;
        }

        private static void AddStringIfMissing(SerializedProperty array, string value)
        {
            for (int i = 0; i < array.arraySize; i++)
            {
                if (string.Equals(array.GetArrayElementAtIndex(i).stringValue, value, StringComparison.Ordinal))
                    return;
            }

            int index = array.arraySize;
            array.InsertArrayElementAtIndex(index);
            array.GetArrayElementAtIndex(index).stringValue = value;
        }

        private static int EnsureClothingSlots(CharacterCreatorController controller)
        {
            string[] ids = { "Shoes", "Bottoms", "Tops", "Outfits", "Accessories" };
            string[] labels = { "Chaussures", "Bas", "Hauts", "Ensembles", "Accessoires" };
            int[] clothingTypes =
            {
                (int)CharacterCreatorController.ClothingSlotType.Shoes,
                (int)CharacterCreatorController.ClothingSlotType.Bottom,
                (int)CharacterCreatorController.ClothingSlotType.Top,
                (int)CharacterCreatorController.ClothingSlotType.Outfit,
                (int)CharacterCreatorController.ClothingSlotType.Accessories
            };

            SerializedObject serialized = new SerializedObject(controller);
            serialized.Update();
            SerializedProperty slots = serialized.FindProperty("partSlots");
            if (slots == null || !slots.isArray) return 0;

            int configured = 0;
            for (int i = 0; i < ids.Length; i++)
            {
                SerializedProperty slot = FindSlotProperty(slots, ids[i]);
                if (slot == null)
                {
                    int index = slots.arraySize;
                    slots.InsertArrayElementAtIndex(index);
                    slot = slots.GetArrayElementAtIndex(index);
                    slot.FindPropertyRelative("id").stringValue = ids[i];
                    slot.FindPropertyRelative("displayName").stringValue = labels[i];
                    slot.FindPropertyRelative("mount").objectReferenceValue = null;
                    slot.FindPropertyRelative("originalPartsToDisable").arraySize = 0;
                    slot.FindPropertyRelative("restoreOriginalPartsWhenEmpty").boolValue = true;
                    slot.FindPropertyRelative("colorPropertyName").stringValue = "_BaseColor";
                    slot.FindPropertyRelative("colorMaterialIndex").intValue = -1;
                    slot.FindPropertyRelative("defaultOptionId").stringValue = string.Empty;
                    slot.FindPropertyRelative("clearOtherSlotIdsWhenSelected").arraySize = 0;
                    slot.FindPropertyRelative("options").arraySize = 0;
                }
                else
                {
                    // Preserve all user-assigned mounts, original meshes, defaults and options.
                    slot.FindPropertyRelative("displayName").stringValue = labels[i];
                }

                slot.FindPropertyRelative("group").enumValueIndex = (int)CharacterCreatorController.PartSlotGroup.Clothing;
                slot.FindPropertyRelative("clothingType").enumValueIndex = clothingTypes[i];
                configured++;
            }

            // Outfit and separated upper/lower pieces are mutually exclusive in both directions.
            EnsureExcludedSlot(slots, "Outfits", "Tops");
            EnsureExcludedSlot(slots, "Outfits", "Bottoms");
            EnsureExcludedSlot(slots, "Tops", "Outfits");
            EnsureExcludedSlot(slots, "Bottoms", "Outfits");

            serialized.ApplyModifiedProperties();
            return configured;
        }

        private static SerializedProperty FindSlotProperty(SerializedProperty slots, string id)
        {
            for (int i = 0; i < slots.arraySize; i++)
            {
                SerializedProperty slot = slots.GetArrayElementAtIndex(i);
                SerializedProperty slotId = slot.FindPropertyRelative("id");
                if (slotId != null && string.Equals(slotId.stringValue, id, StringComparison.Ordinal))
                    return slot;
            }
            return null;
        }

        private static void EnsureExcludedSlot(SerializedProperty slots, string sourceSlotId, string excludedSlotId)
        {
            SerializedProperty source = FindSlotProperty(slots, sourceSlotId);
            if (source == null) return;
            SerializedProperty exclusions = source.FindPropertyRelative("clearOtherSlotIdsWhenSelected");
            if (exclusions == null || !exclusions.isArray) return;

            for (int i = 0; i < exclusions.arraySize; i++)
            {
                if (string.Equals(exclusions.GetArrayElementAtIndex(i).stringValue, excludedSlotId, StringComparison.Ordinal))
                    return;
            }

            int index = exclusions.arraySize;
            exclusions.InsertArrayElementAtIndex(index);
            exclusions.GetArrayElementAtIndex(index).stringValue = excludedSlotId;
        }

        private static int AddMissingBlendShapes(CharacterCreatorController controller)
        {
            SerializedObject serialized = new SerializedObject(controller);
            serialized.Update();
            SerializedProperty controls = serialized.FindProperty("blendShapeControls");
            if (controls == null || !controls.isArray) return 0;

            HashSet<string> existingIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < controls.arraySize; i++)
            {
                SerializedProperty existing = controls.GetArrayElementAtIndex(i).FindPropertyRelative("id");
                if (existing != null && !string.IsNullOrEmpty(existing.stringValue))
                    existingIds.Add(existing.stringValue);
            }

            SkinnedMeshRenderer[] renderers = controller.CharacterRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            int added = 0;
            for (int r = 0; r < renderers.Length; r++)
            {
                SkinnedMeshRenderer renderer = renderers[r];
                if (renderer == null || renderer.sharedMesh == null) continue;

                Mesh mesh = renderer.sharedMesh;
                for (int s = 0; s < mesh.blendShapeCount; s++)
                {
                    string shapeName = mesh.GetBlendShapeName(s);
                    string id = MakeUniqueId(renderer.name + "_" + shapeName, existingIds);
                    if (!existingIds.Add(id)) continue;

                    int newIndex = controls.arraySize;
                    controls.InsertArrayElementAtIndex(newIndex);
                    SerializedProperty control = controls.GetArrayElementAtIndex(newIndex);
                    control.FindPropertyRelative("id").stringValue = id;
                    control.FindPropertyRelative("displayName").stringValue = renderer.name + " - " + shapeName;
                    control.FindPropertyRelative("minValue").floatValue = 0f;
                    control.FindPropertyRelative("maxValue").floatValue = 100f;
                    control.FindPropertyRelative("defaultValue").floatValue = 0f;

                    SerializedProperty targets = control.FindPropertyRelative("targets");
                    targets.arraySize = 1;
                    SerializedProperty targetEntry = targets.GetArrayElementAtIndex(0);
                    targetEntry.FindPropertyRelative("renderer").objectReferenceValue = renderer;
                    targetEntry.FindPropertyRelative("blendShapeName").stringValue = shapeName;
                    added++;
                }
            }

            serialized.ApplyModifiedProperties();
            return added;
        }

        private static string MakeUniqueId(string raw, HashSet<string> existing)
        {
            string id = raw;
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                if (!char.IsLetterOrDigit(c) && c != '_') id = id.Replace(c, '_');
            }
            if (string.IsNullOrEmpty(id)) id = "BlendShape";
            string candidate = id;
            int suffix = 2;
            while (existing.Contains(candidate))
            {
                candidate = id + "_" + suffix;
                suffix++;
            }
            return candidate;
        }
    }
}
#endif
