using UnityEngine;

/// <summary>
/// Snuffer ("Farolero", de la guía: "apaga las antorchas"; 2026-12-16, variante del golem, gris azulado y lento).
/// Va con <see cref="MonsterAI"/>. Cuando no persigue a nadie, busca el fuego encendido más cercano (antorcha de pared o
/// tirada, brasero, lámpara; no las que llevan los jugadores) a menos de <see cref="seekRadius"/> m, va y lo apaga (hace un
/// soplido: ruido flojo). Si ve a un jugador le persigue como el golem, y su golpe le apaga la antorcha de la mano.
/// La mazmorra se va quedando a oscuras por donde pasa.
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class SnufferTraits : MonoBehaviour
{
    public float seekRadius = 25f;
    [Tooltip("Alcance para apagar (m, en horizontal; los fuegos altos, como las lámparas, también).")]
    public float reach = 1.8f;
    public float walkSpeed = 2.2f;
    [Tooltip("Segundos entre fuegos.")]
    public float rest = 2f;

    MonsterAI _ai;
    Flammable _goal;
    float _check, _restUntil, _since;
    int _snuffed;

    public int Snuffed => _snuffed;
    public Flammable Goal => _goal;

    void Awake()
    {
        _ai = GetComponent<MonsterAI>();
        _ai.Struck += OnStruck;
    }

    void OnDestroy()
    {
        if (_ai != null) _ai.Struck -= OnStruck;
        if (Application.isPlaying && _snuffed > 0) PlaytestLog.Write("MONSTRUO", $"{name}: ha apagado {_snuffed} fuegos.");
    }

    /// <summary>Su golpe apaga la antorcha que lleva el jugador.</summary>
    void OnStruck(MonsterAI ai, Health h)
    {
        var hand = h != null ? h.GetComponentInChildren<HandTorch>() : null;
        var t = hand != null ? hand.Current : null;
        if (t != null && t.Fire != null && t.Fire.IsBurning)
        {
            t.Fire.SetBurning(false);
            PlaytestLog.Write("MONSTRUO", $"{name}: apaga la antorcha de {h.name} de un golpe.");
        }
    }

    void Update()
    {
        if (!Application.isPlaying || _ai.Current == MonsterAI.State.Dead) { Release(); return; }
        bool busy = _ai.Current == MonsterAI.State.Chase || _ai.Current == MonsterAI.State.Attack;
        if (busy) { Release(); return; }
        if (_goal != null)
        {
            _since += Time.deltaTime;
            if (!_goal.IsBurning || _since > 20f) { Release(); return; }   // ya se apagó, o no llega
            var d = _goal.FirePosition - transform.position;
            float flat = new Vector2(d.x, d.z).magnitude;
            if (flat <= reach && d.y < 3.6f)
            {
                _goal.SetBurning(false);
                _snuffed++;
                Noise.Emit(transform.position, 0.4f, NoiseKind.Other, gameObject);
                PlaytestLog.Write("MONSTRUO", $"{name}: apaga {_goal.name}.");
                _restUntil = Time.time + rest;
                Release();
            }
            return;
        }
        if (Time.time < _restUntil) return;
        _check -= Time.deltaTime;
        if (_check > 0f) return;
        _check = 0.5f;
        var f = NearestFire();
        if (f == null) return;
        _goal = f;
        _since = 0f;
        _ai.Steered = true;
        if (!_ai.MoveTo(f.FirePosition, walkSpeed)) Release();
    }

    void Release()
    {
        if (_goal == null && !_ai.Steered) return;
        bool was = _ai.Steered;
        _goal = null;
        _ai.Steered = false;
        if (was && _ai.Current != MonsterAI.State.Dead && _ai.Current != MonsterAI.State.Chase && _ai.Current != MonsterAI.State.Attack)
            _ai.ResumeWander("vuelve a merodear");
    }

    /// <summary>Fuego encendido más cercano que no lleva nadie (ni la mano, ni el Cinder), a menos de seekRadius.</summary>
    Flammable NearestFire()
    {
        Flammable best = null;
        float bd = seekRadius * seekRadius;
        foreach (var f in Flammable.All)
        {
            if (f == null || !f.IsBurning || !f.canIgnite) continue;
            var item = f.GetComponent<TorchItem>();
            if (item != null && item.CurrentState != TorchItem.State.World) continue;   // la que lleva un jugador, no
            if (f.GetComponentInParent<MonsterAI>() != null || f.GetComponentInParent<FirstPersonController>() != null) continue;
            bool light = item != null || f.GetComponentInParent<WallTorch>() != null || f.GetComponentInParent<TippingBrazier>() != null
                         || f.name.StartsWith("Chandelier");
            if (!light) continue;
            float d = (f.FirePosition - transform.position).sqrMagnitude;
            if (d < bd) { bd = d; best = f; }
        }
        return best;
    }
}
