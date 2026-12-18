using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Turns the phone Map's horizontal ScrollRect into a one-location-per-page pager: each page is
// exactly the viewport's width with its card centered, swipes snap to the next/previous page,
// and a row of dots under the card tracks (and can jump to) the current page.
// Lives on the ScrollRect's GameObject so it receives the same drag events.
[RequireComponent(typeof(ScrollRect))]
public class MapPager : MonoBehaviour, IBeginDragHandler, IEndDragHandler, IScrollHandler
{
    [Header("Paging")]
    [Tooltip("Fraction of a page the player must drag to move to the next one.")]
    [Range(0.05f, 0.5f)] public float swipeThreshold = 0.15f;
    [Tooltip("A flick faster than this (px/s) changes page even when the drag is short.")]
    public float flickVelocity = 600f;
    public float snapDuration = 0.25f;

    [Header("Dots")]
    [Tooltip("Optional: an existing container for the dots. Created under the map panel if empty.")]
    public RectTransform dotsRoot;
    [Tooltip("Height reserved at the bottom of each page for the dots.")]
    public float dotsAreaHeight = 36f;
    public float dotSize = 12f;
    public float dotSpacing = 14f;
    public Color activeDotColor   = new Color(0.15f, 0.15f, 0.15f, 1f);
    public Color inactiveDotColor = new Color(0.15f, 0.15f, 0.15f, 0.3f);

    private ScrollRect _scroll;
    private readonly List<RectTransform> _pages = new();
    private readonly List<Image> _dots = new();
    private int _page;
    private int _dragStartPage;
    private float _dragStartX;
    private bool _snapping;
    private float _snapFrom, _snapTo, _snapT;
    private float _laidOutWidth, _laidOutHeight;
    private static Sprite _dotSprite;

    public int PageCount => _pages.Count;
    public int CurrentPage => _page;

    private RectTransform Viewport => _scroll.viewport ? _scroll.viewport : (RectTransform)_scroll.transform;
    private RectTransform Content  => _scroll.content;

    void Awake() => EnsureInit();

    // SetPages can arrive before Awake when the component is added to an inactive panel.
    private void EnsureInit()
    {
        if (_scroll) return;
        _scroll = GetComponent<ScrollRect>();
        _scroll.horizontal = true;
        _scroll.vertical = false;
        _scroll.inertia = false;                         // we snap instead of coasting
        _scroll.movementType = ScrollRect.MovementType.Clamped;
        _scroll.scrollSensitivity = 0f;                  // the wheel pages via OnScroll below

        // The pager positions pages itself; layout components would fight it.
        if (Content)
        {
            var hlg = Content.GetComponent<HorizontalLayoutGroup>();
            if (hlg) hlg.enabled = false;
            var fitter = Content.GetComponent<ContentSizeFitter>();
            if (fitter) fitter.enabled = false;
        }
    }

    // Replace the pages (each one a full-viewport RectTransform holding a single card).
    public void SetPages(List<RectTransform> pages)
    {
        EnsureInit();
        _pages.Clear();
        if (pages != null) _pages.AddRange(pages);
        _page = Mathf.Clamp(_page, 0, Mathf.Max(0, _pages.Count - 1));
        _snapping = false;

        BuildDots();
        Layout();
        JumpTo(_page);
    }

    public void GoTo(int page)
    {
        if (_pages.Count == 0) return;
        _page = Mathf.Clamp(page, 0, _pages.Count - 1);
        _snapFrom = Content.anchoredPosition.x;
        _snapTo   = PageX(_page);
        _snapT    = 0f;
        _snapping = true;
        RefreshDots();
    }

    private void JumpTo(int page)
    {
        if (!Content) return;
        _scroll.StopMovement();
        Content.anchoredPosition = new Vector2(PageX(page), 0f);
        RefreshDots();
    }

    private float PageX(int page) => -page * Viewport.rect.width;

    // ---- Layout ----

    private void Layout()
    {
        if (!Content) return;
        var rect = Viewport.rect;
        float w = rect.width, h = rect.height;
        _laidOutWidth = w; _laidOutHeight = h;

        Content.anchorMin = new Vector2(0f, 0f);
        Content.anchorMax = new Vector2(0f, 1f);
        Content.pivot     = new Vector2(0f, 0.5f);
        Content.sizeDelta = new Vector2(w * _pages.Count, 0f);

        for (int i = 0; i < _pages.Count; i++)
        {
            var page = _pages[i];
            if (!page) continue;
            page.anchorMin = new Vector2(0f, 0f);
            page.anchorMax = new Vector2(0f, 1f);
            page.pivot     = new Vector2(0f, 0.5f);
            page.sizeDelta = new Vector2(w, 0f);
            page.anchoredPosition = new Vector2(i * w, 0f);

            // Center the card in the space above the dots, shrinking it only if it can't fit.
            foreach (RectTransform card in page)
            {
                card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
                card.pivot = new Vector2(0.5f, 0.5f);
                var size = card.sizeDelta;
                float availH = Mathf.Max(1f, h - dotsAreaHeight);
                float scale = Mathf.Min(1f, w / Mathf.Max(1f, size.x), availH / Mathf.Max(1f, size.y));
                card.localScale = new Vector3(scale, scale, 1f);
                card.anchoredPosition = new Vector2(0f, dotsAreaHeight * 0.5f);
            }
        }
    }

    // ---- Dots ----

    private void BuildDots()
    {
        if (!dotsRoot)
        {
            var go = new GameObject("Page Dots", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            dotsRoot = (RectTransform)go.transform;
            dotsRoot.SetParent(transform.parent ? transform.parent : transform, false);
            dotsRoot.anchorMin = new Vector2(0.5f, 0f);
            dotsRoot.anchorMax = new Vector2(0.5f, 0f);
            dotsRoot.pivot     = new Vector2(0.5f, 0.5f);
            dotsRoot.anchoredPosition = new Vector2(0f, dotsAreaHeight * 0.5f);

            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = hlg.childControlHeight = false;
            hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;
        }
        dotsRoot.SetAsLastSibling();

        var layout = dotsRoot.GetComponent<HorizontalLayoutGroup>();
        if (layout) layout.spacing = dotSpacing;

        for (int i = dotsRoot.childCount - 1; i >= 0; i--)
            Destroy(dotsRoot.GetChild(i).gameObject);
        _dots.Clear();

        dotsRoot.sizeDelta = new Vector2(
            _pages.Count * dotSize + Mathf.Max(0, _pages.Count - 1) * dotSpacing, dotSize * 2f);

        // A single page needs no dots.
        dotsRoot.gameObject.SetActive(_pages.Count > 1);
        if (_pages.Count <= 1) return;

        for (int i = 0; i < _pages.Count; i++)
        {
            var dot = new GameObject($"Dot {i + 1}", typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = (RectTransform)dot.transform;
            rt.SetParent(dotsRoot, false);
            rt.sizeDelta = new Vector2(dotSize, dotSize);

            var img = dot.GetComponent<Image>();
            img.sprite = DotSprite();
            _dots.Add(img);

            var btn = dot.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;
            int page = i;
            btn.onClick.AddListener(() => GoTo(page));
        }
        RefreshDots();
    }

    private void RefreshDots()
    {
        int shown = _snapping ? _page : NearestPage();
        for (int i = 0; i < _dots.Count; i++)
            if (_dots[i]) _dots[i].color = i == shown ? activeDotColor : inactiveDotColor;
    }

    private int NearestPage()
    {
        float w = Viewport.rect.width;
        if (w <= 0f || !Content || _pages.Count == 0) return _page;
        return Mathf.Clamp(Mathf.RoundToInt(-Content.anchoredPosition.x / w), 0, _pages.Count - 1);
    }

    // A round dot generated once, so no sprite asset needs to be assigned.
    private static Sprite DotSprite()
    {
        if (_dotSprite) return _dotSprite;
        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(r - d)));
        }
        tex.Apply();
        _dotSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return _dotSprite;
    }

    // ---- Input ----

    public void OnBeginDrag(PointerEventData e)
    {
        _snapping = false;
        _dragStartPage = NearestPage();
        _dragStartX = Content ? Content.anchoredPosition.x : 0f;
    }

    public void OnEndDrag(PointerEventData e)
    {
        if (!Content || _pages.Count == 0) return;
        float w = Viewport.rect.width;
        float dragged = Content.anchoredPosition.x - _dragStartX;    // negative = swiped left
        float velocity = _scroll.velocity.x;
        _scroll.StopMovement();

        int target = _dragStartPage;
        if (dragged < -w * swipeThreshold || velocity < -flickVelocity) target++;
        else if (dragged > w * swipeThreshold || velocity > flickVelocity) target--;
        GoTo(target);
    }

    public void OnScroll(PointerEventData e)
    {
        float delta = Mathf.Abs(e.scrollDelta.x) > Mathf.Abs(e.scrollDelta.y) ? e.scrollDelta.x : -e.scrollDelta.y;
        if (Mathf.Abs(delta) < 0.01f || _snapping) return;
        GoTo(_page + (delta > 0 ? 1 : -1));
    }

    void Update()
    {
        if (!Content) return;

        // Re-layout if the phone was resized (resolution change, animation finishing, etc.)
        var rect = Viewport.rect;
        if (!Mathf.Approximately(rect.width, _laidOutWidth) || !Mathf.Approximately(rect.height, _laidOutHeight))
        {
            Layout();
            JumpTo(_page);
        }

        if (_snapping)
        {
            _snapT += Time.unscaledDeltaTime / Mathf.Max(0.01f, snapDuration);
            float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(_snapT), 3f);   // ease out
            Content.anchoredPosition = new Vector2(Mathf.Lerp(_snapFrom, _snapTo, t), 0f);
            if (_snapT >= 1f) _snapping = false;
        }
        RefreshDots();
    }

    void OnDisable()
    {
        // Finish any snap so the map reopens on a whole page.
        if (_snapping && Content)
        {
            Content.anchoredPosition = new Vector2(_snapTo, 0f);
            _snapping = false;
        }
    }
}
