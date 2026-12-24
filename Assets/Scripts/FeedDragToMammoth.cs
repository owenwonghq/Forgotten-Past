using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Long-presses the Feed button to pick up its grass icon and drag it to the mammoth.</summary>
public sealed class FeedDragToMammoth : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
{
    [SerializeField] private MammothInteractionController mammothInteraction;
    [SerializeField, Min(0.15f)] private float holdDuration = 0.45f;
    [SerializeField, Min(24f)] private float draggedFoodSize = 88f;

    private Canvas rootCanvas;
    private Image feedImage;
    private RectTransform draggedFood;
    private Coroutine holdCoroutine;
    private int activePointerId = int.MinValue;
    private bool pointerHeld;
    private bool dragActive;
    private Vector2 latestPointerPosition;

    private void Awake()
    {
        rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;
        feedImage = GetComponent<Image>();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (rootCanvas == null || feedImage == null || mammothInteraction == null)
            return;

        if (pointerHeld)
            return;

        pointerHeld = true;
        dragActive = false;
        activePointerId = eventData.pointerId;
        latestPointerPosition = eventData.position;
        holdCoroutine = StartCoroutine(WaitForLongPress());
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointerId)
            return;

        latestPointerPosition = eventData.position;
        if (dragActive)
            MoveDraggedFood(latestPointerPosition);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointerId)
            return;

        pointerHeld = false;
        if (holdCoroutine != null)
        {
            StopCoroutine(holdCoroutine);
            holdCoroutine = null;
        }

        if (dragActive)
        {
            if (mammothInteraction.IsScreenPointOverMammoth(eventData.position))
                mammothInteraction.FeedMammoth();

            Destroy(draggedFood.gameObject);
            draggedFood = null;
        }

        dragActive = false;
        activePointerId = int.MinValue;
    }

    private IEnumerator WaitForLongPress()
    {
        yield return new WaitForSecondsRealtime(holdDuration);
        holdCoroutine = null;
        if (!pointerHeld)
            yield break;

        CreateDraggedFood(latestPointerPosition);
        dragActive = draggedFood != null;
    }

    private void CreateDraggedFood(Vector2 pointerPosition)
    {
        GameObject foodObject = new GameObject("Dragged Mammoth Food", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        foodObject.transform.SetParent(rootCanvas.transform, false);

        Image foodImage = foodObject.GetComponent<Image>();
        foodImage.sprite = feedImage.sprite;
        foodImage.preserveAspect = true;
        foodImage.raycastTarget = false;

        draggedFood = foodObject.GetComponent<RectTransform>();
        draggedFood.sizeDelta = new Vector2(draggedFoodSize, draggedFoodSize);
        draggedFood.SetAsLastSibling();
        MoveDraggedFood(pointerPosition);
    }

    private void MoveDraggedFood(Vector2 screenPosition)
    {
        if (draggedFood == null)
            return;

        RectTransform canvasRect = rootCanvas.transform as RectTransform;
        Camera eventCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPosition, eventCamera, out Vector2 localPoint))
            draggedFood.localPosition = localPoint;
    }
}
