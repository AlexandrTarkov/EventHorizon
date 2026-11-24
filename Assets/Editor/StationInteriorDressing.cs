using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class StationInteriorDressing
{
    const string GroupName = "Оформление отсека";
    const string AssetRoot = "Assets/Art/StationInterior/";

    [MenuItem("Event Horizon/Refresh station interiors")]
    public static void RefreshScene()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        var station = GameObject.Find("Station");
        if (!station) throw new System.InvalidOperationException("В сцене нет станции");
        Apply(station.transform);
        if (!EditorSceneManager.SaveScene(scene))
            throw new System.InvalidOperationException("Не удалось сохранить оформление станции");
    }

    public static void Apply(Transform station)
    {
        foreach (var room in station.GetComponentsInChildren<Room>())
        {
            var profile = room.roomName switch
            {
                "Шлюз" => ("air", .60f, .40f, 1.1f, 2.4f),
                "Служебный" => ("ops", .28f, .25f, 1.4f, 2.6f),
                "Жилой" => ("crew", .44f, .56f, 1.07f, 3.0f),
                "Лаборатория" => ("lab", .62f, .58f, 1.60f, 3.4f),
                "Склад" => ("store", .58f, .65f, .88f, 2.6f),
                "Инженерный" => ("eng", .44f, .55f, 1.47f, 2.55f),
                "Медотсек" => ("med", .50f, .27f, 1.48f, 2.65f),
                "Обзорная" => ("obs", .48f, .49f, 1.67f, 3.30f),
                "Кафетерий" => ("mess", .46f, .30f, 1.12f, 3.2f),
                "Купол" => ("dome", .43f, .51f, 1.75f, 2.8f),
                "Генераторная" => ("pwr", .61f, .48f, 1.5f, 3.0f),
                _ => (null, 0f, 0f, 0f, 0f)
            };
            if (profile.Item1 == null) continue;
            var previous = room.transform.Find(GroupName);
            if (previous) Object.DestroyImmediate(previous.gameObject);

            var group = new GameObject(GroupName).transform;
            group.SetParent(room.transform, false);
            Rect bounds = room.Inner;
            var (asset, signX, propX, propHeight, propWidth) = profile;
            Place(group, asset + "-sign", new Vector2(bounds.xMin + bounds.width * signX, bounds.yMin + 3.04f), 1.70f);
            Place(group, asset, new Vector2(bounds.xMin + bounds.width * propX, bounds.yMin + propHeight), propWidth);
        }
    }

    static void Place(Transform group, string asset, Vector2 center, float width)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(AssetRoot + asset + ".png");
        if (!sprite) throw new System.InvalidOperationException("Отсутствует интерьерный спрайт " + asset);
        float height = width * sprite.rect.height / sprite.rect.width;
        var renderer = EHEditorVisuals.Panel(group, asset, center, new Vector2(width, height), Color.white, -1, art: sprite);
        renderer.transform.position = new Vector3(center.x, center.y, .035f);
    }
}
