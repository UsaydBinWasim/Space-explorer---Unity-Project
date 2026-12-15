using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// A flag that stays standing when it is let go with its tip close above the ground,
// or when its tip is pushed or thrown into the ground (FR5). While it is held over
// a good spot a ring shows where it will stand. Planted flags are remembered in
// GameState, so they are still there after going back into the shuttle. The pivot
// of the flag model is its tip.
public class Flag : MonoBehaviour
{
    public string flag_id = "flag";
    public float max_tilt = 40.0f;
    public float sink_depth = 0.12f;
    public float plant_reach = 0.6f;         // how far below the tip the ground may be on release

    XRGrabInteractable grab;
    Rigidbody body;
    bool planted = false;
    int check_frames = 0;
    GameObject ring;

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        body = GetComponent<Rigidbody>();
        // A flag grabbed with the ray comes to the hand instead of hanging at the end
        // of the ray, so it is held upright with the tip down.
        grab.farAttachMode = InteractableFarAttachMode.Near;

        if (GameState.planted_flags.ContainsKey(flag_id))
        {
            // The rack's socket would grab this flag back in its Start. Stop it.
            foreach (XRSocketInteractor socket in FindObjectsByType<XRSocketInteractor>(FindObjectsSortMode.None))
            {
                if ((Object)socket.startingSelectedInteractable == grab)
                {
                    socket.startingSelectedInteractable = null;
                }
            }
        }
    }

    void Start()
    {
        Pose pose;
        if (GameState.planted_flags.TryGetValue(flag_id, out pose))
        {
            // Planted on an earlier visit: stand it up again where it was.
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            planted = true;
            body.isKinematic = true;
        }
        make_ring();
    }

    public void on_grabbed(SelectEnterEventArgs args)
    {
        // Being put in the rack does not count as pulling the flag out of the ground.
        if (args.interactorObject is XRSocketInteractor)
        {
            return;
        }
        if (planted)
        {
            planted = false;
            GameState.planted_flags.Remove(flag_id);
        }
    }

    public void on_released(SelectExitEventArgs args)
    {
        if (args.interactorObject is XRSocketInteractor)
        {
            return;
        }
        // The grab restores the old kinematic state when let go; a flag pulled out of
        // the ground must fall again.
        body.isKinematic = false;
        // The grab sets the throw speed after this event, so look for ground a
        // couple of frames later.
        check_frames = 2;
    }

    void Update()
    {
        if (check_frames > 0)
        {
            check_frames -= 1;
            Vector3 point;
            if (check_frames == 0 && !planted && !grab.isSelected && find_spot(out point))
            {
                plant(point);
            }
        }

        // The ring under a held flag shows where it would stand if let go now.
        if (ring != null)
        {
            Vector3 point = Vector3.zero;
            bool held = grab.isSelected && !(grab.firstInteractorSelecting is XRSocketInteractor);
            bool show = held && find_spot(out point);
            if (show)
            {
                ring.transform.position = point + Vector3.up * 0.01f;
            }
            if (ring.activeSelf != show)
            {
                ring.SetActive(show);
            }
        }
    }

    // A good spot is ground tagged Ground right below the tip while the pole is close
    // to upright.
    bool find_spot(out Vector3 point)
    {
        point = Vector3.zero;
        if (Vector3.Angle(transform.up, Vector3.up) > max_tilt)
        {
            return false;
        }
        RaycastHit hit;
        Vector3 from = transform.position + Vector3.up * 0.1f;
        if (!Physics.Raycast(from, Vector3.down, out hit, plant_reach + 0.1f, ~0, QueryTriggerInteraction.Ignore))
        {
            return false;
        }
        if (!hit.collider.CompareTag("Ground"))
        {
            return false;
        }
        point = hit.point;
        return true;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (planted || grab.isSelected)
        {
            return;
        }
        if (!collision.collider.CompareTag("Ground"))
        {
            return;
        }
        if (Vector3.Angle(transform.up, Vector3.up) > max_tilt)
        {
            return;
        }
        // Only stick if the tip is what touched the ground.
        Vector3 point = collision.GetContact(0).point;
        if ((point - transform.position).magnitude > 0.25f)
        {
            return;
        }
        plant(point);
    }

    // Also plants a flag that is held tip down against the ground and let go.
    void OnCollisionStay(Collision collision)
    {
        OnCollisionEnter(collision);
    }

    void plant(Vector3 point)
    {
        planted = true;
        body.isKinematic = true;
        float yaw = transform.eulerAngles.y;
        Quaternion upright = Quaternion.Euler(0, yaw, 0);
        Vector3 position = new Vector3(point.x, point.y - sink_depth, point.z);
        transform.SetPositionAndRotation(position, upright);
        GameState.planted_flags[flag_id] = new Pose(position, upright);
        SoundBank.play_at(SoundBank.thud(), point, 0.8f);
        SoundBank.play_at(SoundBank.chime(), point, 0.4f);
    }

    void make_ring()
    {
        ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "PlantMarker";
        Destroy(ring.GetComponent<Collider>());
        ring.transform.localScale = new Vector3(0.25f, 0.004f, 0.25f);
        Renderer r = ring.GetComponent<Renderer>();
        Renderer mine = GetComponentInChildren<Renderer>();
        r.material = new Material(mine.sharedMaterial);
        Material m = r.material;
        if (m.HasProperty("_Color"))
        {
            m.color = new Color(0.4f, 1.0f, 0.5f);
        }
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.SetActive(false);
    }

    void OnDestroy()
    {
        if (ring != null)
        {
            Destroy(ring);
        }
    }
}
