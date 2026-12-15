using UnityEngine;

// The shuttle door (FR3). The door button's On Pressed event calls toggle(). The door
// slides sideways over one second. A trigger behind the door (SceneExit) takes the
// user to the planet, and only works while the door is open.
public class ShuttleDoor : MonoBehaviour
{
    public Transform panel;
    public Vector3 open_offset = new Vector3(0, 0, 1.05f);
    public bool is_open = false;
    public float speed = 1.2f;

    Vector3 closed_position;

    void Start()
    {
        closed_position = panel.localPosition;
    }

    void Update()
    {
        Vector3 target = is_open ? closed_position + open_offset : closed_position;
        panel.localPosition = Vector3.MoveTowards(panel.localPosition, target, speed * Time.deltaTime);
    }

    public void toggle()
    {
        is_open = !is_open;
        SoundBank.play_at(SoundBank.door(), panel.position, 0.8f);
    }
}
