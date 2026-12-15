using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Makes an interactable object glow while a hand, ray or gaze hovers over it, so the
// user can tell it can be used. Also has the small helpers for haptics.
// The hover events are wired in the Inspector (Hover Entered / Hover Exited).
public class HoverGlow : MonoBehaviour
{
    public Color glow_color = new Color(0.4f, 0.9f, 1.0f);
    public float glow_amount = 0.45f;

    List<Material> materials = new List<Material>();
    List<Color> base_colors = new List<Color>();
    int hover_count = 0;

    void Awake()
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r is LineRenderer)
            {
                continue;
            }
            foreach (Material m in r.materials)
            {
                if (m.HasProperty("_Color"))
                {
                    materials.Add(m);
                    base_colors.Add(m.color);
                }
            }
        }
    }

    public void on_hover_entered(HoverEnterEventArgs args)
    {
        hover_count += 1;
        set_glow(true);
        haptic(args.interactorObject, 0.1f, 0.03f);
    }

    public void on_hover_exited(HoverExitEventArgs args)
    {
        hover_count = Mathf.Max(0, hover_count - 1);
        if (hover_count == 0)
        {
            set_glow(false);
        }
    }

    // Lets other scripts change the colour this object falls back to (a lit button).
    public void set_base_color(Material m, Color c)
    {
        int index = materials.IndexOf(m);
        if (index >= 0)
        {
            base_colors[index] = c;
            set_glow(hover_count > 0);
        }
    }

    void set_glow(bool on)
    {
        for (int i = 0; i < materials.Count; i++)
        {
            if (materials[i] == null)
            {
                continue;
            }
            materials[i].color = on ? Color.Lerp(base_colors[i], glow_color, glow_amount) : base_colors[i];
        }
    }

    public static void haptic(IXRInteractor interactor, float amplitude, float duration)
    {
        if (interactor == null || interactor is XRGazeInteractor)
        {
            return;
        }
        HapticImpulsePlayer player = interactor.transform.GetComponentInParent<HapticImpulsePlayer>();
        if (player != null)
        {
            player.SendHapticImpulse(amplitude, duration);
        }
    }
}
