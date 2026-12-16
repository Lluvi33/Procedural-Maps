using UnityEngine;

/// <summary>
/// Botín dentro de una jaula colgada (2026-12-16; guía: "puede contener loot o utilizarse para aplastar"). Mientras cuelga
/// se ve dentro (sin física: dos Rigidbody anidados se llevan mal). Cuando la jaula cae y se para, se revienta y el objeto
/// sale rodando por un lado. Hay que soltarla: quemar la cuerda, la palanca o una placa.
/// </summary>
public class CageLoot : MonoBehaviour
{
    HangingCage _cage;
    GameObject _prefab, _visual;
    bool _waiting;

    public static CageLoot Add(HangingCage cage, GameObject prefab)
    {
        if (cage == null || prefab == null || cage.body == null) return null;
        var l = cage.gameObject.AddComponent<CageLoot>();
        l._cage = cage;
        l._prefab = prefab;
        // Copia solo visual, apoyada en el fondo de la jaula.
        l._visual = Instantiate(prefab, cage.body.transform.position + Vector3.up * 0.08f, cage.body.transform.rotation, cage.body.transform);
        l._visual.name = "CageLootVisual";
        foreach (var c in l._visual.GetComponentsInChildren<Collider>()) Destroy(c);
        foreach (var b in l._visual.GetComponentsInChildren<MonoBehaviour>()) Destroy(b);
        foreach (var r in l._visual.GetComponentsInChildren<Rigidbody>()) Destroy(r);
        cage.Dropped += l.OnDropped;
        return l;
    }

    void OnDestroy() { if (_cage != null) _cage.Dropped -= OnDropped; }

    void OnDropped(HangingCage c) => _waiting = true;

    void Update()
    {
        if (!_waiting || _cage == null || _cage.IsFalling) return;
        _waiting = false;
        // En el suelo: la jaula se revienta y suelta el objeto por el lado con más sitio (hacia el centro de la sala vale).
        var body = _cage.body.transform;
        var center = body.position + Vector3.up * 0.3f;
        var at = center + body.right * (_cage.size.x * 0.5f + 0.35f);
        foreach (var (dir, half) in new[] { (body.right, _cage.size.x), (-body.right, _cage.size.x), (body.forward, _cage.size.z), (-body.forward, _cage.size.z) })
        {
            var p = center + dir * (half * 0.5f + 0.35f);   // justo fuera de los barrotes
            if (Physics.CheckSphere(p, 0.25f, ~0, QueryTriggerInteraction.Ignore)) continue;
            at = p;
            break;
        }
        var side = (at - center).normalized;
        var item = Instantiate(_prefab, at, body.rotation, _cage.transform.parent);
        item.name = _prefab.name;
        // Que no choque con la jaula al salir.
        foreach (var ic in item.GetComponentsInChildren<Collider>())
            foreach (var cc in _cage.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(ic, cc, true);
        var rb = item.GetComponent<Rigidbody>();
        if (rb != null) rb.linearVelocity = side * 2.2f + Vector3.up * 1.5f;
        if (_visual != null) Destroy(_visual);
        PlaytestLog.Write("TRAMPA", $"La jaula cae y suelta su botín: {_prefab.name.Replace("PG_Loot_", "")}.");
        Destroy(this);
    }
}
