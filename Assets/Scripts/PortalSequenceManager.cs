using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.Rendering;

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

    [Header("UI Flow Integration")]
    [Tooltip("Page index used to scan for a wall and preview the portal before placement")]
    public int portalPlacementPageIndex = 4;

    [Tooltip("Page index to switch to after placing the portal (e.g., 5 for door view)")]
    public int portalPlacedPageIndex = 5;

    [Tooltip("Page index to switch to after mammoth arrives in the room (e.g., 6 for interaction page)")]
    public int finalInteractionPageIndex = 6;

    [Header("2. Mammoth Animation References")]
    [Tooltip("Drag realistic_mammoth_3d_model here")]
    public Animation mammothLegacyAnimation;

    [Tooltip("Exact clip name for the mammoth standing inside the portal (e.g. Idle)")]
    public string mammothIdleClipName = "Idle";

    [Tooltip("Exact clip name for the mammoth walking out of the portal (e.g. Walk)")]
    public string mammothWalkClipName = "Walk";

    [Tooltip("Drag realistic_mammoth_3d_model here to link PortalMammothWalk")]
    public PortalMammothWalk mammothWalkScript;

    [Header("Spinosaurus Portal Setup")]
    public PortalSpinosaurusWalk spinosaurusWalkScript;
    public Renderer portalHabitatRenderer;
    public Material mammothEnvironmentMaterial;
    public Material spinosaurusHabitatMaterial;
    public AudioClip spinosaurusCallClip;
    [Header("Animal Name Labels")]
    [SerializeField] private UnityEngine.UI.Image[] animalNameLabels = new UnityEngine.UI.Image[2];
    [SerializeField] private Sprite mammothNameSprite;
    [SerializeField] private Sprite spinosaurusNameSprite;

    [Header("Mammoth Call Audio")]
    [Tooltip("Played from the Sound button before the mammoth begins walking out")]
    public AudioClip mammothCallClip;
    [Range(0f, 1f)] public float listenCallVolume = 1f;
    [Header("Door Placement Audio")]
    [Tooltip("Played when the wooden portal door is successfully placed")]
    public AudioClip doorPlacementClip;
    [Range(0f, 1f)] public float doorPlacementVolume = 0.5f;
    [Tooltip("Brief pause after the call ends before the mammoth starts moving")]
    public float pauseAfterCall = 0.35f;

    [Header("Snowfall in the Real Room")]
    [SerializeField] private GameObject snowfallPrefab;
    [SerializeField] private Material snowfallMaterial;
    [SerializeField] private Vector3 snowfallLocalOffset = new Vector3(0f, 3f, 0.45f);
    [SerializeField, Min(0f)] private float snowfallRate = 65f;
    [SerializeField, Min(0.005f)] private float snowfallParticleSize = 0.1f;
    [SerializeField, Min(0f)] private float snowfallGravity = 0.04f;
    private ParticleSystem snowfallInstance;
    private Material runtimeSnowMaterial;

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
    private bool isMammothCallPlaying = false;
    private bool isListenActionPlaying = false;
    private bool hasWallHit = false;
    private Pose latestWallPose;
    private UnityEngine.UI.Button uiButtonComponent;
    private AudioSource mammothCallAudioSource;
    private bool spinosaurusSelected;

    void Awake()
    {
        raycastManager = GetComponent<ARRaycastManager>();
        anchorManager = GetComponent<ARAnchorManager>();
        planeManager = GetComponent<ARPlaneManager>();

        mammothCallAudioSource = GetComponent<AudioSource>();
        if (mammothCallAudioSource == null)
            mammothCallAudioSource = gameObject.AddComponent<AudioSource>();
        mammothCallAudioSource.playOnAwake = false;
        mammothCallAudioSource.spatialBlend = 0f;

        if (spawnButton != null)
        {
            uiButtonComponent = spawnButton.GetComponent<UnityEngine.UI.Button>();
            // Keep the placement action above the translucent instruction art.
            spawnButton.transform.SetAsLastSibling();
        }
    }

    void Start()
    {
        if (doorController != null)
            doorController.open = false;

        if (mammothLegacyAnimation != null)
        {
            mammothLegacyAnimation.playAutomatically = false;
            mammothLegacyAnimation.Stop();
        }
        
        // Ensure the wandering script is disabled until the door opens
        if (mammothWalkScript != null)
            mammothWalkScript.enabled = false;

        if (portalRoot != null) portalRoot.gameObject.SetActive(false);
        if (doorGhostPreview != null) doorGhostPreview.gameObject.SetActive(false);
        if (callMammothButton != null)
        {
            callMammothButton.SetActive(false);
            UnityEngine.UI.Button callButton = callMammothButton.GetComponent<UnityEngine.UI.Button>();
            if (callButton != null) callButton.interactable = true;
        }
        ConfigureSelectedAnimal();
    }

    void Update()
    {
        if (Camera.main == null) return;

        if (!isPortalSpawned)
        {
            if (IsPortalPlacementPageActive())
                UpdateGhostPreview();
            else
            {
                hasWallHit = false;
                if (doorGhostPreview != null && doorGhostPreview.gameObject.activeSelf)
                    doorGhostPreview.gameObject.SetActive(false);
            }
            return;
        }

        // Door.OnMouseDown can open the wooden door before this manager receives
        // the same AR tap. Synchronize state so the selected animal is revealed
        // even when the player taps the door panel instead of its knob.
        if (!isDoorOpened && doorController != null && doorController.open)
        {
            OpenDoorAndIdleMammoth();
            return;
        }

        if (!isDoorOpened && Pointer.current != null && Pointer.current.press.wasPressedThisFrame)
        {
            Vector2 screenPos = Pointer.current.position.ReadValue();
            Ray ray = Camera.main.ScreenPointToRay(screenPos);
            RaycastHit[] doorHits = Physics.RaycastAll(ray, 25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < doorHits.Length; i++)
            {
                Transform hitTransform = doorHits[i].transform;
                bool hitKnob = knobTransform != null &&
                               (hitTransform == knobTransform || hitTransform.IsChildOf(knobTransform));
                bool hitDoor = doorController != null &&
                               (hitTransform == doorController.transform || hitTransform.IsChildOf(doorController.transform));
                if (hitKnob || hitDoor)
                {
                    OpenDoorAndIdleMammoth();
                    break;
                }
            }
        }
    }

    private void UpdateGhostPreview()
    {
        if (raycastManager == null) return;

        Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        hasWallHit = false;

        // ARKit can take longer to classify a wall as Vertical. Raycast against
        // infinite tracked plane extents too, then use the hit pose as a fallback
        // for walls that are still reported as NotAxisAligned.
        TrackableType wallRaycastTypes = TrackableType.PlaneWithinPolygon | TrackableType.PlaneWithinInfinity;
        if (raycastManager.Raycast(screenCenter, hits, wallRaycastTypes))
        {
            foreach (var hit in hits)
            {
                bool isVerticalPlane = hit.trackable is ARPlane plane && plane.alignment == PlaneAlignment.Vertical;
                bool poseFacesSideways = Mathf.Abs(hit.pose.up.y) < 0.5f;
                if (isVerticalPlane || poseFacesSideways)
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

    public async void SpawnPortalOnWall()
    {
        // Ignore stale button events outside the dedicated wall-placement page.
        if (!IsPortalPlacementPageActive()) return;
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

        // Re-stage only the selected animal at the back of the newly placed portal.
        if (spinosaurusSelected)
            spinosaurusWalkScript?.PrepareForPortalPlacement();
        else
            mammothWalkScript?.PrepareForPortalPlacement();

        portalRoot.gameObject.SetActive(true);
        isPortalSpawned = true;

        if (mammothCallAudioSource != null && doorPlacementClip != null)
            mammothCallAudioSource.PlayOneShot(doorPlacementClip, doorPlacementVolume);

        UIPageManager pageManager = Object.FindFirstObjectByType<UIPageManager>();
        if (pageManager != null)
        {
            pageManager.ShowPage(portalPlacedPageIndex);
        }
    }

    private bool IsPortalPlacementPageActive()
    {
        UIPageManager pageManager = Object.FindFirstObjectByType<UIPageManager>();
        return pageManager == null || pageManager.IsPageActive(portalPlacementPageIndex);
    }

    public void SetSelectedAnimal(bool selectSpinosaurus)
    {
        ResetPortalSession();
        spinosaurusSelected = selectSpinosaurus;
        ConfigureSelectedAnimal();
    }

    /// <summary>Stop portal actors/audio and clear the placed portal when leaving the experience.</summary>
    public void ExitPortalExperience()
    {
        ResetPortalSession();
    }

    private void ResetPortalSession()
    {
        if (mammothWalkScript != null) mammothWalkScript.ResetForNewPortal();
        if (spinosaurusWalkScript != null) spinosaurusWalkScript.ResetForNewPortal();

        if (currentAnchor != null)
        {
            if (portalRoot != null && portalRoot.parent == currentAnchor.transform)
                portalRoot.SetParent(null, true);
            Destroy(currentAnchor.gameObject);
            currentAnchor = null;
        }

        // Restore the placement control when the player returns to the map and
        // selects either animal again.
        if (spawnButton != null)
            spawnButton.SetActive(true);

        if (portalRoot != null) portalRoot.gameObject.SetActive(false);
        if (doorGhostPreview != null) doorGhostPreview.gameObject.SetActive(false);
        if (doorController != null)
        {
            doorController.open = false;
            doorController.transform.localRotation = Quaternion.identity;
        }
        if (callMammothButton != null)
        {
            callMammothButton.SetActive(false);
            UnityEngine.UI.Button callButton = callMammothButton.GetComponent<UnityEngine.UI.Button>();
            if (callButton != null) callButton.interactable = true;
        }
        if (mammothCallAudioSource != null) mammothCallAudioSource.Stop();
        if (snowfallInstance != null)
        {
            Destroy(snowfallInstance.gameObject);
            snowfallInstance = null;
        }

        isPortalSpawned = false;
        isDoorOpened = false;
        isMammothCalled = false;
        isMammothCallPlaying = false;
        isListenActionPlaying = false;
        hasWallHit = false;
    }

    private void ConfigureSelectedAnimal()
    {
        Sprite selectedNameSprite = spinosaurusSelected ? spinosaurusNameSprite : mammothNameSprite;
        if (selectedNameSprite != null && animalNameLabels != null)
            for (int i = 0; i < animalNameLabels.Length; i++)
                if (animalNameLabels[i] != null) animalNameLabels[i].sprite = selectedNameSprite;

        if (mammothWalkScript != null)
        {
            mammothWalkScript.enabled = false;
            mammothWalkScript.gameObject.SetActive(!spinosaurusSelected);
        }
        if (spinosaurusWalkScript != null)
        {
            spinosaurusWalkScript.enabled = false;
            spinosaurusWalkScript.gameObject.SetActive(spinosaurusSelected);
            spinosaurusWalkScript.SetPortalActorVisible(spinosaurusSelected && isDoorOpened);
        }
        if (portalHabitatRenderer != null)
        {
            Material habitat = spinosaurusSelected ? spinosaurusHabitatMaterial : mammothEnvironmentMaterial;
            if (habitat != null) portalHabitatRenderer.sharedMaterial = habitat;
        }
    }

    private void OpenDoorAndIdleMammoth()
    {
        isDoorOpened = true;

        if (doorController != null && !doorController.open)
        {
            doorController.OpenDoor();
        }

        // --- THE FIX: Enable wandering logic as soon as the door opens ---
        if (spinosaurusSelected)
        {
            if (spinosaurusWalkScript != null)
            {
                spinosaurusWalkScript.SetPortalActorVisible(true);
                spinosaurusWalkScript.enabled = true;
            }
        }
        else if (mammothWalkScript != null)
        {
            mammothWalkScript.enabled = true;
        }

        if (!spinosaurusSelected) StartSnowfallEffect();

        if (callMammothButton != null)
        {
            // This button is shared by both animals. Restore it for every newly
            // opened portal session in case a previous call disabled it.
            UnityEngine.UI.Button callButton = callMammothButton.GetComponent<UnityEngine.UI.Button>();
            if (callButton != null) callButton.interactable = true;
            callMammothButton.SetActive(true);
            // Keep the call control above the placed-page hint artwork so it can receive taps.
            callMammothButton.transform.SetAsLastSibling();
        }
    }

    private void StartSnowfallEffect()
    {
        if (snowfallInstance != null || snowfallPrefab == null || portalRoot == null)
            return;

        Vector3 spawnPosition = portalRoot.TransformPoint(snowfallLocalOffset);
        GameObject effect = Instantiate(snowfallPrefab, spawnPosition, portalRoot.rotation, portalRoot);
        effect.name = "Doorway Snowfall";
        effect.transform.localScale = Vector3.one;
        snowfallInstance = effect.GetComponent<ParticleSystem>();
        if (snowfallInstance == null)
        {
            Debug.LogWarning("The assigned snowfall prefab has no ParticleSystem on its root object.", effect);
            Destroy(effect);
            return;
        }

        ParticleSystem.MainModule main = snowfallInstance.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startLifetime = 3.5f;
        main.startSpeed = 0.1f;
        main.startSize = snowfallParticleSize;
        main.gravityModifier = snowfallGravity;

        ParticleSystem.EmissionModule emission = snowfallInstance.emission;
        emission.rateOverTime = snowfallRate;

        ParticleSystem.ShapeModule shape = snowfallInstance.shape;
        shape.scale = new Vector3(4.5f, 0.1f, 3.5f);

        ParticleSystemRenderer particleRenderer = effect.GetComponent<ParticleSystemRenderer>();
        Shader urpParticleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (particleRenderer != null && snowfallMaterial != null)
        {
            particleRenderer.sharedMaterial = snowfallMaterial;
        }
        else if (particleRenderer != null && urpParticleShader != null)
        {
            particleRenderer.maxParticleSize = 0.045f;
            particleRenderer.lengthScale = 1f;
            particleRenderer.velocityScale = 0f;
            Texture particleTexture = particleRenderer.sharedMaterial != null
                ? particleRenderer.sharedMaterial.mainTexture
                : null;
            runtimeSnowMaterial = new Material(urpParticleShader);
            runtimeSnowMaterial.name = "Runtime Snowfall URP Material";
            runtimeSnowMaterial.SetTexture("_BaseMap", particleTexture);
            runtimeSnowMaterial.SetColor("_BaseColor", Color.white);
            runtimeSnowMaterial.SetFloat("_Surface", 1f);
            runtimeSnowMaterial.SetFloat("_Blend", 0f);
            runtimeSnowMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            runtimeSnowMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            runtimeSnowMaterial.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            runtimeSnowMaterial.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            runtimeSnowMaterial.SetFloat("_ZWrite", 0f);
            runtimeSnowMaterial.renderQueue = 3000;
            runtimeSnowMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            particleRenderer.sharedMaterial = runtimeSnowMaterial;
        }
        else if (urpParticleShader == null)
            Debug.LogWarning("URP particle shader was not found; snowfall may not render in this project.", this);

        snowfallInstance.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        snowfallInstance.Play(true);
    }

    private void OnDestroy()
    {
        if (runtimeSnowMaterial != null)
            Destroy(runtimeSnowMaterial);
    }

    public void CallMammothOut()
    {
        if (!isDoorOpened || isMammothCalled || isMammothCallPlaying) return;
        isMammothCalled = true;
        isMammothCallPlaying = true;

        if (callMammothButton != null)
        {
            UnityEngine.UI.Button button = callMammothButton.GetComponent<UnityEngine.UI.Button>();
            if (button != null) button.interactable = false;
        }

        StartCoroutine(PlayCallThenWalk());
    }

    private IEnumerator PlayCallThenWalk()
    {
        AudioClip selectedCall = spinosaurusSelected ? spinosaurusCallClip : mammothCallClip;
        if (mammothCallAudioSource != null && selectedCall != null)
        {
            mammothCallAudioSource.Stop();
            mammothCallAudioSource.clip = selectedCall;
            mammothCallAudioSource.Play();
            yield return new WaitForSeconds(selectedCall.length);
        }
        else if (selectedCall == null)
        {
            Debug.LogWarning("The selected animal call clip is not assigned.", this);
        }

        if (pauseAfterCall > 0f)
            yield return new WaitForSeconds(pauseAfterCall);

        if (callMammothButton != null)
            callMammothButton.SetActive(false);

        // The call has finished; only now start the mammoth's walk out animation.
        if (spinosaurusSelected)
        {
            if (spinosaurusWalkScript != null)
            {
                spinosaurusWalkScript.enabled = true;
                spinosaurusWalkScript.BeginApproach();
            }
        }
        else if (mammothWalkScript != null)
        {
            mammothWalkScript.enabled = true;
            mammothWalkScript.CallMammoth();
        }

        isMammothCallPlaying = false;
    }

    /// <summary>Replays the mammoth call and matching one-shot animation from the interaction page.</summary>
    public void ListenToMammoth()
    {
        if (!isMammothCalled || !isDoorOpened || isListenActionPlaying)
            return;
        if (spinosaurusSelected)
        {
            if (spinosaurusWalkScript == null) return;
            StartCoroutine(PlaySelectedListenAction());
            return;
        }
        if (mammothWalkScript == null) return;
        StartCoroutine(PlayListenAction());
    }

    private IEnumerator PlaySelectedListenAction()
    {
        isListenActionPlaying = true;
        float animationLength = 0f;
        AudioClip selectedCall = spinosaurusCallClip;
        SpinosaurusInteractionController interaction = FindFirstObjectByType<SpinosaurusInteractionController>();
        bool handledByInteraction = interaction != null && interaction.PlayListenReaction(out animationLength);
        if (!handledByInteraction && spinosaurusWalkScript != null)
        {
            animationLength = spinosaurusWalkScript.PlayReactionSequence(new[] { "angry_movement1" })
                ? spinosaurusWalkScript.GetReactionDuration("angry_movement1") : 0f;
        }
        if (!handledByInteraction && mammothCallAudioSource != null && selectedCall != null)
            mammothCallAudioSource.PlayOneShot(selectedCall, listenCallVolume);
        float audioLength = selectedCall != null ? selectedCall.length : 0f;
        yield return new WaitForSeconds(Mathf.Max(animationLength, audioLength));
        isListenActionPlaying = false;
    }

    private IEnumerator PlayListenAction()
    {
        isListenActionPlaying = true;
        float animationLength = mammothWalkScript.PlayListenCallAnimation();

        if (mammothCallAudioSource != null && mammothCallClip != null)
            mammothCallAudioSource.PlayOneShot(mammothCallClip, listenCallVolume);
        else
            Debug.LogWarning("Listen was clicked, but the mammoth call audio clip or AudioSource is missing.", this);

        float audioLength = mammothCallClip != null ? mammothCallClip.length : 0f;
        yield return new WaitForSeconds(Mathf.Max(animationLength, audioLength));

        mammothWalkScript.FinishListenCallAnimation();
        isListenActionPlaying = false;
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
