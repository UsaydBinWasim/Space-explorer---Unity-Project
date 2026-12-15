using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// A bottle breaks if it hits something hard enough (FR5). It is swapped for the
// broken version made in Blender, whose pieces fly apart and vanish after a while.
// The number of pieces alive at once is limited to keep the frame rate up.
public class Bottle : MonoBehaviour
{
    public GameObject broken_prefab;
    public float break_speed = 4.0f;
    public float piece_life = 5.0f;

    static int live_broken = 0;
    const int MAX_LIVE_BROKEN = 4;

    XRGrabInteractable grab;
    Rigidbody body;
    bool broken = false;

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        body = GetComponent<Rigidbody>();
    }

    void OnCollisionEnter(Collision collision)
    {
        if (broken || grab.isSelected)
        {
            return;
        }
        float speed = collision.relativeVelocity.magnitude;
        if (speed < break_speed)
        {
            if (speed > 1.0f)
            {
                SoundBank.play_at(SoundBank.glass_clink(), transform.position, Mathf.Clamp01(speed / break_speed) * 0.6f);
            }
            return;
        }
        shatter(collision.relativeVelocity);
    }

    void shatter(Vector3 hit_velocity)
    {
        broken = true;
        SoundBank.play_at(SoundBank.glass_break(), transform.position, 1.0f);
        GameState.bottles_broken += 1;
        // Loud noise: aliens and critters close by jump and run.
        Alien.noise_at(transform.position, 5.0f);
        Hopper.noise_at(transform.position, 6.0f);
        GameState.total_bottles += 1;
        if (live_broken < MAX_LIVE_BROKEN && broken_prefab != null)
        {
            GameObject pieces = Instantiate(broken_prefab, transform.position, transform.rotation);
            Vector3 v = body.linearVelocity * 0.4f;
            foreach (Rigidbody rb in pieces.GetComponentsInChildren<Rigidbody>())
            {
                rb.linearVelocity = v + Random.insideUnitSphere * 1.5f + Vector3.up * 0.8f;
                rb.angularVelocity = Random.insideUnitSphere * 8.0f;
            }
            live_broken += 1;
            BrokenPieces timer = pieces.AddComponent<BrokenPieces>();
            timer.life = piece_life;
        }
        Destroy(gameObject);
    }

    // Lives on the broken bottle and removes it after a few seconds.
    public class BrokenPieces : MonoBehaviour
    {
        public float life = 5.0f;

        void Start()
        {
            Destroy(gameObject, life);
        }

        void OnDestroy()
        {
            live_broken = Mathf.Max(0, live_broken - 1);
        }
    }
}
