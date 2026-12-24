using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Plays the Landing page intro: logo, three fading lines, then the CTA.</summary>
public sealed class LandingSequence : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI[] messages = new TextMeshProUGUI[3];
    [SerializeField] private Button continueButton;
    [SerializeField] private AudioClip backgroundMusicClip;
    [SerializeField, Range(0f, 1f)] private float backgroundMusicVolume = 0.4f;
    [SerializeField, Min(0f)] private float logoLeadIn = 1.4f;
    [SerializeField, Min(0f)] private float fadeInDuration = 0.75f;
    [SerializeField, Min(0f)] private float messageHoldDuration = 2.5f;
    [SerializeField, Min(0f)] private float fadeOutDuration = 0.65f;
    [SerializeField, Min(0f)] private float ctaFadeInDuration = 0.6f;

    private CanvasGroup ctaCanvasGroup;
    private AudioSource musicSource;

    private void Awake()
    {
        if (backgroundMusicClip != null)
        {
            musicSource = gameObject.AddComponent<AudioSource>();
            musicSource.clip = backgroundMusicClip;
            musicSource.loop = true;
            musicSource.playOnAwake = false;
            musicSource.spatialBlend = 0f;
            musicSource.volume = backgroundMusicVolume;
        }

        if (messages != null)
        {
            foreach (TextMeshProUGUI message in messages)
            {
                if (message == null) continue;
                message.alpha = 0f;
                message.gameObject.SetActive(false);
            }
        }

        if (continueButton != null)
        {
            ctaCanvasGroup = continueButton.GetComponent<CanvasGroup>();
            if (ctaCanvasGroup == null)
                ctaCanvasGroup = continueButton.gameObject.AddComponent<CanvasGroup>();

            ctaCanvasGroup.alpha = 0f;
            ctaCanvasGroup.interactable = false;
            ctaCanvasGroup.blocksRaycasts = false;
            continueButton.gameObject.SetActive(false);
        }
    }

    private IEnumerator Start()
    {
        if (musicSource != null)
            musicSource.Play();

        if (logoLeadIn > 0f)
            yield return new WaitForSecondsRealtime(logoLeadIn);

        if (messages != null)
        {
            foreach (TextMeshProUGUI message in messages)
            {
                if (message == null) continue;

                message.gameObject.SetActive(true);
                yield return FadeMessage(message, 0f, 1f, fadeInDuration);
                if (messageHoldDuration > 0f)
                    yield return new WaitForSecondsRealtime(messageHoldDuration);
                yield return FadeMessage(message, 1f, 0f, fadeOutDuration);
                message.gameObject.SetActive(false);
            }
        }

        if (continueButton == null) yield break;

        continueButton.gameObject.SetActive(true);
        yield return FadeCanvasGroup(ctaCanvasGroup, 0f, 1f, ctaFadeInDuration);
        ctaCanvasGroup.interactable = true;
        ctaCanvasGroup.blocksRaycasts = true;
    }

    private void OnDisable()
    {
        if (musicSource != null && musicSource.isPlaying)
            musicSource.Stop();
    }

    private static IEnumerator FadeMessage(TextMeshProUGUI message, float from, float to, float duration)
    {
        if (duration <= 0f)
        {
            message.alpha = to;
            yield break;
        }

        float elapsed = 0f;
        message.alpha = from;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            message.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }
        message.alpha = to;
    }

    private static IEnumerator FadeCanvasGroup(CanvasGroup group, float from, float to, float duration)
    {
        if (group == null) yield break;
        if (duration <= 0f)
        {
            group.alpha = to;
            yield break;
        }

        float elapsed = 0f;
        group.alpha = from;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }
        group.alpha = to;
    }
}

