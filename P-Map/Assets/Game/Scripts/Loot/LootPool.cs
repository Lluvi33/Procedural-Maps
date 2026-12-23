using System;
using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Qué puede salir en un cofre o una mesa, con su peso. Es un asset: qué objetos hay y cuánto valen es lógica de juego (Jordi);
/// el de prueba (`LP_Default`) solo trae objetos de relleno y pergaminos de hechizo.
/// </summary>
[CreateAssetMenu(menuName = "ProcGen/Loot/Tabla de botín")]
public class LootPool : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public GameObject prefab;
        [Min(0)] public int weight = 10;
    }

    public List<Entry> entries = new List<Entry>();
    [Tooltip("% del peso de los pergaminos que cuenta. 2026-12-23 (el usuario: \"demasiado pergamino\"): 40; eran más de un tercio de lo que salía.")]
    [Range(0, 100)] public int scrollPercent = 40;

    int Weight(Entry e) => e.prefab.GetComponent<SpellPickup>() != null ? e.weight * scrollPercent / 100 : e.weight;

    /// <summary>
    /// Uno al azar según los pesos (null si no hay nada). Solo entre los que miden como mucho 'maxLength' de largo
    /// (2026-12-16: el báculo no cabe en un cofre).
    /// </summary>
    public GameObject Pick(PcgRandom rng, float maxLength = float.MaxValue)
    {
        int total = 0;
        foreach (var e in entries) if (Fits(e, maxLength)) total += Weight(e);
        if (total <= 0) return null;
        int r = rng.Range(total);
        foreach (var e in entries)
        {
            if (!Fits(e, maxLength)) continue;
            int w = Weight(e);
            if (r < w) return e.prefab;
            r -= w;
        }
        return null;
    }

    static bool Fits(Entry e, float maxLength) => e.prefab != null && Length(e.prefab) <= maxLength;

    /// <summary>Lo más largo del objeto en planta (m), según el BoxCollider de su raíz (0 si no tiene).</summary>
    public static float Length(GameObject prefab)
    {
        var c = prefab != null ? prefab.GetComponent<BoxCollider>() : null;
        if (c == null) return 0f;
        var s = prefab.transform.localScale;
        return Mathf.Max(c.size.x * Mathf.Abs(s.x), c.size.z * Mathf.Abs(s.z));
    }

    /// <summary>Tirada de un contenedor: con probabilidad 'chance' (0-1) sale un objeto de 'pool' que mida ≤ 'maxLength'. Determinista con 'rng'.</summary>
    public static GameObject Roll(LootPool pool, float chance, PcgRandom rng, float maxLength = float.MaxValue)
    {
        int roll = rng.Range(1000);   // siempre se tira, para que el resultado no cambie la secuencia
        var pick = pool != null ? pool.Pick(rng, maxLength) : null;
        return roll < Mathf.RoundToInt(chance * 1000f) ? pick : null;
    }
}
