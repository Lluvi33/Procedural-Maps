using UnityEngine;

/// <summary>Va en el cuerpo (Rigidbody) de la jaula colgante: le pasa sus choques a la <see cref="HangingCage"/> de arriba.</summary>
public class CageBody : MonoBehaviour
{
    HangingCage _cage;

    void Awake()
    {
        _cage = GetComponentInParent<HangingCage>();
        ImpactNoise.Ensure(gameObject, 2f);   // al caer se oye de lejos (monstruos, 2026-12-16)
    }

    void OnCollisionEnter(Collision c)
    {
        if (_cage == null) _cage = GetComponentInParent<HangingCage>();
        if (_cage != null) _cage.OnBodyCollision(c);
    }
}
