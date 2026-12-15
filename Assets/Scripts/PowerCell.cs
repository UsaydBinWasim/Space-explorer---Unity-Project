using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// A glowing power cell. Three are hidden around the planet; carry them to the power
// port beside the shuttle door (PowerPort) so the shuttle can take off.
//
// The cell in the stone circle is watched: lifting it wakes the kidnapper aliens, who
// come after the user for a while (Alien.alarm).
public class PowerCell : MonoBehaviour
{
    public string cell_id = "cell";
    public bool watched = false;              // the shrine cell
    public Light glow;

    public static List<PowerCell> all = new List<PowerCell>();
    AudioSource hum;
    float last_alarm = -100.0f;

    void Awake()
    {
        if (GameState.cells_delivered.Contains(cell_id))
        {
            // Already in the port: this one is gone from the world.
            Destroy(gameObject);
            return;
        }
        hum = gameObject.AddComponent<AudioSource>();
        SoundBank.set_3d(hum);
        hum.maxDistance = 8.0f;
        hum.clip = SoundBank.cell_hum();
        hum.loop = true;
        hum.volume = 0.18f;
        hum.Play();
    }

    void OnEnable()
    {
        all.Add(this);
    }

    void OnDisable()
    {
        all.Remove(this);
    }

    void Update()
    {
        if (glow != null)
        {
            glow.intensity = 0.8f + 0.4f * Mathf.Sin(Time.time * 3.0f + cell_id.Length);
        }
    }

    // Wired to the grab interactable's Select Entered.
    public void on_grabbed(SelectEnterEventArgs args)
    {
        if (args.interactorObject is XRSocketInteractor)
        {
            return;
        }
        SoundBank.play_at(SoundBank.chime(), transform.position, 0.3f, 1.2f);
        if (watched && Time.time - last_alarm > 20.0f)
        {
            last_alarm = Time.time;
            GameState.shrine_robbed = true;
            SoundBank.play_at(SoundBank.warning(), transform.position, 0.8f);
            Alien.alarm();
            if (GameFlow.instance != null)
            {
                GameFlow.instance.show_dialogue("The stones", "A low moan rolls out of the stones. Somewhere, the watchers wake up. RUN.", transform.position + Vector3.up * 0.8f);
            }
        }
    }
}
