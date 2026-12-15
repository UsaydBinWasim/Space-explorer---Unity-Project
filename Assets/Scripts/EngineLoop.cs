using UnityEngine;

// Starts the cockpit engine hum. The throttle and joystick change its pitch and volume.
[RequireComponent(typeof(AudioSource))]
public class EngineLoop : MonoBehaviour
{
    void Start()
    {
        AudioSource source = GetComponent<AudioSource>();
        source.clip = SoundBank.engine();
        source.loop = true;
        source.volume = 0.12f;
        source.Play();
    }
}
