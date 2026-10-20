using UnityEngine;

public static class CameraModelOverlayBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateIfMissing()
    {
        if (Object.FindFirstObjectByType<ARModelViewer>() != null)
        {
            return;
        }

        GameObject root = new GameObject("AR Model Viewer");
        root.AddComponent<ARModelViewer>();
    }
}
