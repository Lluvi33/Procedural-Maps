using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Pone puertas en las conexiones del mapa al generarse (también con el botón Generar fuera de Play). Determinista.
/// En cada conexión normal: puerta batiente, guillotina o hueco libre, según las probabilidades.
/// Las guillotinas no se ponen si hay un módulo justo encima (la reja subida asomaría en el piso de arriba).
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MapBuilder))]
public class DoorPlacer : MonoBehaviour, IGeneratedOrder
{
    public int GeneratedOrder => 30;

    public SwingDoor swingDoorPrefab;
    public GuillotineDoor guillotinePrefab;
    [Range(0f, 1f)] public float swingChance = 0.1f;
    [Range(0f, 1f)] public float guillotineChance = 0.04f;
    [Tooltip("Sin puertas en las conexiones de la sala inicial.")]
    public bool keepStartRoomOpen = true;

    public List<SwingDoor> SwingDoors { get; } = new List<SwingDoor>();
    public List<GuillotineDoor> Guillotines { get; } = new List<GuillotineDoor>();

    MapBuilder _builder;

    /// <summary>
    /// Qué conexiones tendrán puerta (batiente o guillotina), sin crearlas: las mismas tiradas que <see cref="Place"/>.
    /// Lo usan los que colocan objetos para dejar libre lo que barre la hoja, se coloquen antes o después que las puertas.
    /// </summary>
    public bool[] PlannedDoors(Layout layout, MapBuilder b)
    {
        var doors = new bool[layout.links.Count];
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 5000 + layout.attempt));
        int guilT = Mathf.RoundToInt(swingChance * 1000f) + Mathf.RoundToInt(guillotineChance * 1000f);
        for (int i = 0; i < layout.links.Count; i++)
        {
            var l = layout.links[i];
            int roll = rng.Range(1000);
            var con = b.Instances[l.moduleA].GetConnectors()[l.connA];
            if (con.type != ConnectorType.Normal) continue;
            if (keepStartRoomOpen && (l.moduleA == 0 || l.moduleB == 0)) continue;
            doors[i] = roll < guilT && (swingDoorPrefab != null || guillotinePrefab != null);
        }
        return doors;
    }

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
        if (layout == null) return;
        Physics.SyncTransforms();
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 5000 + layout.attempt));
        int swingT = Mathf.RoundToInt(swingChance * 1000f);
        int guilT = swingT + Mathf.RoundToInt(guillotineChance * 1000f);

        for (int i = 0; i < layout.links.Count; i++)
        {
            var l = layout.links[i];
            var con = b.Instances[l.moduleA].GetConnectors()[l.connA];
            int roll = rng.Range(1000);   // siempre se tira, para que una conexión no cambie a las demás
            if (con.type != ConnectorType.Normal) continue;
            if (keepStartRoomOpen && (l.moduleA == 0 || l.moduleB == 0)) continue;

            var parent = b.Instances[l.moduleA].transform;
            var pos = con.transform.position;
            var rot = con.transform.rotation;
            if (roll < guilT && roll >= swingT && guillotinePrefab != null && !ModuleAbove(b, con.transform))
            {
                // Medir antes de crearla: su reja taparía los rayos.
                DoorFitting.WallAbove(con.transform, out float wallZ);
                float ceiling = DoorFitting.CeilingAbove(con.transform);
                var g = Instantiate(guillotinePrefab, pos, rot, parent);
                g.SetPlaneOffset(wallZ);
                g.FitHousing(ceiling);
                g.name = $"Guillotine_{i:000}";
                g.Id = i;
                Guillotines.Add(g);
            }
            else if (roll < guilT && swingDoorPrefab != null)
            {
                bool wall = DoorFitting.WallAbove(con.transform, out _);
                float ceiling = DoorFitting.CeilingAbove(con.transform);
                var d = Instantiate(swingDoorPrefab, pos, rot, parent);
                d.FitHeader(!wall, ceiling);
                d.name = $"SwingDoor_{i:000}";
                d.Id = i;
                SwingDoors.Add(d);
            }
        }
        Physics.SyncTransforms();
    }

    /// <summary>¿Hay un módulo en el piso de arriba a un lado u otro de la puerta?</summary>
    static bool ModuleAbove(MapBuilder b, Transform con)
    {
        var up = con.position + Vector3.up * (ProcGrid.FloorHeight + 0.5f);
        return b.ModuleIndexAt(up + con.forward * 1f) >= 0 || b.ModuleIndexAt(up - con.forward * 1f) >= 0;
    }

    void Clear()
    {
        foreach (var d in SwingDoors) if (d != null) Kill(d.gameObject);
        foreach (var g in Guillotines) if (g != null) Kill(g.gameObject);
        SwingDoors.Clear();
        Guillotines.Clear();
    }

    static void Kill(GameObject go)
    {
        go.SetActive(false);
        if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
    }
}
