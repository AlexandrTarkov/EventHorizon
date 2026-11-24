using System;
using System.IO;
using System.Linq;
using EventHorizon.Maintenance;
using UnityEngine;

public static class NtoDesignerEvidence
{
    public static void BuildWebExample()
    {
        string root = Environment.GetEnvironmentVariable("EH_DESIGN_EVIDENCE_ROOT")
            ?? throw new InvalidOperationException("Set EH_DESIGN_EVIDENCE_ROOT");
        string external = Path.Combine(Application.streamingAssetsPath, "NTO/maintenance.json");
        string resource = Path.Combine(Application.dataPath, "Resources/NTO/maintenance.json");
        byte[] standardExternal = File.ReadAllBytes(external);
        byte[] standardResource = File.ReadAllBytes(resource);
        byte[] example = File.ReadAllBytes(Path.Combine(root, "maintenance.balance-and-circuit.json"));
        try
        {
            File.WriteAllBytes(external, example);
            File.WriteAllBytes(resource, example);
            UnityEditor.AssetDatabase.Refresh();
            CommonMouseBuild.Web();
        }
        finally
        {
            File.WriteAllBytes(external, standardExternal);
            File.WriteAllBytes(resource, standardResource);
            UnityEditor.AssetDatabase.Refresh();
        }
    }

    public static void Run()
    {
        string output = Environment.GetEnvironmentVariable("EH_DESIGN_EVIDENCE_ROOT")
            ?? throw new InvalidOperationException("Set EH_DESIGN_EVIDENCE_ROOT to a working directory");
        Directory.CreateDirectory(output);
        string external = Path.Combine(Application.streamingAssetsPath, "NTO/maintenance.json");
        byte[] baseline = File.ReadAllBytes(external);
        string standard = File.ReadAllText(external);
        var draft = MaintenanceConfigEditor.ParseValidated(standard);
        string validFile = Path.Combine(output, "maintenance.balance.json");
        string extendedFile = Path.Combine(output, "maintenance.balance-and-circuit.json");
        string invalidFile = Path.Combine(output, "maintenance.insufficient.json");

        Require(draft.bypassCapacity == 5 && draft.circuits.Length == 3, "Expected the standard station fixture");
        File.WriteAllBytes(Path.Combine(output, "maintenance.before.json"), baseline);
        draft.bypassCapacity = 6;
        MaintenanceConfigEditor.WriteValidated(draft, validFile);
        byte[] validated = File.ReadAllBytes(validFile);

        var additional = MaintenanceConfigEditor.AddCircuit(draft);
        additional.id = "comms_reserve";
        additional.label = "Г — резерв связи";
        MaintenanceConfigEditor.WriteValidated(draft, extendedFile);
        draft.bypassCapacity = 4;
        string rejectMessage = null;
        try { MaintenanceConfigEditor.WriteValidated(draft, validFile); }
        catch (ArgumentException e) { rejectMessage = e.Message; }
        Require(rejectMessage != null && File.ReadAllBytes(validFile).SequenceEqual(validated), "Failed export changed a valid file");
        File.WriteAllText(invalidFile, JsonUtility.ToJson(draft, true));
        Debug.Log("[DESIGN] Invalid draft blocked before writing. " + rejectMessage + ". Previous JSON unchanged.");

        try
        {
            File.Copy(validFile, external, true);
            var balanced = NtoDataLoader.Load();
            var model = new MaintenanceModel(balanced);
            foreach (var circuit in balanced.circuits) Require(model.Measure(circuit.id).Success, "Baseline chain must measure");
            Require(model.ConfirmFault("reserve_relay").Success && model.SelectRepair(2, true).Success && model.CompletePhysicalRepair().Success, "Bypass must work");
            Require(model.Capacity == 6 && model.SetAllocation(2, 2, 1).Success && model.CommitPlan().Success, "New budget must apply");
            Require(model.StartAnomaly().Success && model.Capacity == 4, "New bypass must leave four after anomaly");
            Debug.Log("[DESIGN] Model uses external JSON. Bypass 5 → 6. Post-anomaly 3 → 4.");

            File.Copy(extendedFile, external, true);
            var extended = NtoDataLoader.Load();
            var expanded = new MaintenanceModel(extended);
            Require(extended.circuits.Length == 4 && expanded.Measure("comms_reserve").Success, "Fourth circuit must measure");
            Debug.Log("[DESIGN] Added fourth circuit via data. Measurement of comms_reserve succeeded.");

            File.Copy(invalidFile, external, true);
            var fallback = NtoDataLoader.Load();
            Require(NtoDataLoader.Source == "Resources/NTO/maintenance" && fallback.circuits.Length == 3
                && fallback.bypassCapacity == 5 && !string.IsNullOrEmpty(NtoDataLoader.Warning), "Invalid external file must fall back");
            Debug.Log("[DESIGN] Invalid external JSON rejected. Standard scheme restored: three circuits, bypass five.");
        }
        finally { File.WriteAllBytes(external, baseline); }
        Debug.Log("[DESIGN] PASS: production validator, export integrity, balance, data-only circuit and fallback.");
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
