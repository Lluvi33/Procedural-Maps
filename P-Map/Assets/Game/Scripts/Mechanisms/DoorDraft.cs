using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Corriente de aire al abrir una puerta (2026-12-23, el usuario: "lo imaginaba más al abrir una puerta que pueda haber corriente de aire, no
/// tanto una salida de aire en la pared, y que dure 1 segundo, como una ráfaga breve"). Algunas puertas batientes separan aire a distinta
/// presión: al abrirlas, el aire pasa de golpe por el hueco durante <see cref="blow"/> s y se acabó.
/// - Siempre en el mismo sentido (<see cref="Dir"/>), de la semilla. Se nota antes de abrir: silba y por debajo de la puerta sale polvo
///   hacia el lado al que va a soplar.
/// - Apaga los fuegos en los que choca (<see cref="Airflow"/>): de espaldas, o apartado del hueco, tu antorcha aguanta.
/// - Con la puerta cerrada un rato (<see cref="rearm"/> s) vuelve a acumularse. Da igual quién la abra: tú, un monstruo o una explosión.
/// </summary>
[RequireComponent(typeof(SwingDoor))]
public class DoorDraft : MonoBehaviour
{
    public static readonly List<DoorDraft> All = new List<DoorDraft>();
    /// <summary>Al acabar cada ráfaga (registro): si le ha dado al jugador y si le ha apagado la antorcha.</summary>
    public static event System.Action<bool, bool> Finished;

    [Tooltip("Lo que dura la ráfaga (s).")]
    public float blow = 1f;
    [Tooltip("Hasta dónde llega pasada la puerta (m).")]
    public float reach = 6f;
    [Tooltip("Segundos de aire directo hasta que una llama se apaga: da tiempo justo a volverse.")]
    public float douseTime = 0.35f;
    [Tooltip("Grados de apertura a los que entra el aire.")]
    public float openAt = 40f;
    [Tooltip("Segundos cerrada para que vuelva a haber corriente.")]
    public float rearm = 6f;
    [Tooltip("Segundos abierta, sin nadie cerca, hasta que la corriente la cierra sola (playtest 11: los monstruos las dejaban abiertas y ya no soplaban).")]
    public float swingBack = 4f;
    float _alone;

    /// <summary>Hacia dónde sopla (horizontal, a través del hueco).</summary>
    public Vector3 Dir { get; private set; }
    /// <summary>Cerrada y con aire acumulado.</summary>
    public bool Ready { get; private set; } = true;
    public bool Blowing => _t >= 0f;

    SwingDoor _door;
    float _t = -1f, _shut;
    readonly Dictionary<Flammable, float> _air = new Dictionary<Flammable, float>();
    readonly HashSet<Object> _pushed = new HashSet<Object>();
    static readonly Collider[] Overlap = new Collider[48];
    AudioSource _whistle;
    HandTorch _hand;
    TorchLighting _light;
    float _emberAir;
    bool _hitPlayer, _tookTorch;
    int _doused;

    public static DoorDraft Create(SwingDoor door, bool forward)
    {
        var d = door.gameObject.AddComponent<DoorDraft>();
        d.Dir = RoomArea.Flat(door.transform.forward).normalized * (forward ? 1f : -1f);
        return d;
    }

    void Awake() => _door = GetComponent<SwingDoor>();
    void OnEnable() => All.Add(this);
    void OnDisable() { All.Remove(this); Steady(); }

    void Start()
    {
        _whistle = SoundFX.Loop(SoundFX.Wind, transform, new Vector3(0f, 0.3f, 0f), 0f, 9f);
        if (_whistle != null) _whistle.pitch = 1.8f;
    }

    float Half => ProcGen.DoorSize.Width * 0.5f;
    /// <summary>También corre un poco antes del hueco, por donde entra: cruzar andando no te libra.</summary>
    const float Intake = 1.8f;

    /// <summary>¿En el chorro? Sale del hueco y se abre un poco con la distancia.</summary>
    bool InJet(Vector3 p, out float along)
    {
        var d = p - transform.position;
        along = Vector3.Dot(d, Dir);
        if (along < -Intake || along > reach || d.y < -0.3f || d.y > ProcGen.DoorSize.Height) return false;
        return Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, Dir))) < Half + Mathf.Max(0f, along) * 0.12f;
    }

    /// <summary>Parte del aire que da en esa llama (0 = tapada o fuera).</summary>
    float AirOn(Flammable f)
    {
        var p = f.FirePosition;
        if (!InJet(p, out float along)) return 0f;
        // Desde el hueco, a la altura de la llama: que no haya una pared en medio.
        var mouth = new Vector3(transform.position.x, p.y, transform.position.z);
        if (along > 0.3f && !Airflow.Reaches(mouth + Dir * 0.15f, p, f)) return 0f;
        float air = Airflow.Exposure(p, Dir, along + Intake + 0.7f, f);
        return air > Airflow.Safe ? air : 0f;
    }

    /// <summary>Sopla ya (también F3).</summary>
    public void Blow()
    {
        if (Blowing) return;
        Ready = false;
        _shut = 0f;
        _t = 0f;
        _air.Clear();
        _pushed.Clear();
        _emberAir = 0f;
        _hitPlayer = _tookTorch = false;
        _doused = 0;
        SoundFX.Play(SoundFX.Wind, transform.position + Vector3.up * 1.3f, 0.9f, 1.35f, 25f);
    }

    void Update()
    {
        if (_door == null) return;
        float angle = Mathf.Abs(_door.Angle);
        if (!Blowing)
        {
            if (Ready && angle >= openAt) Blow();
            else if (!Ready) SwingBack(angle);
            if (!Ready) { _shut = angle < 2f ? _shut + Time.deltaTime : 0f; if (_shut >= rearm) Ready = true; }
        }
        var player = DungeonEvents.Player;
        bool near = player != null && (player.position - transform.position).sqrMagnitude < 81f;
        if (_whistle != null) _whistle.volume = Mathf.MoveTowards(_whistle.volume, Ready && near && !Blowing ? 0.14f : 0f, Time.deltaTime * 0.4f);
        if (Blowing) { Gust(player); return; }
        // Aviso: polvo por debajo de la puerta, hacia donde va a soplar.
        if (!Ready || !near || Random.value > 14f * Time.deltaTime) return;
        var side = Vector3.Cross(Vector3.up, Dir) * Random.Range(-Half, Half) * 0.85f;
        Motes.Emit(transform.position + side + Dir * 0.1f + Vector3.up * 0.05f, Dir * Random.Range(0.8f, 1.6f) + Vector3.up * 0.15f, 0.9f, 0.022f, Motes.dustMaterial);
    }

    void SwingBack(float angle)
    {
        bool near = angle < 2f || (DungeonEvents.Player != null && (DungeonEvents.Player.position - transform.position).sqrMagnitude < 16f);
        if (!near) foreach (var m in MonsterAI.All) if (m != null && (m.transform.position - transform.position).sqrMagnitude < 12f) { near = true; break; }
        _alone = near ? 0f : _alone + Time.deltaTime;
        if (_alone < swingBack) return;
        _alone = 0f;
        _door.SetTarget(0f, 140f);
    }

    void Gust(Transform player)
    {
        float dt = Time.deltaTime;
        _t += dt;
        // Se ve pasar: polvo por todo el hueco.
        for (int i = 0; i < 2; i++)
        {
            var o = Vector3.Cross(Vector3.up, Dir) * Random.Range(-Half, Half) * 0.9f + Vector3.up * Random.Range(0.1f, 2.6f);
            Motes.Emit(transform.position + o, Dir * Random.Range(7f, 11f) + Random.insideUnitSphere * 0.5f, 0.55f, Random.Range(0.02f, 0.04f), Motes.dustMaterial);
        }
        for (int i = Flammable.All.Count - 1; i >= 0; i--)
        {
            if (i >= Flammable.All.Count) continue;
            var f = Flammable.All[i];
            if (f == null || !f.IsBurning || f.contactSpace != null) continue;   // un mueble ardiendo no se apaga de un soplo
            float air = AirOn(f);
            if (air <= 0f) continue;
            _air.TryGetValue(f, out float a);
            _air[f] = a += air * dt / douseTime;
            if (Random.value < 25f * dt) Motes.Sparks(f.FirePosition, 1, Dir * 3f);
            if (a < 1f) continue;
            var torch = f.GetComponent<TorchItem>();
            if (torch != null && torch.Holder != null && torch.Holder.GetComponentInParent<FirstPersonController>() != null) _tookTorch = true;
            f.SetBurning(false);
            Motes.Sparks(f.FirePosition, 7, Dir * 3.5f);
            _doused++;
        }
        HeldTorch(player, dt);
        Shove();
        if (_t < blow) return;
        _t = -1f;
        Steady();
        PlaytestLog.Write("VIENTO", $"Corriente al abrir {name}: {_doused} fuego(s) apagado(s). Jugador: " +
                                    $"{(!_hitPlayer ? "no le da" : _tookTorch ? "le da y le apaga la antorcha" : "le da, pero no le apaga la antorcha")}.");
        Finished?.Invoke(_hitPlayer, _tookTorch);
    }

    /// <summary>La brasa (llama tapada) también se apaga si le da el aire; y la luz tiembla mientras tanto.</summary>
    void HeldTorch(Transform player, float dt)
    {
        if (player == null) return;
        if (_hand == null || !_hand.transform.IsChildOf(player))
        {
            _hand = player.GetComponentInChildren<HandTorch>(true);
            _light = player.GetComponentInChildren<TorchLighting>(true);
        }
        float k = 0f;
        if (_hand != null && _hand.IsHolding)
        {
            var fire = _hand.Current.Fire;
            if (_hand.Ember && !fire.IsBurning)
            {
                float air = AirOn(fire);
                _emberAir += air * dt / douseTime;
                if (_emberAir >= 1f) { _tookTorch |= _hand.PutOut(); _emberAir = 0f; }
                k = air > 0f ? _emberAir : 0f;
            }
            else if (fire.IsBurning && AirOn(fire) > 0f) _air.TryGetValue(fire, out k);
        }
        if (_light != null) _light.airMultiplier = k > 0f ? Mathf.Lerp(1f, 0.3f, k) * Random.Range(0.6f, 1.1f) : 1f;
    }

    void Steady() { if (_light != null) _light.airMultiplier = 1f; }

    /// <summary>Empuja una vez lo ligero suelto y, un poco, a quien pille.</summary>
    void Shove()
    {
        var center = transform.position + Dir * reach * 0.4f + Vector3.up * 1.3f;
        int n = Physics.OverlapBoxNonAlloc(center, new Vector3(Half, 1.3f, reach * 0.4f), Overlap, Quaternion.LookRotation(Dir), ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            var fpc = c.GetComponentInParent<FirstPersonController>();
            if (fpc != null)
            {
                if (!_pushed.Add(fpc)) continue;
                fpc.Push(Dir * 1.2f);
                fpc.Shake(0.1f);
                if (DungeonEvents.Player == fpc.transform) _hitPlayer = true;
                continue;
            }
            var rb = c.attachedRigidbody;
            if (rb == null || rb.isKinematic || rb.mass > 3f || !_pushed.Add(rb)) continue;
            var g = rb.GetComponent<Grabbable>();
            if (g != null && g.IsHeld) continue;
            rb.AddForce(Dir * (3f / Mathf.Max(0.5f, rb.mass)) + Vector3.up * 0.4f, ForceMode.VelocityChange);
        }
    }
}
