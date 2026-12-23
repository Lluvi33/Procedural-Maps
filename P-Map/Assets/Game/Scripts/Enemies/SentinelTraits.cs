using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sentinel ("Guardián", de la guía: "armadura que únicamente se mueve cuando nadie la observa"; 2026-12-16, variante del
/// golem en acero). Va con <see cref="MonsterAI"/>: si algún jugador la tiene en pantalla, sin pared en medio y a menos de
/// <see cref="observeRange"/> m (más allá la niebla la tapa), se congela en el sitio (ni piensa, ni anda, ni golpea; la
/// postura se queda a medias). Si nadie la mira, va muy deprisa. Mirarla a oscuras también cuenta: es solo "tenerla en la vista".
/// Basta con que se le vea cualquier parte del cuerpo en la pantalla, también en el borde (2026-12-23, el usuario: "mientras esté en el
/// campo de visión no se mueva, no solo si lo miras fijamente"). Mientras se la ve, ni el daño la suelta: la armadura solo deja pasar
/// <see cref="armor"/> de los golpes. Desde un escondite no se la para (playtest 7: se quedó 75 s plantada delante de la cama).
/// Estatua (2026-12-23, el usuario: "quiero que esté en una habitación quieto como si fuese una estatua, como si fuese una armadura
/// expuesta"): no ronda. Espera sobre una peana, de espaldas a una pared (<see cref="Post"/>), con el cuerpo de <see cref="SentinelBody"/>.
/// Despierta cuando la has visto y, estando a menos de <see cref="wakeRange"/> m, la dejas de ver un momento; o si le haces daño. Cuando te
/// pierde, vuelve a su peana y se queda otra vez quieta.
/// </summary>
[RequireComponent(typeof(MonsterAI))]
public class SentinelTraits : MonoBehaviour
{
    [Tooltip("Hasta dónde cuenta que la miras (m). Por defecto el final de la niebla.")]
    public float observeRange = 18f;
    [Tooltip("Parada, lo que le entra de un espadazo o un golpe (el fuego, el rayo y las explosiones, enteros).")]
    [Range(0f, 1f)] public float armor = 0.3f;

    [Header("Estatua")]
    [Tooltip("A menos de esta distancia (m) despierta en cuanto la dejas de ver, si ya la habías visto.")]
    public float wakeRange = 8f;
    [Tooltip("Lo mismo, si no te has fijado en ella.")]
    public float wakeUnseenRange = 3.5f;
    [Tooltip("Segundos sin verla hasta que se mueve.")]
    public float wakeDelay = 0.8f;
    [Tooltip("Velocidad (m/s) a la que vuelve a su peana.")]
    public float returnSpeed = 2.4f;

    /// <summary>Quieta en su peana, haciéndose pasar por una armadura.</summary>
    public bool Posed { get; private set; }

    MonsterAI _ai;
    SentinelBody _body;
    Transform _plinth;
    Vector3 _post;
    Quaternion _facing;
    bool _hasPost, _seen, _provoked, _returning;
    float _unseen, _calm, _nextGo, _returnStart;
    float _check;
    bool _observed;
    int _freezes;
    float _frozenTime;
    readonly List<Camera> _cams = new List<Camera>();
    float _camsAt = -10f;
    /// <summary>x: de -1 a 1, a lo ancho; y: altura (m).</summary>
    static readonly Vector2[] Body =
    {
        new Vector2(0f, 1.2f), new Vector2(0f, 1.75f), new Vector2(0f, 0.15f), new Vector2(0f, 0.7f), new Vector2(-1f, 1.3f), new Vector2(1f, 1.3f),
        new Vector2(-0.6f, 1.5f), new Vector2(0.6f, 1.5f), new Vector2(-0.8f, 0.9f), new Vector2(0.8f, 0.9f), new Vector2(-0.4f, 0.15f), new Vector2(0.4f, 0.15f),
    };
    static readonly RaycastHit[] Hits = new RaycastHit[16];

    public bool Observed => _observed;

    void Awake()
    {
        _ai = GetComponent<MonsterAI>();
        // Cuerpo propio: el golem y su animación, fuera.
        var rig = GetComponent<MonsterRig>();
        if (rig != null) rig.enabled = false;
        var anim = GetComponentInChildren<Animator>();
        if (anim != null) anim.enabled = false;
        _body = gameObject.AddComponent<SentinelBody>();
        if (TryGetComponent<CapsuleCollider>(out var col)) { col.radius = 0.3f; col.height = 1.85f; col.center = Vector3.up * 0.925f; }
        _ai.Agent.radius = 0.35f;
        var fog = FindAnyObjectByType<DistanceFog>();
        if (fog != null) observeRange = fog.fogEndDistance;
    }

    void Start()
    {
        if (_ai.Health != null) _ai.Health.modifyIncoming = Armor;
        if (!_hasPost) Post(transform.position, transform.rotation);   // sin sitio propio (F11): donde haya salido
    }

    /// <summary>Su sitio: una peana en 'pos', mirando hacia 'facing'. Se queda ahí quieta.</summary>
    public void Post(Vector3 pos, Quaternion facing)
    {
        _hasPost = true;
        _ai.Place(pos);
        _post = transform.position;
        _facing = facing;
        if (_plinth != null) Destroy(_plinth.gameObject);
        _plinth = new GameObject("SentinelPlinth").transform;
        _plinth.SetParent(transform.parent, false);
        _plinth.SetPositionAndRotation(_post, _facing);
        var stone = RoomArea.Tint(WallTorchStone(), new Color(0.3f, 0.28f, 0.26f));
        if (stone != null) stone.name = "M_Stone";
        float h = _body.lift;
        Prims.Part(_plinth, PrimitiveType.Cube, new Vector3(0f, h * 0.3f, 0f), new Vector3(0.86f, h * 0.6f, 0.86f), stone);
        Prims.Part(_plinth, PrimitiveType.Cube, new Vector3(0f, h * 0.8f, 0f), new Vector3(0.74f, h * 0.4f, 0.74f), stone);
        Pose();
    }

    Material WallTorchStone()
    {
        foreach (var r in GetComponentsInChildren<Renderer>(true)) if (r.name == "Body" && r.sharedMaterial != null) return r.sharedMaterial;
        return null;
    }

    void Pose()
    {
        transform.rotation = _facing;
        Posed = true;
        _returning = _seen = _provoked = false;
        _unseen = 0f;
        _ai.Steered = true;
        _ai.Frozen = true;
        _body.SetDisplay(true);
        _body.enabled = false;
    }

    void Wake(string why, Transform who)
    {
        bool posed = Posed;
        Posed = _returning = false;
        _calm = 0f;
        _ai.Steered = false;
        if (posed) _body.SetDisplay(false);
        SetFrozen(_observed);
        PlaytestLog.Write("MONSTRUO", $"¡{name.Replace("PG_", "")} {(posed ? "baja de su peana" : "se vuelve")}! {why}.");
        if (who != null) _ai.StartChase(who);
    }

    /// <summary>¿Hay motivo para moverse? Solo se llama mientras nadie la ve.</summary>
    bool WantsToWake(float dt, out string why, out Transform who)
    {
        who = null;
        why = null;
        float best = float.MaxValue;
        foreach (var cam in _cams)
        {
            if (cam == null) continue;
            var t = cam.transform.root;
            var hidden = PlayerVisibility.Of(t);
            if (hidden != null && hidden.State == PlayerVisibility.Stance.Hidden) continue;
            var d = t.position - transform.position;
            if (Mathf.Abs(d.y) > 2.5f || d.magnitude >= best) continue;
            bool near = d.magnitude < (_seen ? wakeRange : wakeUnseenRange) && Clear(cam.transform.position, _ai.Eye, t);
            if (!near && !(_provoked && d.magnitude < 20f)) continue;
            best = d.magnitude;
            who = t;
        }
        _unseen = who != null ? _unseen + dt : 0f;
        if (who == null || _unseen < wakeDelay) return false;
        why = _provoked ? "Le han hecho daño" : $"Jugador a {best:0.0} m sin mirarla";
        return true;
    }

    /// <summary>Sin nadie a quien perseguir, vuelve a su peana.</summary>
    void GoBack(float dt)
    {
        if (!_returning)
        {
            bool busy = _ai.Current != MonsterAI.State.Wander && _ai.Current != MonsterAI.State.GiveUp;
            _calm = busy ? 0f : _calm + dt;
            if (_calm < 1.5f) return;
            _returning = true;
            _returnStart = Time.time;
            _nextGo = 0f;
            _seen = true;
            _provoked = false;
            _unseen = 0f;
            _ai.ResumeWander("vuelve a su peana");
            _ai.Steered = true;
        }
        if (RoomArea.Flat(transform.position - _post).magnitude < 0.45f && Mathf.Abs(transform.position.y - _post.y) < 1f) { _ai.Place(_post); Pose(); return; }
        if (Time.time - _returnStart > 60f) { Post(transform.position, transform.rotation); return; }   // no llega: se queda donde está
        if (Time.time < _nextGo) return;
        _nextGo = Time.time + 2f;
        _ai.MoveTo(_post, returnSpeed);
    }


    DamageInfo Armor(DamageInfo d)
    {
        _provoked = true;
        if (!_observed) return d;
        if (d.type == DamageType.Slash || d.type == DamageType.Impact) d.amount *= armor;
        return d;
    }

    void Update()
    {
        if (!Application.isPlaying) return;
        if (_ai.Current == MonsterAI.State.Dead)
        {
            _ai.Frozen = false;
            if (Posed) { Posed = false; _body.SetDisplay(false); }
            _body.enabled = true;
            return;
        }
        // La han movido (F11): ese es ahora su sitio.
        if (Posed && RoomArea.Flat(transform.position - _post).magnitude > 1f) Post(transform.position, transform.rotation);
        float dt = Time.deltaTime;
        _check -= dt;
        if (_check <= 0f)
        {
            _check = 0.05f;
            bool o = IsObserved();
            if (o != _observed) SetFrozen(o);
        }
        if (_observed) { _seen = true; _unseen = 0f; if (!Posed) _frozenTime += dt; return; }
        if (Posed || _returning)
        {
            if (WantsToWake(dt, out var why, out var who)) { Wake(why, who); return; }
            if (Posed) return;
        }
        GoBack(dt);
    }

    void SetFrozen(bool frozen)
    {
        _observed = frozen;
        _ai.Frozen = frozen || Posed;
        _body.enabled = !frozen && !Posed;
        if (frozen && !Posed) _freezes++;
    }

    bool IsObserved()
    {
        if (Time.time - _camsAt > 1f)
        {
            _cams.Clear();
            foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
            {
                if (p.IsDead) continue;
                var c = p.GetComponentInChildren<Camera>();
                if (c != null) _cams.Add(c);
            }
            _camsAt = Time.time;
        }
        foreach (var cam in _cams)
        {
            if (cam == null) continue;
            var hidden = PlayerVisibility.Of(cam.transform.root);
            if (hidden != null && hidden.State == PlayerVisibility.Stance.Hidden) continue;   // desde un escondite no la para
            // Puntos por todo el cuerpo, de los pies a la cresta y de hombro a hombro (a lo ancho de como se la ve): basta con uno.
            var side = Vector3.Cross(Vector3.up, transform.position - cam.transform.position).normalized * (0.4f * transform.lossyScale.x);
            foreach (var q in Body)
            {
                var p = transform.position + side * q.x + Vector3.up * q.y;
                var v = cam.WorldToViewportPoint(p);
                if (v.z <= 0f || v.z > observeRange || v.x < 0f || v.x > 1f || v.y < 0f || v.y > 1f) continue;
                if (Clear(cam.transform.position, p, cam.transform.root)) return true;
            }
        }
        return false;
    }

    bool Clear(Vector3 from, Vector3 to, Transform viewer)
    {
        var d = to - from;
        int n = Physics.RaycastNonAlloc(from, d.normalized, Hits, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var t = Hits[i].collider.transform;
            if (t.IsChildOf(transform) || t.IsChildOf(viewer)) continue;
            var rb = Hits[i].collider.attachedRigidbody;
            if (rb != null && rb.TryGetComponent<Grabbable>(out var g) && g.IsHeld) continue;   // lo que llevas en brazos, tampoco
            if (rb != null && !rb.isKinematic && rb.mass < 20f) continue;   // lo pequeño suelto no tapa
            return false;
        }
        return true;
    }

    void OnDestroy()
    {
        if (Application.isPlaying && _freezes > 0)
            PlaytestLog.Write("MONSTRUO", $"{name.Replace("PG_", "")}: se ha quedado quieto {_freezes} veces ({_frozenTime:0} s en total) porque le mirabas.");
    }
}
