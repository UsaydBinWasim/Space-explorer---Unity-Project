using UnityEngine;

// A trigger box. When the player's body (the XR Origin's Character Controller) walks
// into it, the game fades and loads another scene (FR3: through the door to the
// planet, and back into the shuttle).
public class SceneExit : MonoBehaviour
{
    public string target_scene = "Planet";
    public string target_spawn = "Start";
    public ShuttleDoor needs_open_door;

    void OnTriggerEnter(Collider other)
    {
        if (!(other is CharacterController))
        {
            return;
        }
        if (needs_open_door != null && !needs_open_door.is_open)
        {
            return;
        }
        if (GameFlow.instance != null)
        {
            GameFlow.instance.go_to(target_scene, target_spawn);
        }
    }
}
