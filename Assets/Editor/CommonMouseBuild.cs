using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CommonMouseBuild
{
    const string MainScene="Assets/Scenes/SampleScene.unity";
    static string Output => Environment.GetEnvironmentVariable("EH_COMMON_BUILD_ROOT")??Path.GetFullPath(Path.Combine(Application.dataPath,"../Builds"));
    static void Configure()
    {
        NtoBuildChecks.Validate();
        PlayerSettings.companyName="DefaultCompany";PlayerSettings.productName="Event Horizon";
        PlayerSettings.bundleVersion="0.5.1";
        PlayerSettings.defaultScreenWidth=1600;PlayerSettings.defaultScreenHeight=900;
        PlayerSettings.runInBackground=true;
        EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(MainScene,true)};
    }
    [MenuItem("Event Horizon/Build common game/Windows")]
    public static void Windows()
    {
        Configure();
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
        Build(MainScene,Path.Combine(Output,"Event-Horizon-Windows/Event Horizon.exe"),BuildTarget.StandaloneWindows64);
    }
    [MenuItem("Event Horizon/Build common game/Web")]
    public static void Web()
    {
        Configure();WebOptions();Build(MainScene,Path.Combine(Output,"web-story"),BuildTarget.WebGL);
    }
    public static void WebBoth() { WebChecks(); Web(); }
    public static void WebChecks()
    {
        Configure();WebOptions();
        EditorSceneManager.OpenScene(MainScene);
        foreach(var director in UnityEngine.Object.FindObjectsByType<DayDirector>(FindObjectsInactive.Include,FindObjectsSortMode.None)) director.autoStart=false;
        foreach(var actor in UnityEngine.Object.FindObjectsByType<Actor>(FindObjectsInactive.Include,FindObjectsSortMode.None)) UnityEngine.Object.DestroyImmediate(actor.gameObject);
        var player=UnityEngine.Object.FindFirstObjectByType<HandInventory>();
        var body=player.transform.Find("Collider");player.transform.position+=new Vector3(12.8f,1.21f,0)-body.position;
        foreach(var item in UnityEngine.Object.FindObjectsByType<Item2D>(FindObjectsInactive.Include,FindObjectsSortMode.None)) {
            if(item.itemName=="Гаечный ключ") item.transform.position=new Vector3(13.4f,.12f,0);
            if(item.itemName=="Фонарик") item.transform.position=new Vector3(15.2f,.12f,0);
        }
        var panel=EHEditorVisuals.Panel(null,"Mouse repair check",new Vector2(14.2f,1.2f),new Vector2(.8f,1.1f),Color.white,2,"prop_wallbox",false,StationArt.WallBox());
        var repair=panel.gameObject.AddComponent<Repairable>();repair.displayName="Проверка управления";
        repair.zoneCenter=Vector2.zero;repair.zoneSize=new Vector2(.8f,1.1f);repair.seconds=2;
        repair.requireTool="Гаечный ключ";repair.doneFlag="mouse_test_fixed";repair.indicator=panel;
        const string checkScene="Assets/Scenes/MouseControlsCheck.unity";
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),checkScene);
        PlayerSettings.companyName="EventHorizonChecks";
        Build(checkScene,Path.Combine(Output,"web-checks"),BuildTarget.WebGL);
    }
    static void WebOptions() { PlayerSettings.WebGL.compressionFormat=WebGLCompressionFormat.Disabled;PlayerSettings.WebGL.dataCaching=false; }
    static void Build(string scene,string output,BuildTarget target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{scene},locationPathName=output,target=target,options=BuildOptions.None});
        if(report.summary.result!=BuildResult.Succeeded) throw new Exception("Mouse build failed: "+report.summary.result);
        Debug.Log("[COMMON MOUSE] BUILD OK "+output);
    }
}

