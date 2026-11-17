using System;
using System.IO;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Рендер общего вида для артбука; сцену и игровое состояние не сохраняет.
public static class NtoCaptureOverview
{
    public static void Export()
    {
        string output=Environment.GetEnvironmentVariable("EH_CAPTURE_ROOT");
        if(string.IsNullOrWhiteSpace(output))throw new InvalidOperationException("Set EH_CAPTURE_ROOT");
        Directory.CreateDirectory(output);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        foreach(var actor in UnityEngine.Object.FindObjectsByType<Actor>(FindObjectsSortMode.None))actor.gameObject.SetActive(false);
        foreach(var player in UnityEngine.Object.FindObjectsByType<HandInventory>(FindObjectsSortMode.None))player.gameObject.SetActive(false);
        foreach(var skin in UnityEngine.Object.FindObjectsByType<SkinSprite>(FindObjectsInactive.Exclude,FindObjectsSortMode.None))
            skin.SendMessage("Awake",SendMessageOptions.DontRequireReceiver);
        var camera=Camera.main;
        var follow=camera.GetComponent<CameraFollow2D>();if(follow)follow.enabled=false;
        var pixels=camera.GetComponent<PixelPerfectCamera>();if(pixels)pixels.enabled=false;
        var rooms=StationLayout.Rooms().Where(r=>r.center.x>=StationLayout.XShluz).ToArray();
        float left=rooms.Min(r=>r.center.x-r.size.x*.5f)-.4f,right=rooms.Max(r=>r.center.x+r.size.x*.5f)+.4f;
        float bottom=rooms.Min(r=>r.center.y)-.4f,top=rooms.Max(r=>r.center.y+r.size.y)+.4f;
        camera.transform.position=new Vector3((left+right)*.5f,(bottom+top)*.5f,-10f);camera.orthographic=true;
        camera.orthographicSize=Mathf.Max((top-bottom)*.5f,(right-left)/8f);
        camera.aspect=4f;
        var texture=new RenderTexture(4096,1024,24,RenderTextureFormat.ARGB32);
        texture.Create();
        var previous=RenderTexture.active;
        try {
            RenderPipeline.SubmitRenderRequest(camera,new UniversalRenderPipeline.SingleCameraRequest{destination=texture});
            RenderTexture.active=texture;
            var image=new Texture2D(texture.width,texture.height,TextureFormat.RGBA32,false);
            image.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);image.Apply();
            File.WriteAllBytes(Path.Combine(output,"station-editor-overview.png"),image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
            Debug.Log("[NTO ART] overview rendered without saving scene");
        }
        finally{RenderTexture.active=previous;texture.Release();UnityEngine.Object.DestroyImmediate(texture);}
    }
}
