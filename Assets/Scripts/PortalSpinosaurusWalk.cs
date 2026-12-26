using System.Collections;
using UnityEngine;

/// <summary>Spinosaurus portal staging and relaxed post-exit wandering.</summary>
public sealed class PortalSpinosaurusWalk : MonoBehaviour
{
    [Header("Portal")]
    [SerializeField] private Transform portalWindow;
    [SerializeField] private DoorScript.Door doorScript;
    [SerializeField] private Transform portalRoot;
    [SerializeField] private float portalStartDistance = 7.5f;
    [SerializeField] private float portalWanderX = 1.5f;
    [SerializeField] private float portalWanderZMin = 4.2f;
    [SerializeField] private float portalWanderZMax = 7.2f;

    [Header("Movement")]
    [SerializeField] private float approachSpeed = 0.8f;
    [SerializeField] private float roomWanderSpeed = 0.34f;
    [SerializeField] private float roomWanderRadius = 1.6f;
    [SerializeField] private float stopDistance = 1.5f;
    [SerializeField] private float turnSpeed = 48f;
    [SerializeField] private float pauseMin = 1.1f;
    [SerializeField] private float pauseMax = 2.8f;
    [SerializeField] private float obstacleProbeRadius = 0.48f;
    [SerializeField] private float obstacleProbeHeight = 0.8f;
    [SerializeField] private LayerMask obstacleLayers = Physics.DefaultRaycastLayers;

    [Header("Animation state names")]
    [SerializeField] private string walkState = "walk";
    [SerializeField] private string slowWalkState = "walk_slow";
    [SerializeField] private string idleState = "stand";
    [SerializeField] private string heardCallState = "stand_agressive_growl";
    [SerializeField] private string turnToWalkState = "stand_agressive_to_walkF";
    [SerializeField] private string feedState = "feed_idle1";
    [SerializeField] private string sillyWalkState = "walk_agress_hit_headC";

    [Header("Heavy footsteps")]
    [SerializeField] private AudioClip walkingClip;
    [SerializeField, Range(0f, 1.5f)] private float walkingVolume = 1.25f;
    [SerializeField] private float walkingPitch = 0.86f;
    [SerializeField] private float maxAudioDistance = 20f;

    private Animator animator;
    private AudioSource footsteps;
    private Renderer[] actorRenderers;
    private bool[] originalForceRenderingOff;
    private string currentState;
    private Coroutine interactionRoutine;
    private bool stopSillyRequested, isSillyWalking;
    private bool movementPaused;
    private bool doorWasOpened, callStarted, isTurning, hasCrossed, hasArrived, hasPortalTarget, hasRoomTarget;
    private float portalFloorY, initialPortalSide, pauseTimer, portalPauseTimer, roomSide;
    private Vector3 portalTarget, roomCenter, roomTarget;

    public bool HasArrived => hasArrived;
    public bool IsMovementPaused => movementPaused;

    /// <summary>Pauses autonomous room wandering without disabling interactions or the Animator.</summary>
    public void SetMovementPaused(bool paused)
    {
        movementPaused = paused;
        if (paused && isSillyWalking)
            stopSillyRequested = true;
        if (paused && hasArrived && interactionRoutine == null)
        {
            SetFootsteps(false);
            PlayState(idleState, 0.2f);
        }
        else if (!paused && hasArrived && interactionRoutine == null)
        {
            pauseTimer = Mathf.Max(pauseTimer, 0.35f);
        }
    }

    private void Awake()
    {
        animator = GetComponentInChildren<Animator>(true);
        if (animator != null) animator.applyRootMotion = false;
        actorRenderers = GetComponentsInChildren<Renderer>(true);
        // ResetForNewPortal can run on this initially inactive prefab before Awake.
        // Preserve the original renderer state cached there; recaching after the
        // hide would incorrectly remember every renderer as permanently hidden.
        if (originalForceRenderingOff == null || originalForceRenderingOff.Length != actorRenderers.Length)
        {
            originalForceRenderingOff = new bool[actorRenderers.Length];
            for (int i = 0; i < actorRenderers.Length; i++)
                originalForceRenderingOff[i] = actorRenderers[i] != null && actorRenderers[i].forceRenderingOff;
        }
        footsteps = GetComponent<AudioSource>();
        if (footsteps == null) footsteps = gameObject.AddComponent<AudioSource>();
        footsteps.playOnAwake = false;
        footsteps.loop = true;
        footsteps.spatialBlend = 1f;
        footsteps.rolloffMode = AudioRolloffMode.Logarithmic;
        footsteps.minDistance = 1.2f;
        footsteps.maxDistance = maxAudioDistance;
        footsteps.volume = walkingVolume;
        footsteps.pitch = walkingPitch;
        footsteps.clip = walkingClip;
    }

    /// <summary>Hides the model behind the closed door without disabling its bounds or animator.</summary>
    public void SetPortalActorVisible(bool visible)
    {
        if (actorRenderers == null) actorRenderers = GetComponentsInChildren<Renderer>(true);
        if (originalForceRenderingOff == null)
        {
            originalForceRenderingOff = new bool[actorRenderers.Length];
            for (int i = 0; i < actorRenderers.Length; i++)
                originalForceRenderingOff[i] = actorRenderers[i] != null && actorRenderers[i].forceRenderingOff;
        }

        for (int i = 0; i < actorRenderers.Length; i++)
            if (actorRenderers[i] != null)
                actorRenderers[i].forceRenderingOff = !visible || originalForceRenderingOff[i];
    }

    private void OnEnable()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>(true);
        PlayState(idleState, 0.2f);
    }

    private void Start()
    {
        if (portalWindow == null || portalRoot == null) return;
        Vector3 local = portalRoot.InverseTransformPoint(transform.position);
        local.z = portalStartDistance;
        local.y = 0f;
        transform.position = portalRoot.TransformPoint(local);
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            Vector3 feet = portalRoot.InverseTransformPoint(new Vector3(transform.position.x, bounds.min.y, transform.position.z));
            portalFloorY = -feet.y;
            local = portalRoot.InverseTransformPoint(transform.position);
            local.y = portalFloorY;
            transform.position = portalRoot.TransformPoint(local);
        }
        initialPortalSide = portalWindow.InverseTransformPoint(transform.position).z >= 0f ? 1f : -1f;
        portalPauseTimer = 1f;
    }

    private void Update()
    {
        if (portalWindow == null || portalRoot == null) return;
        if (doorScript != null && !doorScript.open) return;
        if (interactionRoutine != null) return;
        if (!doorWasOpened)
        {
            doorWasOpened = true;
            portalPauseTimer = 0.8f;
            AlignFeet();
        }
        if (hasArrived) { WanderInRoom(); return; }
        if (!callStarted) { WanderBehindDoor(); return; }
        if (isTurning) return;

        SetFootsteps(true);
        SetWalkState(approachSpeed);
        transform.position += transform.forward * approachSpeed * Time.deltaTime;
        AlignFeet();
        float z = portalWindow.InverseTransformPoint(transform.position).z;
        float side = z >= 0f ? 1f : -1f;
        if (!hasCrossed && side != initialPortalSide)
        {
            hasCrossed = true;
            SetLayerRecursively(gameObject, LayerMask.NameToLayer("Default"));
        }
        if (hasCrossed && Mathf.Abs(z) >= stopDistance)
        {
            hasArrived = true;
            roomSide = side;
            roomCenter = roomTarget = transform.position;
            pauseTimer = Random.Range(0.6f, 1.1f);
            SetFootsteps(false);
            PlayState(idleState, 0.35f);
            UIPageManager pages = FindFirstObjectByType<UIPageManager>();
            if (pages != null) pages.ShowPage(6);
        }
    }

    public void BeginApproach()
    {
        if (callStarted || portalWindow == null || (doorScript != null && !doorScript.open)) return;
        callStarted = true;
        isTurning = true;
        hasPortalTarget = false;
        SetFootsteps(false);
        StartCoroutine(HearCallThenWalk());
    }

    public void ResetForNewPortal()
    {
        if (interactionRoutine != null) StopCoroutine(interactionRoutine);
        interactionRoutine = null;
        doorWasOpened = false;
        callStarted = false;
        isTurning = false;
        hasCrossed = false;
        hasArrived = false;
        hasPortalTarget = false;
        hasRoomTarget = false;
        stopSillyRequested = false;
        isSillyWalking = false;
        movementPaused = false;
        pauseTimer = 0f;
        portalPauseTimer = 1f;
        SetFootsteps(false);
        SetPortalActorVisible(false);
        if (animator != null) animator.speed = 1f;
        currentState = null;
        PlayState(idleState, 0.2f);
    }

    public void PrepareForPortalPlacement()
    {
        if (portalRoot == null || portalWindow == null) return;
        movementPaused = false;
        Vector3 local = portalRoot.InverseTransformPoint(transform.position);
        local.z = portalStartDistance;
        local.y = 0f;
        transform.position = portalRoot.TransformPoint(local);
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            Vector3 feet = portalRoot.InverseTransformPoint(new Vector3(transform.position.x, bounds.min.y, transform.position.z));
            portalFloorY = -feet.y;
            local = portalRoot.InverseTransformPoint(transform.position);
            local.y = portalFloorY;
            transform.position = portalRoot.TransformPoint(local);
        }
        initialPortalSide = portalWindow.InverseTransformPoint(transform.position).z >= 0f ? 1f : -1f;
        portalPauseTimer = 1f;
        roomCenter = roomTarget = transform.position;
        SetPortalActorVisible(false);
        PlayState(idleState, 0.2f);
    }

    /// <summary>Play Spinosaurus' feeding animation and briefly pause its wandering.</summary>
    public bool PlayFeedAnimation()
    {
        if (!hasArrived || interactionRoutine != null || animator == null) return false;
        if (!animator.HasState(0, Animator.StringToHash("Base Layer." + feedState)))
        {
            Debug.LogWarning("Spinosaurus feeding animation state not found: " + feedState, this);
            return false;
        }
        interactionRoutine = StartCoroutine(PlayFeedRoutine());
        return true;
    }

    public bool PlayReactionSequence(string[] states, int repeatCount = 1)
    {
        if (!hasArrived || interactionRoutine != null || animator == null || states == null || states.Length == 0) return false;
        for (int i = 0; i < states.Length; i++)
            if (!animator.HasState(0, Animator.StringToHash("Base Layer." + states[i])))
            {
                Debug.LogWarning("Spinosaurus reaction animation state not found: " + states[i], this);
                return false;
            }
        interactionRoutine = StartCoroutine(PlayReactionSequenceRoutine(states, Mathf.Max(1, repeatCount)));
        return true;
    }

    public float GetReactionDuration(string stateName)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return 0.8f;
        AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
        for (int i = 0; i < clips.Length; i++)
            if (clips[i] != null && clips[i].name.IndexOf(stateName, System.StringComparison.OrdinalIgnoreCase) >= 0)
                return Mathf.Max(0.5f, clips[i].length / Mathf.Max(0.1f, animator.speed));
        return 0.8f;
    }

    public bool PlaySillyWalkReaction()
    {
        if (!hasArrived || interactionRoutine != null || animator == null ||
            !animator.HasState(0, Animator.StringToHash("Base Layer." + sillyWalkState))) return false;
        stopSillyRequested = false;
        isSillyWalking = true;
        hasRoomTarget = false;
        interactionRoutine = StartCoroutine(SillyWalkRoutine());
        return true;
    }

    public void StopSillyWalkReaction()
    {
        if (isSillyWalking) stopSillyRequested = true;
    }

    public bool IsScreenPointOverAnimal(Vector2 screenPosition)
    {
        Camera cameraToUse = Camera.main;
        if (cameraToUse == null) return false;
        Ray ray = cameraToUse.ScreenPointToRay(screenPosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Transform hitTransform = hits[i].collider != null ? hits[i].collider.transform : null;
            if (hitTransform == transform || (hitTransform != null && hitTransform.IsChildOf(transform))) return true;
        }
        return false;
    }

    public bool IsScreenPointOverHead(Vector2 screenPosition)
    {
        Camera cameraToUse = Camera.main;
        if (cameraToUse == null) return false;
        Ray ray = cameraToUse.ScreenPointToRay(screenPosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        BoxCollider bodyBox = GetComponent<BoxCollider>();
        Vector3 center = bodyBox != null ? bodyBox.center : Vector3.zero;
        Vector3 halfSize = bodyBox != null ? bodyBox.size * 0.5f : Vector3.one * 0.5f;
        halfSize.x = Mathf.Max(0.001f, halfSize.x);
        halfSize.y = Mathf.Max(0.001f, halfSize.y);
        halfSize.z = Mathf.Max(0.001f, halfSize.z);

        for (int i = 0; i < hits.Length; i++)
        {
            Transform hitTransform = hits[i].collider != null ? hits[i].collider.transform : null;
            if (hitTransform != transform && (hitTransform == null || !hitTransform.IsChildOf(transform))) continue;
            Vector3 localPoint = transform.InverseTransformPoint(hits[i].point) - center;
            Vector3 normalized = new Vector3(localPoint.x / halfSize.x, localPoint.y / halfSize.y, localPoint.z / halfSize.z);
            // The model faces local +Z; the head sits in the upper, forward portion of its body bounds.
            if (normalized.z > 0.08f && normalized.y > -0.25f) return true;
        }
        return false;
    }

    private IEnumerator PlayFeedRoutine()
    {
        hasRoomTarget = false;
        SetFootsteps(false);
        animator.speed = 1f;
        float duration = PlayState(feedState, 0.18f, false);
        yield return new WaitForSeconds(Mathf.Max(0.4f, duration));
        if (hasArrived) PlayState(idleState, 0.2f);
        pauseTimer = Mathf.Max(pauseTimer, 0.5f);
        interactionRoutine = null;
    }

    private IEnumerator PlayReactionSequenceRoutine(string[] states, int repeatCount)
    {
        hasRoomTarget = false;
        SetFootsteps(false);
        animator.speed = 1f;
        for (int repeat = 0; repeat < repeatCount; repeat++)
        {
            for (int i = 0; i < states.Length; i++)
            {
                float duration = PlayStateFromStart(states[i], 0.16f);
                yield return new WaitForSeconds(Mathf.Max(0.25f, duration));
            }
        }
        if (hasArrived) PlayState(idleState, 0.2f);
        pauseTimer = Mathf.Max(pauseTimer, 0.5f);
        interactionRoutine = null;
    }

    private IEnumerator SillyWalkRoutine()
    {
        animator.speed = 1f;
        SetFootsteps(true);
        PlayState(sillyWalkState, 0.15f);
        while (!stopSillyRequested)
        {
            if (!hasRoomTarget || Vector3.Distance(transform.position, roomTarget) < 0.32f || IsBlocked(roomTarget))
            {
                hasRoomTarget = false;
                for (int i = 0; i < 14; i++)
                {
                    Vector2 offset = Random.insideUnitCircle * roomWanderRadius;
                    Vector3 candidate = roomCenter + new Vector3(offset.x, 0f, offset.y);
                    candidate.y = transform.position.y;
                    if (portalWindow != null && portalWindow.InverseTransformPoint(candidate).z * roomSide < 0.25f) continue;
                    if (IsBlocked(candidate)) continue;
                    roomTarget = candidate;
                    hasRoomTarget = true;
                    break;
                }
            }
            if (hasRoomTarget)
            {
                Vector3 direction = roomTarget - transform.position;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction.normalized), 55f * Time.deltaTime);
                    transform.position = Vector3.MoveTowards(transform.position, roomTarget, roomWanderSpeed * Time.deltaTime);
                    AlignFeet();
                }
            }
            yield return null;
        }
        isSillyWalking = false;
        SetFootsteps(false);
        if (hasArrived) PlayState(idleState, 0.2f);
        pauseTimer = Mathf.Max(pauseTimer, 0.5f);
        interactionRoutine = null;
    }

    private float PlayStateFromStart(string state, float fade)
    {
        if (animator == null) return 0.8f;
        int hash = Animator.StringToHash("Base Layer." + state);
        if (!animator.HasState(0, hash)) return 0.8f;
        animator.CrossFadeInFixedTime(hash, fade, 0, 0f);
        currentState = state;
        if (animator.runtimeAnimatorController != null)
            foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
                if (clip != null && clip.name == state) return clip.length;
        return 0.8f;
    }

    private IEnumerator HearCallThenWalk()
    {
        yield return new WaitForSeconds(Mathf.Clamp(PlayState(heardCallState, 0.2f, false), 0.65f, 2.8f));
        yield return new WaitForSeconds(Mathf.Clamp(PlayState(turnToWalkState, 0.16f, false), 0.35f, 1.2f));
        Vector3 direction = portalWindow.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion target = Quaternion.LookRotation(direction.normalized, Vector3.up);
            while (Quaternion.Angle(transform.rotation, target) > 2f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
                yield return null;
            }
        }
        isTurning = false;
        SetWalkState(approachSpeed);
    }

    private void WanderBehindDoor()
    {
        if (!hasPortalTarget)
        {
            portalPauseTimer -= Time.deltaTime;
            if (portalPauseTimer > 0f) { SetFootsteps(false); PlayState(idleState, 0.25f); return; }
            Vector3 here = portalRoot.InverseTransformPoint(transform.position);
            bool found = false;
            for (int i = 0; i < 16; i++)
            {
                Vector3 candidate = portalRoot.TransformPoint(new Vector3(Random.Range(-portalWanderX, portalWanderX), portalFloorY, Random.Range(portalWanderZMin, portalWanderZMax)));
                Vector3 flat = candidate - transform.position; flat.y = 0f;
                if (flat.magnitude < 1.1f || Vector3.Dot(transform.forward, flat.normalized) < -0.3f) continue;
                portalTarget = candidate; hasPortalTarget = found = true; break;
            }
            if (!found) portalTarget = portalRoot.TransformPoint(new Vector3(here.x >= 0f ? -1f : 1f, portalFloorY, Mathf.Clamp(here.z + 0.9f, portalWanderZMin, portalWanderZMax)));
            hasPortalTarget = true;
        }
        Vector3 direction = portalTarget - transform.position; direction.y = 0f;
        if (direction.magnitude < 0.4f)
        {
            hasPortalTarget = false; portalPauseTimer = Random.Range(0.8f, 2f);
            SetFootsteps(false); PlayState(idleState, 0.3f); return;
        }
        float speed = approachSpeed * 0.52f;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction.normalized), 70f * Time.deltaTime);
        transform.position = Vector3.MoveTowards(transform.position, portalTarget, speed * Time.deltaTime);
        AlignFeet(); SetWalkState(speed); SetFootsteps(true);
    }

    private void WanderInRoom()
    {
        if (movementPaused)
        {
            SetFootsteps(false);
            PlayState(idleState, 0.2f);
            return;
        }
        if (pauseTimer > 0f) { pauseTimer -= Time.deltaTime; SetFootsteps(false); PlayState(idleState, 0.3f); return; }
        if (!hasRoomTarget || Vector3.Distance(transform.position, roomTarget) < 0.3f)
        {
            hasRoomTarget = false;
            for (int i = 0; i < 14; i++)
            {
                Vector2 offset = Random.insideUnitCircle * roomWanderRadius;
                Vector3 candidate = roomCenter + new Vector3(offset.x, 0f, offset.y); candidate.y = transform.position.y;
                if (portalWindow.InverseTransformPoint(candidate).z * roomSide < 0.25f || IsBlocked(candidate)) continue;
                roomTarget = candidate; hasRoomTarget = true; break;
            }
            pauseTimer = Random.Range(pauseMin, pauseMax);
            if (!hasRoomTarget) { pauseTimer = 0.45f; SetFootsteps(false); PlayState(idleState, 0.3f); return; }
        }
        if (IsBlocked(roomTarget)) { hasRoomTarget = false; pauseTimer = 0.35f; SetFootsteps(false); PlayState(idleState, 0.25f); return; }
        Vector3 direction = roomTarget - transform.position; direction.y = 0f;
        if (direction.sqrMagnitude < 0.01f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction.normalized), 55f * Time.deltaTime);
        transform.position = Vector3.MoveTowards(transform.position, roomTarget, roomWanderSpeed * Time.deltaTime);
        SetWalkState(roomWanderSpeed); SetFootsteps(true);
    }

    private bool IsBlocked(Vector3 target)
    {
        Vector3 start = transform.position + Vector3.up * obstacleProbeHeight;
        Vector3 end = target + Vector3.up * obstacleProbeHeight;
        Vector3 delta = end - start; float distance = delta.magnitude;
        if (distance < 0.05f) return false;
        foreach (RaycastHit hit in Physics.SphereCastAll(start, obstacleProbeRadius, delta / distance, distance + 0.15f, obstacleLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider == null || hit.collider.transform == transform || hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.distance > obstacleProbeRadius * 0.55f) return true;
        }
        return false;
    }

    private void AlignFeet()
    {
        Vector3 local = portalRoot.InverseTransformPoint(transform.position); local.y = portalFloorY; transform.position = portalRoot.TransformPoint(local);
    }
    private void SetWalkState(float speed)
    {
        float scale = Mathf.Clamp(speed / Mathf.Max(0.01f, approachSpeed), 0.42f, 1f);
        PlayState(scale < 0.75f ? slowWalkState : walkState, 0.22f, true);
        if (animator != null) animator.speed = scale;
    }
    private void PlayState(string state, float fade) { PlayState(state, fade, true); }
    private float PlayState(string state, float fade, bool loop)
    {
        if (animator == null) return 0.8f;
        int hash = Animator.StringToHash("Base Layer." + state);
        if (!animator.HasState(0, hash)) { Debug.LogWarning("Spinosaurus animation state not found: " + state, this); return 0.8f; }
        if (currentState != state)
        {
            animator.CrossFadeInFixedTime(hash, fade, 0);
            currentState = state;
        }
        if (animator.runtimeAnimatorController != null)
            foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips) if (clip != null && clip.name == state) return clip.length;
        return loop ? 2f : 0.8f;
    }
    private void SetFootsteps(bool play)
    {
        if (footsteps == null || walkingClip == null) return;
        if (play && !footsteps.isPlaying) footsteps.Play(); else if (!play && footsteps.isPlaying) footsteps.Stop();
    }
    private void SetLayerRecursively(GameObject target, int layer)
    {
        if (layer < 0) return; target.layer = layer; foreach (Transform child in target.transform) SetLayerRecursively(child.gameObject, layer);
    }
}

