using UnityEngine;

/// <summary>
/// Shared combat-height helper. Compares the bottom of an actor's real collision shape
/// instead of assuming that every prefab pivot is placed at its feet.
/// </summary>
public static class CombatVerticalUtility
{
    public static float GetFootHeight(Transform actor)
    {
        if (actor == null) return 0f;

        CharacterController characterController = actor.GetComponent<CharacterController>();
        if (characterController != null && characterController.enabled)
            return characterController.bounds.min.y;

        Collider rootCollider = actor.GetComponent<Collider>();
        if (IsUsable(rootCollider) && !rootCollider.isTrigger)
            return rootCollider.bounds.min.y;

        Collider[] children = actor.GetComponentsInChildren<Collider>(false);
        Collider bestSolid = null;
        Collider bestAny = IsUsable(rootCollider) ? rootCollider : null;
        float lowestSolid = float.PositiveInfinity;
        float lowestAny = bestAny != null ? bestAny.bounds.min.y : float.PositiveInfinity;

        for (int i = 0; i < children.Length; i++)
        {
            Collider collider = children[i];
            if (!IsUsable(collider)) continue;

            float bottom = collider.bounds.min.y;
            if (bottom < lowestAny)
            {
                lowestAny = bottom;
                bestAny = collider;
            }

            if (!collider.isTrigger && bottom < lowestSolid)
            {
                lowestSolid = bottom;
                bestSolid = collider;
            }
        }

        if (bestSolid != null) return lowestSolid;
        if (bestAny != null) return lowestAny;
        return actor.position.y;
    }

    public static float FootHeightDifference(Transform a, Transform b)
    {
        if (a == null || b == null) return float.PositiveInfinity;
        return Mathf.Abs(GetFootHeight(a) - GetFootHeight(b));
    }

    private static bool IsUsable(Collider collider)
    {
        return collider != null && collider.enabled && collider.gameObject.activeInHierarchy;
    }
}
