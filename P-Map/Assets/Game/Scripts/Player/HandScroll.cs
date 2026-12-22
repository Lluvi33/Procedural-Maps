using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// El pergamino elegido, abierto en la mano izquierda (2026-12-22, el usuario: "no se ve el poder que vas a lanzar en la mano y es
/// fácil confundirse y lanzarlo pensando que tienes la espada"). Ocupa el sitio de la espada, que baja (<see cref="HandSword"/>):
/// o ves la hoja de la espada, o ves el papel. El dibujo brilla con el color del hechizo y cada uno tiene el suyo (llama, sol,
/// ojo, rayo, gota, copo). Al cambiar de hechizo baja y sube el nuevo; al usarlo se consume en chispas de su color.
/// Se añade solo a la barra (<see cref="SpellBar"/>). Un hechizo nuevo sin dibujo propio lleva un círculo.
/// </summary>
[RequireComponent(typeof(SpellBar))]
public class HandScroll : MonoBehaviour
{
    public Vector3 restPosition = new Vector3(-0.33f, -0.23f, 0.62f);
    public Vector3 restEuler = new Vector3(18f, -16f, 5f);

    const float W = 0.25f, H = 0.27f;   // hoja

    SpellBar _bar;
    ViewSway _sway;
    Transform _root, _glyph;
    Material _paper, _wood, _ink;
    Spell _shown;
    float _up, _cast = -1f, _wait;
    Color _color;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        foreach (var b in FindObjectsByType<SpellBar>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (b.GetComponent<HandScroll>() == null) b.gameObject.AddComponent<HandScroll>();
    }

    void Awake() => _bar = GetComponent<SpellBar>();
    void OnEnable() => _bar.Casted += OnCast;
    void OnDisable() { _bar.Casted -= OnCast; if (_root != null) _root.gameObject.SetActive(false); }

    void OnCast(SpellBar b, Spell s)
    {
        if (s != _shown || _root == null) return;
        _cast = 0f;
        for (int i = 0; i < 14; i++)
        {
            var p = _root.TransformPoint(new Vector3(Random.Range(-W, W) * 0.5f, Random.Range(-H, H) * 0.5f, 0f));
            Motes.Emit(p, transform.forward * Random.Range(0.5f, 2f) + Random.insideUnitSphere * 0.7f + Vector3.up * 0.5f, Random.Range(0.25f, 0.6f), Random.Range(0.006f, 0.016f), _ink);
        }
    }

    void Update()
    {
        var want = _bar.MeleeSelected ? null : _bar.Current;
        float dt = Time.deltaTime;
        if (_cast >= 0f)
        {
            _cast += dt;
            if (_cast > 0.3f) { _cast = -1f; _up = 0f; _wait = 0.12f; _shown = null; }   // se ha gastado: sube el siguiente (si queda)
        }
        else if (_shown != want)
        {
            _up = Mathf.MoveTowards(_up, 0f, dt * 9f);
            if (_up <= 0f) Show(want);
        }
        else if (_shown != null)
        {
            _wait -= dt;
            if (_wait <= 0f) _up = Mathf.MoveTowards(_up, 1f, dt * 4.5f);
        }
        if (_root == null) return;
        bool visible = _shown != null && _up > 0f;
        if (_root.gameObject.activeSelf != visible) _root.gameObject.SetActive(visible);
        if (visible) Pose();
    }

    void Pose()
    {
        Vector3 pos = Vector3.zero;
        Quaternion rot = Quaternion.identity;
        if (_sway == null) _sway = ViewSway.For(_root);
        if (_sway != null) _sway.Get(-1, _cast >= 0f ? 0.35f : 1f, out pos, out rot);
        float k = 1f - Mathf.SmoothStep(0f, 1f, _up);
        float c = _cast >= 0f ? Mathf.Clamp01(_cast / 0.3f) : 0f;
        _root.localPosition = restPosition + pos + new Vector3(-0.06f, -0.45f, -0.1f) * k + new Vector3(0.12f, 0.05f, 0.14f) * Mathf.Sin(c * Mathf.PI * 0.5f);
        _root.localRotation = rot * Quaternion.Euler(restEuler + new Vector3(35f * k - 20f * c, 0f, 0f));
        _root.localScale = new Vector3(1f, 1f - 0.92f * c * c, 1f);   // al usarlo se encoge hacia el centro
        float ready = _bar.CooldownLeft(_bar.Selected) > 0f && _cast < 0f ? 0.25f : 1f;   // apagado mientras no se puede usar
        float glow = _cast >= 0f ? 6f : (1.7f + 0.35f * Mathf.Sin(Time.time * 2.6f)) * ready;
        _ink.SetColor("_EmissionColor", _color * glow);
    }

    void Show(Spell s)
    {
        _shown = s;
        if (s == null) return;
        if (_root == null) Build();
        if (_root == null) { _shown = null; return; }
        _color = s.color;
        _ink.SetColor("_BaseColor", s.color);
        for (int i = _glyph.childCount - 1; i >= 0; i--) Destroy(_glyph.GetChild(i).gameObject);
        foreach (var l in Lines(s)) Stroke(l.x, l.y, l.z, l.w);
    }

    void Build()
    {
        Material src = null;
        var sword = GetComponentInChildren<HandSword>(true);
        if (sword != null) { var r = sword.GetComponentInChildren<MeshRenderer>(true); if (r != null) src = r.sharedMaterial; }
        if (src == null) return;
        // Un poco de luz propia: que se lea también a oscuras.
        _paper = RoomArea.Tint(src, new Color(0.8f, 0.7f, 0.5f), 0.2f);
        _wood = RoomArea.Tint(src, new Color(0.3f, 0.17f, 0.08f), 0.05f);
        _ink = RoomArea.Tint(src, Color.white, 1f);
        foreach (var m in new[] { _paper, _wood, _ink })
        {
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
        }
        _root = new GameObject("HandScroll").transform;
        _root.SetParent(transform, false);
        Prims.Part(_root, PrimitiveType.Cube, Vector3.zero, new Vector3(W, H, 0.003f), _paper, false, default, false);
        foreach (float y in new[] { -1f, 1f })
        {
            Prims.Part(_root, PrimitiveType.Cylinder, new Vector3(0f, y * H * 0.5f, 0.006f), new Vector3(0.042f, W * 0.51f, 0.042f), _paper, false, new Vector3(0f, 0f, 90f), false);
            Prims.Part(_root, PrimitiveType.Cylinder, new Vector3(0f, y * H * 0.5f, 0.006f), new Vector3(0.02f, W * 0.64f, 0.02f), _wood, false, new Vector3(0f, 0f, 90f), false);
        }
        _glyph = new GameObject("Glyph").transform;
        _glyph.SetParent(_root, false);
        _glyph.localPosition = new Vector3(0f, 0f, -0.004f);
        _glyph.localScale = Vector3.one * 0.085f;
    }

    /// <summary>Un trazo de (x0, y0) a (x1, y1), en un cuadro de -1 a 1.</summary>
    void Stroke(float x0, float y0, float x1, float y1)
    {
        var d = new Vector2(x1 - x0, y1 - y0);
        Prims.Part(_glyph, PrimitiveType.Cube, new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0f), new Vector3(d.magnitude + 0.1f, 0.13f, 0.03f), _ink, false,
                   new Vector3(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg), false);
    }

    static IEnumerable<Vector4> Lines(Spell s)
    {
        switch (s)
        {
            case FireboltSpell _:   // llama
                return Path(0f, 1f, 0.6f, 0.1f, 0.55f, -0.6f, 0f, -1f, -0.55f, -0.6f, -0.6f, 0f, -0.25f, 0.3f, 0f, 1f);
            case LightSpell _:      // sol
                return Join(Ring(0.42f, 8), Rays(0.65f, 1f, 8));
            case RevealSpell _:     // ojo
                return Join(Path(-1f, 0f, -0.5f, 0.5f, 0f, 0.65f, 0.5f, 0.5f, 1f, 0f, 0.5f, -0.5f, 0f, -0.65f, -0.5f, -0.5f, -1f, 0f), Ring(0.24f, 6));
            case LightningSpell _:  // rayo
                return Path(0.35f, 1f, -0.4f, 0.1f, 0.3f, 0.05f, -0.35f, -1f);
            case WaterSpell _:      // gota
                return Path(0f, 1f, 0.5f, 0f, 0.55f, -0.45f, 0.3f, -0.85f, 0f, -0.95f, -0.3f, -0.85f, -0.55f, -0.45f, -0.5f, 0f, 0f, 1f);
            case FreezeSpell _:     // copo
                return Join(Rays(0f, 1f, 6), Ring(0.5f, 6));
            default:
                return Ring(0.8f, 10);
        }
    }

    static List<Vector4> Path(params float[] p)
    {
        var l = new List<Vector4>();
        for (int i = 0; i + 3 < p.Length; i += 2) l.Add(new Vector4(p[i], p[i + 1], p[i + 2], p[i + 3]));
        return l;
    }

    static List<Vector4> Ring(float r, int n)
    {
        var l = new List<Vector4>();
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n, b = (i + 1) * Mathf.PI * 2f / n;
            l.Add(new Vector4(Mathf.Sin(a) * r, Mathf.Cos(a) * r, Mathf.Sin(b) * r, Mathf.Cos(b) * r));
        }
        return l;
    }

    static List<Vector4> Rays(float r0, float r1, int n)
    {
        var l = new List<Vector4>();
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            l.Add(new Vector4(Mathf.Sin(a) * r0, Mathf.Cos(a) * r0, Mathf.Sin(a) * r1, Mathf.Cos(a) * r1));
        }
        return l;
    }

    static List<Vector4> Join(List<Vector4> a, List<Vector4> b) { a.AddRange(b); return a; }
}
