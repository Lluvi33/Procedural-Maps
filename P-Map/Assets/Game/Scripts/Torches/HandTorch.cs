using ProcGen;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// La mano que lleva la antorcha (hija de la cámara). Mueve el <see cref="TorchItem"/> que sujeta.
/// Desde 2026-12-23 va fija en la mano IZQUIERDA; pergaminos y pociones, en la derecha. Mantener clic izquierdo la aprieta contra lo que
/// miras (pintar, quemar, espantar a un monstruo: <see cref="TorchMarker"/>). Q lanzarla, G soltarla, R taparla. Mientras prende un
/// pergamino (<see cref="SpellBar.Burning"/>) no hace otra cosa.
/// Brasa (<see cref="Ember"/>): agachado, tumbado, dentro de un armario o con R, la llama se tapa: casi no alumbra, no te delata y
/// no prende nada; al levantarte vuelve sola. Con <see cref="SpellBar.swordMode"/> todo es como antes (derecha, clic derecho, R guarda).
/// El encendido de otras antorchas lo hace el fuego de la propia antorcha (Flammable): basta con acercarla.
/// Se retira sola si va a atravesar una pared. Al morir, la antorcha cae al suelo.
/// </summary>
public class HandTorch : MonoBehaviour
{
    [Tooltip("Antorcha con la que empieza el jugador (hija de esta mano en la escena).")]
    public TorchItem startingTorch;
    public bool startLit = true;
    [Tooltip("Al generarse un mapa nuevo, recupera su antorcha encendida (para pruebas).")]
    public bool recoverOnNewMap = true;

    [Header("Posición en pantalla (espacio de la cámara)")]
    public Vector3 restPosition = new Vector3(0.40f, -0.74f, 0.62f);
    public Vector3 restEuler = new Vector3(18f, 0f, 10f);
    public Vector3 raisedPosition = new Vector3(0.18f, -0.46f, 0.88f);
    public Vector3 raisedEuler = new Vector3(42f, 0f, 6f);
    [Tooltip("Sin uso desde 2026-12-18 (ahora es un muelle).")] public float raiseSpeed = 6f;
    [Tooltip("Sin uso desde 2026-12-18 (el vaivén lo da ViewSway).")] public float bobAmount = 0.015f;

    [Header("Brasa (llama tapada)")]
    [Tooltip("Al agacharte o tumbarte se tapa sola.")]
    public bool coverWhenCrouched = true;
    [Tooltip("Luz de la brasa: lo justo para verte los pies.")]
    public float emberLight = 0.5f;
    public float emberRange = 3.2f;

    [Header("Lanzar y soltar")]
    public float throwSpeed = 9f;
    public float dropSpeed = 1f;

    [Header("Paredes")]
    [Tooltip("Radio de la comprobación para que no atraviese paredes.")]
    public float wallProbeRadius = 0.06f;

    /// <summary>La antorcha de este jugador (en la mano o guardada). Null si la ha soltado.</summary>
    public TorchItem Current { get; private set; }
    public bool IsHolding => Current != null && Current.CurrentState == TorchItem.State.Held;
    public bool IsStored => Current != null && Current.CurrentState == TorchItem.State.Stored;
    /// <summary>Se mantiene apretada contra algo (clic izquierdo; clic derecho con espada). Lo usa <see cref="TorchMarker"/>: alzada contra algo, dibuja.</summary>
    public bool RaiseHeld { get; private set; }

    /// <summary>Antorcha en la izquierda y como arma (lo normal). False: el reparto de antes, con espada.</summary>
    public bool Left
    {
        get
        {
            if (_bar == null && transform.parent != null) _bar = transform.parent.GetComponent<SpellBar>();
            return _bar != null && !_bar.swordMode;
        }
    }
    /// <summary>Llama tapada: guarda el fuego pero no arde (ni delata, ni prende, ni explota el gas).</summary>
    public bool Ember { get; private set; }
    /// <summary>Prendiendo un pergamino.</summary>
    public bool Feeding => _bar != null && _bar.Burning && IsHolding;
    /// <summary>Dónde va la llama entonces (espacio de la cámara).</summary>
    public Vector3 FeedPoint => HandScroll.BurnAt(_bar);
    public float FeedTime => _bar != null ? _bar.touchTime : 0.3f;
    /// <summary>Tapada a mano con R (se queda así hasta otra R).</summary>
    public bool CoveredByHand { get; private set; }

    SpellBar _bar;
    FirstPersonController _fpc;
    Light _emberLight;
    Material _emberMat;
    Transform _emberFx;
    float _spark;

    /// <summary>La última antorcha que tuvo (para recuperarla en un mapa nuevo).</summary>
    TorchItem _owned;
    public TorchItem Owned => _owned;
    static readonly RaycastHit[] Hits = new RaycastHit[16];
    float _raise, _raiseVel, _low;
    ViewSway _sway;
    Health _health;
    PhysicsGrabber _grabber;
    MapBuilder _builder;

    void Awake()
    {
        _health = GetComponentInParent<Health>();
        _grabber = GetComponentInParent<PhysicsGrabber>();
        if (_grabber == null && transform.parent != null) _grabber = transform.parent.GetComponent<PhysicsGrabber>();
        _fpc = GetComponentInParent<FirstPersonController>();
        if (startingTorch != null) Equip(startingTorch, startLit);
        transform.localPosition = Side(restPosition);
        transform.localRotation = Quaternion.Euler(SideEuler(restEuler));
    }

    // Las posiciones están escritas para la derecha; en la izquierda, en espejo.
    Vector3 Side(Vector3 p) => Left ? new Vector3(-p.x, p.y, p.z) : p;
    Vector3 SideEuler(Vector3 e) => Left ? new Vector3(e.x, -e.y, -e.z) : e;
    /// <summary>Lo mismo para quien coloca cosas respecto a esta mano (<see cref="TorchMarker"/>).</summary>
    public Vector3 Mirror(Vector3 p) => Side(p);

    void OnEnable()
    {
        if (_health != null) _health.Died += OnDied;
        _builder = FindFirstObjectByType<MapBuilder>();
        if (_builder != null) _builder.Generated += OnNewMap;
    }

    void OnDisable()
    {
        if (_health != null) _health.Died -= OnDied;
        if (_builder != null) _builder.Generated -= OnNewMap;
    }

    void OnDied(Health h, DamageInfo d) { if (IsHolding) Drop(); }

    void OnNewMap(MapBuilder b)
    {
        if (!recoverOnNewMap || _owned == null) return;
        if (_owned.Holder != null && _owned.Holder != this) return;   // la tiene otro jugador
        Equip(_owned, true);
    }

    /// <summary>Coge una antorcha. Si ya llevaba una en la mano, la suelta; si tenía una guardada, la deja caer.</summary>
    public void Equip(TorchItem t, bool lit = false)
    {
        if (t == null) return;
        if (Current != null && Current != t)
        {
            if (IsStored) Release(Current, Vector3.zero);
            else Drop();
        }
        if (Ember && Current == t) lit = true;
        EndEmber();
        CoveredByHand = false;
        bool wasLit = t.IsLit;
        t.SetHeld(this);
        if (lit && !wasLit) t.Fire.SetBurning(true, true);
        Current = t;
        _owned = t;
    }

    public void Throw()
    {
        if (!IsHolding) return;
        var cam = transform.parent != null ? transform.parent : transform;
        var player = GetComponentInParent<FirstPersonController>();
        Vector3 v = cam.forward * throwSpeed + Vector3.up * 1.5f + (player != null ? player.Velocity : Vector3.zero);
        Vector3 spin = cam.right * 8f;
        Release(Current, v, spin);
    }

    public void Drop()
    {
        if (!IsHolding) return;
        var cam = transform.parent != null ? transform.parent : transform;
        Release(Current, cam.forward * dropSpeed);
    }

    /// <summary>Guarda la antorcha (se apaga) o la saca (apagada: hay que volver a encenderla en un fuego).</summary>
    public void ToggleStore()
    {
        if (Current == null) return;
        if (IsHolding) Current.SetStored(this);
        else if (IsStored) Current.SetHeld(this);
    }

    void Release(TorchItem t, Vector3 velocity, Vector3 spin = default)
    {
        // Tapada, al soltarla le da el aire y vuelve a arder.
        if (Ember && t == Current) { EndEmber(); if (!t.Fire.IsWet) t.Fire.SetBurning(true); }
        CoveredByHand = false;
        // Que no aparezca dentro de una pared: se suelta desde la posición ya corregida por AvoidWalls.
        t.Release(velocity, spin, transform.root);
        if (Current == t) Current = null;
    }

    // ------------------------------------------------------------------ brasa

    /// <summary>La apaga del todo, también si estaba en brasa (viento, agua, el golpe del Snuffer). Devuelve si había fuego.</summary>
    public bool PutOut()
    {
        if (Current == null) return false;
        bool had = Ember || Current.IsLit;
        EndEmber();
        Current.Fire.SetBurning(false);
        return had;
    }

    void EndEmber()
    {
        if (!Ember) return;
        Ember = false;
        if (Current != null) Current.Fire.canIgnite = true;
    }

    void UpdateEmber()
    {
        bool closet = false, low = false;
        if (_fpc != null)
        {
            low = coverWhenCrouched && _fpc.IsCrouching && !_fpc.IsSliding;
            if (!low)
            {
                var spot = HidingSpot.At(_fpc.transform.position + Vector3.up * 0.3f);
                closet = spot != null && spot.closet != null && !spot.closet.IsOpen;
            }
        }
        bool cover = Left && IsHolding && !RaiseHeld && !Feeding && (CoveredByHand || low || closet);
        var fire = Current != null ? Current.Fire : null;
        if (Ember && fire != null && fire.IsWet) EndEmber();   // le ha caído agua: apagada
        if (cover && !Ember && fire.IsBurning)
        {
            fire.SetBurning(false);
            fire.canIgnite = false;
            Ember = true;
        }
        else if (!cover && Ember)
        {
            EndEmber();
            if (fire != null) fire.SetBurning(true);
        }
        ShowEmber();
    }

    /// <summary>La punta al rojo: una luz mínima y alguna chispa.</summary>
    void ShowEmber()
    {
        if (_emberFx == null)
        {
            if (!Ember) return;
            _emberFx = new GameObject("Ember").transform;
            _emberFx.SetParent(transform, false);
            _emberLight = _emberFx.gameObject.AddComponent<Light>();
            _emberLight.type = LightType.Point;
            _emberLight.color = new Color(1f, 0.38f, 0.12f);
            _emberLight.range = emberRange;
            _emberLight.shadows = LightShadows.None;
            MeshRenderer src = null;
            foreach (var r in Current.GetComponentsInChildren<MeshRenderer>(true))
                if (Current.Fire.flame == null || !r.transform.IsChildOf(Current.Fire.flame.transform)) { src = r; break; }   // el palo, no la llama
            if (src != null)
            {
                _emberMat = RoomArea.Tint(src.sharedMaterial, new Color(1f, 0.3f, 0.05f), 2f);
                Prims.Part(_emberFx, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.066f, 0.045f, 0.066f), _emberMat, false, default, false);
            }
        }
        if (_emberFx.gameObject.activeSelf != Ember) _emberFx.gameObject.SetActive(Ember);
        if (!Ember) return;
        _emberFx.position = Current.Fire.FirePosition - Current.transform.up * 0.048f;   // dentro de la copa, no flotando donde estaría la llama
        float pulse = 0.75f + 0.25f * Mathf.PerlinNoise(Time.time * 1.7f, 3.1f);
        _emberLight.intensity = emberLight * pulse;
        if (_emberMat == null) return;
        _emberMat.SetColor("_EmissionColor", new Color(1f, 0.28f, 0.05f) * (1.3f * pulse));
        _spark -= Time.deltaTime;
        if (_spark > 0f) return;
        _spark = Random.Range(0.25f, 0.8f);
        Motes.Emit(_emberFx.position, Vector3.up * Random.Range(0.2f, 0.5f) + Random.insideUnitSphere * 0.15f, Random.Range(0.4f, 0.8f), 0.006f, _emberMat);
    }

    void OnDestroy() { if (_emberMat != null) Destroy(_emberMat); }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        bool alive = _health == null || !_health.IsDead;
        bool input = alive && FirstPersonController.InputLocked && kb != null;
        if (input && !Feeding)
        {
            if (kb.qKey.wasPressedThisFrame) Throw();
            else if (kb.gKey.wasPressedThisFrame) Drop();
            else if (kb.rKey.wasPressedThisFrame)
            {
                if (!Left || IsStored) ToggleStore();
                else if (IsHolding && (Ember || Current.IsLit)) CoveredByHand = !CoveredByHand;
            }
        }

        bool grabbing = _grabber != null && _grabber.Held != null;
        bool left = Left;
        bool key = left ? _bar.TorchPress : mouse != null && mouse.rightButton.isPressed;
        bool hold = input && !grabbing && key;
        RaiseHeld = hold;
        if (hold) CoveredByHand = false;
        if (left && Application.isPlaying) UpdateEmber();
        // Alzar y bajar con un muelle (sale rápido y frena al llegar, con un pequeño rebote; antes iba a velocidad fija).
        const float k = 170f;
        float damp = 2f * Mathf.Sqrt(k) * 0.7f;
        float sdt = Mathf.Min(Time.deltaTime, 0.05f);   // muelle estable aunque un frame tarde
        _raiseVel += ((hold ? 1f : 0f) - _raise) * k * sdt - damp * _raiseVel * sdt;
        _raise = Mathf.Clamp(_raise + _raiseVel * sdt, -0.1f, 1.1f);
        float kk = _raise;

        // Vaivén de la mano (pasos, mirar, correr, saltar): ViewSway.
        var parent = transform.parent;
        if (_sway == null) _sway = ViewSway.For(transform);
        Vector3 swayPos = Vector3.zero;
        Quaternion swayRot = Quaternion.identity;
        if (_sway != null) { _sway.Get(left ? -1 : 1, 1f - 0.65f * Mathf.Clamp01(kk), out swayPos, out swayRot); }

        Vector3 pos = Vector3.LerpUnclamped(Side(restPosition), Side(raisedPosition), kk);
        Quaternion rot = Quaternion.SlerpUnclamped(Quaternion.Euler(SideEuler(restEuler)), Quaternion.Euler(SideEuler(raisedEuler)), kk);
        // Tapada va más baja y pegada al cuerpo.
        _low = Mathf.MoveTowards(_low, Ember ? 1f : 0f, Time.deltaTime * 5f);
        pos += new Vector3(0f, -0.10f, -0.06f) * Mathf.SmoothStep(0f, 1f, _low);
        transform.localPosition = pos + swayPos;
        transform.localRotation = swayRot * rot;
        AvoidWalls(parent);
    }

    /// <summary>Si entre la cámara y el fuego hay una pared, retira la mano hacia la cámara.</summary>
    void AvoidWalls(Transform cam)
    {
        if (cam == null || !IsHolding) return;
        Vector3 from = cam.position, to = Current.Fire.FirePosition;
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist < 1e-3f) return;
        dir /= dist;
        int n = Physics.SphereCastNonAlloc(from, wallProbeRadius, dir, Hits, dist + wallProbeRadius, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.collider.transform.IsChildOf(transform.root)) continue;           // el propio jugador
            var rb = h.collider.attachedRigidbody;
            if (rb != null && !rb.isKinematic) continue;                             // objetos sueltos: se apartan solos
            if (h.distance > 0f && h.distance < nearest) nearest = h.distance;
        }
        if (nearest < float.MaxValue)
            transform.position -= dir * (dist + wallProbeRadius - nearest);
    }
}
