using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class MapView : MonoBehaviour
{
    [Header("Prefabs & Roots")]
    public Transform locationsRoot;            // container for location pages (the ScrollRect's content)
    public GameObject locationButtonPrefab;    // prefab that has LocationButton on it

    [Header("Paging")]
    [Tooltip("Pages through locations one at a time. Found (or added) on the ScrollRect above locationsRoot if empty.")]
    public MapPager pager;

    [Header("Events")]
    public StringEvent onLocationSelected;     // (string locationName)
    [Serializable] public class StringEvent : UnityEvent<string> {}

    public void RenderSnapshot(Dictionary<string, MapAvailability.Status> snapshot)
    {
        foreach (Transform child in locationsRoot) Destroy(child.gameObject);

        var pages = new List<RectTransform>();
        foreach (var st in (snapshot?.Values ?? Enumerable.Empty<MapAvailability.Status>())
                     .OrderBy(s => s.displayName ?? s.locationName))
        {
            // One full-viewport page per location; the pager sizes it and centers the card.
            var page = new GameObject($"Page - {st.displayName ?? st.locationName}", typeof(RectTransform));
            var pageRect = (RectTransform)page.transform;
            pageRect.SetParent(locationsRoot, false);

            var go = Instantiate(locationButtonPrefab, pageRect);
            var lb = go.GetComponent<LocationButton>();
            if (!lb) { Debug.LogError("LocationButton missing"); Destroy(page); continue; }

            // Route by sceneName (same wiring as big map via LocationRouter)
            System.Action onClick = () => HomeCutsceneController.NavigateOut(st.locationName, st.displayName);

            // Bind: use the FRIENDLY name for the label (not the route key)
            lb.Bind(st.displayName ?? st.locationName, st.friends ?? new List<Character>(), st.mapIcon, onClick);

            // Closed locations are listed too, dimmed and not tappable
            lb.SetLockedVisual(!st.interactable);

            pages.Add(pageRect);
        }

        var p = ResolvePager();
        if (p) p.SetPages(pages);
    }

    private MapPager ResolvePager()
    {
        if (pager) return pager;
        var scroll = locationsRoot ? locationsRoot.GetComponentInParent<ScrollRect>(true) : null;
        if (!scroll) return null;
        pager = scroll.GetComponent<MapPager>();
        if (!pager) pager = scroll.gameObject.AddComponent<MapPager>();
        return pager;
    }
}
