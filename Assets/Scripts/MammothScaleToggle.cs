using UnityEngine;
using UnityEngine.UI;

/// <summary>Switches the mammoth between its authored size and a compact size.</summary>
public sealed class MammothScaleToggle : MonoBehaviour
{
    [SerializeField] private Transform mammoth;
    [SerializeField] private Button zoomOutButton;
    [SerializeField] private Button zoomInButton;
    [SerializeField, Range(0.05f, 0.8f)] private float compactScaleMultiplier = 0.2f;

    private Vector3 originalLocalScale;
    private bool isCompact;

    private void Awake()
    {
        if (mammoth != null)
            originalLocalScale = mammoth.localScale;

        if (zoomOutButton != null)
            zoomOutButton.onClick.AddListener(ZoomOut);
        if (zoomInButton != null)
            zoomInButton.onClick.AddListener(ZoomIn);

        SetCompact(false);
    }

    private void OnDestroy()
    {
        if (zoomOutButton != null)
            zoomOutButton.onClick.RemoveListener(ZoomOut);
        if (zoomInButton != null)
            zoomInButton.onClick.RemoveListener(ZoomIn);
    }

    public void ZoomOut() => SetCompact(true);
    public void ZoomIn() => SetCompact(false);

    private void SetCompact(bool compact)
    {
        if (mammoth == null)
            return;

        isCompact = compact;
        mammoth.localScale = originalLocalScale * (isCompact ? compactScaleMultiplier : 1f);

        if (zoomOutButton != null)
            zoomOutButton.gameObject.SetActive(!isCompact);
        if (zoomInButton != null)
            zoomInButton.gameObject.SetActive(isCompact);
    }
}
