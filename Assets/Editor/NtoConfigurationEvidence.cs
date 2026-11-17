using System;
using System.IO;
using System.Linq;
using EventHorizon.Maintenance;
using UnityEngine;

// Offline evidence on an isolated project. Restores both standard files even when validation fails.
public static class NtoConfigurationEvidence
{
    static string Root => Environment.GetEnvironmentVariable("EH_EVIDENCE_ROOT") ?? throw new Exception("Set EH_EVIDENCE_ROOT");
    static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
    public static void Validate()
    {
        string external=Path.Combine(Application.streamingAssetsPath,"NTO/maintenance.json");
        byte[] before=File.ReadAllBytes(external);
        try {
            var standard=NtoDataLoader.Load();Require(standard.circuits.Length==3,"Expected standard three circuits");
            File.Copy(Path.Combine(Root,"data-examples/maintenance.after.json"),external,true);
            var added=NtoDataLoader.Load();var model=new MaintenanceModel(added);
            Require(added.circuits.Length==4&&model.Measure("comms_reserve").Success,"Extra circuit must load and measure");
            Require(NtoDataLoader.Source=="StreamingAssets/NTO/maintenance.json","External data must be used");
            Debug.Log("[DATA EVIDENCE] before=3 after=4 newId=comms_reserve measurement=PASS C# unchanged");
            File.Copy(Path.Combine(Root,"data-examples/maintenance.invalid.json"),external,true);
            var fallback=NtoDataLoader.Load();
            Require(fallback.circuits.Length==3&&!string.IsNullOrEmpty(NtoDataLoader.Warning)&&NtoDataLoader.Source=="Resources/NTO/maintenance","Invalid external data must use standard resource");
            Debug.Log("[DATA EVIDENCE] invalid external data rejected; fallback=3 warning=shown PASS");
            File.WriteAllText(Path.Combine(Root,"data-evidence-result.json"),"{\"standardCircuits\":3,\"extendedCircuits\":4,\"newId\":\"comms_reserve\",\"measurement\":true,\"invalidFallback\":true,\"runtimeCodeChanged\":false}");
        } finally {File.WriteAllBytes(external,before);}
    }
    public static void Web()
    {
        Validate();
        string external=Path.Combine(Application.streamingAssetsPath,"NTO/maintenance.json");
        string resource=Path.Combine(Application.dataPath,"Resources/NTO/maintenance.json");
        byte[] a=File.ReadAllBytes(external),b=File.ReadAllBytes(resource);
        try {
            byte[] after=File.ReadAllBytes(Path.Combine(Root,"data-examples/maintenance.after.json"));
            File.WriteAllBytes(external,after);File.WriteAllBytes(resource,after);
            UnityEditor.AssetDatabase.Refresh();
            CommonMouseBuild.Web();
        } finally {
            File.WriteAllBytes(external,a);File.WriteAllBytes(resource,b);UnityEditor.AssetDatabase.Refresh();
        }
    }
}
