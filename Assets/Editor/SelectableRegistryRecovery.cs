#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Rebuilds uGUI's internal Selectable registry after editor lifecycle transitions.
/// Unity 6000.6 / uGUI 2.6.0 stores this registry in a static array and resets that
/// array after assemblies load. ExecuteAlways Selectables can survive an editor
/// transition with stale per-instance registration flags, which later makes
/// Selectable.OnDisable decrement an already-reset counter.
/// </summary>
[InitializeOnLoad]
internal static class SelectableRegistryRecovery
{
    private const int MinimumArrayCapacity = 10;

    private static readonly FieldInfo RegistryField =
        typeof(Selectable).GetField("s_Selectables", BindingFlags.Static | BindingFlags.NonPublic);
    private static readonly FieldInfo CountField =
        typeof(Selectable).GetField("s_SelectableCount", BindingFlags.Static | BindingFlags.NonPublic);
    private static readonly FieldInfo CurrentIndexField =
        typeof(Selectable).GetField("m_CurrentIndex", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo EnableCalledField =
        typeof(Selectable).GetField("m_EnableCalled", BindingFlags.Instance | BindingFlags.NonPublic);

    private static bool loggedReflectionFailure;

    static SelectableRegistryRecovery()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        AssemblyReloadEvents.beforeAssemblyReload += RebuildRegistry;
        AssemblyReloadEvents.afterAssemblyReload += QueueRebuild;
        EditorSceneManager.sceneOpened += OnSceneOpened;

        // Also repairs the already-open editor scene when this utility is first loaded.
        QueueRebuild();
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        // Reconcile before the editor starts disabling edit-mode Selectables.
        if (state == PlayModeStateChange.ExitingEditMode ||
            state == PlayModeStateChange.ExitingPlayMode)
        {
            RebuildRegistry();
            return;
        }

        if (state == PlayModeStateChange.EnteredPlayMode ||
            state == PlayModeStateChange.EnteredEditMode)
            QueueRebuild();
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        QueueRebuild();
    }

    private static void QueueRebuild()
    {
        EditorApplication.delayCall -= RebuildRegistry;
        EditorApplication.delayCall += RebuildRegistry;
    }

    private static void RebuildRegistry()
    {
        if (RegistryField == null || CurrentIndexField == null || EnableCalledField == null)
        {
            if (!loggedReflectionFailure)
            {
                loggedReflectionFailure = true;
                Debug.LogWarning(
                    "[SelectableRegistryRecovery] Impossible de trouver les champs internes attendus dans uGUI. " +
                    "La version du package utilise une autre structure de registre.");
            }
            return;
        }

        Selectable[] loaded = Resources.FindObjectsOfTypeAll<Selectable>();
        List<Selectable> active = new List<Selectable>(loaded.Length);
        HashSet<Selectable> seen = new HashSet<Selectable>();

        for (int i = 0; i < loaded.Length; i++)
        {
            Selectable selectable = loaded[i];
            if (selectable == null || !seen.Add(selectable))
                continue;

            Scene scene = selectable.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded)
                continue;

            if (selectable.isActiveAndEnabled)
                active.Add(selectable);
        }

        // Keep the per-instance flags and indices aligned with the rebuilt registry.
        for (int i = 0; i < loaded.Length; i++)
        {
            Selectable selectable = loaded[i];
            if (selectable == null)
                continue;

            Scene scene = selectable.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded)
                continue;

            CurrentIndexField.SetValue(selectable, -1);
            EnableCalledField.SetValue(selectable, false);
        }

        object registry = RegistryField.GetValue(null);
        if (registry is Selectable[] array)
        {
            Selectable[] rebuilt = new Selectable[Math.Max(MinimumArrayCapacity, active.Count)];
            for (int i = 0; i < active.Count; i++)
            {
                Selectable selectable = active[i];
                rebuilt[i] = selectable;
                CurrentIndexField.SetValue(selectable, i);
                EnableCalledField.SetValue(selectable, true);
            }

            RegistryField.SetValue(null, rebuilt);
        }
        else if (registry is List<Selectable> list)
        {
            list.Clear();
            for (int i = 0; i < active.Count; i++)
            {
                Selectable selectable = active[i];
                list.Add(selectable);
                CurrentIndexField.SetValue(selectable, i);
                EnableCalledField.SetValue(selectable, true);
            }
        }
        else
        {
            if (!loggedReflectionFailure)
            {
                loggedReflectionFailure = true;
                Debug.LogWarning(
                    "[SelectableRegistryRecovery] Le type du registre uGUI n'est ni Selectable[] ni List<Selectable>.");
            }
            return;
        }

        if (CountField != null)
            CountField.SetValue(null, active.Count);
    }
}
#endif
