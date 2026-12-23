using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Sala del tesoro (2026-12-23, el usuario: "el ítem del tesoro debería estar en una sala especial mucho más grande, en un altar o colocado
/// en algún lado, no en medio de la sala tirado"). El generador pone una por mapa (módulo con el tag "Treasure", Room_Treasure, 20×20 m con
/// cuatro columnas), en uno de los nudos más lejanos a la entrada. Aquí se monta el estrado: dos escalones, el altar con paño, un retablo
/// contra la pared y un brasero encendido a cada lado (se ve desde la puerta y hay fuego para los pergaminos).
/// - Va contra una pared sin puerta, mejor la de enfrente de una entrada; si las cuatro tienen puerta, en el centro.
/// - Se monta antes del NavMesh (<see cref="MapBuilder.Built"/>): los monstruos suben y rodean el altar.
/// - Reserva el sitio con un collider mientras se colocan muebles, antorchas y enredaderas (<see cref="Release"/> lo quita).
/// El objeto lo pone <see cref="Expedition"/> encima del altar.
/// </summary>
public class TreasureRoom : MonoBehaviour, IGeneratedOrder
{
    public const string Tag = "Treasure";
    /// <summary>Antes que nadie: reserva el sitio.</summary>
    public int GeneratedOrder => 5;

    /// <summary>Módulo de la sala en el mapa actual (-1 = no hay).</summary>
    public int Room { get; private set; } = -1;
    /// <summary>Centro de la tapa del altar y hacia dónde mira.</summary>
    public Vector3 AltarTop { get; private set; }
    public Quaternion Facing { get; private set; }
    /// <summary>En el estrado, delante del altar: hasta ahí se llega andando (a la tapa no).</summary>
    public Vector3 Approach { get; private set; }
    /// <summary>Contra una pared (si no, en el centro).</summary>
    public bool AgainstWall { get; private set; }

    MapBuilder _builder;
    GameObject _reserve;
    Vector3 _center;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        foreach (var b in FindObjectsByType<MapBuilder>(FindObjectsSortMode.None))
            if (b.GetComponent<TreasureRoom>() == null) b.gameObject.AddComponent<TreasureRoom>();
    }

    void OnEnable()
    {
        _builder = GetComponent<MapBuilder>();
        _builder.Built += Build;
        _builder.Generated += Reserve;
    }

    void OnDisable()
    {
        if (_builder == null) return;
        _builder.Built -= Build;
        _builder.Generated -= Reserve;
    }

    void Build(MapBuilder b)
    {
        Room = -1;
        _reserve = null;
        if (!Application.isPlaying) return;
        var mods = b.CurrentLayout.modules;
        for (int m = 1; m < mods.Count; m++) if (b.Shapes[mods[m].def].def.HasTag(Tag)) { Room = m; break; }
        if (Room < 0) return;
        var area = RoomArea.Of(b, Room);

        // La pared: sin puerta usada; mejor si enfrente hay una (el altar se ve al entrar).
        int best = 0;
        var back = Vector3.zero;
        foreach (var side in new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left })
        {
            bool used = false, opposite = false;
            foreach (var d in area.doors)
            {
                if (Vector3.Dot(d.outward, side) > 0.9f) used = true;
                if (Vector3.Dot(d.outward, side) < -0.9f) opposite = true;
            }
            int score = used ? 0 : opposite ? 2 : 1;
            if (score > best) { best = score; back = side; }
        }
        AgainstWall = best > 0;
        if (!AgainstWall) back = area.doors.Count > 0 ? -area.doors[0].outward : Vector3.forward;   // mira a una de las puertas
        Facing = Quaternion.LookRotation(-back);
        float half = Mathf.Abs(back.x) > 0.5f ? area.bounds.extents.x : area.bounds.extents.z;
        var root = new GameObject("TreasureAltar").transform;
        root.SetPositionAndRotation(area.Center + (AgainstWall ? back * half : back * 2f), Facing);   // +Z = hacia la sala; el altar, a 2 m
        root.SetParent(area.inst.transform, true);
        _center = root.position + root.forward * 2.2f;

        var exp = b.GetComponent<Expedition>();
        var src = exp != null ? exp.ironMaterial : null;
        var stone = RoomArea.Tint(src, new Color(0.46f, 0.44f, 0.42f));
        var dark = RoomArea.Tint(src, new Color(0.26f, 0.25f, 0.27f));
        var gold = exp != null ? exp.goldMaterial : null;
        var cloth = RoomArea.Tint(exp != null ? exp.woodMaterial : null, new Color(0.45f, 0.07f, 0.09f));
        // Estrado: dos escalones de 20 cm.
        float z0 = AgainstWall ? 0f : -0.4f;
        Box(root, "Step1", new Vector3(0f, 0.1f, (z0 + 4.8f) * 0.5f), new Vector3(6.6f, 0.2f, 4.8f - z0), dark, true);
        Box(root, "Step2", new Vector3(0f, 0.3f, (z0 + 4f) * 0.5f + 0.02f), new Vector3(5.2f, 0.2f, 4f - z0 - 0.04f), stone, true);
        // Altar: zócalo, cuerpo, tapa y un paño que cuelga por delante.
        const float top = 1.35f;
        Box(root, "AltarBase", new Vector3(0f, 0.5f, 2f), new Vector3(2f, 0.2f, 1.1f), dark, true);
        Box(root, "AltarBody", new Vector3(0f, 0.92f, 2f), new Vector3(1.7f, 0.7f, 0.85f), stone, true);
        Box(root, "AltarTop", new Vector3(0f, top - 0.05f, 2f), new Vector3(2.1f, 0.1f, 1.15f), stone, true);
        Box(root, "Cloth", new Vector3(0f, top + 0.004f, 2f), new Vector3(0.95f, 0.012f, 1.17f), cloth, false);
        Box(root, "ClothFront", new Vector3(0f, top - 0.3f, 2.585f), new Vector3(0.95f, 0.6f, 0.012f), cloth, false);
        Box(root, "ClothHem", new Vector3(0f, top - 0.58f, 2.59f), new Vector3(0.95f, 0.05f, 0.016f), gold, false);
        if (AgainstWall)
        {
            // Retablo: tres paños de piedra, el del centro más alto, con un sol de oro.
            Box(root, "Retable", new Vector3(0f, 2f, 0.16f), new Vector3(2.4f, 3.2f, 0.3f), dark, true);
            foreach (float x in new[] { -1.75f, 1.75f })
            {
                Box(root, "RetableSide", new Vector3(x, 1.6f, 0.13f), new Vector3(1.1f, 2.4f, 0.24f), stone, true);
                Box(root, "RetableCap", new Vector3(x, 2.85f, 0.15f), new Vector3(1.24f, 0.12f, 0.32f), dark, false);
            }
            Box(root, "RetableTop", new Vector3(0f, 3.66f, 0.18f), new Vector3(2.65f, 0.14f, 0.4f), stone, false);
            var sun = Shape(root, PrimitiveType.Cylinder, new Vector3(0f, 2.75f, 0.33f), new Vector3(0.75f, 0.02f, 0.75f), gold);
            sun.localRotation = Quaternion.Euler(90f, 0f, 0f);
            for (int i = 0; i < 12; i++)
            {
                var ray = Box(root, "Ray", Vector3.zero, new Vector3(0.05f, i % 2 == 0 ? 0.3f : 0.18f, 0.02f), gold, false);
                ray.localRotation = Quaternion.Euler(0f, 0f, i * 30f);
                ray.localPosition = new Vector3(0f, 2.75f, 0.33f) + ray.localRotation * Vector3.up * 0.55f;
            }
        }
        AltarTop = root.TransformPoint(new Vector3(0f, top + 0.01f, 2f));
        Approach = root.TransformPoint(new Vector3(0f, 0.4f, 3.5f));

        var torches = b.GetComponent<TorchPlacer>();
        if (torches != null && torches.brazierPrefab != null)
            foreach (float x in new[] { -4.1f, 4.1f })
            {
                var br = Instantiate(torches.brazierPrefab, root.TransformPoint(new Vector3(x, 0f, 3f)), Facing, area.inst.transform);
                br.name = "Brazier_Altar" + (x < 0f ? "L" : "R");
                br.SetBurning(true, true);
            }
        Physics.SyncTransforms();
    }

    void Reserve(MapBuilder b)
    {
        if (Room < 0 || !Application.isPlaying) return;
        _reserve = new GameObject("TreasureReserve");
        _reserve.transform.SetPositionAndRotation(_center + Vector3.up * 1.9f, Facing);
        _reserve.transform.SetParent(b.MapRoot, true);
        _reserve.AddComponent<BoxCollider>().size = new Vector3(9.6f, 3.4f, 5.6f);
        Physics.SyncTransforms();
    }

    /// <summary>Ya está todo colocado: fuera la reserva (la llama <see cref="DungeonEvents"/>, el último en poner cosas).</summary>
    public void Release()
    {
        if (_reserve == null) return;
        DestroyImmediate(_reserve);
        _reserve = null;
        Physics.SyncTransforms();
    }

    void Update() => Release();   // por si DungeonEvents no está

    static Transform Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, bool solid)
    {
        var t = Shape(parent, PrimitiveType.Cube, pos, size, mat, solid);
        t.name = name;
        return t;
    }

    static Transform Shape(Transform parent, PrimitiveType type, Vector3 pos, Vector3 size, Material mat, bool solid = false)
    {
        var go = GameObject.CreatePrimitive(type);
        if (!solid) DestroyImmediate(go.GetComponent<Collider>());   // ya: el NavMesh se hace en este mismo fotograma
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        if (mat != null) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go.transform;
    }
}
