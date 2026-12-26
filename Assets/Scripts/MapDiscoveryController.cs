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
    [SerializeField] private Texture2D spinosaurusQuestionMarkTexture;
    [SerializeField] private Button scanButton;
    [SerializeField] private GameObject scanningIndicator;
    [SerializeField, Min(0)] private int mapScanPageIndex = 2;
    [SerializeField, Min(0)] private int portalPlacementPageIndex = 4;
    [SerializeField, Min(0f)] private float clueRevealDelay = 0.2f;
    [SerializeField, Min(0f)] private float trackingLostGracePeriod = 2f;

    [Header("Position on physical map (normalized from center)")]
    [Tooltip("Positive X is the right side of the landscape map; positive Y points toward its upper edge.")]
    [SerializeField] private Vector2 mapPosition = new Vector2(0.31f, 0.28f);
    [SerializeField, Min(0.01f)] private float clueWidth = 0.045f;
    [Tooltip("Lower-left lake area of the landscape map.")]
    [SerializeField] private Vector2 spinosaurusMapPosition = new Vector2(-0.27f, -0.25f);
    [SerializeField, Min(0.01f)] private float spinosaurusClueWidth = 0.045f;
    [SerializeField] private float surfaceOffset = 0.002f;

    private readonly Dictionary<TrackableId, List<GameObject>> clues = new Dictionary<TrackableId, List<GameObject>>();
    private Camera arCamera;
    private bool openedPortalPlacement;
    private bool hasMapTracking;
    private bool mapDetectionStarted;
    private bool mapClueReady;
    private bool mapCluesLatched;
    private float clueRevealCountdown;
    private float lastMapTrackingTime = float.NegativeInfinity;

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
            openedPortalPlacement = false;
            hasMapTracking = false;
            mapDetectionStarted = false;
            mapClueReady = false;
            mapCluesLatched = false;
            clueRevealCountdown = 0f;
            lastMapTrackingTime = float.NegativeInfinity;
            if (scanButton != null)
            {
                scanButton.interactable = false;
                scanButton.gameObject.SetActive(true);
            }
            if (scanningIndicator != null) scanningIndicator.SetActive(false);
            foreach (List<GameObject> clueSet in clues.Values)
                foreach (GameObject clue in clueSet)
                    if (clue != null) Destroy(clue);
            clues.Clear();
            return;
        }

        bool currentlyTrackingMap = false;
        if (trackedImageManager != null)
            foreach (ARTrackedImage image in trackedImageManager.trackables)
                if (image != null && image.trackingState == TrackingState.Tracking &&
                    string.Equals(image.referenceImage.name, "ForgottenPastMap", System.StringComparison.OrdinalIgnoreCase))
                {
                    currentlyTrackingMap = true;
                    lastMapTrackingTime = Time.time;
                }

        hasMapTracking = mapCluesLatched || currentlyTrackingMap || Time.time - lastMapTrackingTime <= trackingLostGracePeriod;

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

        if (mapClueReady)
            mapCluesLatched = true;

        if (trackedImageManager != null)
            foreach (ARTrackedImage image in trackedImageManager.trackables)
                CreateOrUpdateClue(image);

        // The two detected animal markers are now the choices. Hide the old
        // generic Scan button so it cannot clear the latched clues by mistake.
        if (scanButton != null)
        {
            scanButton.interactable = false;
            scanButton.gameObject.SetActive(!mapClueReady);
        }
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
        if (Physics.Raycast(ray, out RaycastHit hit, 20f))
        {
            MapClueTapTarget target = hit.collider.GetComponentInParent<MapClueTapTarget>();
            if (target != null)
            {
                OpenPortalPlacement(target.isSpinosaurus);
                return;
            }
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
            if (!clues.TryGetValue(item.Key, out List<GameObject> clueSet))
                continue;

            if (mapCluesLatched && trackedImageManager != null)
            {
                foreach (GameObject clue in clueSet)
                    if (clue != null)
                        clue.transform.SetParent(trackedImageManager.transform, true);
            }
            else
            {
                foreach (GameObject clue in clueSet)
                    if (clue != null) Destroy(clue);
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

        // Once revealed, keep the last good pose while AR Foundation reports Limited.
        // The clue remains attached to the map's last tracked transform until tracking returns.
        if (mapCluesLatched && image.trackingState != TrackingState.Tracking && clues.ContainsKey(image.trackableId))
            return;

        if (mapCluesLatched && clues.Count > 0 && !clues.ContainsKey(image.trackableId))
            return;

        if (!clues.TryGetValue(image.trackableId, out List<GameObject> clueSet))
        {
            clueSet = new List<GameObject>();
            clues.Add(image.trackableId, clueSet);
        }

        CreateOrUpdateMapClue(image, clueSet, 0, "Mammoth", mammothQuestionMarkTexture, mapPosition, clueWidth);
        CreateOrUpdateMapClue(image, clueSet, 1, "Spinosaurus", spinosaurusQuestionMarkTexture, spinosaurusMapPosition, spinosaurusClueWidth);

        bool scanPageVisible = pageManager == null || pageManager.IsPageActive(mapScanPageIndex);
        foreach (GameObject clue in clueSet)
            if (clue != null)
                clue.SetActive(scanPageVisible && mapClueReady && hasMapTracking);
    }

    private void CreateOrUpdateMapClue(ARTrackedImage image, List<GameObject> clueSet, int index, string animalName, Texture2D texture, Vector2 position, float requestedWidth)
    {
        if (texture == null)
            return;

        while (clueSet.Count <= index)
            clueSet.Add(null);

        GameObject clue = clueSet[index];
        if (clue == null)
        {
            clue = new GameObject("Map Clue - " + animalName + " ?");
            clue.transform.SetParent(image.transform, false);

            SpriteRenderer renderer = clue.AddComponent<SpriteRenderer>();
            renderer.sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                texture.width / requestedWidth);
            renderer.sortingOrder = 20;
            BoxCollider box = clue.AddComponent<BoxCollider>();
            box.isTrigger = false;
            MapClueTapTarget tapTarget = clue.AddComponent<MapClueTapTarget>();
            tapTarget.isSpinosaurus = animalName == "Spinosaurus";
            clueSet[index] = clue;
        }

        if (clue.transform.parent != image.transform)
            clue.transform.SetParent(image.transform, false);

        float width = Mathf.Min(requestedWidth, image.size.x * 0.32f);
        float height = width * texture.height / (float)texture.width;
        Camera view = arCamera != null ? arCamera : Camera.main;
        float visibleSide = 1f;
        if (view != null)
        {
            visibleSide = Vector3.Dot(image.transform.forward, view.transform.position - image.transform.position) >= 0f ? 1f : -1f;
            clue.GetComponent<SpriteRenderer>().flipX = false;
        }
        // Keep the clue's anchor point on the map, but turn its face toward the
        // phone camera so the question mark stays readable instead of appearing edge-on.
        clue.transform.localPosition = new Vector3(position.x * image.size.x, position.y * image.size.y, surfaceOffset * visibleSide);
        if (view != null)
        {
            Vector3 toCamera = view.transform.position - clue.transform.position;
            if (toCamera.sqrMagnitude > 0.0001f)
                clue.transform.rotation = Quaternion.LookRotation(toCamera.normalized, view.transform.up);
            else
                clue.transform.rotation = view.transform.rotation;
        }
        else
            clue.transform.localRotation = Quaternion.identity;
        clue.transform.localScale = Vector3.one;
        BoxCollider collider = clue.GetComponent<BoxCollider>();
        collider.size = new Vector3(width, height, Mathf.Max(0.01f, surfaceOffset * 4f));
    }

    private void OpenPortalPlacement(bool spinosaurusSelected)
    {
        if (pageManager == null)
        {
            Debug.LogError("MapDiscoveryController needs a UIPageManager reference.", this);
            return;
        }

        openedPortalPlacement = true;
        PortalSequenceManager sequence = FindFirstObjectByType<PortalSequenceManager>();
        if (sequence != null) sequence.SetSelectedAnimal(spinosaurusSelected);
        foreach (List<GameObject> clueSet in clues.Values)
            foreach (GameObject clue in clueSet)
                if (clue != null)
                    clue.SetActive(false);
        pageManager.ShowPage(portalPlacementPageIndex);
    }

    /// <summary>The detected animal markers are the choices; keep them latched until one is selected.</summary>
    public void OnScanButtonClicked()
    {
        // Detection starts automatically while this page is open. Once detected,
        // the user taps either animal marker directly; leaving and reopening this
        // page starts a fresh scan.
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

public sealed class MapClueTapTarget : MonoBehaviour { public bool isSpinosaurus; }




