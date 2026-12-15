// Developer helper used while testing: saves a picture of the whole screen to
// TestShots/ when the file TestShots/take.txt appears (or from the menu). Editor only,
// not part of the game. Safe to delete.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class DevScreenshot
{
    static double next_check;

    static DevScreenshot()
    {
        EditorApplication.update += watch;
    }

    static string folder()
    {
        return Path.Combine(Directory.GetParent(Application.dataPath).FullName, "TestShots");
    }

    static void watch()
    {
        if (EditorApplication.timeSinceStartup < next_check)
        {
            return;
        }
        next_check = EditorApplication.timeSinceStartup + 0.3;
        string trigger = Path.Combine(folder(), "take.txt");
        if (File.Exists(trigger))
        {
            File.Delete(trigger);
            capture();
        }
    }

    [MenuItem("Space Explorer/Dev/Take Screenshot")]
    static void capture()
    {
        int w = Screen.currentResolution.width;
        int h = Screen.currentResolution.height;
        Color[] px = UnityEditorInternal.InternalEditorUtility.ReadScreenPixel(Vector2.zero, w, h);
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.SetPixels(px);
        tex.Apply();
        Directory.CreateDirectory(folder());
        File.WriteAllBytes(Path.Combine(folder(), "shot_" + DateTime.Now.ToString("HHmmss_fff") + ".png"), tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }
}
