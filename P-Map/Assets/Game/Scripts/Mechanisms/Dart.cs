using UnityEngine;

/// <summary>Un dardo en vuelo (rayo por frame); clavado desaparece a los 10 s.</summary>
public class Dart : MonoBehaviour
{
    Vector3 _dir;
    float _speed, _left, _damage, _dead = -1f;
    GameObject _by;
    DartTrap _trap;

    public static void Fire(Vector3 from, Vector3 dir, DartTrap trap, GameObject by)
    {
        var go = new GameObject("Dart");
        go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(dir));
        Prims.Part(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0f, -0.1f), new Vector3(0.015f, 0.1f, 0.015f), trap.dartMaterial, false, new Vector3(90f, 0f, 0f), false);
        var d = go.AddComponent<Dart>();
        d._dir = dir;
        d._speed = trap.speed;
        d._left = trap.range;
        d._damage = trap.damage;
        d._by = by;
        d._trap = trap;
    }

    void Update()
    {
        if (_dead >= 0f) { if (Time.time > _dead) Destroy(gameObject); return; }
        float step = _speed * Time.deltaTime;
        if (Physics.Raycast(transform.position, _dir, out var hit, step, ~0, QueryTriggerInteraction.Ignore))
        {
            transform.position = hit.point;
            var h = hit.collider.GetComponentInParent<Health>();
            if (h != null)
            {
                Hazards.Hit(hit.collider, new DamageInfo(_damage, DamageType.Pierce, hit.point, _dir * 1.5f, _trap != null ? _trap.gameObject : gameObject));
                PlaytestLog.Write("TRAMPA", $"Dardo da a {Prims.Who(h.gameObject)} ({_damage:0}). Vida {h.Current:0}. Lo activó {Prims.Who(_by)}.");
                Destroy(gameObject);
                return;
            }
            var rb = hit.collider.attachedRigidbody;
            if (rb != null && !rb.isKinematic) rb.AddForceAtPosition(_dir * 1.5f, hit.point, ForceMode.Impulse);
            transform.SetParent(hit.collider.transform, true);   // clavado
            _dead = Time.time + 10f;
            return;
        }
        transform.position += _dir * step;
        _left -= step;
        if (_left <= 0f) Destroy(gameObject);
    }
}
