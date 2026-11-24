using System;
using System.Linq;
using System.Collections;
using EventHorizon.Maintenance;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class NtoStationSystem : MonoBehaviour
{
    public static NtoStationSystem Instance { get; private set; }
    public MaintenanceDefinition Definition { get; private set; }
    public MaintenanceModel Model { get; private set; }
    public string Error { get; private set; }
    public Repairable Panel { get; private set; }
    public HandInventory Player { get; private set; }
    public string LastMessage { get; private set; }="";
    float lightScale=1f;
    public static float LightScale => Instance?Instance.lightScale:1f;
    public bool HasWrench => Player&&Player.InHand&&Player.InHand.itemName=="Гаечный ключ";
    public bool AtPanel => Panel&&Player&&Panel.DistanceTo(Player.transform.Find("Collider").position)<=Player.pickupRadius;
    public bool AtGenerator => Player&&UnityEngine.Object.FindObjectsByType<Generator>(FindObjectsInactive.Exclude).Any(g=>g.DistanceTo(Player.transform.Find("Collider").position)<=Player.pickupRadius);
    public bool AtLocker => Player&&UnityEngine.Object.FindObjectsByType<NtoSupplyLocker>(FindObjectsInactive.Exclude).Any(g=>g.DistanceTo(Player.transform.Find("Collider").position)<=Player.pickupRadius);
    public bool PowerTaskStarted => GameState.Get("питание_упало")>0;
    const string EmergencyFlag="нто_авария_устранена";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(UnityEngine.Object.FindAnyObjectByType<HandInventory>())new GameObject("NTO station systems").AddComponent<NtoStationSystem>();
    }
    void Awake()
    {
        Instance=this;Player=UnityEngine.Object.FindAnyObjectByType<HandInventory>();
        try{Definition=NtoDataLoader.Load();Model=new MaintenanceModel(Definition);}
        catch(Exception e){Error="Схема станции недоступна: "+e.Message;Debug.LogError("[NTO config] "+Error);}
        Panel=UnityEngine.Object.FindObjectsByType<Repairable>(FindObjectsInactive.Exclude).FirstOrDefault(r=>r.doneFlag=="щиток_починен");
        foreach(var skin in UnityEngine.Object.FindObjectsByType<SkinSprite>(FindObjectsInactive.Exclude))
            if(skin.name.Contains("Шкафчик")&&!skin.GetComponent<NtoSupplyLocker>())skin.gameObject.AddComponent<NtoSupplyLocker>();
        foreach(var area in UnityEngine.Object.FindObjectsByType<ScriptArea>(FindObjectsInactive.Exclude))
            if(area.node=="day1.finale")area.require="финал_доступен && "+EmergencyFlag;
        Story.RegisterEvent("нто_начало_смены",()=>GameState.Set("нто_смена_началась",1));
        Story.RegisterEvent("нто_аномалия",BeginAnomaly);
        Story.RegisterEvent("нто_вводный_инструктаж", ShowOpeningBriefing);
    }
    IEnumerator ShowOpeningBriefing()
    {
        const string tutorialSeen = "нто_обучение_показано";
        if (GameState.Get(tutorialSeen) > 0) yield break;

        NtoStationPanel.Open(NtoStationPanel.Page.Tutorial);
        while (NtoStationPanel.IsOpen) yield return null;
        GameState.Set(tutorialSeen, 1);
    }
    void OnDestroy(){if(Instance==this)Instance=null;}
    void Update()
    {
        if(Model==null||GameMenu.IsOpen||Story.InputLocked||GameUI.Reading||GameState.Get("день_завершён")>0)return;
        if(GameState.Get("нто_смена_началась")>0&&GameState.Get("нто_обучение_показано")==0) {
            GameState.Set("нто_обучение_показано",1);NtoStationPanel.Open(NtoStationPanel.Page.Tutorial);return;
        }
        var s=Model.Capture();
        bool originalTasks=GameState.Get("щиток_починен")>0&&GameState.Get("аптечка_передана")>0&&GameState.Get("питание_ок")>0;
        if(originalTasks&&s.normalCommitted&&!s.anomaly&&GameState.Get("нто_авария_запрошена")==0) {
            GameState.Set("нто_авария_запрошена",1);DialogueRunner.Play("nto.anomaly");
        }
    }
    public bool Owns(Repairable target)=>Panel&&target==Panel;
    public bool BeforeRepairUse(Repairable target,HandInventory who)
    {
        if(!Owns(target))return false;
        var s=Model?.Capture();
        if(s==null||target.Fixed||s.repairMode==0){NtoStationPanel.Open(NtoStationPanel.Page.Repair);return true;}
        return false;
    }
    public string RepairPrompt(Repairable target)
    {
        if(Model==null)return "[ПКМ] сведения о щитке";
        var s=Model.Capture();
        return s.repairMode==0||target.Fixed?"[ПКМ] диагностика и схема щитка":"[ПКМ] удерживать — выполнить выбранный ремонт";
    }
    public void PhysicalRepairDone(Repairable target)
    {
        if(Owns(target)&&Model!=null){Model.CompletePhysicalRepair();SyncFlags();}
    }
    public void OpenPower(){NtoStationPanel.Open(NtoStationPanel.Page.Power);}
    public void BeginAnomaly()
    {
        if(Model==null)return;
        var result=Model.StartAnomaly();LastMessage=result.Message;
        if(!result.Success)return;
        foreach(var gen in UnityEngine.Object.FindObjectsByType<Generator>(FindObjectsInactive.Exclude))gen.SetRunning(false);
        Sfx.Play("alarm",.7f);GameState.Set("нто_авария_началась",1);
        Story.AddTask("резерв","Пересмотреть питание: охлаждение теперь требует 2 ед., доступный резерв уменьшился");
        SyncFlags();
    }
    public ActionResult Measure(string id)=>Apply(()=>Model.Measure(id));
    public ActionResult ConfirmFault(string id)=>Apply(()=>Model.ConfirmFault(id));
    public ActionResult CollectFuse()=>AtLocker?Apply(()=>Model.CollectFuse()):Report(ActionResult.Fail("Подойдите к шкафчику с запасными деталями"));
    public ActionResult SelectRepair(int mode)
    {
        if(!AtPanel)return Report(ActionResult.Fail("Подойдите к щитку в Инженерном отсеке"));
        var result=Apply(()=>Model.SelectRepair(mode,HasWrench));
        if(result.Success&&Panel.Fixed&&!Model.Capture().physicalRepairDone){Model.CompletePhysicalRepair();SyncFlags();}
        if(result.Success&&!Model.Capture().physicalRepairDone) {
            NtoStationPanel.Close();GameUI.Toast("Удерживайте ПКМ на щитке. Инструмент должен оставаться в руке.",6);
        }
        return result;
    }
    public ActionResult Allocate(int life,int science,int cooling)=>Apply(()=>Model.SetAllocation(life,science,cooling));
    public ActionResult CommitPlan()
    {
        if(!AtGenerator)return Report(ActionResult.Fail("Применить план можно у генератора в нижнем отсеке"));
        if(!PowerTaskStarted)return Report(ActionResult.Fail("Сначала поговорите с Учёным о резервном питании"));
        var result=Apply(()=>Model.CommitPlan());
        if(!result.Success)return result;
        foreach(var gen in UnityEngine.Object.FindObjectsByType<Generator>(FindObjectsInactive.Exclude))gen.SetRunning(true);
        Sfx.Play("gen_on");
        if(Model.Capture().emergencyResolved) {
            Story.DoneTask("резерв");NtoStationPanel.Close();DialogueRunner.Play("nto.result."+Model.OutcomeId);
        } else {NtoStationPanel.Close();GameUI.Toast("Резервное питание включено. Выбранный план применён.",5);}
        return result;
    }
    ActionResult Apply(Func<ActionResult> action)
    {
        if(Model==null)return Report(ActionResult.Fail(Error??"Схема недоступна"));
        var result=action();if(result.Success)SyncFlags();return Report(result);
    }
    ActionResult Report(ActionResult result){LastMessage=result.Message;Sfx.Play(result.Success?"tick":"blip",.5f);return result;}
    void SyncFlags()
    {
        var s=Model.Capture();
        lightScale=s.normalCommitted?(Model.CrewComfort?1f:.72f):1f;
        GameState.Set("нто_диагностика",s.faultConfirmed?1:0);GameState.Set("нто_ремонт",s.repairMode);
        GameState.Set("нто_наука_включена",s.normalCommitted&&Model.DataPreserved?1:0);
        GameState.Set(EmergencyFlag,s.emergencyResolved?1:0);
        GameState.Set("нто_данные",s.emergencyResolved&&Model.DataPreserved?1:0);
        GameState.Set("нто_комфорт",s.emergencyResolved&&Model.CrewComfort?1:0);
    }
    public string Objective
    {
        get {
            if(Model==null)return Error;
            var s=Model.Capture();
            if(s.emergencyResolved)return "Вернитесь к панорамному окну: экипаж ждёт отчёт о смене.";
            if(s.anomaly)return "Аномалия изменила условия. Пересмотрите план в Генераторной. Для усиления обхода нужен предохранитель и щиток.";
            if(!s.faultConfirmed)return "Поговорите с Инженером. У щитка измерьте цепи и найдите неисправную.";
            if(s.repairMode==0)return "Выберите ремонт с предохранителем или обход. Запасной предохранитель находится в шкафчиках.";
            if(!s.physicalRepairDone)return "Возьмите гаечный ключ и удерживайте ПКМ на щитке.";
            if(!s.normalCommitted)return "Поговорите с Учёным и настройте резерв в Генераторной на нижнем ярусе.";
            return "Помогите остальным: передайте аптечку Медику. Затем проверьте состояние станции.";
        }
    }
    public string EndSummary
    {
        get {
            if(Model==null||!Model.Capture().emergencyResolved)return "Первая глава завершена.\nПродолжение истории запланировано в полной игре.";
            var s=Model.Capture();
            string choice=Model.OutcomeId=="research"?"Приоритет — научные данные.":Model.OutcomeId=="crew"?"Приоритет — условия для экипажа.":Model.OutcomeId=="balanced"?"Удалось сохранить и данные, и условия для экипажа.":"Приоритет — безопасный минимум.";
            return "СМЕНА ЗАВЕРШЕНА\nСтанция стабилизирована. "+choice+"\n"+
                (Model.CrewComfort?"Экипаж: обычный режим.":"Экипаж: экономия света и бытовой энергии.")+"\n"+
                (Model.DataPreserved?"Новые научные наблюдения сохранены.":"Часть новых наблюдений не удалось сохранить.")+"\n"+
                "Питание: жизнь "+s.appliedLife+" · наука "+s.appliedScience+" · охлаждение "+s.appliedCooling+".\nПродолжение истории — в полной игре.";
        }
    }
    public static MaintenanceSnapshot CaptureCurrent()=>Instance&&Instance.Model!=null?Instance.Model.Capture():null;
    public static void RestoreCurrent(MaintenanceSnapshot snapshot)
    {
        var system=Instance;if(!system||system.Definition==null)return;
        if(snapshot==null) {
            bool repaired=GameState.Get("щиток_починен")>0,powered=repaired&&GameState.Get("питание_ок")>0;
            snapshot=new MaintenanceSnapshot{measuredIds=repaired?system.Definition.circuits.Select(c=>c.id).ToArray():Array.Empty<string>(),
                faultConfirmed=repaired,fuseTaken=repaired,repairMode=repaired?1:0,physicalRepairDone=repaired,
                normalCommitted=powered,life=powered?2:0,science=powered?2:0,cooling=powered?1:0,
                appliedLife=powered?2:0,appliedScience=powered?2:0,appliedCooling=powered?1:0,revision=powered?1:0};
        }
        try{system.Model=new MaintenanceModel(system.Definition,snapshot);}
        catch(ArgumentException e){system.Model=new MaintenanceModel(system.Definition);system.LastMessage="Состояние схемы не восстановлено: "+e.Message;Debug.LogWarning("[NTO save] "+system.LastMessage);}
        system.SyncFlags();
        if(GameState.Get("день_завершён")==0) {
            GameState.Set("финал_доступен",0);GameState.Set("нто_смена_началась",1);
            Story.ReplaceWatcher("day1.finale_ready","щиток_починен && аптечка_передана && питание_ок && "+EmergencyFlag);
        }
    }
}

public sealed class NtoSupplyLocker : Interactable
{
    protected override void Awake()
    {
        base.Awake();displayName="Шкафчик с запасными деталями";
        var sprite=GetComponent<SpriteRenderer>();if(sprite){zoneCenter=transform.InverseTransformPoint(sprite.bounds.center);var size=transform.InverseTransformVector(sprite.bounds.size);zoneSize=new Vector2(Mathf.Abs(size.x),Mathf.Abs(size.y));}
    }
    public override string Prompt(HandInventory who)=>"[ПКМ] запасные детали — шкафчик";
    public override void Use(HandInventory who)=>NtoStationPanel.Open(NtoStationPanel.Page.Supplies);
}
