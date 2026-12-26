using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>Plays a gentle, action-specific click sound for every UI Button in this scene.</summary>
public sealed class ButtonClickSound : MonoBehaviour
{
    [Header("Soft UI sound variants")]
    [SerializeField] private AudioClip navigationClick;
    [SerializeField] private AudioClip discoveryClick;
    [SerializeField] private AudioClip interactionClick;
    [SerializeField] private AudioClip zoomClick;
    [SerializeField, Range(0f, 1f)] private float volume = 0.45f;

    [Header("Important buttons")]
    [SerializeField] private Button landingCtaButton;
    [SerializeField] private Button meetCreatureButton;
    [SerializeField] private Button portalPlaceButton;
    [SerializeField] private Button[] scanPortalButtons;
    [SerializeField] private Button zoomOutButton;
    [SerializeField] private Button zoomInButton;

    private AudioSource audioSource;
    private readonly Dictionary<Button, UnityAction> hookedButtons = new Dictionary<Button, UnityAction>();

    private void Awake()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        audioSource.volume = 1f;

        Hook(landingCtaButton, navigationClick);
        Hook(meetCreatureButton, interactionClick);
        Hook(portalPlaceButton, discoveryClick);
        Hook(zoomOutButton, zoomClick);
        Hook(zoomInButton, zoomClick);
        if (scanPortalButtons != null)
        {
            foreach (Button button in scanPortalButtons)
                Hook(button, discoveryClick);
        }
    }

    private void Start()
    {
        Button[] buttons = Resources.FindObjectsOfTypeAll<Button>();
        foreach (Button button in buttons)
        {
            if (button == null || button.gameObject.scene != gameObject.scene)
                continue;

            Hook(button, GetClipFor(button));
        }
    }

    private void Hook(Button button, AudioClip clip)
    {
        if (button == null || hookedButtons.ContainsKey(button))
            return;

        UnityAction callback = () => PlayClip(clip);
        button.onClick.AddListener(callback);
        hookedButtons.Add(button, callback);
    }

    /// <summary>Allows runtime-created UI buttons to use the same soft click sound mapping.</summary>
    public void RegisterButton(Button button)
    {
        if (button == null) return;
        Hook(button, GetClipFor(button));
    }

    private AudioClip GetClipFor(Button button)
    {
        string buttonName = button.name.ToLowerInvariant();
        if (buttonName.Contains("zoom")) return zoomClick;
        if (buttonName.Contains("scan") || buttonName.Contains("portal")) return discoveryClick;
        if (buttonName.Contains("meet") || buttonName.Contains("feed") || buttonName.Contains("reaction") || buttonName.Contains("listen") || buttonName.Contains("sound")) return interactionClick;
        return navigationClick;
    }

    private void PlayClip(AudioClip clip)
    {
        if (clip != null)
        {
            if (audioSource == null)
                audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.PlayOneShot(clip, volume);
        }
    }

    private void OnDestroy()
    {
        foreach (KeyValuePair<Button, UnityAction> pair in hookedButtons)
        {
            if (pair.Key != null)
                pair.Key.onClick.RemoveListener(pair.Value);
        }
    }
}
