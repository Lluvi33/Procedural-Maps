using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Partículas baratas hechas con cubitos (2026-12-22): chispas de una antorcha que chisporrotea, polvo de una ráfaga de
/// viento, motas de gas. Sin sistema de partículas (no hay material de partículas de URP a mano en runtime). Solo visual.
/// </summary>
public class Motes : MonoBehaviour
{
    struct Mote { public Transform t; public Vector3 v; public float life, max, size; public float gravity; }

    static Motes _instance;
    readonly List<Mote> _list = new List<Mote>();
    readonly Stack<Transform> _pool = new Stack<Transform>();
    public static Material sparkMaterial, dustMaterial, gasMaterial;
    const int Max = 300;

    static Motes Instance
    {
        get
        {
            if (_instance == null) _instance = new GameObject("Motes").AddComponent<Motes>();
            return _instance;
        }
    }

    /// <summary>Una mota en 'pos' con velocidad 'v' que dura 'life' s y encoge al final.</summary>
    public static void Emit(Vector3 pos, Vector3 v, float life, float size, Material mat, float gravity = 0f)
    {
        if (mat == null || !Application.isPlaying) return;
        var m = Instance;
        if (m._list.Count >= Max) return;
        Transform t;
        if (m._pool.Count > 0) { t = m._pool.Pop(); t.gameObject.SetActive(true); }
        else
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            var mr = go.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            t = go.transform;
            t.SetParent(m.transform, false);
        }
        t.GetComponent<MeshRenderer>().sharedMaterial = mat;
        t.position = pos;
        t.rotation = Random.rotation;
        t.localScale = Vector3.one * size;
        m._list.Add(new Mote { t = t, v = v, life = life, max = life, size = size, gravity = gravity });
    }

    /// <summary>Chispas que saltan de un fuego (aviso del gas, viento que se acerca).</summary>
    public static void Sparks(Vector3 at, int count, Vector3 push = default)
    {
        for (int i = 0; i < count; i++)
            Emit(at + Random.insideUnitSphere * 0.06f, Random.insideUnitSphere * 1.6f + Vector3.up * 1.2f + push, Random.Range(0.25f, 0.6f), Random.Range(0.015f, 0.03f), sparkMaterial, 6f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        for (int i = _list.Count - 1; i >= 0; i--)
        {
            var m = _list[i];
            m.life -= dt;
            if (m.t == null) { _list.RemoveAt(i); continue; }
            if (m.life <= 0f)
            {
                m.t.gameObject.SetActive(false);
                _pool.Push(m.t);
                _list.RemoveAt(i);
                continue;
            }
            m.v += Vector3.down * m.gravity * dt;
            m.t.position += m.v * dt;
            float k = Mathf.Clamp01(m.life / (m.max * 0.4f));
            m.t.localScale = Vector3.one * m.size * k;
            _list[i] = m;
        }
    }
}
