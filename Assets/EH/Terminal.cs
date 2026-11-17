using UnityEngine;

// Всё, что читают: терминал, записка, табличка. Страницы листаются по [E].
// Реплики персонажей тоже пишутся сюда: «Имя: текст» на странице.
public class Terminal : Interactable
{
    public string title = "Терминал";
    [TextArea(2, 8)] public string[] pages = { "..." };

    void Reset()
    {
        displayName = "Терминал";
        verb = "читать";
        zoneSize = new Vector2(1.6f, 2f);
    }

    [Header("Текст из файла (world.txt): ключ узла. Пусто — берутся страницы выше")]
    public string textKey = "";

    [Header("Питание")]
    public bool needsPower = true;     // без питания сети экран не включается

    public override void Use(HandInventory who)
    {
        if (needsPower && !PowerGrid.Powered)
        {
            GameUI.Toast("Нет питания — экран не включается");
            return;
        }
        var fromFile = string.IsNullOrEmpty(textKey) ? null : EhScript.GetPages(textKey);
        if (!string.IsNullOrEmpty(textKey) && fromFile == null)
            Debug.LogWarning($"[EH-script] текст «{textKey}» не найден в world*.txt");
        GameUI.Read(string.IsNullOrEmpty(textKey) ? title : EhScript.GetTitle(textKey, title), fromFile ?? pages);
        if (!string.IsNullOrEmpty(readFlag)) GameState.Set(readFlag, 1);
    }

    [Header("Флаг «прочитано» (необязательно)")]
    public string readFlag = "";
}
