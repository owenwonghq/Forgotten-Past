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
            hintRect.anchorMin = zoomRect.anchorMin;
            hintRect.anchorMax = zoomRect.anchorMax;
            hintRect.pivot = zoomRect.pivot;
            const float hintWidth = 190f;
            const float gap = 10f;
            hintRect.offsetMin = zoomRect.offsetMin + new Vector2(-hintWidth - gap, 0f);
            hintRect.offsetMax = zoomRect.offsetMax + new Vector2(-gap, 0f);

            Image background = zoomHintObject.GetComponent<Image>();
            background.color = new Color(0.08f, 0.09f, 0.085f, 0.78f);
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
            label.fontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.width * 0.045f), 18, 30);
            label.fontStyle = FontStyle.Bold;
            label.color = Color.white;
            label.raycastTarget = false;

            zoomHintTargetButton.onClick.AddListener(HideZoomHint);
            zoomHintObject.SetActive(false);
            return;
        }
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
        zoomHintRoutine = StartCoroutine(HideZoomHintAfterDelay());
    }

    private IEnumerator HideZoomHintAfterDelay()
    {
        yield return new WaitForSecondsRealtime(4f);
        if (zoomHintObject != null)
            zoomHintObject.SetActive(false);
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
