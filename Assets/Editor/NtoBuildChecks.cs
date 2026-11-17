using System;
using System.Collections.Generic;
using System.IO;
using EventHorizon.Maintenance;
using UnityEngine;

public static class NtoBuildChecks
{
    public static void Validate()
    {
        EhScript.Reload();int commands=0;
        void Check(List<Cmd> block)
        {
            if(block==null)return;
            foreach(var c in block) {
                commands++;
                if(c.kind==CmdKind.If) {
                    if(c.thenBlock==null||c.thenBlock.Count==0)throw new Exception(c.file+":"+c.line+" — пустой @if: проверьте отступы");
                    Check(c.thenBlock);Check(c.elseBlock);
                }
                if(c.kind==CmdKind.Choice) {
                    if(c.options==null||c.options.Count==0)throw new Exception(c.file+":"+c.line+" — нет вариантов выбора");
                    foreach(var option in c.options){Check(option.effects);Check(option.body);}
                }
                if(c.kind!=CmdKind.Command)continue;
                if(c.name=="else")throw new Exception(c.file+":"+c.line+" — @else вне условного блока");
                string target=c.name=="goto"||c.name=="call"?c.rest:null;
                if(c.name=="when") {int arrow=c.rest.IndexOf("->",StringComparison.Ordinal);if(arrow>=0)target=c.rest.Substring(arrow+2).Trim();}
                if(target!=null&&!EhScript.Nodes.ContainsKey(target))throw new Exception(c.file+":"+c.line+" — отсутствует узел "+target);
            }
        }
        foreach(var node in EhScript.Nodes.Values)Check(node.body);
        string resource=Resources.Load<TextAsset>("NTO/maintenance").text;
        string external=File.ReadAllText(Path.Combine(Application.streamingAssetsPath,"NTO/maintenance.json"));
        new MaintenanceModel(JsonUtility.FromJson<MaintenanceDefinition>(resource));
        new MaintenanceModel(JsonUtility.FromJson<MaintenanceDefinition>(external));
        if(resource.Trim()!=external.Trim())throw new Exception("Встроенная и внешняя схемы станции различаются");
        Debug.Log("[NTO CHECK] "+EhScript.Nodes.Count+" nodes, "+commands+" commands, both configurations valid");
    }
}
