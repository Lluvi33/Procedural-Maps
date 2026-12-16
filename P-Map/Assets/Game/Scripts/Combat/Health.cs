using System;
using UnityEngine;

public enum DamageType { Generic, Fire, Crush, Explosion, Impact, Fall, Slash, Magic, Pierce }

/// <summary>Un golpe: cuánto, de qué tipo, dónde, con qué empuje y quién lo causó (puede ser un compañero: hay fuego amigo).</summary>
[Serializable]
public struct DamageInfo
{
    public float amount;
    public DamageType type;
    public Vector3 point;
    public Vector3 force;
    public GameObject source;

    public DamageInfo(float amount, DamageType type, Vector3 point = default, Vector3 force = default, GameObject source = null)
    {
        this.amount = amount;
        this.type = type;
        this.point = point;
        this.force = force;
        this.source = source;
    }
}

/// <summary>
/// Vida de jugadores, monstruos u objetos rompibles.
/// Online: el daño lo decide el host. Sustituye <see cref="DamageRequest"/> por un aviso al host
/// y aplica <see cref="ApplyDamage"/> en todos al recibir la respuesta.
/// </summary>
public class Health : MonoBehaviour
{
    /// <summary>Qué pasa al recibir daño. Por defecto: se aplica en local.</summary>
    public static Func<Health, DamageInfo, bool> DamageRequest = (h, d) => { h.ApplyDamage(d); return true; };

    [Min(1f)] public float max = 100f;
    public bool invulnerable;
    [Tooltip("No le hace daño el fuego (el Cinder).")]
    public bool immuneToFire;

    public event Action<Health, DamageInfo> Damaged;
    public event Action<Health, DamageInfo> Died;
    public event Action<Health> Revived;

    float _current = -1f;
    public float Current { get { if (_current < 0f) _current = max; return _current; } }
    public float Fraction => Current / max;
    public bool IsDead { get; private set; }

    /// <summary>Intenta hacer daño (pasa por <see cref="DamageRequest"/>). Devuelve true si se aplicó o se pidió.</summary>
    public bool Damage(DamageInfo d)
    {
        if (IsDead || invulnerable || d.amount <= 0f || (immuneToFire && d.type == DamageType.Fire)) return false;
        return DamageRequest(this, d);
    }

    /// <summary>Cambia el daño que llega (objetos benditos/malditos del inventario, 2026-12-16). Cantidad ≤ 0 = no pasa nada.</summary>
    public Func<DamageInfo, DamageInfo> modifyIncoming;
    /// <summary>Si devuelve true, el golpe mortal le deja a 1 de vida (bendición Salvación).</summary>
    public Func<DamageInfo, bool> preventDeath;

    public void ApplyDamage(DamageInfo d)
    {
        if (IsDead) return;
        if (modifyIncoming != null) { d = modifyIncoming(d); if (d.amount <= 0f) return; }
        _current = Mathf.Max(0f, Current - d.amount);
        if (_current <= 0f && preventDeath != null && preventDeath(d)) _current = 1f;
        Damaged?.Invoke(this, d);
        if (_current <= 0f)
        {
            IsDead = true;
            Died?.Invoke(this, d);
        }
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;
        _current = Mathf.Min(max, Current + amount);
    }

    public void Revive(float fraction = 1f)
    {
        _current = Mathf.Clamp(max * fraction, 1f, max);
        bool wasDead = IsDead;
        IsDead = false;
        if (wasDead) Revived?.Invoke(this);
    }
}

/// <summary>Algo que se puede empujar sin Rigidbody (el jugador, con CharacterController).</summary>
public interface IPushable
{
    void Push(Vector3 impulse);
}
