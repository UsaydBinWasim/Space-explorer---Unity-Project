using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Developer smoke test. Does nothing in normal play. Start a desktop build with the
// command line argument -autotest and it plays through the game with the desktop
// controls (fake key presses and mouse clicks), takes a screenshot at each step
// (saved next to the log as autotest_*.png), logs what happened and quits.
public class AutoTest : MonoBehaviour
{
    GameFlow flow;
    DesktopMode desk;
    int failures = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void maybe_start()
    {
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-autotest") < 0)
        {
            return;
        }
        GameObject go = new GameObject("AutoTest");
        DontDestroyOnLoad(go);
        go.AddComponent<AutoTest>();
    }

    IEnumerator Start()
    {
        flow = GameFlow.instance;
        // Fake key presses must count even if the test window loses focus.
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        Debug.Log("[AutoTest] focused " + Application.isFocused + ", keyboard enabled " + Keyboard.current.enabled);
        InputSystem.EnableDevice(Keyboard.current);
        InputSystem.EnableDevice(Mouse.current);
        yield return new WaitForSeconds(2.0f);
        desk = flow.GetComponent<DesktopMode>();
        check("desktop mode is on", desk != null);
        if (desk == null)
        {
            yield break;
        }
        desk.force_active = true;
        report("Lobby");

        // Lobby: walking and jumping keys must not press menu buttons.
        LobbyMenu lobby = FindAnyObjectByType<LobbyMenu>();
        yield return hold_key(Key.S, 0.3f);
        yield return hold_key(Key.Space, 0.1f);
        yield return hold_key(Key.D, 0.3f);
        yield return hold_key(Key.Space, 0.1f);
        check("WASD and Space do not press lobby buttons", lobby.setup_page.activeSelf && !lobby.controls_page.activeSelf);
        flow.reset_view();
        yield return new WaitForSeconds(0.5f);

        // Lobby: aim at LAND and click it.
        GameObject land = GameObject.Find("Button LAND");
        RectTransform land_rt = (RectTransform)land.transform;
        desk.look_at(land_rt.TransformPoint(land_rt.rect.center));
        yield return new WaitForSeconds(0.5f);
        shot("1_lobby_aim_land");
        debug_ray();
        yield return click(0.2f);
        yield return new WaitForSeconds(2.5f);
        check("LAND click loads the cockpit", flow.current_scene == "Cockpit");
        if (flow.current_scene != "Cockpit")
        {
            flow.go_to("Cockpit", "Start");
            yield return new WaitForSeconds(3.0f);
        }
        report("Cockpit");
        shot("2_cockpit");

        // Cockpit: walk forward with W, then press the door button with a click.
        Vector3 before = flow.head.transform.position;
        desk.look_at(flow.head.transform.position + Vector3.back * 3.0f);
        yield return hold_key(Key.W, 0.8f);
        check("W walks", (flow.head.transform.position - before).magnitude > 0.5f);
        GameObject door_button = GameObject.Find("Button_door");
        desk.look_at(door_button.transform.position + Vector3.up * 0.02f);
        yield return new WaitForSeconds(0.4f);
        shot("3_aim_door_button");
        debug_ray();
        yield return click(0.2f);
        yield return new WaitForSeconds(1.5f);
        ShuttleDoor door = FindAnyObjectByType<ShuttleDoor>();
        check("door opens", door.is_open);
        shot("4_door_open");

        flow.go_to("Planet", "Start");
        yield return new WaitForSeconds(3.0f);
        report("Planet");
        Debug.Log("[AutoTest] aliens " + Alien.all.Count + ", critters " + Hopper.all.Count + ", pebbles " + GameObject.Find("Pebbles").transform.childCount);
        check("critters are on the planet", Hopper.all.Count > 0);
        shot("5_planet");

        // Planet: grab a bottle from the crate, then throw it with right click.
        Bottle bottle = FindObjectsByType<Bottle>(FindObjectsSortMode.None)[0];
        desk.look_at(bottle.transform.position + Vector3.up * 0.14f);
        yield return new WaitForSeconds(0.4f);
        shot("6_aim_bottle");
        debug_ray();
        yield return press_mouse(true, false);
        yield return new WaitForSeconds(1.2f);
        NearFarInteractor hand = flow.origin.CameraFloorOffsetObject.transform.Find("Right Controller").GetComponentInChildren<NearFarInteractor>();
        check("left click grabs the bottle", hand.hasSelection);
        shot("7_holding_bottle");
        desk.look_at(flow.head.transform.position + new Vector3(0, -0.5f, -3.0f));
        yield return press_mouse(true, true);
        yield return press_mouse(false, false);
        yield return new WaitForSeconds(2.0f);
        check("right click throws (hand is empty)", !hand.hasSelection);
        Debug.Log("[AutoTest] bottles broken so far: " + GameState.bottles_broken);

        // Things further than arm's reach plus a little (3.5 m) cannot be grabbed.
        Vector3 spawn_head = flow.head.transform.position;
        Bottle far_bottle = FindObjectsByType<Bottle>(FindObjectsSortMode.None)[0];
        flow.place_near(far_bottle.transform.position + new Vector3(-7.0f, 0, 0));
        yield return new WaitForSeconds(0.3f);
        desk.look_at(far_bottle.transform.position + Vector3.up * 0.14f);
        yield return new WaitForSeconds(0.4f);
        yield return click(0.3f);
        check("a bottle 7 m away cannot be grabbed", !hand.hasSelection);
        flow.place_near(spawn_head);
        yield return new WaitForSeconds(0.5f);

        // Flag: grab one from the rack, look down at open ground and let go.
        Flag flag = null;
        foreach (Flag f in FindObjectsByType<Flag>(FindObjectsSortMode.None))
        {
            if (f.flag_id == "flag_0")
            {
                flag = f;
            }
        }
        desk.look_at(flag.transform.position + Vector3.up * 0.9f);
        yield return new WaitForSeconds(0.4f);
        yield return press_mouse(true, false);
        yield return new WaitForSeconds(1.0f);
        check("left click grabs a flag", hand.hasSelection);
        Vector3 away = flow.head.transform.position + new Vector3(-2.0f, 0.0f, 0.0f);
        desk.look_at(new Vector3(away.x, 0.0f, away.z));
        yield return new WaitForSeconds(0.8f);
        shot("8_flag_over_ground");
        yield return press_mouse(false, false);
        yield return new WaitForSeconds(1.0f);
        check("letting go above the ground plants the flag", GameState.planted_flags.ContainsKey("flag_0") && Vector3.Angle(flag.transform.up, Vector3.up) < 1.0f);
        Vector3 planted_at = flag.transform.position;
        desk.look_at(planted_at + Vector3.up * 0.8f);
        yield return new WaitForSeconds(0.3f);
        shot("9_flag_planted");

        // Source style movement: running speed, and speed kept while hopping.
        flow.place_near(new Vector3(3.0f, 0.0f, -11.0f));
        yield return null;
        desk.look_at(flow.head.transform.position + new Vector3(10.0f, 0.0f, 0.0f));
        yield return press_keys(0.8f, Key.W, Key.LeftShift);
        float run_speed = speed_while_held;
        float hop_start = desk.ground_speed();
        yield return press_keys(2.5f, Key.W, Key.LeftShift, Key.Space);
        float hop_speed = speed_while_held;
        yield return new WaitForSeconds(2.0f);
        Debug.Log("[AutoTest] run speed " + run_speed.ToString("0.00") + ", hopping from " + hop_start.ToString("0.00") + " to " + hop_speed.ToString("0.00"));
        check("Shift runs at about 3.4 m/s", run_speed > 3.2f && run_speed < 3.6f);
        check("hopping keeps the speed (no ground friction)", hop_speed > hop_start - 0.05f && hop_start > 2.0f);

        // Jump with space: measure how high and how long.
        float ground_y = flow.origin.transform.position.y;
        float peak = 0.0f;
        float air_time = 0.0f;
        yield return hold_key(Key.Space, 0.05f);
        float t0 = Time.time;
        while (Time.time - t0 < 3.0f)
        {
            float h = flow.origin.transform.position.y - ground_y;
            peak = Mathf.Max(peak, h);
            if (h > 0.02f)
            {
                air_time = Time.time - t0;
            }
            yield return null;
        }
        Debug.Log("[AutoTest] jump peak " + peak.ToString("0.00") + " m, in the air " + air_time.ToString("0.00") + " s");
        check("space jumps slowly to about 0.84 m", peak > 0.7f && peak < 1.0f && air_time > 1.0f);

        // Wrist menu with N, then click its Vignette button.
        yield return hold_key(Key.N, 0.1f);
        yield return new WaitForSeconds(0.5f);
        WristMenu menu = FindAnyObjectByType<WristMenu>();
        check("N opens the wrist menu", menu.panel.activeSelf);
        bool vignette_before = GameState.vignette_on;
        RectTransform vb = (RectTransform)menu.vignette_label.transform.parent;
        desk.look_at(vb.TransformPoint(vb.rect.center));
        yield return new WaitForSeconds(0.4f);
        shot("10_wrist_menu");
        yield return click(0.2f);
        yield return new WaitForSeconds(0.3f);
        check("wrist menu button can be clicked", GameState.vignette_on != vignette_before);
        yield return click(0.2f);
        yield return hold_key(Key.N, 0.1f);

        // Go into the shuttle and come back out: the flag must still stand there.
        flow.go_to("Cockpit", "FromPlanet");
        yield return new WaitForSeconds(3.0f);
        flow.go_to("Planet", "Start");
        yield return new WaitForSeconds(3.0f);
        Flag again = null;
        foreach (Flag f in FindObjectsByType<Flag>(FindObjectsSortMode.None))
        {
            if (f.flag_id == "flag_0")
            {
                again = f;
            }
        }
        check("planted flag is still planted after coming back", (again.transform.position - planted_at).magnitude < 0.05f);

        // Talk to an alien: the box must not cover it.
        Alien alien = null;
        foreach (Alien a in Alien.all)
        {
            if (a.role == 1)
            {
                alien = a;
            }
            // Keep the watchers off the test player until the danger check.
            a.calm(300.0f);
        }
        flow.place_near(alien.transform.position + alien.transform.forward * 2.5f);
        yield return new WaitForSeconds(0.3f);
        desk.look_at(alien.transform.position + Vector3.up * 1.2f);
        yield return new WaitForSeconds(0.5f);
        yield return click(0.2f);
        yield return new WaitForSeconds(0.6f);
        check("alien dialogue shows", flow.dialogue_root.activeSelf);
        shot("11_dialogue");

        flow.kidnap();
        yield return new WaitForSeconds(1.0f);
        shot("12_kidnap_message");
        yield return new WaitForSeconds(3.0f);
        check("kidnap returns to the cockpit", flow.current_scene == "Cockpit" && GameState.kidnap_count == 1);

        // Mission: three power cells into the port, then launch.
        CockpitScreen screen = FindAnyObjectByType<CockpitScreen>();
        screen.launch();
        check("launch is refused without power", flow.current_scene == "Cockpit" && !flow.busy);
        flow.go_to("Planet", "Start");
        yield return new WaitForSeconds(3.0f);
        // Trade: an unbroken bottle set down next to Mok.
        Alien mok = null;
        foreach (Alien a in Alien.all)
        {
            if (a.role == 2)
            {
                mok = a;
            }
        }
        // A fresh copy of a crate bottle, set down in front of Mok (the crate's own
        // bottles are held by their sockets).
        Bottle source = FindObjectsByType<Bottle>(FindObjectsSortMode.None)[0];
        Bottle gift = Instantiate(source.gameObject, mok.transform.position + mok.transform.forward * 0.8f + Vector3.up * 0.2f, Quaternion.identity).GetComponent<Bottle>();
        gift.GetComponent<Rigidbody>().isKinematic = false;
        gift.GetComponent<Rigidbody>().linearVelocity = Vector3.zero;
        yield return new WaitForSeconds(2.5f);
        if (!GameState.traded)
        {
            Debug.Log("[AutoTest] trade: mok " + mok.transform.position + " bottle " + (gift != null ? gift.transform.position.ToString() : "gone"));
        }
        check("Mok trades a cell for a bottle", GameState.traded && mok.trade_item.activeSelf);
        shot("13_trade");
        string[] order = { "cell_wreck", "cell_trade", "cell_shrine" };
        foreach (string id in order)
        {
            PowerCell cell = null;
            foreach (PowerCell c in PowerCell.all)
            {
                if (c.cell_id == id)
                {
                    cell = c;
                }
            }
            if (cell == null)
            {
                check("cell " + id + " exists", false);
                continue;
            }
            Vector3 cp = cell.GetComponent<Collider>().bounds.center;
            Vector3 flat = new Vector3(cp.x, 0, cp.z);
            flow.place_near(cp - flat.normalized * 1.6f);
            yield return new WaitForSeconds(0.3f);
            desk.look_at(cp);
            yield return press_mouse(false, false);
            yield return new WaitForSeconds(0.4f);
            yield return press_mouse(true, false);
            yield return new WaitForSeconds(0.4f);
            if (!hand.hasSelection)
            {
                debug_ray();
                shot("fail_" + id);
            }
            check("left click grabs " + id, hand.hasSelection);
            if (id == "cell_shrine")
            {
                bool chased = false;
                foreach (Alien a in Alien.all)
                {
                    chased |= a.kidnapper && a.is_chasing;
                }
                check("taking the shrine cell wakes the watchers", chased);
                shot("14_shrine");
                foreach (Alien a in Alien.all)
                {
                    a.calm(300.0f);
                }
            }
            // A teleport of 30 m is too far for a held object to follow by physics, so
            // carry it along (a real player walks there).
            Vector3 before_move = flow.head.transform.position;
            flow.place_near(new Vector3(-3.3f, 0, 1.75f));
            Vector3 moved_by = flow.head.transform.position - before_move;
            yield return null;
            if (cell != null)
            {
                Vector3 in_hand = hand.transform.position + flow.head.transform.forward * 0.1f;
                cell.GetComponent<Rigidbody>().position = in_hand;
                cell.transform.position = in_hand;
            }
            yield return new WaitForSeconds(0.3f);
            desk.look_at(new Vector3(-2.2f, 1.2f, 1.75f));
            yield return new WaitForSeconds(1.0f);
            Debug.Log("[AutoTest] " + id + " at " + (cell != null ? cell.transform.position.ToString() : "port") + ", delivered " + GameState.cells_delivered.Count);
        }
        yield return press_mouse(false, false);
        Debug.Log("[AutoTest] cells delivered: " + GameState.cells_delivered.Count);
        check("all three cells are in the port", GameState.cells_delivered.Count == 3);
        shot("15_port");

        // A watcher that sees the user close by starts hunting, and the view turns red.
        Alien watcher = null;
        foreach (Alien a in Alien.all)
        {
            if (a.kidnapper)
            {
                watcher = a;
            }
        }
        // Stand 5 m away, on a side where nothing blocks the view between the two.
        Vector3 eye_w = watcher.transform.position + Vector3.up * 1.7f;
        Vector3 stand = watcher.transform.position + watcher.transform.forward * 5.0f;
        for (int angle = 0; angle < 360; angle += 30)
        {
            Vector3 spot = watcher.transform.position + Quaternion.Euler(0, angle, 0) * watcher.transform.forward * 5.0f;
            if (!Physics.Linecast(eye_w, spot + Vector3.up * 1.6f, ~0, QueryTriggerInteraction.Ignore))
            {
                stand = spot;
                break;
            }
        }
        flow.place_near(stand);
        yield return null;
        desk.look_at(watcher.transform.position + Vector3.up * 1.5f);
        watcher.calm(0.0f);
        float wait_start = Time.time;
        while (!watcher.is_chasing && Time.time - wait_start < 3.0f)
        {
            yield return null;
        }
        yield return new WaitForSeconds(0.5f);
        Vector3 to_user = flow.head.transform.position - (watcher.transform.position + Vector3.up * 1.7f);
        bool blocked = Physics.Raycast(watcher.transform.position + Vector3.up * 1.7f, to_user.normalized, to_user.magnitude - 0.3f, ~0, QueryTriggerInteraction.Ignore);
        Debug.Log("[AutoTest] watcher " + watcher.name + " distance " + to_user.magnitude.ToString("0.0") + ", view blocked " + blocked + ", chasing " + watcher.is_chasing);
        bool hunting = watcher.is_chasing;
        bool red = flow.danger_renderer.enabled;
        shot("15b_danger");
        check("a watcher hunts the user it sees, and the view edges turn red", hunting && red);
        watcher.calm(300.0f);
        flow.place_near(new Vector3(-3.3f, 0, 1.75f));
        yield return new WaitForSeconds(1.0f);
        flow.go_to("Cockpit", "FromPlanet");
        yield return new WaitForSeconds(3.0f);
        shot("16_cockpit_powered");
        CockpitLever.throttle_value = 1.0f;
        FindAnyObjectByType<CockpitScreen>().launch();
        yield return new WaitForSeconds(5.0f);
        shot("17_launch_message");
        yield return new WaitForSeconds(9.0f);
        check("launch ends the game in the lobby", flow.current_scene == "Lobby" && GameState.cells_delivered.Count == 0);

        // Lobby: click "XR Simulator", check the simulator takes over, then come back.
        yield return new WaitForSeconds(1.0f);
        flow.reset_view();
        yield return new WaitForSeconds(0.3f);
        GameObject sim_button = GameObject.Find("Button XR Simulator");
        RectTransform sim_rt = (RectTransform)sim_button.transform;
        desk.look_at(sim_rt.TransformPoint(sim_rt.rect.center));
        yield return new WaitForSeconds(0.4f);
        yield return click(0.2f);
        yield return new WaitForSeconds(2.0f);
        int fake_devices = 0;
        foreach (InputDevice d in InputSystem.devices)
        {
            if (d.name.Contains("XRSimulated"))
            {
                fake_devices += 1;
            }
        }
        Debug.Log("[AutoTest] simulator mode " + flow.play_mode + ", fake devices " + fake_devices + ", head " + flow.head.transform.position);
        int crosshairs = 0;
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c.name == "Crosshair")
            {
                crosshairs += 1;
            }
        }
        Debug.Log("[AutoTest] crosshairs in simulator mode " + crosshairs + ", cursor " + Cursor.lockState);
        shot("18_simulator");
        yield return new WaitForSeconds(0.5f);
        flow.origin.transform.Rotate(0, 90, 0);
        yield return new WaitForSeconds(0.5f);
        shot("18b_simulator_turned");

        flow.origin.transform.Rotate(0, -90, 0);
        check("clicking XR Simulator starts the simulator", flow.play_mode == GameFlow.MODE_SIMULATOR && flow.GetComponent<DesktopMode>() == null &&
              GameObject.Find("XR Interaction Simulator") != null && fake_devices >= 3);

        flow.set_play_mode(GameFlow.MODE_KEYBOARD, true);
        yield return new WaitForSeconds(1.0f);
        desk = flow.GetComponent<DesktopMode>();
        desk.force_active = true;
        fake_devices = 0;
        foreach (InputDevice d in InputSystem.devices)
        {
            if (d.name.Contains("XRSimulated"))
            {
                fake_devices += 1;
            }
        }
        Vector3 back_from = flow.head.transform.position;
        desk.look_at(back_from + Vector3.back * 3.0f);
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.W));
        yield return new WaitForSeconds(0.3f);
        CharacterController cc = flow.origin.GetComponent<CharacterController>();
        Debug.Log("[AutoTest] while W: w pressed " + Keyboard.current.wKey.isPressed + ", speed " + desk.ground_speed() + ", cc enabled " + cc.enabled + ", grounded " + cc.isGrounded + ", busy " + flow.busy + ", keyboards " + InputSystem.devices.Count);
        yield return hold_key(Key.W, 0.3f);
        Debug.Log("[AutoTest] back to keyboard, fake devices " + fake_devices + ", walked " + (flow.head.transform.position - back_from).magnitude.ToString("0.00"));
        shot("19_keyboard_again");
        check("switching back to keyboard and mouse works", fake_devices == 0 && (flow.head.transform.position - back_from).magnitude > 0.3f);

        Debug.Log("[AutoTest] DONE, failures: " + failures);
        Application.Quit();
    }

    IEnumerator click(float seconds)
    {
        yield return press_mouse(true, false);
        yield return new WaitForSeconds(seconds);
        yield return press_mouse(false, false);
    }

    IEnumerator press_mouse(bool left, bool right)
    {
        MouseState state = new MouseState();
        state = state.WithButton(MouseButton.Left, left).WithButton(MouseButton.Right, right);
        InputSystem.QueueStateEvent(Mouse.current, state);
        yield return null;
        yield return null;
    }

    float speed_while_held = 0.0f;

    IEnumerator press_keys(float seconds, params Key[] keys)
    {
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(keys));
        yield return new WaitForSeconds(seconds);
        speed_while_held = desk.ground_speed();
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        yield return null;
        yield return null;
    }

    IEnumerator hold_key(Key key, float seconds)
    {
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(key));
        yield return new WaitForSeconds(seconds);
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        yield return null;
        yield return null;
    }

    void debug_ray()
    {
        NearFarInteractor hand = flow.origin.CameraFloorOffsetObject.transform.Find("Right Controller").GetComponentInChildren<NearFarInteractor>();
        Transform o = hand.curveOrigin;
        UnityEngine.EventSystems.RaycastResult r;
        bool ui = hand.TryGetCurrentUIRaycastResult(out r);
        string hovered = hand.interactablesHovered.Count > 0 ? hand.interactablesHovered[0].transform.name : "none";
        Debug.Log("[AutoTest] cam " + flow.head.transform.position + " fwd " + flow.head.transform.forward +
                  " | ray origin " + o.name + " " + o.position + " fwd " + o.forward +
                  " | ui " + (ui ? r.gameObject.name : "none") + " | hover " + hovered);
    }

    void check(string what, bool ok)
    {
        if (!ok)
        {
            failures += 1;
        }
        Debug.Log("[AutoTest] " + (ok ? "PASS " : "FAIL ") + what);
    }

    void report(string label)
    {
        Debug.Log("[AutoTest] " + label + ": scene=" + flow.current_scene + " gravity=" + Physics.gravity.y +
                  " eye=" + flow.eye_height().ToString("0.00") + " head=" + flow.head.transform.position);
    }

    void shot(string name)
    {
        StartCoroutine(shot_now(name));
    }

    // Reads the window's pixels at the end of the frame. (ScreenCapture returned an old
    // picture while the XR simulator was running.)
    IEnumerator shot_now(string name)
    {
        yield return new WaitForEndOfFrame();
        Texture2D tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
        string dir = System.IO.Path.GetDirectoryName(Application.consoleLogPath);
        if (string.IsNullOrEmpty(dir))
        {
            dir = Application.persistentDataPath;
        }
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "autotest_" + name + ".png"), tex.EncodeToPNG());
        Destroy(tex);
    }
}
