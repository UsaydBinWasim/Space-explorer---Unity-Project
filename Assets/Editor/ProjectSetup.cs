// Step 1 of the project build. Imports the XR Interaction Toolkit samples we use
// (Starter Assets and XR Interaction Simulator) and sets up OpenXR, Android and
// physics settings. Run from the menu "Space Explorer/1. Setup Project" or in batch
// mode with -executeMethod ProjectSetup.run. Safe to run more than once.

using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

public static class ProjectSetup
{
    const string XRI_PACKAGE = "com.unity.xr.interaction.toolkit";
    const string XRI_VERSION = "3.3.2";

    [MenuItem("Space Explorer/1. Setup Project")]
    public static void run()
    {
        import_samples();
        setup_player_settings();
        setup_xr(BuildTargetGroup.Standalone);
        setup_xr(BuildTargetGroup.Android);
        setup_physics_and_time();
        setup_tags_and_layers();
        setup_interaction_layers();
        AssetDatabase.SaveAssets();
        Debug.Log("[ProjectSetup] done");
    }

    static void import_samples()
    {
        string[] wanted = { "Starter Assets", "XR Interaction Simulator" };
        foreach (Sample sample in Sample.FindByPackage(XRI_PACKAGE, XRI_VERSION))
        {
            if (!wanted.Contains(sample.displayName))
            {
                continue;
            }
            if (sample.isImported)
            {
                Debug.Log("[ProjectSetup] sample already imported " + sample.displayName);
                continue;
            }
            bool ok = sample.Import(Sample.ImportOptions.OverridePreviousImports | Sample.ImportOptions.HideImportWindow);
            Debug.Log("[ProjectSetup] import " + sample.displayName + " " + ok);
        }
        AssetDatabase.Refresh();
    }

    static void setup_player_settings()
    {
        PlayerSettings.companyName = "SpaceExplorerTeam";
        PlayerSettings.productName = "Space Explorer";
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.spaceexplorerteam.spaceexplorer");
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan });
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        // Keep rendering when the window loses focus (OpenXR project validation): the
        // Quest system menu or a PC VR overlay would otherwise freeze the head-locked view.
        PlayerSettings.runInBackground = true;
        // New input system only, the XR Interaction Toolkit samples use it.
    }

    static void setup_xr(BuildTargetGroup group)
    {
        XRGeneralSettingsPerBuildTarget per_target;
        EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out per_target);
        if (per_target == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/XR"))
            {
                AssetDatabase.CreateFolder("Assets", "XR");
            }
            per_target = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(per_target, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, per_target, true);
        }
        if (!per_target.HasSettingsForBuildTarget(group))
        {
            per_target.CreateDefaultSettingsForBuildTarget(group);
        }
        if (!per_target.HasManagerSettingsForBuildTarget(group))
        {
            per_target.CreateDefaultManagerSettingsForBuildTarget(group);
        }
        XRGeneralSettings general = per_target.SettingsForBuildTarget(group);
        general.InitManagerOnStart = true;
        XRPackageMetadataStore.AssignLoader(general.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", group);
        EditorUtility.SetDirty(per_target);
        EditorUtility.SetDirty(general);

        OpenXRSettings openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
        if (openxr == null)
        {
            Debug.LogWarning("[ProjectSetup] no OpenXR settings for " + group);
            return;
        }
        openxr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
        int enabled_profiles = 0;
        foreach (var feature in openxr.GetFeatures())
        {
            string type_name = feature.GetType().Name;
            if (type_name == "OculusTouchControllerProfile" ||
                type_name == "MetaQuestTouchPlusControllerProfile" ||
                (group == BuildTargetGroup.Android && type_name == "MetaQuestFeature"))
            {
                feature.enabled = true;
                EditorUtility.SetDirty(feature);
                if (type_name.EndsWith("Profile"))
                {
                    enabled_profiles += 1;
                }
            }
        }
        if (enabled_profiles == 0)
        {
            Debug.LogWarning("[ProjectSetup] no controller profile found for " + group + ". Open Project Settings > XR Plug-in Management > OpenXR and add the Oculus Touch Controller Profile.");
        }
        EditorUtility.SetDirty(openxr);
        // The features are sub assets of the OpenXR package settings; write them now so
        // the enabled flags are kept.
        AssetDatabase.SaveAssetIfDirty(openxr);
    }

    static void setup_physics_and_time()
    {
        // Physics runs at 72 Hz to match the Quest screen (proposal table 6).
        Time.fixedDeltaTime = 1.0f / 72.0f;
        Physics.gravity = new Vector3(0, -9.81f, 0);
    }

    // The Starter Assets teleport interactors aim at interaction layer 31, and XRI's
    // project validation asks for it to be named "Teleport". Flag and Bottle are used
    // by the flag rack and bottle crate sockets.
    static void setup_interaction_layers()
    {
        System.Type t = typeof(UnityEngine.XR.Interaction.Toolkit.XRInteractionManager).Assembly.GetType("UnityEngine.XR.Interaction.Toolkit.InteractionLayerSettings");
        var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy;
        object settings = t.GetProperty("Instance", flags).GetValue(null);
        var set_name = t.GetMethod("SetLayerNameAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        set_name.Invoke(settings, new object[] { 1, "Flag" });
        set_name.Invoke(settings, new object[] { 2, "Bottle" });
        set_name.Invoke(settings, new object[] { 31, "Teleport" });
        EditorUtility.SetDirty((Object)settings);
    }

    static void setup_tags_and_layers()
    {
        var tag_manager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty tags = tag_manager.FindProperty("tags");
        string[] wanted_tags = { "Ground", "Hard", "Wall" };
        foreach (string t in wanted_tags)
        {
            bool found = false;
            for (int i = 0; i < tags.arraySize; i++)
            {
                if (tags.GetArrayElementAtIndex(i).stringValue == t)
                {
                    found = true;
                }
            }
            if (!found)
            {
                tags.InsertArrayElementAtIndex(tags.arraySize);
                tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = t;
            }
        }
        tag_manager.ApplyModifiedPropertiesWithoutUndo();
    }
}
