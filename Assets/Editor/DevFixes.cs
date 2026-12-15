// One-off fixes applied while testing (December 2026). Running "2. Build Scenes"
// makes the same result, these only patch the existing assets without a full rebuild.
using UnityEditor;
using UnityEngine;

public static class DevFixes
{
    [MenuItem("Space Explorer/Dev/Fix Rock LOD Groups")]
    public static void fix_rock_lods()
    {
        for (int i = 0; i < 2; i++)
        {
            string path = "Assets/Prefabs/Rock" + i + ".prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            LODGroup own = root.GetComponent<LODGroup>();
            int nested = 0;
            foreach (LODGroup g in root.GetComponentsInChildren<LODGroup>(true))
            {
                if (g != own) nested += 1;
            }
            if (own != null && nested > 0)
            {
                Object.DestroyImmediate(own);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log("[DevFixes] removed the extra LODGroup from " + path);
            }
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
