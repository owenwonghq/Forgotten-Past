using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DoorScript
{
    [RequireComponent(typeof(AudioSource))]
    public class Door : MonoBehaviour 
    {
        public bool open;
        public float smooth = 1.0f;
        float DoorOpenAngle = -90.0f;
        float DoorCloseAngle = 0.0f;
        public AudioSource asource;
        public AudioClip openDoor, closeDoor;

        void Start() 
        {
            asource = GetComponent<AudioSource>();
            if (asource == null)
            {
                asource = gameObject.AddComponent<AudioSource>();
            }
        }
        
        void Update() 
        {
            if (open)
            {
                var target = Quaternion.Euler(0, DoorOpenAngle, 0);
                transform.localRotation = Quaternion.Slerp(transform.localRotation, target, Time.deltaTime * 5 * smooth);
            }
            else
            {
                var target1 = Quaternion.Euler(0, DoorCloseAngle, 0);
                transform.localRotation = Quaternion.Slerp(transform.localRotation, target1, Time.deltaTime * 5 * smooth);
            }  
        }

        // Automatically detects taps/clicks on this door (requires a Collider on this GameObject or child)
        void OnMouseDown()
        {
            // PortalSequenceManager also handles AR taps on the knob. Guard this
            // fallback click so the same tap cannot open and immediately close the door.
            if (!open)
                OpenDoor();
        }

        public void OpenDoor()
        {
            open = !open;
            
            if (asource != null)
            {
                asource.clip = open ? openDoor : closeDoor;
                asource.Play();
            }

            // NOTE: Removed the premature page switch here so the user stays on Page 5 
            // to watch the mammoth wander until the Call/Sound button is pressed.
        }
    }
}
