using UnityEngine;

public static class CameraModelOverlayBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateIfMissing()
    {
        if (Object.FindFirstObjectByType<CameraModelOverlayApp>() != null)
        {
            return;
        }

        GameObject root = new GameObject("Camera Model Overlay App");
        root.AddComponent<CameraModelOverlayApp>();
    }
}
