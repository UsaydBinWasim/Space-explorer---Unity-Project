#if UNITY_EDITOR
// Developer helper used while testing in the editor (not in builds). It reads
// commands from TestShots/cmd.txt, runs them one by one with the desktop controls
// (like AutoTest does) and writes what happened to TestShots/log.txt.
// Commands: look <object> [dy] | lookdir x y z | click [s] | press | release | rclick
// | key <Key> <s> | wait <s> | shot <name> | log | goto <scene> <spawn> | find <name>
// | tp x z | fakeplant <flag_id> x z. A name ending in * matches by prefix (nearest wins).
// Safe to delete.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class DevTestDriver : MonoBehaviour
{
    string dir;
    bool running = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void make()
    {
        GameObject go = new GameObject("DevTestDriver");
        DontDestroyOnLoad(go);
        go.AddComponent<DevTestDriver>();
    }

    void Start()
    {
        dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "TestShots");
        Directory.CreateDirectory(dir);
    }

    void Update()
    {
        if (running)
        {
            return;
        }
        string cmd = Path.Combine(dir, "cmd.txt");
        if (!File.Exists(cmd))
        {
            return;
        }
        string[] lines;
        try
        {
            lines = File.ReadAllLines(cmd);
            File.Delete(cmd);
        }
        catch (IOException)
        {
            // The file is still being written. Try again next frame.
            return;
        }
        StartCoroutine(run(lines));
    }

    void log(string s)
    {
        File.AppendAllText(Path.Combine(dir, "log.txt"), Time.time.ToString("0.00") + " " + s + "\n");
    }

    IEnumerator run(string[] lines)
    {
        running = true;
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }
            string[] a = line.Split(' ');
            GameFlow flow = GameFlow.instance;
            DesktopMode desk = flow != null ? flow.GetComponent<DesktopMode>() : null;
            if (desk != null)
            {
                desk.force_active = true;
                // A click while the cursor is free only captures it, so keep it captured.
                Cursor.lockState = CursorLockMode.Locked;
            }
            switch (a[0])
            {
                case "look":
                {
                    GameObject go = find(a[1]);
                    if (go == null) { log("look: not found " + a[1]); break; }
                    Vector3 p = go.transform.position;
                    RectTransform rt = go.transform as RectTransform;
                    if (rt != null) p = rt.TransformPoint(rt.rect.center);
                    if (a.Length > 2) p += Vector3.up * float.Parse(a[2]);
                    desk.look_at(p);
                    yield return null;
                    yield return null;
                    break;
                }
                case "lookdir":
                    desk.look_at(flow.head.transform.position + new Vector3(float.Parse(a[1]), float.Parse(a[2]), float.Parse(a[3])));
                    yield return null;
                    break;
                case "click":
                    yield return mouse(true, false);
                    yield return new WaitForSeconds(a.Length > 1 ? float.Parse(a[1]) : 0.2f);
                    yield return mouse(false, false);
                    break;
                case "press": yield return mouse(true, false); break;
                case "release": yield return mouse(false, false); break;
                case "rclick":
                    yield return mouse(true, true);
                    yield return mouse(false, false);
                    break;
                case "key":
                {
                    // Several keys at once: LeftShift+W
                    string[] names = a[1].Split('+');
                    Key[] keys = new Key[names.Length];
                    for (int i = 0; i < names.Length; i++) keys[i] = (Key)System.Enum.Parse(typeof(Key), names[i]);
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(keys));
                    yield return new WaitForSeconds(float.Parse(a[2]));
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                    yield return null;
                    break;
                }
                case "wait": yield return new WaitForSeconds(float.Parse(a[1])); break;
                case "shot":
                    ScreenCapture.CaptureScreenshot(Path.Combine(dir, "game_" + a[1] + ".png"));
                    yield return null;
                    yield return null;
                    log("shot " + a[1]);
                    break;
                case "goto": flow.go_to(a[1], a.Length > 2 ? a[2] : "Start"); break;
                case "tp":
                {
                    // Moves the player's body to x z (keeps height).
                    CharacterController cc = flow.origin.GetComponent<CharacterController>();
                    if (cc != null) cc.enabled = false;
                    Vector3 p = flow.origin.transform.position;
                    flow.origin.transform.position = new Vector3(float.Parse(a[1]), p.y, float.Parse(a[2]));
                    if (cc != null) cc.enabled = true;
                    log("tp " + flow.origin.transform.position.ToString("F2"));
                    break;
                }
                case "fakeplant":
                {
                    // Records flag <id> as planted at x z, as if the user had planted it.
                    GameState.planted_flags[a[1]] = new Pose(new Vector3(float.Parse(a[2]), -0.12f, float.Parse(a[3])), Quaternion.identity);
                    log("fakeplant " + a[1]);
                    break;
                }
                case "find":
                {
                    GameObject go = find(a[1]);
                    string extra = "";
                    if (go != null)
                    {
                        Light li = go.GetComponent<Light>();
                        if (li != null) extra += " light=" + li.enabled;
                        ShuttleDoor sd = go.GetComponent<ShuttleDoor>();
                        if (sd != null) extra += " open=" + sd.is_open + " panel=" + sd.panel.localPosition.ToString("F2");
                        CockpitButton cb = go.GetComponent<CockpitButton>();
                        if (cb != null) extra += " lightcolor=" + cb.light_renderer.material.color + " part=" + cb.moving_part.localPosition.ToString("F3") + "/" + cb.moving_part.localEulerAngles.ToString("F0");
                        Rigidbody rb = go.GetComponent<Rigidbody>();
                        if (rb != null) extra += " kin=" + rb.isKinematic + " vel=" + rb.linearVelocity.ToString("F2");
                        AudioSource au = go.GetComponent<AudioSource>();
                        if (au != null) extra += " pitch=" + au.pitch.ToString("F2") + " vol=" + au.volume.ToString("F2") + " playing=" + au.isPlaying;
                        Canvas cv = go.GetComponentInChildren<Canvas>(true);
                        if (cv != null) extra += " canvasActive=" + cv.gameObject.activeInHierarchy;
                    }
                    if (go != null) extra += " local=" + go.transform.localPosition.ToString("F3") + "/" + go.transform.localEulerAngles.ToString("F0");
                    log("find " + a[1] + ": " + (go == null ? "none" : (go.activeInHierarchy + " pos " + go.transform.position.ToString("F2") + " rot " + go.transform.eulerAngles.ToString("F0") + extra)));
                    break;
                }
                case "log": log_state(); break;
                default: log("unknown " + line); break;
            }
        }
        log("done");
        running = false;
    }

    GameObject find(string name)
    {
        if (name.Contains("/"))
        {
            string[] parts = name.Split('/');
            GameObject root = find(parts[0]);
            if (root == null) return null;
            Transform t = root.transform.Find(parts[1]);
            return t == null ? null : t.gameObject;
        }
        // A name ending in * matches by prefix. With several matches, the nearest
        // active one to the camera wins.
        name = name.Replace('_', ' ');
        bool prefix = name.EndsWith("*");
        if (prefix) name = name.Substring(0, name.Length - 1);
        Vector3 eye = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        GameObject best = null;
        float best_d = float.MaxValue;
        foreach (GameObject root in GetRoots())
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.Replace('_', ' ');
                bool hit = prefix ? n.StartsWith(name) : n == name;
                if (!hit) continue;
                float d = (t.position - eye).sqrMagnitude + (t.gameObject.activeInHierarchy ? 0.0f : 1.0e8f);
                if (d < best_d)
                {
                    best_d = d;
                    best = t.gameObject;
                }
            }
        }
        return best;
    }

    List<GameObject> GetRoots()
    {
        List<GameObject> roots = new List<GameObject>();
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            roots.AddRange(UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).GetRootGameObjects());
        }
        if (GameFlow.instance != null) roots.Add(GameFlow.instance.gameObject);
        return roots;
    }

    void log_state()
    {
        GameFlow flow = GameFlow.instance;
        NearFarInteractor hand = flow.origin.CameraFloorOffsetObject.transform.Find("Right Controller").GetComponentInChildren<NearFarInteractor>();
        UnityEngine.EventSystems.RaycastResult r;
        bool ui = hand.TryGetCurrentUIRaycastResult(out r);
        string hovered = hand.interactablesHovered.Count > 0 ? hand.interactablesHovered[0].transform.name : "none";
        string held = hand.hasSelection ? hand.interactablesSelected[0].transform.name : "none";
        log("scene=" + flow.current_scene + " busy=" + flow.busy + " g=" + Physics.gravity.y + " eye=" + flow.eye_height().ToString("0.00") +
            " head=" + flow.head.transform.position.ToString("F2") + " fwd=" + flow.head.transform.forward.ToString("F2") +
            " ui=" + (ui ? r.gameObject.name : "none") + " hover=" + hovered + " held=" + held +
            " kidnaps=" + GameState.kidnap_count + " bottles=" + GameState.bottles_broken + " flags=" + GameState.planted_flags.Count +
            " seated=" + GameState.seated + " hoff=" + GameState.height_offset.ToString("0.00") + " vign=" + GameState.vignette_on +
            " smoothturn=" + GameState.smooth_turn + " smoothmove=" + GameState.smooth_move + " throttle=" + GameState.throttle.ToString("0.00") + " stick=" + CockpitLever.stick_value.ToString("0.00") +
            " jump=" + flow.jump_provider.enabled + " fps=" + (1.0f / Time.smoothDeltaTime).ToString("0"));
    }

    IEnumerator mouse(bool left, bool right)
    {
        MouseState state = new MouseState();
        state = state.WithButton(MouseButton.Left, left).WithButton(MouseButton.Right, right);
        InputSystem.QueueStateEvent(Mouse.current, state);
        yield return null;
        yield return null;
    }
}
#endif
