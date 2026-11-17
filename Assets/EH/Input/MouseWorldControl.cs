using System.Collections.Generic;
using EventHorizon.Input;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[RequireComponent(typeof(HumanoidAnimController),typeof(Ragdoll2D))]
[DefaultExecutionOrder(200)]
public sealed class MouseWorldControl : MonoBehaviour
{
    public bool Moving => steps.Count>0 && index<steps.Count;
    public Vector2 Destination { get; private set; }
    HumanoidAnimController anim;
    Ragdoll2D rag;
    Rigidbody2D body;
    readonly List<Stairs> stairs=new List<Stairs>();
    List<RouteStep> steps=new List<RouteStep>();
    int index,worldMask;
    bool ownsInput,ascending;
    Vector2 lastProgress,lastInput;
    float stuckTime,markerUntil;
    Color markerColor;
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    void Trace(string message) { Debug.Log("[MOUSE ROUTE] "+message); }
    static readonly List<RaycastResult> uiHits=new List<RaycastResult>();

    public static bool PointerOverUI()
    {
        var system=EventSystem.current;var mouse=Mouse.current;
        if(!system||mouse==null) return false;
        uiHits.Clear();
        system.RaycastAll(new PointerEventData(system){position=mouse.position.ReadValue()},uiHits);
        return uiHits.Count>0;
    }
    void Awake()
    {
        anim=GetComponent<HumanoidAnimController>();rag=GetComponent<Ragdoll2D>();
        body=transform.Find("Collider").GetComponent<Rigidbody2D>();
        worldMask=~0;
        foreach(string layerName in new[]{"EH_Player","EH_Limb","EH_Item"}) {
            int layer=LayerMask.NameToLayer(layerName);if(layer>=0) worldMask &= ~(1<<layer);
        }
    }
    Vector2 Feet => body.position-Vector2.up*1.2f;
    public void Cancel()
    {
        steps.Clear();index=0;
        if(ownsInput && anim && anim.externalInput.HasValue && (anim.externalInput.Value-lastInput).sqrMagnitude<.0001f)
            anim.externalInput=null;
        if(ownsInput && anim) {anim.forcedFacing=0;anim.externalStairDescent=null;}
        ownsInput=false;
    }
    void OnDisable() { Cancel(); }
    void Update()
    {
        if(!body||!anim) return;
        if(Story.InputLocked||GameUI.Reading) { Cancel();markerUntil=0;return; }
        var keyboard=Keyboard.current;
        if(keyboard!=null&&(keyboard.aKey.wasPressedThisFrame||keyboard.dKey.wasPressedThisFrame
            ||keyboard.wKey.wasPressedThisFrame||keyboard.sKey.wasPressedThisFrame
            ||keyboard.leftArrowKey.wasPressedThisFrame||keyboard.rightArrowKey.wasPressedThisFrame
            ||keyboard.upArrowKey.wasPressedThisFrame||keyboard.downArrowKey.wasPressedThisFrame)) Cancel();
        var mouse=Mouse.current;
        if(mouse!=null&&mouse.middleButton.wasPressedThisFrame&&!PointerOverUI()&&CameraFollow2D.CursorInGame()) {
            var camera=Camera.main;
            if(camera) {
                Vector2 world=camera.ScreenToWorldPoint(new Vector3(mouse.position.x.ReadValue(),mouse.position.y.ReadValue(),Mathf.Abs(camera.transform.position.z)));
                if(TryGround(world,out Vector2 target)) MoveTo(target);
                else GameUI.Toast("Поставьте метку на полу или лестнице.");
            }
        }
        if(!Moving) return;
        Vector2 feet=Feet;
        var step=steps[index];Vector2 point=new Vector2(step.Target.X,step.Target.Y);
        bool onStairs=step.StairId>=0;
        bool arrived=Mathf.Abs(feet.x-point.x)<.17f && Mathf.Abs(feet.y-point.y)<(onStairs?.30f:.38f);
        if(arrived) {
            Trace("arrived "+index+" feet="+feet);
            index++;
            if(!Moving) { Cancel();markerColor=new Color(.5f,.9f,.75f);markerUntil=Time.unscaledTime+1;return; }
            SetSegment(feet);step=steps[index];point=new Vector2(step.Target.X,step.Target.Y);onStairs=step.StairId>=0;
        }
        float dx=point.x-feet.x;
        float h=Mathf.Abs(dx)<.06f?0:Mathf.Sign(dx)*Mathf.Clamp(Mathf.Abs(dx)*2.5f,.24f,1f);
        // Down is needed to enter through the upper hatch. On the ramp itself,
        // horizontal movement keeps the existing free descent without dropping through it.
        float v=onStairs?(ascending?1f:(feet.y>=stairs[step.StairId].top.y-.12f?-1f:0f)):0;
        lastInput=new Vector2(h,v);anim.externalInput=lastInput;ownsInput=true;
        anim.externalStairDescent=onStairs&&!ascending;
        if(Mathf.Abs(h)>.01f) anim.forcedFacing=h>0?1:-1;
        if(Vector2.Distance(body.position,lastProgress)>.08f) {lastProgress=body.position;stuckTime=0;}
        else stuckTime+=Time.deltaTime;
        if(stuckTime>2.8f) {
            Cancel();markerColor=new Color(.95f,.5f,.35f);markerUntil=Time.unscaledTime+2;
            GameUI.Toast("Путь перекрыт. Откройте дверь или выберите другую точку.");
        }
    }
    void SetSegment(Vector2 feet)
    {
        var step=steps[index];
        ascending=step.Target.Y>feet.y+.05f || (step.StairId>=0&&step.Target.Y>=stairs[step.StairId].top.y-.05f);
        Trace("segment "+index+" target="+step.Target.X+","+step.Target.Y+" stair="+step.StairId+" up="+ascending+" feet="+feet);
        lastProgress=body.position;stuckTime=0;
    }
    public bool MoveTo(Vector2 target)
    {
        Cancel();stairs.Clear();var links=new List<StairConnection>();
        foreach(var s in Stairs.All) if(s) {
            int id=stairs.Count;stairs.Add(s);
            links.Add(new StairConnection(id,new NavPoint(s.bottom.x,s.bottom.y),new NavPoint(s.top.x,s.top.y)));
        }
        Vector2 feet=Feet;
        steps=MouseRoutePlanner.Plan(new NavPoint(feet.x,feet.y),new NavPoint(target.x,target.y),links,CanWalk);
        // The existing physical stairs can only be mounted from their front.
        // A route approaching underneath the ramp must first clear its foot.
        var staged=new List<RouteStep>();var previous=new NavPoint(feet.x,feet.y);
        foreach(var step in steps) {
            if(step.StairId>=0) {
                var stair=stairs[step.StairId];
                if(step.Target.Y>previous.Y+.3f&&previous.Y<stair.bottom.y+.3f) {
                    var approach=new NavPoint(stair.bottom.x-stair.Ascend*.55f,stair.bottom.y);
                    if(staged.Count>0&&staged[staged.Count-1].StairId<0) staged[staged.Count-1]=new RouteStep(approach,-1);
                    else staged.Add(new RouteStep(approach,-1));
                }
            }
            staged.Add(step);
            if(step.StairId>=0&&step.Target.Y>previous.Y+.3f) {
                var stair=stairs[step.StairId];
                if(Mathf.Abs(step.Target.Y-stair.top.y)<.1f) {
                    var exit=new NavPoint(stair.top.x+stair.Ascend*.65f,stair.top.y);
                    staged.Add(new RouteStep(exit,step.StairId));
                    if(staged.Count>0&&step.Equals(steps[steps.Count-1])) staged.Add(new RouteStep(step.Target,-1));
                }
            }
            else if(step.StairId>=0&&step.Target.Y<previous.Y-.3f) {
                var stair=stairs[step.StairId];
                if(Mathf.Abs(step.Target.Y-stair.bottom.y)<.1f) {
                    var exit=new NavPoint(stair.bottom.x-stair.Ascend*.55f,stair.bottom.y);
                    staged.Add(new RouteStep(exit,step.StairId));
                    if(step.Equals(steps[steps.Count-1])) staged.Add(new RouteStep(step.Target,-1));
                }
            }
            previous=step.Target;
        }
        steps=staged;
        Trace("planned "+steps.Count+" from="+feet+" goal="+target);
        Destination=target;index=0;markerUntil=Time.unscaledTime+2;
        if(steps.Count==0) {
            bool close=Vector2.Distance(feet,target)<.25f;
            markerColor=close?new Color(.5f,.9f,.75f):new Color(.95f,.5f,.35f);
            if(!close) GameUI.Toast("До этой точки нет прохода. Поставьте метку на доступной палубе.");
            return close;
        }
        markerColor=new Color(.85f,.95f,.9f);SetSegment(feet);return true;
    }
    bool CanWalk(NavPoint a,NavPoint b)
    {
        // Наличие пола не означает наличие прохода: над основной палубой
        // есть крыши соседних отсеков, отделённые сплошными переборками.
        float length=Mathf.Abs(b.X-a.X);
        if(length>.02f) {
            var obstacles=Physics2D.BoxCastAll(new Vector2(a.X,a.Y+1.45f),new Vector2(.45f,2.5f),0f,
                new Vector2(Mathf.Sign(b.X-a.X),0f),length,worldMask);
            foreach(var hit in obstacles)
                if(hit.collider&&!hit.collider.isTrigger&&!hit.collider.GetComponentInParent<Stairs>())return false;
        }
        int count=Mathf.Max(1,Mathf.CeilToInt(Mathf.Abs(a.X-b.X)/.45f));
        for(int i=0;i<=count;i++) {
            float x=Mathf.Lerp(a.X,b.X,i/(float)count);
            var hits=Physics2D.RaycastAll(new Vector2(x,a.Y+.4f),Vector2.down,.8f,worldMask);
            bool floor=false;
            foreach(var hit in hits)
                if(hit.collider&&!hit.collider.isTrigger&&hit.normal.y>.5f&&Mathf.Abs(hit.point.y-a.Y)<.27f) {floor=true;break;}
            if(!floor) return false;
        }
        return true;
    }
    bool TryGround(Vector2 world,out Vector2 target)
    {
        var hits=Physics2D.RaycastAll(world+Vector2.up*.1f,Vector2.down,3.2f,worldMask);
        foreach(var hit in hits) {
            if(!hit.collider||hit.collider.isTrigger||hit.normal.y<.5f) continue;
            target=hit.point;
            var stair=hit.collider.GetComponentInParent<Stairs>();
            if(stair) target.y=stair.SurfaceYAt(target.x);
            return true;
        }
        target=default;return false;
    }
    void OnGUI()
    {
        if(!body||Story.InputLocked||GameUI.Reading||(!Moving&&Time.unscaledTime>markerUntil)) return;
        var camera=Camera.main;if(!camera) return;
        Vector3 p=camera.WorldToScreenPoint(Destination);if(p.z<0) return;
        float x=p.x,y=Screen.height-p.y-7,scale=Mathf.Max(.8f,Screen.height/900f);
        var previous=GUI.color;GUI.color=markerColor;
        GUI.DrawTexture(new Rect(x-9*scale,y-2*scale,18*scale,4*scale),Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(x-2*scale,y-9*scale,4*scale,18*scale),Texture2D.whiteTexture);
        GUI.color=previous;
    }
}
