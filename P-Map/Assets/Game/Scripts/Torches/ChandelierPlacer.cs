using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Lámparas de techo (2026-12-16, petición: "una chandelier para que coloques random en algunas salas grandes; tienen fuego y
/// no todas tienen que estar encendidas"): en salas de lado ≥ <see cref="minRoomSide"/> (las de 12 m) con probabilidad
/// <see cref="chance"/>, colgadas del centro del techo, y encendidas con <see cref="litShare"/>. Las velas son un Flammable
/// (disco del tamaño del aro): una apagada se enciende con una bola de fuego, una antorcha lanzada o una explosión, no con
/// la antorcha en la mano (queda muy alta). Una sola luz por lámpara. Nunca encima de un agujero del techo (sala de abajo
/// de un suelo que se hunde). Determinista: Mix(seed, 8500 + attempt).
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MapBuilder))]
public class ChandelierPlacer : MonoBehaviour, IGeneratedOrder
{
    /// <summary>Después de antorchas, luces y puertas; antes que jaulas, enredaderas y objetos (se apartan de ella).</summary>
    public int GeneratedOrder => 35;

    public Flammable prefab;
    [Tooltip("Lado mínimo de la sala (m): solo las grandes.")]
    public float minRoomSide = 10f;
    [Range(0f, 1f)] public float chance = 0.7f;
    [Tooltip("Parte de las lámparas que salen encendidas. 2026-12-23, petición: de 0,5 a 0,6. Se llamaba litChance: con otro nombre, " +
             "la escena (que guardaba 0,5) coge este valor.")]
    [Range(0f, 1f)] public float litShare = 0.6f;
    public string roomTag = "Room";

    public List<Flammable> Chandeliers { get; } = new List<Flammable>();
    MapBuilder _builder;

    void OnEnable()
    {
        _builder = GetComponent<MapBuilder>();
        _builder.Generated += Place;
    }

    void OnDisable()
    {
        if (_builder != null) _builder.Generated -= Place;
    }

    public void Place(MapBuilder b)
    {
        Clear();
        var layout = b.CurrentLayout;
        if (prefab == null || layout == null || b.Shapes == null) return;
        Physics.SyncTransforms();
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 8500 + layout.attempt));
        for (int m = 0; m < layout.modules.Count; m++)
        {
            var shape = b.Shapes[layout.modules[m].def];
            if (!shape.def.HasTag(roomTag) || shape.Floors != 1) continue;
            var bounds = WallSpots.LocalBounds(shape);
            if (Mathf.Min(bounds.size.x, bounds.size.z) < minRoomSide) continue;
            int roll = rng.Range(1000), lit = rng.Range(1000);   // siempre dos tiradas por sala: una no cambia las demás
            if (roll >= Mathf.RoundToInt(chance * 1000f)) continue;
            var inst = b.Instances[m];
            var root = inst.transform;
            var center = root.TransformPoint(bounds.center);
            if (HoleArea.UnderCeilingHole(inst, center, 1.5f, 3f)) continue;
            if (!WallSpots.Floor(center + Vector3.up * 1.2f, 2.5f, root, out var floor)) continue;
            if (!WallSpots.Wall(floor.point + Vector3.up * 0.5f, Vector3.up, 8f, root, out var ceil) || ceil.point.y - floor.point.y < 3.8f) continue;
            var ch = Instantiate(prefab, ceil.point, root.rotation * Quaternion.Euler(0f, rng.Range(6) * 60f, 0f), root);
            ch.name = $"Chandelier_{Chandeliers.Count:00}";
            bool on = lit < Mathf.RoundToInt(litShare * 1000f);
            ch.startBurning = on;
            ch.SetBurning(on, true);
            Chandeliers.Add(ch);
        }
        Physics.SyncTransforms();
    }

    void Clear()
    {
        foreach (var c in Chandeliers)
        {
            if (c == null) continue;
            c.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(c.gameObject); else DestroyImmediate(c.gameObject);
        }
        Chandeliers.Clear();
    }
}
