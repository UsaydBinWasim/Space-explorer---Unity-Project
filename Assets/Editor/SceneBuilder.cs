// Step 2 of the project build. Makes every material, prefab and scene of the game
// from code: the persistent player (XR Origin from the Starter Assets plus our fade,
// menus and comfort settings), the orbit lobby, the shuttle cockpit and the planet.
// Run from the menu "Space Explorer/2. Build Scenes" or in batch mode with
// -executeMethod SceneBuilder.run. Running it again rebuilds everything, so change
// this file (not the generated scenes) when you want a layout change to stick.
//
// Interactable events are wired as persistent listeners, so they show up in the
// Inspector exactly as if they had been wired by hand.

using System.Collections.Generic;
using System.Reflection;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using UnityEngine.XR.Interaction.Toolkit.Transformers;
using UnityEngine.XR.Interaction.Toolkit.UI;

public static class SceneBuilder
{
    const string SIMULATOR_PREFAB = SAMPLES + "XR Interaction Simulator/XR Interaction Simulator.prefab";
    const string SAMPLES = "Assets/Samples/XR Interaction Toolkit/3.3.2/";
    const string RIG_PREFAB = SAMPLES + "Starter Assets/Prefabs/XR Origin (XR Rig).prefab";
    const string VIGNETTE_PREFAB = SAMPLES + "Starter Assets/TunnelingVignette/TunnelingVignette.prefab";

    // Interaction layers (lab 9). Hands use Default; sockets only take their own layer.
    const int LAYER_DEFAULT = 1 << 0;
    const int LAYER_FLAG = 1 << 1;
    const int LAYER_BOTTLE = 1 << 2;
    const int LAYER_TELEPORT = 1 << 31;

    static Font font;
    static Dictionary<string, Material> materials = new Dictionary<string, Material>();

    [MenuItem("Space Explorer/2. Build Scenes")]
    public static void run()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        materials.Clear();
        make_folder("Assets", "Materials");
        make_folder("Assets", "Prefabs");
        make_folder("Assets", "Resources");
        make_folder("Assets", "Scenes");
        name_interaction_layers();
        QualitySettings.shadowDistance = 20.0f;
        QualitySettings.antiAliasing = 4;

        build_item_prefabs();
        build_persistent_prefab();
        build_lobby();
        build_cockpit();
        build_planet();

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene("Assets/Scenes/Lobby.unity", true),
            new EditorBuildSettingsScene("Assets/Scenes/Cockpit.unity", true),
            new EditorBuildSettingsScene("Assets/Scenes/Planet.unity", true),
        };
        AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity");
        Debug.Log("[SceneBuilder] done");
    }

    // ================================================================ helpers

    static void make_folder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name))
        {
            AssetDatabase.CreateFolder(parent, name);
        }
    }

    static void name_interaction_layers()
    {
        // InteractionLayerSettings is internal in XRI, so name the layers by reflection.
        System.Type t = typeof(XRInteractionManager).Assembly.GetType("UnityEngine.XR.Interaction.Toolkit.InteractionLayerSettings");
        PropertyInfo instance_prop = t.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
        object settings = instance_prop.GetValue(null);
        MethodInfo set_name = t.GetMethod("SetLayerNameAt", BindingFlags.NonPublic | BindingFlags.Instance);
        set_name.Invoke(settings, new object[] { 1, "Flag" });
        set_name.Invoke(settings, new object[] { 2, "Bottle" });
        set_name.Invoke(settings, new object[] { 31, "Teleport" });
        EditorUtility.SetDirty((Object)settings);
    }

    static Material mat(string name, Color color, string shader = "Standard", float smoothness = 0.2f)
    {
        Material m;
        if (materials.TryGetValue(name, out m))
        {
            return m;
        }
        string path = "Assets/Materials/" + name + ".mat";
        m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = Shader.Find(shader);
        m.color = color;
        if (m.HasProperty("_Glossiness"))
        {
            m.SetFloat("_Glossiness", smoothness);
        }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        materials[name] = m;
        return m;
    }

    static Material glow_mat(string name, Color color)
    {
        Material m = mat(name, color);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", color * 1.2f);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        return m;
    }

    static Material transparent_mat(string name, Color color)
    {
        Material m = mat(name, color, "Standard", 0.9f);
        // Standard shader set to Transparent mode.
        m.SetFloat("_Mode", 3);
        m.SetInt("_SrcBlend", (int)BlendMode.One);
        m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.DisableKeyword("_ALPHATEST_ON");
        m.DisableKeyword("_ALPHABLEND_ON");
        m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = 3000;
        return m;
    }

    static GameObject child(string name, Transform parent, Vector3 local_pos)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local_pos;
        return go;
    }

    static GameObject box(string name, Transform parent, Vector3 pos, Vector3 size, Material m, string tag = "Untagged", bool is_static = true)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        go.tag = tag;
        go.isStatic = is_static;
        return go;
    }

    static PhysicsMaterial grip_material()
    {
        string path = "Assets/Materials/grip.physicsMaterial";
        PhysicsMaterial pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
        if (pm == null)
        {
            pm = new PhysicsMaterial("grip");
            AssetDatabase.CreateAsset(pm, path);
        }
        pm.dynamicFriction = 1.0f;
        pm.staticFriction = 1.0f;
        pm.bounciness = 0.0f;
        pm.frictionCombine = PhysicsMaterialCombine.Maximum;
        EditorUtility.SetDirty(pm);
        return pm;
    }

    // A box that is only for looks (no collider).
    static GameObject deco(string name, Transform parent, Vector3 pos, Vector3 size, Material m)
    {
        GameObject go = box(name, parent, pos, size, m);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    // A pipe along the z axis, only for looks.
    static GameObject pipe(string name, Transform parent, Vector3 pos, float radius, float length, Material m)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = new Vector3(90, 0, 0);
        go.transform.localScale = new Vector3(radius * 2.0f, length * 0.5f, radius * 2.0f);
        go.GetComponent<Renderer>().sharedMaterial = m;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.isStatic = true;
        return go;
    }

    static GameObject sphere(string name, Transform parent, Vector3 pos, float diameter, Material m, bool keep_collider)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = Vector3.one * diameter;
        go.GetComponent<Renderer>().sharedMaterial = m;
        if (!keep_collider)
        {
            Object.DestroyImmediate(go.GetComponent<Collider>());
        }
        return go;
    }

    static GameObject model(string name, Transform parent, Vector3 pos, Vector3 euler)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/" + name + ".fbx");
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        return go;
    }

    static GameObject prefab(string name, Transform parent, Vector3 pos, Vector3 euler)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/" + name + ".prefab");
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        if (parent != null)
        {
            go.transform.SetParent(parent, false);
        }
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        return go;
    }

    static GameObject save_prefab(GameObject go, string path)
    {
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return saved;
    }

    static void wire_glow(XRBaseInteractable interactable, HoverGlow glow)
    {
        UnityEventTools.AddPersistentListener(interactable.hoverEntered, glow.on_hover_entered);
        UnityEventTools.AddPersistentListener(interactable.hoverExited, glow.on_hover_exited);
    }

    static XRGrabInteractable make_grab(GameObject go, int layers, Transform attach)
    {
        XRGrabInteractable grab = go.AddComponent<XRGrabInteractable>();
        grab.interactionLayers = layers;
        grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
        grab.throwOnDetach = true;
        grab.throwVelocityScale = 1.0f;
        grab.throwAngularVelocityScale = 0.5f;
        grab.throwSmoothingDuration = 0.15f;
        grab.attachTransform = attach;
        grab.useDynamicAttach = false;
        // Pulled into the hand when grabbed with the ray, instead of hanging at its end.
        grab.farAttachMode = InteractableFarAttachMode.Near;
        HoverGlow glow = go.AddComponent<HoverGlow>();
        wire_glow(grab, glow);
        Throwable throwable = go.AddComponent<Throwable>();
        UnityEventTools.AddPersistentListener(grab.selectEntered, throwable.on_grabbed);
        UnityEventTools.AddPersistentListener(grab.selectExited, throwable.on_released);
        return grab;
    }

    // ---------------------------------------------------------------- UI helpers (lab 6)

    static Canvas make_canvas(string name, Transform parent, Vector3 pos, Vector3 euler, Vector2 pixels, float metres_per_pixel, Color background)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        // The XR ray clicks the canvas through this raycaster (with the XR UI Input Module).
        go.AddComponent<TrackedDeviceGraphicRaycaster>();
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = pixels;
        rt.localPosition = pos;
        rt.localEulerAngles = euler;
        rt.localScale = Vector3.one * metres_per_pixel;
        if (background.a > 0.0f)
        {
            Image bg = go.AddComponent<Image>();
            bg.color = background;
        }
        return canvas;
    }

    static RectTransform rect(GameObject go, Transform parent, float x, float y, float w, float h)
    {
        // x, y are the top left corner in pixels from the parent's top left corner.
        RectTransform rt = go.GetComponent<RectTransform>();
        if (rt == null)
        {
            rt = go.AddComponent<RectTransform>();
        }
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    static Text text(Transform parent, string content, float x, float y, float w, float h, int size, TextAnchor align, Color color)
    {
        GameObject go = new GameObject("Text", typeof(RectTransform));
        rect(go, parent, x, y, w, h);
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.text = content;
        t.fontSize = size;
        t.alignment = align;
        t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    static Button button(Transform parent, string label, float x, float y, float w, float h, out Text label_text)
    {
        GameObject go = new GameObject("Button " + label, typeof(RectTransform));
        rect(go, parent, x, y, w, h);
        Image img = go.AddComponent<Image>();
        img.color = new Color(0.18f, 0.32f, 0.5f, 1.0f);
        Button b = go.AddComponent<Button>();
        ColorBlock colors = b.colors;
        colors.highlightedColor = new Color(0.6f, 0.9f, 1.0f);
        colors.pressedColor = new Color(0.3f, 1.0f, 0.5f);
        b.colors = colors;
        label_text = text(go.transform, label, 0, 0, w, h, 26, TextAnchor.MiddleCenter, Color.white);
        return b;
    }

    static Button button(Transform parent, string label, float x, float y, float w, float h, UnityAction call)
    {
        Text unused;
        Button b = button(parent, label, x, y, w, h, out unused);
        UnityEventTools.AddPersistentListener(b.onClick, call);
        return b;
    }

    // ================================================================ item prefabs

    static void build_item_prefabs()
    {
        // Broken bottle: every shard gets its own Rigidbody and convex collider.
        GameObject broken = new GameObject("BottleBroken");
        GameObject broken_model = model("bottle_broken", broken.transform, Vector3.zero, Vector3.zero);
        foreach (MeshRenderer r in broken_model.GetComponentsInChildren<MeshRenderer>())
        {
            MeshCollider mc = r.gameObject.AddComponent<MeshCollider>();
            mc.convex = true;
            Rigidbody rb = r.gameObject.AddComponent<Rigidbody>();
            rb.mass = 0.05f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }
        GameObject broken_prefab = save_prefab(broken, "Assets/Prefabs/BottleBroken.prefab");

        // Bottle (lab 10: Velocity Tracking, Throw On Detach; lab 9: attach transform).
        GameObject bottle = new GameObject("Bottle");
        model("bottle", bottle.transform, Vector3.zero, Vector3.zero);
        CapsuleCollider cc = bottle.AddComponent<CapsuleCollider>();
        cc.center = new Vector3(0, 0.14f, 0);
        cc.height = 0.28f;
        cc.radius = 0.04f;
        Rigidbody brb = bottle.AddComponent<Rigidbody>();
        brb.mass = 0.4f;
        Transform battach = child("Attach", bottle.transform, new Vector3(0, 0.12f, 0)).transform;
        make_grab(bottle, LAYER_DEFAULT | LAYER_BOTTLE, battach);
        bottle.GetComponent<Throwable>().material_sound = 1;
        Bottle bscript = bottle.AddComponent<Bottle>();
        bscript.broken_prefab = broken_prefab;
        save_prefab(bottle, "Assets/Prefabs/Bottle.prefab");

        // Flag: pivot at the pointed tip.
        GameObject flag = new GameObject("Flag");
        model("flag", flag.transform, Vector3.zero, Vector3.zero);
        CapsuleCollider pole = flag.AddComponent<CapsuleCollider>();
        pole.center = new Vector3(0, 0.72f, 0);
        pole.height = 1.4f;
        pole.radius = 0.025f;
        BoxCollider cloth = flag.AddComponent<BoxCollider>();
        cloth.center = new Vector3(-0.26f, 1.22f, 0);
        cloth.size = new Vector3(0.5f, 0.32f, 0.03f);
        Rigidbody frb = flag.AddComponent<Rigidbody>();
        frb.mass = 0.6f;
        Transform fattach = child("Attach", flag.transform, new Vector3(0, 0.85f, 0)).transform;
        make_grab(flag, LAYER_DEFAULT | LAYER_FLAG, fattach);
        flag.GetComponent<Throwable>().material_sound = 3;
        Flag fscript = flag.AddComponent<Flag>();
        XRGrabInteractable fgrab = flag.GetComponent<XRGrabInteractable>();
        UnityEventTools.AddPersistentListener(fgrab.selectEntered, fscript.on_grabbed);
        UnityEventTools.AddPersistentListener(fgrab.selectExited, fscript.on_released);
        save_prefab(flag, "Assets/Prefabs/Flag.prefab");

        // Alien: talk with the ray (select), it notices you looking at it (gaze, lab 11).
        GameObject alien = new GameObject("Alien");
        GameObject visual = child("Visual", alien.transform, Vector3.zero);
        model("alien", visual.transform, Vector3.zero, Vector3.zero);
        CapsuleCollider acol = alien.AddComponent<CapsuleCollider>();
        acol.center = new Vector3(0, 0.95f, 0);
        acol.height = 1.9f;
        acol.radius = 0.4f;
        Rigidbody arb = alien.AddComponent<Rigidbody>();
        arb.isKinematic = true;
        XRSimpleInteractable asimple = alien.AddComponent<XRSimpleInteractable>();
        asimple.allowGazeInteraction = true;
        asimple.allowGazeSelect = false;
        HoverGlow aglow = alien.AddComponent<HoverGlow>();
        aglow.glow_amount = 0.3f;
        wire_glow(asimple, aglow);
        Alien ascript = alien.AddComponent<Alien>();
        ascript.visual = visual.transform;
        AudioSource hum = alien.AddComponent<AudioSource>();
        hum.playOnAwake = false;
        ascript.hum = hum;
        UnityEventTools.AddPersistentListener(asimple.selectEntered, ascript.on_select);
        UnityEventTools.AddPersistentListener(asimple.hoverEntered, ascript.on_hover_entered);
        UnityEventTools.AddPersistentListener(asimple.hoverExited, ascript.on_hover_exited);
        save_prefab(alien, "Assets/Prefabs/Alien.prefab");

        // Rocks with two levels of detail (far rocks use the simple mesh).
        for (int i = 0; i < 2; i++)
        {
            GameObject rock = new GameObject("Rock" + i);
            GameObject rm = model("rock" + i, rock.transform, Vector3.zero, Vector3.zero);
            // The FBX has a detailed _LOD0 and a rough _LOD1 mesh. The rough one looked
            // like a different rock, so rocks visibly changed shape when walked up to.
            // Only the detailed mesh is used now (it is cheap), and the rock is culled
            // when it gets very small on screen.
            Renderer r0 = rm.transform.Find("rock" + i + "_LOD0").GetComponent<Renderer>();
            Transform lod1 = rm.transform.Find("rock" + i + "_LOD1");
            if (lod1 != null)
            {
                Object.DestroyImmediate(lod1.gameObject);
            }
            LODGroup lod = rm.GetComponentInChildren<LODGroup>(true);
            if (lod == null)
            {
                lod = rock.AddComponent<LODGroup>();
            }
            lod.SetLODs(new[] { new LOD(0.01f, new[] { r0 }) });
            SphereCollider sc = rock.AddComponent<SphereCollider>();
            sc.center = new Vector3(0, 0.18f, 0);
            sc.radius = 0.4f;
            rock.tag = "Hard";
            rock.isStatic = true;
            save_prefab(rock, "Assets/Prefabs/Rock" + i + ".prefab");
        }

        // Plant: no collider, you can walk through it. Culled when far away.
        GameObject plant = new GameObject("Plant");
        GameObject pm = model("plant", plant.transform, Vector3.zero, Vector3.zero);
        LODGroup plod = plant.AddComponent<LODGroup>();
        plod.SetLODs(new[] { new LOD(0.03f, pm.GetComponentsInChildren<Renderer>()) });
        // Not static: it sways and bends (PlantLife).
        PlantLife life = plant.AddComponent<PlantLife>();
        foreach (Transform t in pm.GetComponentsInChildren<Transform>())
        {
            if (t.name.StartsWith("plant_bulb"))
            {
                life.bulb = t;
            }
        }

        // Pebble: a small rock to pick up and throw.
        GameObject pebble = new GameObject("Pebble");
        GameObject pebm = model("rock0", pebble.transform, Vector3.zero, Vector3.zero);
        Transform peb_lod1 = pebm.transform.Find("rock0_LOD1");
        if (peb_lod1 != null)
        {
            Object.DestroyImmediate(peb_lod1.gameObject);
        }
        LODGroup peb_lod = pebm.GetComponentInChildren<LODGroup>(true);
        if (peb_lod != null)
        {
            Object.DestroyImmediate(peb_lod);
        }
        pebm.transform.localScale = Vector3.one * 0.14f;
        SphereCollider pc = pebble.AddComponent<SphereCollider>();
        pc.center = new Vector3(0, 0.025f, 0);
        pc.radius = 0.055f;
        Rigidbody prb = pebble.AddComponent<Rigidbody>();
        prb.mass = 0.3f;
        make_grab(pebble, LAYER_DEFAULT, null);
        pebble.GetComponent<Throwable>().material_sound = 2;
        pebble.tag = "Hard";
        save_prefab(pebble, "Assets/Prefabs/Pebble.prefab");

        // Hopper: a small round critter made of spheres, with big eyes.
        GameObject hopper = new GameObject("Hopper");
        GameObject hvis = child("Visual", hopper.transform, Vector3.zero);
        GameObject hbody = sphere("Body", hvis.transform, new Vector3(0, 0.12f, 0), 0.24f, mat("hopper", new Color(0.36f, 0.42f, 0.3f)), false);
        Material white = mat("eye_white", Color.white, "Standard", 0.6f);
        Material black = mat("eye_black", Color.black, "Standard", 0.9f);
        for (int side = -1; side <= 1; side += 2)
        {
            sphere("Eye", hvis.transform, new Vector3(0.05f * side, 0.2f, 0.08f), 0.08f, white, false);
            sphere("Pupil", hvis.transform, new Vector3(0.055f * side, 0.205f, 0.115f), 0.035f, black, false);
            GameObject foot = sphere("Foot", hvis.transform, new Vector3(0.06f * side, 0.02f, 0.03f), 0.07f, mat("hopper_foot", new Color(0.22f, 0.26f, 0.2f)), false);
            foot.transform.localScale = new Vector3(0.07f, 0.035f, 0.1f);
        }
        hbody.transform.localScale = new Vector3(0.26f, 0.22f, 0.26f);
        SphereCollider hc = hopper.AddComponent<SphereCollider>();
        hc.center = new Vector3(0, 0.12f, 0);
        hc.radius = 0.12f;
        Rigidbody hrb = hopper.AddComponent<Rigidbody>();
        hrb.mass = 0.5f;
        hrb.freezeRotation = true;
        hrb.interpolation = RigidbodyInterpolation.Interpolate;
        Transform hattach = child("Attach", hopper.transform, new Vector3(0, 0.12f, 0)).transform;
        make_grab(hopper, LAYER_DEFAULT, hattach);
        hopper.GetComponent<Throwable>().material_sound = 4;
        Hopper hscript = hopper.AddComponent<Hopper>();
        hscript.visual = hvis.transform;
        save_prefab(hopper, "Assets/Prefabs/Hopper.prefab");

        // Power cell: a heavy glowing capsule. Three of them power the shuttle.
        GameObject cell = new GameObject("PowerCell");
        model("cell", cell.transform, Vector3.zero, Vector3.zero);
        // A box, not a capsule: a capsule lying on its side rolls away forever. The grippy
        // physics material and damping make a thrown cell stop where it lands.
        BoxCollider cellc = cell.AddComponent<BoxCollider>();
        cellc.center = new Vector3(0, 0.12f, 0);
        cellc.size = new Vector3(0.12f, 0.25f, 0.12f);
        cellc.sharedMaterial = grip_material();
        Rigidbody cellrb = cell.AddComponent<Rigidbody>();
        cellrb.mass = 1.2f;
        cellrb.linearDamping = 0.3f;
        cellrb.angularDamping = 3.0f;
        Transform cattach = child("Attach", cell.transform, new Vector3(0, 0.12f, 0)).transform;
        XRGrabInteractable cellgrab = make_grab(cell, LAYER_DEFAULT, cattach);
        cell.GetComponent<Throwable>().material_sound = 3;
        PowerCell pcs = cell.AddComponent<PowerCell>();
        GameObject cglow = child("Glow", cell.transform, new Vector3(0, 0.12f, 0));
        Light cl = cglow.AddComponent<Light>();
        cl.type = LightType.Point;
        cl.color = new Color(0.3f, 0.9f, 1.0f);
        cl.range = 2.5f;
        cl.intensity = 1.0f;
        pcs.glow = cl;
        UnityEventTools.AddPersistentListener(cellgrab.selectEntered, pcs.on_grabbed);
        save_prefab(cell, "Assets/Prefabs/PowerCell.prefab");
        save_prefab(plant, "Assets/Prefabs/Plant.prefab");

        // Floating crystal: grab with two hands to scale it (lab 9: Multiple select mode
        // with a grab transformer). It floats until let go, then falls (lab 10: Force
        // Gravity On Detach).
        GameObject crystal = GameObject.CreatePrimitive(PrimitiveType.Cube);
        crystal.name = "Crystal";
        Object.DestroyImmediate(crystal.GetComponent<BoxCollider>());
        crystal.transform.localScale = Vector3.one;
        GameObject crystal_root = new GameObject("CrystalRoot");
        crystal.transform.SetParent(crystal_root.transform, false);
        crystal.transform.localScale = Vector3.one * 0.25f;
        crystal.transform.localEulerAngles = new Vector3(45, 0, 45);
        crystal.GetComponent<Renderer>().sharedMaterial = glow_mat("crystal", new Color(0.4f, 0.8f, 1.0f));
        BoxCollider cb = crystal_root.AddComponent<BoxCollider>();
        cb.size = Vector3.one * 0.3f;
        Rigidbody crb = crystal_root.AddComponent<Rigidbody>();
        crb.useGravity = false;
        crb.mass = 1.0f;
        XRGrabInteractable cgrab = make_grab(crystal_root, LAYER_DEFAULT, null);
        cgrab.selectMode = InteractableSelectMode.Multiple;
        cgrab.forceGravityOnDetach = true;
        cgrab.useDynamicAttach = true;
        cgrab.addDefaultGrabTransformers = false;
        XRGeneralGrabTransformer transformer = crystal_root.AddComponent<XRGeneralGrabTransformer>();
        transformer.allowTwoHandedScaling = true;
        transformer.minimumScaleRatio = 0.5f;
        transformer.maximumScaleRatio = 3.0f;
        cgrab.startingMultipleGrabTransformers = new List<XRBaseGrabTransformer> { transformer };
        cgrab.startingSingleGrabTransformers = new List<XRBaseGrabTransformer> { transformer };
        crystal_root.name = "Crystal";
        save_prefab(crystal_root, "Assets/Prefabs/Crystal.prefab");
    }

    // ================================================================ persistent player

    static void build_persistent_prefab()
    {
        GameObject root = new GameObject("Persistent");
        root.AddComponent<XRInteractionManager>();
        GameObject es = child("EventSystem", root.transform, Vector3.zero);
        es.AddComponent<EventSystem>();
        es.AddComponent<XRUIInputModule>();

        GameObject rig_asset = AssetDatabase.LoadAssetAtPath<GameObject>(RIG_PREFAB);
        GameObject rig = (GameObject)PrefabUtility.InstantiatePrefab(rig_asset, root.transform);
        XROrigin origin = rig.GetComponent<XROrigin>();
        Transform offset = rig.transform.Find("Camera Offset");
        Camera cam = offset.Find("Main Camera").GetComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 1000.0f;
        cam.tag = "MainCamera";

        // Gaze interactor (lab 11): falls back to head direction without eye tracking.
        offset.Find("Gaze Interactor").gameObject.SetActive(true);
        offset.Find("Gaze Stabilized").gameObject.SetActive(true);

        Transform loco = rig.transform.Find("Locomotion");
        DynamicMoveProvider move = loco.GetComponentInChildren<DynamicMoveProvider>(true);
        move.moveSpeed = 1.4f;
        SnapTurnProvider snap = loco.GetComponentInChildren<SnapTurnProvider>(true);
        snap.turnAmount = 45.0f;
        ContinuousTurnProvider smooth_turn = loco.GetComponentInChildren<ContinuousTurnProvider>(true);
        smooth_turn.turnSpeed = 60.0f;
        JumpProvider jump = loco.GetComponentInChildren<JumpProvider>(true);
        jump.jumpHeight = 0.84f;
        GravityProvider gravity = loco.GetComponentInChildren<GravityProvider>(true);
        TeleportationProvider teleport = loco.GetComponentInChildren<TeleportationProvider>(true);

        // Darkened view edges while moving, turning, teleporting or in the air.
        GameObject vignette_asset = AssetDatabase.LoadAssetAtPath<GameObject>(VIGNETTE_PREFAB);
        GameObject vignette_go = (GameObject)PrefabUtility.InstantiatePrefab(vignette_asset, cam.transform);
        TunnelingVignetteController vignette = vignette_go.GetComponent<TunnelingVignetteController>();
        List<LocomotionVignetteProvider> providers = new List<LocomotionVignetteProvider>();
        // Not jumping or falling: the vignette while in the air felt like a punishment.
        LocomotionProvider[] all = { move, snap, smooth_turn, teleport };
        foreach (LocomotionProvider p in all)
        {
            LocomotionVignetteProvider vp = new LocomotionVignetteProvider();
            vp.locomotionProvider = p;
            vp.enabled = true;
            providers.Add(vp);
        }
        vignette.locomotionVignetteProviders = providers;

        // Black fade sphere around the head.
        Material fade_mat = mat("fade", new Color(0, 0, 0, 1), "SpaceExplorer/Fade");
        GameObject fade = sphere("Fade", cam.transform, Vector3.zero, 1.0f, fade_mat, false);
        fade.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

        // Red view edges when an alien is close (drawn under the black fade).
        GameObject danger = sphere("Danger", cam.transform, Vector3.zero, 0.8f, mat("danger", new Color(0.55f, 0.0f, 0.0f, 1.0f), "SpaceExplorer/Danger"), false);
        danger.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

        // Kidnap message, drawn on top of the black fade.
        Material overlay_text = mat("overlay_text", Color.white, "UI/NoZTest");
        overlay_text.renderQueue = 4100;
        Canvas msg_canvas = make_canvas("Message", cam.transform, new Vector3(0, 0, 1.2f), Vector3.zero, new Vector2(900, 400), 0.0013f, new Color(0, 0, 0, 0));
        Object.DestroyImmediate(msg_canvas.GetComponent<TrackedDeviceGraphicRaycaster>());
        Text msg = text(msg_canvas.transform, "", 0, 0, 900, 400, 40, TextAnchor.MiddleCenter, Color.white);
        msg.material = overlay_text;

        // Dialogue box for aliens (placed at 1 m from the user when shown).
        Canvas dlg = make_canvas("Dialogue", root.transform, Vector3.zero, Vector3.zero, new Vector2(700, 260), 0.0012f, new Color(0.05f, 0.08f, 0.12f, 0.92f));
        Object.DestroyImmediate(dlg.GetComponent<TrackedDeviceGraphicRaycaster>());
        Text dlg_name = text(dlg.transform, "Alien", 20, 12, 660, 50, 34, TextAnchor.UpperLeft, new Color(0.5f, 1.0f, 0.6f));
        Text dlg_text = text(dlg.transform, "...", 20, 64, 660, 180, 30, TextAnchor.UpperLeft, Color.white);

        AudioSource near_audio = cam.gameObject.AddComponent<AudioSource>();
        near_audio.playOnAwake = false;
        near_audio.spatialBlend = 0.0f;

        GameFlow flow = root.AddComponent<GameFlow>();
        flow.origin = origin;
        flow.head = cam;
        Transform left = offset.Find("Left Controller");
        Transform right = offset.Find("Right Controller");
        flow.left_input = left.GetComponent<ControllerInputActionManager>();
        flow.right_input = right.GetComponent<ControllerInputActionManager>();
        flow.move_provider = move;
        flow.jump_provider = jump;
        flow.gravity_provider = gravity;
        flow.vignette = vignette;
        flow.fade_renderer = fade.GetComponent<Renderer>();
        flow.danger_renderer = danger.GetComponent<Renderer>();
        flow.simulator_prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SIMULATOR_PREFAB);
        flow.message_root = msg_canvas.gameObject;
        flow.message_text = msg;
        flow.dialogue_root = dlg.gameObject;
        flow.dialogue_name = dlg_name;
        flow.dialogue_text = dlg_text;
        flow.near_audio = near_audio;

        build_wrist_menu(left, flow);

        save_prefab(root, "Assets/Resources/Persistent.prefab");
    }

    static void build_wrist_menu(Transform left, GameFlow flow)
    {
        GameObject holder = child("WristMenu", left, Vector3.zero);
        WristMenu menu = holder.AddComponent<WristMenu>();
        Canvas c = make_canvas("Panel", holder.transform, new Vector3(0, 0.1f, 0.06f), new Vector3(30, 0, 0), new Vector2(420, 620), 0.0006f, new Color(0.05f, 0.07f, 0.1f, 0.95f));
        menu.panel = c.gameObject;
        Transform p = c.transform;
        text(p, "MENU  (X to close)", 10, 8, 400, 40, 26, TextAnchor.MiddleCenter, new Color(0.6f, 0.9f, 1.0f));
        Button b;
        b = button(p, "Vignette", 20, 55, 380, 50, out menu.vignette_label);
        UnityEventTools.AddPersistentListener(b.onClick, flow.toggle_vignette);
        b = button(p, "Turn", 20, 112, 380, 50, out menu.turn_label);
        UnityEventTools.AddPersistentListener(b.onClick, flow.toggle_turn);
        b = button(p, "Move", 20, 169, 380, 50, out menu.move_label);
        UnityEventTools.AddPersistentListener(b.onClick, flow.toggle_move);
        b = button(p, "Forward", 20, 226, 380, 50, out menu.direction_label);
        UnityEventTools.AddPersistentListener(b.onClick, flow.toggle_hand_relative);
        b = button(p, "Posture", 20, 283, 380, 50, out menu.posture_label);
        UnityEventTools.AddPersistentListener(b.onClick, flow.toggle_seated);
        menu.height_label = text(p, "Height", 20, 340, 380, 40, 24, TextAnchor.MiddleCenter, Color.white);
        button(p, "Lower", 20, 385, 185, 50, flow.height_down);
        button(p, "Higher", 215, 385, 185, 50, flow.height_up);
        button(p, "Reset view", 20, 445, 380, 50, flow.reset_view);
        button(p, "Restart", 20, 505, 185, 50, flow.restart);
        button(p, "Quit", 215, 505, 185, 50, flow.quit);
    }

    // ================================================================ scenes

    static Scene new_scene()
    {
        return EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    static void save_scene(Scene scene, string name)
    {
        // Lighting is live (not baked) by default so the project opens fast. Use
        // "Space Explorer/3. Bake Lighting" to bake it as the proposal describes.
        LightingSettings ls = new LightingSettings();
        ls.name = name + "_lighting";
        ls.bakedGI = false;
        ls.realtimeGI = false;
        string ls_path = "Assets/Scenes/" + name + "_lighting.lighting";
        AssetDatabase.DeleteAsset(ls_path);
        AssetDatabase.CreateAsset(ls, ls_path);
        Lightmapping.lightingSettings = ls;
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/" + name + ".unity");
    }

    static ScenePoint scene_point(float gravity, bool jump, bool skybox, Color background)
    {
        GameObject go = new GameObject("ScenePoint");
        ScenePoint sp = go.AddComponent<ScenePoint>();
        sp.gravity = gravity;
        sp.allow_jump = jump;
        sp.jump_height = 0.84f;
        sp.use_skybox = skybox;
        sp.background = background;
        return sp;
    }

    static Transform spawn(ScenePoint sp, string name, Vector3 pos, float yaw)
    {
        GameObject go = child(name, sp.transform, pos);
        go.transform.localEulerAngles = new Vector3(0, yaw, 0);
        return go.transform;
    }

    static Light sun(Vector3 euler, Color color, float intensity, bool shadows)
    {
        GameObject go = new GameObject("Sun");
        go.transform.eulerAngles = euler;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = color;
        l.intensity = intensity;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        RenderSettings.sun = l;
        return l;
    }

    static Material planet_sky()
    {
        return mat("planet_sky", Color.white, "SpaceExplorer/GradientSky");
    }

    static void planet_atmosphere()
    {
        // Grim: a low, dim red sun behind thick dust, and dark ground.
        Material sky = planet_sky();
        sky.SetColor("_TopColor", new Color(0.06f, 0.04f, 0.05f));
        sky.SetColor("_HorizonColor", new Color(0.36f, 0.16f, 0.1f));
        sky.SetColor("_BottomColor", new Color(0.16f, 0.08f, 0.06f));
        sky.SetColor("_SunColor", new Color(1.0f, 0.35f, 0.15f));
        EditorUtility.SetDirty(sky);
        RenderSettings.skybox = sky;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.26f, 0.13f, 0.09f);
        RenderSettings.fogDensity = 0.03f;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.2f, 0.15f, 0.15f);
    }

    static void teleport_area(GameObject go)
    {
        TeleportationArea area = go.AddComponent<TeleportationArea>();
        area.interactionLayers = LAYER_TELEPORT;
    }

    static void teleport_anchor(Transform parent, string name, Vector3 pos, float yaw)
    {
        GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pad.name = name;
        pad.transform.SetParent(parent, false);
        pad.transform.localPosition = pos + new Vector3(0, 0.01f, 0);
        pad.transform.localScale = new Vector3(0.7f, 0.01f, 0.7f);
        pad.GetComponent<Renderer>().sharedMaterial = glow_mat("teleport_pad", new Color(0.2f, 0.6f, 1.0f));
        // A cylinder's own collider is a capsule, which would be a bump to stand on.
        Object.DestroyImmediate(pad.GetComponent<Collider>());
        pad.AddComponent<BoxCollider>();
        TeleportationAnchor anchor = pad.AddComponent<TeleportationAnchor>();
        anchor.interactionLayers = LAYER_TELEPORT;
        GameObject facing = child("Facing", pad.transform, Vector3.zero);
        facing.transform.localEulerAngles = new Vector3(0, yaw, 0);
        anchor.teleportAnchorTransform = facing.transform;
    }

    static void star_field(Transform parent, bool upper_half, int count)
    {
        GameObject go = new GameObject("Stars", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        StarField sf = go.AddComponent<StarField>();
        sf.upper_half_only = upper_half;
        sf.star_count = count;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat("stars", Color.white, "SpaceExplorer/SkyUnlit");
        go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    // ---------------------------------------------------------------- lobby

    static void build_lobby()
    {
        Scene scene = new_scene();
        RenderSettings.skybox = null;
        RenderSettings.fog = false;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.16f, 0.17f, 0.2f);
        sun(new Vector3(35, 160, 0), new Color(0.7f, 0.75f, 0.9f), 0.6f, true);

        ScenePoint sp = scene_point(9.81f, true, false, Color.black);
        sp.jump_height = 0.5f;
        spawn(sp, "Start", new Vector3(0, 0, 0), 0);

        GameObject room = new GameObject("Room");
        Material floor = mat("lobby_floor", new Color(0.12f, 0.13f, 0.15f));
        Material wall = mat("lobby_wall", new Color(0.38f, 0.4f, 0.43f));
        Material frame = mat("lobby_frame", new Color(0.3f, 0.32f, 0.36f));
        GameObject f = box("Floor", room.transform, new Vector3(0, -0.1f, 0), new Vector3(6, 0.2f, 6), floor, "Ground");
        teleport_area(f);
        box("Ceiling", room.transform, new Vector3(0, 3.1f, 0), new Vector3(6, 0.2f, 6), wall, "Wall");
        box("WallBack", room.transform, new Vector3(0, 1.5f, -3.1f), new Vector3(6, 3, 0.2f), wall, "Wall");
        box("WallLeft", room.transform, new Vector3(-3.1f, 1.5f, 0), new Vector3(0.2f, 3, 6), wall, "Wall");
        box("WallRight", room.transform, new Vector3(3.1f, 1.5f, 0), new Vector3(0.2f, 3, 6), wall, "Wall");
        // Front wall with a big window to space.
        box("WindowSill", room.transform, new Vector3(0, 0.35f, 3.1f), new Vector3(6, 0.7f, 0.2f), wall, "Wall");
        box("WindowTop", room.transform, new Vector3(0, 2.85f, 3.1f), new Vector3(6, 0.5f, 0.2f), wall, "Wall");
        box("WindowPostL", room.transform, new Vector3(-2.0f, 1.6f, 3.1f), new Vector3(0.15f, 2.0f, 0.25f), frame, "Wall");
        box("WindowPostR", room.transform, new Vector3(2.0f, 1.6f, 3.1f), new Vector3(0.15f, 2.0f, 0.25f), frame, "Wall");
        GameObject glass = box("WindowGlass", room.transform, new Vector3(0, 1.6f, 3.1f), new Vector3(6, 2.0f, 0.05f), transparent_mat("window_glass", new Color(0.6f, 0.8f, 1.0f, 0.08f)), "Wall");
        glass.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

        // Floor marker for checking floor height: it should look like it is on the real floor.
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        marker.name = "FloorMarker";
        marker.transform.SetParent(room.transform, false);
        marker.transform.localPosition = new Vector3(0, 0.005f, 0);
        marker.transform.localScale = new Vector3(0.6f, 0.005f, 0.6f);
        marker.GetComponent<Renderer>().sharedMaterial = glow_mat("floor_marker", new Color(1.0f, 0.75f, 0.2f));
        Object.DestroyImmediate(marker.GetComponent<Collider>());

        teleport_anchor(room.transform, "AnchorWindow", new Vector3(1.2f, 0, 2.0f), 0);
        teleport_anchor(room.transform, "AnchorBack", new Vector3(-1.5f, 0, -1.8f), 30);

        // The planet seen from orbit, two moons and stars.
        GameObject space = new GameObject("Space");
        Material planet = mat("planet_from_orbit", new Color(0.85f, 0.45f, 0.3f), "SpaceExplorer/SkyUnlit");
        sphere("Planet", space.transform, new Vector3(-30, -60, 200), 180, planet, false);
        sphere("MoonA", space.transform, new Vector3(80, 40, 260), 14, mat("moon_a", new Color(0.8f, 0.8f, 0.85f), "SpaceExplorer/SkyUnlit"), false);
        sphere("MoonB", space.transform, new Vector3(-90, 55, 300), 8, mat("moon_b", new Color(0.7f, 0.6f, 0.5f), "SpaceExplorer/SkyUnlit"), false);
        star_field(space.transform, false, 900);

        lobby_details(room.transform, frame);

        build_lobby_panel();
        save_scene(scene, "Lobby");
    }

    // Wall ribs, pipes, light strips, a console and crates to climb on.
    static void lobby_details(Transform room, Material frame)
    {
        Material strip = glow_mat("lobby_strip", new Color(0.15f, 0.45f, 0.6f));
        Material lamp = glow_mat("lobby_lamp", new Color(0.8f, 0.85f, 0.9f));
        Material metal = mat("lobby_metal", new Color(0.22f, 0.23f, 0.26f), "Standard", 0.5f);
        Material crate = mat("lobby_crate", new Color(0.3f, 0.26f, 0.2f));
        Material grid = mat("lobby_grid", new Color(0.18f, 0.19f, 0.22f));
        for (int i = -2; i <= 2; i++)
        {
            deco("GridX" + i, room, new Vector3(i, 0.003f, 0), new Vector3(0.03f, 0.006f, 6.0f), grid);
            deco("GridZ" + i, room, new Vector3(0, 0.003f, i), new Vector3(6.0f, 0.006f, 0.03f), grid);
        }
        float[] ribs = { -2.0f, -0.67f, 0.67f, 2.0f };
        foreach (float z in ribs)
        {
            box("RibL", room, new Vector3(-2.95f, 1.5f, z), new Vector3(0.15f, 3.0f, 0.2f), frame, "Wall");
            box("RibR", room, new Vector3(2.95f, 1.5f, z), new Vector3(0.15f, 3.0f, 0.2f), frame, "Wall");
        }
        deco("StripL", room, new Vector3(-2.97f, 0.06f, 0), new Vector3(0.04f, 0.04f, 5.9f), strip);
        deco("StripR", room, new Vector3(2.97f, 0.06f, 0), new Vector3(0.04f, 0.04f, 5.9f), strip);
        deco("StripB", room, new Vector3(0, 0.06f, -2.97f), new Vector3(5.9f, 0.04f, 0.04f), strip);
        pipe("PipeL", room, new Vector3(-2.75f, 2.8f, 0), 0.07f, 6.0f, metal);
        pipe("PipeR", room, new Vector3(2.75f, 2.8f, 0), 0.07f, 6.0f, metal);
        pipe("PipeL2", room, new Vector3(-2.55f, 2.85f, 0), 0.04f, 6.0f, metal);
        for (int i = 0; i < 2; i++)
        {
            float z = i == 0 ? -1.2f : 1.2f;
            deco("CeilingLamp" + i, room, new Vector3(0, 2.98f, z), new Vector3(1.4f, 0.04f, 0.35f), lamp);
            GameObject l = child("LampLight" + i, room, new Vector3(0, 2.7f, z));
            Light light = l.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 5.0f;
            light.intensity = 0.7f;
            light.color = new Color(0.8f, 0.85f, 1.0f);
        }
        // Console along the back wall with a dim screen above it.
        box("Console", room, new Vector3(0, 0.45f, -2.65f), new Vector3(2.2f, 0.9f, 0.7f), metal, "Hard");
        deco("ConsoleScreen", room, new Vector3(0, 1.6f, -2.98f), new Vector3(1.8f, 0.8f, 0.03f), glow_mat("lobby_screen", new Color(0.05f, 0.12f, 0.2f)));
        for (int i = 0; i < 5; i++)
        {
            deco("ConsoleLight" + i, room, new Vector3(-0.8f + i * 0.4f, 0.91f, -2.5f), new Vector3(0.08f, 0.02f, 0.08f), glow_mat(i % 2 == 0 ? "lobby_led_a" : "lobby_led_b", i % 2 == 0 ? new Color(0.9f, 0.5f, 0.1f) : new Color(0.2f, 0.8f, 0.4f)));
        }
        // Crates in the corners, low enough to jump onto.
        box("CrateA", room, new Vector3(-2.4f, 0.3f, -2.3f), new Vector3(0.6f, 0.6f, 0.6f), crate, "Hard");
        box("CrateB", room, new Vector3(-2.4f, 0.8f, -2.3f), new Vector3(0.4f, 0.4f, 0.4f), crate, "Hard");
        box("CrateC", room, new Vector3(2.35f, 0.25f, -2.35f), new Vector3(0.5f, 0.5f, 0.5f), crate, "Hard");
        box("CrateD", room, new Vector3(2.4f, 0.3f, 1.8f), new Vector3(0.6f, 0.6f, 0.6f), crate, "Hard");
    }

    // Ceiling ribs, pipes, a dim light strip, hazard stripes by the door, a side
    // console and lockers.
    static void cockpit_details(Transform cabin, Material dark)
    {
        Material metal = mat("cockpit_metal", new Color(0.2f, 0.2f, 0.22f), "Standard", 0.5f);
        Material strip = glow_mat("cockpit_strip", new Color(0.45f, 0.18f, 0.1f));
        Material yellow = mat("hazard_yellow", new Color(0.75f, 0.55f, 0.05f));
        Material black = mat("hazard_black", new Color(0.05f, 0.05f, 0.05f));
        float[] ribs = { -1.8f, -0.6f, 0.6f, 1.8f };
        foreach (float z in ribs)
        {
            deco("CeilingRib", cabin, new Vector3(0, 2.44f, z), new Vector3(3.6f, 0.12f, 0.15f), dark);
            if (z != -0.6f)                     // the help panel hangs there
            {
                deco("WallRibL", cabin, new Vector3(-1.66f, 1.25f, z), new Vector3(0.08f, 2.5f, 0.12f), dark);
            }
        }
        pipe("PipeL", cabin, new Vector3(-1.55f, 2.3f, 0), 0.05f, 5.0f, metal);
        pipe("PipeL2", cabin, new Vector3(-1.42f, 2.36f, 0), 0.03f, 5.0f, metal);
        pipe("PipeR", cabin, new Vector3(1.55f, 2.3f, 0.6f), 0.05f, 3.8f, metal);
        deco("LightStrip", cabin, new Vector3(0, 2.48f, 0), new Vector3(0.12f, 0.02f, 4.2f), strip);
        for (int i = 0; i < 6; i++)
        {
            deco("Hazard" + i, cabin, new Vector3(1.45f, 0.003f, -1.95f + i * 0.18f), new Vector3(0.5f, 0.006f, 0.09f), i % 2 == 0 ? yellow : black);
        }
        box("SideConsole", cabin, new Vector3(-1.5f, 0.45f, -1.3f), new Vector3(0.4f, 0.9f, 1.2f), metal, "Hard");
        for (int i = 0; i < 4; i++)
        {
            deco("SideLed" + i, cabin, new Vector3(-1.45f, 0.91f, -1.7f + i * 0.25f), new Vector3(0.06f, 0.02f, 0.06f), glow_mat(i % 2 == 0 ? "lobby_led_a" : "cockpit_led_red", i % 2 == 0 ? new Color(0.9f, 0.5f, 0.1f) : new Color(0.9f, 0.1f, 0.05f)));
        }
        box("Lockers", cabin, new Vector3(-0.8f, 1.0f, -2.35f), new Vector3(1.4f, 2.0f, 0.3f), metal, "Hard");
        for (int i = 0; i < 3; i++)
        {
            deco("LockerSeam" + i, cabin, new Vector3(-1.27f + i * 0.47f, 1.0f, -2.19f), new Vector3(0.015f, 1.9f, 0.01f), dark);
        }
    }

    static void build_lobby_panel()
    {
        GameObject holder = new GameObject("SetupPanel");
        LobbyMenu menu = holder.AddComponent<LobbyMenu>();
        Canvas c = make_canvas("Canvas", holder.transform, new Vector3(0, 1.35f, 1.1f), new Vector3(10, 0, 0), new Vector2(1000, 640), 0.0009f, new Color(0.06f, 0.08f, 0.12f, 0.95f));

        GameObject setup = new GameObject("SetupPage", typeof(RectTransform));
        rect(setup, c.transform, 0, 0, 1000, 640);
        menu.setup_page = setup;
        Transform p = setup.transform;
        text(p, "SPACE EXPLORER - Setup", 0, 10, 1000, 60, 44, TextAnchor.MiddleCenter, new Color(0.6f, 0.9f, 1.0f));
        menu.posture_text = text(p, "Mode", 30, 85, 450, 40, 28, TextAnchor.MiddleLeft, Color.white);
        button(p, "Standing", 30, 130, 215, 55, menu.standing);
        button(p, "Seated", 265, 130, 215, 55, menu.seated);
        menu.height_text = text(p, "Height", 30, 200, 450, 90, 24, TextAnchor.UpperLeft, Color.white);
        button(p, "Lower", 30, 295, 215, 55, menu.lower);
        button(p, "Higher", 265, 295, 215, 55, menu.higher);
        button(p, "Reset view", 30, 370, 450, 55, menu.reset_view);
        menu.comfort_text = text(p, "Comfort", 520, 85, 450, 40, 28, TextAnchor.MiddleLeft, Color.white);
        button(p, "High comfort (teleport)", 520, 130, 450, 55, menu.comfort_high);
        button(p, "Medium (walk, snap turn)", 520, 195, 450, 55, menu.comfort_medium);
        button(p, "Low (walk, smooth turn)", 520, 260, 450, 55, menu.comfort_low);
        button(p, "Show controls", 520, 370, 450, 55, menu.show_controls);
        menu.play_text = text(p, "Play with", 30, 440, 330, 55, 24, TextAnchor.MiddleLeft, Color.white);
        button(p, "Headset", 370, 440, 190, 55, menu.play_headset);
        button(p, "Keyboard + mouse", 575, 440, 190, 55, menu.play_desktop);
        button(p, "XR Simulator", 780, 440, 190, 55, menu.play_simulator);
        Button land = button(p, "LAND", 300, 510, 400, 75, menu.land);
        land.GetComponent<Image>().color = new Color(0.15f, 0.55f, 0.25f);
        menu.note_text = text(p, "", 30, 590, 940, 45, 22, TextAnchor.MiddleCenter, new Color(1.0f, 0.85f, 0.4f));

        GameObject controls = new GameObject("ControlsPage", typeof(RectTransform));
        rect(controls, c.transform, 0, 0, 1000, 640);
        menu.controls_page = controls;
        Transform q = controls.transform;
        text(q, "Controls", 0, 10, 1000, 60, 44, TextAnchor.MiddleCenter, new Color(0.6f, 0.9f, 1.0f));
        text(q,
            "Left stick: walk (push forward to teleport in High comfort)\n" +
            "Right stick: turn 45 degrees, push forward to aim a teleport\n" +
            "A button: jump (on the planet)\n" +
            "Grip: grab things, or talk to an alien you point at\n" +
            "Trigger: click menu buttons with the ray\n" +
            "Touch cockpit buttons and switches with the controller tip\n" +
            "X button: open the wrist menu (comfort, reset view, restart, quit)\n" +
            "Grab the floating crystal with both hands to stretch it\n" +
            "Keyboard and mouse: WASD move, Space jump (hold to hop), Shift run, mouse look,\n" +
            "left click use or grab (hold), right click throw, N wrist menu, Esc free mouse",
            40, 80, 920, 380, 28, TextAnchor.UpperLeft, Color.white);
        button(q, "Back", 30, 470, 300, 90, menu.show_setup);
        Button land2 = button(q, "LAND", 600, 470, 370, 90, menu.land);
        land2.GetComponent<Image>().color = new Color(0.15f, 0.55f, 0.25f);
    }

    // ---------------------------------------------------------------- cockpit

    static void build_cockpit()
    {
        Scene scene = new_scene();
        planet_atmosphere();
        sun(new Vector3(12, -30, 0), new Color(1.0f, 0.45f, 0.3f), 0.55f, true);

        ScenePoint sp = scene_point(9.81f, true, true, Color.black);
        sp.jump_height = 0.5f;
        spawn(sp, "Start", new Vector3(0, 0, 0.75f), 0);
        spawn(sp, "FromPlanet", new Vector3(1.05f, 0, -1.5f), -90);

        GameObject cabin = new GameObject("Cabin");
        Material floor = mat("cockpit_floor", new Color(0.22f, 0.23f, 0.26f));
        Material wall = mat("cockpit_wall", new Color(0.42f, 0.43f, 0.45f));
        Material dark = mat("cockpit_dark", new Color(0.15f, 0.16f, 0.18f));
        box("Floor", cabin.transform, new Vector3(0, -0.1f, 0), new Vector3(3.6f, 0.2f, 5.0f), floor, "Ground");
        box("Ceiling", cabin.transform, new Vector3(0, 2.6f, 0), new Vector3(3.6f, 0.2f, 5.0f), wall, "Wall");
        // The walls overlap the floor, the ceiling and each other, so the sun can not
        // shine through thin gaps at the seams (that showed as bright diagonal lines).
        box("WallBack", cabin.transform, new Vector3(0, 1.25f, -2.6f), new Vector3(3.8f, 2.9f, 0.2f), wall, "Wall");
        box("WallLeft", cabin.transform, new Vector3(-1.8f, 1.25f, 0), new Vector3(0.2f, 2.9f, 5.4f), wall, "Wall");
        // Right wall has the door opening at z -2.0 .. -1.0, exactly the door's width.
        box("WallRightA", cabin.transform, new Vector3(1.8f, 1.25f, -2.3f), new Vector3(0.2f, 2.9f, 0.6f), wall, "Wall");
        box("WallRightB", cabin.transform, new Vector3(1.8f, 1.25f, 0.8f), new Vector3(0.2f, 2.9f, 3.6f), wall, "Wall");
        box("WallRightTop", cabin.transform, new Vector3(1.8f, 2.45f, -1.5f), new Vector3(0.2f, 0.5f, 1.2f), wall, "Wall");
        // Front wall with the window onto the planet.
        box("FrontLow", cabin.transform, new Vector3(0, 0.45f, 2.6f), new Vector3(3.8f, 1.1f, 0.2f), dark, "Wall");
        box("FrontTop", cabin.transform, new Vector3(0, 2.4f, 2.6f), new Vector3(3.8f, 0.6f, 0.2f), dark, "Wall");
        box("FrontPostL", cabin.transform, new Vector3(-1.2f, 1.6f, 2.6f), new Vector3(0.12f, 1.3f, 0.25f), dark, "Wall");
        box("FrontPostR", cabin.transform, new Vector3(1.2f, 1.6f, 2.6f), new Vector3(0.12f, 1.3f, 0.25f), dark, "Wall");
        GameObject glass = box("WindowGlass", cabin.transform, new Vector3(0, 1.6f, 2.6f), new Vector3(3.6f, 1.3f, 0.05f), transparent_mat("window_glass", new Color(0.6f, 0.8f, 1.0f, 0.08f)), "Wall");
        glass.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

        // Airlock behind the door. Walking into it takes the user outside.
        box("AirlockFloor", cabin.transform, new Vector3(2.7f, -0.1f, -1.5f), new Vector3(1.6f, 0.2f, 1.4f), floor, "Ground");
        box("AirlockCeiling", cabin.transform, new Vector3(2.7f, 2.3f, -1.5f), new Vector3(1.6f, 0.2f, 1.4f), wall, "Wall");
        box("AirlockWallA", cabin.transform, new Vector3(2.7f, 1.1f, -2.3f), new Vector3(1.6f, 2.4f, 0.2f), wall, "Wall");
        box("AirlockWallB", cabin.transform, new Vector3(2.7f, 1.1f, -0.7f), new Vector3(1.6f, 2.4f, 0.2f), wall, "Wall");
        box("AirlockEnd", cabin.transform, new Vector3(3.6f, 1.1f, -1.5f), new Vector3(0.2f, 2.4f, 1.4f), mat("airlock_end", new Color(0.95f, 0.6f, 0.2f)), "Wall");

        // Lights: a dim main light, a cabin light switch and a red beacon switch.
        GameObject main_light = new GameObject("CabinFill");
        main_light.transform.position = new Vector3(0, 2.3f, 0);
        Light fill = main_light.AddComponent<Light>();
        fill.type = LightType.Point;
        fill.range = 6;
        fill.intensity = 0.8f;
        fill.color = new Color(0.85f, 0.9f, 1.0f);
        GameObject cabin_light_go = new GameObject("CabinLight");
        cabin_light_go.transform.position = new Vector3(0, 2.3f, 1.0f);
        Light cabin_light = cabin_light_go.AddComponent<Light>();
        cabin_light.type = LightType.Point;
        cabin_light.range = 5;
        cabin_light.intensity = 1.6f;
        cabin_light.color = new Color(1.0f, 0.85f, 0.6f);
        cabin_light.enabled = false;
        CockpitPower power = main_light.AddComponent<CockpitPower>();
        power.fill = fill;
        GameObject beacon_go = new GameObject("Beacon");
        beacon_go.transform.position = new Vector3(0, 2.4f, -1.5f);
        Light beacon = beacon_go.AddComponent<Light>();
        beacon.type = LightType.Point;
        beacon.range = 4;
        beacon.intensity = 2.0f;
        beacon.color = new Color(1.0f, 0.1f, 0.05f);
        beacon.enabled = false;

        // Seats on either side, leaving room in the middle.
        model("seat", cabin.transform, new Vector3(-0.75f, 0, 0.35f), Vector3.zero);
        model("seat", cabin.transform, new Vector3(0.75f, 0, 0.35f), Vector3.zero);
        box("SeatBlockL", cabin.transform, new Vector3(-0.75f, 0.45f, 0.3f), new Vector3(0.55f, 0.9f, 0.6f), floor).GetComponent<Renderer>().enabled = false;
        box("SeatBlockR", cabin.transform, new Vector3(0.75f, 0.45f, 0.3f), new Vector3(0.55f, 0.9f, 0.6f), floor).GetComponent<Renderer>().enabled = false;

        // Dashboard. Its sloped top rises from y 0.9 (near edge, z 1.3) to 1.1 (z 1.9).
        GameObject dash = model("dashboard", cabin.transform, new Vector3(0, 0, 1.6f), new Vector3(0, 180, 0));
        BoxCollider dash_col = dash.AddComponent<BoxCollider>();
        dash_col.center = new Vector3(0, 0.45f, 0);
        dash_col.size = new Vector3(2.2f, 0.9f, 0.6f);
        dash.tag = "Hard";

        AudioSource engine = new GameObject("EngineSound").AddComponent<AudioSource>();
        engine.transform.position = new Vector3(0, 0.6f, 2.0f);
        engine.clip = null;
        engine.loop = true;
        engine.playOnAwake = false;
        engine.gameObject.AddComponent<EngineLoop>();
        SoundBank_set_3d(engine);
        power.engine = engine;

        GameObject controls = new GameObject("Controls");
        CockpitScreen screen = build_screen();

        UnityAction<bool> cabin_set = (UnityAction<bool>)System.Delegate.CreateDelegate(typeof(UnityAction<bool>), cabin_light, "set_enabled");
        UnityAction<bool> beacon_set = (UnityAction<bool>)System.Delegate.CreateDelegate(typeof(UnityAction<bool>), beacon, "set_enabled");

        cockpit_button(controls.transform, "horn", false, dash_point(-0.35f, 0.25f), new Color(1.0f, 0.8f, 0.1f), null, null);
        cockpit_button(controls.transform, "ping", false, dash_point(-0.15f, 0.25f), new Color(0.2f, 0.7f, 1.0f), null, null);
        cockpit_button(controls.transform, "scan", false, dash_point(0.05f, 0.25f), new Color(1.0f, 0.3f, 0.9f), null, null);
        // LAUNCH: works only with all three power cells in and the throttle up.
        cockpit_button(controls.transform, "launch", false, dash_point(0.25f, 0.25f), new Color(1.0f, 0.1f, 0.05f), screen.launch, null);
        GameObject lsign = new GameObject("LaunchSign");
        Pose lp = dash_point(0.25f, 0.05f);
        Canvas lc = make_canvas("LaunchLabel", lsign.transform, lp.position + new Vector3(0, 0.012f, 0), new Vector3(71.6f, 0, 0), new Vector2(200, 50), 0.0006f, new Color(0, 0, 0, 0));
        text(lc.transform, "LAUNCH", 0, 0, 200, 50, 40, TextAnchor.MiddleCenter, new Color(1.0f, 0.3f, 0.2f));
        cockpit_button(controls.transform, "cabin_light", true, dash_point(-0.25f, 0.7f), new Color(1.0f, 0.85f, 0.5f), null, cabin_set);
        cockpit_button(controls.transform, "beacon", true, dash_point(-0.1f, 0.7f), new Color(1.0f, 0.15f, 0.1f), null, beacon_set);
        cockpit_button(controls.transform, "screen_off", true, dash_point(0.05f, 0.7f), new Color(0.3f, 1.0f, 0.4f), null, screen.set_power);

        cockpit_lever(controls.transform, true, dash_point(0.55f, 0.45f), engine);
        cockpit_lever(controls.transform, false, dash_point(-0.6f, 0.45f), engine);

        // Door, its button and the exit trigger.
        GameObject door_root = new GameObject("Door");
        door_root.transform.position = new Vector3(1.8f, 0, -1.5f);
        GameObject panel = model("door", door_root.transform, Vector3.zero, new Vector3(0, 90, 0));
        BoxCollider door_col = panel.AddComponent<BoxCollider>();
        door_col.center = new Vector3(0, 1.05f, 0);
        door_col.size = new Vector3(1.0f, 2.1f, 0.12f);
        panel.AddComponent<Rigidbody>().isKinematic = true;
        panel.tag = "Wall";
        ShuttleDoor door = door_root.AddComponent<ShuttleDoor>();
        door.panel = panel.transform;
        door.open_offset = new Vector3(0, 0, 1.05f);
        cockpit_button(controls.transform, "door", false, new Pose(new Vector3(1.68f, 1.2f, -0.75f), Quaternion.Euler(0, 0, 90)), new Color(0.95f, 0.6f, 0.1f), door.toggle, null);
        GameObject sign = new GameObject("DoorSign");
        Canvas sc = make_canvas("DoorSign", sign.transform, new Vector3(1.69f, 1.45f, -0.75f), new Vector3(0, 90, 0), new Vector2(300, 80), 0.001f, new Color(0, 0, 0, 0.6f));
        text(sc.transform, "DOOR", 0, 0, 300, 80, 44, TextAnchor.MiddleCenter, new Color(1.0f, 0.7f, 0.2f));

        GameObject exit = new GameObject("ExitToPlanet");
        exit.transform.position = new Vector3(2.9f, 1.0f, -1.5f);
        BoxCollider exit_col = exit.AddComponent<BoxCollider>();
        exit_col.isTrigger = true;
        exit_col.size = new Vector3(0.9f, 2.0f, 1.2f);
        SceneExit se = exit.AddComponent<SceneExit>();
        se.target_scene = "Planet";
        se.target_spawn = "Start";
        se.needs_open_door = door;

        teleport_anchor(cabin.transform, "AnchorDash", new Vector3(0, 0, 0.75f), 0);
        teleport_anchor(cabin.transform, "AnchorDoor", new Vector3(0.9f, 0, -1.5f), 90);
        GameObject tfloor = box("TeleportFloor", cabin.transform, new Vector3(0, 0.001f, -1.3f), new Vector3(3.2f, 0.002f, 2.2f), floor);
        tfloor.GetComponent<Renderer>().enabled = false;
        teleport_area(tfloor);

        // Help panel on the left wall.
        GameObject help = new GameObject("HelpPanel");
        Canvas hc = make_canvas("Help", help.transform, new Vector3(-1.69f, 1.5f, -0.3f), new Vector3(0, -90, 0), new Vector2(700, 420), 0.0011f, new Color(0.05f, 0.07f, 0.1f, 0.9f));
        text(hc.transform,
            "COCKPIT\n\nThe shuttle has no power. Find 3 power cells outside and put them in the port beside the door. Then push the throttle (right) up and press the red LAUNCH button.\n\nPress the orange DOOR button and walk through the door to go outside. Outside, gravity is only 3.71 m/s2.",
            25, 20, 650, 380, 28, TextAnchor.UpperLeft, Color.white);

        cockpit_details(cabin.transform, dark);

        // Outside, seen through the window.
        GameObject outside = new GameObject("Outside");
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "OutsideGround";
        ground.transform.SetParent(outside.transform, false);
        ground.transform.position = new Vector3(0, -1.6f, 0);
        ground.transform.localScale = new Vector3(40, 1, 40);
        ground.GetComponent<Renderer>().sharedMaterial = ground_mat();
        ground.isStatic = true;
        Random.InitState(5);
        for (int i = 0; i < 25; i++)
        {
            Vector3 pos = new Vector3(Random.Range(-40f, 40f), -1.6f, Random.Range(8f, 70f));
            GameObject item = prefab(i % 3 == 0 ? "Plant" : "Rock" + (i % 2), outside.transform, pos, new Vector3(0, Random.Range(0, 360f), 0));
            item.transform.localScale = Vector3.one * Random.Range(1.0f, 3.0f);
        }
        moons(outside.transform);

        save_scene(scene, "Cockpit");
    }

    static void SoundBank_set_3d(AudioSource s)
    {
        s.spatialBlend = 1.0f;
        s.minDistance = 1.0f;
        s.maxDistance = 15.0f;
        s.rolloffMode = AudioRolloffMode.Logarithmic;
    }

    // A point on the dashboard's sloped top. x across, f from near edge (0) to far (1).
    static Pose dash_point(float x, float f)
    {
        float y = 0.9f + 0.2f * f - 0.012f;
        float z = 1.3f + 0.6f * f;
        return new Pose(new Vector3(x, y, z), Quaternion.Euler(-18.4f, 0, 0));
    }

    static CockpitScreen build_screen()
    {
        GameObject go = new GameObject("StatusScreen");
        CockpitScreen screen = go.AddComponent<CockpitScreen>();
        box("ScreenBack", go.transform, new Vector3(0.3f, 1.35f, 1.97f), new Vector3(0.8f, 0.45f, 0.04f), mat("cockpit_dark", Color.black), "Hard");
        Canvas c = make_canvas("Screen", go.transform, new Vector3(0.3f, 1.35f, 1.945f), new Vector3(0, 0, 0), new Vector2(620, 340), 0.0012f, new Color(0.02f, 0.1f, 0.06f, 1.0f));
        screen.screen_root = c.gameObject;
        screen.text = text(c.transform, "", 20, 15, 580, 320, 32, TextAnchor.UpperLeft, new Color(0.4f, 1.0f, 0.5f));
        return screen;
    }

    static void cockpit_button(Transform parent, string id, bool toggle, Pose pose, Color color, UnityAction on_pressed, UnityAction<bool> on_toggled)
    {
        GameObject root = new GameObject((toggle ? "Switch_" : "Button_") + id);
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(pose.position, pose.rotation);
        GameObject m = model(toggle ? "switch" : "button", root.transform, Vector3.zero, Vector3.zero);
        Transform moving = m.transform.Find(toggle ? "switch_lever" : "button_cap");

        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0, 0.03f, 0);
        col.size = toggle ? new Vector3(0.06f, 0.06f, 0.09f) : new Vector3(0.08f, 0.05f, 0.08f);

        XRSimpleInteractable simple = root.AddComponent<XRSimpleInteractable>();
        // Poke from above (lab 9: Poke Interactor presses buttons by touch).
        XRPokeFilter poke = root.AddComponent<XRPokeFilter>();
        poke.pokeCollider = col;
        PokeThresholdData data = new PokeThresholdData();
        data.pokeDirection = PokeAxis.NegativeY;
        data.interactionDepthOffset = 0.0f;
        data.enablePokeAngleThreshold = true;
        data.pokeAngleThreshold = 60.0f;
        poke.pokeConfiguration = new PokeThresholdDatumProperty(data);

        CockpitButton cb = root.AddComponent<CockpitButton>();
        cb.button_id = id;
        cb.pitch = 0.8f + (id.Length % 5) * 0.1f;
        cb.toggle = toggle;
        cb.moving_part = moving;
        cb.light_renderer = moving.GetComponent<Renderer>();
        cb.on_color = color;
        HoverGlow glow = root.AddComponent<HoverGlow>();
        wire_glow(simple, glow);
        UnityEventTools.AddPersistentListener(simple.selectEntered, cb.press);
        UnityEventTools.AddPersistentListener(simple.selectExited, cb.release);
        if (on_pressed != null)
        {
            UnityEventTools.AddPersistentListener(cb.on_pressed, on_pressed);
        }
        if (on_toggled != null)
        {
            UnityEventTools.AddPersistentListener(cb.on_toggled, on_toggled);
        }
    }

    static void cockpit_lever(Transform parent, bool throttle, Pose pose, AudioSource engine)
    {
        GameObject root = new GameObject(throttle ? "Throttle" : "Joystick");
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(pose.position, pose.rotation);
        GameObject m = model(throttle ? "throttle" : "joystick", root.transform, Vector3.zero, Vector3.zero);
        PrefabUtility.UnpackPrefabInstance(m, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        Transform handle_mesh = m.transform.Find(throttle ? "throttle_handle" : "joystick_stick");

        // The moving part: Rigidbody + joint, so it only moves within its limits.
        GameObject handle = new GameObject("Handle");
        handle.transform.SetParent(root.transform, false);
        handle.transform.localPosition = new Vector3(0, throttle ? 0.03f : 0.05f, 0);
        handle_mesh.SetParent(handle.transform, true);
        Rigidbody rb = handle.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.isKinematic = true;
        CapsuleCollider cc = handle.AddComponent<CapsuleCollider>();
        cc.center = new Vector3(0, 0.12f, 0);
        cc.height = 0.24f;
        cc.radius = 0.035f;
        // No physics joint: CockpitLever turns the handle towards the hand and keeps it
        // within its limits (a joint could not hold it against the grab).

        Transform attach = child("Attach", handle.transform, new Vector3(0, 0.2f, 0)).transform;
        XRGrabInteractable grab = handle.AddComponent<XRGrabInteractable>();
        grab.interactionLayers = LAYER_DEFAULT;
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.throwOnDetach = false;
        grab.trackPosition = false;
        grab.trackRotation = false;
        grab.useDynamicAttach = true;
        grab.attachTransform = attach;
        HoverGlow glow = handle.AddComponent<HoverGlow>();
        wire_glow(grab, glow);
        CockpitLever lever = handle.AddComponent<CockpitLever>();
        lever.is_throttle = throttle;
        lever.max_angle = throttle ? 30.0f : 25.0f;
        lever.engine = engine;
        UnityEventTools.AddPersistentListener(grab.selectEntered, lever.grabbed);
        UnityEventTools.AddPersistentListener(grab.selectExited, lever.released);
    }

    static void moons(Transform parent)
    {
        sphere("MoonA", parent, new Vector3(120, 160, 380), 40, mat("moon_a", new Color(0.8f, 0.8f, 0.85f), "SpaceExplorer/SkyUnlit"), false);
        sphere("MoonB", parent, new Vector3(-200, 110, 300), 22, mat("moon_b", new Color(0.7f, 0.6f, 0.5f), "SpaceExplorer/SkyUnlit"), false);
    }

    // ---------------------------------------------------------------- planet

    static void build_planet()
    {
        Scene scene = new_scene();
        planet_atmosphere();
        sun(new Vector3(12, -30, 0), new Color(1.0f, 0.45f, 0.3f), 0.7f, true);

        ScenePoint sp = scene_point(3.71f, true, true, Color.black);
        sp.music = 1;
        spawn(sp, "Start", new Vector3(-4.8f, 0, 0.5f), -90);

        GameObject world = new GameObject("World");
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.SetParent(world.transform, false);
        ground.transform.localScale = new Vector3(30, 1, 30);
        ground.GetComponent<Renderer>().sharedMaterial = ground_mat();
        ground.tag = "Ground";
        ground.isStatic = true;
        teleport_area(ground);
        // Thick invisible floor under the ground so fast objects never fall through.
        GameObject under = box("GroundSlab", world.transform, new Vector3(0, -0.5f, 0), new Vector3(300, 1.0f, 300), mat("planet_ground", Color.white), "Ground");
        Object.DestroyImmediate(under.GetComponent<MeshRenderer>());
        Object.DestroyImmediate(under.GetComponent<MeshFilter>());

        // Invisible walls at the edge of the play area, hidden by fog.
        float edge = 45.0f;
        box("EdgeN", world.transform, new Vector3(0, 2, edge), new Vector3(2 * edge, 4, 1), mat("planet_ground", Color.white)).GetComponent<Renderer>().enabled = false;
        box("EdgeS", world.transform, new Vector3(0, 2, -edge), new Vector3(2 * edge, 4, 1), mat("planet_ground", Color.white)).GetComponent<Renderer>().enabled = false;
        box("EdgeE", world.transform, new Vector3(edge, 2, 0), new Vector3(1, 4, 2 * edge), mat("planet_ground", Color.white)).GetComponent<Renderer>().enabled = false;
        box("EdgeW", world.transform, new Vector3(-edge, 2, 0), new Vector3(1, 4, 2 * edge), mat("planet_ground", Color.white)).GetComponent<Renderer>().enabled = false;

        // Far hills, kept outside the play area so the ground stays flat where you walk.
        Material hill = mat("planet_hill", new Color(0.2f, 0.1f, 0.08f));
        for (int i = 0; i < 10; i++)
        {
            float a = i * Mathf.PI * 2.0f / 10.0f;
            GameObject h = sphere("Hill" + i, world.transform, new Vector3(Mathf.Cos(a) * 90, -6, Mathf.Sin(a) * 90), 1, hill, false);
            h.transform.localScale = new Vector3(60, 20, 40);
            h.isStatic = true;
        }

        // The shuttle from outside. Its door (on the -X side) leads back into the cockpit.
        GameObject shuttle = model("shuttle", world.transform, Vector3.zero, Vector3.zero);
        shuttle.isStatic = true;
        // Collide with the real shape (hull, wings, legs) so nobody walks through a wing.
        foreach (MeshFilter mf in shuttle.GetComponentsInChildren<MeshFilter>())
        {
            mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            mf.gameObject.tag = "Wall";
        }
        GameObject doorway = GameObject.CreatePrimitive(PrimitiveType.Quad);
        doorway.name = "Doorway";
        Object.DestroyImmediate(doorway.GetComponent<Collider>());
        doorway.transform.SetParent(world.transform, false);
        doorway.transform.position = new Vector3(-2.11f, 1.6f, 0.5f);
        doorway.transform.eulerAngles = new Vector3(0, 90, 0);
        doorway.transform.localScale = new Vector3(1.0f, 2.1f, 1);
        doorway.GetComponent<Renderer>().sharedMaterial = glow_mat("doorway_light", new Color(1.0f, 0.75f, 0.4f));
        // Steps up to the door.
        box("Step", world.transform, new Vector3(-2.5f, 0.1f, 0.5f), new Vector3(0.8f, 0.2f, 1.3f), mat("cockpit_dark", Color.black), "Ground");
        GameObject enter = new GameObject("EnterShuttle");
        enter.transform.position = new Vector3(-2.35f, 1.2f, 0.5f);
        BoxCollider ec = enter.AddComponent<BoxCollider>();
        ec.isTrigger = true;
        ec.size = new Vector3(0.5f, 2.4f, 1.1f);
        SceneExit se = enter.AddComponent<SceneExit>();
        se.target_scene = "Cockpit";
        se.target_spawn = "FromPlanet";
        GameObject sign = new GameObject("Sign");
        Canvas sc = make_canvas("Sign", sign.transform, new Vector3(-2.2f, 2.95f, 0.5f), new Vector3(0, 90, 0), new Vector2(500, 90), 0.002f, new Color(0, 0, 0, 0.6f));
        text(sc.transform, "Walk in to go back to the cockpit", 0, 0, 500, 90, 30, TextAnchor.MiddleCenter, Color.white);

        // Flag rack: three sockets that only accept flags (interaction layer "Flag").
        GameObject rack = new GameObject("FlagRack");
        rack.transform.position = new Vector3(-4.0f, 0, 3.0f);
        box("RackBase", rack.transform, new Vector3(0, 0.15f, 0), new Vector3(1.2f, 0.3f, 0.3f), mat("rack", new Color(0.3f, 0.3f, 0.35f)), "Hard");
        for (int i = 0; i < 3; i++)
        {
            Vector3 slot_pos = new Vector3(-0.4f + 0.4f * i, 0.32f, 0);
            XRSocketInteractor socket = make_socket(rack.transform, "FlagSlot" + i, slot_pos, LAYER_FLAG, 0.12f);
            GameObject flag = prefab("Flag", null, rack.transform.position + slot_pos, Vector3.zero);
            flag.GetComponent<Flag>().flag_id = "flag_" + i;
            socket.startingSelectedInteractable = flag.GetComponent<XRGrabInteractable>();
        }

        // Bottle crate: four sockets that only accept bottles, refilled over time.
        GameObject crate = new GameObject("BottleCrate");
        crate.transform.position = new Vector3(-4.0f, 0, -2.0f);
        box("Table", crate.transform, new Vector3(0, 0.35f, 0), new Vector3(0.9f, 0.7f, 0.6f), mat("rack", Color.white), "Hard");
        BottleSpawner spawner = crate.AddComponent<BottleSpawner>();
        spawner.bottle_prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bottle.prefab");
        List<XRSocketInteractor> slots = new List<XRSocketInteractor>();
        for (int i = 0; i < 4; i++)
        {
            Vector3 slot_pos = new Vector3(-0.3f + 0.2f * i, 0.72f, 0);
            slots.Add(make_socket(crate.transform, "BottleSlot" + i, slot_pos, LAYER_BOTTLE, 0.08f));
        }
        spawner.slots = slots.ToArray();

        // Two-handed crystal floating by the shuttle.
        prefab("Crystal", null, new Vector3(-5.5f, 1.3f, -0.8f), Vector3.zero);

        // Power port beside the door: put the three power cells in here.
        GameObject port_root = new GameObject("PowerPort");
        port_root.transform.position = new Vector3(-2.13f, 1.3f, 1.75f);
        model("power_port", port_root.transform, Vector3.zero, Vector3.zero);
        BoxCollider port_trigger = port_root.AddComponent<BoxCollider>();
        port_trigger.isTrigger = true;
        port_trigger.center = new Vector3(-0.35f, 0, 0);
        port_trigger.size = new Vector3(0.8f, 1.0f, 1.2f);
        PowerPort port = port_root.AddComponent<PowerPort>();
        List<GameObject> slot_cells = new List<GameObject>();
        for (int i = 0; i < 3; i++)
        {
            GameObject sc_cell = model("cell", port_root.transform, new Vector3(0.02f, 0, 0.28f - 0.28f * i), new Vector3(0, 0, 90));
            sc_cell.name = "SlotCell" + i;
            slot_cells.Add(sc_cell);
        }
        port.slot_cells = slot_cells.ToArray();
        Canvas pc_canvas = make_canvas("PortLabel", port_root.transform, new Vector3(-0.08f, 0.42f, 0), new Vector3(0, 90, 0), new Vector2(400, 70), 0.002f, new Color(0, 0, 0, 0.7f));
        port.label = text(pc_canvas.transform, "POWER 0 / 3", 0, 0, 400, 70, 40, TextAnchor.MiddleCenter, Color.red);
        GameObject port_lamp = child("Lamp", port_root.transform, new Vector3(-0.5f, 0.3f, 0));
        port.lamp = port_lamp.AddComponent<Light>();
        port.lamp.type = LightType.Point;
        port.lamp.range = 2.0f;
        port.lamp.intensity = 0.5f;

        Material red_glow = glow_mat("shrine_glow", new Color(0.8f, 0.05f, 0.03f));

        // North: a crashed probe, rusting in the dust. Its power cell lies beside it.
        GameObject wreck = model("wreck", world.transform, new Vector3(0, 0, 30), new Vector3(0, 30, 0));
        add_mesh_colliders(wreck, "Hard");
        prefab("PowerCell", world.transform, new Vector3(1.6f, 0.05f, 27.6f), new Vector3(90, 20, 0)).GetComponent<PowerCell>().cell_id = "cell_wreck";
        point_light(world.transform, "WreckSpark", new Vector3(0.5f, 1.2f, 29), new Color(1.0f, 0.5f, 0.2f), 6, 1.5f);

        // East: the village. Three huts with warm light in their doorways.
        Vector3 village = new Vector3(22, 0, 8);
        for (int i = 0; i < 3; i++)
        {
            float ang = i * 2.1f + 0.5f;
            Vector3 hp = village + new Vector3(Mathf.Cos(ang) * 5.0f, 0, Mathf.Sin(ang) * 5.0f);
            // Doorway faces the middle of the village (the model's door is on its +Z side).
            Vector3 to_mid = village - hp;
            float yaw = Mathf.Atan2(to_mid.x, to_mid.z) * Mathf.Rad2Deg;
            GameObject hut = model("hut", world.transform, hp, new Vector3(0, yaw, 0));
            add_mesh_colliders(hut, "Wall");
            point_light(world.transform, "HutLight" + i, hp + to_mid.normalized * 2.4f + Vector3.up * 0.6f, new Color(1.0f, 0.45f, 0.15f), 5, 1.4f);
        }
        GameObject trade_cell = prefab("PowerCell", world.transform, village + new Vector3(-1.5f, 0.05f, 0), new Vector3(90, 0, 0));
        trade_cell.GetComponent<PowerCell>().cell_id = "cell_trade";
        trade_cell.SetActive(false);

        // South west: the stone circle. The watchers' cell glows on the altar.
        Vector3 shrine = new Vector3(-26, 0, -20);
        for (int i = 0; i < 7; i++)
        {
            float ang = i * Mathf.PI * 2.0f / 7.0f;
            Vector3 mp = shrine + new Vector3(Mathf.Cos(ang) * 5.5f, -0.1f, Mathf.Sin(ang) * 5.5f);
            Vector3 to_mid = shrine - mp;
            GameObject stone = model("monolith", world.transform, mp, new Vector3(Random.Range(-4f, 4f), Mathf.Atan2(to_mid.x, to_mid.z) * Mathf.Rad2Deg, Random.Range(-4f, 4f)));
            stone.transform.localScale = Vector3.one * Random.Range(0.9f, 1.3f);
            add_mesh_colliders(stone, "Hard");
        }
        GameObject altar = model("altar", world.transform, shrine, Vector3.zero);
        add_mesh_colliders(altar, "Hard");
        PowerCell shrine_cell = prefab("PowerCell", world.transform, shrine + new Vector3(0, 0.62f, 0), Vector3.zero).GetComponent<PowerCell>();
        shrine_cell.cell_id = "cell_shrine";
        shrine_cell.watched = true;
        point_light(world.transform, "ShrineLight", shrine + new Vector3(0, 3.0f, 0), new Color(1.0f, 0.08f, 0.04f), 12, 2.0f);

        // South east: the bones of something huge, half sunk in the dust.
        GameObject bones = model("bones", world.transform, new Vector3(12, -0.6f, -26), new Vector3(0, 65, 0));
        add_mesh_colliders(bones, "Hard");

        // Two old craters.
        add_mesh_colliders(model("crater", world.transform, new Vector3(-22, -0.05f, 14), Vector3.zero), "Ground");
        GameObject crater2 = model("crater", world.transform, new Vector3(30, -0.05f, -18), new Vector3(0, 70, 0));
        crater2.transform.localScale = new Vector3(1.3f, 1.0f, 1.3f);
        add_mesh_colliders(crater2, "Ground");

        // The aliens. Zib guides, Mok trades, Tor knows things, and the two watchers
        // with red eyes (Quee by the stone circle, Vex near the wreck) take people.
        make_alien(world.transform, "alien_zib", "Zib", new Vector3(-9, 0, 5), false, 1, 1.15f, new string[] { "..." });
        Alien mok = make_alien(world.transform, "alien_mok", "Mok", village + new Vector3(-0.5f, 0, 1.0f), false, 2, 0.85f, new[]
        {
            "A fine trade. Come back when you have more glass.",
            "The watchers do not sleep. They only wait.",
        });
        mok.trade_item = trade_cell;
        mok.wander_radius = 3.0f;
        Alien tor = make_alien(world.transform, "alien_tor", "Tor", village + new Vector3(2.0f, 0, -2.0f), false, 3, 0.7f, new[]
        {
            "The bones to the south were a sky-eater. It came down when I was small. Nothing grew for a hundred winters.",
            "Your kind came before. One of them. The watchers took him to the stones. He did not come back.",
            "The red eyes are the watchers. Do not let them stand beside you. Run, and they lose interest.",
            "Things fall slowly here. When you jump, you fly.",
        });
        tor.wander_radius = 3.0f;
        make_alien(world.transform, "alien_quee", "Quee", shrine + new Vector3(6, 0, 4), true, 0, 1.3f, new[]
        {
            "You walk where the old ones sleep. Turn back, soft one.",
        }).warning_line = "The stones are hungry. So am I. Come closer...";
        make_alien(world.transform, "alien_vex", "Vex", new Vector3(5, 0, 21), true, 0, 0.55f, new[]
        {
            "That falling thing is mine. Everything that falls here is mine.",
        }).warning_line = "You fell here too. So you are mine as well.";

        // Plants and rocks, kept away from the shuttle.
        GameObject nature = new GameObject("Nature");
        Random.InitState(11);
        int placed = 0;
        int tries = 0;
        while (placed < 90 && tries < 1000)
        {
            tries += 1;
            Vector3 pos = new Vector3(Random.Range(-42f, 42f), 0, Random.Range(-42f, 42f));
            if (pos.magnitude < 9.0f || (pos - new Vector3(0, 0, 30)).magnitude < 6.0f ||
                (pos - new Vector3(22, 0, 8)).magnitude < 9.0f || (pos - new Vector3(-26, 0, -20)).magnitude < 8.0f ||
                (pos - new Vector3(12, 0, -26)).magnitude < 9.0f)
            {
                continue;
            }
            string kind = placed % 3 == 0 ? "Rock" + (placed % 2) : "Plant";
            GameObject item = prefab(kind, nature.transform, pos, new Vector3(0, Random.Range(0, 360f), 0));
            item.transform.localScale = Vector3.one * Random.Range(0.8f, 2.0f);
            placed += 1;
        }
        // Big boulders further out, to break up the flat ground.
        GameObject boulders = new GameObject("Boulders");
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.PI * 2.0f / 12.0f + Random.Range(-0.2f, 0.2f);
            float r = Random.Range(22.0f, 40.0f);
            GameObject b = prefab("Rock" + (i % 2), boulders.transform, new Vector3(Mathf.Cos(a) * r, -0.3f, Mathf.Sin(a) * r), new Vector3(0, Random.Range(0, 360f), 0));
            b.transform.localScale = new Vector3(Random.Range(4.0f, 8.0f), Random.Range(3.0f, 6.0f), Random.Range(4.0f, 8.0f));
        }

        // Pebbles near the landing spot to pick up and throw.
        GameObject pebbles = new GameObject("Pebbles");
        for (int i = 0; i < 14; i++)
        {
            Vector2 r = Random.insideUnitCircle * 3.0f;
            Vector3 pos = new Vector3(-8.0f + r.x, 0.05f, -6.0f + r.y);
            GameObject pb = prefab("Pebble", pebbles.transform, pos, new Vector3(0, Random.Range(0, 360f), 0));
            pb.transform.localScale = Vector3.one * Random.Range(0.8f, 1.4f);
        }

        // Critters hopping around in small groups.
        GameObject critters = new GameObject("Critters");
        Vector3[] nests = { new Vector3(-12, 0, -9), new Vector3(6, 0, 12), new Vector3(12, 0, -14), new Vector3(-12, 0, 20) };
        foreach (Vector3 nest in nests)
        {
            for (int i = 0; i < 3; i++)
            {
                Vector2 r = Random.insideUnitCircle * 1.5f;
                prefab("Hopper", critters.transform, nest + new Vector3(r.x, 0.02f, r.y), new Vector3(0, Random.Range(0, 360f), 0));
            }
        }

        dust(world.transform);
        moons(world.transform);
        star_field(world.transform, true, 300);

        save_scene(scene, "Planet");
    }

    // Ground material with a tiling texture of soft colour noise and small specks, made
    // here and saved as a PNG, so the ground is not one flat colour.
    static Material ground_mat()
    {
        string path = "Assets/Materials/planet_ground_tex.png";
        int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        System.Random rnd = new System.Random(5);
        Color dark = new Color(0.22f, 0.12f, 0.09f);
        Color light = new Color(0.4f, 0.22f, 0.15f);
        int[] cells = { 4, 8, 16, 32 };
        float[] weights = { 0.45f, 0.3f, 0.15f, 0.1f };
        float[][] grids = new float[cells.Length][];
        for (int o = 0; o < cells.Length; o++)
        {
            grids[o] = new float[cells[o] * cells[o]];
            for (int k = 0; k < grids[o].Length; k++)
            {
                grids[o][k] = (float)rnd.NextDouble();
            }
        }
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float v = 0.0f;
                for (int o = 0; o < cells.Length; o++)
                {
                    // Smooth value noise that wraps around, so the texture tiles.
                    int n = cells[o];
                    float fx = x * n / (float)size;
                    float fy = y * n / (float)size;
                    int x0 = (int)fx;
                    int y0 = (int)fy;
                    float tx = Mathf.SmoothStep(0, 1, fx - x0);
                    float ty = Mathf.SmoothStep(0, 1, fy - y0);
                    float[] g = grids[o];
                    float a = g[(y0 % n) * n + (x0 % n)];
                    float b = g[(y0 % n) * n + ((x0 + 1) % n)];
                    float c = g[((y0 + 1) % n) * n + (x0 % n)];
                    float d = g[((y0 + 1) % n) * n + ((x0 + 1) % n)];
                    v += Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty) * weights[o];
                }
                Color col = Color.Lerp(dark, light, v);
                if (rnd.NextDouble() < 0.015)
                {
                    col *= 0.75f;
                }
                tex.SetPixel(x, y, col);
            }
        }
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.mipmapEnabled = true;
        ti.SaveAndReimport();
        Material m = mat("planet_ground", Color.white);
        m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        m.mainTextureScale = new Vector2(45, 45);
        EditorUtility.SetDirty(m);
        return m;
    }

    // Fine dust drifting in the wind over the whole play area.
    static void dust(Transform parent)
    {
        GameObject go = new GameObject("Dust");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(0, 1.5f, 0);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.duration = 10.0f;
        main.startLifetime = 14.0f;
        main.startSpeed = 0.05f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
        main.startColor = new Color(0.8f, 0.55f, 0.45f, 0.45f);
        main.maxParticles = 600;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0.0f;
        ParticleSystem.EmissionModule em = ps.emission;
        em.rateOverTime = 40.0f;
        ParticleSystem.ShapeModule sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(80, 3, 80);
        ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
        vel.y = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        vel.z = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                  new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(1, 0.8f), new GradientAlphaKey(0, 1) });
        col.color = g;
        ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Particle.mat");
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;
    }

    static XRSocketInteractor make_socket(Transform parent, string name, Vector3 pos, int layers, float radius)
    {
        GameObject go = child(name, parent, pos);
        SphereCollider sc = go.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = radius;
        XRSocketInteractor socket = go.AddComponent<XRSocketInteractor>();
        socket.interactionLayers = layers;
        socket.showInteractableHoverMeshes = true;
        return socket;
    }

    static void add_mesh_colliders(GameObject go, string tag)
    {
        go.isStatic = true;
        foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>())
        {
            mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            mf.gameObject.tag = tag;
            mf.gameObject.isStatic = true;
        }
    }

    static Light point_light(Transform parent, string name, Vector3 pos, Color color, float range, float intensity)
    {
        GameObject go = child(name, parent, pos);
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.range = range;
        l.intensity = intensity;
        return l;
    }

    static Alien make_alien(Transform parent, string id, string alien_name, Vector3 pos, bool kidnapper, int role, float pitch, string[] lines)
    {
        GameObject a = prefab("Alien", parent, pos, new Vector3(0, Random.Range(0, 360f), 0));
        a.name = "Alien_" + alien_name;
        Alien al = a.GetComponent<Alien>();
        al.alien_id = id;
        al.alien_name = alien_name;
        al.kidnapper = kidnapper;
        al.role = role;
        al.voice_pitch = pitch;
        al.lines = lines;
        al.angry_eyes = glow_mat("alien_eye_red", new Color(0.9f, 0.05f, 0.02f));
        if (kidnapper)
        {
            // Watchers have glowing red eyes, so they can be told apart from far away.
            foreach (Renderer r in a.GetComponentsInChildren<Renderer>())
            {
                if (r.name.StartsWith("alien_eye"))
                {
                    r.sharedMaterial = glow_mat("alien_eye_red", new Color(0.9f, 0.05f, 0.02f));
                }
            }
            al.walk_speed = 0.45f;
        }
        return al;
    }

    // ================================================================ optional baking

    [MenuItem("Space Explorer/3. Bake Lighting and Occlusion (optional, slow)")]
    public static void bake()
    {
        string[] scenes = { "Lobby", "Cockpit", "Planet" };
        foreach (string s in scenes)
        {
            Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/" + s + ".unity");
            Lightmapping.lightingSettings.bakedGI = true;
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                l.lightmapBakeType = LightmapBakeType.Mixed;
            }
            Lightmapping.Bake();
            StaticOcclusionCulling.Compute();
            EditorSceneManager.SaveScene(scene);
        }
    }
}
