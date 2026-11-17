#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Один пункт меню вместо трёх шагов: станция -> персонаж -> сохранить сцену.
// Порядок важен (персонажу нужна готовая станция), поэтому всегда в таком порядке.
public static class RebuildAll
{
    [MenuItem("Event Horizon/Rebuild All (Station + Humanoid + Save)")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Event Horizon: пересборка только вне Play."); return; }
        StationBuilder.Build();
        HumanoidBuilder.Build();
        EditorSceneManager.SaveOpenScenes();
        Debug.Log("Event Horizon: мир пересобран и сцена сохранена.");
    }
}
#endif
