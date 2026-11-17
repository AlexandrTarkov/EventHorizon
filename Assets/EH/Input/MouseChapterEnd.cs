using UnityEngine;
using UnityEngine.UI;

public sealed class MouseChapterEnd : MonoBehaviour
{
    static MouseChapterEnd instance;
    public static void Show()
    {
        if(instance) return;
        instance=new GameObject("ChapterEnd").AddComponent<MouseChapterEnd>();instance.Build();
    }
    void Build()
    {
        var canvas=gameObject.AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=100;
        var scaler=gameObject.AddComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);
        gameObject.AddComponent<GraphicRaycaster>();
        var panel=new GameObject("End",typeof(Image));panel.transform.SetParent(transform,false);
        var image=panel.GetComponent<Image>();UIStyle.ApplyFrame(image);
        var rect=image.rectTransform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);rect.sizeDelta=new Vector2(1300,650);
        var labelObject=new GameObject("Text",typeof(Text));labelObject.transform.SetParent(panel.transform,false);
        var label=labelObject.GetComponent<Text>();label.font=MouseUi.Font;label.fontSize=34;label.color=new Color(.9f,.93f,.92f);label.alignment=TextAnchor.MiddleCenter;
        label.text=NtoStationSystem.Instance?NtoStationSystem.Instance.EndSummary:"Первая глава завершена\n\nПродолжение истории появится в полноценной версии игры.";label.raycastTarget=false;
        label.rectTransform.anchorMin=label.rectTransform.anchorMax=label.rectTransform.pivot=new Vector2(0,1);
        label.rectTransform.anchoredPosition=new Vector2(50,-35);label.rectTransform.sizeDelta=new Vector2(1200,440);
        MouseUi.AddButton(panel.transform,"Начать заново",new Vector2(90,-530),new Vector2(480,70),()=>GameMenu.Instance.NewGame());
        MouseUi.AddButton(panel.transform,"Выйти в главное меню",new Vector2(730,-530),new Vector2(480,70),()=>GameMenu.Instance.MainMenu());
    }
}
