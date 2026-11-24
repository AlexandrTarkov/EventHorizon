using System;
using System.IO;
using System.Text;
using EventHorizon.Maintenance;
using UnityEditor;
using UnityEngine;

public sealed class MaintenanceConfigEditor : EditorWindow
{
    MaintenanceDefinition draft;
    Vector2 scroll;
    string inputError;
    string validationError;
    string exportMessage;

    [MenuItem("Event Horizon/Настройка резерва станции")]
    static void Open() => GetWindow<MaintenanceConfigEditor>("Резерв станции");

    void OnEnable()
    {
        minSize = new Vector2(490, 420);
        LoadDefault();
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox("Измените резерв и цепи, проверьте результат и экспортируйте отдельный JSON для тестовой сборки Windows.", MessageType.Info);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Открыть JSON")) Import();
            if (GUILayout.Button("Загрузить стандарт")) LoadDefault();
        }

        if (!string.IsNullOrEmpty(inputError)) EditorGUILayout.HelpBox(inputError, MessageType.Error);
        if (draft == null) return;

        using (var view = new EditorGUILayout.ScrollViewScope(scroll))
        {
            scroll = view.scrollPosition;
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.LabelField("Баланс ремонта", EditorStyles.boldLabel);
            draft.fullCapacity = EditorGUILayout.IntField("Резерв с предохранителем", draft.fullCapacity);
            draft.bypassCapacity = EditorGUILayout.IntField("Резерв на обходе", draft.bypassCapacity);
            EditorGUILayout.LabelField("Потеря после аномалии", draft.anomalyLoss.ToString());

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Диагностические цепи", EditorStyles.boldLabel);
            int removedIndex = -1;
            for (int i = 0; i < draft.circuits.Length; i++)
            {
                var circuit = draft.circuits[i];
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    circuit.id = EditorGUILayout.TextField("ID", circuit.id);
                    circuit.label = EditorGUILayout.TextField("Подпись", circuit.label);
                    circuit.voltage = EditorGUILayout.FloatField("Напряжение, В", circuit.voltage);
                    circuit.faulty = EditorGUILayout.Toggle("Неисправна", circuit.faulty);
                    circuit.continuity = !circuit.faulty;
                    using (new EditorGUI.DisabledScope(draft.circuits.Length <= 2))
                        if (GUILayout.Button("Удалить цепь")) removedIndex = i;
                }
            }
            if (removedIndex >= 0)
            {
                var circuits = new System.Collections.Generic.List<CircuitDefinition>(draft.circuits);
                circuits.RemoveAt(removedIndex);
                draft.circuits = circuits.ToArray();
                GUI.changed = true;
            }
            using (new EditorGUI.DisabledScope(draft.circuits.Length >= 8))
                if (GUILayout.Button("Добавить исправную цепь"))
                {
                    AddCircuit(draft);
                    GUI.changed = true;
                }
            if (EditorGUI.EndChangeCheck()) ValidateDraft();
        }

        if (validationError == null)
        {
            EditorGUILayout.HelpBox(
                $"Схема допустима. После аномалии: с предохранителем {draft.fullCapacity - draft.anomalyLoss} ед., на обходе {draft.bypassCapacity - draft.anomalyLoss} ед.",
                MessageType.Info);
        }
        else EditorGUILayout.HelpBox(validationError, MessageType.Error);

        using (new EditorGUI.DisabledScope(validationError != null))
            if (GUILayout.Button("Экспортировать проверенный JSON")) Export();
        if (!string.IsNullOrEmpty(exportMessage)) EditorGUILayout.HelpBox(exportMessage, MessageType.Info);
    }

    void ValidateDraft()
    {
        exportMessage = null;
        try
        {
            _ = new MaintenanceModel(draft);
            validationError = null;
        }
        catch (ArgumentException e) { validationError = e.Message; }
    }

    void LoadDefault()
    {
        try
        {
            var resource = Resources.Load<TextAsset>("NTO/maintenance");
            if (!resource) throw new ArgumentException("Стандартная схема не найдена.");
            draft = ParseValidated(resource.text);
            inputError = null;
            ValidateDraft();
        }
        catch (ArgumentException e) { inputError = e.Message; }
    }

    void Import()
    {
        string path = EditorUtility.OpenFilePanel("Открыть схему", "", "json");
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            if (new FileInfo(path).Length > 65536) throw new ArgumentException("Файл схемы превышает 64 КБ.");
            draft = ParseValidated(File.ReadAllText(path));
            inputError = null;
            ValidateDraft();
        }
        catch (Exception e) when (e is ArgumentException || e is IOException || e is UnauthorizedAccessException)
        {
            inputError = "Не удалось открыть схему: " + e.Message;
        }
    }

    void Export()
    {
        string path = EditorUtility.SaveFilePanel("Экспортировать схему", "", "maintenance", "json");
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            WriteValidated(draft, path);
            inputError = null;
            exportMessage = "Схема сохранена: " + path;
        }
        catch (Exception e) when (e is ArgumentException || e is IOException || e is UnauthorizedAccessException)
        {
            inputError = "Не удалось сохранить схему: " + e.Message;
        }
    }

    internal static MaintenanceDefinition ParseValidated(string json)
    {
        var definition = JsonUtility.FromJson<MaintenanceDefinition>(json);
        _ = new MaintenanceModel(definition);
        return definition;
    }

    internal static CircuitDefinition AddCircuit(MaintenanceDefinition definition)
    {
        var circuits = new System.Collections.Generic.List<CircuitDefinition>(definition.circuits);
        int suffix = circuits.Count + 1;
        string id;
        do { id = "reserve_" + suffix++; } while (circuits.Exists(circuit => circuit.id == id));
        var newCircuit = new CircuitDefinition { id = id, label = "Новая цепь", voltage = 24, continuity = true };
        circuits.Add(newCircuit);
        definition.circuits = circuits.ToArray();
        return newCircuit;
    }

    internal static void WriteValidated(MaintenanceDefinition definition, string path)
    {
        _ = new MaintenanceModel(definition);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonUtility.ToJson(definition, true) + "\n", new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
