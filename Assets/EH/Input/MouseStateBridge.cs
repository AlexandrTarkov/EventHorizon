#if UNITY_WEBGL
using System;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UI;

public sealed class MouseStateBridge : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void MouseWorldState(string json);
#endif
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { var probe=new GameObject("Mouse state probe"); DontDestroyOnLoad(probe); probe.AddComponent<MouseStateBridge>(); }
    [Serializable] sealed class Control {public string text;public float x,y,w,h;public bool enabled;}
    [Serializable] sealed class Point {public string name;public float x,y,worldX,worldY;public bool held,on;}
    [Serializable] sealed class Value {public string name;public int value;}
    [Serializable] sealed class State {
        public bool menu,locked,reading,moving,typing;public string text,item,page,objective;public int historyIndex,historyCount,slot,fixedPanel;
        public EventHorizon.Maintenance.MaintenanceSnapshot maintenance;public Value[] flags,relations;
        public float x,y,targetX,targetY;public Control[] controls;public Point[] points;
    }
    float next;
    void Update()
    {
        if(Time.unscaledTime<next)return;next=Time.unscaledTime+.2f;
        var inventory=FindFirstObjectByType<HandInventory>();if(!inventory)return;
        var camera=Camera.main;if(!camera)return;
        var body=inventory.transform.Find("Collider");var mouse=inventory.GetComponent<MouseWorldControl>();
        var controls=FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy).Select(b=>{
            var corners=new Vector3[4];((RectTransform)b.transform).GetWorldCorners(corners);
            var low=RectTransformUtility.WorldToScreenPoint(null,corners[0]);var high=RectTransformUtility.WorldToScreenPoint(null,corners[2]);
            var label=b.GetComponentInChildren<Text>();return new Control{text=label?label.text:b.gameObject.name,
                x=(low.x+high.x)/2,y=Screen.height-(low.y+high.y)/2,w=high.x-low.x,h=high.y-low.y,enabled=b.interactable};
        }).ToArray();
        controls=controls.Concat(FindObjectsByType<Text>(FindObjectsSortMode.None)
            .Where(t=>t.gameObject.activeInHierarchy&&t.gameObject.name.StartsWith("Opt"))
            .Select(t=>{var corners=new Vector3[4];t.rectTransform.GetWorldCorners(corners);
                var low=RectTransformUtility.WorldToScreenPoint(null,corners[0]);var high=RectTransformUtility.WorldToScreenPoint(null,corners[2]);
                return new Control{text=t.text,x=(low.x+high.x)/2,y=Screen.height-(low.y+high.y)/2,w=high.x-low.x,h=high.y-low.y,enabled=true};})).ToArray();
        var points=FindObjectsByType<Item2D>(FindObjectsInactive.Include,FindObjectsSortMode.None).Select(i=>{
            Vector3 p=camera.WorldToScreenPoint(i.transform.position);var light=i.GetComponent<FlashlightTool>();
            return new Point{name=i.itemName,x=p.x,y=Screen.height-p.y,worldX=i.transform.position.x,worldY=i.transform.position.y,held=i.Held,on=light&&light.On};
        }).ToList();
        foreach(var target in new[]{new Vector2(17,0),new Vector2(12.8f,0),new Vector2(10,4.55f),new Vector2(14,0),new Vector2(14.2f,1.2f)}){
            var p=camera.WorldToScreenPoint(target);points.Add(new Point{name="point:"+target.x+":"+target.y,x=p.x,y=Screen.height-p.y,worldX=target.x,worldY=target.y});
        }
        foreach(var stair in Stairs.All) {
            var target=(stair.bottom+stair.top)*.5f;var p=camera.WorldToScreenPoint(target);
            points.Add(new Point{name="stair-middle",x=p.x,y=Screen.height-p.y,worldX=target.x,worldY=target.y});
            foreach(var end in new[]{stair.bottom,stair.top}) {
                var q=camera.WorldToScreenPoint(end);points.Add(new Point{name="stair-end",x=q.x,y=Screen.height-q.y,worldX=end.x,worldY=end.y});
            }
        }
        foreach(var target in Interactable.All.Where(t=>t&&t.isActiveAndEnabled)) {
            var world=target.transform.TransformPoint(target.zoneCenter);var p=camera.WorldToScreenPoint(world);
            points.Add(new Point{name=target.GetType().Name+":"+target.displayName,x=p.x,y=Screen.height-p.y,worldX=world.x,worldY=world.y});
        }
        var state=new State{menu=GameMenu.IsOpen,locked=Story.InputLocked,reading=GameUI.Reading,text=StoryUI.DisplayedText,
            typing=StoryUI.Typing,page=NtoStationPanel.CurrentPage,objective=NtoStationSystem.Instance?NtoStationSystem.Instance.Objective:"",
            maintenance=NtoStationSystem.CaptureCurrent(),flags=GameState.Flags.Select(v=>new Value{name=v.Key,value=v.Value}).ToArray(),
            relations=GameState.Relations.Select(v=>new Value{name=v.Key,value=v.Value}).ToArray(),
            historyIndex=StoryUI.HistoryPosition,historyCount=StoryUI.HistoryCount,item=inventory.InHand?inventory.InHand.itemName:"",slot=inventory.ActiveSlot,
            fixedPanel=GameState.Get("mouse_test_fixed"),x=body.position.x,y=body.position.y,moving=mouse&&mouse.Moving,
            targetX=mouse?mouse.Destination.x:0,targetY=mouse?mouse.Destination.y:0,controls=controls,points=points.ToArray()};
#if UNITY_WEBGL && !UNITY_EDITOR
        MouseWorldState(JsonUtility.ToJson(state));
#endif
    }
}
#endif

