using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// A small round critter that hops around the planet. Each hop just sets the speed of
// its Rigidbody, and the low Mars gravity makes the hops slow and floaty. It runs
// away from the user who comes within a few metres, and from loud noises. It can be
// grabbed (it wiggles and squeaks) and thrown; it lands and hops off again.
public class Hopper : MonoBehaviour
{
    public float home_radius = 9.0f;
    public float flee_distance = 2.5f;
    public Transform visual;

    public static List<Hopper> all = new List<Hopper>();

    Rigidbody body;
    XRGrabInteractable grab;
    Vector3 home;
    float next_hop = 0.0f;
    float scared_until = 0.0f;
    Vector3 scared_from;
    float last_squeak = 0.0f;

    void OnEnable()
    {
        all.Add(this);
    }

    void OnDisable()
    {
        all.Remove(this);
    }

    void Start()
    {
        body = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();
        home = transform.position;
        next_hop = Time.time + Random.Range(0.5f, 3.0f);
    }

    void Update()
    {
        if (visual == null)
        {
            return;
        }
        if (grab.isSelected)
        {
            // Wiggle and complain while held.
            visual.localRotation = Quaternion.Euler(0.0f, 0.0f, Mathf.Sin(Time.time * 25.0f) * 15.0f);
            if (Time.time - last_squeak > 0.9f)
            {
                last_squeak = Time.time;
                SoundBank.play_at(SoundBank.squeak(), transform.position, 0.4f);
            }
            return;
        }
        // Squash a little when sitting, stretch while in the air.
        float stretch = grounded() ? 1.0f + Mathf.Sin(Time.time * 3.0f) * 0.04f : 1.15f;
        visual.localScale = new Vector3(2.0f - stretch, stretch, 2.0f - stretch);
        visual.localRotation = Quaternion.identity;
    }

    void FixedUpdate()
    {
        if (grab.isSelected || GameFlow.instance == null)
        {
            return;
        }
        if (!grounded())
        {
            return;
        }
        // Stop sliding once landed.
        Vector3 v = body.linearVelocity;
        if (Time.time > next_hop - 0.2f || v.y <= 0.0f)
        {
            body.linearVelocity = new Vector3(v.x * 0.5f, v.y, v.z * 0.5f);
        }
        // Stand upright again after being thrown.
        float yaw = transform.eulerAngles.y;
        body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.Euler(0.0f, yaw, 0.0f), 0.2f));

        Vector3 player = GameFlow.instance.head.transform.position;
        Vector3 away = transform.position - player;
        away.y = 0.0f;
        bool near_player = away.magnitude < flee_distance;
        bool scared = Time.time < scared_until || near_player;
        if (Time.time < next_hop && !(scared && Time.time > next_hop - 1.0f))
        {
            return;
        }

        Vector3 dir;
        float speed;
        if (scared)
        {
            dir = near_player ? away : transform.position - scared_from;
            dir.y = 0.0f;
            dir = Quaternion.Euler(0.0f, Random.Range(-30.0f, 30.0f), 0.0f) * dir.normalized;
            speed = 2.0f;
            next_hop = Time.time + Random.Range(0.2f, 0.5f);
            if (Time.time - last_squeak > 1.5f)
            {
                last_squeak = Time.time;
                SoundBank.play_at(SoundBank.squeak(), transform.position, 0.3f);
            }
        }
        else
        {
            Vector3 to_home = home - transform.position;
            to_home.y = 0.0f;
            if (to_home.magnitude > home_radius)
            {
                dir = to_home.normalized;
            }
            else
            {
                Vector2 r = Random.insideUnitCircle.normalized;
                dir = new Vector3(r.x, 0.0f, r.y);
            }
            speed = Random.Range(0.6f, 1.2f);
            next_hop = Time.time + Random.Range(1.0f, 4.0f);
        }
        body.MoveRotation(Quaternion.LookRotation(dir, Vector3.up));
        body.linearVelocity = dir * speed + Vector3.up * Random.Range(1.6f, 2.2f);
    }

    bool grounded()
    {
        return Physics.Raycast(transform.position + Vector3.up * 0.05f, Vector3.down, 0.12f, ~0, QueryTriggerInteraction.Ignore);
    }

    // Called when something loud happens.
    public static void noise_at(Vector3 point, float radius)
    {
        foreach (Hopper h in all)
        {
            if ((h.transform.position - point).magnitude < radius)
            {
                h.scared_until = Time.time + 2.0f;
                h.scared_from = point;
                h.next_hop = Time.time;
            }
        }
    }
}
