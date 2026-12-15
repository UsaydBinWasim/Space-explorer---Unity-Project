using UnityEngine;

// One of these sits in every scene. It tells the persistent player what the scene
// needs: gravity, jumping, sky colour and where the player may start. The start
// points are child objects, found by name (for example "Start" or "FromPlanet").
public class ScenePoint : MonoBehaviour
{
    public float gravity = 9.81f;
    public bool allow_jump = false;
    public float jump_height = 0.84f;
    public bool use_skybox = false;
    public Color background = Color.black;
    public int music = 0;                     // 0 inside music, 1 outside (planet)

    public Transform find_spawn(string spawn_name)
    {
        if (!string.IsNullOrEmpty(spawn_name))
        {
            Transform t = transform.Find(spawn_name);
            if (t != null)
            {
                return t;
            }
        }
        Transform start = transform.Find("Start");
        return start != null ? start : transform;
    }
}
