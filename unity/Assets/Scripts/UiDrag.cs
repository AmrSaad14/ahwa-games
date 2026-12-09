// Drag something on the screen (a domino from your hand): it follows your finger and, when let go outside
// `home` (the hand), reports where. A plain tap still works as a tap (Unity doesn't click after a drag).
using System;
using UnityEngine;
using UnityEngine.EventSystems;

public class UiDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public Action<Vector2> onDrop;
    public Action<Vector2> onHome;   // let go over `home` (the hand) instead: e.g. to put the tile somewhere else in it
    public Action onBegin, onEnd;   // (the table shows where the tile can go while you drag it)
    public RectTransform home;
    RectTransform rt;
    Vector3 startPos, grab;
    int startIndex;
    bool dragging;
    /// The tile being dragged right now (null when no finger is dragging one).
    public static UiDrag Active;

    void Awake() { rt = (RectTransform)transform; }

    public void OnBeginDrag(PointerEventData e)
    {
        startPos = rt.position; startIndex = rt.GetSiblingIndex();
        grab = rt.position - (Vector3)e.position;
        rt.SetAsLastSibling();
        rt.localScale = Vector3.one * 1.18f;
        Sfx.Tap();
        dragging = true; Active = this;
        onBegin?.Invoke();
    }

    // the hand was redrawn (or hidden) mid-drag: the drag ends here, so whatever it showed on the table goes too
    void OnDisable() { if (Active == this) Active = null; if (dragging) { dragging = false; onEnd?.Invoke(); } }

    public void OnDrag(PointerEventData e) { if (rt != null) rt.position = (Vector3)e.position + grab * 0.4f; }

    public void OnEndDrag(PointerEventData e)
    {
        if (rt == null) return;
        rt.position = startPos; rt.localScale = Vector3.one; rt.SetSiblingIndex(startIndex);
        dragging = false; if (Active == this) Active = null;
        onEnd?.Invoke();
        if (home != null && RectTransformUtility.RectangleContainsScreenPoint(home, e.position, null)) { onHome?.Invoke(e.position); return; }   // put back (or moved within)
        onDrop?.Invoke(e.position);
    }
}
