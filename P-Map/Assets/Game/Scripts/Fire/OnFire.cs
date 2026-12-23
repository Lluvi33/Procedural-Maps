using System;
using UnityEngine;

/// <summary>
/// "En llamas": efecto que se puede poner a cualquier objeto (barril, vasija, caja, monstruo, el jugador...).
/// Mientras dura:
/// - se ven llamitas alrededor del objeto y su luz (el propio jugador ve un borde naranja en la pantalla);
/// - contagia el fuego a lo que toque, a ras de suelo incluido (un jugador ardiendo prende el aceite que pisa);
/// - si tiene Health, recibe daño de fuego (DamageInfo tipo Fire) cada medio segundo.
/// Lo prenden las brasas y charcos ardiendo, las explosiones, etc. Se apaga solo al acabar el tiempo.
/// Reparto: el mapa solo avisa del daño. Qué más le pasa al jugador en llamas (correr, rodar para apagarse...)
/// es gameplay: <see cref="Started"/> / <see cref="Ended"/> sirven para engancharlo.
/// Online: lo decide el host (<see cref="ApplyRequest"/>).
/// </summary>
public class OnFire : MonoBehaviour
{
    public static Func<GameObject, float, bool> ApplyRequest = (go, s) => { Apply(go, s); return true; };
    public static event Action<OnFire> Started;
    public static event Action<OnFire> Ended;
    /// <summary>Todo lo que está en llamas ahora.</summary>
    public static readonly System.Collections.Generic.List<OnFire> All = new System.Collections.Generic.List<OnFire>();
    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() => All.Remove(this);

    [Tooltip("Daño de fuego por segundo a su Health (si tiene).")]
    public float damagePerSecond = 6f;
    [Tooltip("Distancia a la que contagia el fuego.")]
    public float spreadRadius = 0.5f;

    public float Remaining { get; private set; }

    GameObject _fx;
    Health _health;
    float _tick;
    bool _firstPerson;
    static GameObject _fxPrefab;

    /// <summary>Pone (o alarga) el efecto en 'target' durante 'seconds' segundos.</summary>
    public static OnFire Apply(GameObject target, float seconds)
    {
        if (target == null || seconds <= 0f) return null;
        var f = target.GetComponent<OnFire>();
        bool isNew = f == null;
        if (isNew) f = target.AddComponent<OnFire>();
        f.Remaining = Mathf.Max(f.Remaining, seconds);
        if (isNew)
        {
            f.Init();
            Started?.Invoke(f);
        }
        return f;
    }

    public static bool IsOnFire(GameObject go) => go != null && go.GetComponent<OnFire>() != null;

    void Init()
    {
        _health = GetComponent<Health>();
        _firstPerson = GetComponent<FirstPersonController>() != null;
        if (_fxPrefab == null) _fxPrefab = Resources.Load<GameObject>("OnFireFx");
        if (_fxPrefab == null) return;
        _fx = Instantiate(_fxPrefab, transform);
        _fx.name = "OnFireFx";
        var fx = _fx.GetComponent<OnFireFx>();
        if (fx != null) fx.Fit(LocalBounds(), hideFlames: _firstPerson);
    }

    void Update()
    {
        if (!Application.isPlaying) return;
        Tick(Time.deltaTime);
    }

    float _age;

    /// <summary>Avanza el efecto 'dt' segundos (público para los tests).</summary>
    public void Tick(float dt)
    {
        Remaining -= dt;
        _tick += dt;
        if (_tick >= 0.5f)
        {
            if (_health != null && !_health.IsDead && damagePerSecond > 0f)
                _health.Damage(new DamageInfo(damagePerSecond * _tick, DamageType.Fire, transform.position, Vector3.zero, gameObject));
            _tick = 0f;
        }
        if (this == null) return;   // el daño puede haberlo destruido (un barril que explota)
        // Contagia con todo su volumen y con lo que suben las llamas: charcos, lo de al lado y lo que cuelga encima.
        var b = WorldBounds();
        float rise = FireSystem.FlameRise(b.size.y);
        b.max += Vector3.up * rise;
        // Sin excluir su propio Flammable: un barril en llamas acaba prendiendo su mecha.
        // Va cogiendo fuerza: de un mueble a otro tarda unos segundos (da tiempo a apartarlo o apagarlo).
        _age += dt;
        FireSystem.ExposeFlames(b, spreadRadius, dt, this, heat: 0.3f * Mathf.Clamp01(_age / 4f));
        if (Remaining <= 0f) Extinguish();
    }

    public void Extinguish()
    {
        Remaining = 0f;
        if (_fx != null) { if (Application.isPlaying) Destroy(_fx); else DestroyImmediate(_fx); }
        Ended?.Invoke(this);
        if (Application.isPlaying) Destroy(this); else DestroyImmediate(this);
    }

    Bounds WorldBounds()
    {
        bool any = false;
        var b = new Bounds(transform.position, Vector3.zero);
        foreach (var c in GetComponentsInChildren<Collider>())
        {
            if (!c.enabled) continue;
            if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
        }
        if (!any)
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (_fx != null && r.transform.IsChildOf(_fx.transform)) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
        if (!any) b = new Bounds(transform.position + Vector3.up * 0.5f, Vector3.one * 0.6f);
        return b;
    }

    /// <summary>Caja del objeto en su espacio local (para colocar las llamitas).</summary>
    Bounds LocalBounds()
    {
        var w = WorldBounds();
        var lb = new Bounds(transform.InverseTransformPoint(w.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            var corner = w.center + Vector3.Scale(w.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            lb.Encapsulate(transform.InverseTransformPoint(corner));
        }
        return lb;
    }

    // El jugador que arde ve un borde naranja que parpadea.
    void OnGUI()
    {
        if (!_firstPerson || Event.current.type != EventType.Repaint) return;
        float a = 0.22f + 0.12f * Mathf.PerlinNoise(Time.time * 6f, 0f);
        var old = GUI.color;
        GUI.color = new Color(1f, 0.45f, 0.05f, a);
        float w = Screen.width, h = Screen.height, t = Mathf.Min(w, h) * 0.12f;
        GUI.DrawTexture(new Rect(0, 0, w, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(0, h - t, w, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(0, t, t, h - 2 * t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(w - t, t, t, h - 2 * t), Texture2D.whiteTexture);
        GUI.color = old;
    }
}
