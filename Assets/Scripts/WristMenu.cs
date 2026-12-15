using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The small menu on the left wrist (FR6). It is a world space canvas on the left
// controller. Press X on the left controller (or N on the keyboard in the simulator)
// to show or hide it. Its buttons call GameFlow through On Click events set in the
// Inspector; this script only shows/hides the menu and keeps the labels up to date.
public class WristMenu : MonoBehaviour
{
    public GameObject panel;
    public Text vignette_label;
    public Text turn_label;
    public Text move_label;
    public Text direction_label;
    public Text posture_label;
    public Text height_label;

    InputAction toggle_action;
    Transform home;
    Vector3 home_position;
    Quaternion home_rotation;

    void Awake()
    {
        toggle_action = new InputAction("wrist_menu", InputActionType.Button);
        toggle_action.AddBinding("<XRController>{LeftHand}/primaryButton");
        toggle_action.AddBinding("<Keyboard>/n");
        toggle_action.performed += on_toggle;
        panel.SetActive(false);
        home = panel.transform.parent;
        home_position = panel.transform.localPosition;
        home_rotation = panel.transform.localRotation;
    }

    void OnEnable()
    {
        toggle_action.Enable();
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += on_scene_loaded;
    }

    void OnDisable()
    {
        toggle_action.Disable();
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= on_scene_loaded;
    }

    // The menu is closed and put back on the wrist whenever a new scene starts.
    void on_scene_loaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        panel.SetActive(false);
        put_back();
    }

    void put_back()
    {
        if (home != null && panel.transform.parent != home)
        {
            panel.transform.SetParent(home, false);
            panel.transform.localPosition = home_position;
            panel.transform.localRotation = home_rotation;
        }
    }

    void OnDestroy()
    {
        toggle_action.Dispose();
    }

    void on_toggle(InputAction.CallbackContext ctx)
    {
        panel.SetActive(!panel.activeSelf);

        // In keyboard and mouse mode both hands follow the view, so a menu on the
        // wrist moves with the crosshair and can never be pointed at. There it is put
        // once in front of the camera instead, and back on the wrist when closed.
        GameFlow flow = GameFlow.instance;
        bool desktop = flow != null && flow.GetComponent<DesktopMode>() != null;
        if (desktop && panel.activeSelf)
        {
            Transform cam = flow.head.transform;
            Vector3 forward = cam.forward;
            forward.y = 0.0f;
            forward.Normalize();
            panel.transform.SetParent(flow.transform, true);
            panel.transform.position = cam.position + forward * 0.75f + Vector3.down * 0.02f;
            panel.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }
        else
        {
            put_back();
        }
        if (GameFlow.instance != null)
        {
            GameFlow.instance.near_audio.PlayOneShot(SoundBank.click(), 0.5f);
        }
    }

    void Update()
    {
        if (!panel.activeSelf)
        {
            return;
        }
        // A menu left floating in keyboard and mouse mode closes when you walk away.
        if (panel.transform.parent != home && GameFlow.instance != null &&
            (panel.transform.position - GameFlow.instance.head.transform.position).magnitude > 2.0f)
        {
            panel.SetActive(false);
            put_back();
            return;
        }
        vignette_label.text = "Vignette: " + (GameState.vignette_on ? "On" : "Off");
        turn_label.text = "Turn: " + (GameState.smooth_turn ? "Smooth" : "Snap 45");
        move_label.text = "Move: " + (GameState.smooth_move ? "Walk" : "Teleport");
        direction_label.text = "Forward: " + (GameState.hand_relative_move ? "Hand" : "Head");
        posture_label.text = GameState.seated ? "Seated" : "Standing";
        height_label.text = "Height " + (GameState.height_offset >= 0 ? "+" : "") + GameState.height_offset.ToString("0.00") + " m";
    }
}
