using UnityEngine;

/// <summary>El chorro del pergamino de Agua: sigue la mirada del lanzador y moja todo su recorrido mientras dura.</summary>
public class WaterJet : MonoBehaviour
{
    const int MaxPoints = 40;
    /// <summary>El chorro no moja hasta aquí (m desde los ojos): si no, apagaría siempre la antorcha del que lo lanza.</summary>
    const float SafeStart = 1.5f;

    WaterSpell _spell;
    Transform _eye, _owner;
    Health _ownerHealth;
    LineRenderer _line;
    float _start, _end, _tick, _nextPuddle;
    int _doused;
    readonly Vector3[] _pts = new Vector3[MaxPoints];
    int _count;
    static readonly RaycastHit[] Hits = new RaycastHit[32];

    public static WaterJet Spawn(WaterSpell spell, SpellCaster caster)
    {
        var go = new GameObject("WaterJet");
        var j = go.AddComponent<WaterJet>();
        j._spell = spell;
        j._eye = caster.eye;
        j._owner = caster.owner;
        j._ownerHealth = caster.owner != null ? caster.owner.GetComponent<Health>() : null;
        j._start = Time.time;
        j._end = Time.time + spell.duration;
        j._nextPuddle = Time.time + 0.4f;
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.numCapVertices = 3;
        line.numCornerVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(1f, 0.16f));
        if (spell.waterMaterial != null) line.sharedMaterial = spell.waterMaterial;
        line.startColor = line.endColor = spell.waterColor;
        j._line = line;
        SoundFX.Loop(SoundFX.WaterRush, go.transform, Vector3.zero, 0.6f, 20f);
        PlaytestLog.Write("PERGAMINO", $"Agua: chorro de {spell.duration:0} s, moja a {spell.splashRadius} m de donde da.");
        return j;
    }

    void LateUpdate()
    {
        bool dead = _ownerHealth != null && _ownerHealth.IsDead;
        if (_eye == null || dead || Time.time >= _end)
        {
            PlaytestLog.Write("PERGAMINO", $"Agua terminada: apaga {_doused} cosa(s).");
            Destroy(gameObject);
            return;
        }
        var col = Trace(out var hit);
        var end = _pts[_count - 1];
        transform.position = end;   // el sonido, donde cae
        _line.positionCount = _count;
        _line.SetPositions(_pts);
        _line.widthMultiplier = 0.9f + 0.2f * Random.value;
        if (col != null)
            for (int i = 0; i < 2; i++)
                Motes.Emit(end, hit.normal * Random.Range(0.6f, 2f) + Random.insideUnitSphere * 1.4f, Random.Range(0.2f, 0.45f), Random.Range(0.015f, 0.035f), _spell.waterMaterial, 9f);

        _tick += Time.deltaTime;
        if (_tick < 0.1f) return;
        float dt = _tick;
        _tick = 0f;
        var src = _owner != null ? _owner.gameObject : gameObject;
        // Todo el recorrido moja (una bola de fuego que viene, alguien en llamas que lo cruza) y, sobre todo, donde da.
        float along = 0f, last = 0f;
        for (int i = 1; i < _count - 1; i++)
        {
            along += Vector3.Distance(_pts[i - 1], _pts[i]);
            if (along < SafeStart || along - last < 0.7f) continue;
            last = along;
            _doused += Water.Douse(_pts[i], _spell.streamRadius, src);
        }
        if (col == null) return;
        _doused += Water.Douse(end, _spell.splashRadius, src);
        var dir = (_pts[_count - 1] - _pts[Mathf.Max(0, _count - 2)]).normalized;
        var rb = col.attachedRigidbody;
        if (rb != null && !rb.isKinematic) rb.AddForceAtPosition(dir * _spell.pushPerSecond * dt, end, ForceMode.Impulse);
        if (Time.time >= _nextPuddle && col.GetComponentInParent<MonsterAI>() == null)
        {
            _nextPuddle = Time.time + 0.8f;
            WaterPuddle.Spawn(end + hit.normal * 0.15f, _spell.puddleRadius, _spell.puddleSeconds, _spell.puddleMaterial, null);
            Noise.Emit(end, 0.5f, NoiseKind.Other, gameObject, _owner);
        }
    }

    /// <summary>Recorrido del agua (parábola) hasta lo primero que toca. Rellena los puntos; null si no da en nada.</summary>
    Collider Trace(out RaycastHit hit)
    {
        hit = default;
        // Sale de un lado de la vista (de la mano), pero va a donde se apunta.
        var eye = _eye.position;
        var p = eye;
        var v = _eye.forward * _spell.speed;
        var side = _eye.right * 0.25f - _eye.up * 0.2f + _eye.forward * 0.3f;
        const float step = 0.03f;
        float len = 0f, grow = Mathf.Clamp01((Time.time - _start) / 0.25f) * _spell.range;   // al empezar, el chorro avanza
        _count = 0;
        _pts[_count++] = p + side;
        while (_count < MaxPoints && len < grow)
        {
            var move = v * step;
            v += Vector3.down * 9.8f * step;
            float d = move.magnitude;
            int n = Physics.RaycastNonAlloc(p, move / d, Hits, d, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
                if (Hits[i].distance < best && (_owner == null || !Hits[i].collider.transform.IsChildOf(_owner))) { best = Hits[i].distance; hit = Hits[i]; }
            if (best < float.MaxValue) { _pts[_count++] = hit.point; return hit.collider; }
            p += move;
            len += d;
            _pts[_count++] = p + side * Mathf.Clamp01(1f - len / 2.5f);
        }
        if (_count < 2) _pts[_count++] = p + side + _eye.forward * 0.05f;
        return null;
    }
}
