using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// SONIDOS DE RELLENO (2026-12-22, el usuario: "tú mete sonidos placeholder, ni te preocupes"). El proyecto no tiene
/// archivos de audio: estos clips se generan por código al primer uso (ruido, clics, barridos). Para poner los de verdad,
/// asigna un AudioClip en el campo estático correspondiente (p. ej. <c>SoundFX.Clack = miClip;</c>) antes de que suene.
/// Todos son 3D (se oyen donde pasan y bajan con la distancia).
/// </summary>
public static class SoundFX
{
    const int Rate = 22050;
    static AudioClip _clack, _crackle, _wind, _scream, _water, _grind, _click, _slam, _hum, _chime;

    /// <summary>"Clac clac" mecánico muy flojo (sala trampa armada).</summary>
    public static AudioClip Clack { get => _clack != null ? _clack : (_clack = Make("clack", 0.5f, ClackGen)); set => _clack = value; }
    /// <summary>Chisporroteo (antorcha en el gas).</summary>
    public static AudioClip Crackle { get => _crackle != null ? _crackle : (_crackle = Make("crackle", 0.6f, CrackleGen)); set => _crackle = value; }
    /// <summary>Ráfaga de viento.</summary>
    public static AudioClip Wind { get => _wind != null ? _wind : (_wind = Make("wind", 2.4f, WindGen)); set => _wind = value; }
    /// <summary>Grito del Screamer.</summary>
    public static AudioClip Scream { get => _scream != null ? _scream : (_scream = Make("scream", 1.6f, ScreamGen)); set => _scream = value; }
    /// <summary>Agua entrando (bucle).</summary>
    public static AudioClip WaterRush { get => _water != null ? _water : (_water = Make("water", 2f, WaterGen)); set => _water = value; }
    /// <summary>Piedra que roza (bucle: muro de pinchos, rejas).</summary>
    public static AudioClip Grind { get => _grind != null ? _grind : (_grind = Make("grind", 2f, GrindGen)); set => _grind = value; }
    /// <summary>Piedra que se hunde al pulsarla.</summary>
    public static AudioClip StoneClick { get => _click != null ? _click : (_click = Make("click", 0.35f, ClickGen)); set => _click = value; }
    /// <summary>Golpe seco (reja que cae, puerta que se cierra).</summary>
    public static AudioClip Slam { get => _slam != null ? _slam : (_slam = Make("slam", 0.8f, SlamGen)); set => _slam = value; }
    /// <summary>Zumbido grave (altar en reposo, bucle).</summary>
    public static AudioClip Hum { get => _hum != null ? _hum : (_hum = Make("hum", 2f, HumGen)); set => _hum = value; }
    /// <summary>Campanada (altar que bendice o maldice).</summary>
    public static AudioClip Chime { get => _chime != null ? _chime : (_chime = Make("chime", 1.8f, ChimeGen)); set => _chime = value; }

    static AudioClip _snore, _ice;
    /// <summary>Ronquido (Dozer).</summary>
    public static AudioClip Snore { get => _snore != null ? _snore : (_snore = Make("snore", 2.2f, SnoreGen)); set => _snore = value; }
    /// <summary>Hielo que cruje.</summary>
    public static AudioClip Ice { get => _ice != null ? _ice : (_ice = Make("ice", 0.9f, IceGen)); set => _ice = value; }

    /// <summary>Suena una vez en 'pos'.</summary>
    public static AudioSource Play(AudioClip clip, Vector3 pos, float volume = 1f, float pitch = 1f, float maxDistance = 25f)
    {
        if (clip == null || !Application.isPlaying) return null;
        var go = new GameObject("SFX_" + clip.name);
        go.transform.position = pos;
        var src = Setup(go.AddComponent<AudioSource>(), clip, volume, maxDistance);
        src.pitch = pitch;
        src.Play();
        Object.Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + 0.1f);
        return src;
    }

    /// <summary>Bucle pegado a 'parent' (se para al destruirlo o con Stop).</summary>
    public static AudioSource Loop(AudioClip clip, Transform parent, Vector3 localPos, float volume = 1f, float maxDistance = 25f)
    {
        if (clip == null || !Application.isPlaying) return null;
        var go = new GameObject("SFXLoop_" + clip.name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var src = Setup(go.AddComponent<AudioSource>(), clip, volume, maxDistance);
        src.loop = true;
        src.Play();
        return src;
    }

    static AudioSource Setup(AudioSource s, AudioClip clip, float volume, float maxDistance)
    {
        s.clip = clip;
        s.volume = volume;
        s.spatialBlend = 1f;
        s.rolloffMode = AudioRolloffMode.Linear;
        s.minDistance = 1f;
        s.maxDistance = maxDistance;
        s.dopplerLevel = 0f;
        s.playOnAwake = false;
        return s;
    }

    // ------------------------------------------------------------------ generación

    delegate float Gen(float t, float len, System.Random r);

    static AudioClip Make(string name, float seconds, Gen g)
    {
        _lp = _lp2 = 0f;
        int n = Mathf.CeilToInt(seconds * Rate);
        var data = new float[n];
        var r = new System.Random(name.GetHashCode());
        float peak = 0.0001f;
        for (int i = 0; i < n; i++) { data[i] = g(i / (float)Rate, seconds, r); peak = Mathf.Max(peak, Mathf.Abs(data[i])); }
        for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.9f;
        var clip = AudioClip.Create(name, n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static float Noise(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);
    static float _lp, _lp2;   // estado de los filtros (cada clip se genera entero de una vez)

    static float Click(float t, float at, float freq, float decay) =>
        t < at ? 0f : Mathf.Sin((t - at) * freq * 2f * Mathf.PI) * Mathf.Exp(-(t - at) * decay);

    static float ClackGen(float t, float len, System.Random r) =>
        Click(t, 0.02f, 1800f, 90f) + 0.6f * Click(t, 0.025f, 950f, 60f) + Click(t, 0.24f, 1650f, 90f) + 0.6f * Click(t, 0.245f, 880f, 60f);

    static float CrackleGen(float t, float len, System.Random r)
    {
        // Chasquidos al azar (ruido muy corto) sobre un siseo flojo.
        float pop = r.NextDouble() < 0.0025 ? 1f : 0f;
        _lp = Mathf.Lerp(_lp, pop * Noise(r) * 6f, 0.5f);
        return _lp + Noise(r) * 0.05f;
    }

    static float WindGen(float t, float len, System.Random r)
    {
        float env = Mathf.Sin(Mathf.Clamp01(t / len) * Mathf.PI);
        _lp = Mathf.Lerp(_lp, Noise(r), 0.04f + 0.05f * Mathf.Sin(t * 3f));
        return _lp * env * env;
    }

    static float ScreamGen(float t, float len, System.Random r)
    {
        float env = Mathf.Clamp01(t / 0.08f) * Mathf.Clamp01((len - t) / 0.5f);
        float f = 900f + 500f * Mathf.Sin(t * 7f) + 300f * t;
        float saw = ((t * f) % 1f) * 2f - 1f;
        float saw2 = ((t * f * 1.49f) % 1f) * 2f - 1f;
        return (saw * 0.5f + saw2 * 0.35f + Noise(r) * 0.4f) * env;
    }

    static float WaterGen(float t, float len, System.Random r)
    {
        _lp = Mathf.Lerp(_lp, Noise(r), 0.25f);
        _lp2 = Mathf.Lerp(_lp2, _lp, 0.3f);
        float bub = Mathf.Sin(t * 2f * Mathf.PI * (300f + 200f * Mathf.Sin(t * 13f))) * Mathf.Max(0f, Mathf.Sin(t * 37f)) * 0.15f;
        return _lp2 + bub;
    }

    static float GrindGen(float t, float len, System.Random r)
    {
        _lp = Mathf.Lerp(_lp, Noise(r), 0.08f);
        float rumble = Mathf.Sin(t * 2f * Mathf.PI * 55f) * 0.4f;
        return (_lp * 0.8f + rumble) * (0.7f + 0.3f * Mathf.Sin(t * 2f * Mathf.PI * 4f));
    }

    static float ClickGen(float t, float len, System.Random r) => Click(t, 0.01f, 420f, 30f) + 0.4f * Noise(r) * Mathf.Exp(-t * 40f);

    static float SlamGen(float t, float len, System.Random r)
    {
        _lp = Mathf.Lerp(_lp, Noise(r), 0.15f);
        return (_lp + Mathf.Sin(t * 2f * Mathf.PI * 70f) * 0.8f) * Mathf.Exp(-t * 7f);
    }

    static float HumGen(float t, float len, System.Random r) =>
        Mathf.Sin(t * 2f * Mathf.PI * 110f) * 0.5f + Mathf.Sin(t * 2f * Mathf.PI * 165f) * 0.25f + Mathf.Sin(t * 2f * Mathf.PI * 0.5f) * 0.1f;

    static float SnoreGen(float t, float len, System.Random r)
    {
        // Inspirar (ruido que tiembla) y soplar (más flojo).
        float a = Mathf.Sin(Mathf.Clamp01(t / 1.1f) * Mathf.PI), b = Mathf.Sin(Mathf.Clamp01((t - 1.2f) / 0.9f) * Mathf.PI) * 0.35f;
        _lp = Mathf.Lerp(_lp, Noise(r), 0.1f);
        return _lp * (a * (0.4f + 0.6f * Mathf.Abs(Mathf.Sin(t * 2f * Mathf.PI * 22f))) + b);
    }

    static float IceGen(float t, float len, System.Random r)
    {
        float s = 0f;
        for (int i = 0; i < 6; i++) s += Click(t, 0.02f + i * 0.09f, 2600f + i * 420f, 45f);
        return s + Noise(r) * 0.25f * Mathf.Exp(-t * 9f);
    }

    static float ChimeGen(float t, float len, System.Random r) =>
        (Mathf.Sin(t * 2f * Mathf.PI * 660f) + 0.6f * Mathf.Sin(t * 2f * Mathf.PI * 990f) + 0.3f * Mathf.Sin(t * 2f * Mathf.PI * 1320f)) * Mathf.Exp(-t * 2.2f);
}
