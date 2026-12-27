using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Spinosaurus-only fish drag feeding and full-size/compact-size controls.</summary>
public sealed class SpinosaurusInteractionController : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
{
    [SerializeField] private PortalSpinosaurusWalk spinosaurus;
    [SerializeField] private Image feedButtonImage;
    [SerializeField] private Sprite fishSprite;
    [SerializeField] private Button zoomOutButton;
    [SerializeField] private Button zoomInButton;
    [SerializeField] private FeedDragToMammoth mammothFeedDrag;
    [SerializeField] private MammothScaleToggle mammothScaleToggle;
    [SerializeField, Min(1f)] private float realWorldLengthMeters = 12f;
    [SerializeField, Range(0.05f, 0.8f)] private float compactScaleMultiplier = 0.2f;
    [SerializeField, Min(0.15f)] private float holdDuration = 0.45f;
    [SerializeField, Min(24f)] private float draggedFishSize = 88f;
    [SerializeField] private AudioClip feedingClip;
    [SerializeField, Range(0f, 1f)] private float feedingVolume = 0.8f;
    [Header("Spinosaurus reactions")]
    [SerializeField] private GameObject reactionPanel;
    [SerializeField] private Button reactionOpenButton;
    [SerializeField] private GameObject[] reactionOptions = new GameObject[6];
    [SerializeField] private Sprite[] spinosaurusReactionSprites = new Sprite[6];
    [SerializeField] private AudioSource reactionAudioSource;
    [SerializeField] private AudioClip[] reactionClips = new AudioClip[6];
    [SerializeField] private float[] reactionVolumes = { 0.9f, 0.8f, 0.8f, 0.85f, 0.9f, 0.55f };
    [SerializeField] private float[] reactionPitches = { 0.92f, 0.82f, 1.12f, 1.02f, 0.88f, 1.24f };

    private Canvas rootCanvas;
    private Sprite mammothFeedSprite;
    private Vector3 originalLocalScale;
    private Vector3 fullSizeLocalScale;
    private bool fullSizeScaleCached;
    private Sprite[] originalReactionSprites;
    private bool[] originalReactionPreserveAspect;
    private Button[] reactionButtons;
    private UnityAction[] spinosaurusReactionActions;
    private UnityAction[] mammothReactionActions;
    private AudioSource feedingAudio;
    private Coroutine reactionAudioRoutine;
    private RectTransform draggedFish;
    private Coroutine holdCoroutine;
    private int activePointerId = int.MinValue;
    private bool pointerHeld, dragActive, isCompact, spinosaurusMode, mammothZoomListenersSuspended;
    private bool zoomOutWasActive, zoomInWasActive;
    private bool mammothReactionCallbacksSuspended, sillyReactionActive;

    private static readonly string[] MammothReactionMethodNames =
    {
        "PlayFootStomp", "PlayTuskJab", "PlayTuskSweep", "PlayCuddleReaction", "StartSleepReaction", "PlayPoopReaction"
    };
    private Vector2 latestPointerPosition;

    private void Awake()
    {
        rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;
        if (feedButtonImage == null) feedButtonImage = GetComponent<Image>();
        if (feedButtonImage != null) mammothFeedSprite = feedButtonImage.sprite;
        if (spinosaurus != null) originalLocalScale = spinosaurus.transform.localScale;
        if (mammothFeedDrag == null) mammothFeedDrag = GetComponent<FeedDragToMammoth>();
        if (mammothScaleToggle == null) mammothScaleToggle = FindFirstObjectByType<MammothScaleToggle>();
        CacheAndBindReactionButtons();
        feedingAudio = GetComponent<AudioSource>();
        if (feedingAudio == null) feedingAudio = gameObject.AddComponent<AudioSource>();
        feedingAudio.playOnAwake = false;
        feedingAudio.loop = false;
        feedingAudio.spatialBlend = 0f;
        if (reactionAudioSource != null)
        {
            reactionAudioSource.playOnAwake = false;
            reactionAudioSource.loop = false;
            reactionAudioSource.spatialBlend = 1f;
        }
    }

    private void Update()
    {
        bool selected = spinosaurus != null && spinosaurus.gameObject.activeInHierarchy;
        if (selected != spinosaurusMode) SetSpinosaurusMode(selected);
        if (spinosaurusMode && sillyReactionActive) HandleSillyTap();
    }

    private void SetSpinosaurusMode(bool selected)
    {
        spinosaurusMode = selected;
        if (mammothFeedDrag != null) mammothFeedDrag.enabled = !selected;
        if (feedButtonImage != null)
            feedButtonImage.sprite = selected && fishSprite != null ? fishSprite : mammothFeedSprite;

        if (selected)
        {
            if (zoomOutButton != null) zoomOutWasActive = zoomOutButton.gameObject.activeSelf;
            if (zoomInButton != null) zoomInWasActive = zoomInButton.gameObject.activeSelf;
            if (mammothScaleToggle != null && zoomOutButton != null && zoomInButton != null)
            {
                zoomOutButton.onClick.RemoveListener(mammothScaleToggle.ZoomOut);
                zoomInButton.onClick.RemoveListener(mammothScaleToggle.ZoomIn);
                mammothZoomListenersSuspended = true;
            }
            SuspendMammothReactionCallbacks(true);
            if (zoomOutButton != null)
            {
                zoomOutButton.onClick.RemoveListener(ZoomOut);
                zoomOutButton.onClick.AddListener(ZoomOut);
            }
            if (zoomInButton != null)
            {
                zoomInButton.onClick.RemoveListener(ZoomIn);
                zoomInButton.onClick.AddListener(ZoomIn);
            }
            if (reactionOpenButton != null)
            {
                reactionOpenButton.onClick.RemoveListener(OpenSpinosaurusReactionPanel);
                reactionOpenButton.onClick.AddListener(OpenSpinosaurusReactionPanel);
            }
            ApplyReactionSprites(true);
            CacheFullSizeScale();
            isCompact = false;
            ApplySpinosaurusScale();
        }
        else
        {
            if (spinosaurus != null) spinosaurus.transform.localScale = originalLocalScale;
            isCompact = false;
            if (zoomOutButton != null) zoomOutButton.onClick.RemoveListener(ZoomOut);
            if (zoomInButton != null) zoomInButton.onClick.RemoveListener(ZoomIn);
            if (reactionOpenButton != null) reactionOpenButton.onClick.RemoveListener(OpenSpinosaurusReactionPanel);
            if (reactionPanel != null) reactionPanel.SetActive(false);
            ApplyReactionSprites(false);
            sillyReactionActive = false;
            SuspendMammothReactionCallbacks(false);
            if (mammothZoomListenersSuspended && mammothScaleToggle != null && zoomOutButton != null && zoomInButton != null)
            {
                zoomOutButton.onClick.AddListener(mammothScaleToggle.ZoomOut);
                zoomInButton.onClick.AddListener(mammothScaleToggle.ZoomIn);
                mammothZoomListenersSuspended = false;
            }
            if (zoomOutButton != null) zoomOutButton.gameObject.SetActive(zoomOutWasActive);
            if (zoomInButton != null) zoomInButton.gameObject.SetActive(zoomInWasActive);
        }
        if (selected) UpdateZoomButtons();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!spinosaurusMode || rootCanvas == null || feedButtonImage == null || spinosaurus == null || pointerHeld) return;
        pointerHeld = true;
        dragActive = false;
        activePointerId = eventData.pointerId;
        latestPointerPosition = eventData.position;
        holdCoroutine = StartCoroutine(WaitForLongPress());
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!spinosaurusMode || eventData.pointerId != activePointerId) return;
        latestPointerPosition = eventData.position;
        if (dragActive) MoveDraggedFish(latestPointerPosition);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointerId) return;
        pointerHeld = false;
        if (holdCoroutine != null) { StopCoroutine(holdCoroutine); holdCoroutine = null; }
        if (dragActive && spinosaurus != null && spinosaurus.IsScreenPointOverAnimal(eventData.position))
        {
            if (spinosaurus.PlayFeedAnimation() && feedingClip != null)
                feedingAudio.PlayOneShot(feedingClip, feedingVolume);
        }
        if (draggedFish != null) Destroy(draggedFish.gameObject);
        draggedFish = null;
        dragActive = false;
        activePointerId = int.MinValue;
    }

    public void ZoomOut()
    {
        if (!spinosaurusMode || spinosaurus == null) return;
        isCompact = true;
        ApplySpinosaurusScale();
        UpdateZoomButtons();
    }

    public void ZoomIn()
    {
        if (!spinosaurusMode || spinosaurus == null) return;
        isCompact = false;
        ApplySpinosaurusScale();
        UpdateZoomButtons();
    }

    private void ApplySpinosaurusScale()
    {
        if (spinosaurus == null) return;
        if (!fullSizeScaleCached) CacheFullSizeScale();
        spinosaurus.transform.localScale = fullSizeLocalScale * (isCompact ? compactScaleMultiplier : 1f);
    }

    private void CacheFullSizeScale()
    {
        if (fullSizeScaleCached || spinosaurus == null) return;
        originalLocalScale = spinosaurus.transform.localScale;

        Renderer[] renderers = spinosaurus.GetComponentsInChildren<Renderer>(true);
        bool found = false;
        Bounds bounds = default;
        foreach (Renderer item in renderers)
        {
            if (item == null) continue;
            if (!found) { bounds = item.bounds; found = true; }
            else bounds.Encapsulate(item.bounds);
        }

        float currentLength = found ? Mathf.Max(bounds.size.x, bounds.size.z) : 0f;
        float fullSizeMultiplier = currentLength > 0.01f
            ? Mathf.Clamp(realWorldLengthMeters / currentLength, 1f, 40f)
            : 1f;
        fullSizeLocalScale = originalLocalScale * fullSizeMultiplier;

        float mammothCompactHeight = mammothScaleToggle != null ? mammothScaleToggle.GetCompactWorldHeight() : 0f;
        float fullHeight = found ? bounds.size.y * fullSizeMultiplier : 0f;
        if (mammothCompactHeight > 0.01f && fullHeight > 0.01f)
            compactScaleMultiplier = Mathf.Clamp(mammothCompactHeight / fullHeight, 0.05f, 0.8f);

        fullSizeScaleCached = true;
    }

    private void UpdateZoomButtons()
    {
        if (zoomOutButton != null) zoomOutButton.gameObject.SetActive(!isCompact);
        if (zoomInButton != null) zoomInButton.gameObject.SetActive(isCompact);
    }

    private void CacheAndBindReactionButtons()
    {
        int count = reactionOptions != null ? reactionOptions.Length : 0;
        reactionButtons = new Button[count];
        originalReactionSprites = new Sprite[count];
        originalReactionPreserveAspect = new bool[count];
        spinosaurusReactionActions = new UnityAction[count];
        mammothReactionActions = new UnityAction[count];
        for (int i = 0; i < count; i++)
        {
            GameObject option = reactionOptions[i];
            if (option == null) continue;
            Image image = option.GetComponent<Image>();
            if (image != null)
            {
                originalReactionSprites[i] = image.sprite;
                originalReactionPreserveAspect[i] = image.preserveAspect;
            }
            Button button = option.GetComponent<Button>();
            if (button == null) button = option.AddComponent<Button>();
            if (button.targetGraphic == null) button.targetGraphic = image;
            reactionButtons[i] = button;
            int capturedIndex = i;
            spinosaurusReactionActions[i] = () => HandleSpinosaurusReaction(capturedIndex);
            button.onClick.RemoveListener(spinosaurusReactionActions[i]);
            button.onClick.AddListener(spinosaurusReactionActions[i]);
        }
        if (mammothInteraction == null)
            mammothInteraction = FindObjectsByType<MammothInteractionController>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
        if (mammothInteraction != null)
        {
            mammothReactionActions = new UnityAction[count];
            for (int i = 0; i < count && i < MammothReactionMethodNames.Length; i++)
            {
                MethodInfo method = typeof(MammothInteractionController).GetMethod(MammothReactionMethodNames[i], BindingFlags.Instance | BindingFlags.NonPublic);
                if (method != null) mammothReactionActions[i] = (UnityAction)Delegate.CreateDelegate(typeof(UnityAction), mammothInteraction, method);
            }
        }
    }

    private MammothInteractionController mammothInteraction;

    private void ApplyReactionSprites(bool useSpinosaurus)
    {
        if (reactionOptions == null) return;
        for (int i = 0; i < reactionOptions.Length; i++)
        {
            if (reactionOptions[i] == null) continue;
            Image image = reactionOptions[i].GetComponent<Image>();
            if (image == null) continue;
            if (useSpinosaurus && spinosaurusReactionSprites != null && i < spinosaurusReactionSprites.Length && spinosaurusReactionSprites[i] != null)
            {
                image.sprite = spinosaurusReactionSprites[i];
                image.preserveAspect = true;
            }
            else if (!useSpinosaurus && originalReactionSprites != null && i < originalReactionSprites.Length)
            {
                image.sprite = originalReactionSprites[i];
                if (originalReactionPreserveAspect != null && i < originalReactionPreserveAspect.Length)
                    image.preserveAspect = originalReactionPreserveAspect[i];
            }
        }
    }

    private void SuspendMammothReactionCallbacks(bool suspend)
    {
        if (mammothInteraction == null || mammothReactionCallbacksSuspended == suspend) return;
        if (reactionOpenButton != null)
        {
            if (suspend) reactionOpenButton.onClick.RemoveListener(mammothInteraction.OpenReactionPanel);
            else reactionOpenButton.onClick.AddListener(mammothInteraction.OpenReactionPanel);
        }
        for (int i = 0; reactionButtons != null && i < reactionButtons.Length && i < mammothReactionActions.Length; i++)
        {
            if (reactionButtons[i] == null || mammothReactionActions[i] == null) continue;
            if (suspend) reactionButtons[i].onClick.RemoveListener(mammothReactionActions[i]);
            else reactionButtons[i].onClick.AddListener(mammothReactionActions[i]);
        }
        mammothReactionCallbacksSuspended = suspend;
    }

    private void OpenSpinosaurusReactionPanel()
    {
        if (!spinosaurusMode || spinosaurus == null || !spinosaurus.HasArrived) return;
        if (reactionPanel != null)
        {
            reactionPanel.SetActive(!reactionPanel.activeSelf);
        }
    }

    private void HandleSpinosaurusReaction(int index)
    {
        if (!spinosaurusMode || spinosaurus == null || !spinosaurus.HasArrived) return;
        string[] attack = { "Bosspoint1_attackB3_start", "Bosspoint1_attackB3_", "Bosspoint1_attackB3_finish" };
        bool started = false;
        int soundRepeats = 1;
        switch (index)
        {
            case 0: started = spinosaurus.PlayReactionSequence(attack); break;
            case 1: started = spinosaurus.PlayReactionSequence(new[] { "angry_movement_hit1" }); break;
            case 2: started = spinosaurus.PlayReactionSequence(new[] { "bosspoint1_attackB2_hit" }); break;
            case 3: started = spinosaurus.PlayReactionSequence(new[] { "squawk" }); break;
            case 4: started = spinosaurus.PlayReactionSequence(new[] { "bosspoint1_attackB2_finish" }); break;
            // Play the silly animation through the one-shot reaction path, then
            // return to idle instead of looping it as a moving reaction.
            case 5: started = spinosaurus.PlayReactionSequence(new[] { "walk_agress_hit_headC" }); break;
        }
        if (started) PlayReactionSound(index, soundRepeats);
        if (started && reactionPanel != null)
        {
            reactionPanel.SetActive(false);
        }
    }

    /// <summary>Listen button: play the Spinosaurus call pose and its matching call audio.</summary>
    public bool PlayListenReaction(out float duration)
    {
        duration = 0f;
        if (!spinosaurusMode || spinosaurus == null || !spinosaurus.HasArrived) return false;
        if (!spinosaurus.PlayReactionSequence(new[] { "angry_movement1" })) return false;
        duration = spinosaurus.GetReactionDuration("angry_movement1");
        PlayReactionSound(1, 1);
        return true;
    }

    /// <summary>A short tap on the Spinosaurus head plays its angry movement and call.</summary>
    public void PlayHeadTapReaction()
    {
        if (!spinosaurusMode || spinosaurus == null || !spinosaurus.HasArrived) return;
        if (spinosaurus.PlayReactionSequence(new[] { "angry_movement" }))
            PlayReactionSound(1, 1);
    }

    private void PlayReactionSound(int index, int repeatCount)
    {
        if (reactionAudioSource == null || reactionClips == null || index < 0 || index >= reactionClips.Length || reactionClips[index] == null)
            return;
        if (reactionAudioRoutine != null) StopCoroutine(reactionAudioRoutine);
        reactionAudioRoutine = StartCoroutine(PlayReactionSoundRoutine(index, Mathf.Max(1, repeatCount)));
    }

    private IEnumerator PlayReactionSoundRoutine(int index, int repeatCount)
    {
        float volume = reactionVolumes != null && index < reactionVolumes.Length ? reactionVolumes[index] : 0.85f;
        float pitch = reactionPitches != null && index < reactionPitches.Length ? reactionPitches[index] : 1f;
        reactionAudioSource.pitch = pitch;
        for (int i = 0; i < repeatCount; i++)
        {
            reactionAudioSource.PlayOneShot(reactionClips[index], volume);
            if (i + 1 < repeatCount)
                yield return new WaitForSeconds(Mathf.Max(0.5f, spinosaurus.GetReactionDuration("squawk")));
        }
        reactionAudioSource.pitch = 1f;
        reactionAudioRoutine = null;
    }

    private void HandleSillyTap()
    {
        UnityEngine.InputSystem.Pointer pointer = UnityEngine.InputSystem.Pointer.current;
        if (spinosaurus == null || pointer == null || !pointer.press.wasPressedThisFrame) return;
        Vector2 position = pointer.position.ReadValue();
        if (IsPointerOverUI(position)) return;
        if (spinosaurus.IsScreenPointOverAnimal(position)) StopSillyReaction();
    }

    private static bool IsPointerOverUI(Vector2 position)
    {
        if (EventSystem.current == null) return false;
        PointerEventData data = new PointerEventData(EventSystem.current) { position = position };
        List<RaycastResult> results = new List<RaycastResult>();
        EventSystem.current.RaycastAll(data, results);
        for (int i = 0; i < results.Count; i++)
            if (results[i].gameObject.GetComponentInParent<Selectable>() != null)
                return true;
        return false;
    }

    private void StopSillyReaction()
    {
        sillyReactionActive = false;
        if (spinosaurus != null) spinosaurus.StopSillyWalkReaction();
        if (reactionPanel != null) reactionPanel.SetActive(false);
    }

    private IEnumerator WaitForLongPress()
    {
        yield return new WaitForSecondsRealtime(holdDuration);
        holdCoroutine = null;
        if (pointerHeld && spinosaurusMode)
        {
            CreateDraggedFish(latestPointerPosition);
            dragActive = draggedFish != null;
        }
    }

    private void CreateDraggedFish(Vector2 screenPosition)
    {
        GameObject fishObject = new GameObject("Dragged Spinosaurus Fish", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fishObject.transform.SetParent(rootCanvas.transform, false);
        Image image = fishObject.GetComponent<Image>();
        image.sprite = fishSprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        draggedFish = fishObject.GetComponent<RectTransform>();
        draggedFish.sizeDelta = new Vector2(draggedFishSize, draggedFishSize);
        draggedFish.SetAsLastSibling();
        MoveDraggedFish(screenPosition);
    }

    private void MoveDraggedFish(Vector2 screenPosition)
    {
        if (draggedFish == null || rootCanvas == null) return;
        RectTransform canvasRect = rootCanvas.transform as RectTransform;
        Camera eventCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPosition, eventCamera, out Vector2 localPoint))
            draggedFish.localPosition = localPoint;
    }

    private void OnDestroy()
    {
        if (holdCoroutine != null) StopCoroutine(holdCoroutine);
        if (mammothZoomListenersSuspended && mammothScaleToggle != null && zoomOutButton != null && zoomInButton != null)
        {
            zoomOutButton.onClick.AddListener(mammothScaleToggle.ZoomOut);
            zoomInButton.onClick.AddListener(mammothScaleToggle.ZoomIn);
        }
        SuspendMammothReactionCallbacks(false);
        if (reactionOpenButton != null) reactionOpenButton.onClick.RemoveListener(OpenSpinosaurusReactionPanel);
    }

    private void OnDisable()
    {
        if (spinosaurusMode) SetSpinosaurusMode(false);
    }
}
