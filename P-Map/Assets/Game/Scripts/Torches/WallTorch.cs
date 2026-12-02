using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Antorcha de pared. Se enciende acercándole la antorcha de la mano (ver HandTorch).
/// Online: el estado encendido es dinámico → lo debe decidir el host. Sustituye <see cref="IgniteRequest"/>
/// por una petición al host y aplica <see cref="SetLit"/> en todos al recibir la respuesta. <see cref="Id"/> es estable
/// (mismo mapa + semilla = mismos ids) para identificarla por red.
/// </summary>
public class WallTorch : MonoBehaviour
{
    /// <summary>Antorchas activas (en Play).</summary>
    public static readonly List<WallTorch> All = new List<WallTorch>();

    /// <summary>Se lanza cada vez que una antorcha cambia de estado.</summary>
    public static event Action<WallTorch> LitChanged;

    /// <summary>Qué pasa cuando el jugador local intenta encenderla. Por defecto: se enciende en local.</summary>
    public static Func<WallTorch, bool> IgniteRequest = t => { t.SetLit(true); return true; };

    [Tooltip("Objeto de la llama (malla + luz). Inactivo = apagada.")]
    public GameObject flame;
    [Tooltip("Punto donde está el fuego (para la distancia de encendido).")]
    public Transform flamePoint;

    public int Id { get; set; } = -1;
    public bool IsLit { get; private set; }

    /// <summary>Tiempo acumulado con la antorcha de la mano cerca (lo usa HandTorch).</summary>
    [NonSerialized] public float contact;

    public Vector3 FlamePosition => flamePoint != null ? flamePoint.position : transform.position;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() => All.Remove(this);

    public void SetLit(bool lit, bool instant = false)
    {
        bool changed = IsLit != lit;
        IsLit = lit;
        contact = 0f;
        if (flame != null)
        {
            flame.SetActive(lit);
            if (lit && instant) flame.GetComponent<TorchFlame>()?.SnapFull();
        }
        if (changed) LitChanged?.Invoke(this);
    }
}
