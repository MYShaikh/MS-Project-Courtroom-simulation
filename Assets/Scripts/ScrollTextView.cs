using UnityEngine;
using UnityEngine.UI;

// A block of text that can be longer than its box and scrolls (used for the case brief and the conversation log).
// The text keeps a fixed, readable size (no shrinking to fit) and you scroll through it instead. A thin bar on the right
// shows where you are. The owner decides which input scrolls it (thumbstick, mouse wheel, keys) and calls ScrollBy.
public class ScrollTextView : MonoBehaviour
{
    public Text Text { get; private set; }

    private RectTransform _view, _content, _barTrack, _barThumb;
    private float _offset;              // pixels scrolled down from the top
    private float _contentHeight;

    public float ViewHeight => _view.rect.height;
    public float MaxOffset => Mathf.Max(0f, _contentHeight - ViewHeight);
    public bool AtBottom => _offset >= MaxOffset - 2f;

    public static ScrollTextView Create(Transform parent, string name, Font font, int fontSize, Color color, Vector2 size, Vector2 pos)
    {
        var viewGo = new GameObject(name, typeof(RectTransform));
        var view = viewGo.GetComponent<RectTransform>();
        view.SetParent(parent, false);
        view.anchorMin = view.anchorMax = new Vector2(0.5f, 0.5f);
        view.pivot = new Vector2(0.5f, 0.5f);
        view.sizeDelta = size;
        view.anchoredPosition = pos;
        viewGo.AddComponent<RectMask2D>();                 // hides what is scrolled out of the box

        var contentGo = new GameObject("Content", typeof(RectTransform));
        var content = contentGo.GetComponent<RectTransform>();
        content.SetParent(view, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = new Vector2(0f, 0f);
        content.offsetMax = new Vector2(-24f, 0f);           // room for the scroll bar
        var text = contentGo.AddComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = TextAnchor.UpperLeft;
        text.supportRichText = true;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.lineSpacing = 1.1f;
        text.raycastTarget = false;

        // scroll bar
        var trackGo = new GameObject("ScrollBar", typeof(RectTransform));
        var track = trackGo.GetComponent<RectTransform>();
        track.SetParent(view, false);
        track.anchorMin = new Vector2(1f, 0f);
        track.anchorMax = new Vector2(1f, 1f);
        track.pivot = new Vector2(1f, 0.5f);
        track.sizeDelta = new Vector2(10f, 0f);
        track.anchoredPosition = Vector2.zero;
        var trackImg = trackGo.AddComponent<Image>();
        trackImg.color = new Color(1f, 1f, 1f, 0.08f);
        trackImg.raycastTarget = false;
        var thumbGo = new GameObject("Thumb", typeof(RectTransform));
        var thumb = thumbGo.GetComponent<RectTransform>();
        thumb.SetParent(track, false);
        thumb.anchorMin = new Vector2(0f, 1f);
        thumb.anchorMax = new Vector2(1f, 1f);
        thumb.pivot = new Vector2(0.5f, 1f);
        var thumbImg = thumbGo.AddComponent<Image>();
        thumbImg.color = new Color(0.88f, 0.69f, 0.36f, 0.85f);
        thumbImg.raycastTarget = false;

        var v = viewGo.AddComponent<ScrollTextView>();
        v.Text = text;
        v._view = view;
        v._content = content;
        v._barTrack = track;
        v._barThumb = thumb;
        return v;
    }

    // Set the text. keepBottom: if you were at the end, stay at the end (new conversation lines appear).
    public void SetText(string s, bool scrollToTop = false, bool keepBottom = false)
    {
        bool wasAtBottom = AtBottom;
        Text.text = s;
        Measure();
        if (scrollToTop) _offset = 0f;
        else if (keepBottom && wasAtBottom) _offset = MaxOffset;
        Apply();
    }

    public void ScrollBy(float pixels) { _offset += pixels; Apply(); }
    public void ScrollToTop() { _offset = 0f; Apply(); }
    public void ScrollToBottom() { Measure(); _offset = MaxOffset; Apply(); }

    private void Measure()
    {
        float width = _view.rect.width - 24f;
        var settings = Text.GetGenerationSettings(new Vector2(width, 0f));
        _contentHeight = Text.cachedTextGeneratorForLayout.GetPreferredHeight(Text.text, settings) / Text.pixelsPerUnit + 20f;
        _content.sizeDelta = new Vector2(_content.sizeDelta.x, _contentHeight);
    }

    private void Apply()
    {
        _offset = Mathf.Clamp(_offset, 0f, MaxOffset);
        _content.anchoredPosition = new Vector2(_content.anchoredPosition.x, _offset);

        bool scrollable = MaxOffset > 1f;
        _barTrack.gameObject.SetActive(scrollable);
        if (scrollable)
        {
            float trackH = _barTrack.rect.height;
            float thumbH = Mathf.Max(40f, trackH * ViewHeight / _contentHeight);
            _barThumb.sizeDelta = new Vector2(0f, thumbH);
            _barThumb.anchoredPosition = new Vector2(0f, -(trackH - thumbH) * (_offset / MaxOffset));
        }
    }
}
