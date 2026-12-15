using UnityEngine;
using UnityEngine.UI;

// The status screen on the dashboard. Shows how many times the user was kidnapped
// (user flow step 7) and a few other numbers. A "screens" switch turns it on and off.
public class CockpitScreen : MonoBehaviour
{
    public Text text;
    public GameObject screen_root;
    public string switch_id = "screen_off";

    void Start()
    {
        set_power(GameState.get_switch(switch_id));
    }

    string launch_note = "";
    float launch_note_until = 0.0f;

    void Update()
    {
        int cells = GameState.cells_delivered.Count;
        string goal;
        if (cells < GameState.CELLS_NEEDED)
        {
            goal = "MAIN POWER: OFFLINE (" + cells + " of 3 cells)\nGOAL: find 3 power cells and put them in\nthe port beside the door outside. Ask Zib.";
        }
        else
        {
            goal = "MAIN POWER: ONLINE\nGOAL: throttle up, then press LAUNCH.";
        }
        if (Time.time < launch_note_until)
        {
            goal += "\n>> " + launch_note;
        }
        text.text =
            "SHUTTLE STATUS\n" +
            goal + "\n" +
            "Throttle: " + Mathf.RoundToInt(CockpitLever.throttle_value * 100.0f) + "%\n" +
            "Taken by aliens: " + GameState.kidnap_count + "   Flags: " + GameState.planted_flags.Count + " of 3";
    }

    // Wired to the LAUNCH button.
    public void launch()
    {
        if (GameFlow.instance == null)
        {
            return;
        }
        launch_note = GameFlow.instance.try_launch();
        launch_note_until = Time.time + 4.0f;
        if (launch_note != "LAUNCHING")
        {
            SoundBank.play_at(SoundBank.warning(), transform.position, 0.6f);
        }
    }

    // Wired to the 'screen off' switch's On Toggled event.
    public void set_power(bool switched_off)
    {
        screen_root.SetActive(!switched_off);
    }
}
