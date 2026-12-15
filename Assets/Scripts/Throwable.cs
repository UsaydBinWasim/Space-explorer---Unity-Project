using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Put on every object that can be thrown (bottles, flags, the crystal). The Grab
// Interactable already throws with the hand speed averaged over the last few frames
// (Throw Smoothing Duration). This caps the throw speed so a tracking glitch cannot
// fling things away, and uses continuous collision so fast objects do not pass
// through walls (proposal table 6). Select events are wired in the Inspector.
public class Throwable : MonoBehaviour
{
    public float max_speed = 10.0f;
    // What it sounds like when it hits something: 0 dull thud, 1 glass (the bottle
    // plays its own), 2 stone, 3 metal, 4 squeak (critter).
    public int material_sound = 0;
    float last_hit_sound = 0.0f;

    Rigidbody body;
    int cap_frames = 0;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.interpolation = RigidbodyInterpolation.Interpolate;
    }

    public void on_grabbed(SelectEnterEventArgs args)
    {
        HoverGlow.haptic(args.interactorObject, 0.4f, 0.06f);
        if (!(args.interactorObject is UnityEngine.XR.Interaction.Toolkit.Interactors.XRSocketInteractor))
        {
            SoundBank.play_at(SoundBank.grab(), transform.position, 0.4f);
        }
    }

    public void on_released(SelectExitEventArgs args)
    {
        cap_frames = 3;
        if (!(args.interactorObject is UnityEngine.XR.Interaction.Toolkit.Interactors.XRSocketInteractor))
        {
            SoundBank.play_at(SoundBank.release(), transform.position, 0.35f);
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        float speed = collision.relativeVelocity.magnitude;
        if (speed < 0.8f || material_sound == 1 || Time.time - last_hit_sound < 0.15f)
        {
            return;
        }
        last_hit_sound = Time.time;
        float volume = Mathf.Clamp01(speed / 6.0f) * 0.7f;
        AudioClip clip = SoundBank.thud();
        if (material_sound == 2)
        {
            clip = SoundBank.stone_knock();
        }
        else if (material_sound == 3)
        {
            clip = SoundBank.metal_hit();
        }
        else if (material_sound == 4)
        {
            clip = SoundBank.squeak();
        }
        SoundBank.play_at(clip, transform.position, volume);
    }

    void FixedUpdate()
    {
        if (cap_frames > 0)
        {
            cap_frames -= 1;
            if (!body.isKinematic && body.linearVelocity.magnitude > max_speed)
            {
                body.linearVelocity = body.linearVelocity.normalized * max_speed;
            }
        }
    }
}
