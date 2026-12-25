using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

/// <summary>
/// Shows the map clue over the snowy mountain area when the physical map is tracked.
/// Tapping the clue opens the portal placement page.
/// </summary>
public class MapDiscoveryController : MonoBehaviour
{
    [Header("Scene references")]
    [SerializeField] private ARTrackedImageManager trackedImageManager;
    [SerializeField] private UIPageManager pageManager;
    [SerializeField] private Texture2D mammothQuestionMarkTexture;
    [SerializeField] private Button scanButton;
    [SerializeField] private GameObject scanningIndicator;
    [SerializeField, Min(0)] private int mapScanPageIndex = 2;
    [SerializeField, Min(0)] private int portalPlacementPageIndex = 4;
    [SerializeField, Min(0f)] private float clueRevealDelay = 1f;

    [Header("Position on physical map (normalized from center)")]
    [Tooltip("Positive X is the right side of the landscape map; positive Y points toward its upper edge.")]
    [SerializeField] private Vector2 mapPosition = new Vector2(0.31f, 0.28f);
    [SerializeField, Min(0.01f)] private float clueWidth = 0.045f;
    [SerializeField] private float surfaceOffset = 0.002f;

    private readonly Dictionary<TrackableId, GameObject> clues = new Dictionary<TrackableId, GameObject>();
    private Camera arCamera;
    private bool openedPortalPlacement;
    private bool hasMapTracking;
    private bool mapDetectionStarted;
    private bool mapClueReady;
    private float clueRevealCountdown;

    private void Awake()
    {
        if (trackedImageManager == null)
            trackedImageManager = GetComponent<ARTrackedImageManager>();
        if (pageManager == null)
            pageManager = FindFirstObjectByType<UIPageManager>();
        arCamera = Camera.main;
    }

    private void OnEnable()
    {
        if (trackedImageManager != null)
            trackedImageManager.trackablesChanged.AddListener(OnTrackedImagesChanged);
    }

    private void OnDisable()
    {
        if (trackedImageManager != null)
            trackedImageManager.trackablesChanged.RemoveListener(OnTrackedImagesChanged);
    }

    private void Update()
    {
        bool scanPageVisible = pageManager != null && pageManager.IsPageActive(mapScanPageIndex);
        if (!scanPageVisible)
        {
            hasMapTracking = false;
            mapDetectionStarted = false;
            mapClueReady = false;
            clueRevealCountdown = 0f;
            if (scanButton != null) scanButton.interactable = false;
            if (scanningIndicator != null) scanningIndicator.SetActive(false);
            foreach (GameObject clue in clues.Values)
                if (clue != null) clue.SetActive(false);
            return;
        }

        // The map may already be tracked before the user opens Scan Map.
        hasMapTracking = false;
        if (trackedImageManager != null)
            foreach (ARTrackedImage image in trackedImageManager.trackables)
            {
                if (image != null && image.trackingState == TrackingState.Tracking &&
                    string.Equals(image.referenceImage.name, "ForgottenPastMap", System.StringComparison.OrdinalIgnoreCase))
                    hasMapTracking = true;
                CreateOrUpdateClue(image);
            }

        if (hasMapTracking)
        {
            if (!mapDetectionStarted)
            {
                mapDetectionStarted = true;
                clueRevealCountdown = clueRevealDelay;
                mapClueReady = clueRevealDelay <= 0f;
            }
            else if (!mapClueReady)
            {
                clueRevealCountdown -= Time.deltaTime;
                if (clueRevealCountdown <= 0f)
                    mapClueReady = true;
            }
        }
        else
        {
            mapDetectionStarted = false;
            mapClueReady = false;
            clueRevealCountdown = 0f;
        }

        if (scanButton != null)
            scanButton.interactable = mapClueReady;
        if (scanningIndicator != null)
            scanningIndicator.SetActive(hasMapTracking && !mapClueReady);

        if (openedPortalPlacement || !WasPressedThisFrame())
            return;

        Vector2 screenPosition = ReadPointerPosition();
        if (arCamera == null)
            arCamera = Camera.main;
        if (arCamera == null)
            return;

        Ray ray = arCamera.ScreenPointToRay(screenPosition);
        if (Physics.Raycast(ray, out RaycastHit hit, 20f) && hit.collider.GetComponentInParent<MapClueTapTarget>() != null)
        {
            OpenPortalPlacement();
            return;
        }

    }

    private void OnTrackedImagesChanged(ARTrackablesChangedEventArgs<ARTrackedImage> changes)
    {
        foreach (ARTrackedImage image in changes.added)
            CreateOrUpdateClue(image);

        foreach (ARTrackedImage image in changes.updated)
            CreateOrUpdateClue(image);

        foreach (KeyValuePair<TrackableId, ARTrackedImage> item in changes.removed)
        {
            if (clues.TryGetValue(item.Key, out GameObject clue))
            {
                Destroy(clue);
                clues.Remove(item.Key);
            }
        }
    }

    private void CreateOrUpdateClue(ARTrackedImage image)
    {
        if (image == null)
            return;

        if (!string.Equals(image.referenceImage.name, "ForgottenPastMap", System.StringComparison.OrdinalIgnoreCase))
            return;

        if (!clues.TryGetValue(image.trackableId, out GameObject clue) && mammothQuestionMarkTexture != null)
        {
            clue = new GameObject("Map Clue - Mammoth ?");
            clue.transform.SetParent(image.transform, false);

            SpriteRenderer renderer = clue.AddComponent<SpriteRenderer>();
            renderer.sprite = Sprite.Create(
                mammothQuestionMarkTexture,
                new Rect(0f, 0f, mammothQuestionMarkTexture.width, mammothQuestionMarkTexture.height),
                new Vector2(0.5f, 0.5f),
                mammothQuestionMarkTexture.width / clueWidth);
            renderer.sortingOrder = 20;

            BoxCollider box = clue.AddComponent<BoxCollider>();
            box.isTrigger = false;
            clue.AddComponent<MapClueTapTarget>();
            clues.Add(image.trackableId, clue);
        }

        if (clue == null)
            return;

        bool scanPageVisible = pageManager == null || pageManager.IsPageActive(mapScanPageIndex);
        clue.SetActive(scanPageVisible && mapClueReady && image.trackingState == TrackingState.Tracking);
        if (image.trackingState != TrackingState.Tracking)
            return;

        float width = Mathf.Min(clueWidth, image.size.x * 0.32f);
        float height = width * mammothQuestionMarkTexture.height / (float)mammothQuestionMarkTexture.width;
        clue.transform.localPosition = new Vector3(mapPosition.x * image.size.x, mapPosition.y * image.size.y, -surfaceOffset);
        clue.transform.localRotation = Quaternion.identity;
        clue.transform.localScale = Vector3.one;
        BoxCollider collider = clue.GetComponent<BoxCollider>();
        collider.size = new Vector3(width, height, Mathf.Max(0.01f, surfaceOffset * 4f));
    }

    private void OpenPortalPlacement()
    {
        if (pageManager == null)
        {
            Debug.LogError("MapDiscoveryController needs a UIPageManager reference.", this);
            return;
        }

        openedPortalPlacement = true;
        foreach (GameObject clue in clues.Values)
        {
            if (clue != null)
                clue.SetActive(false);
        }
        pageManager.ShowPage(portalPlacementPageIndex);
    }

    /// <summary>Called by the Scan button after the map image is being tracked.</summary>
    public void OnScanButtonClicked()
    {
        if (!mapClueReady)
            return;

        OpenPortalPlacement();
    }

    private static bool WasPressedThisFrame()
    {
        if (Pointer.current != null && Pointer.current.press.wasPressedThisFrame)
            return true;

        return Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame;
    }

    private static Vector2 ReadPointerPosition()
    {
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
            return Touchscreen.current.primaryTouch.position.ReadValue();
        return Pointer.current != null ? Pointer.current.position.ReadValue() : Vector2.zero;
    }
}

public sealed class MapClueTapTarget : MonoBehaviour { }
