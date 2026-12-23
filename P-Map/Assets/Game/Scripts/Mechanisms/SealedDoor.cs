using System;
using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Puerta de una sala sellada (2026-12-22; documento: "zonas secretas", "herramientas para cerraduras"):
/// - <see cref="Mode.Key"/>: puerta de hierro con cerradura. Se abre con la llave (<see cref="KeyItem"/>), escondida en un mueble.
/// - <see cref="Mode.Secret"/>: pared falsa que tapa el hueco. Pistas: sobresale un poco, cae polvo de su borde y suena hueca si
///   la golpeas o le aprietas la antorcha (<see cref="Tap"/>). Se abre con una piedra suelta que hay al lado (<see cref="HiddenStone"/>).
/// Las dos se rompen con una explosión (un barril) o si el Brutus carga contra ellas.
/// </summary>
public class SealedDoor : MonoBehaviour, IInteractable, IInteractHint
{
    public enum Mode { Key, Secret }

    /// <summary>Se ha abierto una sala sellada (cómo).</summary>
    public static event Action<SealedDoor, string> Opened;
    public static readonly List<SealedDoor> All = new List<SealedDoor>();

    public Mode mode;
    public int module;
    public bool IsOpen { get; private set; }
    /// <summary>Hueco que tapa (en mundo).</summary>
    public Vector3 DoorPos { get; private set; }
    /// <summary>Las demás puertas de su sala: se abren a la vez.</summary>
    public List<SealedDoor> Group;

    Transform _slab;
    Health _health;
    Vector3 _outward;
    float _t = -1f, _nextDust, _nextKnock;
    Vector2 _size;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public static SealedDoor Create(Vector3 doorPos, Vector3 outward, Mode mode, int module, Material mat, Material iron, Transform parent)
    {
        bool secret = mode == Mode.Secret;
        float w = DoorSize.Width + (secret ? 0.46f : 0.02f), h = DoorSize.Height + (secret ? 0.25f : 0f), d = secret ? 0.56f : 0.16f;
        var go = new GameObject(secret ? "FalseWall" : "LockedDoor");
        go.transform.SetParent(parent, true);
        // El pivote arriba: al abrirse se recoge hacia el dintel.
        go.transform.SetPositionAndRotation(doorPos + Vector3.up * h, Quaternion.LookRotation(outward));
        var s = go.AddComponent<SealedDoor>();
        s.mode = mode;
        s.module = module;
        s.DoorPos = doorPos;
        s._outward = outward;
        s._size = new Vector2(w, h);
        var slab = new GameObject("Slab");
        slab.transform.SetParent(go.transform, false);
        slab.transform.localPosition = new Vector3(0f, -h * 0.5f, 0f);
        slab.AddComponent<MeshFilter>().sharedMesh = MeterBox(new Vector3(w, h, d));
        slab.AddComponent<MeshRenderer>().sharedMaterial = mat;
        slab.AddComponent<BoxCollider>().size = new Vector3(w, h, d);
        s._slab = go.transform;
        if (!secret)
        {
            foreach (float y in new[] { 0.45f, 1.6f, 2.75f })
                Prims.Part(go.transform, PrimitiveType.Cube, new Vector3(0f, y - h, 0f), new Vector3(w - 0.04f, 0.14f, d + 0.05f), iron, false, default, false);
            // Cerradura a los dos lados.
            var brass = RoomArea.Tint(iron, new Color(0.75f, 0.58f, 0.25f), 0.25f);
            foreach (float z in new[] { -1f, 1f })
                Prims.Part(go.transform, PrimitiveType.Cube, new Vector3(0.75f, 1.15f - h, z * (d * 0.5f + 0.02f)), new Vector3(0.24f, 0.34f, 0.05f), brass, false, default, false);
        }
        var ob = go.AddComponent<NavMeshObstacle>();
        ob.shape = NavMeshObstacleShape.Box;
        ob.center = new Vector3(0f, -h * 0.5f, 0f);
        ob.size = new Vector3(w, h, 0.6f);
        ob.carving = true;
        s._health = go.AddComponent<Health>();
        s._health.max = 25f;
        s._health.modifyIncoming = s.Filter;
        s._health.Died += (_, info) => s.Smash(info.source != null ? "una explosión de " + Prims.Who(info.source) : "una explosión");
        return s;
    }

    /// <summary>Solo la rompe una explosión. Un espadazo en la pared falsa suena hueco: es una pista.</summary>
    DamageInfo Filter(DamageInfo d)
    {
        if (d.type == DamageType.Explosion) return d;
        if (!IsOpen && Time.time >= _nextKnock)
        {
            _nextKnock = Time.time + 0.2f;
            SoundFX.Play(SoundFX.Slam, d.point, 0.6f, mode == Mode.Secret ? 0.55f : 1.6f, 20f);
            if (mode == Mode.Secret) for (int i = 0; i < 6; i++) Dust();
        }
        d.amount = 0f;
        return d;
    }

    /// <summary>La rozan con la antorcha: si es la pared falsa, suena hueco y cae polvo.</summary>
    public void Tap(Vector3 at)
    {
        if (IsOpen || mode != Mode.Secret || Time.time < _nextKnock) return;
        _nextKnock = Time.time + 1.2f;
        SoundFX.Play(SoundFX.Slam, at, 0.3f, 0.6f, 12f);
        for (int i = 0; i < 4; i++) Dust();
    }

    void Dust()
    {
        float side = UnityEngine.Random.value < 0.5f ? -1f : 1f, face = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        var p = DoorPos + transform.right * side * _size.x * 0.5f + _outward * face * 0.3f + Vector3.up * UnityEngine.Random.Range(0.6f, _size.y);
        Motes.Emit(p, Vector3.down * 0.2f + UnityEngine.Random.insideUnitSphere * 0.15f, 1.4f, UnityEngine.Random.Range(0.012f, 0.03f), Motes.dustMaterial, 0.8f);
    }

    public string GetPrompt(Interactor who) => mode == Mode.Key && KeyItem.Held > 0 ? "Abrir con la llave" : null;
    public bool CanInteract(Interactor who) => mode == Mode.Key && !IsOpen && KeyItem.Held > 0;
    public void Interact(Interactor who)
    {
        if (!CanInteract(who)) return;
        KeyItem.Held--;
        SoundFX.Play(SoundFX.StoneClick, DoorPos + Vector3.up * 1.2f, 0.9f, 1.8f, 15f);
        OpenAll("la llave");
    }
    public string GetHint(Interactor who) => mode == Mode.Key && !IsOpen ? "Cerrada con llave. ¿Estará en algún mueble?" : null;

    public void OpenAll(string how)
    {
        if (IsOpen) return;
        Opened?.Invoke(this, how);
        foreach (var d in Group != null ? Group : new List<SealedDoor> { this }) if (d != null) d.Slide();
    }

    void Slide()
    {
        if (IsOpen) return;
        IsOpen = true;
        _t = 0f;
        SoundFX.Play(SoundFX.Grind, DoorPos + Vector3.up * 1.5f, 0.8f, 1f, 30f);
        Noise.Emit(DoorPos, 0.8f, NoiseKind.Other, gameObject);
        GetComponent<NavMeshObstacle>().enabled = false;
        Reveal();
    }

    /// <summary>Rota en pedazos (explosión o carga del Brutus).</summary>
    public void Smash(string how)
    {
        if (IsOpen) return;
        Opened?.Invoke(this, how);
        IsOpen = true;
        Reveal();
        var mat = GetComponentInChildren<MeshRenderer>().sharedMaterial;
        for (int i = 0; i < 12; i++)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = "SealedChunk";
            c.transform.SetParent(transform.parent, true);
            c.transform.SetPositionAndRotation(DoorPos + transform.right * UnityEngine.Random.Range(-1f, 1f) + Vector3.up * UnityEngine.Random.Range(0.3f, 2.8f), UnityEngine.Random.rotation);
            c.transform.localScale = new Vector3(UnityEngine.Random.Range(0.2f, 0.5f), UnityEngine.Random.Range(0.2f, 0.45f), UnityEngine.Random.Range(0.12f, 0.25f));
            c.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var rb = c.AddComponent<Rigidbody>();
            rb.mass = 4f;
            rb.linearVelocity = UnityEngine.Random.insideUnitSphere * 3f + Vector3.up;
            var fd = c.AddComponent<FragileDebris>();
            fd.lifetime = 7f + UnityEngine.Random.value * 4f;
            fd.IgnorePlayers();
        }
        for (int i = 0; i < 20; i++) Dust();
        SoundFX.Play(SoundFX.Slam, DoorPos + Vector3.up * 1.5f, 1f, 0.6f, 40f);
        Noise.Emit(DoorPos, 2f, NoiseKind.Impact, gameObject);
        foreach (var d in Group != null ? Group : new List<SealedDoor>()) if (d != null && d != this) d.Slide();   // con una rota, las demás se sueltan
        Destroy(gameObject);
    }

    void Reveal()
    {
        var map = FindAnyObjectByType<DungeonMap>();
        if (map == null) return;
        map.HiddenDoors.RemoveAll(h => (h - DoorPos).sqrMagnitude < 0.5f);
        map.Repaint();
    }

    void Update()
    {
        if (_t >= 0f)
        {
            _t += Time.deltaTime / 1.6f;
            _slab.localScale = new Vector3(1f, Mathf.Max(0.001f, 1f - _t), 1f);
            if (UnityEngine.Random.value < 0.4f) Dust();
            if (_t >= 1f) Destroy(gameObject);
            return;
        }
        if (mode != Mode.Secret || Time.time < _nextDust) return;
        _nextDust = Time.time + 0.9f;
        var p = DungeonEvents.Player;
        if (p != null && (p.position - DoorPos).sqrMagnitude < 81f) Dust();
    }

    /// <summary>Caja con las UV en metros (como las paredes): la textura no se estira.</summary>
    static Mesh MeterBox(Vector3 s)
    {
        var v = new List<Vector3>();
        var n = new List<Vector3>();
        var uv = new List<Vector2>();
        var tri = new List<int>();
        void Face(Vector3 normal, Vector3 right, Vector3 up, float w, float h, float d)
        {
            int i = v.Count;
            foreach (var (x, y) in new[] { (-1f, -1f), (-1f, 1f), (1f, 1f), (1f, -1f) })
            {
                v.Add(normal * d * 0.5f + right * x * w * 0.5f + up * y * h * 0.5f);
                n.Add(normal);
                uv.Add(new Vector2(x * w * 0.5f, (y + 1f) * h * 0.5f));
            }
            tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        Face(Vector3.back, Vector3.right, Vector3.up, s.x, s.y, s.z);
        Face(Vector3.forward, Vector3.left, Vector3.up, s.x, s.y, s.z);
        Face(Vector3.right, Vector3.forward, Vector3.up, s.z, s.y, s.x);
        Face(Vector3.left, Vector3.back, Vector3.up, s.z, s.y, s.x);
        Face(Vector3.up, Vector3.right, Vector3.forward, s.x, s.z, s.y);
        Face(Vector3.down, Vector3.right, Vector3.back, s.x, s.z, s.y);
        var m = new Mesh { name = "SealedBox" };
        m.SetVertices(v);
        m.SetNormals(n);
        m.SetUVs(0, uv);
        m.SetTriangles(tri, 0);
        m.RecalculateTangents();
        m.RecalculateBounds();
        return m;
    }
}

/// <summary>Piedra suelta junto a una pared falsa: F la hunde y la abre.</summary>
public class HiddenStone : MonoBehaviour, IInteractable
{
    SealedDoor _door;
    bool _pressed;

    public static HiddenStone Create(Vector3 at, Vector3 normal, SealedDoor door, Transform parent, Material mat, Material dark)
    {
        var go = new GameObject("HiddenStone");
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(normal));
        TrapButton.Frame(go.transform, Prims.Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 0f, 0.015f), new Vector3(0.26f, 0.2f, 0.05f), mat, true), dark);
        var s = go.AddComponent<HiddenStone>();
        s._door = door;
        return s;
    }

    public string GetPrompt(Interactor who) => CanInteract(who) ? "¿Una piedra suelta? Empujar" : null;
    public bool CanInteract(Interactor who) => !_pressed && _door != null && !_door.IsOpen;
    public void Interact(Interactor who)
    {
        if (!CanInteract(who)) return;
        _pressed = true;
        transform.position -= transform.forward * 0.025f;
        SoundFX.Play(SoundFX.StoneClick, transform.position, 0.8f);
        _door.OpenAll("la piedra suelta");
    }
}

/// <summary>Llave de hierro (2026-12-22): sale dentro de un mueble; no ocupa sitio en la bolsa. Abre una puerta <see cref="SealedDoor"/>.</summary>
public class KeyItem : MonoBehaviour, IPickup
{
    /// <summary>Llaves que lleva el equipo (se ponen a 0 en cada mapa).</summary>
    public static int Held;
    public static event Action Taken;

    public static GameObject Template(Transform holder, Material brass)
    {
        var go = new GameObject("Key");
        go.transform.SetParent(holder, false);
        void Part(Vector3 p, Vector3 s)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyImmediate(c.GetComponent<Collider>());   // la copia puede hacerse en este mismo fotograma
            c.transform.SetParent(go.transform, false);
            c.transform.localPosition = p;
            c.transform.localScale = s;
            c.GetComponent<MeshRenderer>().sharedMaterial = brass;
        }
        Part(new Vector3(0f, 0.02f, 0f), new Vector3(0.22f, 0.03f, 0.035f));
        foreach (float z in new[] { -0.05f, 0.05f }) Part(new Vector3(-0.15f, 0.02f, z), new Vector3(0.12f, 0.03f, 0.03f));
        foreach (float x in new[] { -0.2f, -0.1f }) Part(new Vector3(x, 0.02f, 0f), new Vector3(0.03f, 0.03f, 0.12f));
        Part(new Vector3(0.09f, 0.02f, 0.04f), new Vector3(0.03f, 0.03f, 0.06f));
        Part(new Vector3(0.05f, 0.02f, 0.035f), new Vector3(0.03f, 0.03f, 0.05f));
        go.AddComponent<BoxCollider>().size = new Vector3(0.36f, 0.05f, 0.16f);
        go.GetComponent<BoxCollider>().center = new Vector3(-0.03f, 0.025f, 0f);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.3f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        var l = new GameObject("Glint").AddComponent<Light>();
        l.transform.SetParent(go.transform, false);
        l.transform.localPosition = Vector3.up * 0.15f;
        l.type = LightType.Point; l.color = new Color(1f, 0.85f, 0.45f); l.range = 1.2f; l.intensity = 0.7f; l.shadows = LightShadows.None;
        go.AddComponent<KeyItem>();
        return go;
    }

    public string GetPrompt(Interactor who) => "Coger la llave";
    public bool CanInteract(Interactor who) => true;
    public void Interact(Interactor who)
    {
        Held++;
        Taken?.Invoke();
        SoundFX.Play(SoundFX.Chime, transform.position, 0.5f, 1.6f, 12f);
        gameObject.SetActive(false);
        Destroy(gameObject);
    }
}
