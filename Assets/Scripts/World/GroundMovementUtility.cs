using UnityEngine;

/// <summary>
/// Shared ground/obstacle helper for actors that do not rely on a baked NavMesh.
/// Raycasts deliberately ignore actors and triggers, and never snap an actor to a
/// walkable surface far above its current floor (for example the top of an overhead bridge).
/// </summary>
public static class GroundMovementUtility
{
    public static Vector3 SteerAroundObstacles(Transform actor, Vector3 desiredDirection, float probeDistance = 1.1f)
    {
        desiredDirection.y = 0f;
        if (desiredDirection.sqrMagnitude < 0.0001f) return Vector3.zero;
        desiredDirection.Normalize();

        Vector3 origin = actor.position + Vector3.up * 1.1f + desiredDirection * 0.45f;
        if (!TryFindObstacle(actor, origin, desiredDirection, probeDistance, out _))
            return desiredDirection;

        Vector3[] alternatives =
        {
            Quaternion.Euler(0f, 45f, 0f) * desiredDirection,
            Quaternion.Euler(0f, -45f, 0f) * desiredDirection,
            Quaternion.Euler(0f, 90f, 0f) * desiredDirection,
            Quaternion.Euler(0f, -90f, 0f) * desiredDirection,
            Quaternion.Euler(0f, 135f, 0f) * desiredDirection,
            Quaternion.Euler(0f, -135f, 0f) * desiredDirection
        };

        for (int i = 0; i < alternatives.Length; i++)
        {
            Vector3 candidate = alternatives[i].normalized;
            Vector3 candidateOrigin = actor.position + Vector3.up * 1.1f + candidate * 0.45f;
            if (!TryFindObstacle(actor, candidateOrigin, candidate, probeDistance, out _))
                return candidate;
        }

        return Vector3.zero;
    }

    /// <summary>
    /// Finds the highest walkable surface at or slightly above the requested ground height.
    /// The height cap prevents choosing a different floor several metres above the target.
    /// </summary>
    public static bool TryGetGroundPoint(
        Vector3 requested,
        Transform actor,
        out Vector3 groundPoint,
        float castHeight = 8f,
        float castDistance = 18f,
        float maxAboveRequested = 0.6f)
    {
        float safeCastHeight = Mathf.Max(1f, castHeight);
        float safeCastDistance = Mathf.Max(safeCastHeight + 1f, castDistance);
        Vector3 origin = new Vector3(requested.x, requested.y + safeCastHeight, requested.z);
        RaycastHit[] hits = Physics.RaycastAll(
            origin, Vector3.down, safeCastDistance, ~0, QueryTriggerInteraction.Ignore);

        if (hits == null || hits.Length == 0)
        {
            groundPoint = requested;
            return false;
        }

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.isTrigger || IsSelfOrActor(col, actor) || hits[i].normal.y < 0.35f)
                continue;

            // The ray begins above the target, so this also skips elevated floors and props.
            if (hits[i].point.y > requested.y + Mathf.Max(0.1f, maxAboveRequested))
                continue;

            groundPoint = hits[i].point + Vector3.up * 0.035f;
            return true;
        }

        groundPoint = requested;
        return false;
    }

    /// <summary>
    /// Snaps the actor's collider bottom to a nearby ground surface. Large vertical jumps are
    /// rejected, so multi-storey maps cannot accidentally relocate a unit to an upper platform.
    /// </summary>
    public static void SnapToGround(
        Transform actor,
        float probeHeight = 3f,
        float probeDistance = 8f,
        float verticalOffset = 0.025f,
        float maxGroundAboveRoot = 0.8f)
    {
        TrySnapToGround(actor, probeHeight, probeDistance, verticalOffset, maxGroundAboveRoot);
    }

    /// <summary>
    /// Attempts to snap an actor's collider bottom to a valid ground surface. Returns false when
    /// no suitable surface is found, allowing bodies to keep gravity rather than being frozen in air.
    /// </summary>
    public static bool TrySnapToGround(
        Transform actor,
        float probeHeight = 3f,
        float probeDistance = 8f,
        float verticalOffset = 0.025f,
        float maxGroundAboveRoot = 0.8f)
    {
        if (actor == null) return false;

        float safeHeight = Mathf.Max(0.5f, probeHeight);
        float safeDistance = Mathf.Max(1f, probeDistance);
        float initialY = actor.position.y;
        Vector3 origin = actor.position + Vector3.up * safeHeight;
        RaycastHit[] hits = Physics.RaycastAll(
            origin, Vector3.down, safeHeight + safeDistance, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        Collider[] actorColliders = actor.GetComponentsInChildren<Collider>(true);

        float lowestColliderOffset = 0f;
        bool foundActorCollider = false;
        for (int c = 0; c < actorColliders.Length; c++)
        {
            Collider actorCollider = actorColliders[c];
            if (actorCollider == null || !actorCollider.enabled || actorCollider.isTrigger) continue;
            float offset = actorCollider.bounds.min.y - initialY;
            if (!foundActorCollider || offset < lowestColliderOffset)
                lowestColliderOffset = offset;
            foundActorCollider = true;
        }

        float allowedAbove = Mathf.Max(0.15f, maxGroundAboveRoot);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.isTrigger || IsSelfOrActor(col, actor) || hits[i].normal.y < 0.35f)
                continue;

            // A finite cap avoids snapping to a different storey or a ceiling-side object.
            if (hits[i].point.y > initialY + allowedAbove)
                continue;

            Vector3 p = actor.position;
            p.y = hits[i].point.y - (foundActorCollider ? lowestColliderOffset : 0f) + verticalOffset;
            if (float.IsNaN(p.y) || float.IsInfinity(p.y)) return false;
            actor.position = p;
            Physics.SyncTransforms();
            return true;
        }

        return false;
    }

    public static void MoveOnGround(Transform actor, Vector3 target, float speed, float deltaTime, float rotationSpeed)
    {
        Vector3 direction = target - actor.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0004f)
        {
            SnapToGround(actor);
            return;
        }

        direction.Normalize();
        direction = SteerAroundObstacles(actor, direction);
        if (direction.sqrMagnitude > 0.0001f)
        {
            Vector3 next = actor.position + direction * speed * deltaTime;
            actor.position = next;
            Quaternion desiredRotation = Quaternion.LookRotation(direction, Vector3.up);
            actor.rotation = Quaternion.Slerp(actor.rotation, desiredRotation, rotationSpeed * deltaTime);
        }

        SnapToGround(actor);
    }

    private static bool TryFindObstacle(Transform actor, Vector3 origin, Vector3 direction, float distance, out RaycastHit nearest)
    {
        nearest = default;
        RaycastHit[] hits = Physics.SphereCastAll(origin, 0.22f, direction, distance, ~0, QueryTriggerInteraction.Ignore);
        float nearestDistance = float.PositiveInfinity;
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider collider = hits[i].collider;
            if (collider == null || IsSelfOrActor(collider, actor)) continue;
            if (hits[i].distance < nearestDistance)
            {
                nearestDistance = hits[i].distance;
                nearest = hits[i];
                found = true;
            }
        }
        return found;
    }

    private static bool IsSelfOrActor(Collider collider, Transform actor)
    {
        if (collider == null) return true;
        Transform hitTransform = collider.transform;
        if (actor != null && (hitTransform == actor || hitTransform.IsChildOf(actor))) return true;
        if (hitTransform.GetComponentInParent<EnemyHealth>() != null) return true;
        if (hitTransform.GetComponentInParent<ServantController>() != null) return true;
        if (hitTransform.GetComponentInParent<PrincessController>() != null) return true;
        if (hitTransform.GetComponentInParent<LootPickup>() != null) return true;
        if (hitTransform.GetComponentInParent<MaterialLootPickup>() != null) return true;
        if (hitTransform.GetComponentInParent<CorruptibleObject>() != null) return true;
        if (hitTransform.GetComponentInParent<CathedralCore>() != null) return true;
        return false;
    }
}
