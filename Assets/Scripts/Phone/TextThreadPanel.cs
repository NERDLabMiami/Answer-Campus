// TextThreadPanel.cs

using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VNEngine;

public class TextThreadPanel : MonoBehaviour
{
    [Header("Wiring")]
    public Transform contentRoot;           // vertical layout group for bubbles
    public GameObject npcBubblePrefab;      // has Text body
    public GameObject playerBubblePrefab;   // has Text body (right-aligned)
    public Transform quickReplyRoot;        // horizontal/vertical group for reply buttons
    public GameObject quickReplyButtonPrefab; // has Button + Text + optional Image
    public ProfilePicture[] profiles;
    public ScrollRect scrollRect;           // auto-scrolled to the bottom on every render

    [Header("Typing Delay")]
    [SerializeField] private float typingDelaySeconds = 1.2f;
    [SerializeField] private Sprite typingIndicatorSprite; // "..." dots bubble shown while waiting

    [Header("Leaving The Thread")]
    [SerializeField] private float postReplyHoldSeconds = 1f; // time to read the NPC's reply before leaving
    [SerializeField] private float fadeOutSeconds = 0.4f;     // fade the panel out before navigating/advancing

    [Header("Date Dividers")]
    [SerializeField] private float dateDividerFontSize = 20f;
    [SerializeField] private Color dateDividerColor = new Color(1f, 1f, 1f, 0.6f);

    Character current;
    [SerializeField] private GameObject root;         // the panel GameObject
    [SerializeField] private CanvasGroup canvasGroup; // optional, if present
    [HideInInspector] public bool allowReplies = true;

    // Everything instantiated under contentRoot, and which messages it covers. Bubbles are only
    // ever appended, so the scroll content never shrinks and regrows.
    private readonly List<GameObject> _spawned = new List<GameObject>();
    private readonly HashSet<(long time, bool isPlayer, string body)> _shown = new HashSet<(long, bool, string)>();
    private (int week, int day) _lastDate;

    // Set while a reply is playing out. No quick-reply buttons can appear until it finishes.
    private bool _resolvingReply;
    private TypingBubbleHandle _typing;

    // Where an accepted reply is taking the player. Kept until it happens, so closing the phone
    // during the animation still leaves.
    private Action _pendingDeparture;

    public void Show(Character other)
    {
        CancelExchange();
        current = other;
        if (root) root.SetActive(true);
        if (canvasGroup) { canvasGroup.alpha = 1; canvasGroup.interactable = true; canvasGroup.blocksRaycasts = true; }

        ClearBubbles();
        foreach (var m in TextThreads.GetVisibleThread(current))
            ShowMessage(m);
        RenderQuickReplies();
        ScrollToBottom();
    }

    public void Hide()
    {
        if (canvasGroup) { canvasGroup.alpha = 0; canvasGroup.interactable = false; canvasGroup.blocksRaycasts = false; }
        if (root) root.SetActive(false); // OnDisable ends any exchange in progress

        current = default;
        ClearBubbles();
        ClearQuickReplies();
    }

    // Closing the phone, switching tabs and Hide() all end here. Unity drops the coroutine without
    // running its remaining code, so anything it still owed has to be settled now. Both messages of
    // the exchange are already stored; only the animation is lost.
    void OnDisable()
    {
        var departure = _pendingDeparture;
        CancelExchange();
        if (departure != null && gameObject.scene.isLoaded) departure();
    }

    void OnApplicationQuit() => _pendingDeparture = null;

    private void CancelExchange()
    {
        StopAllCoroutines();
        _resolvingReply = false;
        _pendingDeparture = null;
        if (_typing != null && _typing.go) Destroy(_typing.go);
        _typing = null;
    }

    private void ClearBubbles()
    {
        foreach (var go in _spawned)
            if (go) Destroy(go);
        _spawned.Clear();
        _shown.Clear();
        _lastDate = default;
    }

    private static (long, bool, string) KeyOf(TextMessage m) => (m.unixTime, m.isPlayer, m.body);

    private void ShowMessage(TextMessage m)
    {
        AddDateDividerIfNeeded(m);
        _spawned.Add(CreateBubble(m));
        MarkShown(m);
    }

    private void MarkShown(TextMessage m)
    {
        _shown.Add(KeyOf(m));
        TextThreads.MarkRead(current, m);
    }

    // The in-game date wherever the thread moves to a different day, so a backlog reads as a
    // backlog rather than as one odd conversation. Unstamped messages (older saves) get none.
    private void AddDateDividerIfNeeded(TextMessage m)
    {
        var date = (m.weekStamp, m.dayOffset);
        if (m.weekStamp <= 0 || date == _lastDate) return;
        _lastDate = date;

        var go = new GameObject("Date Divider", typeof(RectTransform), typeof(LayoutElement));
        go.transform.SetParent(contentRoot, false);
        go.GetComponent<LayoutElement>().preferredHeight = dateDividerFontSize * 1.5f;

        var label = go.AddComponent<TextMeshProUGUI>();
        var bubble = npcBubblePrefab ? npcBubblePrefab.GetComponent<SpeechBubble>() : null;
        if (bubble != null && bubble.textContainer != null) label.font = bubble.textContainer.font;
        label.text = SemesterHelper.GetDateLabel(m.weekStamp - 1, m.dayOffset);
        label.fontSize = dateDividerFontSize;
        label.color = dateDividerColor;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        _spawned.Add(go);
    }

    private GameObject CreateBubble(TextMessage m)
    {
        var prefab = m.isPlayer ? playerBubblePrefab : npcBubblePrefab;
        var go = Instantiate(prefab, contentRoot);

        if (!m.isPlayer)
        {
            var bubble = go.GetComponent<SpeechBubble>();
            if (bubble != null)
            {
                if (bubble.textContainer != null)
                    bubble.textContainer.text = m.body ?? "";
                SetNpcProfileSprite(bubble);
            }
        }
        else
        {
            var label = go.GetComponentInChildren<TMP_Text>(true);
            if (label) label.text = m.body ?? "";
        }

        return go;
    }

    private void SetNpcProfileSprite(SpeechBubble bubble)
    {
        if (bubble.image == null || profiles == null) return;
        for (int i = 0; i < profiles.Length; i++)
        {
            if (profiles[i].character.Equals(current))
            {
                bubble.image.sprite = profiles[i].pictureSmall;
                bubble.image.enabled = bubble.image.sprite != null;
                break;
            }
        }
    }

    private void ClearQuickReplies()
    {
        if (!quickReplyRoot) return;
        foreach (Transform c in quickReplyRoot) Destroy(c.gameObject);
        quickReplyRoot.gameObject.SetActive(false);
    }

    // Offers the replies of the one message awaiting an answer: always the last visible one.
    private void RenderQuickReplies()
    {
        ClearQuickReplies();
        if (_resolvingReply || !allowReplies) return;

        var visible = TextThreads.GetVisibleThread(current);
        if (visible.Count == 0) return;
        var pending = visible[visible.Count - 1];
        if (!TextThreads.IsAwaitingReply(pending)) return;

        foreach (var qr in pending.quickReplies)
        {
            var qrButton = Instantiate(quickReplyButtonPrefab, quickReplyRoot).GetComponent<QuickReplyButton>();
            if (qrButton == null) continue;
            qrButton.Bind(qr.emoji, () =>
            {
                if (!_resolvingReply) StartCoroutine(PlayReply(pending, qr));
            });
        }
        quickReplyRoot.gameObject.SetActive(true);
    }

    // "advance_day" moves on to next week's morning. "decline" stays in the phone. Any other reply
    // goes to the message's location, if it has one.
    private static Action DepartureFor(TextMessage message, QuickReply qr)
    {
        if (IsSpecialPayload(qr.payload, "advance_day")) return AdvanceToNextMorning;
        if (IsSpecialPayload(qr.payload, "decline")) return null;
        if (message.locationForTimingOnly || string.IsNullOrWhiteSpace(message.location)) return null;
        string scene = message.location;
        return () => HomeCutsceneController.NavigateOut(scene);
    }

    // Ends the visible area at the top of the reply buttons, and makes the content at least that
    // tall so a short thread (bottom-aligned by its layout group) sits just above them.
    private void FitViewport()
    {
        var viewport = scrollRect.viewport;
        if (viewport == null) return;

        bool showingReplies = quickReplyRoot && quickReplyRoot.gameObject.activeSelf;
        float replyHeight = showingReplies ? ((RectTransform)quickReplyRoot).rect.height : 0f;
        viewport.offsetMin = new Vector2(viewport.offsetMin.x, replyHeight);

        var layout = scrollRect.content ? scrollRect.content.GetComponent<LayoutElement>() : null;
        if (layout != null) layout.minHeight = viewport.rect.height;
    }

    private void ScrollToBottom()
    {
        if (scrollRect == null) return;
        FitViewport();
        // ForceUpdateCanvases alone doesn't reliably settle a freshly rebuilt
        // ContentSizeFitter/VerticalLayoutGroup before we read its height, which caused
        // a visible jump-to-top-then-back-down. Force-rebuilding content's own layout
        // first guarantees its size is correct before we set the scroll position.
        if (scrollRect.content != null)
            LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect.content);
        Canvas.ForceUpdateCanvases();
        scrollRect.verticalNormalizedPosition = 0f;
    }

    private class TypingBubbleHandle
    {
        public GameObject go;
        public SpeechBubble bubble;
        public Image messageImage;
        public Sprite originalSprite;
        public RectTransform messageRect;
        public Vector2 originalSizeDelta;
        public LayoutElement layoutElement;
        public float originalPreferredHeight;
    }

    // Instantiates an NPC bubble styled as a compact "..." pill, caching its normal
    // appearance so ResolveTypingIndicator can morph it back in place later instead
    // of destroying it and creating a separate reply bubble.
    private TypingBubbleHandle ShowTypingIndicator()
    {
        var handle = new TypingBubbleHandle { go = Instantiate(npcBubblePrefab, contentRoot) };

        handle.bubble = handle.go.GetComponent<SpeechBubble>();
        if (handle.bubble != null)
        {
            if (handle.bubble.textContainer != null) handle.bubble.textContainer.text = "";
            SetNpcProfileSprite(handle.bubble);
        }

        var messageTransform = handle.go.transform.Find("Message");
        if (messageTransform != null)
        {
            handle.messageImage = messageTransform.GetComponent<Image>();
            if (handle.messageImage != null)
            {
                handle.originalSprite = handle.messageImage.sprite;
                if (typingIndicatorSprite != null) handle.messageImage.sprite = typingIndicatorSprite;
            }

            handle.messageRect = messageTransform.GetComponent<RectTransform>();
            if (handle.messageRect != null)
            {
                handle.originalSizeDelta = handle.messageRect.sizeDelta;
                handle.messageRect.sizeDelta = new Vector2(70, 50);
            }
        }

        handle.layoutElement = handle.go.GetComponent<LayoutElement>();
        if (handle.layoutElement != null)
        {
            handle.originalPreferredHeight = handle.layoutElement.preferredHeight;
            handle.layoutElement.preferredHeight = 100; // the profile picture's height
        }

        return handle;
    }

    private void ResolveTypingIndicator(TypingBubbleHandle handle, string body)
    {
        if (handle.bubble != null && handle.bubble.textContainer != null)
            handle.bubble.textContainer.text = body ?? "";

        if (handle.messageImage != null) handle.messageImage.sprite = handle.originalSprite;
        if (handle.messageRect != null) handle.messageRect.sizeDelta = handle.originalSizeDelta;
        if (handle.layoutElement != null) handle.layoutElement.preferredHeight = handle.originalPreferredHeight;
    }

    private IEnumerator PlayReply(TextMessage repliedTo, QuickReply qr)
    {
        // Store everything before animating any of it (see OnDisable).
        _resolvingReply = true;
        _pendingDeparture = DepartureFor(repliedTo, qr);
        TextMessage playerMsg = TextThreads.SendPlayerResponse(current, repliedTo, qr, out TextMessage npcReply);

        ClearQuickReplies();
        ShowMessage(playerMsg);
        ScrollToBottom();

        if (npcReply != null) yield return RevealWithTyping(npcReply);

        if (_pendingDeparture != null)
        {
            yield return new WaitForSeconds(postReplyHoldSeconds);
            yield return FadeOut();
            Hide(); // disabling the panel runs the departure
            yield break;
        }

        // Anything queued behind that message now plays out as if it were arriving, up to the next
        // one that needs a reply.
        TextMessage next;
        while ((next = TextThreads.GetVisibleThread(current).Find(m => !_shown.Contains(KeyOf(m)))) != null)
        {
            if (next.isPlayer)
            {
                ShowMessage(next);
                ScrollToBottom();
            }
            else yield return RevealWithTyping(next);
        }

        _resolvingReply = false;
        RenderQuickReplies();
        ScrollToBottom();
    }

    // "..." for a moment, then the same bubble becomes the message, so the scroll doesn't jump.
    private IEnumerator RevealWithTyping(TextMessage m)
    {
        AddDateDividerIfNeeded(m);
        _typing = ShowTypingIndicator();
        ScrollToBottom();
        yield return new WaitForSeconds(typingDelaySeconds);

        ResolveTypingIndicator(_typing, m.body);
        _spawned.Add(_typing.go);
        _typing = null;
        MarkShown(m);
        ScrollToBottom();
    }

    private IEnumerator FadeOut()
    {
        if (canvasGroup == null) yield break;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;
        float startAlpha = canvasGroup.alpha;
        for (float t = 0f; t < fadeOutSeconds; t += Time.deltaTime)
        {
            canvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, t / fadeOutSeconds);
            yield return null;
        }
        canvasGroup.alpha = 0f;
    }

    private static bool IsSpecialPayload(string payload, string value) =>
        !string.IsNullOrWhiteSpace(payload) &&
        string.Equals(payload.Trim(), value, StringComparison.OrdinalIgnoreCase);

    private static void AdvanceToNextMorning()
    {
        int week = Mathf.RoundToInt(StatsManager.Get_Numbered_Stat("Week"));
        int next = Mathf.Min(week + 1, SemesterHelper.FinalsWeek);
        StatsManager.Set_Numbered_Stat("Week",      (float)next);
        StatsManager.Set_Numbered_Stat("DayPhase",  0f);
        StatsManager.Set_Numbered_Stat("DayOffset", 0f);
        LocationRouter.Go("Home");
    }
}
