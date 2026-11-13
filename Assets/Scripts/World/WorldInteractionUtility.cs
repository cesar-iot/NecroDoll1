using UnityEngine;

/// <summary>
/// Shared helper for ordinary world interactions such as beds and coffins.
/// Core interaction range is intentionally handled only by CathedralMenuUI so its
/// runtime test exactly matches the Core's visible interaction cylinder.
/// </summary>
public static class WorldInteractionUtility
{
    private const float FootOffset = 0.025f;
    private static int lastCollectActionClaimFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetInputClaims()
    {
        lastCollectActionClaimFrame = -1;
    }

    /// <summary>
    /// Arbitrates the shared Collect/R input for this frame. Multiple world objects poll the same
    /// Input System action, so their range/priority checks alone cannot prevent double collection.
    /// Call only after the intended interactable has passed its eligibility checks.
    /// </summary>
    public static bool TryClaimCollectActionThisFrame()
    {
        int frame = Time.frameCount;
        if (lastCollectActionClaimFrame == frame) return false;
        lastCollectActionClaimFrame = frame;
        return true;
    }

    public static bool IsWithinRange(Transform player, Transform target, float horizontalRange, float verticalRange)
    {
        if (player == null || target == null || horizontalRange < 0f || verticalRange < 0f)
            return false;

        Vector3 playerPoint = GetFeetPoint(player);
        Vector3 targetPoint = GetTargetPoint(target, playerPoint);
        Vector3 delta = targetPoint - playerPoint;
        float safeHorizontalRange = Mathf.Max(0f, horizontalRange);
        // Each ordinary interaction provides its own vertical tolerance; no global cap is added.
        float safeVerticalRange = Mathf.Max(0f, verticalRange);
        float horizontalSqr = delta.x * delta.x + delta.z * delta.z;

        return horizontalSqr <= safeHorizontalRange * safeHorizontalRange &&
               Mathf.Abs(delta.y) <= safeVerticalRange;
    }

    public static Vector3 GetFeetPoint(Transform actor)
    {
        if (actor == null) return Vector3.zero;

        CharacterController characterController = actor.GetComponent<CharacterController>();
        if (characterController == null)
            characterController = actor.GetComponentInChildren<CharacterController>(true);
        if (characterController != null && characterController.enabled && characterController.gameObject.activeInHierarchy)
        {
            Bounds bounds = characterController.bounds;
            if (IsFinite(bounds.center) && IsFinite(bounds.min))
                return new Vector3(bounds.center.x, bounds.min.y + FootOffset, bounds.center.z);
        }

        CapsuleCollider capsule = actor.GetComponent<CapsuleCollider>();
        if (capsule == null) capsule = actor.GetComponentInChildren<CapsuleCollider>(true);
        if (capsule != null && capsule.enabled && capsule.gameObject.activeInHierarchy)
        {
            Bounds bounds = capsule.bounds;
            if (IsFinite(bounds.center) && IsFinite(bounds.min))
                return new Vector3(bounds.center.x, bounds.min.y + FootOffset, bounds.center.z);
        }

        Collider rootCollider = actor.GetComponent<Collider>();
        if (rootCollider != null && rootCollider.enabled)
        {
            Bounds bounds = rootCollider.bounds;
            if (IsFinite(bounds.center) && IsFinite(bounds.min))
                return new Vector3(bounds.center.x, bounds.min.y + FootOffset, bounds.center.z);
        }

        return IsFinite(actor.position) ? actor.position : Vector3.zero;
    }


    public static Vector3 GetTargetPoint(Transform target, Vector3 fromPoint)
    {
        if (target == null) return fromPoint;

        // Use the closest solid collider only to improve horizontal side distance. Critically,
        // do NOT use its Y: a bed/collider can extend far below or above its visual origin.
        // The vertical gate always compares against target.position.y. Assign an explicit
        // empty Interaction Point at Princess's foot height for predictable results.
        Collider[] colliders = target.GetComponentsInChildren<Collider>(true);
        Vector3 nearestPoint = target.position;
        float nearestDistance = float.PositiveInfinity;
        bool foundCollider = false;

        for (int i = 0; i < colliders.Length; i++)
        {
            Collider candidate = colliders[i];
            if (candidate == null || !candidate.enabled || !candidate.gameObject.activeInHierarchy || candidate.isTrigger)
                continue;

            Vector3 point = candidate.ClosestPoint(fromPoint);
            float distance = (point - fromPoint).sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearestPoint = point;
                foundCollider = true;
            }
        }

        if (!foundCollider) return target.position;
        return new Vector3(nearestPoint.x, target.position.y, nearestPoint.z);
    }

    // Finite-value guards used by GetFeetPoint to avoid invalid physics bounds
    // propagating into interaction distance calculations. Kept local for Unity/C# compatibility.
    private static bool IsFinite(Vector3 value)
    {
        return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

}
