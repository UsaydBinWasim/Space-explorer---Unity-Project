using UnityEngine;
using UnityEngine.UI;

// The setup panel in the orbit lobby (user flow steps 2 and 3). Its buttons are wired
// to these functions with On Click events in the Inspector.
public class LobbyMenu : MonoBehaviour
{
    public Text height_text;
    public Text posture_text;
    public Text comfort_text;
    public Text play_text;                   // headset or keyboard and mouse
    public Text note_text;                   // floor hint, or a warning about the play mode
    public GameObject setup_page;
    public GameObject controls_page;

    void Start()
    {
        setup_page.SetActive(true);
        controls_page.SetActive(false);
    }

    void Update()
    {
        if (GameFlow.instance == null)
        {
            return;
        }
        height_text.text = "Your eyes are " + GameFlow.instance.eye_height().ToString("0.00") + " m above the floor.\nIf that looks wrong, use Higher or Lower.";
        posture_text.text = "Mode: " + (GameState.seated ? "Seated" : "Standing");
        string level = "Custom";
        if (GameState.vignette_on && !GameState.smooth_turn && !GameState.smooth_move)
        {
            level = "High (teleport only)";
        }
        else if (GameState.vignette_on && !GameState.smooth_turn && GameState.smooth_move)
        {
            level = "Medium (walk, snap turn)";
        }
        else if (!GameState.vignette_on && GameState.smooth_turn && GameState.smooth_move)
        {
            level = "Low (walk, smooth turn)";
        }
        comfort_text.text = "Comfort: " + level;

        GameFlow flow = GameFlow.instance;
        string[] names = { "Headset", "Keyboard and mouse", "XR Simulator" };
        play_text.text = "Play with: " + names[flow.play_mode];
        Color warn = new Color(1.0f, 0.4f, 0.3f);
        note_text.color = warn;
        if (flow.play_mode != GameFlow.MODE_HEADSET && flow.headset_found)
        {
            note_text.text = "A headset is connected, but " + names[flow.play_mode] + " is selected. Pick Headset to play in VR.";
        }
        else if (!flow.headset_found && wanted_headset)
        {
            note_text.text = "No headset was found when the game started, so it stays on keyboard and mouse.";
        }
        else
        {
            note_text.color = new Color(1.0f, 0.85f, 0.4f);
            if (flow.play_mode == GameFlow.MODE_KEYBOARD)
            {
                note_text.text = "Keyboard and mouse: WASD move, Space jump, Shift run, mouse look, left click use.";
            }
            else if (flow.play_mode == GameFlow.MODE_SIMULATOR)
            {
                note_text.text = "XR Simulator: its keys are in the panel at the bottom left of the screen.";
            }
            else
            {
                note_text.text = "Stand on the yellow circle. It should look like it is on your real floor.";
            }
        }
    }

    bool wanted_headset = false;

    public void play_headset()
    {
        wanted_headset = true;
        GameFlow.instance.set_play_mode(GameFlow.MODE_HEADSET, true);
    }

    public void play_desktop()
    {
        wanted_headset = false;
        GameFlow.instance.set_play_mode(GameFlow.MODE_KEYBOARD, true);
    }

    public void play_simulator()
    {
        wanted_headset = false;
        GameFlow.instance.set_play_mode(GameFlow.MODE_SIMULATOR, true);
    }

    public void standing()
    {
        GameFlow.instance.set_seated(false);
    }

    public void seated()
    {
        GameFlow.instance.set_seated(true);
    }

    public void higher()
    {
        GameFlow.instance.height_up();
    }

    public void lower()
    {
        GameFlow.instance.height_down();
    }

    public void reset_view()
    {
        GameFlow.instance.reset_view();
    }

    public void comfort_high()
    {
        GameFlow.instance.set_comfort_level(0);
    }

    public void comfort_medium()
    {
        GameFlow.instance.set_comfort_level(1);
    }

    public void comfort_low()
    {
        GameFlow.instance.set_comfort_level(2);
    }

    public void show_controls()
    {
        setup_page.SetActive(false);
        controls_page.SetActive(true);
    }

    public void show_setup()
    {
        setup_page.SetActive(true);
        controls_page.SetActive(false);
    }

    public void land()
    {
        GameFlow.instance.go_to("Cockpit", "Start");
    }
}
