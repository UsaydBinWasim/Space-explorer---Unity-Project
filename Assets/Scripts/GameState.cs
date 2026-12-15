using System.Collections.Generic;
using UnityEngine;

// Everything that has to survive a scene change lives here as plain static data.
// Comfort settings and the best scores are also written to disk with PlayerPrefs.
public static class GameState
{
    // Comfort settings (saved)
    public static bool vignette_on = true;
    public static bool smooth_turn = false;
    public static bool smooth_move = true;        // false means the left stick teleports instead
    public static bool hand_relative_move = false;
    public static bool seated = false;
    public static float height_offset = 0.0f;     // metres added to the eye height

    // Session data (lost on restart or quit)
    public static Dictionary<string, bool> switches = new Dictionary<string, bool>();
    public static Dictionary<string, int> alien_lines = new Dictionary<string, int>();
    public static Dictionary<string, Pose> planted_flags = new Dictionary<string, Pose>();
    public static int kidnap_count = 0;
    public static int bottles_broken = 0;
    public static float throttle = 0.0f;

    // The mission: three power cells must go into the port next to the shuttle door
    // before the shuttle can take off.
    public static HashSet<string> cells_delivered = new HashSet<string>();
    public static bool traded = false;            // Mok gave his cell for a bottle
    public static bool shrine_robbed = false;     // the stone circle's cell was taken once
    public const int CELLS_NEEDED = 3;

    // Saved scores
    public static int total_kidnaps = 0;
    public static int total_bottles = 0;

    static bool loaded = false;

    public static void load()
    {
        if (loaded)
        {
            return;
        }
        loaded = true;
        vignette_on = PlayerPrefs.GetInt("vignette_on", 1) == 1;
        smooth_turn = PlayerPrefs.GetInt("smooth_turn", 0) == 1;
        smooth_move = PlayerPrefs.GetInt("smooth_move", 1) == 1;
        hand_relative_move = PlayerPrefs.GetInt("hand_relative_move", 0) == 1;
        seated = PlayerPrefs.GetInt("seated", 0) == 1;
        height_offset = PlayerPrefs.GetFloat("height_offset", 0.0f);
        total_kidnaps = PlayerPrefs.GetInt("total_kidnaps", 0);
        total_bottles = PlayerPrefs.GetInt("total_bottles", 0);
    }

    public static void save()
    {
        PlayerPrefs.SetInt("vignette_on", vignette_on ? 1 : 0);
        PlayerPrefs.SetInt("smooth_turn", smooth_turn ? 1 : 0);
        PlayerPrefs.SetInt("smooth_move", smooth_move ? 1 : 0);
        PlayerPrefs.SetInt("hand_relative_move", hand_relative_move ? 1 : 0);
        PlayerPrefs.SetInt("seated", seated ? 1 : 0);
        PlayerPrefs.SetFloat("height_offset", height_offset);
        PlayerPrefs.SetInt("total_kidnaps", total_kidnaps);
        PlayerPrefs.SetInt("total_bottles", total_bottles);
        PlayerPrefs.Save();
    }

    // Comfort level presets used by the lobby. 0 = most comfortable, 2 = least.
    public static void apply_comfort_level(int level)
    {
        if (level == 0)
        {
            vignette_on = true;
            smooth_turn = false;
            smooth_move = false;
        }
        else if (level == 1)
        {
            vignette_on = true;
            smooth_turn = false;
            smooth_move = true;
        }
        else
        {
            vignette_on = false;
            smooth_turn = true;
            smooth_move = true;
        }
    }

    public static void reset_session()
    {
        switches.Clear();
        alien_lines.Clear();
        planted_flags.Clear();
        kidnap_count = 0;
        bottles_broken = 0;
        throttle = 0.0f;
        cells_delivered.Clear();
        traded = false;
        shrine_robbed = false;
    }

    public static bool get_switch(string id)
    {
        bool value;
        if (switches.TryGetValue(id, out value))
        {
            return value;
        }
        return false;
    }
}
