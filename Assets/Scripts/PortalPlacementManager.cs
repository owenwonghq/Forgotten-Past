using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public class PortalPlacementManager : MonoBehaviour
{
    [Header("Portal & Ghost References")]
    public Transform portalRoot;
    public Transform ghostPreview;

    [Header("UI Logic")]
    public UIPageManager uiPageManager;
    [Tooltip("The index of the page to show after placement (e.g., 5 for Door View)")]
    public int portalPlacedPageIndex = 5;

    [Header("Placement Settings")]
    public bool requireWall = true;
    public bool flipFacingDirection = false;
    [Tooltip("Extra vertical offset if your door pivot isn't at the very bottom")]
    public float floorYOffset = 0f;
    public bool isPlaced = false;

    private ARRaycastManager raycastManager;
    private ARPlaneManager planeManager;
    private Camera arCamera;
    private float? detectedFloorY = null;
    private static readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();

    void Awake()
    {
        raycastManager = GetComponent<ARRaycastManager>();
        planeManager = GetComponent<ARPlaneManager>();
        arCamera = Camera.main;

        if (uiPageManager == null)
        {
            uiPageManager = Object.FindFirstObjectByType<UIPageManager>();
        }
    }

    void OnEnable()
    {
        isPlaced = false;
    }

    void Update()
    {
        if (isPlaced || raycastManager == null) return;

        UpdateDetectedFloorY();

        Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

        if (raycastManager.Raycast(screenCenter, hits, TrackableType.PlaneWithinPolygon))
        {
            ARRaycastHit hit = hits[0];
            ARPlane hitPlane = planeManager != null ? planeManager.GetPlane(hit.trackableId) : null;

            bool isVertical = hitPlane != null
                ? hitPlane.alignment == PlaneAlignment.Vertical
                : Mathf.Abs(hit.pose.up.y) < 0.5f;

            if (requireWall && !isVertical)
            {
                HideGhost();
                return;
            }

            Vector3 targetPos = hit.pose.position;
            Quaternion targetRot;

            if (isVertical)
            {
                if (detectedFloorY.HasValue)
                {
                    targetPos.y = detectedFloorY.Value + floorYOffset;
                }

                Vector3 wallNormal = hit.pose.up;
                wallNormal.y = 0f;
                if (wallNormal.sqrMagnitude < 0.0001f) wallNormal = Vector3.forward;
                if (flipFacingDirection) wallNormal = -wallNormal;

                targetRot = Quaternion.LookRotation(wallNormal.normalized, Vector3.up);
            }
            else
            {
                Vector3 lookDir = arCamera != null
                    ? (arCamera.transform.position - targetPos)
                    : Vector3.forward;
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude < 0.0001f) lookDir = Vector3.forward;
                if (flipFacingDirection) lookDir = -lookDir;

                targetRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
            }

            if (ghostPreview != null)
            {
                if (!ghostPreview.gameObject.activeSelf)
                    ghostPreview.gameObject.SetActive(true);

                ghostPreview.SetPositionAndRotation(targetPos, targetRot);
            }
        }
        else
        {
            HideGhost();
        }
    }

    public void ConfirmPlacement()
    {
        if (portalRoot == null) return;

        if (ghostPreview != null && ghostPreview.gameObject.activeSelf)
            portalRoot.SetPositionAndRotation(ghostPreview.position, ghostPreview.rotation);

        portalRoot.gameObject.SetActive(true);
        HideGhost();
        isPlaced = true;

        // Automatically switch UI to the door view page (Page 5)
        if (uiPageManager != null)
            uiPageManager.ShowPage(portalPlacedPageIndex);
    }

    public void ResetPlacement()
    {
        isPlaced = false;
        if (portalRoot != null) portalRoot.gameObject.SetActive(false);
    }

    private void UpdateDetectedFloorY()
    {
        if (planeManager == null) return;

        float lowestY = float.MaxValue;
        bool foundFloor = false;

        foreach (ARPlane plane in planeManager.trackables)
        {
            if (plane.alignment == PlaneAlignment.HorizontalUp)
            {
                if (plane.transform.position.y < lowestY)
                {
                    lowestY = plane.transform.position.y;
                    foundFloor = true;
                }
            }
        }

        if (foundFloor)
        {
            detectedFloorY = lowestY;
        }
    }

    private void HideGhost()
    {
        if (ghostPreview != null && ghostPreview.gameObject.activeSelf)
            ghostPreview.gameObject.SetActive(false);
    }
}
