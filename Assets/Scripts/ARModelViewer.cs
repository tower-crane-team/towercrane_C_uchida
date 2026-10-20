using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Unity.XR.CoreUtils;

/// <summary>Runtime AR Foundation viewer. Model transforms are never scaled by this component.</summary>
public sealed class ARModelViewer : MonoBehaviour
{
    private const string ModelResource = "AllAssembly";
    private const string SaveKey = "ARModelViewer.LastPlacement.v1";
    private static readonly List<ARRaycastHit> Hits = new List<ARRaycastHit>();
    private ARRaycastManager raycasts;
    private ARSession session;
    private Camera arCamera;
    private GameObject model;
    private Text status;
    private bool placed;
    private bool adjusting;
    private bool transparent;
    private bool fine = true;
    private Vector3 initialPosition;
    private Quaternion initialRotation;
    private readonly Dictionary<Renderer, Material[]> originalMaterials = new Dictionary<Renderer, Material[]>();
    private readonly List<Material> modeMaterials = new List<Material>();

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
        SetupAR();
        SetupUI();
        LoadModel();
    }

    private void SetupAR()
    {
        // AR Foundation's own scene utility creates both components on the AR Session object.
        gameObject.AddComponent<ARInputManager>();
        session = gameObject.AddComponent<ARSession>();

        GameObject originObject = new GameObject("XR Origin");
        originObject.transform.SetParent(transform, false);
        XROrigin origin = originObject.AddComponent<XROrigin>();

        GameObject cameraOffset = new GameObject("Camera Offset");
        cameraOffset.transform.SetParent(originObject.transform, false);

        // Reuse the scene camera so the AR setup does not introduce a second enabled MainCamera.
        arCamera = Camera.main;
        if (arCamera == null)
        {
            GameObject cameraObject = new GameObject("Main Camera");
            arCamera = cameraObject.AddComponent<Camera>();
        }

        arCamera.tag = "MainCamera";
        arCamera.transform.SetParent(cameraOffset.transform, false);
        arCamera.transform.localPosition = Vector3.zero;
        arCamera.transform.localRotation = Quaternion.identity;
        arCamera.clearFlags = CameraClearFlags.SolidColor;
        arCamera.backgroundColor = Color.black;

        GetOrAddComponent<ARCameraManager>(arCamera.gameObject);
        GetOrAddComponent<ARCameraBackground>(arCamera.gameObject);

        TrackedPoseDriver poseDriver = GetOrAddComponent<TrackedPoseDriver>(arCamera.gameObject);
        InputAction positionAction = new InputAction("AR Camera Position", binding: "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
        positionAction.AddBinding("<HandheldARInputDevice>/devicePosition");
        InputAction rotationAction = new InputAction("AR Camera Rotation", binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
        rotationAction.AddBinding("<HandheldARInputDevice>/deviceRotation");
        poseDriver.positionInput = new InputActionProperty(positionAction);
        poseDriver.rotationInput = new InputActionProperty(rotationAction);
        poseDriver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;

        origin.Camera = arCamera;
        origin.CameraFloorOffsetObject = cameraOffset;
        raycasts = originObject.AddComponent<ARRaycastManager>();
        ARPlaneManager planes = originObject.AddComponent<ARPlaneManager>();
        planes.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;
        originObject.AddComponent<ARAnchorManager>();
    }

    private static T GetOrAddComponent<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        return component != null ? component : target.AddComponent<T>();
    }

    private void LoadModel()
    {
        GameObject prefab = Resources.Load<GameObject>(ModelResource);
        if (prefab == null)
        {
            SetStatus("AllAssembly.fbx が Resources から読み込めません。Assets/Resources/AllAssembly.fbx を確認してください。");
            return;
        }
        model = Instantiate(prefab);
        model.name = prefab.name;
        model.SetActive(false);
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            originalMaterials[r] = r.sharedMaterials;
        SetStatus("ARを初期化中です。平面が見つかったら画面をタップしてください。");
    }

    private void Update()
    {
        if (ARSession.state == ARSessionState.Unsupported || ARSession.state == ARSessionState.NeedsInstall || ARSession.state == ARSessionState.Installing)
        {
            SetStatus("この端末でARを開始できません。ARCore対応端末とGoogle Play Services for ARを確認してください。");
            return;
        }
        if (ARSession.state == ARSessionState.SessionInitializing || ARSession.state == ARSessionState.None)
            SetStatus("ARを初期化中です。カメラ権限を許可し、周囲をゆっくり映してください。");
        if (!placed && Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
        {
            int id = Touchscreen.current.primaryTouch.touchId.ReadValue();
            if (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject(id))
                TryPlace(Touchscreen.current.primaryTouch.position.ReadValue());
        }
        else if (!placed && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
            TryPlace(Mouse.current.position.ReadValue());
    }

    private void TryPlace(Vector2 screenPoint)
    {
        if (raycasts == null || model == null) return;
        if (!raycasts.Raycast(screenPoint, Hits, TrackableType.PlaneWithinPolygon))
        {
            SetStatus("配置できる平面がまだ見つかりません。床面をゆっくり映して再試行してください。");
            return;
        }
        Pose pose = Hits[0].pose;
        model.transform.SetPositionAndRotation(pose.position, pose.rotation);
        initialPosition = pose.position;
        initialRotation = pose.rotation;
        model.SetActive(true);
        placed = true;
        adjusting = true;
        SetStatus("配置済み・調整中。矢印で移動、回転で向きを合わせて「確定」を押してください。");
    }

    private void SetupUI()
    {
        GameObject eventSystem = new GameObject("AR UI EventSystem");
        eventSystem.AddComponent<EventSystem>();
        eventSystem.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        GameObject canvasObject = new GameObject("AR Viewer UI");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        canvasObject.AddComponent<GraphicRaycaster>();
        DontDestroyOnLoad(canvasObject);
        status = MakeText(canvas.transform, "起動中", new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(980, 150), new Vector2(0, -100), 25);
        MakeButton(canvas.transform, "細 / 粗", new Vector2(0.5f, 0), new Vector2(-300, 150), () => { fine = !fine; SetStatus(fine ? "細かな調整モード" : "大きな調整モード"); });
        MakeButton(canvas.transform, "確定", new Vector2(0.5f, 0), new Vector2(0, 150), () => { adjusting = false; SavePlacement(); SetStatus("配置を端末に保存しました。再認識は同じ座標系が保たれる場合に限られます。"); });
        MakeButton(canvas.transform, "取消", new Vector2(0.5f, 0), new Vector2(300, 150), CancelAdjustment);
        MakeButton(canvas.transform, "保存配置を再表示", new Vector2(0.5f, 0), new Vector2(0, 235), RestorePlacement);
        MakeButton(canvas.transform, "半透明", new Vector2(0, 0.5f), new Vector2(150, 40), ToggleTransparency);
        MakeButton(canvas.transform, "通常表示", new Vector2(0, 0.5f), new Vector2(150, -45), () => SetTransparency(false));
        MakeButton(canvas.transform, "移動 X−", new Vector2(1, 0.5f), new Vector2(-280, 180), () => Translate(Vector3.left));
        MakeButton(canvas.transform, "移動 X＋", new Vector2(1, 0.5f), new Vector2(-90, 180), () => Translate(Vector3.right));
        MakeButton(canvas.transform, "移動 Y−", new Vector2(1, 0.5f), new Vector2(-280, 100), () => Translate(Vector3.down));
        MakeButton(canvas.transform, "移動 Y＋", new Vector2(1, 0.5f), new Vector2(-90, 100), () => Translate(Vector3.up));
        MakeButton(canvas.transform, "移動 Z−", new Vector2(1, 0.5f), new Vector2(-280, 20), () => Translate(Vector3.back));
        MakeButton(canvas.transform, "移動 Z＋", new Vector2(1, 0.5f), new Vector2(-90, 20), () => Translate(Vector3.forward));
        MakeButton(canvas.transform, "回転 −", new Vector2(1, 0.5f), new Vector2(-280, -70), () => Rotate(-1));
        MakeButton(canvas.transform, "回転 ＋", new Vector2(1, 0.5f), new Vector2(-90, -70), () => Rotate(1));
    }

    private void Translate(Vector3 localAxis)
    {
        if (!CanAdjust()) return;
        model.transform.position += model.transform.rotation * localAxis * (fine ? 0.05f : 1f);
        UpdatePoseStatus();
    }

    private void Rotate(float direction)
    {
        if (!CanAdjust()) return;
        model.transform.Rotate(Vector3.up, direction * (fine ? 1f : 15f), Space.World);
        UpdatePoseStatus();
    }

    private bool CanAdjust()
    {
        if (!placed || !adjusting) { SetStatus("先にモデルを配置し、「取消」で調整を開始してください。"); return false; }
        return model != null;
    }

    private void UpdatePoseStatus()
    {
        Vector3 p = model.transform.position, e = model.transform.eulerAngles;
        SetStatus(string.Format("調整中 位置(m): {0:F2}, {1:F2}, {2:F2} / 回転(°): {3:F1}, {4:F1}, {5:F1}", p.x, p.y, p.z, e.x, e.y, e.z));
    }

    private void CancelAdjustment()
    {
        if (model == null) return;
        if (!placed) { TryPlace(new Vector2(Screen.width / 2f, Screen.height / 2f)); return; }
        model.transform.SetPositionAndRotation(initialPosition, initialRotation);
        adjusting = true;
        UpdatePoseStatus();
    }

    private void SavePlacement()
    {
        if (model == null || !placed) return;
        Placement p = new Placement { modelId = ModelResource, position = model.transform.position, rotation = model.transform.rotation };
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(p));
        PlayerPrefs.Save();
    }

    private void RestorePlacement()
    {
        if (!PlayerPrefs.HasKey(SaveKey)) { SetStatus("保存済み配置がありません。画面をタップして配置してください。"); return; }
        try
        {
            Placement p = JsonUtility.FromJson<Placement>(PlayerPrefs.GetString(SaveKey));
            if (p == null || p.modelId != ModelResource || model == null) { SetStatus("保存データが壊れているか、対応モデルがありません。新しく配置してください。"); return; }
            model.transform.SetPositionAndRotation(p.position, p.rotation);
            model.SetActive(true); placed = true; adjusting = true;
            initialPosition = p.position; initialRotation = p.rotation;
            SetStatus("保存座標を読み込みました。現実位置との一致はAR座標系に依存します。周囲を確認して調整してください。");
        }
        catch (Exception e) { SetStatus("保存データを読み込めません: " + e.Message); }
    }

    private void ToggleTransparency() { SetTransparency(!transparent); }
    private void SetTransparency(bool value)
    {
        transparent = value;
        if (model == null) return;
        foreach (KeyValuePair<Renderer, Material[]> pair in originalMaterials)
        {
            if (pair.Key == null) continue;
            pair.Key.sharedMaterials = pair.Value;
        }
        foreach (Material material in modeMaterials)
            if (material != null) Destroy(material);
        modeMaterials.Clear();
        if (!value) { SetStatus("通常表示です。"); return; }
        foreach (KeyValuePair<Renderer, Material[]> pair in originalMaterials)
        {
            if (pair.Key == null) continue;
            Material[] mats = new Material[pair.Value.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                mats[i] = new Material(pair.Value[i]);
                modeMaterials.Add(mats[i]);
                Color c = mats[i].color; c.a = value ? 0.35f : 1f; mats[i].color = c;
                if (value) { mats[i].SetFloat("_Surface", 1); mats[i].SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha); mats[i].SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); mats[i].SetInt("_ZWrite", 0); mats[i].EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mats[i].renderQueue = 3000; }
            }
            pair.Key.materials = mats;
        }
        SetStatus("半透明表示です。元マテリアルは変更していません。");
    }

    private Button MakeButton(Transform parent, string label, Vector2 anchor, Vector2 position, Action action)
    {
        GameObject go = new GameObject(label);
        go.transform.SetParent(parent, false);
        Image image = go.AddComponent<Image>(); image.color = new Color(0.06f, 0.12f, 0.16f, 0.88f);
        RectTransform rect = image.rectTransform; rect.anchorMin = rect.anchorMax = anchor; rect.sizeDelta = new Vector2(175, 68); rect.anchoredPosition = position;
        Button button = go.AddComponent<Button>(); button.onClick.AddListener(() => action());
        Text text = go.AddComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.text = label; text.fontSize = 23; text.alignment = TextAnchor.MiddleCenter; text.color = Color.white; text.raycastTarget = false;
        return button;
    }

    private Text MakeText(Transform parent, string value, Vector2 min, Vector2 max, Vector2 size, Vector2 position, int fontSize)
    {
        GameObject go = new GameObject("Status"); go.transform.SetParent(parent, false);
        Text text = go.AddComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.text = value; text.fontSize = fontSize; text.alignment = TextAnchor.MiddleCenter; text.color = Color.white;
        RectTransform rect = text.rectTransform; rect.anchorMin = min; rect.anchorMax = max; rect.sizeDelta = size; rect.anchoredPosition = position;
        return text;
    }

    private void SetStatus(string message) { if (status != null) status.text = message; }
    [Serializable] private sealed class Placement { public string modelId; public Vector3 position; public Quaternion rotation; }
}
