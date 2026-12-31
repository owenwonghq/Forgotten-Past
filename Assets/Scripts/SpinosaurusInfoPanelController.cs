using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

/// <summary>Spinosaurus-specific floating info 3/4 panel, independent from Mammoth UI.</summary>
public sealed class SpinosaurusInfoPanelController : MonoBehaviour
{
    private enum BodyPart { None, Sail, Snout, Teeth, Arms, Tail, Feet }

    [SerializeField] private PortalSpinosaurusWalk spinosaurus;
    [SerializeField] private Texture2D info3Texture;
    [SerializeField] private Texture2D info4Texture;
    [SerializeField] private Texture2D moreTexture;
    [SerializeField] private AudioClip moreClickAudio;
    [SerializeField, Range(0f, 1f)] private float moreClickVolume = 0.45f;
    [SerializeField, Min(0.2f)] private float longPressDuration = 0.55f;
    [SerializeField, Min(0.0001f)] private float worldUnitsPerPixel = 0.0008f;
    [SerializeField, Min(0f)] private float panelGap = 0.08f;
    [SerializeField, Min(0f)] private float panelClearance = 0.12f;
    [SerializeField] private float panelHeightOffset = 0.18f;

    private Canvas infoCanvas;
    private Vector3 infoCameraLocalPosition;
    private RawImage info3Image;
    private RawImage info4Image;
    private RectTransform moreButtonRect;
    private AudioSource clickAudioSource;
    private SpinosaurusInteractionController interactionController;
    private Renderer[] spinosaurusRenderers;
    private UIPageManager pageManager;
    private readonly Dictionary<Collider, BodyPart> bodyPartColliders = new Dictionary<Collider, BodyPart>();
    private Canvas partInfoCanvas;
    private TextMeshProUGUI partInfoText;
    private Transform partInfoAnchor;
    private Vector3 partInfoLocalPosition;
    private BodyPart pressStartedBodyPart;
    private Vector3 pressStartedPartWorldPosition;
    private Collider pressStartedPartCollider;
    private bool trackingPointer;
    private bool pressStartedOnAnimal;
    private bool longPressTriggered;
    private bool draggingPanel;
    private Vector2 pointerDownPosition;
    private Vector2 lastPointerPosition;
    private float pointerDownTime;
    private float pinchStartDistance;
    private float pinchStartScale;
    private const float PointerMoveSlop = 42f;
    private const float MinScaleMultiplier = 0.4f;
    private const float MaxScaleMultiplier = 2.5f;
    private const float MoreButtonHitScale = 1.5f;

    private void Awake()
    {
        if (spinosaurus == null)
            spinosaurus = GetComponent<PortalSpinosaurusWalk>();
        interactionController = FindFirstObjectByType<SpinosaurusInteractionController>();
        pageManager = FindFirstObjectByType<UIPageManager>();
        if (spinosaurus != null)
            spinosaurusRenderers = spinosaurus.GetComponentsInChildren<Renderer>(true);
        InstallBodyPartColliders();
        clickAudioSource = gameObject.AddComponent<AudioSource>();
        clickAudioSource.playOnAwake = false;
        clickAudioSource.spatialBlend = 0f;
    }

    private void OnDisable()
    {
        // The floating canvases are created as scene-root objects, so they do
        // not automatically disappear when this Spinosaurus is switched off.
        HideInfoPanels();
        HidePartInfo();
        trackingPointer = false;
        draggingPanel = false;
        pressStartedOnAnimal = false;
        longPressTriggered = false;
    }

    private void Update()
    {
        if (spinosaurus == null)
            return;
        if (pageManager == null)
            pageManager = FindFirstObjectByType<UIPageManager>();

        // This canvas is created in world space, outside the page hierarchy.
        // Explicitly close it when leaving animal interaction so it cannot linger
        // over the map scanner or another page.
        if (pageManager != null && !pageManager.IsPageActive(6))
        {
            HideInfoPanels();
            HidePartInfo();
            trackingPointer = false;
            draggingPanel = false;
            pressStartedOnAnimal = false;
            longPressTriggered = false;
            return;
        }

        // The interaction page is only shown after the selected Spinosaurus has
        // left the portal. Use the page and the visible model as the input gate,
        // rather than HasArrived: that flag can be reset during a portal/session
        // transition even while the animal is still visible on this page.
        if (!spinosaurus.gameObject.activeInHierarchy || Pointer.current == null)
            return;

        Vector2 screenPosition = Pointer.current.position.ReadValue();
        if (Pointer.current.press.wasPressedThisFrame)
        {
            // World-space UI raycasts can miss the small More target at an oblique
            // angle. Match the mammoth panel's rectangle fallback before other UI checks.
            if (IsPointerOverMoreButton(screenPosition))
            {
                ShowInfo4();
                return;
            }

            if (IsPointerOverSelectableUi(screenPosition))
                return;

            if (IsPointerOverInfoPanel(screenPosition))
            {
                draggingPanel = true;
                lastPointerPosition = screenPosition;
                pinchStartDistance = 0f;
                return;
            }

            trackingPointer = true;
            pointerDownPosition = screenPosition;
            pointerDownTime = Time.unscaledTime;
            pressStartedOnAnimal = IsScreenPointOverSpinosaurus(screenPosition);
            pressStartedBodyPart = pressStartedOnAnimal
                ? GetBodyPartHit(screenPosition, out pressStartedPartWorldPosition, out pressStartedPartCollider)
                : BodyPart.None;
            longPressTriggered = false;
        }

        if (draggingPanel)
        {
            if (Pointer.current.press.wasReleasedThisFrame || !Pointer.current.press.isPressed)
            {
                draggingPanel = false;
                pinchStartDistance = 0f;
            }
            else
                HandlePanelGesture(screenPosition);
            return;
        }

        if (!trackingPointer)
            return;

        if (Pointer.current.press.isPressed && pressStartedOnAnimal && !longPressTriggered &&
            Time.unscaledTime - pointerDownTime >= longPressDuration &&
            (screenPosition - pointerDownPosition).sqrMagnitude <= PointerMoveSlop * PointerMoveSlop)
        {
            longPressTriggered = true;
            ShowInfo3();
        }

        if (Pointer.current.press.wasReleasedThisFrame)
        {
            bool isTap = !longPressTriggered &&
                         (screenPosition - pointerDownPosition).sqrMagnitude <= PointerMoveSlop * PointerMoveSlop;
            if (isTap && pressStartedOnAnimal)
            {
                if (pressStartedBodyPart != BodyPart.None)
                    ShowPartInfo(pressStartedBodyPart, pressStartedPartWorldPosition, pressStartedPartCollider);
                else if (spinosaurus.IsScreenPointOverHead(screenPosition))
                {
                    HidePartInfo();
                    if (interactionController == null)
                        interactionController = FindFirstObjectByType<SpinosaurusInteractionController>();
                    if (interactionController != null)
                        interactionController.PlayHeadTapReaction();
                }
            }
            if (isTap && !pressStartedOnAnimal && infoCanvas != null && infoCanvas.gameObject.activeSelf)
                HideInfoPanels();
            if (isTap && !pressStartedOnAnimal && partInfoCanvas != null && partInfoCanvas.gameObject.activeSelf)
                HidePartInfo();
            trackingPointer = false;
            pressStartedOnAnimal = false;
            pressStartedBodyPart = BodyPart.None;
            pressStartedPartCollider = null;
            longPressTriggered = false;
        }
    }

    private bool IsScreenPointOverSpinosaurus(Vector2 screenPosition)
    {
        if (spinosaurusRenderers == null || Camera.main == null)
            return false;

        // Prefer an actual hit on any collider under the Spinosaurus. This lets
        // a long press start on the tail, sail, feet, or other part even when a
        // skinned renderer's projected bounds are narrow or irregular.
        Ray ray = Camera.main.ScreenPointToRay(screenPosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCollider = hits[i].collider;
            if (hitCollider != null &&
                (hitCollider.transform == spinosaurus.transform || hitCollider.transform.IsChildOf(spinosaurus.transform)))
                return true;
        }

        bool foundVisibleCorner = false;
        Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        for (int i = 0; i < spinosaurusRenderers.Length; i++)
        {
            Renderer item = spinosaurusRenderers[i];
            if (item == null || !item.enabled || item.forceRenderingOff || !item.gameObject.activeInHierarchy)
                continue;
            Bounds bounds = item.bounds;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z));
                Vector3 projected = Camera.main.WorldToScreenPoint(corner);
                if (projected.z <= 0f)
                    continue;
                foundVisibleCorner = true;
                min = Vector2.Min(min, new Vector2(projected.x, projected.y));
                max = Vector2.Max(max, new Vector2(projected.x, projected.y));
            }
        }

        if (!foundVisibleCorner)
            return false;
        Vector2 padding = (max - min) * 0.08f;
        Rect screenBounds = Rect.MinMaxRect(min.x - padding.x, min.y - padding.y, max.x + padding.x, max.y + padding.y);
        return screenBounds.Contains(screenPosition);
    }

    private void LateUpdate()
    {
        if (infoCanvas == null || !infoCanvas.gameObject.activeSelf || Camera.main == null)
        {
            UpdatePartInfoTransform();
            return;
        }
        // Keep the floating panel in the user's view while the animal wanders.
        // Its camera-relative offset preserves the user's drag position.
        infoCanvas.transform.position = Camera.main.transform.TransformPoint(infoCameraLocalPosition);
        infoCanvas.transform.rotation = Camera.main.transform.rotation;
        UpdatePartInfoTransform();
    }

    private bool IsPointerOverSelectableUi(Vector2 screenPosition)
    {
        if (EventSystem.current == null) return false;
        PointerEventData data = new PointerEventData(EventSystem.current) { position = screenPosition };
        List<RaycastResult> results = new List<RaycastResult>();
        EventSystem.current.RaycastAll(data, results);
        for (int i = 0; i < results.Count; i++)
            if (results[i].gameObject.GetComponentInParent<Selectable>() != null) return true;
        return false;
    }

    private bool IsPointerOverInfoPanel(Vector2 screenPosition)
    {
        if (infoCanvas == null || !infoCanvas.gameObject.activeSelf) return false;
        if (EventSystem.current != null)
        {
            PointerEventData data = new PointerEventData(EventSystem.current) { position = screenPosition };
            List<RaycastResult> results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, results);
            for (int i = 0; i < results.Count; i++)
                if (results[i].gameObject.transform.IsChildOf(infoCanvas.transform)) return true;
        }
        return RectTransformUtility.RectangleContainsScreenPoint(
            infoCanvas.transform as RectTransform, screenPosition, Camera.main);
    }

    private bool IsPointerOverMoreButton(Vector2 screenPosition)
    {
        return infoCanvas != null && infoCanvas.gameObject.activeSelf &&
               info4Image != null && !info4Image.gameObject.activeSelf && moreButtonRect != null &&
               RectTransformUtility.RectangleContainsScreenPoint(moreButtonRect, screenPosition, Camera.main);
    }

    private void InstallBodyPartColliders()
    {
        if (spinosaurus == null) return;
        InstallBodyPartCollider("CATRigSpine_42", 0.48f, BodyPart.Sail);
        InstallBodyPartCollider("CATRigChest_46", 0.38f, BodyPart.Sail);
        InstallBodyPartCollider("CATRigHead_44", 0.30f, BodyPart.Snout);
        InstallBodyPartCollider("CATRigJaw_48", 0.22f, BodyPart.Teeth);
        InstallBodyPartCollider("CATRigLArm1_30", 0.20f, BodyPart.Arms);
        InstallBodyPartCollider("CATRigLArm2_24", 0.19f, BodyPart.Arms);
        InstallBodyPartCollider("CATRigLArmPalm_25", 0.18f, BodyPart.Arms);
        InstallBodyPartCollider("CATRigRArm1_0", 0.20f, BodyPart.Arms);
        InstallBodyPartCollider("CATRigRArm2_1", 0.19f, BodyPart.Arms);
        InstallBodyPartCollider("CATRigRArmPalm_2", 0.18f, BodyPart.Arms);
        InstallBodyPartCollider("CATRigTail1_8", 0.23f, BodyPart.Tail);
        InstallBodyPartCollider("CATRigTail2_7", 0.21f, BodyPart.Tail);
        InstallBodyPartCollider("CATRigTail3_9", 0.19f, BodyPart.Tail);
        InstallBodyPartCollider("CATRigTail4_10", 0.17f, BodyPart.Tail);
        InstallBodyPartCollider("Rfoot_center_21", 0.24f, BodyPart.Feet);
        InstallBodyPartCollider("Lfoot_center_41", 0.24f, BodyPart.Feet);
    }

    private void InstallBodyPartCollider(string boneName, float worldRadius, BodyPart part)
    {
        Transform bone = null;
        foreach (Transform child in spinosaurus.GetComponentsInChildren<Transform>(true))
            if (child.name == boneName) { bone = child; break; }
        if (bone == null)
        {
            Debug.LogWarning($"Could not find Spinosaurus body-part bone '{boneName}'.", this);
            return;
        }

        SphereCollider sphere = bone.GetComponent<SphereCollider>();
        if (sphere == null) sphere = bone.gameObject.AddComponent<SphereCollider>();
        sphere.isTrigger = true;
        float averageScale = (Mathf.Abs(bone.lossyScale.x) + Mathf.Abs(bone.lossyScale.y) + Mathf.Abs(bone.lossyScale.z)) / 3f;
        sphere.radius = worldRadius / Mathf.Max(averageScale, 0.0001f);
        bodyPartColliders[sphere] = part;
    }

    private BodyPart GetBodyPartHit(Vector2 screenPosition, out Vector3 worldPosition, out Collider hitCollider)
    {
        worldPosition = spinosaurus != null ? spinosaurus.transform.position : Vector3.zero;
        hitCollider = null;
        if (bodyPartColliders.Count == 0 || Camera.main == null) return BodyPart.None;

        Ray ray = Camera.main.ScreenPointToRay(screenPosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        BodyPart closestPart = BodyPart.None;
        float closestDistance = float.PositiveInfinity;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || !bodyPartColliders.TryGetValue(hit.collider, out BodyPart part)) continue;
            if (hit.distance >= closestDistance) continue;
            closestDistance = hit.distance;
            closestPart = part;
            worldPosition = hit.point;
            hitCollider = hit.collider;
        }
        return closestPart;
    }

    private void ShowPartInfo(BodyPart part, Vector3 worldPosition, Collider sourceCollider)
    {
        string title;
        string explanation;
        switch (part)
        {
            case BodyPart.Sail:
                title = "Sail";
                explanation = "The Spinosaurus had a tall sail on its back, formed by long spines connected by skin. It may have helped with display, recognition, or regulating body temperature, but its exact purpose is still debated.";
                break;
            case BodyPart.Snout:
                title = "Snout";
                explanation = "Spinosaurus had a long, narrow snout with nostrils set farther back than those of many other large theropods. This may have helped it catch prey in or near the water.";
                break;
            case BodyPart.Teeth:
                title = "Conical Teeth";
                explanation = "Its long, cone-shaped teeth were useful for gripping slippery prey, such as fish. Unlike slicing teeth, they were better suited to holding prey firmly.";
                break;
            case BodyPart.Arms:
                title = "Arms and Claws";
                explanation = "Spinosaurus had strong forelimbs with large claws. These may have helped it grasp prey or move around near the water, though their exact use is uncertain.";
                break;
            case BodyPart.Tail:
                title = "Tail";
                explanation = "Spinosaurus had a tall, flexible tail that may have helped it move through water. Fossil evidence suggests the tail could provide more thrust than the tails of many other large theropods.";
                break;
            case BodyPart.Feet:
                title = "Feet";
                explanation = "Spinosaurus had broad feet and relatively short toes. Some researchers think these features may have helped it walk on soft, muddy ground, although details of how it moved are still debated.";
                break;
            default: return;
        }

        if (partInfoCanvas == null) CreatePartInfoCanvas();
        partInfoText.text = $"<b>{title}</b>\n{explanation}";
        partInfoAnchor = sourceCollider != null ? sourceCollider.transform : spinosaurus.transform;
        partInfoLocalPosition = partInfoAnchor.InverseTransformPoint(worldPosition);
        partInfoCanvas.gameObject.SetActive(true);
        UpdatePartInfoTransform();
    }

    private void CreatePartInfoCanvas()
    {
        GameObject canvasObject = new GameObject("Spinosaurus Part Explanation", typeof(RectTransform), typeof(Canvas));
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
        if (partInfoCanvas == null || !partInfoCanvas.gameObject.activeSelf || Camera.main == null) return;
        Vector3 anchorPosition = partInfoAnchor != null ? partInfoAnchor.TransformPoint(partInfoLocalPosition) : spinosaurus.transform.position;
        Transform view = Camera.main.transform;
        partInfoCanvas.transform.position = anchorPosition + view.up * 0.18f + view.forward * 0.025f;
        partInfoCanvas.transform.rotation = view.rotation;
    }

    private void HidePartInfo()
    {
        if (partInfoCanvas != null) partInfoCanvas.gameObject.SetActive(false);
        partInfoAnchor = null;
    }

    private void HandlePanelGesture(Vector2 screenPosition)
    {
        if (infoCanvas == null || Camera.main == null) return;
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
                float multiplier = Mathf.Clamp(pinchDistance / pinchStartDistance, MinScaleMultiplier, MaxScaleMultiplier);
                float scale = Mathf.Clamp(pinchStartScale * multiplier,
                    worldUnitsPerPixel * MinScaleMultiplier, worldUnitsPerPixel * MaxScaleMultiplier);
                infoCanvas.transform.localScale = Vector3.one * scale;
            }
            lastPointerPosition = screenPosition;
            return;
        }

        pinchStartDistance = 0f;
        Vector2 screenDelta = screenPosition - lastPointerPosition;
        lastPointerPosition = screenPosition;
        if (screenDelta.sqrMagnitude < 0.01f) return;

        Camera view = Camera.main;
        float distance = Vector3.Distance(view.transform.position, infoCanvas.transform.position);
        float unitsPerScreenPixel = view.orthographic
            ? view.orthographicSize * 2f / Mathf.Max(1, Screen.height)
            : 2f * distance * Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
        Vector3 delta = (view.transform.right * screenDelta.x + view.transform.up * screenDelta.y) * unitsPerScreenPixel;
        infoCanvas.transform.position += delta;
        infoCameraLocalPosition = view.transform.InverseTransformPoint(infoCanvas.transform.position);
    }

    private void ShowInfo3()
    {
        if (info3Texture == null || info4Texture == null || moreTexture == null)
        {
            Debug.LogWarning("Assign info 3, info 4 and More textures on SpinosaurusInfoPanelController.", this);
            return;
        }
        HidePartInfo();
        if (infoCanvas == null) CreateInfoCanvas();
        if (infoCanvas == null) return;
        info4Image.gameObject.SetActive(false);
        infoCanvas.worldCamera = Camera.main;
        infoCanvas.gameObject.SetActive(true);
        PositionPanelBesideSpinosaurus();
    }

    private void ShowInfo4()
    {
        if (info4Image == null) return;
        bool wasAlreadyShown = info4Image.gameObject.activeSelf;
        info4Image.gameObject.SetActive(true);
        info4Image.transform.SetAsLastSibling();
        if (!wasAlreadyShown && moreClickAudio != null) clickAudioSource.PlayOneShot(moreClickAudio, moreClickVolume);
    }

    private void HideInfoPanels()
    {
        if (infoCanvas != null) infoCanvas.gameObject.SetActive(false);
    }

    private void PositionPanelBesideSpinosaurus()
    {
        if (spinosaurus == null || Camera.main == null || infoCanvas == null) return;
        Camera view = Camera.main;
        RectTransform canvasRect = infoCanvas.transform as RectTransform;
        if (canvasRect == null) return;

        // Keep the complete Info 3 + Info 4 canvas inside the camera view.
        // Its old animal-relative side position could land behind or outside the
        // phone camera when the Spinosaurus was placed near the edge of view.
        float scale = Mathf.Abs(infoCanvas.transform.lossyScale.x);
        float panelWidth = canvasRect.rect.width * scale;
        float panelHeight = canvasRect.rect.height * scale;
        float verticalHalfFov = view.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float horizontalHalfFov = Mathf.Atan(Mathf.Tan(verticalHalfFov) * view.aspect);
        const float viewFill = 0.86f;
        float distanceForWidth = panelWidth / Mathf.Max(0.01f, 2f * Mathf.Tan(horizontalHalfFov) * viewFill);
        float distanceForHeight = panelHeight / Mathf.Max(0.01f, 2f * Mathf.Tan(verticalHalfFov) * viewFill);
        float distance = Mathf.Max(0.65f, distanceForWidth, distanceForHeight);

        // Viewport centre keeps both cards visible. Keeping this offset relative
        // to the camera prevents the panel leaving the screen as the animal wanders.
        infoCanvas.transform.position = view.ViewportToWorldPoint(new Vector3(0.5f, 0.55f, distance));
        infoCanvas.transform.rotation = view.transform.rotation;
        infoCameraLocalPosition = view.transform.InverseTransformPoint(infoCanvas.transform.position);
    }

    private void CreateInfoCanvas()
    {
        float totalWidth = info3Texture.width + info4Texture.width + panelGap / worldUnitsPerPixel;
        float totalHeight = Mathf.Max(info3Texture.height, info4Texture.height);
        GameObject canvasObject = new GameObject("Spinosaurus Floating Information", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        infoCanvas = canvasObject.GetComponent<Canvas>();
        infoCanvas.renderMode = RenderMode.WorldSpace;
        infoCanvas.worldCamera = Camera.main;
        infoCanvas.overrideSorting = true;
        infoCanvas.sortingOrder = 120;

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(totalWidth, totalHeight);
        canvasRect.localScale = Vector3.one * worldUnitsPerPixel;
        RawImage info3 = CreatePanelImage("Info 3", info3Texture, canvasRect, totalWidth, 0f);
        info4Image = CreatePanelImage("Info 4", info4Texture, canvasRect, totalWidth,
            info3Texture.width + panelGap / worldUnitsPerPixel);
        info4Image.gameObject.SetActive(false);

        RawImage moreImage = CreatePanelImage("More Button", moreTexture, info3.rectTransform, info3Texture.width, 0f);
        RectTransform moreRect = moreImage.rectTransform;
        moreRect.anchorMin = new Vector2(1f, 0f);
        moreRect.anchorMax = new Vector2(1f, 0f);
        moreRect.pivot = new Vector2(1f, 0f);
        moreRect.anchoredPosition = new Vector2(-18f, 18f);
        moreRect.sizeDelta = new Vector2(moreTexture.width, moreTexture.height) * MoreButtonHitScale;
        moreButtonRect = moreRect;
        Button moreButton = moreImage.gameObject.AddComponent<Button>();
        moreButton.transition = Selectable.Transition.None;
        moreButton.targetGraphic = moreImage;
        moreButton.onClick.AddListener(ShowInfo4);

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
}
