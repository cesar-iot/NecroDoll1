using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Central keyboard bindings used by the gameplay scripts and the Settings screen.
/// Bindings are stored in PlayerPrefs, so they persist between sessions.
/// </summary>
public enum GameplayAction
{
    MoveForward,
    MoveBackward,
    MoveLeft,
    MoveRight,
    Jump,
    Dash,
    DiveAttack,
    Inventory,
    CommandServants,
    Pause,
    CorruptBody,
    OpenCore,
    CollectCoreFlesh,
    UpgradeCoreFarm,
    RecallServant,
    PreviousServant,
    NextServant,
    WorldMapToggle,
    OpenCoffin
}

public static class GameInputBindings
{
    private const string PlayerPrefsPrefix = "UnityGame.InputBinding.";
    private static readonly Dictionary<GameplayAction, Key> Current = new Dictionary<GameplayAction, Key>();
    private static bool loaded;

    public static Key GetKey(GameplayAction action)
    {
        EnsureLoaded();
        return Current.TryGetValue(action, out Key key) ? key : GetDefault(action);
    }

    public static bool WasPressedThisFrame(GameplayAction action)
    {
        // The bed interaction takes priority over picking up loot / using the Core while in range.
        if (action == GameplayAction.CollectCoreFlesh && BedSleepInteraction.ShouldReserveInteractKey)
            return false;
        return WasPressedThisFrame(GetKey(action));
    }

    public static bool IsPressed(GameplayAction action) => IsPressed(GetKey(action));

    /// <summary>
    /// Escape always remains a reliable overlay/pause key even if the Pause action was rebound.
    /// This must be shared by every overlay so an Escape press cannot be consumed by one script
    /// while another script still thinks the menu is open.
    /// </summary>
    public static bool WasPausePressedThisFrame()
    {
        Keyboard keyboard = Keyboard.current;
        return (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) ||
               WasPressedThisFrame(GameplayAction.Pause);
    }

    public static bool WasPressedThisFrame(Key key)
    {
        KeyControl control = FindControl(key);
        return control != null && control.wasPressedThisFrame;
    }

    public static bool IsPressed(Key key)
    {
        KeyControl control = FindControl(key);
        return control != null && control.isPressed;
    }

    public static void SetKey(GameplayAction action, Key key)
    {
        EnsureLoaded();
        if (key == Key.None) return;
        Current[action] = key;
        PlayerPrefs.SetInt(PlayerPrefsPrefix + action, (int)key);
        PlayerPrefs.Save();
    }

    public static bool IsKeyUsedByOtherAction(GameplayAction action, Key key)
    {
        EnsureLoaded();
        foreach (KeyValuePair<GameplayAction, Key> pair in Current)
            if (pair.Key != action && pair.Value == key)
                return true;
        return false;
    }

    public static void ResetToDefaults()
    {
        Current.Clear();
        foreach (GameplayAction action in Enum.GetValues(typeof(GameplayAction)))
        {
            Key key = GetDefault(action);
            Current[action] = key;
            PlayerPrefs.SetInt(PlayerPrefsPrefix + action, (int)key);
        }
        PlayerPrefs.Save();
        loaded = true;
    }

    public static KeyControl FindControl(Key key)
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return null;
        // Keyboard.allKeys is a ReadOnlyArray in the Input System, not a raw array.
        foreach (KeyControl keyControl in keyboard.allKeys)
            if (keyControl != null && keyControl.keyCode == key)
                return keyControl;
        return null;
    }

    public static string GetKeyDisplayName(Key key)
    {
        KeyControl control = FindControl(key);
        if (control != null && !string.IsNullOrWhiteSpace(control.displayName))
            return control.displayName;
        return key.ToString();
    }

    public static string GetActionDisplayName(GameplayAction action)
    {
        switch (action)
        {
            case GameplayAction.MoveForward: return "Déplacement — avancer";
            case GameplayAction.MoveBackward: return "Déplacement — reculer";
            case GameplayAction.MoveLeft: return "Déplacement — gauche";
            case GameplayAction.MoveRight: return "Déplacement — droite";
            case GameplayAction.Jump: return "Saut";
            case GameplayAction.Dash: return "Dash / esquive";
            case GameplayAction.DiveAttack: return "Attaque plongeante (V au sol / en l’air)";
            case GameplayAction.Inventory: return "Inventaire";
            case GameplayAction.CommandServants: return "Gestion des serviteurs";
            case GameplayAction.Pause: return "Pause / retour";
            case GameplayAction.CorruptBody: return "Corrompre un corps";
            case GameplayAction.OpenCore: return "Ouvrir le panneau du Core";
            case GameplayAction.CollectCoreFlesh: return "Ramasser / récupérer la chair du Core";
            case GameplayAction.UpgradeCoreFarm: return "Améliorer la ferme du Core";
            case GameplayAction.RecallServant: return "Rappeler le serviteur sélectionné";
            case GameplayAction.PreviousServant: return "Serviteur précédent";
            case GameplayAction.NextServant: return "Serviteur suivant";
            case GameplayAction.WorldMapToggle: return "Ouvrir / fermer la carte";
            case GameplayAction.OpenCoffin: return "Ouvrir le cercueil d'investissement";
            default: return action.ToString();
        }
    }

    private static void EnsureLoaded()
    {
        if (loaded) return;
        Current.Clear();
        foreach (GameplayAction action in Enum.GetValues(typeof(GameplayAction)))
        {
            Key key = GetDefault(action);
            string preferenceKey = PlayerPrefsPrefix + action;
            if (PlayerPrefs.HasKey(preferenceKey))
            {
                int stored = PlayerPrefs.GetInt(preferenceKey, (int)key);
                if (Enum.IsDefined(typeof(Key), stored) && (Key)stored != Key.None)
                    key = (Key)stored;
            }
            Current[action] = key;
        }
        loaded = true;
    }

    private static Key GetDefault(GameplayAction action)
    {
        switch (action)
        {
            // Unity Input System key codes follow physical keyboard positions; W/A/S/D are
            // the usual Z/Q/S/D positions on an AZERTY keyboard.
            case GameplayAction.MoveForward: return Key.W;
            case GameplayAction.MoveBackward: return Key.S;
            case GameplayAction.MoveLeft: return Key.A;
            case GameplayAction.MoveRight: return Key.D;
            case GameplayAction.Jump: return Key.Space;
            case GameplayAction.Dash: return Key.E;
            case GameplayAction.DiveAttack: return Key.V;
            case GameplayAction.Inventory: return Key.B;
            case GameplayAction.CommandServants: return Key.Tab;
            case GameplayAction.Pause: return Key.Escape;
            case GameplayAction.CorruptBody: return Key.G;
            case GameplayAction.OpenCore: return Key.F;
            case GameplayAction.CollectCoreFlesh: return Key.R;
            case GameplayAction.UpgradeCoreFarm: return Key.U;
            case GameplayAction.RecallServant: return Key.T;
            case GameplayAction.PreviousServant: return Key.UpArrow;
            case GameplayAction.NextServant: return Key.DownArrow;
            case GameplayAction.WorldMapToggle: return Key.Z;
            case GameplayAction.OpenCoffin: return Key.C;
            default: return Key.None;
        }
    }
}
