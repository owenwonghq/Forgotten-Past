using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

/// <summary>Coordinates feeding and head-pat interactions after the mammoth reaches the room.</summary>
public sealed class MammothInteractionController : MonoBehaviour
{
    private enum MammothBodyPart { None, Head, Foot, LeftTusk, RightTusk, Trunk, Fur, Ear, Teeth, Tail }

    [Header("Mammoth")]
    [SerializeField] private Transform mammothRoot;
    [SerializeField] private PortalMammothWalk mammothWalk;

    [Header("Feed")]
    [SerializeField] private string grazeClipName = "Mammoth|Mammoth-Graze";
    [SerializeField] private AudioClip grazeAudio;
    [SerializeField, Range(0f, 1f)] private float grazeVolume = 0.8f;

    [Header("Pat the Head")]
    [SerializeField] private string cuddleClipName = "Mammoth|Mammoth-Cuddle";
    [SerializeField] private AudioClip cuddleAudio;
    [SerializeField, Range(0f, 1f)] private float cuddleVolume = 0.65f;
    [SerializeField, Min(0.05f)] private float headTapRadius = 0.22f;

    [Header("Floating Information Panels")]
    [SerializeField] private Texture2D info1Texture;
    [SerializeField] private Texture2D info2Texture;
    [SerializeField] private Texture2D moreTexture;
    [SerializeField] private AudioClip moreClickAudio;
    [SerializeField, Range(0f, 1f)] private float moreClickVolume = 0.45f;
    [SerializeField, Min(0.2f)] private float infoLongPressDuration = 0.55f;
    [SerializeField, Min(0.0001f)] private float infoWorldUnitsPerPixel = 0.0008f;
    [SerializeField, Min(0f)] private float infoPanelGap = 0.08f;
    [SerializeField, Min(0f)] private float infoPanelClearance = 0.12f;
    [SerializeField] private float infoPanelHeightOffset = 0.18f;

    [Header("Reaction Menu")]
    [SerializeField] private GameObject reactionPanel;
    [SerializeField] private Button reactionOpenButton;
    [SerializeField] private GameObject footStompOption;
    [SerializeField] private GameObject tuskJabOption;
    [SerializeField] private GameObject tuskSweepOption;
    [SerializeField] private GameObject cuddleOption;
    [SerializeField] private GameObject sleepOption;
    [SerializeField] private GameObject poopOption;
    [SerializeField] private string footStompClipName = "Mammoth|Mammoth-Attack-FootStomp-FL";
    [SerializeField] private string tuskJabClipName = "Mammoth|Mammoth-Attack-Tusk-Jab";
    [SerializeField] private string tuskSweepClipName = "Mammoth|Mammoth-Attack-Tusk-Sweep";
    [SerializeField] private string poopClipName = "Mammoth|Mammoth-Poop";
    [SerializeField] private string torpidInClipName = "Mammoth|Mammoth-Torpid-In";
    [SerializeField] private string torpidClipName = "Mammoth|Mammoth-Torpid";
    [SerializeField] private string torpidOutClipName = "Mammoth|Mammoth-Torpid-Out-Tamed";
    [SerializeField] private AudioClip footStompAudio;
    [SerializeField] private AudioClip tuskJabAudio;
    [SerializeField] private AudioClip tuskSweepAudio;
    [SerializeField] private AudioClip sleepAudio;
    [SerializeField] private AudioClip poopAudio;
    [SerializeField, Range(0f, 1f)] private float reactionAudioVolume = 0.85f;

    private AudioSource audioSource;
    private AudioSource mammothAudioSource;
    private Renderer[] mammothRenderers;
    private Vector3 mammothFullSizeLocalScale;
    private readonly Dictionary<Collider, MammothBodyPart> bodyPartColliders = new Dictionary<Collider, MammothBodyPart>();
    private readonly Dictionary<Collider, GameObject> poopObjectsByCollider = new Dictionary<Collider, GameObject>();
    private Material poopMaterial;
    private bool actionPlaying;
    private bool isSleeping;
    private bool wakeRequested;
    private Canvas infoCanvas;
    private Canvas partInfoCanvas;
    private TextMeshProUGUI partInfoText;
    private Transform partInfoAnchor;
    private Vector3 partInfoLocalPosition;
    private RawImage info1Image;
    private RawImage info2Image;
    private RectTransform moreButtonRect;
    private bool trackingPointer;
    private bool pressStartedOnMammoth;
    private MammothBodyPart pressStartedBodyPart;
    private bool longPressTriggered;
    private bool draggingInfoPanel;
    private Vector2 pointerDownPosition;
    private Vector2 lastInfoPointerPosition;
    private float pointerDownTime;
    private float pinchStartDistance;
    private float pinchStartScale;
    private Vector3 pressStartedBodyPartPosition;
    private Collider pressStartedBodyPartCollider;
    private const float PointerMoveSlop = 42f;
    private const float MinInfoScaleMultiplier = 0.4f;
    private const float MaxInfoScaleMultiplier = 2.5f;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
    }

    private void Start()
    {
        if (mammothRoot == null)
        {
            Debug.LogWarning("Mammoth root is not assigned on MammothInteractionController.", this);
            return;
        }

        mammothRenderers = mammothRoot.GetComponentsInChildren<Renderer>(true);
        mammothFullSizeLocalScale = mammothRoot.localScale;
        InstallHeadTapCollider();
        GameObject reactionAudioObject = new GameObject("Mammoth Reaction Audio");
        reactionAudioObject.transform.SetParent(mammothRoot, false);
        mammothAudioSource = reactionAudioObject.AddComponent<AudioSource>();
        mammothAudioSource.playOnAwake = false;
        mammothAudioSource.spatialBlend = 1f;
        mammothAudioSource.minDistance = 1f;
        mammothAudioSource.maxDistance = 12f;
        mammothAudioSource.rolloffMode = AudioRolloffMode.Logarithmic;

        if (reactionOpenButton != null)
        {
            reactionOpenButton.onClick.RemoveListener(OpenReactionPanel);
            reactionOpenButton.onClick.AddListener(OpenReactionPanel);
        }

        AddReactionOption(footStompOption, PlayFootStomp);
        AddReactionOption(tuskJabOption, PlayTuskJab);
        AddReactionOption(tuskSweepOption, PlayTuskSweep);
        AddReactionOption(cuddleOption, PlayCuddleReaction);
        AddReactionOption(sleepOption, StartSleepReaction);
        AddReactionOption(poopOption, PlayPoopReaction);

        if (reactionPanel != null)
            reactionPanel.SetActive(false);
    }

    private void Update()
    {
        if (mammothWalk == null || !mammothWalk.HasArrived || Pointer.current == null)
            return;

        Vector2 screenPosition = Pointer.current.position.ReadValue();
        if (Pointer.current.press.wasPressedThisFrame)
        {
            // Let the More button receive its normal UI click. A press on the panel
            // background starts a world-space drag instead.
            // GraphicRaycaster can miss the small world-space More target at a
            // grazing angle. Keep a rectangle-hit fallback so Info 2 still opens.
            if (IsPointerOverMoreButton(screenPosition))
            {
                ShowInfo2();
                return;
            }

            if (IsPointerOverSelectableUi(screenPosition))
                return;

            if (TryDismissPoopAt(screenPosition))
                return;

            if (IsPointerOverInfoCanvas(screenPosition))
            {
                draggingInfoPanel = true;
                lastInfoPointerPosition = screenPosition;
                pinchStartDistance = 0f;
                return;
            }

            trackingPointer = true;
            pointerDownPosition = screenPosition;
            pointerDownTime = Time.unscaledTime;
            pressStartedOnMammoth = IsScreenPointOverMammoth(screenPosition);
            pressStartedBodyPart = pressStartedOnMammoth
                ? GetMammothBodyPartHit(screenPosition, out pressStartedBodyPartPosition, out pressStartedBodyPartCollider)
                : MammothBodyPart.None;
            longPressTriggered = false;

            if (!pressStartedOnMammoth &&
                ((infoCanvas != null && infoCanvas.gameObject.activeSelf) || (reactionPanel != null && reactionPanel.activeSelf) ||
                 (partInfoCanvas != null && partInfoCanvas.gameObject.activeSelf)))
                return;
        }

        if (draggingInfoPanel)
        {
            if (Pointer.current.press.wasReleasedThisFrame || !Pointer.current.press.isPressed)
            {
                draggingInfoPanel = false;
                pinchStartDistance = 0f;
            }
            else
                HandleInfoPanelGesture(screenPosition);
            return;
        }

        if (!trackingPointer)
            return;

        if (Pointer.current.press.isPressed && pressStartedOnMammoth && !longPressTriggered &&
            Time.unscaledTime - pointerDownTime >= infoLongPressDuration &&
            (screenPosition - pointerDownPosition).sqrMagnitude <= PointerMoveSlop * PointerMoveSlop)
        {
            longPressTriggered = true;
            ShowInfo1();
        }

        if (Pointer.current.press.wasReleasedThisFrame)
        {
            if (pressStartedOnMammoth)
            {
                bool isTap = !longPressTriggered &&
                    (screenPosition - pointerDownPosition).sqrMagnitude <= PointerMoveSlop * PointerMoveSlop;
                if (isSleeping && isTap)
                    wakeRequested = true;
                else if (isTap && pressStartedBodyPart != MammothBodyPart.None && !actionPlaying)
                    TriggerBodyPartReaction(pressStartedBodyPart, pressStartedBodyPartPosition, pressStartedBodyPartCollider);
            }
            else if (!longPressTriggered && infoCanvas != null && infoCanvas.gameObject.activeSelf &&
                     (screenPosition - pointerDownPosition).sqrMagnitude <= PointerMoveSlop * PointerMoveSlop)
                HideInfoPanels();
            else if (!longPressTriggered && reactionPanel != null && reactionPanel.activeSelf &&
                     (screenPosition - pointerDownPosition).sqrMagnitude <= PointerMoveSlop * PointerMoveSlop)
                reactionPanel.SetActive(false);
            else if (!longPressTriggered && partInfoCanvas != null && partInfoCanvas.gameObject.activeSelf &&
                     (screenPosition - pointerDownPosition).sqrMagnitude <= PointerMoveSlop * PointerMoveSlop)
                HidePartInfo();

            ResetTrackedPointer();
        }
    }

    private void LateUpdate()
    {
        // The world-space canvas is positioned once when Info 1 opens. It stays put
        // while the mammoth continues wandering so the user can approach it calmly.
        if (infoCanvas == null || !infoCanvas.gameObject.activeSelf || Camera.main == null)
        {
            UpdatePartInfoTransform();
            return;
        }

        infoCanvas.transform.rotation = Camera.main.transform.rotation;
        UpdatePartInfoTransform();
    }

    private bool IsPointerOverSelectableUi(Vector2 screenPosition)
    {
        if (EventSystem.current == null)
            return false;

        PointerEventData pointerData = new PointerEventData(EventSystem.current) { position = screenPosition };
        List<RaycastResult> results = new List<RaycastResult>();
        EventSystem.current.RaycastAll(pointerData, results);
        foreach (RaycastResult result in results)
        {
            if (result.gameObject.GetComponentInParent<Selectable>() != null)
                return true;
        }
        return false;
    }

    private bool IsPointerOverInfoCanvas(Vector2 screenPosition)
    {
        if (infoCanvas == null || !infoCanvas.gameObject.activeSelf)
            return false;

        if (EventSystem.current != null)
        {
            PointerEventData pointerData = new PointerEventData(EventSystem.current) { position = screenPosition };
            List<RaycastResult> results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointerData, results);
            foreach (RaycastResult result in results)
            {
                if (result.gameObject.transform.IsChildOf(infoCanvas.transform))
                    return true;
            }
        }
        return RectTransformUtility.RectangleContainsScreenPoint(
            infoCanvas.transform as RectTransform, screenPosition, Camera.main);
    }

    private bool IsPointerOverMoreButton(Vector2 screenPosition)
    {
        return infoCanvas != null && infoCanvas.gameObject.activeSelf && info2Image != null &&
               !info2Image.gameObject.activeSelf && moreButtonRect != null &&
               RectTransformUtility.RectangleContainsScreenPoint(moreButtonRect, screenPosition, Camera.main);
    }

    private void HandleInfoPanelGesture(Vector2 screenPosition)
    {
        Camera viewCamera = Camera.main;
        if (infoCanvas == null || viewCamera == null)
            return;

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null && touchscreen.touches.Count >= 2 &&
            touchscreen.touches[0].press.isPressed && touchscreen.touches[1].press.isPressed)
        {
            Vector2 first = touchscreen.touches[0].position.ReadValue();
            Vector2 second = touchscreen.touches[1].position.ReadValue();
            float pinchDistance = Vector2.Distance(first, second);
            if (pinchStartDistance <= 0.01f)
            {
                pinchStartDistance = pinchDistance;
                pinchStartScale = infoCanvas.transform.localScale.x;
            }
            else
            {
                float scaleMultiplier = Mathf.Clamp(pinchDistance / pinchStartDistance,
                    MinInfoScaleMultiplier, MaxInfoScaleMultiplier);
                float scale = Mathf.Clamp(pinchStartScale * scaleMultiplier,
                    infoWorldUnitsPerPixel * MinInfoScaleMultiplier,
                    infoWorldUnitsPerPixel * MaxInfoScaleMultiplier);
                infoCanvas.transform.localScale = Vector3.one * scale;
            }

            lastInfoPointerPosition = screenPosition;
            return;
        }

        pinchStartDistance = 0f;
        Vector2 screenDelta = screenPosition - lastInfoPointerPosition;
        lastInfoPointerPosition = screenPosition;
        if (screenDelta.sqrMagnitude < 0.01f)
            return;

        float distance = Vector3.Distance(viewCamera.transform.position, infoCanvas.transform.position);
        float worldUnitsPerPixel = viewCamera.orthographic
            ? viewCamera.orthographicSize * 2f / Mathf.Max(1, Screen.height)
            : 2f * distance * Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
        Vector3 worldDelta = (viewCamera.transform.right * screenDelta.x + viewCamera.transform.up * screenDelta.y) * worldUnitsPerPixel;
        infoCanvas.transform.position += worldDelta;
    }

    private MammothBodyPart GetMammothBodyPartHit(Vector2 screenPosition, out Vector3 worldPosition, out Collider hitCollider)
    {
        worldPosition = mammothRoot != null ? mammothRoot.position : Vector3.zero;
        hitCollider = null;
        if (bodyPartColliders.Count == 0 || Camera.main == null)
            return MammothBodyPart.None;

        Ray ray = Camera.main.ScreenPointToRay(screenPosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        MammothBodyPart closestPart = MammothBodyPart.None;
        float closestDistance = float.PositiveInfinity;
        RaycastHit fallbackHit = default;
        bool hasFallbackHit = false;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || !bodyPartColliders.TryGetValue(hit.collider, out MammothBodyPart part))
                continue;

            if (part == MammothBodyPart.Fur)
            {
                if (!hasFallbackHit || hit.distance < fallbackHit.distance)
                {
                    fallbackHit = hit;
                    hasFallbackHit = true;
                }
            }
            else if (hit.distance < closestDistance)
            {
                closestDistance = hit.distance;
                closestPart = part;
                worldPosition = hit.point;
                hitCollider = hit.collider;
            }
        }

        if (closestPart == MammothBodyPart.None && hasFallbackHit)
        {
            worldPosition = fallbackHit.point;
            hitCollider = fallbackHit.collider;
            return MammothBodyPart.Fur;
        }
        return closestPart;
    }

    private void ResetTrackedPointer()
    {
        trackingPointer = false;
        pressStartedOnMammoth = false;
        pressStartedBodyPart = MammothBodyPart.None;
        pressStartedBodyPartCollider = null;
        longPressTriggered = false;
    }

    private void ShowInfo1()
    {
        if (info1Texture == null || info2Texture == null || moreTexture == null)
        {
            Debug.LogWarning("Assign info 1, info 2 and More textures on MammothInteractionController.", this);
            return;
        }

        if (infoCanvas == null)
            CreateInfoCanvas();

        HidePartInfo();
        info2Image.gameObject.SetActive(false);
        infoCanvas.gameObject.SetActive(true);
        PositionInfoCanvasOnOpen();
    }

    private void ShowInfo2()
    {
        if (info2Image == null)
            return;

        bool wasAlreadyShown = info2Image.gameObject.activeSelf;
        info2Image.gameObject.SetActive(true);
        if (!wasAlreadyShown && moreClickAudio != null)
            audioSource.PlayOneShot(moreClickAudio, moreClickVolume);
    }

    private void HideInfoPanels()
    {
        if (infoCanvas != null)
            infoCanvas.gameObject.SetActive(false);
        HidePartInfo();
    }

    private void ShowPartInfo(MammothBodyPart part, Vector3 worldPosition, Collider sourceCollider)
    {
        string title;
        string explanation;
        switch (part)
        {
            case MammothBodyPart.LeftTusk:
            case MammothBodyPart.RightTusk:
                title = "Tusks";
                explanation = "Woolly mammoths had long, curved tusks that continued growing throughout their lives. The tusks may have been used for defence, competition and clearing snow to find food. Some tusks grew up to four metres long.";
                break;
            case MammothBodyPart.Trunk:
                title = "Trunk";
                explanation = "The trunk was a flexible, muscular body part without bones. It helped the mammoth collect food, drink water and reach vegetation on the ground.";
                break;
            case MammothBodyPart.Fur:
                title = "Fur";
                explanation = "The woolly mammoth had long outer hair and a thick undercoat. This double layer of fur helped protect its body from the extremely cold climate. Its outer hair could grow up to 90 centimetres long.";
                break;
            case MammothBodyPart.Ear:
                title = "Ears";
                explanation = "Woolly mammoths had much smaller ears than modern African elephants. Their small ears helped reduce heat loss and maintain body temperature in cold environments.";
                break;
            case MammothBodyPart.Teeth:
                title = "Teeth";
                explanation = "Mammoths had large molars with flat, ridged surfaces. These teeth helped them grind tough grasses and other vegetation.";
                break;
            case MammothBodyPart.Tail:
                title = "Tail";
                explanation = "The woolly mammoth had a relatively short tail, which helped reduce heat loss in freezing conditions.";
                break;
            default:
                HidePartInfo();
                return;
        }

        if (partInfoCanvas == null)
            CreatePartInfoCanvas();

        partInfoText.text = $"<b>{title}</b>\n{explanation}";
        partInfoAnchor = sourceCollider != null ? sourceCollider.transform : mammothRoot;
        partInfoLocalPosition = partInfoAnchor != null
            ? partInfoAnchor.InverseTransformPoint(worldPosition)
            : Vector3.zero;
        partInfoCanvas.gameObject.SetActive(true);
        UpdatePartInfoTransform();
    }

    private void CreatePartInfoCanvas()
    {
        GameObject canvasObject = new GameObject("Mammoth Part Explanation", typeof(RectTransform), typeof(Canvas));
        partInfoCanvas = canvasObject.GetComponent<Canvas>();
        partInfoCanvas.renderMode = RenderMode.WorldSpace;
        partInfoCanvas.worldCamera = Camera.main;
        partInfoCanvas.overrideSorting = true;
        partInfoCanvas.sortingOrder = 160;

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(720f, 250f);
        canvasRect.localScale = Vector3.one * 0.001f;

        GameObject textObject = new GameObject("White Explanation Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(canvasRect, false);
        partInfoText = textObject.GetComponent<TextMeshProUGUI>();
        partInfoText.font = TMP_Settings.defaultFontAsset;
        partInfoText.fontSize = 32f;
        partInfoText.enableAutoSizing = true;
        partInfoText.fontSizeMin = 24f;
        partInfoText.fontSizeMax = 34f;
        partInfoText.color = Color.white;
        partInfoText.alignment = TextAlignmentOptions.Center;
        partInfoText.raycastTarget = false;
        partInfoText.outlineColor = new Color(0f, 0f, 0f, 0.95f);
        partInfoText.outlineWidth = 0.22f;

        RectTransform textRect = partInfoText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(16f, 10f);
        textRect.offsetMax = new Vector2(-16f, -10f);
        canvasObject.SetActive(false);
    }

    private void UpdatePartInfoTransform()
    {
        if (partInfoCanvas == null || !partInfoCanvas.gameObject.activeSelf || Camera.main == null)
            return;

        Vector3 anchorPosition = partInfoAnchor != null
            ? partInfoAnchor.TransformPoint(partInfoLocalPosition)
            : mammothRoot.position;
        Transform view = Camera.main.transform;
        partInfoCanvas.transform.position = anchorPosition + view.up * 0.18f + view.forward * 0.025f;
        partInfoCanvas.transform.rotation = view.rotation;
    }

    private void HidePartInfo()
    {
        if (partInfoCanvas != null)
            partInfoCanvas.gameObject.SetActive(false);
        partInfoAnchor = null;
    }

    private void PositionInfoCanvasOnOpen()
    {
        if (infoCanvas == null || mammothRoot == null || Camera.main == null)
            return;

        Bounds bodyBounds = GetMammothWorldBounds();
        Vector3 side = mammothRoot.right.normalized;
        float sideExtent = Mathf.Abs(side.x) * bodyBounds.extents.x + Mathf.Abs(side.y) * bodyBounds.extents.y + Mathf.Abs(side.z) * bodyBounds.extents.z;
        float panelWidth = (info1Texture.width + info2Texture.width) * infoWorldUnitsPerPixel + infoPanelGap;
        infoCanvas.transform.position = bodyBounds.center + side * (sideExtent + infoPanelClearance + panelWidth * 0.5f) +
                                        Vector3.up * infoPanelHeightOffset + mammothRoot.forward * 0.04f;

        infoCanvas.transform.rotation = Camera.main.transform.rotation;
    }

    private void CreateInfoCanvas()
    {
        float totalWidth = info1Texture.width + info2Texture.width + infoPanelGap / infoWorldUnitsPerPixel;
        float totalHeight = Mathf.Max(info1Texture.height, info2Texture.height);
        GameObject canvasObject = new GameObject("Mammoth Floating Information", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        infoCanvas = canvasObject.GetComponent<Canvas>();
        infoCanvas.renderMode = RenderMode.WorldSpace;
        infoCanvas.worldCamera = Camera.main;
        infoCanvas.overrideSorting = true;
        infoCanvas.sortingOrder = 100;

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(totalWidth, totalHeight);
        canvasRect.localScale = Vector3.one * infoWorldUnitsPerPixel;

        info1Image = CreatePanelImage("Info 1", info1Texture, canvasRect, totalWidth, 0f);
        info2Image = CreatePanelImage("Info 2", info2Texture, canvasRect, totalWidth,
                                      info1Texture.width + infoPanelGap / infoWorldUnitsPerPixel);
        info2Image.gameObject.SetActive(false);

        RawImage moreImage = CreatePanelImage("More Button", moreTexture, info1Image.rectTransform, info1Texture.width, 0f);
        RectTransform moreRect = moreImage.rectTransform;
        moreRect.anchorMin = new Vector2(1f, 0f);
        moreRect.anchorMax = new Vector2(1f, 0f);
        moreRect.pivot = new Vector2(1f, 0f);
        moreRect.anchoredPosition = new Vector2(-18f, 18f);
        moreRect.sizeDelta = new Vector2(moreTexture.width, moreTexture.height);
        moreButtonRect = moreRect;

        Button moreButton = moreImage.gameObject.AddComponent<Button>();
        moreButton.transition = Selectable.Transition.None;
        moreButton.targetGraphic = moreImage;
        moreButton.onClick.AddListener(ShowInfo2);

        canvasRect.SetParent(null, true);
        canvasObject.SetActive(false);
    }

    private RawImage CreatePanelImage(string imageName, Texture2D texture, RectTransform parent, float totalWidth, float xOffset)
    {
        GameObject imageObject = new GameObject(imageName, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        imageObject.transform.SetParent(parent, false);
        RawImage image = imageObject.GetComponent<RawImage>();
        image.texture = texture;
        image.raycastTarget = true;

        RectTransform rect = image.rectTransform;
        rect.anchorMin = new Vector2(0f, 0.5f);
        rect.anchorMax = new Vector2(0f, 0.5f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.anchoredPosition = new Vector2(-totalWidth * 0.5f + xOffset, 0f);
        rect.sizeDelta = new Vector2(texture.width, texture.height);
        return image;
    }

    private Bounds GetMammothWorldBounds()
    {
        bool found = false;
        Bounds bounds = new Bounds(mammothRoot.position, Vector3.one * 0.5f);
        foreach (Renderer mammothRenderer in mammothRenderers)
        {
            if (mammothRenderer == null || !mammothRenderer.enabled || !mammothRenderer.gameObject.activeInHierarchy)
                continue;

            if (!found)
            {
                bounds = mammothRenderer.bounds;
                found = true;
            }
            else
                bounds.Encapsulate(mammothRenderer.bounds);
        }
        return bounds;
    }

    public bool IsScreenPointOverMammoth(Vector2 screenPosition)
    {
        if (mammothRenderers == null || Camera.main == null)
            return false;

        Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        bool foundVisibleCorner = false;

        foreach (Renderer mammothRenderer in mammothRenderers)
        {
            if (mammothRenderer == null || !mammothRenderer.enabled || !mammothRenderer.gameObject.activeInHierarchy)
                continue;

            Bounds bounds = mammothRenderer.bounds;
            Vector3 center = bounds.center;
            Vector3 extents = bounds.extents;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = center + Vector3.Scale(extents, new Vector3(x, y, z));
                Vector3 screen = Camera.main.WorldToScreenPoint(corner);
                if (screen.z <= 0f)
                    continue;

                min = Vector2.Min(min, new Vector2(screen.x, screen.y));
                max = Vector2.Max(max, new Vector2(screen.x, screen.y));
                foundVisibleCorner = true;
            }
        }

        if (!foundVisibleCorner)
            return false;

        Vector2 padding = (max - min) * 0.08f;
        Rect screenBounds = Rect.MinMaxRect(min.x - padding.x, min.y - padding.y, max.x + padding.x, max.y + padding.y);
        return screenBounds.Contains(screenPosition);
    }

    public void FeedMammoth()
    {
        if (!CanInteract())
            return;

        HidePartInfo();
        StartCoroutine(PlayAction(grazeClipName, grazeAudio, grazeVolume));
    }

    public void PatMammothHead()
    {
        if (!CanInteract())
            return;

        HidePartInfo();
        StartCoroutine(PlayAction(cuddleClipName, cuddleAudio, cuddleVolume));
    }

    public void OpenReactionPanel()
    {
        if (reactionPanel != null && CanInteract())
        {
            HidePartInfo();
            reactionPanel.SetActive(!reactionPanel.activeSelf);
        }
    }

    private void AddReactionOption(GameObject option, UnityEngine.Events.UnityAction action)
    {
        if (option == null)
            return;

        Button button = option.GetComponent<Button>();
        if (button == null)
            button = option.AddComponent<Button>();

        button.transition = Selectable.Transition.None;
        if (button.targetGraphic == null)
            button.targetGraphic = option.GetComponent<Graphic>();
        button.onClick.RemoveListener(action);
        button.onClick.AddListener(action);
    }

    private void PlayFootStomp() => PlayReaction(footStompClipName, footStompAudio);
    private void PlayTuskJab() => PlayReaction(tuskJabClipName, tuskJabAudio);
    private void PlayTuskSweep() => PlayReaction(tuskSweepClipName, tuskSweepAudio);
    private void PlayCuddleReaction() => PlayReaction(cuddleClipName, cuddleAudio, cuddleVolume);
    private void PlayPoopReaction()
    {
        if (!CanInteract())
            return;

        HidePartInfo();
        if (reactionPanel != null)
            reactionPanel.SetActive(false);
        StartCoroutine(PlayPoopAction());
    }

    private IEnumerator PlayPoopAction()
    {
        actionPlaying = true;
        float animationLength = mammothWalk.PlayInteractionAnimation(poopClipName);
        if (poopAudio != null)
            (mammothAudioSource != null ? mammothAudioSource : audioSource).PlayOneShot(poopAudio, reactionAudioVolume);
        else
            Debug.LogWarning("The poop reaction audio is not assigned.", this);

        float spawnDelay = Mathf.Clamp(animationLength * 0.62f, 0.15f, 1.15f);
        yield return new WaitForSeconds(spawnDelay);
        SpawnPoopObject();

        float remainingAnimation = Mathf.Max(0f, animationLength - spawnDelay);
        if (remainingAnimation > 0f)
            yield return new WaitForSeconds(remainingAnimation);

        mammothWalk.FinishInteractionAnimation();
        actionPlaying = false;
    }

    private void SpawnPoopObject()
    {
        if (mammothRoot == null)
            return;

        Bounds mammothBounds = GetMammothWorldBounds();
        float scaleRatio = GetMammothScaleRatio();
        Vector3 backward = -mammothRoot.forward;
        backward.y = 0f;
        if (backward.sqrMagnitude < 0.001f)
            backward = -Vector3.forward;
        backward.Normalize();

        Vector3 position = mammothRoot.position + backward * Mathf.Max(0.85f * scaleRatio, mammothBounds.extents.z * 0.75f);
        position.y = mammothBounds.min.y + 0.025f;

        GameObject poop = new GameObject("Mammoth Dung");
        poop.transform.position = position;
        poop.transform.rotation = Quaternion.identity;
        if (mammothRoot.parent != null)
            poop.transform.SetParent(mammothRoot.parent, true);
        poop.transform.localScale = Vector3.one * scaleRatio;

        CreatePoopBlob(poop.transform, new Vector3(0f, 0.09f, 0f), new Vector3(0.42f, 0.17f, 0.34f), new Color(0.24f, 0.13f, 0.065f, 1f));
        CreatePoopBlob(poop.transform, new Vector3(-0.015f, 0.22f, -0.015f), new Vector3(0.31f, 0.19f, 0.27f), new Color(0.29f, 0.16f, 0.075f, 1f));
        CreatePoopBlob(poop.transform, new Vector3(0.035f, 0.36f, -0.005f), new Vector3(0.215f, 0.16f, 0.205f), new Color(0.34f, 0.19f, 0.085f, 1f));
        CreatePoopBlob(poop.transform, new Vector3(0.09f, 0.475f, -0.005f), new Vector3(0.13f, 0.12f, 0.13f), new Color(0.38f, 0.22f, 0.10f, 1f));

        SphereCollider clickCollider = poop.AddComponent<SphereCollider>();
        clickCollider.center = new Vector3(0f, 0.25f, 0f);
        clickCollider.radius = 0.52f;
        poopObjectsByCollider[clickCollider] = poop;
    }

    private float GetMammothScaleRatio()
    {
        if (mammothRoot == null || mammothFullSizeLocalScale.sqrMagnitude < 0.000001f)
            return 1f;

        return Mathf.Clamp(mammothRoot.localScale.magnitude / mammothFullSizeLocalScale.magnitude, 0.05f, 2f);
    }

    private void CreatePoopBlob(Transform parent, Vector3 localPosition, Vector3 localScale, Color color)
    {
        GameObject blob = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        blob.name = "Dung Form";
        blob.transform.SetParent(parent, false);
        blob.transform.localPosition = localPosition;
        blob.transform.localRotation = Quaternion.identity;
        blob.transform.localScale = localScale;

        Collider blobCollider = blob.GetComponent<Collider>();
        if (blobCollider != null)
            Destroy(blobCollider);

        Renderer blobRenderer = blob.GetComponent<Renderer>();
        if (blobRenderer != null)
        {
            if (poopMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                    shader = Shader.Find("Standard");
                if (shader != null)
                {
                    poopMaterial = new Material(shader);
                    poopMaterial.name = "Mammoth Dung Material";
                    if (poopMaterial.HasProperty("_BaseColor"))
                        poopMaterial.SetColor("_BaseColor", color);
                    if (poopMaterial.HasProperty("_Color"))
                        poopMaterial.SetColor("_Color", color);
                    if (poopMaterial.HasProperty("_Smoothness"))
                        poopMaterial.SetFloat("_Smoothness", 0.18f);
                }
            }

            if (poopMaterial != null)
            {
                blobRenderer.sharedMaterial = poopMaterial;
                MaterialPropertyBlock properties = new MaterialPropertyBlock();
                blobRenderer.GetPropertyBlock(properties);
                if (poopMaterial.HasProperty("_BaseColor"))
                    properties.SetColor("_BaseColor", color);
                else if (poopMaterial.HasProperty("_Color"))
                    properties.SetColor("_Color", color);
                blobRenderer.SetPropertyBlock(properties);
            }
        }
    }

    private void OnDestroy()
    {
        if (poopMaterial != null)
            Destroy(poopMaterial);
    }

    private bool TryDismissPoopAt(Vector2 screenPosition)
    {
        if (poopObjectsByCollider.Count == 0 || Camera.main == null)
            return false;

        Ray ray = Camera.main.ScreenPointToRay(screenPosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || !poopObjectsByCollider.TryGetValue(hit.collider, out GameObject poop))
                continue;

            poopObjectsByCollider.Remove(hit.collider);
            StartCoroutine(ShrinkAndRemovePoop(poop));
            return true;
        }
        return false;
    }

    private IEnumerator ShrinkAndRemovePoop(GameObject poop)
    {
        if (poop == null)
            yield break;

        Vector3 startScale = poop.transform.localScale;
        float elapsed = 0f;
        const float duration = 0.18f;
        while (elapsed < duration && poop != null)
        {
            elapsed += Time.deltaTime;
            float amount = Mathf.Clamp01(elapsed / duration);
            poop.transform.localScale = Vector3.Lerp(startScale, Vector3.zero, amount);
            yield return null;
        }

        if (poop != null)
            Destroy(poop);
    }

    private void StartSleepReaction()
    {
        StartCoroutine(PlaySleepReaction());
    }

    private void TriggerBodyPartReaction(MammothBodyPart part, Vector3 worldPosition, Collider sourceCollider)
    {
        switch (part)
        {
            case MammothBodyPart.Head:
                PatMammothHead();
                break;
            case MammothBodyPart.Foot:
                PlayFootStomp();
                break;
            case MammothBodyPart.LeftTusk:
            case MammothBodyPart.RightTusk:
            case MammothBodyPart.Trunk:
            case MammothBodyPart.Fur:
            case MammothBodyPart.Ear:
            case MammothBodyPart.Teeth:
            case MammothBodyPart.Tail:
                ShowPartInfo(part, worldPosition, sourceCollider);
                break;
        }
    }

    private void PlayReaction(string clipName, AudioClip clip, float volume = -1f)
    {
        if (!CanInteract())
            return;

        HidePartInfo();
        if (reactionPanel != null)
            reactionPanel.SetActive(false);
        StartCoroutine(PlayAction(clipName, clip, volume < 0f ? reactionAudioVolume : volume));
    }

    private IEnumerator PlaySleepReaction()
    {
        if (!CanInteract())
            yield break;

        HidePartInfo();
        if (reactionPanel != null)
            reactionPanel.SetActive(false);

        actionPlaying = true;
        isSleeping = true;
        wakeRequested = false;
        float inLength = mammothWalk.PlayInteractionAnimation(torpidInClipName);
        yield return new WaitForSeconds(inLength);

        mammothWalk.PlayLoopingInteractionAnimation(torpidClipName);
        if (sleepAudio != null && mammothAudioSource != null)
        {
            mammothAudioSource.Stop();
            mammothAudioSource.clip = sleepAudio;
            mammothAudioSource.volume = reactionAudioVolume;
            mammothAudioSource.loop = true;
            mammothAudioSource.Play();
        }
        while (!wakeRequested)
            yield return null;

        isSleeping = false;
        float outLength = mammothWalk.PlayInteractionAnimation(torpidOutClipName);
        yield return new WaitForSeconds(outLength);
        if (mammothAudioSource != null)
        {
            mammothAudioSource.Stop();
            mammothAudioSource.loop = false;
            mammothAudioSource.clip = null;
        }
        mammothWalk.FinishInteractionAnimation();
        actionPlaying = false;
    }

    private bool CanInteract()
    {
        return mammothWalk != null && mammothWalk.HasArrived && !actionPlaying;
    }

    private IEnumerator PlayAction(string clipName, AudioClip audioClip, float volume)
    {
        actionPlaying = true;
        float animationLength = mammothWalk.PlayInteractionAnimation(clipName);

        if (audioClip != null)
            (mammothAudioSource != null ? mammothAudioSource : audioSource).PlayOneShot(audioClip, volume);
        else
            Debug.LogWarning($"Audio for mammoth interaction '{clipName}' is not assigned.", this);

        float audioLength = audioClip != null ? audioClip.length : 0f;
        yield return new WaitForSeconds(Mathf.Max(animationLength, audioLength));

        mammothWalk.FinishInteractionAnimation();
        actionPlaying = false;
    }

    private void InstallHeadTapCollider()
    {
        Transform head = null;
        foreach (Transform child in mammothRoot.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "c_head_08")
            {
                head = child;
                break;
            }
        }

        if (head == null)
        {
            Debug.LogWarning("Could not find the mammoth head bone 'c_head_08'; head patting will not work.", this);
        }

        if (head != null)
        {
            SphereCollider headSphere = head.GetComponent<SphereCollider>();
            if (headSphere == null)
                headSphere = head.gameObject.AddComponent<SphereCollider>();

            headSphere.isTrigger = true;
            float averageScale = (Mathf.Abs(head.lossyScale.x) + Mathf.Abs(head.lossyScale.y) + Mathf.Abs(head.lossyScale.z)) / 3f;
            headSphere.radius = headTapRadius / Mathf.Max(averageScale, 0.0001f);
            bodyPartColliders[headSphere] = MammothBodyPart.Head;
        }

        InstallBodyPartCollider("l_wrist_056", 0.38f, MammothBodyPart.Foot);
        InstallBodyPartCollider("r_wrist_069", 0.38f, MammothBodyPart.Foot);
        InstallBodyPartCollider("l_tusk_041", 0.2f, MammothBodyPart.LeftTusk);
        InstallBodyPartCollider("l_tusk_branch_A_1_042", 0.18f, MammothBodyPart.LeftTusk);
        InstallBodyPartCollider("l_tusk_branch_B_1_045", 0.18f, MammothBodyPart.LeftTusk);
        InstallBodyPartCollider("r_tusk_047", 0.2f, MammothBodyPart.RightTusk);
        InstallBodyPartCollider("r_tusk_branch_A_1_050", 0.18f, MammothBodyPart.RightTusk);
        InstallBodyPartCollider("r_tusk_branch_B_1_048", 0.18f, MammothBodyPart.RightTusk);
        InstallBodyPartCollider("c_trunk3_023", 0.17f, MammothBodyPart.Trunk);
        InstallBodyPartCollider("c_trunk5_025", 0.15f, MammothBodyPart.Trunk);
        InstallBodyPartCollider("c_trunk7_027", 0.13f, MammothBodyPart.Trunk);
        InstallBodyPartCollider("l_earB1_016", 0.2f, MammothBodyPart.Ear);
        InstallBodyPartCollider("r_earB1_034", 0.2f, MammothBodyPart.Ear);
        InstallBodyPartCollider("c_jaw_09", 0.2f, MammothBodyPart.Teeth);
        InstallBodyPartCollider("c_tail2_080", 0.15f, MammothBodyPart.Tail);
        InstallBodyPartCollider("c_tail3_081", 0.14f, MammothBodyPart.Tail);
        InstallFurFallbackCollider();
    }

    private void InstallBodyPartCollider(string boneName, float worldRadius, MammothBodyPart part)
    {
        Transform bone = null;
        foreach (Transform child in mammothRoot.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == boneName)
            {
                bone = child;
                break;
            }
        }

        if (bone == null)
        {
            Debug.LogWarning($"Could not find mammoth bone '{boneName}'; direct body-part tapping for {part} is unavailable.", this);
            return;
        }

        SphereCollider sphere = bone.GetComponent<SphereCollider>();
        if (sphere == null)
            sphere = bone.gameObject.AddComponent<SphereCollider>();
        sphere.isTrigger = true;
        float averageScale = (Mathf.Abs(bone.lossyScale.x) + Mathf.Abs(bone.lossyScale.y) + Mathf.Abs(bone.lossyScale.z)) / 3f;
        sphere.radius = worldRadius / Mathf.Max(averageScale, 0.0001f);
        bodyPartColliders[sphere] = part;
    }

    private void InstallFurFallbackCollider()
    {
        if (mammothRoot == null || mammothRenderers == null || mammothRenderers.Length == 0)
            return;

        Bounds worldBounds = GetMammothWorldBounds();
        Vector3 localMin = Vector3.one * float.PositiveInfinity;
        Vector3 localMax = Vector3.one * float.NegativeInfinity;
        Vector3 extents = worldBounds.extents;
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 worldCorner = worldBounds.center + Vector3.Scale(extents, new Vector3(x, y, z));
            Vector3 localCorner = mammothRoot.InverseTransformPoint(worldCorner);
            localMin = Vector3.Min(localMin, localCorner);
            localMax = Vector3.Max(localMax, localCorner);
        }

        BoxCollider furCollider = mammothRoot.gameObject.AddComponent<BoxCollider>();
        furCollider.center = (localMin + localMax) * 0.5f;
        furCollider.size = localMax - localMin;
        furCollider.isTrigger = true;
        bodyPartColliders[furCollider] = MammothBodyPart.Fur;
    }
}
