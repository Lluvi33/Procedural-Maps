using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Antorcha de pared. El fuego lo lleva su <see cref="Flammable"/>: se enciende acercándole cualquier fuego
/// (la antorcha de la mano, un brasero...) y, encendida, sirve para volver a encender la tuya.
/// <see cref="Id"/> es estable (mismo mapa + semilla = mismos ids) para identificarla por red.
/// </summary>
[RequireComponent(typeof(Flammable))]
public class WallTorch : MonoBehaviour
{
    /// <summary>Antorchas de pared activas.</summary>
    public static readonly List<WallTorch> All = new List<WallTorch>();

    Flammable _fire;
    public Flammable Fire => _fire != null ? _fire : (_fire = GetComponent<Flammable>());

    public int Id { get; set; } = -1;
    public bool IsLit => Fire.IsBurning;
    public GameObject Flame => Fire.flame;
    public Vector3 FlamePosition => Fire.FirePosition;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() => All.Remove(this);

    public void SetLit(bool lit, bool instant = false) => Fire.SetBurning(lit, instant);
}
