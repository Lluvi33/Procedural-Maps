using UnityEngine;

/// <summary>
/// Gloom ("Miedoso", de la guía: "huye de la luz y ataca en la oscuridad"; 2026-12-16, variante del golem, negro y bajo).
/// Va con <see cref="MonsterAI"/>. Si tiene un fuego encendido a menos de <see cref="fearRadius"/> m y a la vista (antorcha
/// en la mano de alguien, tirada, de pared, brasero, lámpara, el orbe de Luz) huye de él: deja de pensar y se aparta.
/// En la oscuridad caza normal (ve lejos, 9 m): con la antorcha en la mano te ronda en el borde de la luz; si la guardas, la
/// tiras o se apaga, ataca. Online: lo decide el host (mira lo mismo que el resto de la IA).
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class GloomTraits : MonoBehaviour
{
    [Tooltip("Distancia a un fuego a la que huye (m). La antorcha del jugador alumbra bien hasta ~6.")]
    public float fearRadius = 5.5f;
    [Tooltip("Cuánto se aparta cada vez (m).")]
    public float fleeDistance = 7f;
    public float fleeSpeed = 6f;

    MonsterAI _ai;
    float _check, _calm;
    int _flees;
    static readonly RaycastHit[] Hits = new RaycastHit[16];

    /// <summary>El fuego del que huye ahora (null = nada).</summary>
    public Vector3? Fear { get; private set; }
    public bool Fleeing => _ai != null && _ai.Steered;

    void Awake() => _ai = GetComponent<MonsterAI>();

    void Update()
    {
        if (!Application.isPlaying || _ai.Current == MonsterAI.State.Dead) { if (_ai.Steered) _ai.Steered = false; return; }
        _check -= Time.deltaTime;
        if (_check > 0f) return;
        _check = 0.2f;
        Fear = NearestLight();
        if (Fear.HasValue)
        {
            _calm = 0f;
            if (!_ai.Steered || _ai.Agent.remainingDistance < 1f)
            {
                if (!_ai.Steered) { _flees++; if (_flees <= 20) PlaytestLog.Write("MONSTRUO", $"{name}: huye de la luz ({Vector3.Distance(Fear.Value, transform.position):0.0} m)."); }
                _ai.Steered = true;
                _ai.MoveAway(Fear.Value, fleeDistance, fleeSpeed);
            }
        }
        else if (_ai.Steered && (_calm += 0.2f) >= 0.8f)
        {
            _ai.Steered = false;
            _ai.ResumeWander("ya está a oscuras");
        }
    }

    /// <summary>El fuego encendido más cercano a menos de fearRadius y sin pared en medio.</summary>
    Vector3? NearestLight()
    {
        var eye = transform.position + Vector3.up * 1.2f;
        Vector3? best = null;
        float bd = fearRadius * fearRadius;
        foreach (var f in Flammable.All)
        {
            if (f == null || !f.IsBurning) continue;
            var p = f.FirePosition;
            float d = (p - eye).sqrMagnitude;
            if (d < bd && Clear(eye, p, f.transform)) { bd = d; best = p; }
        }
        foreach (var o in LightOrb.All)
        {
            if (o == null) continue;
            var p = o.transform.position;
            float d = (p - eye).sqrMagnitude;
            if (d < bd && Clear(eye, p, o.transform)) { bd = d; best = p; }
        }
        return best;
    }

    bool Clear(Vector3 from, Vector3 to, Transform target)
    {
        var d = to - from;
        int n = Physics.RaycastNonAlloc(from, d.normalized, Hits, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var t = Hits[i].collider.transform;
            if (t.IsChildOf(transform) || t.IsChildOf(target) || t.IsChildOf(target.root)) continue;
            var rb = Hits[i].collider.attachedRigidbody;
            if (rb != null && !rb.isKinematic && rb.mass < 20f) continue;
            return false;
        }
        return true;
    }

    void OnDestroy()
    {
        if (Application.isPlaying && _flees > 0) PlaytestLog.Write("MONSTRUO", $"{name}: ha huido de la luz {_flees} veces.");
    }
}
