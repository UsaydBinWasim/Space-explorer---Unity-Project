using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Throttle lever or joystick (FR2). The handle is a Grab Interactable, but the grab
// does not move it (Track Position and Track Rotation are off). Instead this script
// turns the handle around its pivot towards the hand, so it can only tilt within its
// limits and can never be pulled out of its base. It also reads how far it is pushed
// and changes the engine sound. A joystick springs back to the middle when let go; the
// throttle stays where it is left.
//
// (The first version used a Rigidbody on a physics joint with Velocity Tracking. The
// grab pushed the handle harder than the joint could hold it, so it could be dragged
// out of the dashboard.)
public class CockpitLever : MonoBehaviour
{
    public bool is_throttle = true;
    public float max_angle = 30.0f;
    public float handle_length = 0.2f;       // pivot to the grab point
    public float spring_speed = 6.0f;        // joystick return speed
    public AudioSource engine;               // shared engine loop in the cockpit

    public static float throttle_value = 0.0f;   // 0..1
    public static float stick_value = 0.0f;      // 0..1, how far the joystick is tilted

    XRGrabInteractable grab;
    Transform base_parent;                   // the lever base (the grab unparents the handle while held)
    Vector3 pivot_local;                     // handle pivot in the base's space
    Quaternion rest_rotation;
    float last_click_step = -1.0f;
    Transform hand;
    Vector3 grab_point_in_hand;              // where the handle tip was, in the hand's space

    void Awake()
    {
        rest_rotation = transform.localRotation;
        base_parent = transform.parent;
        pivot_local = transform.localPosition;
        grab = GetComponent<XRGrabInteractable>();
        if (grab != null)
        {
            grab.trackPosition = false;
            grab.trackRotation = false;
            grab.throwOnDetach = false;
        }
        // Old scenes still have a physics joint; the handle is moved by this script now.
        foreach (Joint j in GetComponents<Joint>())
        {
            Destroy(j);
        }
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.useGravity = false;
        }
    }

    void Start()
    {
        if (is_throttle)
        {
            // Put the throttle back where it was left last time in the cockpit.
            float angle = Mathf.Lerp(-max_angle, max_angle, GameState.throttle);
            set_tilt(angle, 0.0f);
            last_click_step = Mathf.Round(GameState.throttle * 10.0f);
        }
    }

    void Update()
    {
        if (grab != null && grab.isSelected && hand != null)
        {
            follow_hand();
        }
        else if (!is_throttle)
        {
            Quaternion rest_world = base_rotation() * rest_rotation;
            transform.rotation = Quaternion.Slerp(transform.rotation, rest_world, Time.deltaTime * spring_speed);
        }

        Quaternion local = Quaternion.Inverse(base_rotation() * rest_rotation) * transform.rotation;
        if (is_throttle)
        {
            float angle = Mathf.DeltaAngle(0.0f, local.eulerAngles.x);
            throttle_value = Mathf.InverseLerp(-max_angle, max_angle, angle);
            GameState.throttle = throttle_value;
            // A soft click every 10 percent, like detents on a real throttle.
            float step = Mathf.Round(throttle_value * 10.0f);
            if (step != last_click_step)
            {
                last_click_step = step;
                SoundBank.play_at(SoundBank.lever_tick(), transform.position, 0.35f, 0.8f + throttle_value * 0.4f);
            }
        }
        else
        {
            float tilt = Vector3.Angle(local * Vector3.up, Vector3.up);
            stick_value = Mathf.Clamp01(tilt / max_angle);
        }

        if (engine != null && is_throttle)
        {
            // Without power the engine only coughs, however far the throttle goes.
            float power = GameState.cells_delivered.Count >= GameState.CELLS_NEEDED ? 1.0f : 0.3f;
            engine.pitch = 0.6f + (throttle_value * 0.7f + stick_value * 0.2f) * power;
            engine.volume = (0.12f + throttle_value * 0.35f + stick_value * 0.08f) * power;
        }
    }

    // Turns the handle so its tip points at where the hand holds it, within the limits.
    void follow_hand()
    {
        Vector3 target = hand.TransformPoint(grab_point_in_hand);
        Vector3 pivot = base_parent != null ? base_parent.TransformPoint(pivot_local) : transform.position;
        // The handle stays on its pivot, whatever the grab did to it.
        transform.position = pivot;
        Vector3 d = Quaternion.Inverse(base_rotation() * rest_rotation) * (target - pivot);
        if (d.sqrMagnitude < 0.000001f)
        {
            return;
        }
        // Tilting forward (towards +z) is a positive turn around x, tilting to the
        // side (towards -x) is a positive turn around z.
        float pitch = Mathf.Clamp(Mathf.Atan2(d.z, d.y) * Mathf.Rad2Deg, -max_angle, max_angle);
        float roll = is_throttle ? 0.0f : Mathf.Clamp(Mathf.Atan2(-d.x, d.y) * Mathf.Rad2Deg, -max_angle, max_angle);
        set_tilt(pitch, roll);
    }

    Quaternion base_rotation()
    {
        return base_parent != null ? base_parent.rotation : Quaternion.identity;
    }

    void set_tilt(float pitch, float roll)
    {
        transform.rotation = base_rotation() * rest_rotation * Quaternion.Euler(pitch, 0.0f, roll);
    }

    public void grabbed(SelectEnterEventArgs args)
    {
        hand = args.interactorObject.transform;
        Vector3 tip = transform.TransformPoint(Vector3.up * handle_length);
        grab_point_in_hand = hand.InverseTransformPoint(tip);
        SoundBank.play_at(SoundBank.grab(), transform.position, 0.5f);
        HoverGlow.haptic(args.interactorObject, 0.5f, 0.1f);
    }

    public void released(SelectExitEventArgs args)
    {
        hand = null;
    }

    void OnEnable()
    {
        // released() is not wired in the scenes built by older versions of the scene
        // builder, so listen in code as well.
        if (grab == null)
        {
            grab = GetComponent<XRGrabInteractable>();
        }
        if (grab != null)
        {
            grab.selectExited.AddListener(released);
        }
    }

    void OnDisable()
    {
        if (grab != null)
        {
            grab.selectExited.RemoveListener(released);
        }
    }
}
