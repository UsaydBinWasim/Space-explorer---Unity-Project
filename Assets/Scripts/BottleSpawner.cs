using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// The bottle crate. Each slot is a Socket Interactor that only accepts objects on the
// "Bottle" interaction layer (lab 9). When a slot has been empty for a while and the
// planet does not already have too many bottles, a new bottle appears in it.
public class BottleSpawner : MonoBehaviour
{
    public GameObject bottle_prefab;
    public XRSocketInteractor[] slots;
    public float refill_delay = 6.0f;
    public int max_bottles = 8;

    float[] empty_since;

    void Start()
    {
        empty_since = new float[slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            spawn_in(slots[i]);
        }
    }

    void Update()
    {
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].hasSelection)
            {
                empty_since[i] = Time.time;
                continue;
            }
            if (Time.time - empty_since[i] > refill_delay && FindObjectsByType<Bottle>(FindObjectsSortMode.None).Length < max_bottles)
            {
                spawn_in(slots[i]);
                empty_since[i] = Time.time;
            }
        }
    }

    void spawn_in(XRSocketInteractor slot)
    {
        Transform at = slot.attachTransform != null ? slot.attachTransform : slot.transform;
        Instantiate(bottle_prefab, at.position, at.rotation);
    }
}
