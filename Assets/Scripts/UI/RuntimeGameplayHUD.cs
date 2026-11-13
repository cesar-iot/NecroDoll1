using UnityEngine;

/// <summary>
/// Intentionally inert compatibility component. Health bars are owned by the
/// hand-authored Canvas in the game scenes; this script no longer creates runtime HUDs.
/// It remains as a no-op so an existing serialized component does not become a missing script.
/// </summary>
[AddComponentMenu("")]
public sealed class RuntimeGameplayHUD : MonoBehaviour
{
    // Deliberately no runtime bootstrap, Canvas, bar creation, or health binding.
}
