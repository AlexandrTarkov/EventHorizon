using System;
using System.IO;
using EventHorizon.Maintenance;
using UnityEngine;

public static class NtoDataLoader
{
    public static string Warning { get; private set; }
    public static string Source { get; private set; }
    public static MaintenanceDefinition Load()
    {
        Warning="";
        string path=Path.Combine(Application.streamingAssetsPath,"NTO","maintenance.json");
        if(Application.platform!=RuntimePlatform.WebGLPlayer&&File.Exists(path)) {
            try {
                if(new FileInfo(path).Length>65536) throw new ArgumentException("Файл схемы превышает 64 КБ");
                var external=Parse(File.ReadAllText(path));Source="StreamingAssets/NTO/maintenance.json";return external;
            } catch(Exception e) when(e is ArgumentException||e is IOException||e is UnauthorizedAccessException) {
                Warning="Внешняя схема не принята: "+e.Message+". Используется стандартная схема.";
                Debug.LogWarning("[NTO config] "+Warning);
            }
        }
        var asset=Resources.Load<TextAsset>("NTO/maintenance");
        if(!asset)throw new InvalidDataException("Не найдена стандартная схема станции");
        Source="Resources/NTO/maintenance";return Parse(asset.text);
    }
    static MaintenanceDefinition Parse(string json)
    {
        var definition=JsonUtility.FromJson<MaintenanceDefinition>(json);
        _=new MaintenanceModel(definition);
        return definition;
    }
}
