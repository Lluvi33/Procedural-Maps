using UnityEngine;

/// <summary>La bola de fuego en vuelo (la crea <see cref="FireboltSpell"/>). Avanza con rayos: no atraviesa nada.</summary>
public class Firebolt : MonoBehaviour
{
    public FireboltSpell spell;
    public Transform owner;
    public Vector3 velocity;
    float _travelled;
    public bool Exploded { get; private set; }
    static readonly RaycastHit[] Hits = new RaycastHit[16];
    /// <summary>Las que están en vuelo (las salas con gas explotan si entra una).</summary>
    public static readonly System.Collections.Generic.List<Firebolt> All = new System.Collections.Generic.List<Firebolt>();

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public static Firebolt Launch(FireboltSpell spell, SpellCaster caster)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Firebolt";
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.position = caster.Origin;
        go.transform.localScale = Vector3.one * 0.16f;
        var mr = go.GetComponent<MeshRenderer>();
        if (spell.material != null) mr.sharedMaterial = spell.material;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var light = new GameObject("Light").AddComponent<Light>();
        light.transform.SetParent(go.transform, false);
        light.type = LightType.Point;
        light.color = spell.color;
        light.range = 12f;
        light.intensity = 6f;
        light.shadows = LightShadows.Soft;
        var f = go.AddComponent<Firebolt>();
        f.spell = spell;
        f.owner = caster.owner;
        f.velocity = caster.Forward * spell.speed;
        return f;
    }

    void FixedUpdate() => Step(Time.fixedDeltaTime);

    /// <summary>Avanza (público para los tests).</summary>
    public void Step(float dt)
    {
        if (Exploded) return;
        Vector3 move = velocity * dt;
        float len = move.magnitude;
        if (len < 1e-5f) return;
        int n = Physics.SphereCastNonAlloc(transform.position, 0.08f, move / len, Hits, len, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        RaycastHit hit = default;
        for (int i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (owner != null && h.collider.transform.IsChildOf(owner)) continue;
            if (h.distance < best) { best = h.distance; hit = h; }
        }
        if (best < float.MaxValue)
        {
            Explode(hit.distance > 0f ? hit.point : transform.position, hit.collider);
            return;
        }
        transform.position += move;
        _travelled += len;
        if (_travelled > spell.range) Explode(transform.position, null);
    }

    void Explode(Vector3 at, Collider target)
    {
        Exploded = true;
        transform.position = at;
        FireSystem.Burst(at, spell.fireRadius);
        // El suelo: el aceite se prende por Burst; algo con vida, además, en llamas.
        if (target != null)
        {
            var h = target.GetComponentInParent<Health>();
            if (h != null)
            {
                h.Damage(new DamageInfo(spell.damage, DamageType.Fire, at, velocity.normalized, owner != null ? owner.gameObject : null));
                if (h != null && !h.IsDead) OnFire.ApplyRequest(h.gameObject, spell.burnSeconds);
            }
            var rb = target.attachedRigidbody;
            if (rb != null && !rb.isKinematic) rb.AddForceAtPosition(velocity.normalized * 2f, at, ForceMode.Impulse);
        }
        if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
    }
}
