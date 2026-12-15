using UnityEngine;

// Cockpit lighting. Until the three power cells are in, only the dim red emergency
// light works, and it flickers. With power back, the normal cabin light comes on.
public class CockpitPower : MonoBehaviour
{
    public Light fill;
    public AudioSource engine;

    bool powered;
    float flicker_until = 0.0f;

    void Start()
    {
        powered = GameState.cells_delivered.Count >= GameState.CELLS_NEEDED;
        if (powered)
        {
            fill.color = new Color(0.8f, 0.85f, 1.0f);
            fill.intensity = 0.9f;
        }
        else
        {
            fill.color = new Color(1.0f, 0.15f, 0.08f);
            fill.range = 7.0f;
        }
        if (engine != null && !powered)
        {
            // No power: the engine only coughs quietly.
            engine.volume = 0.05f;
            engine.pitch = 0.6f;
        }
    }

    void Update()
    {
        if (powered)
        {
            return;
        }
        // Slow pulse, and now and then a short dropout.
        float level = 1.1f + 0.3f * Mathf.Sin(Time.time * 1.3f);
        if (Time.time < flicker_until)
        {
            level *= 0.15f;
        }
        else if (Random.value < 0.004f)
        {
            flicker_until = Time.time + Random.Range(0.05f, 0.25f);
        }
        fill.intensity = level;
    }
}
