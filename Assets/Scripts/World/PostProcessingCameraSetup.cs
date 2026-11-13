using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps the project's global post-processing volume visible to every gameplay
/// camera in a scene. Add the GlobalPostProcessing prefab to each scene that
/// should use the shared look.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-10000)]
public sealed class PostProcessingCameraSetup : MonoBehaviour
{
    [Header("Camera configuration")]
    [SerializeField] private bool enablePostProcessing = true;
    [SerializeField] private bool enableHDR = true;

    [Header("Volume configuration")]
    [SerializeField] private string volumeLayerName = "PostProcessing";

    private int volumeLayer = -1;
    private int lastCameraCount = -1;

    private void Awake()
    {
        ResolveVolumeLayer();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void Start()
    {
        ApplyToLoadedCameras();
        lastCameraCount = Camera.allCamerasCount;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void LateUpdate()
    {
        // Re-apply only when cameras are added or activated at runtime.
        int currentCameraCount = Camera.allCamerasCount;
        if (currentCameraCount == lastCameraCount)
            return;

        lastCameraCount = currentCameraCount;
        ApplyToLoadedCameras();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyToLoadedCameras();
        lastCameraCount = Camera.allCamerasCount;
    }

    private void ResolveVolumeLayer()
    {
        volumeLayer = LayerMask.NameToLayer(volumeLayerName);
        if (volumeLayer < 0)
        {
            Debug.LogWarning(
                $"PostProcessingCameraSetup: layer '{volumeLayerName}' was not found. " +
                "The camera will keep its existing Volume Layer Mask.",
                this);
        }
    }

    private void ApplyToLoadedCameras()
    {
        if (!enablePostProcessing)
            return;

        if (volumeLayer < 0)
            ResolveVolumeLayer();

        Camera[] cameras = FindObjectsByType<Camera>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (Camera camera in cameras)
            ConfigureCamera(camera);
    }

    private void ConfigureCamera(Camera camera)
    {
        if (camera == null || camera.cameraType != CameraType.Game)
            return;

        UniversalAdditionalCameraData cameraData =
            camera.GetComponent<UniversalAdditionalCameraData>();

        if (cameraData == null)
            cameraData = camera.gameObject.AddComponent<UniversalAdditionalCameraData>();

        // Post-processing is evaluated on a Base camera. Overlay cameras inherit
        // the final image from their Base camera and should not process it again.
        if (cameraData.renderType == CameraRenderType.Overlay)
            return;

        cameraData.renderPostProcessing = true;

        if (enableHDR)
            camera.allowHDR = true;

        if (volumeLayer >= 0)
        {
            LayerMask mask = cameraData.volumeLayerMask;
            mask.value |= 1 << volumeLayer;
            cameraData.volumeLayerMask = mask;
        }
    }
}
