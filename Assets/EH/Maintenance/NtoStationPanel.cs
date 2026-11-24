using System;
using System.Linq;
using EventHorizon.Maintenance;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class NtoStationPanel : MonoBehaviour
{
    public enum Page { Tutorial, Repair, Power, Supplies, Journal }
    static NtoStationPanel instance;
    public static bool IsOpen => instance&&instance.gameObject.activeSelf;
    public static string CurrentPage => IsOpen?instance.page.ToString():"";
    Transform frame;
    Page page;
    string status="";
    bool statusGood;
    static readonly Color Ink=new Color(.88f,.92f,.91f),Muted=new Color(.60f,.69f,.71f);
    NtoStationSystem System => NtoStationSystem.Instance;

    public static void Open(Page page)
    {
        if(!NtoStationSystem.Instance)return;
        if(!instance)instance=new GameObject("Station work panel").AddComponent<NtoStationPanel>();
        instance.page=page;instance.status="";instance.gameObject.SetActive(true);instance.Build();
        if(UnityEngine.EventSystems.EventSystem.current)UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        var player=NtoStationSystem.Instance.Player;if(player)player.GetComponent<MouseWorldControl>()?.Cancel();
    }
    public static void Close()
    {
        if(instance)instance.gameObject.SetActive(false);
        GameUI.ClosedFrame=Time.frameCount;
    }
    void Update(){if(Keyboard.current!=null&&Keyboard.current.escapeKey.wasPressedThisFrame)Close();}
    void Build()
    {
        foreach(Transform child in transform){child.gameObject.SetActive(false);Destroy(child.gameObject);}
        var root=new GameObject("Canvas",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));root.transform.SetParent(transform,false);
        var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=140;
        var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
        var shade=new GameObject("Backdrop",typeof(Image));shade.transform.SetParent(root.transform,false);
        var image=shade.GetComponent<Image>();image.color=new Color(.015f,.025f,.035f,.90f);image.raycastTarget=true;
        image.rectTransform.anchorMin=Vector2.zero;image.rectTransform.anchorMax=Vector2.one;image.rectTransform.offsetMin=image.rectTransform.offsetMax=Vector2.zero;
        var box=new GameObject("Work area",typeof(Image));box.transform.SetParent(root.transform,false);UIStyle.ApplyFrame(box.GetComponent<Image>());
        var rect=(RectTransform)box.transform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);rect.sizeDelta=new Vector2(1500,850);frame=box.transform;
        if(System.Model==null) {
            Label("Схема недоступна",40,30,1400,60,36);Label(System.Error,40,125,1400,450,27);
            Button("Выйти в главное меню",40,755,600,60,()=>{Close();GameMenu.Instance.MainMenu();});return;
        }
        switch(page){case Page.Tutorial:Tutorial();break;case Page.Repair:Repair();break;case Page.Power:Power();break;case Page.Supplies:Supplies();break;default:Journal();break;}
        if(!string.IsNullOrEmpty(status))Label(status,40,724,1400,56,24,statusGood?new Color(.55f,.86f,.72f):new Color(1f,.65f,.55f));
        string closeLabel = page == Page.Tutorial && Story.InputLocked
            ? "Продолжить вступление" : "Вернуться на станцию";
        Button(closeLabel,1050,784,410,46,Close);
    }
    void Header(string title,string subtitle)
    {
        Label(title,40,25,1400,58,36);
        Label(subtitle,40,92,1400,78,25,Muted);
    }
    void Tutorial()
    {
        Header("Памятка стажёра","Исследуйте станцию, помогите экипажу и стабилизируйте резервное питание.");
        Label("Нажатие на колёсико — поставить метку на полу или лестнице.\nЛКМ — взять предмет рядом или выбрать ячейку инвентаря.\nПКМ — поговорить, открыть дверь, осмотреть оборудование.\nДля ремонта удерживайте ПКМ с гаечным ключом в руке.",45,200,1400,230,30);
        Label("У щитка сначала сравните измерения и выберите способ ремонта. Предохранитель можно взять в шкафчике. Качество ремонта определит доступную мощность.\n\nКогда условия изменятся, прежний план придётся пересмотреть. Последствия будут видны по освещению, реакции экипажа и итогам смены.",45,470,1400,200,27);
        if (!Story.InputLocked) Button("Открыть журнал задач",45,784,600,46,()=>Open(Page.Journal));
    }
    void Repair()
    {
        var def=System.Definition;var s=System.Model.Capture();
        Header("Щиток · диагностика и ремонт",s.faultConfirmed?"Неисправность найдена. Выберите надёжный ремонт или временный обход.":"Измерьте хотя бы две цепи. Исправная цепь замкнута; отсутствие контакта указывает на неисправность.");
        for(int i=0;i<def.circuits.Length;i++) {
            var circuit=def.circuits[i];bool measured=s.measuredIds.Contains(circuit.id);float y=182+i*44;
            Label(circuit.label,45,y,450,46,25);
            Label(measured?circuit.voltage.ToString("0.#")+" В · "+(circuit.continuity?"есть контакт":"нет контакта"):"Показания не сняты",500,y,430,46,24,measured?Ink:Muted);
            Button(measured?"Проверено":"Измерить",950,y,200,42,()=>Act(()=>System.Measure(circuit.id)),!measured&&!s.faultConfirmed&&System.AtPanel);
            Button(s.faultConfirmed&&circuit.faulty?"Неисправность найдена":"Это неисправность",1170,y,280,42,()=>Act(()=>System.ConfirmFault(circuit.id)),measured&&s.measuredIds.Length>=2&&!s.faultConfirmed&&System.AtPanel);
        }
        float top=Mathf.Min(575,220+def.circuits.Length*44);
        string work=s.physicalRepairDone?"Монтаж выполнен.":s.repairMode>0?"Режим выбран: закройте схему и удерживайте ПКМ на щитке.":"После выбора режима выполните монтаж, удерживая ПКМ на щитке.";
        Label("Предохранитель в сумке: "+s.fuses+". "+(System.HasWrench?"Ключ в руке.":"Нужен гаечный ключ в руке.")+"\n"+work,45,top,1400,60,24,Muted);
        Button(s.repairMode==1?"Выбран ремонт с предохранителем":"Предохранитель · резерв "+def.fullCapacity+" ед.",45,top+75,690,54,()=>Act(()=>System.SelectRepair(1)),s.faultConfirmed&&s.fuses>0&&s.repairMode!=1&&System.HasWrench&&System.AtPanel&&!s.emergencyResolved);
        Button(s.repairMode==2?"Выбран временный обход":"Обход без предохранителя · резерв "+def.bypassCapacity+" ед.",760,top+75,690,54,()=>Act(()=>System.SelectRepair(2)),s.faultConfirmed&&s.repairMode==0&&System.HasWrench&&System.AtPanel&&!s.emergencyResolved);
        if(!System.AtPanel)Label("Чтобы работать со щитком, подойдите к нему в Инженерном отсеке.",45,top+140,1400,50,24,Muted);
    }
    void Power()
    {
        var model=System.Model;var s=model.Capture();var def=System.Definition;
        Header("Генератор · распределение резерва",s.anomaly?"УСЛОВИЯ ИЗМЕНИЛИСЬ: мощность уменьшилась на "+def.anomalyLoss+" ед., охлаждение теперь требует не менее "+def.emergencyMinCooling+" ед.":"Мощность ограничена. После ремонта её можно распределить между тремя системами.");
        Label("Доступно: "+model.Capacity+" ед.     В плане: "+(s.life+s.science+s.cooling)+" ед.\nСпособ ремонта: "+(s.repairMode==1?"предохранитель":s.repairMode==2?"временный обход":"не выбран"),45,190,1400,85,30);
        Row("Жизнеобеспечение","1 — безопасный минимум; 2–3 — обычные условия для экипажа",s.life,300,3,v=>System.Allocate(v,s.science,s.cooling),s.emergencyResolved);
        Row("Научные приборы","0–1 — неполная запись; 2–3 — сохранить научные данные",s.science,405,3,v=>System.Allocate(s.life,v,s.cooling),s.emergencyResolved);
        Row("Охлаждение","Минимум сейчас: "+(s.anomaly?def.emergencyMinCooling:def.minCooling)+" ед.",s.cooling,510,model.MaxCooling,v=>System.Allocate(s.life,s.science,v),s.emergencyResolved);
        string forecast=s.life>=def.comfortableLife?"Экипаж: обычный режим.":"Экипаж: экономия света и бытовой энергии.";
        forecast+="  "+(s.science>=def.scienceGoal?"Запись сохранится.":"Часть записи будет потеряна.");
        Label("Прогноз: "+forecast,45,630,1400,55,25);
        string error=!s.physicalRepairDone?"Сначала восстановите щиток в Инженерном отсеке.":!System.PowerTaskStarted?"Поговорите с Учёным о резервном питании.":!System.AtGenerator?"Применить план можно только рядом с генератором.":model.PlanError??"План допустим. Нажмите «Применить план».";
        Label(error,45,684,1400,36,24,Muted);
        Button(s.emergencyResolved?"План применён":"Применить план",45,784,600,46,()=>Act(System.CommitPlan),model.CanCommit&&System.PowerTaskStarted&&System.AtGenerator);
    }
    void Row(string title,string hint,int value,float y,int maximum,Func<int,ActionResult> change,bool closed)
    {
        Label(title,45,y,800,40,29);Label(hint,45,y+43,850,44,23,Muted);
        for(int i=0;i<4;i++){int amount=i;var b=Button(i==value?"Выбрано: "+i:i.ToString(),920+i*135,y,120,65,()=>Act(()=>change(amount)),!closed&&i<=maximum);if(i==value)b.GetComponent<Image>().color=new Color(.3f,.48f,.43f);}
    }
    void Supplies()
    {
        var s=System.Model.Capture();Header("Шкафчик · запасные детали","Здесь хранится один предохранитель для резервной шины. Повторно взять его нельзя.");
        Label("Предохранитель позволяет восстановить резерв до "+System.Definition.fullCapacity+" ед. Без него можно собрать временный обход на "+System.Definition.bypassCapacity+" ед.\n\nРешите, устанавливать деталь сразу или сохранить её на случай ухудшения условий. Предохранитель переносится в сумке с инструментами и не занимает руку.",45,210,1400,260,30);
        Label("В сумке: "+s.fuses+". "+(s.fuseTaken?"Запас из этого шкафчика уже получен.":"Предохранитель ещё в шкафчике."),45,520,1400,70,28);
        Button("Взять предохранитель",45,630,690,65,()=>Act(System.CollectFuse),!s.fuseTaken&&System.AtLocker&&!s.emergencyResolved);
    }
    void Journal()
    {
        Header("Журнал смены",System.Objective);
        float y=190;
        foreach(var task in Story.Tasks){Label((task.done?"Выполнено: ":"Нужно: ")+task.text,45,y,1400,64,25,task.done?Muted:Ink);y+=68;}
        if(Story.Tasks.Count==0)Label("Поговорите с экипажем. Инженер, Медик и Учёный дадут поручения.",45,y,1400,70,28);
        if(!string.IsNullOrEmpty(NtoDataLoader.Warning))Label(NtoDataLoader.Warning,45,650,1400,70,23,Muted);
        Button("Схема щитка",45,784,260,46,()=>Open(Page.Repair));
        Button("План питания",325,784,260,46,()=>Open(Page.Power));
        Button("Управление",605,784,230,46,()=>Open(Page.Tutorial));
        Button("Запись подлёта",855,784,180,46,ReadFlightLog);
    }
    void ReadFlightLog()
    {
        var asset=Resources.Load<TextAsset>("NTO/flight_log");if(!asset)return;
        var pages=new global::System.Collections.Generic.List<string>();string current="";
        foreach(string line in asset.text.Split('\n')){if(current.Length+line.Length>1150){pages.Add(current);current="";}current+=line+"\n";}
        if(current.Length>0)pages.Add(current);Close();GameUI.Read("Бортовая запись · Подлёт",pages.ToArray());
    }
    void Act(Func<ActionResult> action)
    {
        var result=action();status=result.Message;statusGood=result.Success;if(IsOpen)Build();
    }
    Text Label(string text,float x,float y,float width,float height,int size,Color? color=null)
    {
        var go=new GameObject("Text",typeof(Text));go.transform.SetParent(frame,false);var label=go.GetComponent<Text>();
        label.font=MouseUi.Font;label.text=text;label.fontSize=size;label.color=color??Ink;label.raycastTarget=false;label.supportRichText=false;
        label.horizontalOverflow=HorizontalWrapMode.Wrap;label.verticalOverflow=VerticalWrapMode.Truncate;
        var rect=label.rectTransform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);rect.anchoredPosition=new Vector2(x,-y);rect.sizeDelta=new Vector2(width,height);return label;
    }
    Button Button(string text,float x,float y,float width,float height,UnityEngine.Events.UnityAction click,bool enabled=true)
    {
        var button=MouseUi.AddButton(frame,text,new Vector2(x,-y),new Vector2(width,height),click);button.interactable=enabled;return button;
    }
}
