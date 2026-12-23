using System.Collections.Generic;
using ProcGen;
using UnityEngine;

/// <summary>
/// Las salas del mapa para que los monstruos ronden con sentido (2026-12-23, el usuario: "los monstruos hacen un roam un poco raro"):
/// dónde está cada una, en qué piso y a cuáles se llega por pasillos sin cambiar de piso. Se calcula una vez por mapa.
/// </summary>
public class RoamMap
{
    public class Room
    {
        public int module, depth;
        public RoomArea area;
        public bool treasure;
        public readonly List<Room> next = new List<Room>();
    }

    public readonly List<Room> Rooms = new List<Room>();
    static RoamMap _current;
    Layout _layout;

    public static RoamMap Current
    {
        get
        {
            var b = DungeonEvents.Current != null ? DungeonEvents.Current.GetComponent<MapBuilder>() : null;
            if (b == null || b.CurrentLayout == null || b.Instances.Count != b.CurrentLayout.modules.Count) return null;
            if (_current == null || _current._layout != b.CurrentLayout) _current = new RoamMap(b);
            return _current;
        }
    }

    RoamMap(MapBuilder b)
    {
        _layout = b.CurrentLayout;
        int n = _layout.modules.Count;
        var byModule = new Room[n];
        var adj = new List<int>[n];
        for (int m = 0; m < n; m++)
        {
            adj[m] = new List<int>();
            var s = b.Shapes[_layout.modules[m].def];
            if (!s.def.HasTag("Room") || s.Floors != 1) continue;
            byModule[m] = new Room { module = m, depth = _layout.Depth(m), area = RoomArea.Of(b, m), treasure = s.def.HasTag(TreasureRoom.Tag) };
            Rooms.Add(byModule[m]);
        }
        foreach (var l in _layout.links)
        {
            if (l.oneWay || b.Shapes[_layout.modules[l.moduleA].def].Floors != 1 || b.Shapes[_layout.modules[l.moduleB].def].Floors != 1) continue;
            adj[l.moduleA].Add(l.moduleB);
            adj[l.moduleB].Add(l.moduleA);
        }
        // Vecinas: de sala en sala, cruzando solo pasillos.
        foreach (var r in Rooms)
        {
            var seen = new HashSet<int> { r.module };
            var q = new Queue<int>();
            q.Enqueue(r.module);
            while (q.Count > 0)
                foreach (int c in adj[q.Dequeue()])
                {
                    if (!seen.Add(c)) continue;
                    if (byModule[c] != null) r.next.Add(byModule[c]); else q.Enqueue(c);
                }
        }
    }

    /// <summary>La sala donde está 'p' o la más cercana del mismo piso; null si no hay. 'inside' = está dentro.</summary>
    public Room At(Vector3 p, out bool inside, int depth = -1)
    {
        Room best = null;
        float bd = float.PositiveInfinity;
        inside = false;
        foreach (var r in Rooms)
        {
            if (depth >= 0 && r.depth != depth) continue;
            float dy = Mathf.Abs(p.y - r.area.floorY);
            var b = r.area.bounds;
            var q = new Vector3(Mathf.Clamp(p.x, b.min.x, b.max.x), p.y, Mathf.Clamp(p.z, b.min.z, b.max.z));
            float d = (q - p).magnitude + dy * 10f;
            if (d < bd) { bd = d; best = r; }
        }
        inside = best != null && bd < 0.05f + Mathf.Abs(p.y - best.area.floorY) * 10f && Mathf.Abs(p.y - best.area.floorY) < 1.5f;
        return best;
    }
}
