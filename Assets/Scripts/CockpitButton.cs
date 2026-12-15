using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;

// A cockpit button or switch (FR2). Pressed by touching it with the controller (Poke
// Interactor + XR Poke Filter) or by pointing the ray at it and pulling the trigger.
// The interactable's Select Entered / Select Exited events call press() and release()
// (wired in the Inspector). A press lights the button, clicks and buzzes the
// controller. A switch (toggle = true) remembers its state between scenes.
public class CockpitButton : MonoBehaviour
{
    public string button_id = "button";
    public bool toggle = false;
    public float pitch = 1.0f;               // each button sounds a little different
    public Transform moving_part;           // the cap that sinks, or the switch lever
    public Renderer light_renderer;
    public Color off_color = new Color(0.25f, 0.25f, 0.28f);
    public Color on_color = new Color(0.2f, 1.0f, 0.4f);
    public UnityEvent on_pressed = new UnityEvent();
    public UnityEvent<bool> on_toggled = new UnityEvent<bool>();

    bool is_on = false;
    float flash_until = 0.0f;
    Vector3 rest_position;
    Quaternion rest_rotation;
    Material light_material;

    void Start()
    {
        rest_position = moving_part.localPosition;
        rest_rotation = moving_part.localRotation;
        light_material = light_renderer.material;
        if (toggle)
        {
            is_on = GameState.get_switch(button_id);
            on_toggled.Invoke(is_on);
        }
        show_state(false);
    }

    void Update()
    {
        if (!toggle && flash_until > 0.0f && Time.time > flash_until)
        {
            flash_until = 0.0f;
            show_state(false);
        }
    }

    public void press(SelectEnterEventArgs args)
    {
        if (toggle)
        {
            is_on = !is_on;
            GameState.switches[button_id] = is_on;
            on_toggled.Invoke(is_on);
        }
        else
        {
            flash_until = Time.time + 0.4f;
        }
        show_state(true);
        SoundBank.play_at(toggle ? SoundBank.switch_flip() : SoundBank.button_press(), transform.position, 0.8f, pitch);
        HoverGlow.haptic(args.interactorObject, 0.6f, 0.08f);
        on_pressed.Invoke();
    }

    public void release(SelectExitEventArgs args)
    {
        if (!toggle)
        {
            moving_part.localPosition = rest_position;
        }
    }

    void show_state(bool just_pressed)
    {
        bool lit = toggle ? is_on : flash_until > 0.0f;
        Color c = lit ? on_color : off_color;
        light_material.color = c;
        if (light_material.HasProperty("_EmissionColor"))
        {
            light_material.EnableKeyword("_EMISSION");
            light_material.SetColor("_EmissionColor", lit ? on_color * 1.5f : Color.black);
        }
        HoverGlow glow = GetComponent<HoverGlow>();
        if (glow != null)
        {
            glow.set_base_color(light_material, c);
        }
        if (toggle)
        {
            // A switch flips its lever forward or back.
            moving_part.localRotation = rest_rotation * Quaternion.Euler(is_on ? 25.0f : -25.0f, 0, 0);
        }
        else if (just_pressed)
        {
            moving_part.localPosition = rest_position - Vector3.up * 0.006f;
        }
    }
}
