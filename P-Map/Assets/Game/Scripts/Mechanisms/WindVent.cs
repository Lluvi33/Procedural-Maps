using ProcGen;
using UnityEngine;

/// <summary>
/// Respiradero roto (2026-12-22, el usuario: "los vientos son completamente random y sin sentido; que salgan de algún sitio
/// lógico"). El viento sale SIEMPRE de aquí: un conducto de ventilación con la reja reventada, en la pared de una sala, justo
/// enfrente de un pasillo. Está fijo en el mapa, así que se aprende y se esquiva:
/// - se ve y se oye antes de que sople: silba flojo, los trapos enganchados ondean hacia fuera, cae polvo y los fuegos que hay
///   en su camino llevan tiempo apagados;
/// - antes de cada ráfaga coge aire (<see cref="inhale"/> s): aspira el polvo, los trapos se meten hacia dentro y el silbido sube;
/// - sopla en línea recta por la sala y el pasillo de enfrente (<see cref="WindGust"/>), siempre igual y cada <see cref="period"/> s.
/// - 2026-12-23 (el usuario: "no te apagan la antorcha si te pones en la corriente"): entre ráfagas sigue saliendo aire. En los
///   primeros <see cref="draft"/> m delante de la reja la llama tiembla y en <see cref="draftTime"/> s se apaga.
/// Para salvar la antorcha: apartarse de la línea o poner algo entre el aire y la llama: tu cuerpo (de espaldas al viento), una puerta, un
/// mueble (<see cref="Airflow"/>, 2026-12-23). Más lejos, pasar entre dos ráfagas.
/// </summary>
public class WindVent : MonoBehaviour
{
    public float period = 28f;
    public float inhale = 2.2f;
    [Tooltip("Solo sopla con el jugador a menos de esto de su recorrido y en su piso.")]
    public float near = 22f;
    [Tooltip("Hasta dónde llega el aire que sale siempre (m).")]
    public float draft = 7f;
    [Tooltip("Medio ancho de esa corriente (m).")]
    public float draftHalfWidth = 1.3f;
    [Tooltip("Segundos en la corriente hasta que se apaga la antorcha.")]
    public float draftTime = 0.6f;

    public Vector3 Dir { get; private set; }
    public float Length { get; private set; }
    public int Corridor { get; private set; }

    Vector3 _from;
    float _next, _blowUntil;
    bool _launched;
    readonly Transform[] _rags = new Transform[3];
    AudioSource _whistle;

    /// <summary>Lo pone en el punto 'at' de una pared ('dir' = hacia donde sopla). Sus fuegos del camino empiezan apagados.</summary>
    public static WindVent Create(Vector3 at, float floorY, Vector3 dir, float length, int corridor, float period, float first, DungeonEvents ev, Transform parent)
    {
        var go = new GameObject($"WindVent_{corridor}");
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(new Vector3(at.x, floorY, at.z), Quaternion.LookRotation(dir));
        var v = go.AddComponent<WindVent>();
        v.Dir = dir;
        v.Length = length;
        v.Corridor = corridor;
        v.period = period;
        v._next = Time.time + first;
        v._from = new Vector3(at.x, floorY, at.z) + dir * 0.1f;
        var t = go.transform;
        var iron = ev.ironMaterial;
        // Boca oscura y marco de hierro (centro a 1,9 m).
        Prims.Part(t, PrimitiveType.Cube, new Vector3(0f, 1.9f, 0.012f), new Vector3(1.7f, 1.2f, 0.02f), ev.darkMaterial, false, default, false);
        Prims.Part(t, PrimitiveType.Cube, new Vector3(0f, 2.55f, 0.06f), new Vector3(1.96f, 0.13f, 0.12f), iron);
        Prims.Part(t, PrimitiveType.Cube, new Vector3(0f, 1.25f, 0.06f), new Vector3(1.96f, 0.13f, 0.12f), iron);
        Prims.Part(t, PrimitiveType.Cube, new Vector3(-0.92f, 1.9f, 0.06f), new Vector3(0.13f, 1.2f, 0.12f), iron);
        Prims.Part(t, PrimitiveType.Cube, new Vector3(0.92f, 1.9f, 0.06f), new Vector3(0.13f, 1.2f, 0.12f), iron);
        // Barrotes: los de los lados aguantan; los del centro, doblados hacia fuera, partidos o en el suelo.
        Bar(t, iron, -0.68f, 1.9f, 0.06f, 1.2f, 0f, 0f);
        Bar(t, iron, 0.68f, 1.9f, 0.06f, 1.2f, 0f, 0f);
        Bar(t, iron, -0.42f, 1.55f, 0.16f, 0.62f, 20f, 6f);
        Bar(t, iron, 0.44f, 2.28f, 0.15f, 0.52f, -24f, -8f);
        Bar(t, iron, 0.12f, 2.38f, 0.12f, 0.32f, -30f, 12f);
        Prims.Part(t, PrimitiveType.Cube, new Vector3(0.35f, 0.03f, 0.5f), new Vector3(0.05f, 0.05f, 0.8f), iron, false, new Vector3(0f, 38f, 0f));
        Prims.Part(t, PrimitiveType.Cube, new Vector3(-0.4f, 0.03f, 0.42f), new Vector3(0.05f, 0.05f, 0.55f), iron, false, new Vector3(0f, -62f, 0f));
        // Cascotes y polvo que ha ido echando.
        for (int i = 0; i < 6; i++)
            Prims.Part(t, PrimitiveType.Cube, new Vector3(-0.75f + i * 0.31f, 0.04f, 0.22f + (i % 3) * 0.16f), Vector3.one * (0.07f + (i % 3) * 0.04f), ev.stoneMaterial, false, new Vector3(i * 31f, i * 57f, i * 13f), false);
        // Trapos enganchados: dicen hacia dónde va el aire.
        var cloth = RoomArea.Tint(ev.woodMaterial, new Color(0.5f, 0.44f, 0.34f));
        for (int i = 0; i < 3; i++)
        {
            var pivot = new GameObject("Rag").transform;
            pivot.SetParent(t, false);
            pivot.localPosition = new Vector3(i == 0 ? -0.68f : i == 1 ? 0.05f : 0.68f, i == 1 ? 2.48f : 2.3f - i * 0.12f, 0.12f);
            float h = 0.5f + 0.12f * i;
            Prims.Part(pivot, PrimitiveType.Cube, new Vector3(0f, -h * 0.5f, 0f), new Vector3(0.13f, h, 0.012f), cloth, false, default, false);
            v._rags[i] = pivot;
        }
        v._whistle = SoundFX.Loop(SoundFX.Wind, t, new Vector3(0f, 1.9f, 0.3f), 0.1f, 14f);
        if (v._whistle != null) v._whistle.pitch = 1.5f;
        // Reserva el sitio mientras se ponen los muebles (se quita en Start).
        v._reserve = go.AddComponent<BoxCollider>();
        v._reserve.center = new Vector3(0f, 1.2f, 0.6f);
        v._reserve.size = new Vector3(1.9f, 2.2f, 1f);
        // Donde sopla cada medio minuto no puede haber fuegos encendidos.
        foreach (var f in Flammable.All.ToArray())
        {
            if (f == null || !f.IsBurning || !v.InPath(f.FirePosition)) continue;
            var torch = f.GetComponentInParent<TorchItem>();
            if (torch != null && torch.Holder != null) continue;
            f.startBurning = false;
            f.SetBurning(false, true);
        }
        return v;
    }

    BoxCollider _reserve;
    void Start() { if (_reserve != null) Destroy(_reserve); }

    static void Bar(Transform t, Material m, float x, float y, float z, float h, float pitch, float roll) =>
        Prims.Part(t, PrimitiveType.Cylinder, new Vector3(x, y, z), new Vector3(0.05f, h * 0.5f, 0.05f), m, false, new Vector3(pitch, 0f, roll));

    bool InPath(Vector3 p)
    {
        var d = p - _from;
        float a = Vector3.Dot(d, Dir);
        return a > -0.2f && a < Length && Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, Dir))) < 1.9f && d.y > -0.6f && d.y < 3.6f;
    }

    /// <summary>Metros del jugador al recorrido del viento (infinito en otro piso).</summary>
    public float DistanceTo(Vector3 p)
    {
        if (Mathf.Abs(p.y - _from.y) > 2.5f) return float.PositiveInfinity;
        float a = Mathf.Clamp(Vector3.Dot(p - _from, Dir), 0f, Length);
        return RoomArea.Flat(p - _from - Dir * a).magnitude;
    }

    HandTorch _hand;
    TorchLighting _light;
    float _blown;

    bool InDraft(Vector3 p)
    {
        var d = p - _from;
        float a = Vector3.Dot(d, Dir);
        if (a < -0.2f || a > Mathf.Min(draft, Length) || d.y < -0.3f || d.y > 3f) return false;
        if (Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, Dir))) > draftHalfWidth) return false;
        return true;
    }

    /// <summary>Parte del aire (0-1) que da de verdad en la llama: 0 si algo la tapa.</summary>
    float Blown(Vector3 p, Component who)
    {
        if (!InDraft(p) || !Airflow.Reaches(_from + Dir * 0.25f + Vector3.up * 1.7f, p, who)) return 0f;
        float air = Airflow.Exposure(p, Dir, Vector3.Dot(p - _from, Dir) - 0.05f, who);
        return air > Airflow.Safe ? air : 0f;
    }

    /// <summary>El aire que sale siempre: apaga la antorcha de quien se pone delante y los fuegos que se acerquen.</summary>
    void Draft(Transform player)
    {
        if (_hand == null || !_hand.transform.IsChildOf(player))
        {
            _hand = player.GetComponentInChildren<HandTorch>(true);
            _light = player.GetComponentInChildren<TorchLighting>(true);
        }
        float before = _blown;
        if (_hand != null && _hand.IsHolding && (_hand.Current.IsLit || _hand.Ember))
        {
            var at = _hand.Current.Fire.FirePosition;
            float air = Blown(at, _hand.Current.Fire);
            if (air > 0f)
            {
                _blown += air * Time.deltaTime / Mathf.Max(0.05f, draftTime);
                if (Random.value < 20f * Time.deltaTime) Motes.Sparks(at, 1, Dir * 3f);
                if (_blown >= 1f)
                {
                    _hand.PutOut();
                    _blown = 0f;
                    Motes.Sparks(at, 8, Dir * 3.5f);
                    SoundFX.Play(SoundFX.Wind, at, 0.5f, 1.6f, 15f);
                    PlaytestLog.Write("VIENTO", $"La corriente del respiradero {Corridor} apaga la antorcha del jugador, a {Vector3.Dot(at - _from, Dir):0.0} m.");
                }
            }
            else _blown = Mathf.MoveTowards(_blown, 0f, Time.deltaTime * 2f);
        }
        else _blown = 0f;
        // La luz baja y tiembla mientras tanto. Solo la toca quien está soplando (puede haber varios respiraderos).
        if (_light != null && (_blown > 0f || before > 0f))
            _light.airMultiplier = _blown > 0f ? Mathf.Lerp(1f, 0.25f, _blown) * Random.Range(0.6f, 1.1f) : 1f;

        for (int i = Flammable.All.Count - 1; i >= 0; i--)
        {
            if (i >= Flammable.All.Count) continue;
            var f = Flammable.All[i];
            if (f == null || !f.IsBurning || f.contactSpace != null || f.lineOfSightIgnore != null || !InDraft(f.FirePosition)) continue;   // un mueble ardiendo no se apaga de un soplo
            if (Random.value < Time.deltaTime / Mathf.Max(0.05f, draftTime) && Blown(f.FirePosition, f) > 0f) { f.SetBurning(false); Motes.Sparks(f.FirePosition, 5, Dir * 3f); }
        }
    }

    void OnDisable() { if (_light != null) _light.airMultiplier = 1f; }

    /// <summary>Coge aire ya (F3).</summary>
    public void Force() { if (!_launched) _next = Time.time + inhale; }

    void Update()
    {
        var player = DungeonEvents.Player;
        float toNext = _next - Time.time;
        // Espera a tener a alguien cerca: el ciclo se queda justo antes de coger aire.
        if (!_launched && toNext < inhale + 0.5f && toNext > inhale && (player == null || DistanceTo(player.position) > near)) _next += Time.deltaTime;

        bool blowing = Time.time < _blowUntil;
        float suck = !blowing && toNext < inhale ? Mathf.Clamp01(1f - toNext / inhale) : 0f;
        if (toNext <= 1.5f && !_launched)
        {
            _launched = true;
            WindGust.Launch(_from, Dir, Length, transform.parent);   // 1,5 s de aviso y sale justo en _next
            if (player != null) PlaytestLog.Write("VIENTO", $"El respiradero del pasillo {Corridor} sopla ({Length:0} m); el jugador, a {DistanceTo(player.position):0} m de su camino.");
        }
        if (toNext <= 0f)
        {
            _blowUntil = Time.time + Length / 13f + 1.2f;
            _next = Time.time + period;
            _launched = false;
        }

        bool close = player != null && DistanceTo(player.position) < near;
        if (close) Draft(player);

        var mouth = transform.TransformPoint(new Vector3(0f, 1.9f, 0.15f));
        var right = transform.right;
        if (blowing || Random.value < (suck > 0f ? 0.7f : 0.08f))
        {
            var off = right * Random.Range(-0.8f, 0.8f) + Vector3.up * Random.Range(-0.5f, 0.5f);
            if (suck > 0f) { var p = mouth + off * 1.4f + Dir * Random.Range(0.8f, 2f); Motes.Emit(p, (mouth - p) * 1.6f, 0.5f, 0.025f, Motes.dustMaterial); }
            else Motes.Emit(mouth + off, Dir * (blowing ? Random.Range(7f, 13f) : 0.7f) + Random.insideUnitSphere * 0.3f, blowing ? 0.6f : 1.8f, blowing ? 0.035f : 0.018f, Motes.dustMaterial);
        }
        // La corriente de siempre, para que se vea dónde está y hasta dónde llega.
        if (close && !blowing && suck <= 0f && Random.value < 38f * Time.deltaTime)
        {
            var o = right * Random.Range(-1f, 1f) * draftHalfWidth * 0.8f + Vector3.up * Random.Range(-1.2f, 0.5f);
            float v = Random.Range(3.5f, 6f);
            Motes.Emit(mouth + o, Dir * v + Random.insideUnitSphere * 0.25f, draft / v, 0.02f, Motes.dustMaterial);
        }
        for (int i = 0; i < _rags.Length; i++)
        {
            float flap = Mathf.PerlinNoise(Time.time * (blowing ? 9f : 1.6f), i * 7.3f) - 0.5f;
            float angle = blowing ? -82f + flap * 26f : suck > 0f ? 9f * suck : -38f + flap * 30f;   // hacia fuera; al coger aire, hacia dentro
            _rags[i].localRotation = Quaternion.Slerp(_rags[i].localRotation, Quaternion.Euler(angle, 0f, flap * 14f), 1f - Mathf.Exp(-Time.deltaTime * 9f));
        }
        if (_whistle != null)
        {
            _whistle.volume = Mathf.MoveTowards(_whistle.volume, blowing ? 0.55f : 0.16f + 0.35f * suck, Time.deltaTime * 0.8f);
            _whistle.pitch = Mathf.MoveTowards(_whistle.pitch, blowing ? 1f : 1.5f + 0.7f * suck, Time.deltaTime * 1.5f);
        }
    }
}
