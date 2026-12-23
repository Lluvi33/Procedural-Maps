using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ráfaga de viento en línea recta (2026-12-22, petición: "puertas que se abren y se apagan las antorchas y calderos por
/// ráfaga de viento en línea recta, no en toda la dungeon"). Recorre un pasillo de punta a punta (y un poco de las salas
/// de cada lado) a <see cref="speed"/> m/s, en una franja de <see cref="halfWidth"/> × 2 de ancho:
/// - apaga lo que arde: antorchas de pared, braseros, lámparas, antorchas tiradas... y la tuya, si el aire le da: con algo en medio
///   (tu cuerpo, una puerta, un mueble) aguanta (<see cref="Airflow"/>);
/// - empuja las puertas batientes (se abren de golpe en su sentido), lo ligero suelto y un poco a los jugadores.
/// Aviso: suena el viento y, ~1,5 s antes de llegar, el fuego de delante echa chispas en su dirección y se levanta polvo.
/// La lanza siempre un respiradero roto, desde su sitio y en su dirección (<see cref="WindVent"/>).
/// </summary>
public class WindGust : MonoBehaviour
{
    public float speed = 13f;
    public float halfWidth = 1.9f;
    public float height = 3.6f;
    public float warnTime = 1.5f;
    public float doorImpulse = 90f;

    Vector3 _from, _dir;
    float _length, _front = -1f, _t;
    readonly HashSet<Object> _done = new HashSet<Object>();
    static readonly Collider[] Overlap = new Collider[64];
    int _doused, _doors;

    /// <summary>Al acabar (registro).</summary>
    public static event System.Action<WindGust> Finished;
    public bool PlayerHit { get; private set; }
    public bool TorchLost { get; private set; }
    bool _sheltered;

    public static WindGust Launch(Vector3 from, Vector3 dir, float length, Transform parent)
    {
        var go = new GameObject("WindGust");
        go.transform.SetParent(parent, true);
        go.transform.position = from;
        var g = go.AddComponent<WindGust>();
        dir.y = 0f;
        g._from = from;
        g._dir = dir.normalized;
        g._length = length;
        g._t = -g.warnTime;
        SoundFX.Play(SoundFX.Wind, from + g._dir * Mathf.Min(6f, length * 0.3f), 0.9f, 1f, 40f);
        return g;
    }

    float Along(Vector3 p) => Vector3.Dot(p - _from, _dir);

    bool InBand(Vector3 p)
    {
        var d = p - _from;
        float side = Vector3.Dot(d, Vector3.Cross(Vector3.up, _dir));
        return Mathf.Abs(side) <= halfWidth && d.y > -0.6f && d.y < height;
    }

    void Update()
    {
        _t += Time.deltaTime;
        float prev = _front;
        _front = _t * speed;
        // Aviso: chispas que se van con el viento en los fuegos a ~1,5 s por delante.
        float warnAhead = _front + warnTime * speed;
        if (Random.value < 0.5f)
            foreach (var f in Flammable.All)
            {
                if (f == null || !f.IsBurning) continue;
                var p = f.FirePosition;
                float a = Along(p);
                if (a < _front || a > warnAhead || a > _length || !InBand(p)) continue;
                Motes.Sparks(p, 1, _dir * 2.5f);
            }
        // Polvo en el frente.
        if (_front >= 0f && _front <= _length)
            for (int i = 0; i < 3; i++)
            {
                var side = Vector3.Cross(Vector3.up, _dir) * Random.Range(-halfWidth, halfWidth);
                Motes.Emit(_from + _dir * _front + side + Vector3.up * Random.Range(0.1f, 2.4f), _dir * speed * Random.Range(0.6f, 1.1f) + Random.insideUnitSphere * 0.4f,
                           Random.Range(0.4f, 0.9f), Random.Range(0.02f, 0.05f), Motes.dustMaterial);
            }
        if (_front < 0f) return;
        float lo = Mathf.Max(0f, prev), hi = Mathf.Min(_length, _front);
        if (hi > lo) Sweep(lo, hi);
        if (_front > _length + 2f)
        {
            PlaytestLog.Write("VIENTO", $"Ráfaga de {_length:0} m: {_doused} fuego(s) apagado(s), {_doors} puerta(s) empujada(s). Jugador: " +
                                        $"{(!PlayerHit ? "no le pilla" : TorchLost ? "le pilla y le apaga la antorcha" : _sheltered ? "le pilla, pero algo tapa la llama y la salva" : "le pilla (sin antorcha encendida)")}.");
            Finished?.Invoke(this);
            Destroy(gameObject);
        }
    }

    void Sweep(float lo, float hi)
    {
        // Fuegos (también la antorcha en la mano): solo si el aire les da.
        for (int i = Flammable.All.Count - 1; i >= 0; i--)
        {
            if (i >= Flammable.All.Count) continue;
            var f = Flammable.All[i];
            if (f == null || !f.IsBurning || _done.Contains(f)) continue;
            var p = f.FirePosition;
            float a = Along(p);
            if (a < lo || a > hi || !InBand(p)) continue;
            _done.Add(f);
            // Tiene que verse desde el centro de la ráfaga (playtest 5: apagó a través de la pared la mecha de una sala cerrada).
            if (!Airflow.Reaches(_from + _dir * Mathf.Clamp(a, 0.3f, _length - 0.3f) + Vector3.up * 1.5f, p, f)) continue;
            var torch = f.GetComponent<TorchItem>();
            var holder = torch != null && torch.Holder != null ? torch.Holder.GetComponentInParent<FirstPersonController>() : null;
            if (Airflow.Exposure(p, _dir, a, f) <= Airflow.Safe) { if (holder != null) _sheltered = true; continue; }
            if (holder != null) TorchLost = true;
            f.SetBurning(false);
            Motes.Sparks(p, 6, _dir * 3f);
            _doused++;
        }
        // Puertas, objetos sueltos y jugadores.
        var center = _from + _dir * ((lo + hi) * 0.5f) + Vector3.up * height * 0.5f;
        var half = new Vector3(halfWidth, height * 0.5f, Mathf.Max(0.3f, (hi - lo) * 0.5f));
        int n = Physics.OverlapBoxNonAlloc(center, half, Overlap, Quaternion.LookRotation(_dir), ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Overlap[i];
            if (c == null) continue;
            var door = c.GetComponentInParent<SwingDoor>();
            if (door != null)
            {
                if (_done.Add(door)) { door.Hit(door.leaf != null ? door.leaf.bounds.center : c.bounds.center, _dir * doorImpulse); _doors++; }
                continue;
            }
            var fpc = c.GetComponentInParent<FirstPersonController>();
            if (fpc != null)
            {
                if (_done.Add(fpc)) 
                {
                    fpc.Push(_dir * 2.5f);
                    fpc.Shake(0.15f);
                    PlayerHit = true;
                    // La brasa (llama tapada con la mano) se apaga igual si el aire le da.
                    var hand = fpc.GetComponentInChildren<HandTorch>();
                    if (hand != null && hand.Ember)
                    {
                        var at = hand.Current.Fire.FirePosition;
                        if (Airflow.Exposure(at, _dir, Along(at), hand.Current.Fire) <= Airflow.Safe) _sheltered = true;
                        else TorchLost |= hand.PutOut();
                    }
                }
                continue;
            }
            var rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic && rb.mass <= 4f && _done.Add(rb))
            {
                var g = rb.GetComponent<Grabbable>();
                if (g != null && g.IsHeld) continue;
                rb.AddForce(_dir * (5f / Mathf.Max(0.5f, rb.mass)) + Vector3.up * 0.6f, ForceMode.VelocityChange);
            }
        }
    }
}
