using UnityEngine;
using UnityEngine.EventSystems;

namespace Project.DollCreatorStandalone
{
    [DisallowMultipleComponent]
    public sealed class DollCreatorOrbitInput : MonoBehaviour, IDragHandler, IScrollHandler
    {
        public DollCreatorOrbitCamera orbitCamera;

        public void OnDrag(PointerEventData eventData)
        {
            if (orbitCamera != null && eventData != null) orbitCamera.Orbit(eventData.delta);
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (orbitCamera != null && eventData != null)
                orbitCamera.Zoom(eventData.scrollDelta.y, eventData.position);
        }
    }
}
