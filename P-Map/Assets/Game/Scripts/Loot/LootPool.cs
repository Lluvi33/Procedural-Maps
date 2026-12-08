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

    /// <summary>Uno al azar según los pesos (null si no hay nada).</summary>
    public GameObject Pick(PcgRandom rng)
    {
        int total = 0;
        foreach (var e in entries) if (e.prefab != null) total += e.weight;
        if (total <= 0) return null;
        int r = rng.Range(total);
        foreach (var e in entries)
        {
            if (e.prefab == null) continue;
            if (r < e.weight) return e.prefab;
            r -= e.weight;
        }
        return null;
    }

    /// <summary>Tirada de un contenedor: con probabilidad 'chance' (0-1) sale un objeto de 'pool'. Determinista con 'rng'.</summary>
    public static GameObject Roll(LootPool pool, float chance, PcgRandom rng)
    {
        int roll = rng.Range(1000);   // siempre se tira, para que el resultado no cambie la secuencia
        var pick = pool != null ? pool.Pick(rng) : null;
        return roll < Mathf.RoundToInt(chance * 1000f) ? pick : null;
    }
}
