using UnityEngine;

/// <summary>
/// Defines how difficult an attack is to interrupt. Incoming attacks interrupt active attacks
/// when their priority is high enough. An active class marked uninterruptible ignores normal hits.
/// </summary>
[CreateAssetMenu(menuName = "Combat System/Attack Class", fileName = "AttackClass_")]
public sealed class CombatAttackClassDefinition : ScriptableObject
{
    [SerializeField] private string displayName = "Light";
    [SerializeField] private int priority = 10;
    [Tooltip("If enabled, another attack of the same priority can interrupt this class.")]
    [SerializeField] private bool canBeInterruptedByEqualPriority = true;
    [Tooltip("This class cannot be interrupted by ordinary hit reactions. Death and explicit scripted cancels still apply.")]
    [SerializeField] private bool uninterruptible;

    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    public int Priority => priority;
    public bool Uninterruptible => uninterruptible;
    public bool CanBeInterruptedByEqualPriority => canBeInterruptedByEqualPriority;

    public bool CanBeInterruptedBy(CombatAttackClassDefinition incoming)
    {
        if (uninterruptible || incoming == null) return false;
        if (incoming.priority > priority) return true;
        if (incoming.priority < priority) return false;
        return canBeInterruptedByEqualPriority;
    }
}
