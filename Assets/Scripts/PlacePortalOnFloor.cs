using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public class PlacePortalOnFloor : MonoBehaviour
{
    [Header("Portal & Ghost References")]
    [Tooltip("Drag your real AR_Portal_Root GameObject here")]
    public Transform portalRoot;

    [Tooltip("Drag your DoorGhostPreview GameObject here")]
    public Transform ghostPreview;

    [Header("UI Logic")]
    [Tooltip("Drag your UI_Manager GameObject here")]
    public UIPageManager uiPageManager;
    [Tooltip("The index of the page to show after placement (e.g., 4 for Page_Interaction)")]
    public int interactionPageIndex = 4;

    [Header("Wall Placement Settings")]
    public bool snapToDetectedPlane = true;
    public bool requireWallForSnap = true;
    public float fallbackDistance = 2f;
    public float ghostSmoothSpeed = 15f;
    public bool flipFacingDirection = false;
    public float verticalOffset = 0f;

    [Header("Settings")]
    public bool isPlaced = false;

    private ARRaycastManager raycastManager;
    private ARPlaneManager planeManager;
    private static readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();

    void Awake()
    {
        raycastManager = GetComponent<ARRaycastManager>();
        planeManager = GetComponent<ARPlaneManager>();

        if (uiPageManager == null)
        {
            uiPageManager = Object.FindFirstObjectByType<UIPageManager>();
        }
    }

    void Update()
    {
        if (isPlaced || raycastManager == null) return;

        Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

        if (raycastManager.Raycast(screenCenter, hits, TrackableType.PlaneWithinPolygon))
        {
            ARRaycastHit hit = hits[0];

            if (ghostPreview != null)
            {
                if (!ghostPreview.gameObject.activeSelf)
                    ghostPreview.gameObject.SetActive(true);

                ghostPreview.position = hit.pose.position + (Vector3.up * verticalOffset);
                AlignPortalRotation(ghostPreview, hit);
            }
        }
        else
        {
            if (ghostPreview != null && ghostPreview.gameObject.activeSelf)
            {
                ghostPreview.gameObject.SetActive(false);
            }
        }
    }

    public void ConfirmPlacement()
    {
        if (portalRoot == null) return;

        if (ghostPreview != null && ghostPreview.gameObject.activeSelf)
        {
            portalRoot.position = ghostPreview.position;
            portalRoot.rotation = ghostPreview.rotation;
        }

        portalRoot.gameObject.SetActive(true);

        if (ghostPreview != null)
        {
            ghostPreview.gameObject.SetActive(false);
        }

        isPlaced = true;

        if (uiPageManager != null)
        {
            uiPageManager.ShowPage(interactionPageIndex);
        }
    }

    public void ResetPlacement()
    {
        isPlaced = false;
        if (portalRoot != null) portalRoot.gameObject.SetActive(false);
    }

    private void AlignPortalRotation(Transform targetTransform, ARRaycastHit hit)
    {
        ARPlane plane = planeManager != null ? planeManager.GetPlane(hit.trackableId) : null;

        if (plane != null && plane.alignment == PlaneAlignment.Vertical)
        {
            targetTransform.rotation = hit.pose.rotation;
            if (flipFacingDirection) targetTransform.Rotate(0, 180, 0);
        }
        else
        {
            Vector3 lookTarget = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            lookTarget.y = hit.pose.position.y;
            Vector3 direction = (lookTarget - hit.pose.position).normalized;
            if (direction != Vector3.zero)
            {
                targetTransform.rotation = Quaternion.LookRotation(direction);
            }
        }
    }
}