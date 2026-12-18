using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// End-of-game ("game closing") credits: scrolls creditsText up the screen, holds, fades to
// black, then loads the main menu. Played after the final exam's goodbye conversation, or when
// the player skips the final. Separate from Credits.unity, which is reached from the main menu.
// Builds its own Canvas at runtime if content/text aren't wired.
public class ClosingCredits : MonoBehaviour
{
    public const string SceneName = "Closing Credits";

    [Header("Content")]
    public TextAsset creditsText;
    [Tooltip("Optional font; TMP's default font is used if empty.")]
    public TMP_FontAsset font;
    public float fontSize = 42f;

    [Header("Timing")]
    [Tooltip("Scroll speed in canvas units per second.")]
    public float scrollSpeed = 80f;
    [Tooltip("Speed multiplier while a mouse button, key, touch or gamepad button is held.")]
    public float fastForwardMultiplier = 5f;
    public float startDelay = 1f;
    public float endHold = 2f;
    public float fadeDuration = 1.5f;
    public string menuScene = "Main";

    [Header("Audio")]
    public FMODUnity.EventReference music;

    [Header("Optional wiring")]
    public RectTransform content;
    public TMP_Text text;
    public CanvasGroup fader;

    private RectTransform _viewport;

    private void Start()
    {
        if (content == null || text == null) BuildUI();
        if (creditsText != null) text.text = creditsText.text;

        if (!music.IsNull && FMODAudioManager.Instance != null)
            FMODAudioManager.Instance.PlayMusic(music);

        StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        Canvas.ForceUpdateCanvases();
        text.ForceMeshUpdate();
        float textHeight = text.preferredHeight;
        content.sizeDelta = new Vector2(content.sizeDelta.x, textHeight);

        float viewHeight = _viewport != null ? _viewport.rect.height
                         : ((RectTransform)content.parent).rect.height;

        // Content is anchored to the bottom of the screen with its pivot at the top:
        // y = 0 puts the first line just below the screen; y = view + text scrolls it all off the top.
        float y = 0f;
        float endY = viewHeight + textHeight;
        content.anchoredPosition = new Vector2(0f, y);

        if (fader != null) yield return Fade(1f, 0f);
        yield return new WaitForSeconds(startDelay);

        while (y < endY)
        {
            float speed = scrollSpeed * (IsHeld() ? fastForwardMultiplier : 1f);
            y += speed * Time.deltaTime;
            content.anchoredPosition = new Vector2(0f, y);
            yield return null;
        }

        yield return new WaitForSeconds(endHold);
        if (fader != null) yield return Fade(0f, 1f);
        LocationRouter.Go(menuScene);
    }

    private static bool IsHeld()
    {
        if (Mouse.current != null && Mouse.current.leftButton.isPressed) return true;
        if (Keyboard.current != null && Keyboard.current.anyKey.isPressed) return true;
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed) return true;
        if (Gamepad.current != null && Gamepad.current.buttonSouth.isPressed) return true;
        return false;
    }

    private IEnumerator Fade(float from, float to)
    {
        float t = 0f;
        while (t < fadeDuration)
        {
            t += Time.deltaTime;
            fader.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(t / fadeDuration));
            yield return null;
        }
        fader.alpha = to;
    }

    private void BuildUI()
    {
        var canvasGO = new GameObject("Credits Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1f;
        _viewport = (RectTransform)canvasGO.transform;

        var bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(canvasGO.transform, false);
        Stretch((RectTransform)bg.transform);
        bg.GetComponent<Image>().color = Color.black;

        var contentGO = new GameObject("Content", typeof(RectTransform));
        contentGO.transform.SetParent(canvasGO.transform, false);
        content = (RectTransform)contentGO.transform;
        content.anchorMin = new Vector2(0.5f, 0f);
        content.anchorMax = new Vector2(0.5f, 0f);
        content.pivot     = new Vector2(0.5f, 1f);
        content.sizeDelta = new Vector2(1400f, 100f);

        var textGO = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textGO.transform.SetParent(content, false);
        Stretch((RectTransform)textGO.transform);
        var tmp = textGO.GetComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.fontSize  = fontSize;
        tmp.color     = Color.white;
        tmp.alignment = TextAlignmentOptions.Top;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;
        text = tmp;

        var fadeGO = new GameObject("Fader", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        fadeGO.transform.SetParent(canvasGO.transform, false);
        Stretch((RectTransform)fadeGO.transform);
        fadeGO.GetComponent<Image>().color = Color.black;
        fader = fadeGO.GetComponent<CanvasGroup>();
        fader.alpha = 1f;
        fader.blocksRaycasts = false;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
