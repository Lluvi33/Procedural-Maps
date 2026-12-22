using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Un puñado de carbones encendidos (<see cref="Ember"/>) que salen despedidos, p. ej. de un brasero volcado:
/// salen con la inercia de lo que cae más un empujón en cono hacia donde se vuelca, ruedan, dan tumbos y se reparten.
/// El grupo pone una luz que sigue a los carbones que siguen encendidos y quema a quien los pisa.
/// Se destruye cuando ya no queda ninguno.
/// </summary>
public class EmberGroup : MonoBehaviour
{
    public float damagePerSecond = 10f;
    [Tooltip("Distancia a un carbón encendido a la que quema (al pisarlo).")]
    public float hurtRadius = 0.22f;
    public float catchFireSeconds = 2f;

    public readonly List<Ember> Embers = new List<Ember>();
    Light _light;
    float _dmgAcc, _age;
    UnityEngine.AI.NavMeshObstacle _obstacle;

    public int LitCount { get { int n = 0; foreach (var e in Embers) if (e != null && e.Lit) n++; return n; } }

    /// <summary>
    /// Echa 'count' carbones desde 'from'. 'inherit' = velocidad de lo que cae (se la llevan), 'dir' = hacia dónde
    /// se vuelca: salen en un cono de ±'cone' grados con velocidad 'speed' (mín-máx) y un poco hacia arriba.
    /// 'ignore' = colisiones a ignorar (el propio brasero, del que salen).
    /// </summary>
    public static EmberGroup Scatter(Ember prefab, Vector3 from, Vector3 inherit, Vector3 dir, int count, int seed,
        float cone, Vector2 speed, float burnTime, Transform parent, Collider[] ignore)
    {
        if (prefab == null || count <= 0) return null;
        var go = new GameObject("Embers");
        go.transform.SetParent(parent, false);
        go.transform.position = from;
        var g = go.AddComponent<EmberGroup>();
        var lg = new GameObject("Light");
        lg.transform.SetParent(go.transform, false);
        var l = lg.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.5f, 0.18f);
        l.range = 3.5f;
        l.shadows = LightShadows.Soft;   // como las antorchas: que no ilumine a través de las paredes
        l.shadowNearPlane = 0.1f;
        g._light = l;

        dir.y = 0f;
        dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
        var rng = new PcgRandom((ulong)(uint)seed);
        float R(float a, float b) => a + (b - a) * rng.Range(10001) / 10000f;
        for (int i = 0; i < count; i++)
        {
            var off = new Vector3(R(-0.13f, 0.13f), R(0f, 0.08f), R(-0.13f, 0.13f));
            var rot = Quaternion.Euler(R(0f, 360f), R(0f, 360f), R(0f, 360f));
            var e = Instantiate(prefab, from + off, rot, go.transform);
            e.name = "Ember";
            bool round = rng.Range(100) < 40;
            float size = R(0.7f, 1.35f);
            e.SetShape(round, size, 0.12f * size * size * size);
            if (ignore != null)
                foreach (var c in ignore)
                    if (c != null && c.enabled) Physics.IgnoreCollision(c, e.Collider);
            // Inercia de la caída + salida en cono (unos se quedan cerca, otros salen lejos).
            var d = Quaternion.Euler(0f, R(-cone, cone), 0f) * dir;
            float sp = Mathf.Lerp(speed.x, speed.y, Mathf.Pow(R(0f, 1f), 0.8f));
            e.Body.linearVelocity = inherit * R(0.7f, 1.1f) + d * sp + Vector3.up * R(0.4f, 1.6f);
            e.Body.angularVelocity = new Vector3(R(-12f, 12f), R(-12f, 12f), R(-12f, 12f));
            e.Fire.burnTime = burnTime * R(0.7f, 1.3f);
            e.Fire.SetBurning(true, true);
            e.Refresh();
            g.Embers.Add(e);
        }
        g.UpdateLight();
        return g;
    }

    void Update()
    {
        if (!Application.isPlaying) return;
        Tick(Time.deltaTime);
        AvoidArea();
    }

    /// <summary>
    /// Mientras arden (y ya quietas), los monstruos rodean las brasas en vez de cruzarlas (2026-12-22, playtest 3). También
    /// persiguiéndote: volcar un brasero les corta el paso unos segundos.
    /// </summary>
    void AvoidArea()
    {
        _age += Time.deltaTime;
        if (_obstacle == null)
        {
            if (_age < 1f || LitCount == 0) return;
            var c = Vector3.zero;
            int n = 0;
            foreach (var e in Embers) if (e != null && e.Lit) { c += e.transform.position; n++; }
            c /= n;
            float r = 0.4f;
            foreach (var e in Embers) if (e != null && e.Lit) r = Mathf.Max(r, Mathf.Min(1.2f, Vector3.Distance(e.transform.position, c)));
            var go = new GameObject("AvoidEmbers");
            go.transform.SetParent(transform, false);
            go.transform.position = c;
            _obstacle = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            _obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
            _obstacle.radius = r;
            _obstacle.height = 1f;
            _obstacle.carving = true;
        }
        else if (_obstacle.enabled && LitCount == 0) _obstacle.enabled = false;
    }

    /// <summary>Luz, daño y limpieza (público para los tests).</summary>
    public void Tick(float dt)
    {
        Embers.RemoveAll(e => e == null);
        if (Embers.Count == 0)
        {
            if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
            return;
        }
        UpdateLight();
        if (LitCount == 0) return;
        _dmgAcc += dt;
        if (_dmgAcc >= 0.5f) { Burn(_dmgAcc); _dmgAcc = 0f; }
    }

    void UpdateLight()
    {
        if (_light == null) return;
        Vector3 c = Vector3.zero;
        int n = 0;
        foreach (var e in Embers)
            if (e != null && e.Lit) { c += e.transform.position; n++; }
        _light.enabled = n > 0;
        if (n == 0) return;
        _light.transform.position = c / n + Vector3.up * 0.5f;
        _light.intensity = Mathf.Min(3f, 0.6f + 0.2f * n) * (0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 6f, 0.5f));
    }

    static readonly Collider[] Overlap = new Collider[32];
    static readonly HashSet<Health> Done = new HashSet<Health>();

    /// <summary>Daño de fuego a lo que tiene vida y está encima de un carbón encendido. Devuelve a cuántos dañó.</summary>
    public int Burn(float seconds)
    {
        int hurt = 0;
        Done.Clear();
        foreach (var e in Embers)
        {
            if (e == null || !e.Lit) continue;
            int n = Physics.OverlapSphereNonAlloc(e.transform.position + Vector3.up * 0.1f, hurtRadius, Overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = Overlap[i].GetComponentInParent<Health>();
                if (h == null || h.IsDead || !Done.Add(h)) continue;
                if (h.Damage(new DamageInfo(damagePerSecond * seconds, DamageType.Fire, e.transform.position, Vector3.zero, gameObject))) hurt++;
                if (h != null && !h.IsDead) OnFire.ApplyRequest(h.gameObject, catchFireSeconds);
            }
        }
        Done.Clear();
        return hurt;
    }
}
