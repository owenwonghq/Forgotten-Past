using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public class PortalSequenceManager : MonoBehaviour
{
    [Header("1. Scene References")]
    [Tooltip("Drag AR_Portal_Root here")]
    public Transform portalRoot;

    [Tooltip("Drag Door_Ghost_Preview here")]
    public Transform doorGhostPreview;

    [Tooltip("Drag the object that has the DoorScript.Door component (e.g. Door)")]
    public DoorScript.Door doorController;

    [Tooltip("Drag AR_Portal_Root > Door_1_Black > Door > Knob here")]
    public Transform knobTransform;

    [Tooltip("Optional: Drag the UI Spawn Portal Button here (leave empty if managed by UIPageManager)")]
    public GameObject spawnButton;

    [Tooltip("Optional: Drag the UI 'Call Mammoth' Button here so it appears once the door opens")]
    public GameObject callMammothButton;

    [Header("2. Mammoth Animation References")]
    [Tooltip("Drag realistic_mammoth_3d_model here")]
    public Animation mammothLegacyAnimation;

    [Tooltip("Exact clip name for the mammoth standing inside the portal (e.g. Idle)")]
    public string mammothIdleClipName = "Idle";

    [Tooltip("Exact clip name for the mammoth walking out of the portal (e.g. Walk)")]
    public string mammothWalkClipName = "Walk";

    [Tooltip("Drag realistic_mammoth_3d_model here to link PortalMammothWalk")]
    public MonoBehaviour mammothWalkScript;

    [Header("3. Wall Ghost & Placement Settings")]
    [Tooltip("Check if the door faces into the wall instead of out into the room")]
    public bool flipFacingDirection = false;
    [Tooltip("Snaps the bottom of the doorway to the detected floor height")]
    public bool snapToDetectedFloor = true;
    [Tooltip("If true, the Spawn button only enables once the ghost locks onto a wall")]
    public bool requireWallForSpawn = false;
    public float fallbackDistance = 2.0f;
    public float ghostSmoothSpeed = 15f;

    private ARRaycastManager raycastManager;
    private ARAnchorManager anchorManager;
    private ARPlaneManager planeManager;
    private ARAnchor currentAnchor;
    private static readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();

    private bool isPortalSpawned = false;
    private bool isDoorOpened = false;
    private bool isMammothCalled = false;
    private bool hasWallHit = false;
    private Pose latestWallPose;
    private UnityEngine.UI.Button uiButtonComponent;

    void Awake()
    {
        raycastManager = GetComponent<ARRaycastManager>();
        anchorManager = GetComponent<ARAnchorManager>();
        planeManager = GetComponent<ARPlaneManager>();

        if (spawnButton != null)
            uiButtonComponent = spawnButton.GetComponent<UnityEngine.UI.Button>();
    }

    void Start()
    {
        // Ensure door starts closed
        if (doorController != null)
            doorController.open = false;

        // Freeze mammoth and disable walk script until called
        if (mammothLegacyAnimation != null)
        {
            mammothLegacyAnimation.playAutomatically = false;
            mammothLegacyAnimation.Stop();
        }
        if (mammothWalkScript != null)
            mammothWalkScript.enabled = false;

        // Hide portal, ghost preview, and Call Mammoth button at startup
        if (portalRoot != null) portalRoot.gameObject.SetActive(false);
        if (doorGhostPreview != null) doorGhostPreview.gameObject.SetActive(false);
        if (callMammothButton != null) callMammothButton.SetActive(false);
    }

    void Update()
    {
        if (Camera.main == null) return;

        // PHASE 1: Track wall and update the ghost preview before spawning
        if (!isPortalSpawned)
        {
            UpdateGhostPreview();
            return;
        }

        // PHASE 2: Wait for user to tap the doorknob to open the door
        if (!isDoorOpened && Pointer.current != null && Pointer.current.press.wasPressedThisFrame)
        {
            Vector2 screenPos = Pointer.current.position.ReadValue();
            Ray ray = Camera.main.ScreenPointToRay(screenPos);

            if (Physics.Raycast(ray, out RaycastHit hit, 25f))
            {
                if (knobTransform != null && (hit.transform == knobTransform || hit.transform.IsChildOf(knobTransform)))
                {
                    OpenDoorAndIdleMammoth();
                }
            }
        }
    }

    private void UpdateGhostPreview()
    {
        if (raycastManager == null) return;

        Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        hasWallHit = false;

        if (raycastManager.Raycast(screenCenter, hits, TrackableType.PlaneWithinPolygon))
        {
            foreach (var hit in hits)
            {
                if (hit.trackable is ARPlane plane && plane.alignment == PlaneAlignment.Vertical)
                {
                    latestWallPose = hit.pose;
                    hasWallHit = true;
                    break;
                }
            }
        }

        if (uiButtonComponent != null && requireWallForSpawn)
            uiButtonComponent.interactable = hasWallHit;

        if (doorGhostPreview == null) return;

        if (hasWallHit)
        {
            CalculateAlignedTransform(latestWallPose, out Vector3 targetPos, out Quaternion targetRot);

            if (!doorGhostPreview.gameObject.activeSelf)
            {
                doorGhostPreview.position = targetPos;
                doorGhostPreview.rotation = targetRot;
                doorGhostPreview.gameObject.SetActive(true);
            }
            else
            {
                doorGhostPreview.position = Vector3.Lerp(doorGhostPreview.position, targetPos, Time.deltaTime * ghostSmoothSpeed);
                doorGhostPreview.rotation = Quaternion.Slerp(doorGhostPreview.rotation, targetRot, Time.deltaTime * ghostSmoothSpeed);
            }
        }
        else if (doorGhostPreview.gameObject.activeSelf)
        {
            doorGhostPreview.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// Wire this to your UI 'Spawn / Place Portal' button's OnClick() event.
    /// </summary>
    public async void SpawnPortalOnWall()
    {
        if (portalRoot == null || Camera.main == null) return;

        Pose spawnPose;
        if (hasWallHit)
        {
            spawnPose = latestWallPose;
        }
        else
        {
            if (requireWallForSpawn) return;

            Vector3 flatForward = Camera.main.transform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            Vector3 fallbackPos = Camera.main.transform.position + flatForward * fallbackDistance;
            Quaternion wallLikeRot = Quaternion.FromToRotation(Vector3.up, -flatForward);
            spawnPose = new Pose(fallbackPos, wallLikeRot);
        }

        if (doorGhostPreview != null) doorGhostPreview.gameObject.SetActive(false);
        if (spawnButton != null) spawnButton.SetActive(false);

        if (currentAnchor != null)
        {
            portalRoot.SetParent(null);
            Destroy(currentAnchor.gameObject);
            currentAnchor = null;
        }

        if (anchorManager != null)
        {
            var result = await anchorManager.TryAddAnchorAsync(spawnPose);
            if (result.status.IsSuccess())
            {
                currentAnchor = result.value;
                portalRoot.SetParent(currentAnchor.transform);
            }
        }

        CalculateAlignedTransform(spawnPose, out Vector3 finalPos, out Quaternion finalRot);
        portalRoot.position = finalPos;
        portalRoot.rotation = finalRot;

        portalRoot.gameObject.SetActive(true);
        isPortalSpawned = true;
    }

    private void OpenDoorAndIdleMammoth()
    {
        isDoorOpened = true;

        // Swing the door open using DoorScript.Door
        if (doorController != null && !doorController.open)
        {
            doorController.OpenDoor();
        }

        // Start the mammoth's Idle animation inside the portal
        if (mammothLegacyAnimation != null)
        {
            if (!string.IsNullOrEmpty(mammothIdleClipName) && mammothLegacyAnimation.GetClip(mammothIdleClipName) != null)
                mammothLegacyAnimation.Play(mammothIdleClipName);
            else
                mammothLegacyAnimation.Play();
        }

        // Reveal the 'Call Mammoth' button now that the door is open
        if (callMammothButton != null)
            callMammothButton.SetActive(true);
    }

    /// <summary>
    /// Wire this to your UI 'Call Mammoth' button's OnClick() event so it walks out of the portal.
    /// </summary>
    public void CallMammothOut()
    {
        if (!isDoorOpened || isMammothCalled) return;
        isMammothCalled = true;

        if (callMammothButton != null)
            callMammothButton.SetActive(false);

        if (mammothLegacyAnimation != null)
        {
            if (!string.IsNullOrEmpty(mammothWalkClipName) && mammothLegacyAnimation.GetClip(mammothWalkClipName) != null)
                mammothLegacyAnimation.CrossFade(mammothWalkClipName, 0.25f);
            else
                mammothLegacyAnimation.Play();
        }

        if (mammothWalkScript != null)
            mammothWalkScript.enabled = true;
    }

    private void CalculateAlignedTransform(Pose wallPose, out Vector3 alignedPos, out Quaternion alignedRot)
    {
        float yOffset = 0f;
        if (snapToDetectedFloor && TryGetFloorY(out float floorY))
        {
            yOffset = floorY - wallPose.position.y;
        }

        alignedPos = wallPose.position + new Vector3(0f, yOffset, 0f);

        Vector3 wallNormal = wallPose.up;
        wallNormal.y = 0f;
        if (wallNormal.sqrMagnitude > 0.001f)
        {
            Vector3 forwardDir = flipFacingDirection ? -wallNormal.normalized : wallNormal.normalized;
            alignedRot = Quaternion.LookRotation(forwardDir, Vector3.up);
        }
        else
        {
            alignedRot = Quaternion.identity;
        }
    }

    private bool TryGetFloorY(out float lowestFloorY)
    {
        lowestFloorY = float.MaxValue;
        bool foundFloor = false;

        if (planeManager == null || Camera.main == null) return false;
        float cameraY = Camera.main.transform.position.y;

        foreach (ARPlane plane in planeManager.trackables)
        {
            if (plane.alignment == PlaneAlignment.HorizontalUp && plane.transform.position.y < cameraY)
            {
                if (plane.transform.position.y < lowestFloorY)
                {
                    lowestFloorY = plane.transform.position.y;
                    foundFloor = true;
                }
            }
        }
        return foundFloor;
    }
}