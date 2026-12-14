using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Tapa algunos agujeros del mapa (DropDown → DropLanding) con un suelo frágil que parece suelo normal y se rompe con
/// una explosión. Determinista (flujo Mix(seed, 8000 + attempt), una tirada por agujero).
/// Solo tapa un agujero si, sin él, se sigue llegando a todo el mapa: nunca hace falta una explosión para avanzar.
/// Los agujeros marcados con Connector.fragileFloor (salas cuyo suelo se hunde entero) salen siempre tapados; los demás, con 'chance'.
/// Va con la estructura del mapa (MapBuilder.Built), antes del NavMesh y de lo demás: la losa es suelo para todos, también
/// para los objetos que se colocan encima (al romperse caen con ella).
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MapBuilder))]
public class FragileFloorPlacer : MonoBehaviour
{
    [Tooltip("Prefab del suelo frágil (PG_FragileFloor). Sin él se usa uno con los valores por defecto.")]
    public FragileFloor prefab;
    [Tooltip("Probabilidad (0-1) de que un agujero normal salga tapado con suelo frágil. Las salas cuyo suelo se hunde entero lo llevan siempre.")]
    [Range(0f, 1f)] public float chance = 0.5f;

    public List<FragileFloor> Floors { get; } = new List<FragileFloor>();

    MapBuilder _builder;

    void OnEnable()
    {
        _builder = GetComponent<MapBuilder>();
        _builder.Built += Place;
    }

    void OnDisable()
    {
        if (_builder != null) _builder.Built -= Place;
    }

    /// <summary>
    /// Qué conexiones del layout (índices) se taparán, solo con datos: lo mismo que hará <see cref="Place"/>.
    /// Sirve para buscar semillas con suelo frágil sin montar el mapa.
    /// </summary>
    public static List<int> Planned(Layout layout, float chance)
    {
        var result = new List<int>();
        if (layout == null) return result;
        var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 8000 + layout.attempt));
        int threshold = Mathf.RoundToInt(chance * 1000f);
        var blocked = new HashSet<int>();
        int all = ReachableCount(layout, blocked);
        for (int i = 0; i < layout.links.Count; i++)
        {
            if (!layout.links[i].oneWay) continue;   // solo agujeros
            int roll = rng.Range(1000);              // siempre se tira: un agujero no cambia a los demás
            if (roll >= threshold && !layout.links[i].fragile) continue;
            blocked.Add(i);
            if (ReachableCount(layout, blocked) < all) { blocked.Remove(i); continue; }   // era el único camino
            result.Add(i);
        }
        return result;
    }

    /// <summary>Cuántos módulos se alcanzan desde el inicial sin pasar por las conexiones 'blocked' (los agujeros solo bajan).</summary>
    public static int ReachableCount(Layout layout, HashSet<int> blocked)
    {
        int n = layout.modules.Count;
        if (n == 0) return 0;
        var adj = new List<int>[n];
        for (int i = 0; i < n; i++) adj[i] = new List<int>();
        for (int i = 0; i < layout.links.Count; i++)
        {
            if (blocked.Contains(i)) continue;
            var l = layout.links[i];
            adj[l.moduleA].Add(l.moduleB);
            if (!l.oneWay) adj[l.moduleB].Add(l.moduleA);
        }
        var seen = new bool[n];
        var queue = new Queue<int>();
        queue.Enqueue(0);
        seen[0] = true;
        int count = 1;
        while (queue.Count > 0)
        {
            int m = queue.Dequeue();
            foreach (int o in adj[m])
                if (!seen[o]) { seen[o] = true; count++; queue.Enqueue(o); }
        }
        return count;
    }

    public void Place(MapBuilder b)
    {
        Clear();
        var layout = b.CurrentLayout;
        if (layout == null) return;
        Physics.SyncTransforms();
        foreach (int i in Planned(layout, chance))
        {
            var l = layout.links[i];
            var con = b.Instances[l.moduleA].GetConnectors()[l.connA];
            if (con.type != ConnectorType.DropDown) continue;
            var host = b.Instances[l.moduleA].transform;
            FragileFloor f;
            if (prefab != null) f = Instantiate(prefab, con.transform.position, host.rotation, host);
            else
            {
                f = new GameObject().AddComponent<FragileFloor>();
                f.transform.SetPositionAndRotation(con.transform.position, host.rotation);
                f.transform.SetParent(host, true);
            }
            f.name = $"FragileFloor_{i:000}";
            f.Id = i;
            f.debrisParent = b.Instances[l.moduleB].transform;
            if (!f.Build())
            {
                Debug.LogWarning($"[Suelo frágil] No se ha podido tapar el agujero de {host.name}.", host);
                Kill(f.gameObject);
                continue;
            }
            Floors.Add(f);
        }
        Physics.SyncTransforms();
    }

    void Clear()
    {
        foreach (var f in Floors)
        {
            if (f == null) continue;
            f.ClearDebris();
            Kill(f.gameObject);
        }
        Floors.Clear();
    }

    static void Kill(GameObject go)
    {
        go.SetActive(false);
        if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
    }
}
