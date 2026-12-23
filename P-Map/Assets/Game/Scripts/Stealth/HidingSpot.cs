using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Sitio donde esconderse (2026-12-22): debajo de una mesa o un escritorio, o dentro de un armario. No hace invisible: marca
/// la zona; lo que tapa de verdad lo dicen los rayos de <see cref="MonsterAI"/> contra el mueble. Los monstruos pueden venir a mirarlo.
/// </summary>
public class HidingSpot : MonoBehaviour
{
    public static readonly List<HidingSpot> All = new List<HidingSpot>();

    public string label = "mesa";
    [Tooltip("Zona donde se está dentro (local).")]
    public Bounds zone;
    [Tooltip("Lo que se sigue viendo por los huecos (mantas, patas): multiplica la detección.")]
    [Range(0f, 1f)] public float concealment = 0.7f;
    [Tooltip("Vale también de pie (armario).")]
    public bool anyStance;
    public Closet closet;

    /// <summary>¿Tapa ahora? (volcado o con las puertas abiertas, no).</summary>
    public bool Covers => transform.up.y > 0.8f && (closet == null || !closet.IsOpen);

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public static HidingSpot Add(GameObject go, string label, Bounds zone, float concealment, Vector3 size)
    {
        var s = go.AddComponent<HidingSpot>();
        s.label = label;
        s.zone = zone;
        s.concealment = concealment;
        // Los monstruos lo rodean. Recorta el NavMesh, como los demás obstáculos: sin recortar, la ruta pasaba por dentro y se
        // quedaban empujando contra el mueble para siempre (playtest 7).
        var o = go.AddComponent<NavMeshObstacle>();
        o.shape = NavMeshObstacleShape.Box;
        o.center = Vector3.up * size.y * 0.5f;
        o.size = size;
        o.carving = true;
        return s;
    }

    public bool Contains(Vector3 p) => transform.up.y > 0.8f && zone.Contains(transform.InverseTransformPoint(p));

    public static HidingSpot At(Vector3 p)
    {
        foreach (var s in All) if (s != null && s.Contains(p)) return s;
        return null;
    }

    /// <summary>Desde dónde se mira dentro: el lado accesible más cercano a 'from'.</summary>
    public bool Approach(Vector3 from, out Vector3 best)
    {
        best = default;
        float bd = float.MaxValue;
        var path = new NavMeshPath();
        for (int i = 0; i < 4; i++)
        {
            var dir = i == 0 ? Vector3.forward : i == 1 ? Vector3.right : i == 2 ? Vector3.left : Vector3.back;
            float ext = i == 0 || i == 3 ? zone.extents.z : zone.extents.x;
            var p = transform.TransformPoint(new Vector3(zone.center.x, 0f, zone.center.z) + dir * (ext + 0.9f));
            if (!NavMesh.SamplePosition(p, out var hit, 0.5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - transform.position.y) > 1f) continue;
            float d = (hit.position - from).sqrMagnitude + (closet != null && i != 0 ? 1000f : 0f);   // al armario, por las puertas
            if (d >= bd || !NavMesh.CalculatePath(from, hit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            bd = d;
            best = hit.position;
        }
        return bd < float.MaxValue;
    }

    /// <summary>Alguien mira dentro: el armario se abre.</summary>
    public void Reveal() { if (closet != null) closet.Open(true); }
}

/// <summary>
/// El lado de esconderse de un armario (2026-12-23, el usuario: "los armarios con la única función de esconderse no me gustan: deberían
/// tener items y de paso poder esconderte"). Quien responde a la F es su <see cref="SearchSpot"/>: abrir, coger lo que haya y, abierto,
/// meterse. Dentro, F abre o cierra. Se ve algo entre las tablas. Es de madera: con la antorcha encendida dentro acaba ardiendo.
/// </summary>
public class Closet : MonoBehaviour
{
    public Transform[] doors = new Transform[0];
    public float angle = 108f;
    [Tooltip("Dónde se queda quien se mete (local).")]
    public Vector3 inside = new Vector3(0f, 0.13f, 0.01f);
    public bool IsOpen { get; private set; }

    HidingSpot _spot;
    Collider[] _leaves = new Collider[0];
    FirstPersonController _guest;
    float _t;

    void Awake()
    {
        _spot = GetComponent<HidingSpot>();
        var list = new List<Collider>();
        foreach (var d in doors) if (d != null) list.AddRange(d.GetComponentsInChildren<Collider>());
        _leaves = list.ToArray();
    }

    bool Occupied => _guest != null && !_guest.IsDead && _spot.Contains(_guest.transform.position + Vector3.up * 0.3f);
    /// <summary>¿Está él dentro?</summary>
    public bool Holds(Interactor who) => Occupied && _guest.transform == who.Owner;
    public bool Free(Interactor who) => !Occupied || Holds(who);

    public void Enter(Interactor who)
    {
        var fpc = who.Owner.GetComponent<FirstPersonController>();
        if (fpc == null || !Free(who)) return;
        _guest = fpc;
        fpc.Teleport(transform.TransformPoint(inside));
        fpc.transform.rotation = Quaternion.LookRotation(RoomArea.Flat(transform.forward));
        Shut();
    }

    public void Shut()
    {
        IsOpen = false;
        _t = Mathf.Min(_t, 0.6f);   // se ven cerrarse
        foreach (var c in _leaves) if (c != null) c.enabled = true;
        Sound(0.25f);
    }

    public void Open(bool loud)
    {
        if (IsOpen) return;
        IsOpen = true;
        foreach (var c in _leaves) if (c != null) c.enabled = false;   // abiertas no chocan: taparían la mira
        Sound(loud ? 0.7f : 0.3f);
    }

    void Sound(float noise)
    {
        SoundFX.Play(SoundFX.StoneClick, transform.position + Vector3.up, 0.3f + noise * 0.5f, 0.7f, 14f);
        Noise.Emit(transform.position, noise, NoiseKind.Other, gameObject);
    }

    void Update()
    {
        float want = IsOpen ? 1f : 0f;
        if (Mathf.Approximately(_t, want)) return;
        _t = Mathf.MoveTowards(_t, want, Time.deltaTime / 0.35f);
        float k = 1f - (1f - _t) * (1f - _t);
        for (int i = 0; i < doors.Length; i++) if (doors[i] != null) doors[i].localRotation = Quaternion.Euler(0f, (i == 0 ? -angle : angle) * k, 0f);
    }
}
