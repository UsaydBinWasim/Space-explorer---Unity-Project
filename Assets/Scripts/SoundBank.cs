using System.Collections.Generic;
using UnityEngine;

// All sounds and the music are made in code from waves, filtered noise and simple
// envelopes, so the project needs no audio files. Each clip is made once, the first
// time it is asked for, and kept.
//
// A few tricks are used again and again:
// - lowpass: a one pole filter (each sample moves part of the way towards the input),
//   which turns harsh white noise into soft rumble or wind.
// - envelopes: exp(-t * k) for things that ring and fade, sin(pi * t / length) for
//   things that swell and fade.
// - loops: looping clips use frequencies that fit a whole number of cycles in the
//   loop, and noise is cross faded at the ends, so the loop has no click.
public static class SoundBank
{
    const int RATE = 22050;
    static Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    static uint seed = 1;

    // ------------------------------------------------------------ short effects

    // Soft tick for menus.
    public static AudioClip click()
    {
        return get("click", 0.05f, (d, n) =>
        {
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                d[i] = Mathf.Exp(-t * 120.0f) * Mathf.Sin(t * 2.0f * Mathf.PI * 2400.0f) * 0.35f;
            }
        });
    }

    // Heavy rubber button: a low thock with a little mechanical click on top.
    public static AudioClip button_press()
    {
        return get("button_press", 0.18f, (d, n) =>
        {
            float lp = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                lp += (noise() - lp) * 0.3f;
                float body = Mathf.Sin(t * 2.0f * Mathf.PI * (170.0f - t * 300.0f)) * Mathf.Exp(-t * 35.0f);
                float tick = lp * Mathf.Exp(-t * 200.0f);
                d[i] = body * 0.6f + tick * 0.5f;
            }
        });
    }

    // Toggle switch: two quick metal clicks.
    public static AudioClip switch_flip()
    {
        return get("switch_flip", 0.12f, (d, n) =>
        {
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float a = Mathf.Exp(-t * 300.0f) * Mathf.Sin(t * 2.0f * Mathf.PI * 3100.0f);
                float t2 = t - 0.035f;
                float b = t2 > 0.0f ? Mathf.Exp(-t2 * 220.0f) * Mathf.Sin(t2 * 2.0f * Mathf.PI * 1900.0f) : 0.0f;
                d[i] = (a * 0.5f + b * 0.6f + noise() * Mathf.Exp(-t * 400.0f) * 0.3f) * 0.6f;
            }
        });
    }

    // Lever detent: a small ratchet tick.
    public static AudioClip lever_tick()
    {
        return get("lever_tick", 0.05f, (d, n) =>
        {
            float lp = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                lp += (noise() - lp) * 0.5f;
                d[i] = (lp * 0.6f + Mathf.Sin(t * 2.0f * Mathf.PI * 700.0f) * 0.4f) * Mathf.Exp(-t * 150.0f) * 0.5f;
            }
        });
    }

    // Grabbing something: a short soft swish.
    public static AudioClip grab()
    {
        return get("grab", 0.16f, (d, n) =>
        {
            float lp = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float env = Mathf.Sin(Mathf.PI * t / 0.16f);
                lp += (noise() - lp) * (0.15f + 0.3f * t / 0.16f);
                d[i] = lp * env * env * 0.5f;
            }
        });
    }

    // Letting go: a lower, softer swish.
    public static AudioClip release()
    {
        return get("release", 0.14f, (d, n) =>
        {
            float lp = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float env = Mathf.Sin(Mathf.PI * t / 0.14f);
                lp += (noise() - lp) * (0.35f - 0.25f * t / 0.14f);
                d[i] = lp * env * env * 0.35f;
            }
        });
    }

    // Bottle breaking: a noisy crash plus many small glass tinkles.
    public static AudioClip glass_break()
    {
        return get("break", 0.9f, (d, n) =>
        {
            float lp = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                lp += (noise() - lp) * 0.7f;
                d[i] = (noise() - lp) * Mathf.Exp(-t * 14.0f) * 0.5f;
            }
            for (int k = 0; k < 14; k++)
            {
                int start = (int)(range(0.0f, 0.5f) * RATE);
                float f = range(2500.0f, 6500.0f);
                float amp = range(0.08f, 0.2f);
                for (int i = start; i < n; i++)
                {
                    float t = (i - start) / (float)RATE;
                    d[i] += Mathf.Sin(t * 2.0f * Mathf.PI * f) * Mathf.Exp(-t * 30.0f) * amp;
                }
            }
        });
    }

    // Glass bumping into something without breaking.
    public static AudioClip glass_clink()
    {
        return get("glass_clink", 0.35f, (d, n) =>
        {
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                d[i] = (Mathf.Sin(t * 2.0f * Mathf.PI * 2650.0f) * 0.5f + Mathf.Sin(t * 2.0f * Mathf.PI * 4020.0f) * 0.3f) * Mathf.Exp(-t * 18.0f) * 0.4f;
            }
        });
    }

    // Stone knocking on stone or dirt.
    public static AudioClip stone_knock()
    {
        return get("stone_knock", 0.15f, (d, n) =>
        {
            float lp = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                lp += (noise() - lp) * 0.25f;
                d[i] = (lp * 0.8f + Mathf.Sin(t * 2.0f * Mathf.PI * 420.0f) * 0.4f) * Mathf.Exp(-t * 45.0f) * 0.7f;
            }
        });
    }

    // Metal object hitting something (flag pole, power cell).
    public static AudioClip metal_hit()
    {
        return get("metal_hit", 0.5f, (d, n) =>
        {
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float ring = Mathf.Sin(t * 2.0f * Mathf.PI * 1150.0f) * 0.4f + Mathf.Sin(t * 2.0f * Mathf.PI * 1730.0f) * 0.25f + Mathf.Sin(t * 2.0f * Mathf.PI * 2980.0f) * 0.12f;
                d[i] = (ring * Mathf.Exp(-t * 9.0f) + noise() * Mathf.Exp(-t * 300.0f) * 0.3f) * 0.4f;
            }
        });
    }

    // Heavy body landing: a low thump that drops in pitch.
    public static AudioClip thud()
    {
        return get("thud", 0.35f, (d, n) =>
        {
            float lp = 0.0f;
            float phase = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                lp += (noise() - lp) * 0.08f;
                phase += 2.0f * Mathf.PI * (95.0f - 50.0f * Mathf.Min(1.0f, t * 6.0f)) / RATE;
                d[i] = (Mathf.Sin(phase) * 0.7f + lp * 1.2f) * Mathf.Exp(-t * 14.0f) * 0.8f;
            }
        });
    }

    // Footstep on dry grit. Four slightly different ones so steps do not repeat.
    public static AudioClip step()
    {
        int k = Random.Range(0, 4);
        return get("step" + k, 0.11f, (d, n) =>
        {
            float lp = 0.0f;
            float lp2 = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                // Crunch: sparse grains of noise, softened twice.
                float grain = noise() > 0.55f ? noise() : 0.0f;
                lp += (grain - lp) * 0.35f;
                lp2 += (lp - lp2) * 0.35f;
                float env = Mathf.Min(1.0f, t * 200.0f) * Mathf.Exp(-t * 35.0f);
                d[i] = lp2 * env * 1.4f;
            }
        });
    }

    // Shuttle door: a hiss of air and a soft clunk at the end.
    public static AudioClip door()
    {
        return get("door", 1.1f, (d, n) =>
        {
            float lp = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float w = noise();
                lp += (w - lp) * 0.2f;
                float hiss = (w - lp) * Mathf.Sin(Mathf.Clamp01(t / 0.9f) * Mathf.PI) * 0.25f;
                float t2 = t - 0.9f;
                float clunk = t2 > 0.0f ? Mathf.Sin(t2 * 2.0f * Mathf.PI * 80.0f) * Mathf.Exp(-t2 * 25.0f) * 0.6f : 0.0f;
                d[i] = hiss + clunk;
            }
        });
    }

    // Soft bell for good things (picking up a cell, planting a flag).
    public static AudioClip chime()
    {
        return get("chime", 1.6f, (d, n) =>
        {
            float[] f = { 523.25f, 659.25f, 783.99f, 1046.5f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float s = 0.0f;
                for (int k = 0; k < f.Length; k++)
                {
                    float start = k * 0.07f;
                    if (t > start)
                    {
                        float u = t - start;
                        s += (Mathf.Sin(u * 2.0f * Mathf.PI * f[k]) + Mathf.Sin(u * 2.0f * Mathf.PI * f[k] * 2.01f) * 0.2f) * Mathf.Exp(-u * 3.0f);
                    }
                }
                d[i] = s * 0.15f;
            }
        });
    }

    // Low warning tone (no power, thief alarm).
    public static AudioClip warning()
    {
        return get("warning", 0.9f, (d, n) =>
        {
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float env = Mathf.Min(1.0f, t * 20.0f) * Mathf.Min(1.0f, (0.9f - t) * 10.0f);
                float tone = Mathf.Sin(t * 2.0f * Mathf.PI * 220.0f) + Mathf.Sin(t * 2.0f * Mathf.PI * 233.1f) * 0.8f;
                d[i] = tone * env * 0.25f;
            }
        });
    }

    // Power cell sliding into its port: an electric hum rising, then a lock clunk.
    public static AudioClip power_in()
    {
        return get("power_in", 1.2f, (d, n) =>
        {
            float phase = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                phase += 2.0f * Mathf.PI * (80.0f + 260.0f * Mathf.Clamp01(t / 0.9f)) / RATE;
                float buzz = (Mathf.Sin(phase) + Mathf.Sin(phase * 2.0f) * 0.4f + Mathf.Sin(phase * 3.0f) * 0.2f) * Mathf.Sin(Mathf.Clamp01(t / 1.0f) * Mathf.PI) * 0.25f;
                float clunk = t < 0.1f ? Mathf.Sin(t * 2.0f * Mathf.PI * 110.0f) * Mathf.Exp(-t * 40.0f) * 0.6f : 0.0f;
                d[i] = buzz + clunk;
            }
        });
    }

    // Being taken by the aliens: a long falling whoosh with a deep throb.
    public static AudioClip kidnap()
    {
        return get("kidnap", 2.5f, (d, n) =>
        {
            float lp = 0.0f;
            float phase = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float k = 0.3f * Mathf.Exp(-t * 1.2f) + 0.01f;
                lp += (noise() - lp) * k;
                phase += 2.0f * Mathf.PI * (120.0f * Mathf.Exp(-t * 0.8f) + 30.0f) / RATE;
                float env = Mathf.Sin(Mathf.Clamp01(t / 2.5f) * Mathf.PI);
                d[i] = (lp * 1.5f + Mathf.Sin(phase) * 0.4f * (0.6f + 0.4f * Mathf.Sin(t * 2.0f * Mathf.PI * 4.0f))) * env * 0.6f;
            }
        });
    }

    // Engines at full power for the take off.
    public static AudioClip launch()
    {
        return get("launch", 5.0f, (d, n) =>
        {
            float lp = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float rise = Mathf.Clamp01(t / 3.5f);
                lp += (noise() - lp) * (0.03f + 0.12f * rise);
                float drone = Mathf.Sin(t * 2.0f * Mathf.PI * (40.0f + 30.0f * rise)) * 0.4f;
                float env = Mathf.Min(1.0f, (5.0f - t) * 1.5f);
                d[i] = (lp * 2.5f + drone) * (0.2f + 0.8f * rise) * env * 0.6f;
            }
        });
    }

    // A small creature's chirp.
    public static AudioClip squeak()
    {
        int k = Random.Range(0, 3);
        return get("squeak" + k, 0.16f, (d, n) =>
        {
            float phase = 0.0f;
            float f0 = 1100.0f + k * 250.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float u = t / 0.16f;
                phase += 2.0f * Mathf.PI * (f0 + 1800.0f * u * (1.0f - u) * 2.0f) / RATE;
                d[i] = Mathf.Sin(phase) * Mathf.Sin(u * Mathf.PI) * 0.35f;
            }
        });
    }

    // Alien speech: a few murmured syllables, each a buzzy tone through a moving
    // "mouth" filter. Six different ones; each alien also gets its own pitch.
    public static AudioClip alien_voice()
    {
        int k = Random.Range(0, 6);
        return get("voice" + k, 1.3f, (d, n) =>
        {
            int syllables = 3 + k % 3;
            float pos = 0.0f;
            for (int s = 0; s < syllables; s++)
            {
                float len = range(0.12f, 0.22f);
                float f = range(150.0f, 230.0f);
                float glide = range(-60.0f, 60.0f);
                float mouth = range(0.05f, 0.2f);
                int start = (int)(pos * RATE);
                int count = (int)(len * RATE);
                float phase = 0.0f;
                float lp = 0.0f;
                for (int i = 0; i < count && start + i < n; i++)
                {
                    float u = i / (float)count;
                    phase += 2.0f * Mathf.PI * (f + glide * u + Mathf.Sin(u * 30.0f) * 6.0f) / RATE;
                    float buzz = (phase / (2.0f * Mathf.PI)) % 1.0f * 2.0f - 1.0f;
                    lp += (buzz - lp) * (mouth + 0.15f * Mathf.Sin(u * Mathf.PI));
                    d[start + i] += lp * Mathf.Sin(u * Mathf.PI) * 0.5f;
                }
                pos += len + range(0.03f, 0.1f);
            }
        });
    }

    // An alien vanishing or appearing: a sharp swell of noise sucked inward, then a
    // low pop.
    public static AudioClip teleport()
    {
        return get("teleport", 0.5f, (d, n) =>
        {
            float lp = 0.0f;
            float phase = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float u = t / 0.5f;
                lp += (noise() - lp) * (0.05f + 0.5f * u);
                float swell = u < 0.7f ? u / 0.7f : 0.0f;
                phase += 2.0f * Mathf.PI * (900.0f * (1.0f - u) + 60.0f) / RATE;
                float t2 = t - 0.35f;
                float pop = t2 > 0.0f ? Mathf.Sin(t2 * 2.0f * Mathf.PI * 55.0f) * Mathf.Exp(-t2 * 22.0f) : 0.0f;
                d[i] = (lp * swell * swell * 0.9f + Mathf.Sin(phase) * swell * 0.15f) + pop * 0.8f;
            }
        });
    }

    // ------------------------------------------------------------ loops

    // A heartbeat (lub dub) once a second, for when an alien is close.
    public static AudioClip heartbeat()
    {
        return get_loop("heartbeat", 1.0f, (d, n, len) =>
        {
            for (int i = 0; i < n; i++)
            {
                float t = (i / (float)RATE) % 1.0f;
                float a = Mathf.Sin(t * 2.0f * Mathf.PI * 50.0f) * Mathf.Exp(-t * 28.0f);
                float t2 = t - 0.22f;
                float b = t2 > 0.0f ? Mathf.Sin(t2 * 2.0f * Mathf.PI * 42.0f) * Mathf.Exp(-t2 * 30.0f) * 0.7f : 0.0f;
                d[i] = (a + b) * 0.9f;
            }
        });
    }

    // Cockpit engine idle: a deep, soft rumble (no harsh buzz).
    public static AudioClip engine()
    {
        return get_loop("engine", 4.0f, (d, n, len) =>
        {
            float lp = 0.0f;
            float lp2 = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                lp += (noise() - lp) * 0.02f;
                lp2 += (lp - lp2) * 0.05f;
                float beat = 0.8f + 0.2f * Mathf.Sin(t * 2.0f * Mathf.PI * 0.5f);
                d[i] = (Mathf.Sin(t * 2.0f * Mathf.PI * 41.0f) * 0.35f + Mathf.Sin(t * 2.0f * Mathf.PI * 82.0f) * 0.12f) * beat + lp2 * 3.0f;
            }
        });
    }

    // Alien presence: a slow, low throb.
    public static AudioClip hum()
    {
        return get_loop("hum", 2.0f, (d, n, len) =>
        {
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float trem = 0.6f + 0.4f * Mathf.Sin(t * 2.0f * Mathf.PI * 1.0f);
                d[i] = (Mathf.Sin(t * 2.0f * Mathf.PI * 98.0f) * 0.4f + Mathf.Sin(t * 2.0f * Mathf.PI * 147.0f) * 0.15f) * trem * 0.5f;
            }
        });
    }

    // Faint electric hum of a power cell.
    public static AudioClip cell_hum()
    {
        return get_loop("cell_hum", 1.0f, (d, n, len) =>
        {
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                d[i] = (Mathf.Sin(t * 2.0f * Mathf.PI * 220.0f) * 0.3f + Mathf.Sin(t * 2.0f * Mathf.PI * 330.0f) * 0.15f + Mathf.Sin(t * 2.0f * Mathf.PI * 440.0f) * 0.08f) * (0.7f + 0.3f * Mathf.Sin(t * 2.0f * Mathf.PI * 3.0f));
            }
        });
    }

    // Music inside (orbit and cockpit): a slow, cold pad in D minor with a soft
    // bell now and then, over a faint air hiss. 24 seconds, loops seamlessly.
    public static AudioClip music_inside()
    {
        return get_loop("music_inside", 24.0f, (d, n, len) =>
        {
            float[] notes = { 73.42f, 110.0f, 146.83f, 174.61f, 220.0f };
            float[] gains = { 0.35f, 0.25f, 0.2f, 0.16f, 0.1f };
            pad(d, n, len, notes, gains, 0.25f);
            float[] bells = { 587.33f, 698.46f, 523.25f, 440.0f };
            for (int b = 0; b < bells.Length; b++)
            {
                bell(d, n, b * 6.0f + 1.5f, bells[b], 0.05f, 1.6f);
            }
            float lp = 0.0f;
            for (int i = 0; i < n; i++)
            {
                lp += (noise() - lp) * 0.05f;
                d[i] += lp * 0.15f;
            }
        });
    }

    // Music outside on the planet: wind that comes and goes, a deep drone with a
    // dark half step rubbing against it, and distant falling cries. 32 seconds.
    public static AudioClip music_outside()
    {
        return get_loop("music_outside", 32.0f, (d, n, len) =>
        {
            float[] notes = { 55.0f, 82.41f, 110.0f, 116.54f };
            float[] gains = { 0.4f, 0.22f, 0.12f, 0.06f };
            pad(d, n, len, notes, gains, 0.3f);
            // Wind: filtered noise; the filter opens in gusts.
            float lp = 0.0f;
            float lp2 = 0.0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float gust = 0.5f + 0.3f * Mathf.Sin(t * 2.0f * Mathf.PI * 3.0f / len) + 0.2f * Mathf.Sin(t * 2.0f * Mathf.PI * 7.0f / len + 1.0f);
                lp += (noise() - lp) * (0.01f + 0.04f * gust);
                lp2 += (lp - lp2) * 0.2f;
                d[i] += lp2 * gust * 1.6f;
            }
            // Two distant, sad gliding tones.
            glide(d, n, 6.0f, 330.0f, 262.0f, 3.5f, 0.06f);
            glide(d, n, 21.0f, 294.0f, 220.0f, 4.0f, 0.05f);
        });
    }

    // ------------------------------------------------------------ playing

    // Plays a clip once at a point in the world. The sound gets quieter with distance.
    public static void play_at(AudioClip clip, Vector3 position, float volume, float pitch = 1.0f)
    {
        GameObject go = new GameObject("sound_" + clip.name);
        go.transform.position = position;
        AudioSource source = go.AddComponent<AudioSource>();
        set_3d(source);
        source.clip = clip;
        source.volume = volume;
        source.pitch = pitch * Random.Range(0.94f, 1.06f);
        source.Play();
        Object.Destroy(go, clip.length / Mathf.Max(0.1f, source.pitch) + 0.1f);
    }

    public static void set_3d(AudioSource source)
    {
        source.spatialBlend = 1.0f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = 1.0f;
        source.maxDistance = 25.0f;
        source.dopplerLevel = 0.0f;
        source.playOnAwake = false;
    }

    // ------------------------------------------------------------ building blocks

    // Slow pad chord: each note is two sines a little apart (a slow beat), swelling
    // in and out at its own speed. Frequencies are rounded to fit the loop.
    static void pad(float[] d, int n, float len, float[] notes, float[] gains, float level)
    {
        for (int k = 0; k < notes.Length; k++)
        {
            float f = Mathf.Round(notes[k] * len) / len;
            float f2 = f + 1.0f / len * (k + 1);
            float swell_speed = (k % 3 + 1) / len;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float swell = 0.6f + 0.4f * Mathf.Sin(t * 2.0f * Mathf.PI * swell_speed + k);
                d[i] += (Mathf.Sin(t * 2.0f * Mathf.PI * f) + Mathf.Sin(t * 2.0f * Mathf.PI * f2)) * 0.5f * gains[k] * swell * level;
            }
        }
    }

    // A bell that may ring past the end of the loop; the tail wraps to the start.
    static void bell(float[] d, int n, float start, float f, float amp, float decay)
    {
        int s = (int)(start * RATE);
        int count = (int)(decay * 3.0f * RATE);
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)RATE;
            float v = (Mathf.Sin(t * 2.0f * Mathf.PI * f) + Mathf.Sin(t * 2.0f * Mathf.PI * f * 2.76f) * 0.3f) * Mathf.Exp(-t / decay * 2.0f) * amp;
            d[(s + i) % n] += v;
        }
    }

    // A tone sliding from one pitch to another, fading in and out.
    static void glide(float[] d, int n, float start, float from, float to, float seconds, float amp)
    {
        int s = (int)(start * RATE);
        int count = (int)(seconds * RATE);
        float phase = 0.0f;
        for (int i = 0; i < count; i++)
        {
            float u = i / (float)count;
            phase += 2.0f * Mathf.PI * Mathf.Lerp(from, to, u) / RATE;
            float vib = 1.0f + 0.02f * Mathf.Sin(u * 40.0f);
            d[(s + i) % n] += Mathf.Sin(phase * vib) * Mathf.Sin(u * Mathf.PI) * amp;
        }
    }

    static float noise()
    {
        // Cheap white noise from a xorshift random number.
        seed ^= seed << 13;
        seed ^= seed >> 17;
        seed ^= seed << 5;
        return (seed / 4294967295.0f) * 2.0f - 1.0f;
    }

    static float range(float a, float b)
    {
        return a + (noise() * 0.5f + 0.5f) * (b - a);
    }

    static AudioClip get(string name, float seconds, System.Action<float[], int> fill)
    {
        AudioClip clip;
        if (clips.TryGetValue(name, out clip))
        {
            return clip;
        }
        int count = (int)(seconds * RATE);
        float[] data = new float[count];
        fill(data, count);
        // Short fade at the very end so nothing clicks when it stops.
        int fade = Mathf.Min(count, RATE / 200);
        for (int i = 0; i < fade; i++)
        {
            data[count - 1 - i] *= i / (float)fade;
        }
        return store(name, data);
    }

    static AudioClip get_loop(string name, float seconds, System.Action<float[], int, float> fill)
    {
        AudioClip clip;
        if (clips.TryGetValue(name, out clip))
        {
            return clip;
        }
        // Make a bit more than one loop, then fold the extra onto the start with a
        // cross fade, so filtered noise also joins without a click.
        int count = (int)(seconds * RATE);
        int extra = RATE / 2;
        float[] data = new float[count + extra];
        fill(data, count + extra, seconds);
        for (int i = 0; i < extra; i++)
        {
            float w = i / (float)extra;
            data[i] = data[i] * w + data[count + i] * (1.0f - w);
        }
        float[] loop = new float[count];
        System.Array.Copy(data, loop, count);
        return store(name, loop);
    }

    static AudioClip store(string name, float[] data)
    {
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = Mathf.Clamp(data[i], -1.0f, 1.0f);
        }
        AudioClip clip = AudioClip.Create(name, data.Length, 1, RATE, false);
        clip.SetData(data, 0);
        clips[name] = clip;
        return clip;
    }
}
