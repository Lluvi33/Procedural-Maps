using UnityEngine;

/// <summary>
/// El agua del pilón de una fuente (2026-12-16): lo que arde dentro se apaga (meter la antorcha, saltar dentro en llamas,
/// llevar al Cinder hasta ella). Lo añade <see cref="DungeonMechanics"/> a cada <see cref="WaterFountain"/> del mapa.
/// </summary>
public class WaterZone : MonoBehaviour
{
    public Bounds zone;   // en mundo
    float _tick;
    public static readonly System.Collections.Generic.List<WaterZone> All = new System.Collections.Generic.List<WaterZone>();
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public static WaterZone AddTo(WaterFountain f)
    {
        var col = f.GetComponentInChildren<Collider>();
        if (col == null) return null;
        var z = f.gameObject.AddComponent<WaterZone>();
        var b = col.bounds;
        b.Expand(new Vector3(0.1f, 0f, 0.1f));
        b.max += Vector3.up * 0.5f;   // un poco por encima del agua
        z.zone = b;
        return z;
    }

    void Update()
    {
        _tick -= Time.deltaTime;
        if (_tick > 0f) return;
        _tick = 0.2f;
        // Radio que cubre el pilón (la caja es pequeña: basta una esfera algo mayor centrada en ella).
        Water.Douse(zone.center, Mathf.Max(zone.extents.x, zone.extents.z) + 0.15f, gameObject);
    }
}
