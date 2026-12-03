using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProcGen.EditorTools
{
    /// <summary>Medidas de la estructura de un mapa (solo datos).</summary>
    public struct LayoutStats
    {
        public int rooms, corridors, stairs, loops, singleDoorRooms, farthest;
        public int[] roomsOnFloor;
        public Vector2Int sizeMeters;

        public static LayoutStats Of(Layout layout, IList<ModuleShape> shapes, string roomTag)
        {
            var s = new LayoutStats();
            var perFloor = new List<int>();
            var links = new int[layout.modules.Count];
            foreach (var l in layout.links) { links[l.moduleA]++; links[l.moduleB]++; }
            Vector3Int min = layout.modules[0].cell, max = min;
            for (int m = 0; m < layout.modules.Count; m++)
            {
                var pm = layout.modules[m];
                var shape = shapes[pm.def];
                if (shape.Floors > 1) s.stairs++;
                else if (shape.isCorridor) s.corridors++;
                if (shape.def.HasTag(roomTag))
                {
                    s.rooms++;
                    while (perFloor.Count <= pm.cell.y) perFloor.Add(0);
                    perFloor[pm.cell.y]++;
                    if (m > 0 && links[m] == 1) s.singleDoorRooms++;
                }
                foreach (var c in shape.cells)
                {
                    var w = pm.cell + ProcGrid.Rotate(c, pm.rot);
                    min = Vector3Int.Min(min, w);
                    max = Vector3Int.Max(max, w);
                }
            }
            s.roomsOnFloor = perFloor.ToArray();
            // Conexiones de más sobre las justas para unirlo todo = caminos alternativos.
            s.loops = layout.links.Count - (layout.modules.Count - 1);
            foreach (int d in Populator.Distances(layout)) s.farthest = Mathf.Max(s.farthest, d);
            s.sizeMeters = new Vector2Int(max.x - min.x + 1, max.z - min.z + 1) * Mathf.RoundToInt(ProcGrid.CellSize);
            return s;
        }
    }

    /// <summary>Dibuja un piso del layout visto desde arriba (+Z arriba), sin instanciar nada.</summary>
    public static class LayoutPreview
    {
        public static readonly Color32 Background = new Color32(24, 25, 29, 255);
        public static readonly Color32 StartColor = new Color32(76, 187, 96, 255);
        public static readonly Color32 CorridorColor = new Color32(128, 133, 145, 255);
        public static readonly Color32 ExitColor = new Color32(255, 214, 64, 255);
        static readonly Color32 DoorColor = new Color32(245, 240, 225, 255);
        static readonly Color32 DropColor = new Color32(225, 60, 60, 255);
        /// <summary>Escaleras y escalas.</summary>
        public static readonly Color32 LadderColor = new Color32(70, 200, 255, 255);

        static readonly Color32[] RoomColors =
        {
            new Color32(86, 134, 232, 255), new Color32(236, 138, 66, 255), new Color32(160, 108, 214, 255),
            new Color32(62, 176, 176, 255), new Color32(226, 108, 150, 255), new Color32(184, 152, 100, 255),
            new Color32(128, 160, 60, 255), new Color32(190, 70, 70, 255),
        };

        static readonly Vector3Int[] Dirs =
            { new Vector3Int(0, 0, 1), new Vector3Int(1, 0, 0), new Vector3Int(0, 0, -1), new Vector3Int(-1, 0, 0) };

        /// <summary>Color de un tipo de módulo: el mismo en el dibujo y en la leyenda.</summary>
        public static Color32 ColorOf(IList<ModuleShape> shapes, int def)
        {
            if (def == 0) return StartColor;
            if (shapes[def].isCorridor) return CorridorColor;
            int n = 0;
            for (int i = 1; i < def; i++) if (!shapes[i].isCorridor) n++;
            return RoomColors[n % RoomColors.Length];
        }

        public static Texture2D Draw(Layout layout, IList<ModuleShape> shapes, PopulationPlan plan, int floor, int maxSize = 1400)
        {
            // Los límites son los de todo el mapa, para que el dibujo no se mueva al cambiar de piso.
            var owner = new Dictionary<Vector3Int, int>();
            Vector3Int min = layout.modules[0].cell, max = min;
            for (int m = 0; m < layout.modules.Count; m++)
                foreach (var c in shapes[layout.modules[m].def].cells)
                {
                    var w = layout.modules[m].cell + ProcGrid.Rotate(c, layout.modules[m].rot);
                    owner[w] = m;
                    min = Vector3Int.Min(min, w);
                    max = Vector3Int.Max(max, w);
                }

            int cellsX = max.x - min.x + 2, cellsZ = max.z - min.z + 2;   // media celda de margen a cada lado
            int cell = Mathf.Clamp(maxSize / Mathf.Max(cellsX, cellsZ), 8, 48) / 4 * 4;
            var cv = new Canvas(cellsX * cell, cellsZ * cell);
            int quarter = cell / 4, wall = Mathf.Max(1, cell / 12);
            Vector2Int Center(Vector3Int c) => new Vector2Int((c.x - min.x + 1) * cell, (c.z - min.z + 1) * cell);

            for (int m = 0; m < layout.modules.Count; m++)
            {
                var pm = layout.modules[m];
                var shape = shapes[pm.def];
                Color32 color = ColorOf(shapes, pm.def), edge = Color32.Lerp(color, Background, 0.65f);
                foreach (var local in shape.cells)
                {
                    var w = pm.cell + ProcGrid.Rotate(local, pm.rot);
                    if (w.y != floor) continue;
                    var p = Center(w);
                    int half = shape.isCorridor ? quarter : cell / 2;
                    cv.Box(p, half, half, color);
                    foreach (var d in Dirs)
                    {
                        bool same = owner.TryGetValue(w + d, out int o) && o == m;
                        var side = new Vector2Int(d.x, d.z);
                        if (shape.isCorridor) { if (same) cv.Arm(p, side, quarter, cell / 2, color); }
                        else if (!same) cv.Edge(p, side, cell / 2, wall, edge);
                    }
                }
            }

            foreach (var l in layout.links)
            {
                End(layout, shapes, l.moduleA, l.connA, out var ca, out var da, out var type);
                End(layout, shapes, l.moduleB, l.connB, out var cb, out _, out _);
                if (da.y != 0)   // agujero o escala: marca en los dos pisos
                {
                    var color = type == ConnectorType.Ladder ? LadderColor : DropColor;
                    if (ca.y == floor) cv.Box(Center(ca), quarter, quarter, color);
                    if (cb.y == floor) cv.Box(Center(cb), quarter, quarter, color);
                    continue;
                }
                if (ca.y != floor) continue;
                bool corrA = shapes[layout.modules[l.moduleA].def].isCorridor, corrB = shapes[layout.modules[l.moduleB].def].isCorridor;
                var dir = new Vector2Int(da.x, da.z);
                if (corrA) cv.Arm(Center(ca), dir, quarter, cell / 2, CorridorColor);
                if (corrB) cv.Arm(Center(cb), -dir, quarter, cell / 2, CorridorColor);
                if (corrA && corrB) continue;   // pasillo con pasillo: hueco abierto, sin marca
                int thick = wall + 1;
                cv.Box(Center(ca) + dir * (cell / 2), dir.x != 0 ? thick : quarter, dir.x != 0 ? quarter : thick, DoorColor);
            }

            // Escaleras: peldaños en las celdas que el módulo ocupa también en el piso de arriba o de abajo.
            for (int m = 0; m < layout.modules.Count; m++)
            {
                var pm = layout.modules[m];
                var shape = shapes[pm.def];
                if (shape.Floors < 2) continue;
                foreach (var local in shape.cells)
                {
                    var w = pm.cell + ProcGrid.Rotate(local, pm.rot);
                    if (w.y != floor || !(Owns(w + Vector3Int.up) || Owns(w + Vector3Int.down))) continue;
                    var p = Center(w);
                    bool alongX = Owns(w + Dirs[1]) || Owns(w + Dirs[3]);
                    int half = shape.isCorridor ? quarter : cell / 2, line = Mathf.Max(1, cell / 16);
                    for (int i = -3; i <= 3; i += 2)
                    {
                        int off = i * cell / 8;
                        cv.Box(p + (alongX ? new Vector2Int(off, 0) : new Vector2Int(0, off)), alongX ? line : half, alongX ? half : line, LadderColor);
                    }
                }
                bool Owns(Vector3Int c) => owner.TryGetValue(c, out int o) && o == m;
            }

            Marker(0, Color.white);
            if (plan != null)
                foreach (var e in plan.escapes) Marker(e.module, ExitColor);
            return cv.ToTexture();

            void Marker(int m, Color32 color)
            {
                if (!Middle(layout, shapes, m, floor, Center, out var p)) return;
                cv.Disc(p, cell * 0.36f, Background);
                cv.Disc(p, cell * 0.27f, color);
            }
        }

        static void End(Layout layout, IList<ModuleShape> shapes, int m, int c, out Vector3Int cell, out Vector3Int dir, out ConnectorType type)
        {
            var pm = layout.modules[m];
            var con = shapes[pm.def].connectors[c];
            cell = pm.cell + ProcGrid.Rotate(con.owner, pm.rot);
            dir = ProcGrid.Rotate(con.dir, pm.rot);
            type = con.type;
        }

        /// <summary>Celda del módulo más cercana a su centro en ese piso (en una sala en L, el centro exacto puede caer fuera).</summary>
        static bool Middle(Layout layout, IList<ModuleShape> shapes, int m, int floor, Func<Vector3Int, Vector2Int> center, out Vector2Int best)
        {
            best = default;
            var pts = new List<Vector2Int>();
            foreach (var c in shapes[layout.modules[m].def].cells)
            {
                var w = layout.modules[m].cell + ProcGrid.Rotate(c, layout.modules[m].rot);
                if (w.y == floor) pts.Add(center(w));
            }
            if (pts.Count == 0) return false;
            Vector2 avg = Vector2.zero;
            foreach (var p in pts) avg += (Vector2)p / pts.Count;
            best = pts[0];
            foreach (var p in pts)
                if ((p - avg).sqrMagnitude < (best - avg).sqrMagnitude) best = p;
            return true;
        }

        sealed class Canvas
        {
            readonly int _w, _h;
            readonly Color32[] _px;

            public Canvas(int w, int h)
            {
                _w = w;
                _h = h;
                _px = new Color32[w * h];
                for (int i = 0; i < _px.Length; i++) _px[i] = Background;
            }

            void Fill(int x0, int y0, int x1, int y1, Color32 c)
            {
                for (int y = Mathf.Max(0, y0); y < Mathf.Min(_h, y1); y++)
                    for (int x = Mathf.Max(0, x0); x < Mathf.Min(_w, x1); x++) _px[y * _w + x] = c;
            }

            public void Box(Vector2Int p, int halfX, int halfY, Color32 c) => Fill(p.x - halfX, p.y - halfY, p.x + halfX, p.y + halfY, c);

            /// <summary>Banda desde el centro de la celda hasta su borde.</summary>
            public void Arm(Vector2Int p, Vector2Int d, int half, int length, Color32 c)
            {
                var end = p + d * length;
                int hx = d.x != 0 ? 0 : half, hy = d.x != 0 ? half : 0;
                Fill(Mathf.Min(p.x, end.x) - hx, Mathf.Min(p.y, end.y) - hy, Mathf.Max(p.x, end.x) + hx, Mathf.Max(p.y, end.y) + hy, c);
            }

            /// <summary>Pared en un lado de la celda, por dentro.</summary>
            public void Edge(Vector2Int p, Vector2Int d, int half, int thick, Color32 c)
            {
                if (d.x > 0) Fill(p.x + half - thick, p.y - half, p.x + half, p.y + half, c);
                else if (d.x < 0) Fill(p.x - half, p.y - half, p.x - half + thick, p.y + half, c);
                else if (d.y > 0) Fill(p.x - half, p.y + half - thick, p.x + half, p.y + half, c);
                else Fill(p.x - half, p.y - half, p.x + half, p.y - half + thick, c);
            }

            public void Disc(Vector2Int p, float r, Color32 c)
            {
                int n = Mathf.CeilToInt(r);
                for (int y = -n; y <= n; y++)
                    for (int x = -n; x <= n; x++)
                        if (x * x + y * y <= r * r) Fill(p.x + x, p.y + y, p.x + x + 1, p.y + y + 1, c);
            }

            public Texture2D ToTexture()
            {
                var t = new Texture2D(_w, _h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                t.SetPixels32(_px);
                t.Apply();
                return t;
            }
        }
    }
}
