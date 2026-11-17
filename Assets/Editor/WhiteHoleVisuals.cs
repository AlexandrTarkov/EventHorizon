using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class WhiteHoleVisuals
{
    [MenuItem("Event Horizon/Art/Prepare white-hole assets")]
    public static void Prepare()
    {
        // Generated artwork is fitted to the existing texture sizes and sprite grid.
        Fit("Assets/Resources/Menu/main_background.png",1672,941,false);
        Fit("Assets/Resources/PixelSkins/window_blackhole.png",166,96,false);
        Fit("Assets/Resources/Menu/title_logo.png",0,0,true);
        GeneratedArt.BlackHoleWindow(true);
        AssetDatabase.SaveAssets();
        Debug.Log("[WHITE VISUALS] Prepared menu, pixel window and procedural fallback.");
    }
    public static void BuildPreviewAndWindows()
    {
        Prepare();
        CommonMouseBuild.WebChecks();
        CommonMouseBuild.Windows();
    }
    static void Fit(string path,int width,int height,bool cropAlpha)
    {
        var input=new Texture2D(2,2,TextureFormat.RGBA32,false);
        if(!input.LoadImage(File.ReadAllBytes(path))) throw new InvalidDataException(path);
        var pixels=input.GetPixels32();int x0=0,y0=0,x1=input.width,y1=input.height;
        if(cropAlpha) {
            x0=input.width;y0=input.height;x1=0;y1=0;
            for(int y=0;y<input.height;y++)for(int x=0;x<input.width;x++)
                if(pixels[y*input.width+x].a>128){x0=Math.Min(x0,x);y0=Math.Min(y0,y);x1=Math.Max(x1,x+1);y1=Math.Max(y1,y+1);}
            if(x1<=x0||y1<=y0) throw new InvalidDataException("Empty title: "+path);
            x0=Math.Max(0,x0-10);y0=Math.Max(0,y0-10);x1=Math.Min(input.width,x1+10);y1=Math.Min(input.height,y1+10);
        }
        if(width<=0)width=x1-x0;if(height<=0)height=y1-y0;
        var output=new Texture2D(width,height,TextureFormat.RGBA32,false);
        var result=new Color32[width*height];
        for(int y=0;y<height;y++)for(int x=0;x<width;x++) {
            int sx=Math.Min(x1-1,x0+(int)((x+.5f)*(x1-x0)/width));
            int sy=Math.Min(y1-1,y0+(int)((y+.5f)*(y1-y0)/height));
            result[y*width+x]=pixels[sy*input.width+sx];
        }
        output.SetPixels32(result);output.Apply(false,false);
        File.WriteAllBytes(path,output.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(output);UnityEngine.Object.DestroyImmediate(input);
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate);
    }
}
