using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

// The one object that lives through every scene change (proposal section 2.3). It
// holds the player rig, the black fade screen, the dialogue box and the kidnap
// message. It changes scenes with a fade, places the player at the new scene's start
// point and applies gravity and comfort settings.
//
// It is made automatically before the first scene loads, from
// Assets/Resources/Persistent.prefab, so you can press Play in any scene.
public class GameFlow : MonoBehaviour
{
    public static GameFlow instance;

    public XROrigin origin;
    public Camera head;
    public ControllerInputActionManager left_input;
    public ControllerInputActionManager right_input;
    public DynamicMoveProvider move_provider;
    public JumpProvider jump_provider;
    public GravityProvider gravity_provider;
    public TunnelingVignetteController vignette;
    public Renderer fade_renderer;
    public GameObject message_root;
    public Text message_text;
    public GameObject dialogue_root;
    public Text dialogue_name;
    public Text dialogue_text;
    public Renderer danger_renderer;          // red edge of the view when aliens are close
    public AudioSource near_audio;

    public string current_scene = "";
    public bool busy = false;
    public bool simulated = false;            // true in keyboard and mouse mode
    public bool headset_found = false;        // a headset was running when the game started
    public GameObject simulator_prefab;       // XR Interaction Simulator (fake headset and controllers)

    // How the game is played. Picked on the lobby panel and saved.
    public const int MODE_HEADSET = 0;
    public const int MODE_KEYBOARD = 1;       // DesktopMode: plain mouse look, WASD, click
    public const int MODE_SIMULATOR = 2;      // XR Interaction Simulator on the monitor
    public int play_mode = MODE_KEYBOARD;
    GameObject simulator;

    Material fade_material;
    float transition_alpha = 0.0f;
    float wall_alpha = 0.0f;
    float dialogue_hide_time = 0.0f;
    string pending_spawn = "Start";
    Transform current_spawn;
    Collider[] wall_hits = new Collider[8];

    // Jumping. XRI's Jump Provider ends the jump early and falls too fast, so the
    // jump is done here: start with speed sqrt(2 g h) and let the scene gravity slow
    // it down. On Mars (g = 3.71, h = 0.84) that is a slow jump of about 1.3 s.
    public bool jump_allowed = false;
    public float jump_height = 0.84f;
    float jump_speed = 0.0f;
    bool jumping = false;
    CharacterController body;

    // Sprint: click the left stick (or hold Shift in keyboard and mouse mode).
    public const float WALK_SPEED = 1.4f;
    public const float SPRINT_SPEED = 3.4f;
    public bool sprint = false;
    public const float REACH = 3.5f;

    // Footsteps: a soft step sound every stride while walking on the ground.
    AudioSource step_audio;
    Vector3 last_body_position;
    float stride = 0.0f;
    UnityEngine.InputSystem.InputAction sprint_action;

    // Music: two sources so one track can fade into the other.
    AudioSource[] music = new AudioSource[2];
    int music_playing = -1;
    int music_current = 0;
    const float MUSIC_VOLUME = 0.4f;

    // Danger: how close the nearest hunting alien is (0 to 1), shown as red view
    // edges and heard as a heartbeat.
    Material danger_material;
    float danger = 0.0f;
    AudioSource heart;

    // Controller rays are hidden while the screen is black.
    LineRenderer[] ray_lines;
    bool rays_hidden = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void bootstrap()
    {
        if (instance != null)
        {
            return;
        }
        GameObject prefab = Resources.Load<GameObject>("Persistent");
        if (prefab == null)
        {
            Debug.LogError("Persistent prefab missing. Run Space Explorer > 2. Build Scenes in the editor.");
            return;
        }
        Instantiate(prefab).name = "Persistent";
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);
        GameState.load();
        fade_material = fade_renderer.material;
        transition_alpha = 1.0f;
        set_fade_alpha(1.0f);
        message_root.SetActive(false);
        dialogue_root.SetActive(false);
        SceneManager.sceneLoaded += on_scene_loaded;
        danger_material = danger_renderer.material;
        danger_renderer.enabled = false;
        heart = gameObject.AddComponent<AudioSource>();
        heart.clip = SoundBank.heartbeat();
        heart.loop = true;
        heart.spatialBlend = 0.0f;
        heart.playOnAwake = false;
        for (int i = 0; i < 2; i++)
        {
            music[i] = gameObject.AddComponent<AudioSource>();
            music[i].loop = true;
            music[i].spatialBlend = 0.0f;
            music[i].volume = 0.0f;
            music[i].playOnAwake = false;
        }
    }

    // Fades from the current music to the track for this scene (0 inside, 1 outside).
    void set_music(int track)
    {
        if (track == music_playing)
        {
            return;
        }
        music_playing = track;
        AudioSource from = music[music_current];
        music_current = 1 - music_current;
        AudioSource to = music[music_current];
        to.clip = track == 1 ? SoundBank.music_outside() : SoundBank.music_inside();
        to.Play();
        StartCoroutine(cross_fade(from, to, 2.5f));
    }

    IEnumerator cross_fade(AudioSource from, AudioSource to, float seconds)
    {
        float from_start = from.volume;
        float t = 0.0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / seconds);
            from.volume = from_start * (1.0f - u);
            to.volume = MUSIC_VOLUME * u;
            yield return null;
        }
        from.Stop();
    }

    IEnumerator Start()
    {
        // Wait a frame so the XR system has started, then see if a headset is running.
        // The player picks headset or keyboard and mouse in the lobby; without a
        // headset it is always keyboard and mouse.
        yield return null;
        headset_found = UnityEngine.XR.XRSettings.isDeviceActive;
        int wanted = PlayerPrefs.GetInt("play_mode", headset_found ? MODE_HEADSET : MODE_KEYBOARD);
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-autotest") >= 0)
        {
            wanted = MODE_KEYBOARD;
        }
        set_play_mode(wanted, false);
        // The first scene was loaded before we existed, so set it up now.
        on_scene_loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        yield return fade_to(0.0f, 0.5f);
    }

    // Switches between the headset, keyboard and mouse, and the XR simulator. The two
    // monitor modes stop a connected headset's display, so the game shows on the
    // monitor. Without a headset, headset mode falls back to keyboard and mouse.
    public void set_play_mode(int mode, bool remember)
    {
        if (remember)
        {
            PlayerPrefs.SetInt("play_mode", mode);
            PlayerPrefs.Save();
        }
        if (mode == MODE_HEADSET && !headset_found)
        {
            mode = MODE_KEYBOARD;
        }
        // Undo the old mode.
        DesktopMode desk = GetComponent<DesktopMode>();
        if (mode != MODE_KEYBOARD && desk != null)
        {
            desk.end();
            DestroyImmediate(desk);
        }
        if (mode != MODE_SIMULATOR && simulator != null)
        {
            Destroy(simulator);
            simulator = null;
        }
        // Start the new one.
        play_mode = mode;
        simulated = mode == MODE_KEYBOARD;
        set_xr_running(mode == MODE_HEADSET);
        if (mode == MODE_KEYBOARD && GetComponent<DesktopMode>() == null)
        {
            gameObject.AddComponent<DesktopMode>().begin(this);
        }
        if (mode == MODE_SIMULATOR && simulator == null && simulator_prefab != null)
        {
            simulator = Instantiate(simulator_prefab);
            simulator.name = "XR Interaction Simulator";
            DontDestroyOnLoad(simulator);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        apply_comfort();
    }

    void set_xr_running(bool run)
    {
        if (!headset_found)
        {
            return;
        }
        UnityEngine.XR.Management.XRGeneralSettings general = UnityEngine.XR.Management.XRGeneralSettings.Instance;
        if (general == null || general.Manager == null || general.Manager.activeLoader == null)
        {
            return;
        }
        if (run)
        {
            general.Manager.StartSubsystems();
        }
        else
        {
            general.Manager.StopSubsystems();
        }
    }

    void OnDestroy()
    {
        if (instance == this)
        {
            SceneManager.sceneLoaded -= on_scene_loaded;
            GameState.save();
        }
    }

    void OnApplicationPause(bool paused)
    {
        if (paused)
        {
            GameState.save();
        }
    }

    void on_scene_loaded(Scene scene, LoadSceneMode mode)
    {
        current_scene = scene.name;
        dialogue_root.SetActive(false);
        ScenePoint point = FindAnyObjectByType<ScenePoint>();
        if (point == null)
        {
            Physics.gravity = new Vector3(0, -9.81f, 0);
            return;
        }
        Physics.gravity = new Vector3(0, -point.gravity, 0);
        set_music(point.music);
        jump_provider.enabled = false;
        jump_allowed = point.allow_jump;
        jump_height = point.jump_height;
        end_jump();
        head.clearFlags = point.use_skybox ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
        head.backgroundColor = point.background;
        current_spawn = point.find_spawn(pending_spawn);
        place_at(current_spawn);
        pending_spawn = "Start";

        // World space menus need the camera to turn controller rays into UI clicks.
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (c.renderMode == RenderMode.WorldSpace)
            {
                c.worldCamera = head;
            }
        }
    }

    void Update()
    {
        if (body == null)
        {
            body = origin.GetComponent<CharacterController>();
            sprint_action = new UnityEngine.InputSystem.InputAction("sprint", UnityEngine.InputSystem.InputActionType.Button, "<XRController>{LeftHand}/{Primary2DAxisClick}");
            sprint_action.performed += ctx => sprint = !sprint;
            sprint_action.Enable();
            // The hand rays reach 3.5 m: far enough for menus and to pull an item to the
            // hand from a short distance, but you have to walk up to things and aliens.
            foreach (UnityEngine.XR.Interaction.Toolkit.Interactors.Casters.CurveInteractionCaster c in origin.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.Casters.CurveInteractionCaster>(true))
            {
                c.castDistance = REACH;
            }
            // The UI system would otherwise move between buttons with WASD and press
            // the selected one with Space, which clicks menu buttons by itself.
            UnityEngine.EventSystems.EventSystem events = FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>();
            if (events != null)
            {
                events.sendNavigationEvents = false;
            }
            step_audio = head.gameObject.AddComponent<AudioSource>();
            step_audio.playOnAwake = false;
            last_body_position = origin.transform.position;
        }

        // Sprint is only for walking, not for the teleport (high comfort) setting.
        move_provider.moveSpeed = (sprint && GameState.smooth_move) ? SPRINT_SPEED : WALK_SPEED;

        Vector3 moved = origin.transform.position - last_body_position;
        last_body_position = origin.transform.position;
        moved.y = 0.0f;
        bool grounded = simulated ? body.isGrounded : gravity_provider.isGrounded;
        if (!jumping && grounded && moved.magnitude < 0.5f)
        {
            stride += moved.magnitude;
            float length = -Physics.gravity.y < 5.0f ? 1.0f : 0.7f;
            if (stride > length)
            {
                stride = 0.0f;
                step_audio.pitch = Random.Range(0.85f, 1.15f) * (-Physics.gravity.y < 5.0f ? 0.8f : 1.0f);
                step_audio.PlayOneShot(SoundBank.step(), 0.2f);
            }
        }

        if (simulated)
        {
            // Keyboard and mouse mode moves and jumps the body itself (DesktopMode).
            return;
        }
        bool pressed = jump_provider.jumpInput.ReadWasPerformedThisFrame();
        if (pressed && jump_allowed && !jumping && !busy && gravity_provider.isGrounded)
        {
            jumping = true;
            jump_speed = Mathf.Sqrt(2.0f * -Physics.gravity.y * jump_height);
            gravity_provider.enabled = false;
        }
        if (jumping)
        {
            jump_speed += Physics.gravity.y * Time.deltaTime;
            body.Move(Vector3.up * jump_speed * Time.deltaTime);
            if (jump_speed < 0.0f && body.isGrounded)
            {
                end_jump();
                SoundBank.play_at(SoundBank.thud(), origin.transform.position, 0.4f);
            }
        }
    }

    void end_jump()
    {
        jumping = false;
        jump_speed = 0.0f;
        gravity_provider.enabled = !simulated;
    }

    void LateUpdate()
    {
        // Fade the view to black while the head is inside a wall (proposal table 6).
        float target = 0.0f;
        int count = Physics.OverlapSphereNonAlloc(head.transform.position, 0.1f, wall_hits, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (wall_hits[i].CompareTag("Wall"))
            {
                target = 1.0f;
            }
        }
        wall_alpha = Mathf.MoveTowards(wall_alpha, target, Time.deltaTime * 6.0f);
        set_fade_alpha(Mathf.Max(transition_alpha, wall_alpha));

        // Red view edges and a heartbeat when a hunting alien is close.
        float want = 0.0f;
        if (!busy)
        {
            foreach (Alien a in Alien.all)
            {
                want = Mathf.Max(want, a.threat());
            }
        }
        danger = Mathf.MoveTowards(danger, want, Time.deltaTime * (want > danger ? 4.0f : 1.5f));
        float pulse = danger * (0.85f + 0.15f * Mathf.Sin(Time.time * (6.0f + danger * 8.0f)));
        danger_material.SetFloat("_Amount", pulse);
        danger_renderer.enabled = danger > 0.01f;
        if (danger > 0.05f && !heart.isPlaying)
        {
            heart.Play();
        }
        else if (danger < 0.02f && heart.isPlaying)
        {
            heart.Stop();
        }
        heart.volume = danger * 0.9f;
        heart.pitch = 1.0f + danger * 0.7f;

        if (dialogue_root.activeSelf && Time.time > dialogue_hide_time)
        {
            dialogue_root.SetActive(false);
        }
    }

    // ------------------------------------------------------------ scene changes

    public void go_to(string scene_name, string spawn_name)
    {
        if (busy)
        {
            return;
        }
        StartCoroutine(change_scene(scene_name, spawn_name, null));
    }

    public void kidnap()
    {
        if (busy)
        {
            return;
        }
        GameState.kidnap_count += 1;
        GameState.total_kidnaps += 1;
        GameState.save();
        near_audio.PlayOneShot(SoundBank.kidnap(), 0.9f);
        string text = "Cold hands. A bright light. Then nothing...\n\nYou wake up back in your seat.";
        StartCoroutine(change_scene("Cockpit", "Start", text));
    }

    IEnumerator change_scene(string scene_name, string spawn_name, string message)
    {
        busy = true;
        yield return fade_to(1.0f, 0.35f);
        float black_start = Time.time;
        if (message != null)
        {
            message_text.text = message;
            message_root.SetActive(true);
        }
        pending_spawn = spawn_name;
        AsyncOperation op = SceneManager.LoadSceneAsync(scene_name);
        while (!op.isDone)
        {
            yield return null;
        }
        // Keep a message readable, but never more than about 2 s of black (NFR3).
        float min_black = message != null ? 1.6f : 0.1f;
        while (Time.time - black_start < min_black)
        {
            yield return null;
        }
        message_root.SetActive(false);
        // A sound near the user helps them get their bearings after the fade.
        near_audio.PlayOneShot(SoundBank.door(), 0.25f);
        yield return fade_to(0.0f, 0.35f);
        busy = false;
    }

    // Take off: only with all three cells in and the throttle pushed up. Called by the
    // cockpit LAUNCH button. Returns what the cockpit screen should say.
    public string try_launch()
    {
        if (busy)
        {
            return "";
        }
        if (GameState.cells_delivered.Count < GameState.CELLS_NEEDED)
        {
            return "NO POWER. " + GameState.cells_delivered.Count + " OF 3 CELLS";
        }
        if (CockpitLever.throttle_value < 0.8f)
        {
            return "PUSH THE THROTTLE UP";
        }
        StartCoroutine(launch_routine());
        return "LAUNCHING";
    }

    IEnumerator launch_routine()
    {
        busy = true;
        near_audio.PlayOneShot(SoundBank.launch(), 1.0f);
        Vector3 start = origin.transform.position;
        float t = 0.0f;
        while (t < 3.5f)
        {
            t += Time.deltaTime;
            origin.transform.position = start + Random.insideUnitSphere * (t / 3.5f) * 0.025f;
            yield return null;
        }
        origin.transform.position = start;
        yield return fade_to(1.0f, 1.0f);
        message_text.text = "The engines roar and the red planet falls away below you.\n\nYou got off the planet alive.\nTaken by the aliens: " + GameState.kidnap_count + ".   Flags planted: " + GameState.planted_flags.Count + " of 3.\n\nThank you for playing.";
        message_root.SetActive(true);
        float wait = 0.0f;
        while (wait < 6.0f)
        {
            wait += Time.deltaTime;
            yield return null;
        }
        message_root.SetActive(false);
        GameState.reset_session();
        GameState.save();
        CockpitLever.throttle_value = 0.0f;
        busy = false;
        go_to("Lobby", "Start");
    }

    IEnumerator fade_to(float target, float seconds)
    {
        float start = transition_alpha;
        float t = 0.0f;
        while (t < seconds)
        {
            t += Time.deltaTime;
            transition_alpha = Mathf.Lerp(start, target, t / seconds);
            yield return null;
        }
        transition_alpha = target;
    }

    void set_fade_alpha(float a)
    {
        Color c = fade_material.color;
        c.a = a;
        fade_material.color = c;
        fade_renderer.enabled = a > 0.001f;

        // The rays are drawn after the fade quad, so hide them on a black screen.
        bool hide = a > 0.5f || simulated;
        if (hide != rays_hidden)
        {
            rays_hidden = hide;
            ray_lines = origin.GetComponentsInChildren<LineRenderer>(true);
            foreach (LineRenderer l in ray_lines)
            {
                l.forceRenderingOff = hide;
            }
        }
    }

    // ------------------------------------------------------------ player placement

    // Moves and turns the rig so the user's head stands on the spawn point and looks
    // the way the spawn point faces. Works for any real room position of the user.
    public void place_at(Transform spawn)
    {
        Transform rig = origin.transform;
        float delta = Mathf.DeltaAngle(head.transform.eulerAngles.y, spawn.eulerAngles.y);
        rig.RotateAround(head.transform.position, Vector3.up, delta);
        Vector3 cam = head.transform.position;
        Vector3 offset = new Vector3(spawn.position.x - cam.x, spawn.position.y - rig.position.y, spawn.position.z - cam.z);
        rig.position += offset;
        Physics.SyncTransforms();
    }

    // Moves the player so the head stands at a point (used by AutoTest).
    public void place_near(Vector3 point)
    {
        Vector3 offset = origin.transform.position - head.transform.position;
        offset.y = 0.0f;
        origin.transform.position = new Vector3(point.x, origin.transform.position.y, point.z) + offset;
        Physics.SyncTransforms();
    }

    public void reset_view()
    {
        if (current_spawn == null)
        {
            return;
        }
        Transform rig = origin.transform;
        float delta = Mathf.DeltaAngle(head.transform.eulerAngles.y, current_spawn.eulerAngles.y);
        rig.RotateAround(head.transform.position, Vector3.up, delta);
        Physics.SyncTransforms();
        near_audio.PlayOneShot(SoundBank.click(), 0.6f);
    }

    // ------------------------------------------------------------ comfort settings

    public void apply_comfort()
    {
        left_input.smoothMotionEnabled = GameState.smooth_move;
        right_input.smoothMotionEnabled = GameState.smooth_move;
        left_input.smoothTurnEnabled = GameState.smooth_turn;
        right_input.smoothTurnEnabled = GameState.smooth_turn;
        DynamicMoveProvider.MovementDirection dir = GameState.hand_relative_move ?
            DynamicMoveProvider.MovementDirection.HandRelative : DynamicMoveProvider.MovementDirection.HeadRelative;
        move_provider.leftHandMovementDirection = dir;
        move_provider.rightHandMovementDirection = dir;
        // The comfort vignette is for headsets; on a monitor it only gets in the way.
        vignette.gameObject.SetActive(GameState.vignette_on && !simulated);

        if (GameState.seated || play_mode != MODE_HEADSET)
        {
            // Seated: the headset height is ignored and a standing eye height is used.
            // The monitor modes have no real floor either, so they use the same.
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
            float eye = (play_mode != MODE_HEADSET && !GameState.seated ? 1.6f : 1.5f) + GameState.height_offset;
            origin.CameraYOffset = eye;
            if (simulated)
            {
                // With no XR device at all (keyboard and mouse mode) the XR Origin never
                // gets a tracking mode, so it ignores CameraYOffset. Move the offset
                // object ourselves so Seated, Higher and Lower still work.
                Vector3 p = origin.CameraFloorOffsetObject.transform.localPosition;
                p.y = eye;
                origin.CameraFloorOffsetObject.transform.localPosition = p;
            }
        }
        else
        {
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            Vector3 p = origin.CameraFloorOffsetObject.transform.localPosition;
            p.y = GameState.height_offset;
            origin.CameraFloorOffsetObject.transform.localPosition = p;
        }
        GameState.save();
    }

    public void toggle_vignette()
    {
        GameState.vignette_on = !GameState.vignette_on;
        apply_comfort();
    }

    public void toggle_turn()
    {
        GameState.smooth_turn = !GameState.smooth_turn;
        apply_comfort();
    }

    public void toggle_move()
    {
        GameState.smooth_move = !GameState.smooth_move;
        apply_comfort();
    }

    public void toggle_hand_relative()
    {
        GameState.hand_relative_move = !GameState.hand_relative_move;
        apply_comfort();
    }

    public void set_seated(bool seated)
    {
        GameState.seated = seated;
        apply_comfort();
    }

    public void toggle_seated()
    {
        set_seated(!GameState.seated);
    }

    public void height_up()
    {
        GameState.height_offset = Mathf.Clamp(GameState.height_offset + 0.05f, -0.5f, 0.5f);
        apply_comfort();
    }

    public void height_down()
    {
        GameState.height_offset = Mathf.Clamp(GameState.height_offset - 0.05f, -0.5f, 0.5f);
        apply_comfort();
    }

    public void set_comfort_level(int level)
    {
        GameState.apply_comfort_level(level);
        apply_comfort();
    }

    public float eye_height()
    {
        return head.transform.position.y - origin.transform.position.y;
    }

    public void restart()
    {
        GameState.reset_session();
        go_to("Lobby", "Start");
    }

    public void quit()
    {
        GameState.save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ------------------------------------------------------------ dialogue

    // Shows a line of dialogue beside the speaker, a little to the right of the line
    // from the user to the speaker, at eye height and facing the user. So the box
    // never covers the speaker's face.
    public void show_dialogue(string speaker, string line, Vector3 speaker_position)
    {
        Vector3 eye = head.transform.position;
        Vector3 dir = speaker_position - eye;
        dir.y = 0.0f;
        float distance = dir.magnitude;
        if (distance < 0.01f)
        {
            dir = head.transform.forward;
            dir.y = 0.0f;
            distance = 1.0f;
        }
        dir.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        float along = Mathf.Clamp(distance * 0.6f, 0.8f, 1.6f);
        Vector3 pos = eye + dir * along + right * along * 0.45f;
        pos.y = eye.y - 0.05f;
        Transform t = dialogue_root.transform;
        t.position = pos;
        t.rotation = Quaternion.LookRotation(pos - eye, Vector3.up);
        dialogue_name.text = speaker;
        dialogue_text.text = line;
        dialogue_root.SetActive(true);
        dialogue_hide_time = Time.time + 6.0f;
    }
}
