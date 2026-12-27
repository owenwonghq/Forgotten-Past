using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class UIPageManager : MonoBehaviour
{
    [Tooltip("Drag Page 1 through Page 7 panels here in order")]
    public List<GameObject> pages = new List<GameObject>();

    [Header("Homepage Background Music")]
    [SerializeField] private AudioClip homeBackgroundMusic;
    [SerializeField, Range(0f, 1f)] private float homeMusicVolume = 0.7f;
    [SerializeField, Min(0)] private int homePageIndex = 1;

    [Header("Settings Panel Artwork")]
    [SerializeField] private Texture2D settingsPanelTexture;
    [SerializeField] private Texture2D settingsToggleOnTexture;
    [SerializeField] private Texture2D settingsToggleOffTexture;
    [SerializeField] private Texture2D settingsDoneTexture;

    [Header("Animal movement freeze control")]
    [SerializeField] private Sprite freezeSprite;
    [SerializeField] private Sprite unfreezeSprite;
    [SerializeField] private Vector2 freezeButtonAnchorMin = new Vector2(0.7465f, 0.258f);
    [SerializeField] private Vector2 freezeButtonAnchorMax = new Vector2(0.9075f, 0.329f);

    private AudioSource homeMusicSource;
    private GameObject settingsOverlay;
    private Toggle masterAudioToggle;
    private RawImage masterAudioToggleImage;
    private Button animalFreezeButton;
    private Image animalFreezeImage;
    private Button zoomHintTargetButton;
    private GameObject zoomHintObject;
    private GameObject zoomHintHandObject;
    private Coroutine zoomHintRoutine;
    private bool animalsFrozen;

    private void Awake()
    {
        homeMusicSource = GetComponent<AudioSource>();
        if (homeMusicSource == null)
            homeMusicSource = gameObject.AddComponent<AudioSource>();

        homeMusicSource.playOnAwake = false;
        homeMusicSource.loop = true;
        homeMusicSource.spatialBlend = 0f;
        homeMusicSource.mute = false;
        homeMusicSource.ignoreListenerPause = true;
        homeMusicSource.ignoreListenerVolume = false;
        homeMusicSource.volume = homeMusicVolume;
    }

    void Start()
    {
        ShowPage(0); // Start on Page 1 (Forgotten Past title)
        WirePageNavigation();
        BuildSettingsOverlay();
        BuildAnimalFreezeButton();
        BuildZoomHint();
        ApplyMasterAudio(PlayerPrefs.GetInt("ForgottenPast.MasterAudio", 1) == 1);
    }

    public void ShowPage(int pageIndex)
    {
        if (pages == null || pages.Count == 0) return;

        // Leaving AR for the landing or homepage stops creature audio and clears
        // the portal session instead of leaving footsteps playing in the background.
        if (pageIndex == 0 || pageIndex == homePageIndex)
        {
            PortalSequenceManager portalSequence = FindFirstObjectByType<PortalSequenceManager>();
            if (portalSequence != null)
                portalSequence.ExitPortalExperience();
            SetAnimalMovementPaused(false);
        }

        for (int i = 0; i < pages.Count; i++)
        {
            if (pages[i] != null)
                pages[i].SetActive(i == pageIndex);
        }

        if (pageIndex == 6)
        {
            SyncAnimalFreezeButton();
            ShowZoomHint();
        }
        else
            HideZoomHint();

        if (homeMusicSource == null || homeBackgroundMusic == null)
        {
            if (pageIndex == homePageIndex)
                Debug.LogWarning("Homepage music is not assigned on UIPageManager.", this);
            return;
        }

        if (pageIndex == homePageIndex)
        {
            homeMusicSource.clip = homeBackgroundMusic;
            homeMusicSource.volume = homeMusicVolume;
            if (!homeMusicSource.isPlaying)
            {
                homeMusicSource.time = 0f;
                homeMusicSource.Play();
            }
        }
        else if (homeMusicSource.isPlaying)
            homeMusicSource.Stop();
    }

    public bool IsPageActive(int pageIndex)
    {
        return pages != null && pageIndex >= 0 && pageIndex < pages.Count &&
               pages[pageIndex] != null && pages[pageIndex].activeSelf;
    }

    // Convenient helper to wire up any "Next" or "Continue" button
    public void NextPage()
    {
        if (pages == null || pages.Count == 0) return;

        for (int i = 0; i < pages.Count; i++)
        {
            if (pages[i] != null && pages[i].activeSelf && i + 1 < pages.Count)
            {
                ShowPage(i + 1);
                return;
            }
        }
    }

    // New helper to wire up any "Back" or "Previous" button
    public void PreviousPage()
    {
        if (pages == null || pages.Count == 0) return;

        for (int i = 0; i < pages.Count; i++)
        {
            // Find which page is currently active
            if (pages[i] != null && pages[i].activeSelf)
            {
                // If there is a page before this one, show it
                if (i - 1 >= 0)
                {
                    ShowPage(i - 1);
                }
                return;
            }
        }
    }

    private void WirePageNavigation()
    {
        GameObject[] sceneObjects = Resources.FindObjectsOfTypeAll<GameObject>();
        foreach (GameObject item in sceneObjects)
        {
            if (item == null || !item.scene.IsValid())
                continue;

            if (string.Equals(item.name, "Back_btn", System.StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.name, "Back Button", System.StringComparison.OrdinalIgnoreCase))
            {
                Button backButton = GetOrCreateButton(item);
                backButton.onClick.RemoveListener(ReturnHome);
                backButton.onClick.AddListener(ReturnHome);
            }
            else if (string.Equals(item.name, "settings_btn", System.StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(item.name, "settings button", System.StringComparison.OrdinalIgnoreCase))
            {
                Button settingsButton = GetOrCreateButton(item);
                settingsButton.onClick.RemoveListener(OpenSettings);
                settingsButton.onClick.AddListener(OpenSettings);
            }
        }
    }

    private void BuildAnimalFreezeButton()
    {
        if (pages == null || pages.Count <= 6 || pages[6] == null)
            return;

        Transform page = pages[6].transform;
        Transform existing = page.Find("Animal Freeze Toggle");
        if (existing != null)
        {
            animalFreezeButton = existing.GetComponent<Button>();
            animalFreezeImage = existing.GetComponent<Image>();
            if (animalFreezeButton != null)
            {
                animalFreezeButton.onClick.RemoveListener(ToggleAnimalMovement);
                animalFreezeButton.onClick.AddListener(ToggleAnimalMovement);
                ButtonClickSound existingClickSound = FindFirstObjectByType<ButtonClickSound>();
                if (existingClickSound != null)
                    existingClickSound.RegisterButton(animalFreezeButton);
            }
            SyncAnimalFreezeButton();
            return;
        }

        GameObject buttonObject = new GameObject("Animal Freeze Toggle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(page, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = freezeButtonAnchorMin;
        rect.anchorMax = freezeButtonAnchorMax;
        rect.offsetMin = new Vector2(-5f, -2f);
        rect.offsetMax = new Vector2(-5f, -2f);
        rect.pivot = new Vector2(0.5f, 0.5f);

        animalFreezeImage = buttonObject.GetComponent<Image>();
        animalFreezeImage.preserveAspect = true;
        animalFreezeImage.raycastTarget = true;
        animalFreezeButton = buttonObject.GetComponent<Button>();
        animalFreezeButton.targetGraphic = animalFreezeImage;
        animalFreezeButton.transition = Selectable.Transition.None;
        animalFreezeButton.onClick.AddListener(ToggleAnimalMovement);

        // The button is created at runtime, after some scene-wide click sound
        // components may already have searched for buttons.
        ButtonClickSound clickSound = FindFirstObjectByType<ButtonClickSound>();
        if (clickSound != null)
            clickSound.RegisterButton(animalFreezeButton);

        SyncAnimalFreezeButton();
    }

    private void ToggleAnimalMovement()
    {
        SetAnimalMovementPaused(!animalsFrozen);
    }

    private void SetAnimalMovementPaused(bool paused)
    {
        animalsFrozen = paused;
        PortalMammothWalk[] mammoths = Resources.FindObjectsOfTypeAll<PortalMammothWalk>();
        for (int i = 0; i < mammoths.Length; i++)
            if (mammoths[i] != null && mammoths[i].gameObject.scene.IsValid())
                mammoths[i].SetMovementPaused(paused);

        PortalSpinosaurusWalk[] spinos = Resources.FindObjectsOfTypeAll<PortalSpinosaurusWalk>();
        for (int i = 0; i < spinos.Length; i++)
            if (spinos[i] != null && spinos[i].gameObject.scene.IsValid())
                spinos[i].SetMovementPaused(paused);

        SyncAnimalFreezeButton();
    }

    private void SyncAnimalFreezeButton()
    {
        if (animalFreezeImage == null)
            return;

        bool foundController = false;
        bool anyFrozen = false;
        PortalMammothWalk[] mammoths = Resources.FindObjectsOfTypeAll<PortalMammothWalk>();
        for (int i = 0; i < mammoths.Length; i++)
        {
            if (mammoths[i] == null || !mammoths[i].gameObject.scene.IsValid()) continue;
            foundController = true;
            anyFrozen |= mammoths[i].IsMovementPaused;
        }
        PortalSpinosaurusWalk[] spinos = Resources.FindObjectsOfTypeAll<PortalSpinosaurusWalk>();
        for (int i = 0; i < spinos.Length; i++)
        {
            if (spinos[i] == null || !spinos[i].gameObject.scene.IsValid()) continue;
            foundController = true;
            anyFrozen |= spinos[i].IsMovementPaused;
        }

        if (foundController)
            animalsFrozen = anyFrozen;
        animalFreezeImage.sprite = animalsFrozen ? unfreezeSprite : freezeSprite;
        animalFreezeImage.enabled = animalFreezeImage.sprite != null;
    }

    private void BuildZoomHint()
    {
        if (pages == null || pages.Count <= 6 || pages[6] == null)
            return;

        Button[] buttons = pages[6].GetComponentsInChildren<Button>(true);
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] == null || !string.Equals(buttons[i].gameObject.name, "Zoom out", System.StringComparison.OrdinalIgnoreCase))
                continue;

            zoomHintTargetButton = buttons[i];
            RectTransform zoomRect = zoomHintTargetButton.transform as RectTransform;
            RectTransform parentRect = zoomRect != null ? zoomRect.parent as RectTransform : null;
            if (zoomRect == null || parentRect == null)
                return;

            zoomHintObject = new GameObject("Shrink Hint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            zoomHintObject.transform.SetParent(parentRect, false);
            RectTransform hintRect = zoomHintObject.GetComponent<RectTransform>();
            const float hintWidth = 176f;
            const float hintHeight = 68f;
            hintRect.anchorMin = new Vector2(0.5f, 0.5f);
            hintRect.anchorMax = new Vector2(0.5f, 0.5f);
            hintRect.pivot = new Vector2(0.5f, 0.5f);
            hintRect.sizeDelta = new Vector2(hintWidth, hintHeight);
            hintRect.anchoredPosition = new Vector2(
                zoomRect.localPosition.x - zoomRect.rect.width * 0.5f - hintWidth * 0.5f - 8f,
                zoomRect.localPosition.y + 32f);

            Image background = zoomHintObject.GetComponent<Image>();
            background.sprite = CreateShrinkHintBubbleSprite();
            background.type = Image.Type.Simple;
            background.preserveAspect = false;
            background.color = Color.white;
            background.raycastTarget = false;

            GameObject labelObject = new GameObject("Shrink Hint Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            labelObject.transform.SetParent(zoomHintObject.transform, false);
            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(6f, 2f);
            labelRect.offsetMax = new Vector2(-6f, -2f);
            Text label = labelObject.GetComponent<Text>();
            label.text = "Tap to shrink";
            label.alignment = TextAnchor.MiddleCenter;
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.width * 0.032f), 15, 18);
            label.fontStyle = FontStyle.Bold;
            label.color = new Color(0.12f, 0.12f, 0.12f, 1f);
            label.raycastTarget = false;

            GameObject handObject = new GameObject("Shrink Hint Hand", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            zoomHintHandObject = handObject;
            handObject.transform.SetParent(parentRect, false);
            RectTransform handRect = handObject.GetComponent<RectTransform>();
            handRect.anchorMin = new Vector2(0.5f, 0.5f);
            handRect.anchorMax = new Vector2(0.5f, 0.5f);
            handRect.pivot = new Vector2(0.5f, 0.5f);
            handRect.sizeDelta = new Vector2(66f, 66f);
            handRect.anchoredPosition = (Vector2)zoomRect.localPosition + new Vector2(24f, -30f);
            Image handImage = handObject.GetComponent<Image>();
            handImage.sprite = CreatePointingHandSprite();
            handImage.preserveAspect = true;
            handImage.raycastTarget = false;
            handObject.transform.SetAsLastSibling();

            zoomHintTargetButton.onClick.AddListener(HideZoomHint);
            zoomHintObject.SetActive(false);
            handObject.SetActive(false);
            return;
        }
    }

    private static Sprite CreateShrinkHintBubbleSprite()
    {
        const int width = 200;
        const int height = 84;
        const float radius = 18f;
        const float left = 2f;
        const float right = 197f;
        const float bottom = 12f;
        const float top = 82f;
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "Shrink Hint Bubble Texture",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color32[] pixels = new Color32[width * height];
        Color32 white = new Color32(255, 255, 255, 255);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float roundedX = Mathf.Clamp(x, left + radius, right - radius);
            float roundedY = Mathf.Clamp(y, bottom + radius, top - radius);
            bool inRoundedBody = (x - roundedX) * (x - roundedX) + (y - roundedY) * (y - roundedY) <= radius * radius;
            bool inTail = PointInTriangle(x, y, 144f, 13f, 173f, 13f, 161f, 1f);
            if (inRoundedBody || inTail)
                pixels[y * width + x] = white;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f);
    }

    private static bool PointInTriangle(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
    {
        float d1 = (px - bx) * (ay - by) - (ax - bx) * (py - by);
        float d2 = (px - cx) * (by - cy) - (bx - cx) * (py - cy);
        float d3 = (px - ax) * (cy - ay) - (cx - ax) * (py - ay);
        bool hasNegative = d1 < 0f || d2 < 0f || d3 < 0f;
        bool hasPositive = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(hasNegative && hasPositive);
    }

    private void ShowZoomHint()
    {
        if (zoomHintObject == null)
            BuildZoomHint();
        if (zoomHintObject == null)
            return;

        if (zoomHintRoutine != null)
            StopCoroutine(zoomHintRoutine);
        zoomHintObject.SetActive(true);
        if (zoomHintHandObject != null)
            zoomHintHandObject.SetActive(true);
        zoomHintRoutine = StartCoroutine(HideZoomHintAfterDelay());
    }

    private IEnumerator HideZoomHintAfterDelay()
    {
        yield return new WaitForSecondsRealtime(4f);
        if (zoomHintObject != null)
            zoomHintObject.SetActive(false);
        if (zoomHintHandObject != null)
            zoomHintHandObject.SetActive(false);
        zoomHintRoutine = null;
    }

    private void HideZoomHint()
    {
        if (zoomHintRoutine != null)
        {
            StopCoroutine(zoomHintRoutine);
            zoomHintRoutine = null;
        }
        if (zoomHintObject != null)
            zoomHintObject.SetActive(false);
        if (zoomHintHandObject != null)
            zoomHintHandObject.SetActive(false);
    }

    private static Sprite CreatePointingHandSprite()
    {
        const int size = 96;
        float[] alpha = new float[size * size];
        DrawHandSegment(alpha, size, 23f, 75f, 52f, 49f, 7.5f);
        DrawHandCircle(alpha, size, 23f, 75f, 7.5f);
        DrawHandEllipse(alpha, size, 61f, 38f, 18f, 16f);
        DrawHandSegment(alpha, size, 43f, 60f, 52f, 49f, 5.5f);
        DrawHandCircle(alpha, size, 43f, 60f, 5.5f);
        DrawHandSegment(alpha, size, 54f, 65f, 59f, 50f, 5.5f);
        DrawHandCircle(alpha, size, 54f, 65f, 5.5f);
        DrawHandSegment(alpha, size, 66f, 59f, 67f, 47f, 5.5f);
        DrawHandCircle(alpha, size, 66f, 59f, 5.5f);
        DrawHandSegment(alpha, size, 62f, 41f, 77f, 48f, 6f);
        DrawHandSegment(alpha, size, 70f, 31f, 84f, 18f, 10f);

        Color32[] pixels = new Color32[alpha.Length];
        for (int i = 0; i < alpha.Length; i++)
            pixels[i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha[i] * 255f));

        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Shrink Hint Pointing Hand Texture",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static void DrawHandCircle(float[] alpha, int size, float cx, float cy, float radius)
    {
        DrawHandEllipse(alpha, size, cx, cy, radius, radius);
    }

    private static void DrawHandEllipse(float[] alpha, int size, float cx, float cy, float rx, float ry)
    {
        int minX = Mathf.Max(0, Mathf.FloorToInt(cx - rx - 1f));
        int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(cx + rx + 1f));
        int minY = Mathf.Max(0, Mathf.FloorToInt(cy - ry - 1f));
        int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(cy + ry + 1f));
        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
        {
            float dx = (x - cx) / Mathf.Max(0.01f, rx);
            float dy = (y - cy) / Mathf.Max(0.01f, ry);
            float edge = (1f - Mathf.Sqrt(dx * dx + dy * dy)) * Mathf.Min(rx, ry);
            float coverage = Mathf.Clamp01(edge + 0.5f);
            int index = y * size + x;
            alpha[index] = Mathf.Max(alpha[index], coverage);
        }
    }

    private static void DrawHandSegment(float[] alpha, int size, float ax, float ay, float bx, float by, float radius)
    {
        float minXf = Mathf.Min(ax, bx) - radius - 1f;
        float maxXf = Mathf.Max(ax, bx) + radius + 1f;
        float minYf = Mathf.Min(ay, by) - radius - 1f;
        float maxYf = Mathf.Max(ay, by) + radius + 1f;
        int minX = Mathf.Max(0, Mathf.FloorToInt(minXf));
        int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(maxXf));
        int minY = Mathf.Max(0, Mathf.FloorToInt(minYf));
        int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(maxYf));
        Vector2 start = new Vector2(ax, ay);
        Vector2 segment = new Vector2(bx - ax, by - ay);
        float lengthSquared = Mathf.Max(0.0001f, segment.sqrMagnitude);
        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
        {
            Vector2 point = new Vector2(x, y);
            float amount = Mathf.Clamp01(Vector2.Dot(point - start, segment) / lengthSquared);
            float distance = Vector2.Distance(point, start + segment * amount);
            float coverage = Mathf.Clamp01(radius + 0.5f - distance);
            int index = y * size + x;
            alpha[index] = Mathf.Max(alpha[index], coverage);
        }
    }

    private void OnDestroy()
    {
        if (zoomHintTargetButton != null)
            zoomHintTargetButton.onClick.RemoveListener(HideZoomHint);
    }

    private static Button GetOrCreateButton(GameObject target)
    {
        Image image = target.GetComponent<Image>();
        if (image == null)
            image = target.AddComponent<Image>();

        Button button = target.GetComponent<Button>();
        if (button == null)
            button = target.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        return button;
    }

    private void ReturnHome()
    {
        if (settingsOverlay != null)
            settingsOverlay.SetActive(false);
        ShowPage(homePageIndex);
    }

    private void BuildSettingsOverlay()
    {
        GameObject canvasObject = new GameObject("Shared Settings Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas settingsCanvas = canvasObject.GetComponent<Canvas>();
        settingsCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        settingsCanvas.sortingOrder = 500;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;

        settingsOverlay = new GameObject("Settings Overlay", typeof(RectTransform), typeof(Image), typeof(Button));
        settingsOverlay.transform.SetParent(canvasObject.transform, false);
        StretchToParent(settingsOverlay.GetComponent<RectTransform>());
        Image dimmer = settingsOverlay.GetComponent<Image>();
        dimmer.color = new Color(0.055f, 0.065f, 0.06f, 0.76f);
        Button dimmerButton = settingsOverlay.GetComponent<Button>();
        dimmerButton.targetGraphic = dimmer;
        dimmerButton.transition = Selectable.Transition.None;
        dimmerButton.onClick.AddListener(CloseSettings);

        GameObject panelArtworkObject = new GameObject("Settings Panel Artwork", typeof(RectTransform), typeof(RawImage));
        panelArtworkObject.transform.SetParent(settingsOverlay.transform, false);
        RectTransform panelRect = panelArtworkObject.GetComponent<RectTransform>();
        SetCenteredRect(panelRect, Vector2.zero, new Vector2(900f, 900f));
        RawImage panelArtwork = panelArtworkObject.GetComponent<RawImage>();
        panelArtwork.texture = settingsPanelTexture;
        panelArtwork.raycastTarget = true;

        // The close glyph is part of the supplied artwork; this transparent hit target
        // makes that printed control interactive without drawing over the design.
        GameObject closeObject = CreateInvisibleButton("Close Settings", settingsOverlay.transform, new Vector2(260f, 280f), new Vector2(126f, 126f));
        closeObject.GetComponent<Button>().onClick.AddListener(CloseSettings);

        GameObject toggleObject = new GameObject("Sound Toggle", typeof(RectTransform), typeof(RawImage), typeof(Toggle));
        toggleObject.transform.SetParent(settingsOverlay.transform, false);
        RectTransform toggleRect = toggleObject.GetComponent<RectTransform>();
        SetCenteredRect(toggleRect, new Vector2(215f, 22f), new Vector2(117f, 68f));
        masterAudioToggleImage = toggleObject.GetComponent<RawImage>();
        masterAudioToggleImage.raycastTarget = true;
        masterAudioToggle = toggleObject.GetComponent<Toggle>();
        masterAudioToggle.targetGraphic = masterAudioToggleImage;
        masterAudioToggle.graphic = null;
        masterAudioToggle.transition = Selectable.Transition.None;
        masterAudioToggle.isOn = PlayerPrefs.GetInt("ForgottenPast.MasterAudio", 1) == 1;
        masterAudioToggle.onValueChanged.AddListener(OnMasterAudioChanged);
        UpdateAudioSwitchVisual(masterAudioToggle.isOn);

        GameObject doneObject = new GameObject("Done Settings", typeof(RectTransform), typeof(RawImage), typeof(Button));
        doneObject.transform.SetParent(settingsOverlay.transform, false);
        RectTransform doneRect = doneObject.GetComponent<RectTransform>();
        SetCenteredRect(doneRect, new Vector2(0f, -235f), new Vector2(627f, 117f));
        RawImage doneArtwork = doneObject.GetComponent<RawImage>();
        doneArtwork.texture = settingsDoneTexture;
        doneArtwork.raycastTarget = true;
        Button doneButton = doneObject.GetComponent<Button>();
        doneButton.targetGraphic = doneArtwork;
        doneButton.transition = Selectable.Transition.None;
        doneButton.onClick.AddListener(CloseSettings);

        settingsOverlay.SetActive(false);
    }

    private static GameObject CreateInvisibleButton(string objectName, Transform parent, Vector2 position, Vector2 size)
    {
        GameObject item = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        item.transform.SetParent(parent, false);
        RectTransform rect = item.GetComponent<RectTransform>();
        SetCenteredRect(rect, position, size);
        Image hitImage = item.GetComponent<Image>();
        hitImage.color = new Color(1f, 1f, 1f, 0f);
        hitImage.raycastTarget = true;
        Button button = item.GetComponent<Button>();
        button.targetGraphic = hitImage;
        button.transition = Selectable.Transition.None;
        return item;
    }

    private static void SetCenteredRect(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void StretchToParent(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
    }

    private void OpenSettings()
    {
        if (settingsOverlay != null)
            settingsOverlay.SetActive(true);
    }

    private void CloseSettings()
    {
        if (settingsOverlay != null)
            settingsOverlay.SetActive(false);
    }

    private void OnMasterAudioChanged(bool isOn)
    {
        ApplyMasterAudio(isOn);
        UpdateAudioSwitchVisual(isOn);
        PlayerPrefs.SetInt("ForgottenPast.MasterAudio", isOn ? 1 : 0);
        PlayerPrefs.Save();
    }

    private void UpdateAudioSwitchVisual(bool isOn)
    {
        if (masterAudioToggleImage == null)
            return;

        masterAudioToggleImage.texture = isOn ? settingsToggleOnTexture : settingsToggleOffTexture;
    }

    private static void ApplyMasterAudio(bool isOn)
    {
        AudioListener.volume = isOn ? 1f : 0f;
    }
}
