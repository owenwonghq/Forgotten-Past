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
    private Button skipButton;
    private Coroutine introRoutine;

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
            CreateSkipButton();
        }
    }

    private IEnumerator Start()
    {
        introRoutine = StartCoroutine(PlayIntro());
        yield break;
    }

    private IEnumerator PlayIntro()
    {
        if (musicSource != null)
            musicSource.Play();

        if (logoLeadIn > 0f)
            yield return new WaitForSecondsRealtime(logoLeadIn);

        if (messages != null)
        {
            bool skipShown = false;
            foreach (TextMeshProUGUI message in messages)
            {
                if (message == null) continue;

                if (!skipShown)
                {
                    skipShown = true;
                    if (skipButton != null) skipButton.gameObject.SetActive(true);
                }

                message.gameObject.SetActive(true);
                yield return FadeMessage(message, 0f, 1f, fadeInDuration);
                if (messageHoldDuration > 0f)
                    yield return new WaitForSecondsRealtime(messageHoldDuration);
                yield return FadeMessage(message, 1f, 0f, fadeOutDuration);
                message.gameObject.SetActive(false);
            }
        }

        if (skipButton != null) skipButton.gameObject.SetActive(false);
        if (continueButton == null) yield break;

        continueButton.gameObject.SetActive(true);
        yield return FadeCanvasGroup(ctaCanvasGroup, 0f, 1f, ctaFadeInDuration);
        ctaCanvasGroup.interactable = true;
        ctaCanvasGroup.blocksRaycasts = true;
        introRoutine = null;
    }

    private void CreateSkipButton()
    {
        Transform parent = continueButton.transform.parent;
        if (parent == null) return;

        GameObject buttonObject = new GameObject("Skip Intro Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.39f, 0.055f);
        rect.anchorMax = new Vector2(0.61f, 0.105f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.pivot = new Vector2(0.5f, 0.5f);

        Image hitTarget = buttonObject.GetComponent<Image>();
        hitTarget.color = new Color(1f, 1f, 1f, 0.01f);
        hitTarget.raycastTarget = true;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = hitTarget;
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(SkipIntro);

        GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(buttonObject.transform, false);
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;

        TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
        label.text = "Skip";
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Bold;
        label.color = Color.gray;
        label.raycastTarget = false;
        if (messages != null && messages.Length > 0 && messages[0] != null)
        {
            label.font = messages[0].font;
            label.fontSize = Mathf.Clamp(messages[0].fontSize * 0.72f, 22f, 36f);
        }
        else
        {
            label.font = TMP_Settings.defaultFontAsset;
            label.fontSize = 30f;
        }

        skipButton = button;
        skipButton.gameObject.SetActive(false);
    }

    private void SkipIntro()
    {
        if (introRoutine != null)
        {
            StopCoroutine(introRoutine);
            introRoutine = null;
        }

        if (messages != null)
            foreach (TextMeshProUGUI message in messages)
                if (message != null)
                {
                    message.alpha = 0f;
                    message.gameObject.SetActive(false);
                }

        if (skipButton != null) skipButton.gameObject.SetActive(false);
        if (continueButton == null) return;

        continueButton.gameObject.SetActive(true);
        if (ctaCanvasGroup != null)
        {
            ctaCanvasGroup.alpha = 1f;
            ctaCanvasGroup.interactable = true;
            ctaCanvasGroup.blocksRaycasts = true;
        }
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

