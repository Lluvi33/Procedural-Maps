using System.Collections.Generic;
using UnityEngine;

/// <summary>El rayo del pergamino: sigue la mirada del lanzador, zigzaguea y daña lo que toca mientras dura.</summary>
public class LightningBeam : MonoBehaviour
{
    const int Points = 14;

    LightningSpell _spell;
    Transform _eye, _owner;
    Health _ownerHealth;
    LineRenderer _line;
    Light _light;
    float _end, _tick, _fireTick, _jitterTick;
    Vector3 _endPoint;
    readonly Vector3[] _pts = new Vector3[Points];
    readonly Dictionary<string, float> _damage = new Dictionary<string, float>();
    int _ignited, _water, _metal;
    float _waterTick;
    static readonly RaycastHit[] Hits = new RaycastHit[32];

    public static LightningBeam Spawn(LightningSpell spell, SpellCaster caster)
    {
        var go = new GameObject("LightningBeam");
        var b = go.AddComponent<LightningBeam>();
        b._spell = spell;
        b._eye = caster.eye;
        b._owner = caster.owner;
        b._ownerHealth = caster.owner != null ? caster.owner.GetComponent<Health>() : null;
        b._end = Time.time + spell.duration;
        var line = go.AddComponent<LineRenderer>();
        line.positionCount = Points;
        line.useWorldSpace = true;
        line.widthMultiplier = 0.06f;
        line.numCapVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        if (spell.beamMaterial != null) line.sharedMaterial = spell.beamMaterial;
        line.startColor = line.endColor = spell.beamColor;
        b._line = line;
        var lg = new GameObject("Light");
        lg.transform.SetParent(go.transform, false);
        b._light = lg.AddComponent<Light>();
        b._light.type = LightType.Point;
        b._light.color = spell.beamColor;
        b._light.range = 11f;
        b._light.intensity = 4f;
        b._light.shadows = LightShadows.Soft;
        PlaytestLog.Write("PERGAMINO", $"Rayo: {spell.duration:0} s, {spell.damagePerSecond:0} de daño/s, {spell.range:0} m.");
        return b;
    }

    void LateUpdate()
    {
        bool dead = _ownerHealth != null && _ownerHealth.IsDead;
        if (_eye == null || dead || Time.time >= _end) { Finish(); return; }
        // Desde un poco por delante y a la derecha de los ojos (como si saliera de la mano).
        Vector3 from = _eye.position + _eye.right * 0.25f - _eye.up * 0.2f + _eye.forward * 0.3f;
        Vector3 dir = _eye.forward;
        Collider hitCol = Cast(_eye.position, dir, out _endPoint);
        float dt = Time.deltaTime;
        // Agua en medio: el rayo se queda en ella y la electrifica entera.
        _waterTick += dt;
        bool pulse = _waterTick >= 0.2f;
        if (Electric.Conduct(_eye.position, ref _endPoint, pulse ? _spell.damagePerSecond * _waterTick : 0f, _owner != null ? _owner.gameObject : gameObject, _spell.beamMaterial))
        {
            hitCol = null;   // no sigue hasta lo que haya detrás: el daño lo hace el agua
            if (pulse && _water++ % 2 == 0) SoundFX.Play(SoundFX.Crackle, _endPoint, 0.8f, 1.4f, 20f);
        }
        else if (pulse && Electric.ThroughMetal(hitCol, _spell.damagePerSecond * _waterTick, _owner != null ? _owner.gameObject : gameObject, _spell.beamMaterial) && _metal++ % 2 == 0)
            SoundFX.Play(SoundFX.Crackle, _endPoint, 0.8f, 1.7f, 20f);
        if (pulse) _waterTick = 0f;

        // Daño, empuje, fuego y ruido.
        _tick += dt;
        if (_tick >= 0.1f && hitCol != null)
        {
            float k = _tick;
            _tick = 0f;
            var h = hitCol.GetComponentInParent<Health>();
            var src = _owner != null ? _owner.gameObject : gameObject;
            var mon = hitCol.GetComponentInParent<MonsterAI>();
            // Mojado (chorro, cántaro) o de metal (el Sentinel): conduce mejor.
            bool wet = mon != null && (mon.IsWet || Matter.Get(Matter.Of(mon.gameObject)).conducts);
            if (wet) mon.Stun(Electric.StunTime);
            var info = new DamageInfo(_spell.damagePerSecond * k * (wet ? 1.5f : 1f), DamageType.Magic, _endPoint, dir * _spell.pushPerSecond * k, src);
            Hazards.Hit(hitCol, info);
            if (h != null)
            {
                string key = h.name;
                _damage.TryGetValue(key, out float sum);
                _damage[key] = sum + info.amount;
            }
        }
        else if (hitCol == null) _tick = 0f;
        _fireTick -= dt;
        if (_fireTick <= 0f)
        {
            _fireTick = 0.5f;
            _ignited += FireSystem.Burst(_endPoint, _spell.igniteRadius);
            Noise.Emit(_endPoint, 0.7f, NoiseKind.Other, gameObject, _owner);
        }

        // Dibujo: zigzag que cambia cada 0,05 s.
        _jitterTick -= dt;
        if (_jitterTick <= 0f)
        {
            _jitterTick = 0.05f;
            for (int i = 0; i < Points; i++)
            {
                float t = i / (float)(Points - 1);
                var p = Vector3.Lerp(from, _endPoint, t);
                if (i > 0 && i < Points - 1) p += Random.insideUnitSphere * 0.12f * Mathf.Sin(t * Mathf.PI);   // solo visual
                _pts[i] = p;
            }
        }
        else
        {
            _pts[0] = from;
            _pts[Points - 1] = _endPoint;
        }
        _line.SetPositions(_pts);
        _line.widthMultiplier = 0.04f + 0.04f * Random.value;
        _light.transform.position = _endPoint - dir * 0.3f;
        _light.intensity = 6f + Random.value * 5f;
    }

    /// <summary>Primer collider que no es del lanzador ni un trigger. Devuelve null si no toca nada.</summary>
    Collider Cast(Vector3 from, Vector3 dir, out Vector3 point)
    {
        int n = Physics.RaycastNonAlloc(from, dir, Hits, _spell.range, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        Collider col = null;
        point = from + dir * _spell.range;
        for (int i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.distance >= best || (_owner != null && h.collider.transform.IsChildOf(_owner))) continue;
            best = h.distance;
            col = h.collider;
            point = h.point;
        }
        return col;
    }

    void Finish()
    {
        string dmg = "";
        foreach (var kv in _damage) dmg += $" {kv.Key} {kv.Value:0};";
        PlaytestLog.Write("PERGAMINO", $"Rayo terminado: daño{(dmg.Length > 0 ? dmg : " ninguno")} fuegos prendidos {_ignited}{(_water > 0 ? $", electrifica agua {_water * 0.2f:0.0} s" : "")}.");
        Destroy(gameObject);
    }
}
