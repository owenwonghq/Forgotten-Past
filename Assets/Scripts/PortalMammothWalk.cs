using UnityEngine;
using UnityEngine.UI;
using System.Collections;

public class PortalMammothWalk : MonoBehaviour
{
    [Header("Portal & Door Reference")]
    [Tooltip("Drag your Portal Window object here")]
    public Transform portalWindow;
    [Tooltip("Drag your Door GameObject / Door script here")]
    public DoorScript.Door doorScript;
    [Tooltip("The environment center for wandering. Drag your Sphere/Environment here.")]
    public Transform portalWorldCenterTransform;

    [Header("Movement Settings")]
    public float walkSpeed = 0.8f;
    public float stopDistance = 1.5f;
    [SerializeField, Min(10f)] private float callTurnSpeed = 55f;

    [Header("Wandering in Portal World")]
    public bool wanderBeforeCalled = true;
    [Tooltip("Distance behind the portal where the mammoth waits until called.")]
    [Min(1f)] public float portalStartDistance = 6.2f;
    public float wanderRadius = 3f;
    public float wanderTimer = 3f;
    private float wanderCountdown;
    private Vector3 targetPosition;

    [Header("Wandering After Exiting the Portal")]
    [Min(0.2f)] public float roomWanderRadius = 1.5f;
    [Min(0.05f)] public float roomWanderSpeed = 0.18f;
    [Min(0.1f)] public float roomWanderPauseMin = 0.5f;
    [Min(0.1f)] public float roomWanderPauseMax = 1.2f;
    [Header("Straight walk after exiting")]
    [SerializeField, Min(0f)] private float straightWalkDistance = 1.4f;
    [SerializeField, Min(0.1f)] private float straightWalkSpeed = 0.6f;
    [SerializeField, Min(0f)] private float pauseAfterStraightWalk = 1f;
    [Min(0.05f)] public float obstacleProbeRadius = 0.3f;
    [Min(0.1f)] public float obstacleProbeHeight = 0.65f;
    [Tooltip("Extra distance kept from scanned room surfaces.")]
    [Min(0f)] public float obstacleClearance = 0.2f;
    [Tooltip("Layers used for real room meshes and scene colliders.")]
    public LayerMask obstacleLayers = Physics.DefaultRaycastLayers;

    [Header("Animation Clip Names")]
    public string walkClipName = "Mammoth|Mammoth-Move-Fwd";
    public string idleClipName = "Mammoth|A - Mammoth-Idle";
    [Tooltip("One-shot call animation used by the Listen interaction")]
    public string listenCallClipName = "Mammoth|Mammoth_new_Call";

    [Header("Arrival Hint")]
    [Tooltip("Existing Try to tap it UI image shown after the mammoth arrives")]
    public Image arrivalTapHint;
    [Min(1)] public int arrivalHintFlashCount = 3;
    [Min(0.05f)] public float arrivalHintFlashHalfPeriod = 0.25f;

    private Animation anim;
    private float initialSide;
    private bool hasCrossed = false;
    private bool hasStopped = false;
    private bool isCalled = false;
    private bool hasArrived = false;
    private bool isPerformingInteractionAction = false;
    private bool movementPaused;
    [Header("Walking Audio")]
    [SerializeField] private AudioClip walkingAudio;
    [SerializeField, Range(0f, 1f)] private float walkingVolume = 0.85f;
    [SerializeField] private float walkingPitch = 0.9f;
    private AudioSource walkingAudioSource;
    private Vector3 roomWanderCenter;
    private Vector3 roomTargetPosition;
    private float roomSide;
    private float roomTargetRetryAt;
    private float portalFloorLocalY;
    private bool portalDoorWasOpened;
    private bool hasPortalWanderTarget;
    private bool isTurningToDoor;
    private bool straightWalkAfterExit;
    public Image comingCloserHintImage;

    void Start()
    {
        anim = GetComponent<Animation>();
        if (anim == null)
            anim = GetComponentInChildren<Animation>(true);

        walkingAudioSource = GetComponent<AudioSource>();
        if (walkingAudioSource == null)
            walkingAudioSource = gameObject.AddComponent<AudioSource>();
        walkingAudioSource.playOnAwake = false;
        walkingAudioSource.loop = true;
        walkingAudioSource.spatialBlend = 1f;
        walkingAudioSource.minDistance = 1f;
        walkingAudioSource.maxDistance = 12f;
        walkingAudioSource.rolloffMode = AudioRolloffMode.Logarithmic;
        walkingAudioSource.pitch = walkingPitch;
        walkingAudioSource.volume = walkingVolume;
        walkingAudioSource.clip = walkingAudio;

        // Initialize target to mammoth's current position to avoid a jump at start
        targetPosition = transform.position;
        wanderCountdown = wanderTimer;

        if (anim != null)
        {
            if (anim[walkClipName] != null)
                anim[walkClipName].wrapMode = WrapMode.Loop;

            if (anim[idleClipName] != null)
            {
                anim[idleClipName].wrapMode = WrapMode.Loop;
                anim.Play(idleClipName);
            }
            else
                Debug.LogWarning($"Mammoth idle clip '{idleClipName}' was not found on {anim.name}.", this);

            if (anim[walkClipName] == null)
                Debug.LogWarning($"Mammoth walk clip '{walkClipName}' was not found on {anim.name}.", this);
        }
        else
            Debug.LogWarning("No legacy Animation component was found on the mammoth or its children.", this);

        if (portalWindow != null && portalWindow.parent != null)
        {
            Transform portalRoot = portalWindow.parent;
            Vector3 localPosition = portalRoot.InverseTransformPoint(transform.position);
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                    bounds.Encapsulate(renderers[i].bounds);
                float worldFeetOffset = transform.position.y - bounds.min.y;
                localPosition.y += worldFeetOffset / Mathf.Max(0.0001f, portalRoot.lossyScale.y);
            }

            localPosition.z = portalStartDistance;
            transform.position = portalRoot.TransformPoint(localPosition);
            portalFloorLocalY = localPosition.y;
            targetPosition = transform.position;
        }

        if (portalWindow != null)
        {
            float startZ = portalWindow.InverseTransformPoint(transform.position).z;
            initialSide = startZ >= 0f ? 1f : -1f;
        }
    }

    void Update()
    {
        if (portalWindow == null) return;

        if (hasArrived)
        {
            WanderAfterExiting();
            return;
        }

        if (!isCalled)
        {
            bool doorIsOpen = doorScript == null || doorScript.open;
            if (wanderBeforeCalled && doorIsOpen)
            {
                if (!portalDoorWasOpened)
                {
                    portalDoorWasOpened = true;
                    wanderCountdown = 0f;
                    hasPortalWanderTarget = false;
                }
                WanderInPortalWorld();
            }
            else
            {
                SetWalkingAudio(false);
                anim?.CrossFade(idleClipName, 0.25f);
                KeepFeetOnPortalFloor();
            }
            return;
        }

        if (doorScript != null && !doorScript.open)
        {
            SetWalkingAudio(false);
            return;
        }
        if (isTurningToDoor)
        {
            SetWalkingAudio(false);
            KeepFeetOnPortalFloor();
            return;
        }
        if (hasStopped) return;

        SetWalkingAudio(true);
        SetWalkAnimationSpeed(walkSpeed);
        transform.Translate(Vector3.forward * walkSpeed * Time.deltaTime);
        KeepFeetOnPortalFloor();

        float currentZ = portalWindow.InverseTransformPoint(transform.position).z;
        float currentSide = currentZ >= 0f ? 1f : -1f;

        if (!hasCrossed && currentSide != initialSide)
        {
            SetLayerRecursively(gameObject, LayerMask.NameToLayer("Default"));
            hasCrossed = true;
        }

        if (hasCrossed && Mathf.Abs(currentZ) >= stopDistance)
        {
            hasStopped = true;
            hasArrived = true;
            roomSide = currentSide;
            roomWanderCenter = transform.position;
            Vector3 forward = transform.forward;
            forward.y = 0f;
            roomTargetPosition = transform.position + (forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward) * straightWalkDistance;
            roomTargetPosition.y = transform.position.y;
            straightWalkAfterExit = straightWalkDistance > 0.01f;
            wanderCountdown = straightWalkAfterExit ? 0f : pauseAfterStraightWalk;
            SetComingCloserHint(false);
            anim?.CrossFade(idleClipName, 0.3f);
            SetWalkingAudio(false);
            
            UIPageManager pageManager = Object.FindFirstObjectByType<UIPageManager>();
            if (pageManager != null) pageManager.ShowPage(6);
            if (arrivalTapHint != null)
                StartCoroutine(FlashArrivalHint());
        }
    }

    private void WanderAfterExiting()
    {
        if (isPerformingInteractionAction)
        {
            SetWalkingAudio(false);
            return;
        }

        // Freeze only autonomous locomotion. Keep the Animator and interaction
        // controller running so feeding, listening and reactions still work.
        if (movementPaused)
        {
            SetWalkingAudio(false);
            anim?.CrossFade(idleClipName, 0.2f);
            return;
        }

        // Continue a short, straight path after crossing the portal, then pause
        // once before resuming obstacle-aware wandering around the scanned room.
        if (straightWalkAfterExit)
        {
            Vector3 straightDirection = roomTargetPosition - transform.position;
            straightDirection.y = 0f;
            if (straightDirection.sqrMagnitude <= 0.04f || IsRoomPathBlocked(roomTargetPosition))
            {
                straightWalkAfterExit = false;
                roomWanderCenter = transform.position;
                wanderCountdown = pauseAfterStraightWalk;
                anim?.CrossFade(idleClipName, 0.3f);
                SetWalkingAudio(false);
                return;
            }

            SetWalkingAudio(true);
            SetWalkAnimationSpeed(straightWalkSpeed);
            transform.position = Vector3.MoveTowards(transform.position, roomTargetPosition, straightWalkSpeed * Time.deltaTime);
            transform.rotation = Quaternion.LookRotation(straightDirection.normalized, Vector3.up);
            KeepFeetOnPortalFloor();
            if (anim != null && anim[walkClipName] != null && !anim.IsPlaying(walkClipName))
                anim.CrossFade(walkClipName, 0.3f);
            if (Vector3.Distance(transform.position, roomTargetPosition) < 0.15f)
            {
                straightWalkAfterExit = false;
                roomWanderCenter = transform.position;
                wanderCountdown = pauseAfterStraightWalk;
                anim?.CrossFade(idleClipName, 0.3f);
                SetWalkingAudio(false);
            }
            return;
        }

        wanderCountdown -= Time.deltaTime;
        if (wanderCountdown <= 0f || (Time.time >= roomTargetRetryAt && Vector3.Distance(transform.position, roomTargetPosition) < 0.25f))
        {
            bool foundTarget = false;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                Vector2 offset = Random.insideUnitCircle * roomWanderRadius;
                Vector3 candidate = roomWanderCenter + new Vector3(offset.x, 0f, offset.y);
                candidate.y = transform.position.y;
                float candidateSide = portalWindow.InverseTransformPoint(candidate).z;

                if (candidateSide * roomSide < 0.35f || IsRoomPathBlocked(candidate))
                    continue;

                roomTargetPosition = candidate;
                foundTarget = true;
                break;
            }

            wanderCountdown = Random.Range(roomWanderPauseMin, roomWanderPauseMax);
            if (!foundTarget)
            {
                // AR mesh colliders can temporarily mark the doorway or the mammoth's
                // current spot as occupied. Retry quickly instead of idling for seconds.
                wanderCountdown = 0.35f;
                anim?.CrossFade(idleClipName, 0.3f);
                SetWalkingAudio(false);
                return;
            }
        }

        Vector3 direction = roomTargetPosition - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.04f)
        {
            anim?.CrossFade(idleClipName, 0.3f);
            SetWalkingAudio(false);
            return;
        }

        if (IsRoomPathBlocked(roomTargetPosition))
        {
            wanderCountdown = 0f;
            roomTargetRetryAt = Time.time + 0.35f;
            anim?.CrossFade(idleClipName, 0.2f);
            SetWalkingAudio(false);
            return;
        }

        SetWalkingAudio(true);
        SetWalkAnimationSpeed(roomWanderSpeed);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction.normalized), Time.deltaTime * 2.5f);
        transform.position = Vector3.MoveTowards(transform.position, roomTargetPosition, roomWanderSpeed * Time.deltaTime);
        if (anim != null && anim[walkClipName] != null && !anim.IsPlaying(walkClipName))
            anim.CrossFade(walkClipName, 0.3f);
    }

    private bool IsRoomPathBlocked(Vector3 target)
    {
        Vector3 flatDirection = target - transform.position;
        flatDirection.y = 0f;
        if (flatDirection.sqrMagnitude < 0.0025f)
            return false;

        // Probe along the mammoth's body at two heights. ARMeshManager's hidden MeshColliders
        // represent scanned room geometry; ordinary scene colliders are checked as well.
        Vector3 start = transform.position + Vector3.up * obstacleProbeHeight;
        Vector3 end = target + Vector3.up * obstacleProbeHeight;
        Vector3 toTarget = end - start;
        float distance = toTarget.magnitude;
        if (distance <= 0.05f)
            return false;

        Vector3 direction = toTarget / distance;
        float probeDistance = distance + obstacleClearance;
        for (int heightStep = 0; heightStep < 2; heightStep++)
        {
            Vector3 probeStart = start + Vector3.up * (heightStep * 0.55f);
            RaycastHit[] hits = Physics.SphereCastAll(probeStart, obstacleProbeRadius, direction, probeDistance, obstacleLayers, QueryTriggerInteraction.Ignore);
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null || hit.collider.transform == transform || hit.collider.transform.IsChildOf(transform))
                    continue;
                // Ignore only contact at the cast origin. This lets the mammoth leave a
                // slightly noisy scanned mesh surface while still checking the route ahead.
                if (hit.distance <= obstacleProbeRadius * 0.5f)
                    continue;
                return true;
            }
        }
        return false;
    }

    private IEnumerator FlashArrivalHint()
    {
        arrivalTapHint.gameObject.SetActive(true);
        Color color = arrivalTapHint.color;

        for (int i = 0; i < arrivalHintFlashCount; i++)
        {
            color.a = 1f;
            arrivalTapHint.color = color;
            yield return new WaitForSecondsRealtime(arrivalHintFlashHalfPeriod);

            color.a = 0f;
            arrivalTapHint.color = color;
            yield return new WaitForSecondsRealtime(arrivalHintFlashHalfPeriod);
        }

        color.a = 1f;
        arrivalTapHint.color = color;
        arrivalTapHint.gameObject.SetActive(false);
    }
    public void CallMammoth()
    {
        if (doorScript != null && !doorScript.open) return;
        if (isCalled) return;

        isCalled = true;
        hasStopped = false;
        hasPortalWanderTarget = false;
        isTurningToDoor = true;
        SetComingCloserHint(false);
        SetWalkingAudio(false);
        anim?.CrossFade(idleClipName, 0.3f);
        StartCoroutine(TurnToDoorThenApproach());
    }

    private IEnumerator TurnToDoorThenApproach()
    {
        while (portalWindow != null)
        {
            Vector3 lookDirection = portalWindow.position - transform.position;
            lookDirection.y = 0f;
            if (lookDirection.sqrMagnitude < 0.001f)
                break;

            Quaternion targetRotation = Quaternion.LookRotation(lookDirection.normalized);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, callTurnSpeed * Time.deltaTime);
            if (Quaternion.Angle(transform.rotation, targetRotation) < 2f)
                break;
            yield return null;
        }

        isTurningToDoor = false;
        SetComingCloserHint(true);
        SetWalkingAudio(true);
        anim?.CrossFade(walkClipName, 0.45f);
    }

    public void SetComingCloserHint(bool visible)
    {
        if (comingCloserHintImage == null)
        {
            Debug.LogWarning("The existing coming-notify image is not assigned on PortalMammothWalk.", this);
            return;
        }

        comingCloserHintImage.gameObject.SetActive(visible);
    }

    public float PlayListenCallAnimation()
    {
        return PlayInteractionAnimation(listenCallClipName);
    }

    public float PlayInteractionAnimation(string clipName)
    {
        return PlayInteractionAnimation(clipName, WrapMode.Once);
    }

    public float PlayLoopingInteractionAnimation(string clipName)
    {
        return PlayInteractionAnimation(clipName, WrapMode.Loop);
    }

    private float PlayInteractionAnimation(string clipName, WrapMode wrapMode)
    {
        if (anim == null)
        {
            Debug.LogWarning("Cannot play the mammoth interaction animation because no Animation component was found.", this);
            return 0f;
        }

        AnimationState actionState = anim[clipName];
        if (actionState == null)
        {
            Debug.LogWarning($"Mammoth interaction clip '{clipName}' was not found on {anim.name}.", this);
            return 0f;
        }

        isPerformingInteractionAction = true;
        SetWalkingAudio(false);
        actionState.wrapMode = wrapMode;
        anim.CrossFade(clipName, 0.2f, PlayMode.StopSameLayer);
        return actionState.length;
    }

    public void FinishListenCallAnimation()
    {
        FinishInteractionAnimation();
    }

    public void FinishInteractionAnimation()
    {
        isPerformingInteractionAction = false;
        if (anim != null && anim[idleClipName] != null)
            anim.CrossFade(idleClipName, 0.25f);
    }

    private void SetWalkingAudio(bool shouldPlay)
    {
        if (walkingAudioSource == null || walkingAudio == null)
            return;

        if (shouldPlay)
        {
            if (!walkingAudioSource.isPlaying)
                walkingAudioSource.Play();
        }
        else if (walkingAudioSource.isPlaying)
            walkingAudioSource.Stop();
    }

    private void SetWalkAnimationSpeed(float movementSpeed)
    {
        if (anim == null || anim[walkClipName] == null)
            return;

        // Keep the gait cadence close to the slower world-space movement speed.
        anim[walkClipName].speed = Mathf.Clamp(movementSpeed / 0.8f, 0.25f, 1f);
    }

    public bool HasArrived => hasArrived;
    public bool IsMovementPaused => movementPaused;

    public void SetMovementPaused(bool paused)
    {
        movementPaused = paused;
        if (paused && hasArrived && !isPerformingInteractionAction)
        {
            SetWalkingAudio(false);
            anim?.CrossFade(idleClipName, 0.2f);
        }
        else if (!paused && hasArrived && !isPerformingInteractionAction)
        {
            wanderCountdown = Mathf.Max(wanderCountdown, 0.35f);
        }
    }

    public void ResetForNewPortal()
    {
        StopAllCoroutines();
        hasCrossed = false;
        hasStopped = false;
        isCalled = false;
        hasArrived = false;
        isPerformingInteractionAction = false;
        movementPaused = false;
        isTurningToDoor = false;
        portalDoorWasOpened = false;
        hasPortalWanderTarget = false;
        straightWalkAfterExit = false;
        SetWalkingAudio(false);
        SetComingCloserHint(false);
        if (arrivalTapHint != null) arrivalTapHint.gameObject.SetActive(false);
        if (anim != null && anim[idleClipName] != null) anim.CrossFade(idleClipName, 0.2f);
    }

    public void PrepareForPortalPlacement()
    {
        if (portalWindow == null || portalWindow.parent == null) return;
        movementPaused = false;
        Transform root = portalWindow.parent;
        Vector3 localPosition = root.InverseTransformPoint(transform.position);
        localPosition.z = portalStartDistance;
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            float feetOffset = transform.position.y - bounds.min.y;
            localPosition.y += feetOffset / Mathf.Max(0.0001f, root.lossyScale.y);
        }
        transform.position = root.TransformPoint(localPosition);
        portalFloorLocalY = localPosition.y;
        targetPosition = transform.position;
        wanderCountdown = wanderTimer;
        if (anim != null && anim[idleClipName] != null) anim.Play(idleClipName);
        if (portalWindow != null)
            initialSide = portalWindow.InverseTransformPoint(transform.position).z >= 0f ? 1f : -1f;
    }

    void WanderInPortalWorld()
    {
        Transform portalRoot = portalWindow.parent;
        if (portalRoot == null)
            return;

        if (hasPortalWanderTarget && Vector3.Distance(transform.position, targetPosition) < 0.4f)
        {
            hasPortalWanderTarget = false;
            wanderCountdown = Random.Range(0.2f, 0.55f);
            anim?.CrossFade(idleClipName, 0.3f);
            SetWalkingAudio(false);
            return;
        }

        if (!hasPortalWanderTarget)
        {
            wanderCountdown -= Time.deltaTime;
            if (wanderCountdown > 0f)
            {
                anim?.CrossFade(idleClipName, 0.3f);
                SetWalkingAudio(false);
                return;
            }

            Vector3 currentLocal = portalRoot.InverseTransformPoint(transform.position);
            bool foundFarTarget = false;
            for (int attempt = 0; attempt < 32; attempt++)
            {
                Vector3 candidateLocal = new Vector3(
                    Random.Range(-1.45f, 1.45f),
                    portalFloorLocalY,
                    Random.Range(4.55f, portalStartDistance + 0.35f));
                Vector3 candidate = portalRoot.TransformPoint(candidateLocal);
                Vector3 flatOffset = candidate - transform.position;
                flatOffset.y = 0f;
                if (flatOffset.magnitude < 1.4f)
                    continue;
                if (Vector3.Dot(transform.forward, flatOffset.normalized) < -0.15f)
                    continue;

                targetPosition = candidate;
                hasPortalWanderTarget = true;
                foundFarTarget = true;
                break;
            }

            if (!foundFarTarget)
            {
                // A clear cross-scene waypoint prevents the mammoth from repeatedly
                // selecting a point beside its feet and turning without travelling.
                float side = currentLocal.x >= 0f ? -1.35f : 1.35f;
                targetPosition = portalRoot.TransformPoint(new Vector3(side, portalFloorLocalY,
                    Mathf.Clamp(currentLocal.z + 0.8f, 4.55f, portalStartDistance + 0.35f)));
                hasPortalWanderTarget = true;
            }
        }

        Vector3 direction = (targetPosition - transform.position);
        direction.y = 0;

        if (direction.sqrMagnitude > 0.05f)
        {
            SetWalkingAudio(true);
            SetWalkAnimationSpeed(walkSpeed * 0.5f);
            Quaternion lookRot = Quaternion.LookRotation(direction.normalized);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, lookRot, 80f * Time.deltaTime);
            transform.position = Vector3.MoveTowards(transform.position, new Vector3(targetPosition.x, transform.position.y, targetPosition.z), (walkSpeed * 0.5f) * Time.deltaTime);

            if (anim != null && anim[walkClipName] != null && !anim.IsPlaying(walkClipName))
                anim.CrossFade(walkClipName, 0.3f);
        }
        else
        {
            SetWalkingAudio(false);
            if (anim != null && anim[idleClipName] != null && !anim.IsPlaying(idleClipName))
                anim.CrossFade(idleClipName, 0.3f);
        }
    }

    private void KeepFeetOnPortalFloor()
    {
        if (portalWindow == null || portalWindow.parent == null)
            return;

        Vector3 localPosition = portalWindow.parent.InverseTransformPoint(transform.position);
        localPosition.y = portalFloorLocalY;
        transform.position = portalWindow.parent.TransformPoint(localPosition);
    }

    void SetLayerRecursively(GameObject obj, int newLayer)
    {
        obj.layer = newLayer;
        foreach (Transform child in obj.transform)
            SetLayerRecursively(child.gameObject, newLayer);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Vector3 center = portalWorldCenterTransform != null ? portalWorldCenterTransform.position : transform.position;
        Gizmos.DrawWireSphere(center, wanderRadius);
    }
}
