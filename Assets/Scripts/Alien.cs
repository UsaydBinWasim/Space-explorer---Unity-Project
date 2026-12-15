using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// An alien on the planet (FR5).
//
// Calm aliens wander around their home spot, stop to look around, and sometimes walk
// over to look at a flag the user planted. When the user comes close (or looks at it
// from up to 12 m away with the Gaze Interactor) it turns to the user and hops and
// says hello the first time. Point at it from up to 3.5 m and press the trigger (or
// left click) to hear its next line. It only listens every second and a half, so it
// does not hop about when clicked again and again.
//
// Watchers (kidnapper = true, red eyes) hunt: once they see the user within 7 m, or
// the user talks to them, they chase. They run a little slower than the user's sprint
// and much faster than walking. Every few seconds a chasing watcher vanishes and
// appears again a few metres ahead of the user. If it stays right next to the user
// for half a second the user is taken. It gives up when the user gets more than 20 m
// away or after 30 s, and then leaves the user alone for 20 s. Taking the shrine cell
// sets every watcher on the user for 25 s, whatever the distance (alarm).
//
// Calm aliens jump and run when something is thrown at them, but hit one three times
// and it turns red eyed and chases the user too.
//
// While chasing, an alien walks around rocks: if something is in its way it tries
// directions further and further to the side, and if it makes no progress for a
// second it vanishes and appears next to the user instead.
//
// Roles: Zib is a guide whose hints follow the mission, Mok is a trader who swaps a
// power cell for an unbroken bottle set down next to him, Tor knows the planet's
// stories. Each alien has its own voice pitch.
//
// The interactable's Select Entered, Hover Entered and Hover Exited events call
// on_select, on_hover_entered and on_hover_exited (wired in the Inspector).
public class Alien : MonoBehaviour
{
    public string alien_id = "alien";
    public string alien_name = "Zib";
    [TextArea] public string[] lines = { "Hello." };
    public bool kidnapper = false;
    [TextArea] public string warning_line = "You look tasty. I mean, interesting. Come closer...";
    public float wander_radius = 6.0f;
    public float walk_speed = 0.6f;
    public float notice_distance = 3.0f;
    public float talk_distance = 3.5f;
    public float kidnap_distance = 1.1f;
    public float chase_speed = 2.9f;          // walk is 1.4, sprint 3.4
    public float sight_distance = 7.0f;
    public float give_up_distance = 20.0f;
    public int role = 0;                     // 0 plain, 1 guide, 2 trader, 3 scholar
    public float voice_pitch = 1.0f;
    public GameObject trade_item;            // trader: the cell given for a bottle
    public Transform visual;                 // the model, moved by the code animation
    public AudioSource hum;
    public Material angry_eyes;              // red glow, put on the eyes when it hunts

    static readonly string[] hit_lines =
    {
        "Hey! That hurt!",
        "Rude! We do not throw things at guests. Usually.",
        "Ow. Is that how you say hello where you come from?",
    };
    static readonly string[] angry_lines =
    {
        "ENOUGH. Now I take YOU.",
        "You will not throw things where you are going.",
    };

    public static List<Alien> all = new List<Alien>();

    Vector3 home;
    Vector3 target;
    float wait_until = 0.0f;
    float look_yaw = 0.0f;
    bool gazed = false;
    bool greeted = false;
    bool chasing = false;
    bool angry = false;                      // a calm alien hurt too often
    int hits = 0;
    float chase_start = 0.0f;
    float calm_until = 0.0f;                 // no new chase before this time
    float close_time = 0.0f;
    float walk_phase = 0.0f;
    float hop_start = -10.0f;
    float flee_until = 0.0f;
    Vector3 flee_dir;
    float alarmed_until = -100.0f;
    float next_talk = 0.0f;
    float next_teleport = 0.0f;
    float scare_until = 0.0f;
    bool blinking = false;
    float progress_check = 0.0f;
    float progress_distance = 0.0f;
    int steer_side = 1;
    float steer_side_until = 0.0f;
    float next_trade_check = 0.0f;
    Renderer[] eyes;
    Material calm_eyes;

    public bool is_chasing { get { return chasing; } }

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
        home = transform.position;
        target = home;
        look_yaw = transform.eulerAngles.y;
        List<Renderer> found = new List<Renderer>();
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r.name.StartsWith("alien_eye"))
            {
                found.Add(r);
            }
        }
        eyes = found.ToArray();
        calm_eyes = eyes.Length > 0 ? eyes[0].sharedMaterial : null;
        if (hum != null)
        {
            SoundBank.set_3d(hum);
            hum.clip = SoundBank.hum();
            hum.loop = true;
            hum.volume = 0.35f;
            hum.pitch = Random.Range(0.8f, 1.2f);
            hum.time = Random.Range(0.0f, 1.5f);
            hum.Play();
        }
        if (role == 2 && trade_item != null)
        {
            trade_item.SetActive(GameState.traded);
        }
    }

    // The shrine cell was taken: every watcher comes for the user.
    public static void alarm()
    {
        foreach (Alien a in all)
        {
            if (a.kidnapper)
            {
                a.start_chase();
                a.alarmed_until = Time.time + 25.0f;
                a.flee_until = 0.0f;
            }
        }
    }

    // How scared the user should be of this alien, 0 to 1. GameFlow turns the largest
    // of these into the red edge of the view.
    public float threat()
    {
        if (!chasing || GameFlow.instance == null)
        {
            return 0.0f;
        }
        Vector3 d = GameFlow.instance.head.transform.position - transform.position;
        d.y = 0.0f;
        float t = 1.0f - Mathf.Clamp01((d.magnitude - kidnap_distance) / 7.0f);
        t = Mathf.Max(t, close_time * 2.0f);
        if (Time.time < scare_until)
        {
            t = Mathf.Max(t, 0.85f);
        }
        return t;
    }

    void start_chase()
    {
        if (!chasing)
        {
            chase_start = Time.time;
            next_teleport = Time.time + Random.Range(4.0f, 7.0f);
            progress_check = Time.time + 1.0f;
            progress_distance = 1000.0f;
            SoundBank.play_at(SoundBank.alien_voice(), transform.position + Vector3.up * 1.6f, 1.0f, voice_pitch * 0.6f);
        }
        chasing = true;
        set_eyes(true);
    }

    // Stops hunting and leaves the user alone for a while (also used by AutoTest).
    public void calm(float seconds)
    {
        alarmed_until = -100.0f;
        stop_chase(seconds);
    }

    void stop_chase(float calm_seconds)
    {
        chasing = false;
        close_time = 0.0f;
        calm_until = Time.time + calm_seconds;
        if (angry)
        {
            // An angry alien calms down, but remembers: one more hit sets it off.
            angry = false;
            hits = 2;
        }
        set_eyes(false);
    }

    // Red glowing eyes while hunting, the model's own eyes otherwise. (Watchers are
    // built with red eyes, so for them both are red.)
    void set_eyes(bool red)
    {
        if (angry_eyes == null || eyes == null)
        {
            return;
        }
        foreach (Renderer r in eyes)
        {
            r.sharedMaterial = red ? angry_eyes : calm_eyes;
        }
    }

    void check_trade()
    {
        if (Time.time < next_trade_check || GameState.traded || trade_item == null)
        {
            return;
        }
        next_trade_check = Time.time + 0.5f;
        foreach (Collider c in Physics.OverlapSphere(transform.position, 2.0f))
        {
            Bottle b = c.GetComponentInParent<Bottle>();
            if (b == null)
            {
                continue;
            }
            UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable g = b.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            Rigidbody rb = b.GetComponent<Rigidbody>();
            if (g.isSelected || rb.linearVelocity.magnitude > 0.5f)
            {
                continue;
            }
            Destroy(b.gameObject);
            GameState.traded = true;
            trade_item.transform.position = transform.position + transform.forward * 0.7f + Vector3.up * 0.15f;
            trade_item.SetActive(true);
            hop();
            speak();
            GameFlow.instance.show_dialogue(alien_name, "Whole! Not one crack! A fair trade. Take the warm stone, it hums at night and keeps me awake anyway.", transform.position + Vector3.up * 1.5f);
            return;
        }
    }

    void speak()
    {
        SoundBank.play_at(SoundBank.alien_voice(), transform.position + Vector3.up * 1.6f, 0.7f, voice_pitch);
    }

    // The guide's hint depends on which cells are still missing.
    string guide_line(int index)
    {
        if (GameState.cells_delivered.Count >= GameState.CELLS_NEEDED)
        {
            return "Your sky boat hums again. Go inside, push the lever up and press the big LAUNCH button. Leave before the watchers come.";
        }
        List<string> hints = new List<string>();
        if (!GameState.cells_delivered.Contains("cell_wreck"))
        {
            hints.Add("Something fell from the sky long ago, far to the north. Broken, rusted. Its heart may still glow.");
        }
        if (!GameState.cells_delivered.Contains("cell_trade"))
        {
            hints.Add("Mok lives in the huts to the east. He has a glowing stone, and he loves glass. Whole glass.");
        }
        if (!GameState.cells_delivered.Contains("cell_shrine"))
        {
            hints.Add("In the stone circle to the south west, a stone glows on the altar. The watchers guard it. Take it, then run to your boat.");
        }
        string start = index == 0 ? "Your sky boat is cold and dead. It needs three glowing stones, set into the hole by its door. " : "";
        return start + hints[index % hints.Count] + " And keep away from the red eyes. They are faster than you think.";
    }

    // True when nothing solid is between the alien's eyes and the user's head.
    bool can_see_player()
    {
        Transform head = GameFlow.instance.head.transform;
        Vector3 eye = transform.position + Vector3.up * 1.7f;
        RaycastHit hit;
        if (Physics.Linecast(eye, head.position, out hit, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = hit.collider.transform;
            return t.IsChildOf(GameFlow.instance.origin.transform) || t.IsChildOf(transform);
        }
        return true;
    }

    void Update()
    {
        if (GameFlow.instance == null || GameFlow.instance.busy)
        {
            return;
        }
        Transform player = GameFlow.instance.head.transform;
        Vector3 to_player = player.position - transform.position;
        to_player.y = 0.0f;
        float distance = to_player.magnitude;
        bool walking = false;
        float step_speed = 7.0f;

        if (role == 2)
        {
            check_trade();
        }

        // Watchers start hunting when they see the user close by.
        if (kidnapper && !chasing && Time.time > calm_until && Time.time > flee_until &&
            (distance < sight_distance || (gazed && distance < 10.0f)) && can_see_player())
        {
            start_chase();
        }

        if (blinking)
        {
            // Vanishing or appearing (teleport): stand still.
        }
        else if (Time.time < flee_until)
        {
            // Startled or hit: run away for a moment.
            turn_towards(flee_dir, 8.0f);
            walking = move(flee_dir, chasing ? 2.0f : walk_speed * 3.5f);
            step_speed = 14.0f;
        }
        else if (chasing)
        {
            walking = chase(to_player, distance);
            step_speed = 16.0f;
        }
        else if (distance < notice_distance || (gazed && distance < 12.0f))
        {
            // Noticed the user: stop and face them. Say hello with a hop the first time.
            if (!greeted)
            {
                greeted = true;
                hop();
                speak();
            }
            turn_towards(to_player, 3.0f);
            if (distance < 1.0f)
            {
                // Too close: take a small step back.
                walking = move(-to_player, walk_speed * 0.6f);
            }
        }
        else
        {
            if (distance > 6.0f)
            {
                greeted = false;
            }
            walking = wander();
        }

        animate(walking, step_speed);
    }

    bool chase(Vector3 to_player, float distance)
    {
        bool alarmed = Time.time < alarmed_until;
        if (!alarmed && (distance > give_up_distance || Time.time - chase_start > 30.0f))
        {
            stop_chase(20.0f);
            SoundBank.play_at(SoundBank.alien_voice(), transform.position + Vector3.up * 1.6f, 0.5f, voice_pitch * 0.8f);
            return false;
        }
        turn_towards(to_player, 8.0f);

        close_time = distance < kidnap_distance ? close_time + Time.deltaTime : 0.0f;
        if (close_time > 0.5f)
        {
            stop_chase(20.0f);
            GameFlow.instance.kidnap();
            return false;
        }

        // Every few seconds, or when stuck behind something, appear next to the user.
        if (distance > 3.5f && Time.time > next_teleport)
        {
            next_teleport = Time.time + Random.Range(6.0f, 10.0f);
            StartCoroutine(teleport_near_player());
            return false;
        }
        if (Time.time > progress_check)
        {
            if (distance > progress_distance - 0.5f && distance > 3.0f)
            {
                next_teleport = Time.time + Random.Range(6.0f, 10.0f);
                StartCoroutine(teleport_near_player());
                return false;
            }
            progress_distance = distance;
            progress_check = Time.time + 1.0f;
        }

        if (distance < kidnap_distance * 0.8f)
        {
            return false;
        }
        float speed = alarmed ? chase_speed * 1.05f : chase_speed;
        return move(steer(to_player), speed);
    }

    // Picks a direction close to the wanted one that is not blocked, trying further
    // and further to one side, then the other. Keeps to the same side for a moment so
    // it does not wobble left and right in front of a rock.
    Vector3 steer(Vector3 want)
    {
        want.y = 0.0f;
        want.Normalize();
        if (clear(want))
        {
            return want;
        }
        if (Time.time > steer_side_until)
        {
            steer_side = Random.value < 0.5f ? 1 : -1;
        }
        float[] angles = { 30.0f, 55.0f, 80.0f, 110.0f, 140.0f };
        foreach (float a in angles)
        {
            for (int k = 0; k < 2; k++)
            {
                int side = k == 0 ? steer_side : -steer_side;
                Vector3 d = Quaternion.Euler(0.0f, a * side, 0.0f) * want;
                if (clear(d))
                {
                    steer_side = side;
                    steer_side_until = Time.time + 0.8f;
                    return d;
                }
            }
        }
        return want;
    }

    bool clear(Vector3 direction)
    {
        Vector3 from = transform.position + Vector3.up * 0.9f;
        RaycastHit hit;
        if (Physics.SphereCast(from, 0.35f, direction, out hit, 1.5f, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = hit.collider.transform;
            if (t.IsChildOf(GameFlow.instance.origin.transform) || hit.collider.CompareTag("Ground"))
            {
                return true;
            }
            return false;
        }
        return true;
    }

    // Vanish, then appear on the ground a few metres in front of the user.
    IEnumerator teleport_near_player()
    {
        Transform head = GameFlow.instance.head.transform;
        Vector3 forward = head.forward;
        forward.y = 0.0f;
        forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 spot = Vector3.zero;
        bool found = false;
        for (int i = 0; i < 10 && !found; i++)
        {
            Vector3 p = new Vector3(head.position.x, 0.0f, head.position.z) + forward * Random.Range(2.8f, 3.8f) + right * Random.Range(-1.6f, 1.6f);
            float ground;
            if (!ground_height(p, out ground))
            {
                continue;
            }
            p.y = ground;
            if (!Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.6f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                spot = p;
                found = true;
            }
        }
        if (!found)
        {
            yield break;
        }
        blinking = true;
        SoundBank.play_at(SoundBank.teleport(), transform.position + Vector3.up * 1.2f, 0.9f, voice_pitch);
        float t = 0.0f;
        while (t < 0.18f)
        {
            t += Time.deltaTime;
            float u = t / 0.18f;
            visual.localScale = new Vector3(1.0f - u, 1.0f + u * 0.6f, 1.0f - u);
            yield return null;
        }
        Vector3 look = new Vector3(head.position.x, spot.y, head.position.z) - spot;
        transform.SetPositionAndRotation(spot, Quaternion.LookRotation(look.sqrMagnitude > 0.001f ? look.normalized : forward, Vector3.up));
        scare_until = Time.time + 0.7f;
        SoundBank.play_at(SoundBank.teleport(), spot + Vector3.up * 1.2f, 1.0f, voice_pitch * 0.8f);
        t = 0.0f;
        while (t < 0.18f)
        {
            t += Time.deltaTime;
            float u = t / 0.18f;
            visual.localScale = new Vector3(u, 1.6f - u * 0.6f, u);
            yield return null;
        }
        visual.localScale = Vector3.one;
        progress_distance = 1000.0f;
        progress_check = Time.time + 1.0f;
        blinking = false;
    }

    static bool ground_height(Vector3 p, out float y)
    {
        y = 0.0f;
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(p.x, p.y + 3.0f, p.z), Vector3.down, 6.0f, ~0, QueryTriggerInteraction.Ignore);
        bool any = false;
        foreach (RaycastHit h in hits)
        {
            if (h.collider.CompareTag("Ground") && (!any || h.point.y > y))
            {
                y = h.point.y;
                any = true;
            }
        }
        return any;
    }

    bool wander()
    {
        if (Time.time < wait_until)
        {
            // Standing still: look around slowly.
            Quaternion want = Quaternion.Euler(0.0f, look_yaw, 0.0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, Time.deltaTime * 40.0f);
            return false;
        }
        Vector3 to_target = target - transform.position;
        to_target.y = 0.0f;
        if (to_target.magnitude < 0.3f)
        {
            pick_next_target();
            return false;
        }
        turn_towards(to_target, 2.0f);
        bool moved = move(transform.forward, walk_speed);
        if (!moved)
        {
            pick_next_target();
        }
        return moved;
    }

    void pick_next_target()
    {
        wait_until = Time.time + Random.Range(1.5f, 4.5f);
        look_yaw = transform.eulerAngles.y + Random.Range(-100.0f, 100.0f);

        // Sometimes go and look at a planted flag nearby.
        if (Random.value < 0.4f)
        {
            foreach (KeyValuePair<string, Pose> flag in GameState.planted_flags)
            {
                Vector3 p = flag.Value.position;
                if ((p - home).magnitude < 14.0f)
                {
                    Vector2 r = Random.insideUnitCircle.normalized * 1.2f;
                    target = new Vector3(p.x + r.x, home.y, p.z + r.y);
                    wait_until = Time.time + 0.5f;
                    return;
                }
            }
        }
        Vector2 o = Random.insideUnitCircle * wander_radius;
        target = home + new Vector3(o.x, 0.0f, o.y);
    }

    // Walks along a direction unless something solid is in the way, and follows the
    // height of the ground (crater rims). Returns false when blocked.
    bool move(Vector3 direction, float speed)
    {
        direction.y = 0.0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            return false;
        }
        direction.Normalize();
        Vector3 from = transform.position + Vector3.up * 0.5f;
        RaycastHit hit;
        if (Physics.SphereCast(from, 0.3f, direction, out hit, 0.6f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.CompareTag("Wall") || hit.collider.CompareTag("Hard"))
            {
                return false;
            }
        }
        Vector3 p = transform.position + direction * speed * Time.deltaTime;
        float ground;
        if (ground_height(p, out ground))
        {
            p.y = ground;
        }
        transform.position = p;
        return true;
    }

    void turn_towards(Vector3 direction, float speed)
    {
        direction.y = 0.0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            return;
        }
        Quaternion want = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, want, Time.deltaTime * speed);
    }

    void hop()
    {
        if (Time.time - hop_start > 1.0f)
        {
            hop_start = Time.time;
        }
    }

    // Animation in code: bob and sway while walking, plus a hop (half a second up and
    // down) when greeting or startled, and slow breathing when standing. A chasing
    // alien leans forward.
    void animate(bool walking, float step_speed)
    {
        if (visual == null || blinking)
        {
            return;
        }
        if (walking)
        {
            walk_phase += Time.deltaTime * step_speed;
        }
        else
        {
            walk_phase = Mathf.MoveTowards(walk_phase, Mathf.Round(walk_phase / Mathf.PI) * Mathf.PI, Time.deltaTime * 4.0f);
        }
        float bob = Mathf.Abs(Mathf.Sin(walk_phase)) * 0.06f;
        float sway = Mathf.Sin(walk_phase) * 4.0f;
        float h = (Time.time - hop_start) / 0.55f;
        float jump = (h >= 0.0f && h < 1.0f) ? Mathf.Sin(h * Mathf.PI) * 0.35f : 0.0f;
        float breathe = 1.0f + Mathf.Sin(Time.time * 1.7f + home.x) * 0.015f;
        float lean = chasing && walking ? 14.0f : 0.0f;
        visual.localPosition = new Vector3(0.0f, bob + jump, 0.0f);
        visual.localRotation = Quaternion.Euler(lean, 0.0f, sway);
        visual.localScale = new Vector3(1.0f, breathe, 1.0f);
    }

    // Something was thrown at it or broke next to it.
    public void startle(Vector3 from, bool was_hit)
    {
        if (chasing && !was_hit)
        {
            // A hunting alien does not care about noise.
            return;
        }
        flee_dir = transform.position - from;
        flee_dir.y = 0.0f;
        if (flee_dir.sqrMagnitude < 0.001f)
        {
            flee_dir = -transform.forward;
        }
        flee_dir.Normalize();
        flee_until = Time.time + (was_hit ? (chasing ? 1.2f : 2.5f) : 1.5f);
        hop();
        close_time = 0.0f;
        SoundBank.play_at(SoundBank.squeak(), transform.position + Vector3.up * 1.6f, 0.8f);
        if (!was_hit)
        {
            return;
        }
        float d = (GameFlow.instance.head.transform.position - transform.position).magnitude;
        if (!kidnapper && !chasing)
        {
            hits += 1;
            if (hits >= 3)
            {
                // Hurt too often: this one hunts the user now.
                angry = true;
                flee_until = Time.time + 0.4f;
                start_chase();
                GameFlow.instance.show_dialogue(alien_name, angry_lines[Random.Range(0, angry_lines.Length)], transform.position + Vector3.up * 1.5f);
                return;
            }
        }
        if (d < 15.0f && !chasing)
        {
            GameFlow.instance.show_dialogue(alien_name, hit_lines[Random.Range(0, hit_lines.Length)], transform.position + Vector3.up * 1.5f);
        }
    }

    // Called when something loud happens (a bottle breaking). Aliens close by jump.
    public static void noise_at(Vector3 point, float radius)
    {
        for (int i = all.Count - 1; i >= 0; i--)
        {
            if ((all[i].transform.position - point).magnitude < radius)
            {
                all[i].startle(point, false);
            }
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        Rigidbody other = collision.rigidbody;
        if (other == null || other.isKinematic || collision.relativeVelocity.magnitude < 1.5f)
        {
            return;
        }
        startle(collision.GetContact(0).point, true);
    }

    public void on_select(SelectEnterEventArgs args)
    {
        float distance = (GameFlow.instance.head.transform.position - transform.position).magnitude;
        if (distance > talk_distance + 0.5f || Time.time < next_talk)
        {
            return;
        }
        next_talk = Time.time + 1.5f;
        HoverGlow.haptic(args.interactorObject, 0.3f, 0.1f);
        if (chasing)
        {
            // Talking to it while it hunts you is a very bad idea.
            if (distance < 2.0f)
            {
                stop_chase(20.0f);
                GameFlow.instance.kidnap();
            }
            return;
        }
        int index;
        GameState.alien_lines.TryGetValue(alien_id, out index);
        string line;
        if (kidnapper && index >= lines.Length)
        {
            line = warning_line;
            start_chase();
            index = 0;
        }
        else if (role == 1)
        {
            line = guide_line(index);
            index += 1;
        }
        else if (role == 2 && !GameState.traded)
        {
            line = "Your glass bottles... so clear. Set one down by my feet, whole, not one crack, and the glowing stone is yours.";
        }
        else
        {
            line = lines[index % lines.Length];
            index += 1;
        }
        GameState.alien_lines[alien_id] = index;
        hop();
        GameFlow.instance.show_dialogue(alien_name, line, transform.position + Vector3.up * 1.5f);
        speak();
    }

    public void on_hover_entered(HoverEnterEventArgs args)
    {
        if (args.interactorObject is XRGazeInteractor)
        {
            gazed = true;
        }
    }

    public void on_hover_exited(HoverExitEventArgs args)
    {
        if (args.interactorObject is XRGazeInteractor)
        {
            gazed = false;
        }
    }
}
