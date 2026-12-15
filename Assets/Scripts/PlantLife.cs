using UnityEngine;

// Makes a glowing plant feel alive: it sways in the wind, bends away when the user
// walks through it, and its bulb glows brighter and gives a soft chime when the user
// (or a hand) comes close. Cheap enough for many plants: far plants only sway.
public class PlantLife : MonoBehaviour
{
    public Transform bulb;

    Quaternion base_rotation;
    Vector3 bulb_scale;
    float phase;
    float glow = 0.0f;
    bool near = false;
    float bend = 0.0f;
    Vector3 bend_axis = Vector3.right;
    MaterialPropertyBlock block;
    Renderer bulb_renderer;
    Color bulb_color = new Color(0.45f, 1.0f, 0.75f);

    void Start()
    {
        base_rotation = transform.rotation;
        phase = Random.Range(0.0f, 10.0f);
        if (bulb != null)
        {
            bulb_scale = bulb.localScale;
            bulb_renderer = bulb.GetComponent<Renderer>();
            block = new MaterialPropertyBlock();
        }
    }

    void Update()
    {
        if (GameFlow.instance == null)
        {
            return;
        }
        Vector3 head = GameFlow.instance.head.transform.position;
        Vector3 d = transform.position - head;
        d.y = 0.0f;
        float distance = d.magnitude;

        // Bend away from the user who walks through.
        float want_bend = 0.0f;
        if (distance < 1.2f && distance > 0.01f)
        {
            want_bend = (1.2f - distance) / 1.2f * 35.0f;
            bend_axis = Vector3.Cross(Vector3.up, d.normalized);
        }
        bend = Mathf.MoveTowards(bend, want_bend, Time.deltaTime * 80.0f);
        float t = Time.time * 1.3f + phase;
        Quaternion wind = Quaternion.Euler(Mathf.Sin(t) * 2.5f, 0.0f, Mathf.Cos(t * 0.8f) * 2.5f);
        transform.rotation = Quaternion.AngleAxis(bend, bend_axis) * wind * base_rotation;

        if (bulb == null || distance > 6.0f)
        {
            return;
        }
        bool now_near = distance < 1.5f;
        if (now_near && !near)
        {
            SoundBank.play_at(SoundBank.chime(), bulb.position, 0.15f);
        }
        near = now_near;
        glow = Mathf.MoveTowards(glow, near ? 1.0f : 0.0f, Time.deltaTime * 2.0f);
        float pulse = 1.0f + glow * (0.25f + Mathf.Sin(Time.time * 6.0f) * 0.08f);
        bulb.localScale = bulb_scale * pulse;
        Color c = Color.Lerp(bulb_color, Color.white, glow * 0.6f);
        block.SetColor("_Color", c);
        block.SetColor("_EmissionColor", c * (1.5f + glow * 2.0f));
        bulb_renderer.SetPropertyBlock(block);
    }
}
