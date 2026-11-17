using UnityEngine;
using UnityEngine.UI;

public sealed class MenuButton : Button
{
    static readonly Color Ink = new Color(0.89f, 0.91f, 0.90f);
    static readonly Color Amber = new Color(1f, 0.76f, 0.45f);
    static readonly Color Muted = new Color(0.55f, 0.62f, 0.65f);
    Text caption;
    Image marker;
    bool primary;

    public void Configure(Text label, Image focusMark, bool mainAction)
    {
        caption = label;
        marker = focusMark;
        primary = mainAction;
        colors = new ColorBlock
        {
            normalColor = primary ? new Color(0.11f, 0.15f, 0.18f, 0.97f) : new Color(0.045f, 0.065f, 0.085f, 0.94f),
            highlightedColor = new Color(0.20f, 0.25f, 0.28f),
            selectedColor = new Color(0.15f, 0.21f, 0.25f),
            pressedColor = new Color(0.35f, 0.25f, 0.16f),
            disabledColor = new Color(0.033f, 0.044f, 0.057f, 0.88f),
            colorMultiplier = 1f,
            fadeDuration = 0.12f
        };
        DoStateTransition(currentSelectionState, true);
    }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        base.DoStateTransition(state, instant);
        if (!caption || !marker) return;
        bool focused = state == SelectionState.Highlighted || state == SelectionState.Selected;
        bool pressed = state == SelectionState.Pressed;
        bool disabled = state == SelectionState.Disabled;
        float duration = instant || pressed ? 0f : colors.fadeDuration;
        Color textColor = disabled ? Muted : focused || pressed || primary ? Amber : Ink;
        Color focusColor = Amber;
        focusColor.a = focused || pressed ? 1f : 0f;
        caption.CrossFadeColor(textColor, duration, true, true);
        marker.CrossFadeColor(focusColor, duration, true, true);
        caption.rectTransform.offsetMin = new Vector2(pressed ? 28f : 22f, pressed ? -2f : 0f);
    }
}
