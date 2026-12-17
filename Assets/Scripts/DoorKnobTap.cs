using UnityEngine;
using UnityEngine.InputSystem;

public class DoorKnobTap : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Drag the Door script (on the door frame/hinge) here")]
    public DoorScript.Door doorScript;

    [Header("Optional Settings")]
    [Tooltip("Maximum distance in meters the user can tap the door knob from")]
    public float maxTapDistance = 5f;

    void Update()
    {
        // Handle touch tap or mouse click
        if (Pointer.current != null && Pointer.current.press.wasPressedThisFrame)
        {
            Vector2 touchPosition = Pointer.current.position.ReadValue();
            TryTapDoorKnob(touchPosition);
        }
    }

    void TryTapDoorKnob(Vector2 screenPos)
    {
        Camera mainCam = Camera.main;
        if (mainCam == null || doorScript == null) return;

        Ray ray = mainCam.ScreenPointToRay(screenPos);
        RaycastHit hit;

        if (Physics.Raycast(ray, out hit, maxTapDistance))
        {
            // Check if the tapped object is this door knob or a child of the door
            if (hit.transform == transform || hit.transform.IsChildOf(doorScript.transform) || hit.transform.GetComponentInParent<DoorScript.Door>() == doorScript)
            {
                // Toggle the door open/close animation and play sound
                doorScript.OpenDoor();
            }
        }
    }
}
