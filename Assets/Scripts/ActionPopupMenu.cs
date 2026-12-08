using System.Collections;
using UnityEngine;

public class ActionPopupMenu : MonoBehaviour
{
    [Tooltip("Drag Interaction_Popup_Tray here")]
    public RectTransform popupPanel;
    public CanvasGroup popupCanvasGroup;

    [Header("Pop-Up Animation")]
    public float animationDuration = 0.2f;
    public AnimationCurve popCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private bool isOpen = false;
    private Coroutine animRoutine;

    void Start()
    {
        if (popupPanel != null)
        {
            popupPanel.localScale = Vector3.zero;
            popupPanel.gameObject.SetActive(false);
        }
        if (popupCanvasGroup != null)
        {
            popupCanvasGroup.alpha = 0f;
            popupCanvasGroup.blocksRaycasts = false;
        }
    }

    /// <summary>
    /// Wire this to your bottom Emoji / Action button's OnClick() event.
    /// </summary>
    public void TogglePopup()
    {
        SetPopupState(!isOpen);
    }

    public void ClosePopup()
    {
        if (isOpen) SetPopupState(false);
    }

    private void SetPopupState(bool open)
    {
        isOpen = open;
        if (animRoutine != null) StopCoroutine(animRoutine);
        animRoutine = StartCoroutine(AnimatePopup(open));
    }

    private IEnumerator AnimatePopup(bool opening)
    {
        if (opening && popupPanel != null)
            popupPanel.gameObject.SetActive(true);

        float elapsed = 0f;
        Vector3 startScale = popupPanel.localScale;
        Vector3 targetScale = opening ? Vector3.one : Vector3.zero;

        float startAlpha = popupCanvasGroup != null ? popupCanvasGroup.alpha : (opening ? 0f : 1f);
        float targetAlpha = opening ? 1f : 0f;

        while (elapsed < animationDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = popCurve.Evaluate(Mathf.Clamp01(elapsed / animationDuration));

            if (popupPanel != null)
                popupPanel.localScale = Vector3.LerpUnclamped(startScale, targetScale, t);

            if (popupCanvasGroup != null)
                popupCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, t);

            yield return null;
        }

        if (popupPanel != null)
        {
            popupPanel.localScale = targetScale;
            if (!opening) popupPanel.gameObject.SetActive(false);
        }

        if (popupCanvasGroup != null)
        {
            popupCanvasGroup.alpha = targetAlpha;
            popupCanvasGroup.blocksRaycasts = opening;
        }
    }
}