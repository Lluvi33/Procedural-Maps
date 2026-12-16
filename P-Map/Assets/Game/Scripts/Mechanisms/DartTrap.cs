using UnityEngine;

/// <summary>
/// Lanzadardos de pared (2026-12-16): una placa de hierro con agujeros. Al activarse dispara una ráfaga de
/// <see cref="darts"/> dardos hacia delante; cada uno daña lo primero con vida que toca y se queda clavado un rato.
/// </summary>
public class DartTrap : MonoBehaviour, IMechanism
{
    public int darts = 3;
    public float interval = 0.15f;
    public float speed = 22f;
    public float damage = 15f;
    public float range = 12f;
    public Material dartMaterial;

    public string Describe => "dardos";
    int _left;
    float _next;
    GameObject _by;

    public static DartTrap Create(Vector3 wallPoint, Vector3 wallNormal, Transform parent, Material iron, Material dartMat)
    {
        var go = new GameObject("TrapDarts");
        go.transform.SetPositionAndRotation(wallPoint, Quaternion.LookRotation(wallNormal, Vector3.up));
        go.transform.SetParent(parent, true);
        var t = go.AddComponent<DartTrap>();
        t.dartMaterial = dartMat;
        Prims.Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 0f, 0.015f), new Vector3(0.36f, 0.2f, 0.03f), iron);
        for (int i = -1; i <= 1; i++)
            Prims.Part(go.transform, PrimitiveType.Cylinder, new Vector3(i * 0.1f, 0f, 0.032f), new Vector3(0.035f, 0.003f, 0.035f), null, false, new Vector3(90f, 0f, 0f), false)
                .GetComponent<Renderer>().sharedMaterial = dartMat;
        return t;
    }

    public void Activate(GameObject by)
    {
        if (_left > 0) return;
        _left = darts;
        _next = 0f;
        _by = by;
    }

    void Update()
    {
        if (_left <= 0) return;
        _next -= Time.deltaTime;
        if (_next > 0f) return;
        _next = interval;
        _left--;
        var dir = Quaternion.Euler(Random.Range(-1.5f, 1.5f), Random.Range(-2f, 2f), 0f) * transform.forward;   // solo visual: algo de dispersión
        Dart.Fire(transform.position + transform.forward * 0.05f + transform.right * (_left - 1) * 0.1f, dir, this, _by);
        Noise.Emit(transform.position, 0.4f, NoiseKind.Other, gameObject);
    }
}
