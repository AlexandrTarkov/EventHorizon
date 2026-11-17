using UnityEngine;
using UnityEngine.UI;

public static class MouseUi
{
    public static Font Font => Resources.Load<Font>("Fonts/UISans")??Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    public static Button AddButton(Transform parent,string text,Vector2 position,Vector2 size,UnityEngine.Events.UnityAction action)
    {
        var go=new GameObject(text,typeof(Image),typeof(Button));go.transform.SetParent(parent,false);
        var image=go.GetComponent<Image>();UIStyle.ApplyFrame(image);image.raycastTarget=true;
        var rect=image.rectTransform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
        rect.anchoredPosition=position;rect.sizeDelta=size;
        var labelGo=new GameObject("Text",typeof(Text));labelGo.transform.SetParent(go.transform,false);
        var label=labelGo.GetComponent<Text>();label.text=text;label.font=Font;label.fontSize=22;
        label.alignment=TextAnchor.MiddleCenter;label.color=new Color(.88f,.92f,.9f);label.raycastTarget=false;
        label.rectTransform.anchorMin=Vector2.zero;label.rectTransform.anchorMax=Vector2.one;
        label.rectTransform.offsetMin=new Vector2(8,3);label.rectTransform.offsetMax=new Vector2(-8,-3);
        var button=go.GetComponent<Button>();button.targetGraphic=image;
        button.navigation=new Navigation{mode=Navigation.Mode.None};
        var colors=button.colors;colors.normalColor=new Color(.15f,.2f,.23f,.96f);
        colors.highlightedColor=new Color(.30f,.39f,.43f);colors.pressedColor=new Color(.4f,.32f,.2f);
        colors.disabledColor=new Color(.08f,.10f,.12f,.65f);button.colors=colors;
        button.onClick.AddListener(action);return button;
    }
}
