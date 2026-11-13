using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Optional arc traversal for authored Unity OffMeshLinks. Attach to an enemy/servant NavMeshAgent,
/// or let those actors add it when their jump-link option is enabled. Links must be authored in the
/// scene/NavMesh; this component deliberately does not invent paths through arbitrary geometry.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent))]
public sealed class NavMeshAgentJumpLinkTraversal : MonoBehaviour
{
    [SerializeField] private NavMeshAgent agent;
    [SerializeField, Min(0.05f)] private float traversalDuration = 0.42f;
    [SerializeField, Min(0f)] private float jumpArcHeight = 1.15f;
    [SerializeField] private bool faceTravelDirection = true;

    private bool traversing;
    private bool previousStopped;
    private bool previousAutoTraverse = true;
    private bool hasSavedAgentSettings;
    private Vector3 lastLinkStart;

    private void Awake()
    {
        ResolveAgent();
        ConfigureAgentForManualTraversal();
    }

    private void OnEnable()
    {
        ResolveAgent();
        ConfigureAgentForManualTraversal();
    }

    private void ConfigureAgentForManualTraversal()
    {
        if (agent == null) return;
        if (!hasSavedAgentSettings)
        {
            previousAutoTraverse = agent.autoTraverseOffMeshLink;
            hasSavedAgentSettings = true;
        }
        agent.autoTraverseOffMeshLink = false;
    }

    private void Update()
    {
        if (traversing || agent == null || !agent.enabled || !agent.isOnNavMesh || !agent.isOnOffMeshLink)
            return;
        StartCoroutine(TraverseCurrentLink());
    }

    private void ResolveAgent()
    {
        if (agent == null) agent = GetComponent<NavMeshAgent>();
    }

    private IEnumerator TraverseCurrentLink()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh || !agent.isOnOffMeshLink)
            yield break;

        traversing = true;
        previousStopped = agent.isStopped;
        OffMeshLinkData link = agent.currentOffMeshLinkData;
        Vector3 start = transform.position;
        Vector3 end = link.endPos;
        lastLinkStart = start;
        if (faceTravelDirection)
        {
            Vector3 direction = end - start;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        }

        agent.isStopped = true;
        float elapsed = 0f;
        float duration = Mathf.Max(0.05f, traversalDuration);
        while (elapsed < duration && agent != null && agent.enabled && agent.isOnNavMesh)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            Vector3 position = Vector3.Lerp(start, end, t) + Vector3.up * (4f * jumpArcHeight * t * (1f - t));
            transform.position = position;
            agent.nextPosition = position;
            yield return null;
        }

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            transform.position = end;
            agent.nextPosition = end;
            agent.CompleteOffMeshLink();
            agent.isStopped = previousStopped;
        }
        traversing = false;
    }

    private void OnDisable()
    {
        if (traversing && agent != null && agent.enabled && agent.isOnNavMesh)
        {
            // If traversal is disabled mid-jump, return the actor to the link start and let the
            // agent's previous automatic policy resume. This avoids leaving a NavMeshAgent stuck.
            transform.position = lastLinkStart;
            agent.nextPosition = lastLinkStart;
            agent.isStopped = previousStopped;
        }
        traversing = false;
        if (agent != null && hasSavedAgentSettings)
            agent.autoTraverseOffMeshLink = previousAutoTraverse;
        hasSavedAgentSettings = false;
    }
}
