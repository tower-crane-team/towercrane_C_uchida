using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

public class CameraModelOverlayApp : MonoBehaviour
{
    [Header("Model Source")]
    [SerializeField] private GameObject modelPrefab;
    [SerializeField] private string resourcesModelPath = "AllAssembly";

    [Header("Placement")]
    [SerializeField] private Vector2 placementNormalized = new Vector2(0.5f, 0.5f);
    [SerializeField] private float placementDepth = 1.5f;
    [SerializeField] private float horizontalRange = 1.0f;
    [SerializeField] private float verticalRange = 0.7f;
    [SerializeField] private float depthRangeMin = 0.5f;
    [SerializeField] private float depthRangeMax = 4.0f;

    private WebCamTexture webcamTexture;
    private RawImage cameraImage;
    private RectTransform placementHandle;
    private RectTransform placementAreaRect;
    private Camera mainCamera;
    private GameObject spawnedModel;
    private Text statusLabel;

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
        BuildRuntimeUI();
        CreateCameraBackground();
        ResolveModelPrefab();
    }

    private void Start()
    {
        ApplyPlacementFromUI();
        ShowModel();
    }

    private void Update()
    {
        if (spawnedModel != null)
        {
            UpdateSpawnedModelTransform();
        }
    }

    private void ResolveModelPrefab()
    {
        if (modelPrefab != null)
        {
            return;
        }

        modelPrefab = Resources.Load<GameObject>(resourcesModelPath);
        if (modelPrefab == null)
        {
            modelPrefab = Resources.Load<GameObject>("Models/AllAssembly");
        }
    }

    private void BuildRuntimeUI()
    {
        mainCamera = Camera.main;
        if (mainCamera == null)
        {
            GameObject cameraObject = new GameObject("Main Camera");
            mainCamera = cameraObject.AddComponent<Camera>();
            cameraObject.tag = "MainCamera";
            cameraObject.AddComponent<AudioListener>();
            mainCamera.clearFlags = CameraClearFlags.SolidColor;
            mainCamera.backgroundColor = Color.black;
        }

        GameObject canvasObject = new GameObject("Runtime Canvas");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        canvasObject.AddComponent<GraphicRaycaster>();
        DontDestroyOnLoad(canvasObject);

        if (FindFirstObjectByType<EventSystem>() == null)
        {
            GameObject eventSystemObject = new GameObject("EventSystem");
            eventSystemObject.AddComponent<EventSystem>();
            eventSystemObject.AddComponent<InputSystemUIInputModule>();
            DontDestroyOnLoad(eventSystemObject);
        }

        CreateBackgroundImage(canvas.transform);
        CreateControlPanel(canvas.transform);
        CreatePlacementPanel(canvas.transform);
        CreateStatusLabel(canvas.transform);
    }

    private void CreateBackgroundImage(Transform parent)
    {
        GameObject backgroundObject = new GameObject("Camera Background");
        backgroundObject.transform.SetParent(parent, false);
        cameraImage = backgroundObject.AddComponent<RawImage>();
        RectTransform rect = cameraImage.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        cameraImage.color = Color.white;
    }

    private void CreateControlPanel(Transform parent)
    {
        GameObject panelObject = CreatePanel(parent, new Vector2(380f, 210f), new Vector2(24f, 24f), new Vector2(0f, 0f));
        VerticalLayoutGroup layout = panelObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 12f;
        layout.padding = new RectOffset(18, 18, 18, 18);
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlHeight = false;
        layout.childForceExpandHeight = false;

        AddButton(panelObject.transform, "モデル表示", ShowModel, new Color(0.18f, 0.65f, 0.2f, 0.95f));
        AddButton(panelObject.transform, "モデルを消す", HideModel, new Color(0.78f, 0.18f, 0.18f, 0.95f));

        AddSlider(panelObject.transform, "奥行き", depthRangeMin, depthRangeMax, placementDepth, value =>
        {
            placementDepth = value;
            UpdateSpawnedModelTransform();
        });
    }

    private void CreatePlacementPanel(Transform parent)
    {
        GameObject panelObject = CreatePanel(parent, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f));
        RectTransform panelRect = panelObject.GetComponent<RectTransform>();
        panelRect.anchorMin = Vector2.zero;
        panelRect.anchorMax = Vector2.one;
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;
        Image panelImage = panelObject.GetComponent<Image>();
        panelImage.color = new Color(0f, 0f, 0f, 0.03f);

        GameObject labelObject = new GameObject("Label");
        labelObject.transform.SetParent(panelObject.transform, false);
        Text label = labelObject.AddComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.text = "画面をドラッグして位置を決定";
        label.alignment = TextAnchor.UpperCenter;
        label.color = Color.white;
        RectTransform labelRect = label.rectTransform;
        labelRect.anchorMin = new Vector2(0.5f, 1f);
        labelRect.anchorMax = new Vector2(0.5f, 1f);
        labelRect.pivot = new Vector2(0.5f, 1f);
        labelRect.sizeDelta = new Vector2(520f, 28f);
        labelRect.anchoredPosition = new Vector2(0f, -12f);

        GameObject handleObject = new GameObject("Handle");
        handleObject.transform.SetParent(panelObject.transform, false);
        Image handleImage = handleObject.AddComponent<Image>();
        handleImage.color = new Color(0.95f, 0.72f, 0.2f, 1f);
        placementHandle = handleImage.rectTransform;
        placementAreaRect = panelRect;
        placementHandle.sizeDelta = new Vector2(28f, 28f);
        placementHandle.anchorMin = new Vector2(0.5f, 0.5f);
        placementHandle.anchorMax = new Vector2(0.5f, 0.5f);
        placementHandle.pivot = new Vector2(0.5f, 0.5f);

        DraggableHandle draggable = panelObject.AddComponent<DraggableHandle>();
        draggable.Initialize(placementHandle, placementAreaRect, OnPlacementChanged);

        ApplyPlacementHandleVisual();
    }

    private GameObject CreatePanel(Transform parent, Vector2 size, Vector2 anchoredPosition, Vector2 anchor)
    {
        GameObject panelObject = new GameObject("Panel");
        panelObject.transform.SetParent(parent, false);
        Image image = panelObject.AddComponent<Image>();
        image.color = new Color(0.05f, 0.05f, 0.05f, 0.72f);

        RectTransform rect = image.rectTransform;
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPosition;

        return panelObject;
    }

    private Button AddButton(Transform parent, string labelText, Action onClick, Color buttonColor)
    {
        GameObject buttonObject = new GameObject(labelText);
        buttonObject.transform.SetParent(parent, false);
        Image image = buttonObject.AddComponent<Image>();
        image.color = buttonColor;
        Button button = buttonObject.AddComponent<Button>();

        Text label = CreateText(buttonObject.transform, labelText, 26f);
        label.alignment = TextAnchor.MiddleCenter;

        RectTransform rect = image.rectTransform;
        rect.sizeDelta = new Vector2(0f, 44f);

        button.onClick.AddListener(() => onClick?.Invoke());
        return button;
    }

    private Slider AddSlider(Transform parent, string labelText, float min, float max, float value, Action<float> onChanged)
    {
        GameObject container = new GameObject(labelText + " Container");
        container.transform.SetParent(parent, false);
        VerticalLayoutGroup layout = container.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 4f;
        layout.childControlHeight = true;
        layout.childForceExpandHeight = false;

        CreateText(container.transform, labelText, 20f);

        GameObject sliderObject = new GameObject(labelText + " Slider");
        sliderObject.transform.SetParent(container.transform, false);
        Slider slider = sliderObject.AddComponent<Slider>();
        slider.minValue = min;
        slider.maxValue = max;
        slider.value = value;

        GameObject background = new GameObject("Background");
        background.transform.SetParent(sliderObject.transform, false);
        Image backgroundImage = background.AddComponent<Image>();
        backgroundImage.color = new Color(1f, 1f, 1f, 0.2f);
        RectTransform backgroundRect = backgroundImage.rectTransform;
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;

        GameObject fillArea = new GameObject("Fill Area");
        fillArea.transform.SetParent(sliderObject.transform, false);
        RectTransform fillAreaRect = fillArea.AddComponent<RectTransform>();
        fillAreaRect.anchorMin = new Vector2(0f, 0.25f);
        fillAreaRect.anchorMax = new Vector2(1f, 0.75f);
        fillAreaRect.offsetMin = new Vector2(10f, 0f);
        fillAreaRect.offsetMax = new Vector2(-10f, 0f);

        GameObject fill = new GameObject("Fill");
        fill.transform.SetParent(fillArea.transform, false);
        Image fillImage = fill.AddComponent<Image>();
        fillImage.color = new Color(0.95f, 0.72f, 0.2f, 1f);
        RectTransform fillRect = fillImage.rectTransform;
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;

        GameObject handle = new GameObject("Handle");
        handle.transform.SetParent(sliderObject.transform, false);
        Image handleImage = handle.AddComponent<Image>();
        handleImage.color = Color.white;
        RectTransform handleRect = handleImage.rectTransform;
        handleRect.sizeDelta = new Vector2(24f, 24f);

        slider.targetGraphic = handleImage;
        slider.fillRect = fillRect;
        slider.handleRect = handleRect;
        slider.direction = Slider.Direction.LeftToRight;

        slider.onValueChanged.AddListener(value =>
        {
            onChanged?.Invoke(value);
        });

        RectTransform sliderRect = slider.GetComponent<RectTransform>();
        sliderRect.sizeDelta = new Vector2(0f, 28f);
        return slider;
    }

    private Text CreateText(Transform parent, string text, float fontSize)
    {
        GameObject textObject = new GameObject(text + " Text");
        textObject.transform.SetParent(parent, false);
        Text uiText = textObject.AddComponent<Text>();
        uiText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        uiText.text = text;
        uiText.fontSize = Mathf.RoundToInt(fontSize);
        uiText.color = Color.white;
        RectTransform rect = uiText.rectTransform;
        rect.sizeDelta = new Vector2(0f, fontSize + 12f);
        return uiText;
    }

    private void CreateCameraBackground()
    {
        if (WebCamTexture.devices.Length == 0)
        {
            UpdateStatus("カメラデバイスが見つかりません");
            return;
        }

        webcamTexture = new WebCamTexture(WebCamTexture.devices[0].name);
        webcamTexture.Play();
        cameraImage.texture = webcamTexture;
        UpdateStatus("カメラ映像を表示中");
    }

    private void ShowModel()
    {
        if (spawnedModel != null)
        {
            spawnedModel.SetActive(true);
            UpdateSpawnedModelTransform();
            UpdateStatus("モデルを表示しました");
            return;
        }

        if (modelPrefab == null)
        {
            SpawnFallbackModel();
            return;
        }

        spawnedModel = Instantiate(modelPrefab);
        spawnedModel.name = modelPrefab.name;
        UpdateSpawnedModelTransform();
        UpdateStatus("モデルを表示しました");
    }

    private void SpawnFallbackModel()
    {
        spawnedModel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        spawnedModel.name = "Placeholder Model";
        spawnedModel.transform.localScale = new Vector3(0.4f, 0.4f, 0.4f);
        UpdateSpawnedModelTransform();
        UpdateStatus("FBXが見つからないため仮モデルを表示しています");
    }

    private void HideModel()
    {
        if (spawnedModel != null)
        {
            spawnedModel.SetActive(false);
            UpdateStatus("モデルを非表示にしました");
        }
    }

    private void OnPlacementChanged(Vector2 normalizedPosition)
    {
        placementNormalized = normalizedPosition;
        UpdateSpawnedModelTransform();
    }

    private void ApplyPlacementFromUI()
    {
        UpdateSpawnedModelTransform();
    }

    private void ApplyPlacementHandleVisual()
    {
        if (placementHandle == null)
        {
            return;
        }

        Vector2 centered = new Vector2(
            (placementNormalized.x - 0.5f) * Screen.width,
            (placementNormalized.y - 0.5f) * Screen.height);
        placementHandle.anchoredPosition = centered;
    }

    private void CreateStatusLabel(Transform parent)
    {
        GameObject labelObject = new GameObject("Status Label");
        labelObject.transform.SetParent(parent, false);
        statusLabel = labelObject.AddComponent<Text>();
        statusLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        statusLabel.fontSize = 22;
        statusLabel.color = new Color(1f, 1f, 1f, 0.92f);
        statusLabel.alignment = TextAnchor.UpperLeft;
        statusLabel.text = "カメラ映像を起動中...";

        RectTransform rect = statusLabel.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(24f, -252f);
        rect.sizeDelta = new Vector2(920f, 40f);
    }

    private void UpdateStatus(string message)
    {
        if (statusLabel != null)
        {
            statusLabel.text = message;
        }
    }

    private void UpdateSpawnedModelTransform()
    {
        if (spawnedModel == null || mainCamera == null)
        {
            return;
        }

        ApplyPlacementHandleVisual();

        Vector3 localOffset = new Vector3(
            (placementNormalized.x - 0.5f) * horizontalRange,
            (placementNormalized.y - 0.5f) * verticalRange,
            placementDepth);

        Vector3 worldPosition = mainCamera.transform.TransformPoint(localOffset);
        spawnedModel.transform.position = worldPosition;
        spawnedModel.transform.rotation = mainCamera.transform.rotation;
    }

    private void OnDestroy()
    {
        if (webcamTexture != null && webcamTexture.isPlaying)
        {
            webcamTexture.Stop();
        }
    }

    private class DraggableHandle : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        private RectTransform handleRect;
        private RectTransform areaRect;
        private Action<Vector2> onChanged;

        public void Initialize(RectTransform handleRect, RectTransform areaRect, Action<Vector2> onChanged)
        {
            this.handleRect = handleRect;
            this.areaRect = areaRect;
            this.onChanged = onChanged;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (handleRect == null || areaRect == null)
            {
                return;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                areaRect,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 localPoint);

            Vector2 halfSize = areaRect.rect.size * 0.5f;
            Vector2 clamped = new Vector2(
                Mathf.Clamp(localPoint.x, -halfSize.x, halfSize.x),
                Mathf.Clamp(localPoint.y, -halfSize.y, halfSize.y));

            handleRect.anchoredPosition = clamped;

            Vector2 normalized = new Vector2(
                Mathf.InverseLerp(-halfSize.x, halfSize.x, clamped.x),
                Mathf.InverseLerp(-halfSize.y, halfSize.y, clamped.y));

            onChanged?.Invoke(normalized);
        }
    }
}
