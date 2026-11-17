using UnityEngine;
using UnityEngine.SceneManagement;

public static class MouseInputBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        SceneManager.sceneLoaded-=Loaded;
        SceneManager.sceneLoaded+=Loaded;
    }
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        foreach(var inventory in Object.FindObjectsByType<HandInventory>(FindObjectsSortMode.None))
            if(inventory.gameObject.scene==scene&&!inventory.GetComponent<MouseWorldControl>()) inventory.gameObject.AddComponent<MouseWorldControl>();
    }
}
