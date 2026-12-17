using UnityEngine;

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

    [Header("Wandering in Portal World")]
    public bool wanderBeforeCalled = true;
    public float wanderRadius = 3f;
    public float wanderTimer = 3f;
    private float wanderCountdown;
    private Vector3 targetPosition;

    [Header("Animation Clip Names")]
    public string walkClipName = "Mammoth|Mammoth-Move-Fwd";
    public string idleClipName = "Mammoth|A - Mammoth-Idle";

    private Animation anim;
    private float initialSide;
    private bool hasCrossed = false;
    private bool hasStopped = false;
    private bool isCalled = false;

    void Start()
    {
        anim = GetComponent<Animation>();
        // Initialize target to mammoth's current position to avoid a jump at start
        targetPosition = transform.position;
        wanderCountdown = wanderTimer;

        if (anim != null)
        {
            if (anim[idleClipName] != null)
            {
                anim[idleClipName].wrapMode = WrapMode.Loop;
                anim.Play(idleClipName);
            }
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

        if (!isCalled)
        {
            if (wanderBeforeCalled || (doorScript != null && doorScript.open))
                WanderInPortalWorld();
            return;
        }

        if (doorScript != null && !doorScript.open) return;
        if (hasStopped) return;

        transform.Translate(Vector3.forward * walkSpeed * Time.deltaTime);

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
            anim?.CrossFade(idleClipName, 0.3f);
            
            UIPageManager pageManager = Object.FindFirstObjectByType<UIPageManager>();
            if (pageManager != null) pageManager.ShowPage(6);
        }
    }

    public void CallMammoth()
    {
        if (doorScript != null && !doorScript.open) return;

        if (portalWindow != null)
        {
            Vector3 lookDir = portalWindow.position - transform.position;
            lookDir.y = 0;
            if (lookDir != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookDir);
        }

        isCalled = true;
        hasStopped = false;
        anim?.CrossFade(walkClipName, 0.3f);
    }

    void WanderInPortalWorld()
    {
        Vector3 center = portalWorldCenterTransform != null ? portalWorldCenterTransform.position : transform.position;

        wanderCountdown -= Time.deltaTime;
        if (wanderCountdown <= 0f || Vector3.Distance(transform.position, targetPosition) < 0.5f)
        {
            Vector2 randomCircle = Random.insideUnitCircle * wanderRadius;
            targetPosition = center + new Vector3(randomCircle.x, 0, randomCircle.y);
            wanderCountdown = Random.value * 3f + 2f;
        }

        Vector3 direction = (targetPosition - transform.position);
        direction.y = 0;

        if (direction.sqrMagnitude > 0.05f)
        {
            Quaternion lookRot = Quaternion.LookRotation(direction.normalized);
            transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, Time.deltaTime * 5f);
            transform.position = Vector3.MoveTowards(transform.position, new Vector3(targetPosition.x, transform.position.y, targetPosition.z), (walkSpeed * 0.5f) * Time.deltaTime);

            if (anim != null && anim[walkClipName] != null && !anim.IsPlaying(walkClipName))
                anim.CrossFade(walkClipName, 0.3f);
        }
        else
        {
            if (anim != null && anim[idleClipName] != null && !anim.IsPlaying(idleClipName))
                anim.CrossFade(idleClipName, 0.3f);
        }

        // Enforce boundary relative to the center transform
        Vector3 offsetFromCenter = transform.position - center;
        offsetFromCenter.y = 0;
        if (offsetFromCenter.magnitude > wanderRadius)
        {
            transform.position = center + offsetFromCenter.normalized * wanderRadius;
        }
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
