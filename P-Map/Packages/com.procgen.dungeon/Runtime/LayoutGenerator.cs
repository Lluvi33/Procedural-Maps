using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProcGen
{
    [Serializable]
    public class GenerationSettings
    {
        [Tooltip("Módulos que intenta colocar (salas + pasillos).")]
        [Min(1)] public int targetModules = 40;
        [Tooltip("Si sale un mapa con menos módulos, se reintenta con otra semilla derivada.")]
        [Min(1)] public int minModules = 15;
        [Tooltip("Pisos disponibles (0 .. floors-1).")]
        [Min(1)] public int floors = 1;
        [Tooltip("Une huecos que quedan enfrentados para crear bucles.")]
        public bool connectLoops = true;
        [Tooltip("Quita pasillos que no llevan a ninguna parte.")]
        public bool pruneDeadEndCorridors = true;
        public string corridorTag = "Corridor";
        [Tooltip("Con agujeros (solo bajada): exige que desde cualquier módulo se pueda volver al inicio.")]
        public bool requireReturnPath = true;
        [Min(1)] public int maxAttempts = 20;
    }

    /// <summary>Forma de un módulo leída de su prefab (celdas, conectores y slots en espacio local).</summary>
    public sealed class ModuleShape
    {
        public ModuleDefinition def;
        public Vector3Int[] cells;
        public ShapeConnector[] connectors;
        public ShapeSlot[] slots = new ShapeSlot[0];
        public bool isCorridor;
    }

    public struct ShapeSlot
    {
        public SlotType type;
        public Vector3Int cell;
        public string[] tags;
    }

    public struct ShapeConnector
    {
        public Vector3Int owner, dir;
        public ConnectorType type;
        public string[] allowedTags, requiredTags;
    }

    /// <summary>
    /// Genera el layout (solo datos). Determinista: PcgRandom, enteros y listas en orden fijo.
    /// Los HashSet/Dictionary solo se usan para consultar, nunca se recorren para decidir.
    /// </summary>
    public static class LayoutGenerator
    {
        public static List<ModuleShape> BuildShapes(ModuleSet set, string corridorTag)
        {
            var shapes = new List<ModuleShape>();
            foreach (var def in set.GetAll())
            {
                var shape = new ModuleShape { def = def };
                if (def.prefab != null)
                {
                    var root = def.prefab.transform;
                    shape.cells = def.prefab.cells != null ? def.prefab.cells.ToArray() : new Vector3Int[0];
                    var cons = def.prefab.GetConnectors();
                    shape.connectors = new ShapeConnector[cons.Length];
                    for (int i = 0; i < cons.Length; i++)
                        shape.connectors[i] = new ShapeConnector
                        {
                            owner = cons[i].OwnerCell(root),
                            dir = cons[i].LocalDirection(root),
                            type = cons[i].type,
                            allowedTags = cons[i].allowedTags ?? new string[0],
                            requiredTags = cons[i].requiredTags ?? new string[0],
                        };
                    var slots = def.prefab.GetSlots();
                    shape.slots = new ShapeSlot[slots.Length];
                    for (int i = 0; i < slots.Length; i++)
                        shape.slots[i] = new ShapeSlot
                        {
                            type = slots[i].type,
                            cell = ProcGrid.LocalToCell(root.InverseTransformPoint(slots[i].transform.position)),
                            tags = slots[i].tags ?? new string[0],
                        };
                }
                else
                {
                    Debug.LogError($"[ProcGen] '{def.name}' no tiene prefab.");
                    shape.cells = new Vector3Int[0];
                    shape.connectors = new ShapeConnector[0];
                }
                shape.isCorridor = !string.IsNullOrEmpty(corridorTag) && def.HasTag(corridorTag);
                shapes.Add(shape);
            }
            return shapes;
        }

        public static Layout Generate(ModuleSet set, GenerationSettings s, int seed)
        {
            if (set == null || set.startModule == null)
                throw new ArgumentException("[ProcGen] El ModuleSet necesita un módulo inicial.");

            return Generate(BuildShapes(set, s.corridorTag), s, seed, set.version);
        }

        /// <summary>Versión con formas ya preparadas (la usan los tests; shapes[0] = módulo inicial).</summary>
        public static Layout Generate(List<ModuleShape> shapes, GenerationSettings s, int seed, int version)
        {
            foreach (var c in shapes[0].cells)
                if (c.y < 0 || c.y >= s.floors)
                    Debug.LogError($"[ProcGen] El módulo inicial ocupa el piso {c.y}, fuera de 0..{s.floors - 1}. Sube 'floors' o revisa sus celdas.");
            if (shapes[0].connectors.Length == 0)
                Debug.LogError("[ProcGen] El módulo inicial no tiene conectores: el mapa será solo esa sala.");
            Layout best = null;
            for (int attempt = 0; attempt < Mathf.Max(1, s.maxAttempts); attempt++)
            {
                var st = new State(shapes, s);
                st.Run(new PcgRandom(PcgRandom.Mix(seed, attempt)));
                var layout = st.ToLayout();
                layout.seed = seed;
                layout.version = version;
                layout.attempt = attempt;
                if (layout.valid && layout.modules.Count >= s.minModules) return layout;
                if (best == null || Score(layout) > Score(best)) best = layout;
            }
            Debug.LogWarning($"[ProcGen] Semilla {seed}: sin mapa ideal tras {s.maxAttempts} intentos " +
                             $"({best.modules.Count} módulos, válido: {best.valid}). Revisa módulos/reglas.");
            return best;
        }

        static int Score(Layout l) => (l.valid ? 100000 : 0) + l.modules.Count;

        // ------------------------------------------------------------------

        sealed class Placed
        {
            public int shape;
            public Vector3Int pos;
            public int rot;
            public Vector3Int[] worldCells;
            public int[] linkModule;   // -1 = sin conectar
            public int[] linkConn;
            public bool removed;
        }

        sealed class State
        {
            readonly List<ModuleShape> _shapes;
            readonly GenerationSettings _s;
            readonly List<Placed> _placed = new List<Placed>();
            readonly HashSet<Vector3Int> _occupied = new HashSet<Vector3Int>();
            readonly Dictionary<Vector3Int, int> _cellOwner = new Dictionary<Vector3Int, int>();
            readonly List<(int m, int c)> _open = new List<(int, int)>();
            readonly int[] _counts;
            int _alive;

            public State(List<ModuleShape> shapes, GenerationSettings s)
            {
                _shapes = shapes;
                _s = s;
                _counts = new int[shapes.Count];
            }

            public void Run(PcgRandom rng)
            {
                Place(0, Vector3Int.zero, 0);

                while (_alive < _s.targetModules && _open.Count > 0)
                {
                    int i = rng.Range(_open.Count);
                    var (m, c) = _open[i];
                    _open.RemoveAt(i);
                    TryAttach(m, c, rng);
                }

                if (_s.connectLoops) ConnectLoops();
                if (_s.pruneDeadEndCorridors) PruneDeadEnds();
            }

            // ---------- colocación ----------

            int Place(int shapeIdx, Vector3Int pos, int rot)
            {
                var shape = _shapes[shapeIdx];
                var p = new Placed
                {
                    shape = shapeIdx, pos = pos, rot = rot,
                    worldCells = new Vector3Int[shape.cells.Length],
                    linkModule = new int[shape.connectors.Length],
                    linkConn = new int[shape.connectors.Length],
                };
                int idx = _placed.Count;
                for (int i = 0; i < shape.cells.Length; i++)
                {
                    var w = pos + ProcGrid.Rotate(shape.cells[i], rot);
                    p.worldCells[i] = w;
                    _occupied.Add(w);
                    _cellOwner[w] = idx;
                }
                for (int i = 0; i < shape.connectors.Length; i++)
                {
                    p.linkModule[i] = -1;
                    p.linkConn[i] = -1;
                    _open.Add((idx, i));
                }
                _placed.Add(p);
                _counts[shapeIdx]++;
                _alive++;
                return idx;
            }

            void Link(int a, int ca, int b, int cb)
            {
                _placed[a].linkModule[ca] = b; _placed[a].linkConn[ca] = cb;
                _placed[b].linkModule[cb] = a; _placed[b].linkConn[cb] = ca;
            }

            Vector3Int WorldOwner(int m, int c)
            {
                var p = _placed[m];
                return p.pos + ProcGrid.Rotate(_shapes[p.shape].connectors[c].owner, p.rot);
            }

            Vector3Int WorldDir(int m, int c)
            {
                var p = _placed[m];
                return ProcGrid.Rotate(_shapes[p.shape].connectors[c].dir, p.rot);
            }

            bool TryAttach(int m, int c, PcgRandom rng)
            {
                if (_placed[m].linkModule[c] >= 0) return true;
                var a = WorldOwner(m, c);
                var d = WorldDir(m, c);
                var type = _shapes[_placed[m].shape].connectors[c].type;
                if (type == ConnectorType.DropLanding) return false;   // se crece solo hacia abajo: lo de arriba no sería alcanzable
                if (_occupied.Contains(a + d)) return false;   // lo verá ConnectLoops

                // Candidatos en orden aleatorio ponderado (pesos enteros).
                var cand = new List<int>();
                var weights = new List<int>();
                for (int i = 0; i < _shapes.Count; i++)
                {
                    var def = _shapes[i].def;
                    int w = Mathf.RoundToInt(def.weight * 1000f);
                    if (w <= 0 || _shapes[i].connectors.Length == 0) continue;
                    if (def.maxCount >= 0 && _counts[i] >= def.maxCount) continue;
                    cand.Add(i);
                    weights.Add(w);
                }

                while (cand.Count > 0)
                {
                    int total = 0;
                    foreach (var w in weights) total += w;
                    int r = rng.Range(total), k = 0;
                    while (r >= weights[k]) { r -= weights[k]; k++; }
                    int si = cand[k];
                    cand.RemoveAt(k);
                    weights.RemoveAt(k);

                    var shape = _shapes[si];
                    int n = shape.connectors.Length;
                    int c0 = rng.Range(n), r0 = rng.Range(4);
                    for (int kc = 0; kc < n; kc++)
                    {
                        int ci = (c0 + kc) % n;
                        var sc = shape.connectors[ci];
                        if (!Connector.AreCompatible(type, sc.type)) continue;
                        for (int kr = 0; kr < 4; kr++)
                        {
                            int rot = (r0 + kr) % 4;
                            if (ProcGrid.Rotate(sc.dir, rot) != -d) continue;
                            var pos = a + d - ProcGrid.Rotate(sc.owner, rot);
                            if (!Fits(shape, pos, rot)) continue;
                            if (!RulesOk(m, c, si, ci)) continue;
                            int idx = Place(si, pos, rot);
                            Link(m, c, idx, ci);
                            return true;
                        }
                    }
                }
                return false;
            }

            bool Fits(ModuleShape shape, Vector3Int pos, int rot)
            {
                if (!shape.def.IsFloorAllowed(pos.y)) return false;
                foreach (var cell in shape.cells)
                {
                    var w = pos + ProcGrid.Rotate(cell, rot);
                    if (w.y < 0 || w.y >= _s.floors || _occupied.Contains(w)) return false;
                }
                return true;
            }

            bool RulesOk(int parent, int pc, int candShape, int cc)
            {
                var pShape = _shapes[_placed[parent].shape];
                var pDef = pShape.def;
                var cDef = _shapes[candShape].def;
                var pCon = pShape.connectors[pc];
                var cCon = _shapes[candShape].connectors[cc];

                if (!TagsOk(pCon, cDef) || !TagsOk(cCon, pDef)) return false;
                if (cDef.HasAnyTag(pDef.forbiddenNeighborTags) || pDef.HasAnyTag(cDef.forbiddenNeighborTags)) return false;

                int md = cDef.minDistanceSameType;
                if (md > 1 && WithinDistance(parent, candShape, md - 2)) return false;
                return true;
            }

            static bool TagsOk(ShapeConnector con, ModuleDefinition neighbor)
            {
                if (con.allowedTags.Length > 0 && !neighbor.HasAnyTag(con.allowedTags)) return false;
                foreach (var t in con.requiredTags)
                    if (!neighbor.HasTag(t)) return false;
                return true;
            }

            /// <summary>¿Hay un módulo de forma 'shape' a 'maxDist' saltos o menos de 'start'?</summary>
            bool WithinDistance(int start, int shape, int maxDist)
            {
                var dist = new int[_placed.Count];
                for (int i = 0; i < dist.Length; i++) dist[i] = -1;
                var queue = new List<int> { start };
                dist[start] = 0;
                for (int qi = 0; qi < queue.Count; qi++)
                {
                    int m = queue[qi];
                    if (_placed[m].shape == shape) return true;
                    if (dist[m] >= maxDist) continue;
                    foreach (int nb in _placed[m].linkModule)
                        if (nb >= 0 && dist[nb] < 0) { dist[nb] = dist[m] + 1; queue.Add(nb); }
                }
                return false;
            }

            // ---------- bucles y limpieza ----------

            void ConnectLoops()
            {
                for (int m = 0; m < _placed.Count; m++)
                {
                    var shape = _shapes[_placed[m].shape];
                    for (int c = 0; c < shape.connectors.Length; c++)
                    {
                        if (_placed[m].linkModule[c] >= 0) continue;
                        var target = WorldOwner(m, c) + WorldDir(m, c);
                        if (!_cellOwner.TryGetValue(target, out int other) || other == m) continue;
                        var oShape = _shapes[_placed[other].shape];
                        for (int oc = 0; oc < oShape.connectors.Length; oc++)
                        {
                            if (_placed[other].linkModule[oc] >= 0) continue;
                            if (WorldOwner(other, oc) != target || WorldDir(other, oc) != -WorldDir(m, c)) continue;
                            if (!Connector.AreCompatible(shape.connectors[c].type, oShape.connectors[oc].type)) continue;
                            if (!TagsOk(shape.connectors[c], oShape.def) || !TagsOk(oShape.connectors[oc], shape.def)) continue;
                            if (shape.def.HasAnyTag(oShape.def.forbiddenNeighborTags) || oShape.def.HasAnyTag(shape.def.forbiddenNeighborTags)) continue;
                            Link(m, c, other, oc);
                            break;
                        }
                    }
                }
            }

            void PruneDeadEnds()
            {
                bool changed = true;
                while (changed)
                {
                    changed = false;
                    for (int m = 1; m < _placed.Count; m++)   // el 0 (inicio) nunca se quita
                    {
                        var p = _placed[m];
                        if (p.removed || !_shapes[p.shape].isCorridor) continue;
                        int links = 0;
                        foreach (int nb in p.linkModule) if (nb >= 0) links++;
                        if (links > 1) continue;

                        for (int c = 0; c < p.linkModule.Length; c++)
                        {
                            int nb = p.linkModule[c];
                            if (nb < 0) continue;
                            int nc = p.linkConn[c];
                            _placed[nb].linkModule[nc] = -1;
                            _placed[nb].linkConn[nc] = -1;
                            p.linkModule[c] = -1;
                            p.linkConn[c] = -1;
                        }
                        foreach (var w in p.worldCells) { _occupied.Remove(w); _cellOwner.Remove(w); }
                        p.removed = true;
                        _counts[p.shape]--;
                        _alive--;
                        changed = true;
                    }
                }
            }

            // ---------- salida ----------

            /// <summary>Por esta conexión, ¿se puede pasar de m a su vecino? (un DropLanding solo recibe)</summary>
            bool CanTraverse(int m, int c) =>
                _shapes[_placed[m].shape].connectors[c].type != ConnectorType.DropLanding;

            /// <summary>Todo alcanzable desde el inicio y, si se exige, todo con camino de vuelta al inicio.</summary>
            bool Validate()
            {
                int n = _placed.Count;
                var fwd = new bool[n];
                var back = new bool[n];
                var q = new List<int> { 0 };
                fwd[0] = true;
                for (int i = 0; i < q.Count; i++)
                {
                    var p = _placed[q[i]];
                    for (int c = 0; c < p.linkModule.Length; c++)
                    {
                        int nb = p.linkModule[c];
                        if (nb >= 0 && !fwd[nb] && CanTraverse(q[i], c)) { fwd[nb] = true; q.Add(nb); }
                    }
                }
                q.Clear(); q.Add(0);
                back[0] = true;
                for (int i = 0; i < q.Count; i++)
                {
                    var p = _placed[q[i]];
                    for (int c = 0; c < p.linkModule.Length; c++)
                    {
                        int nb = p.linkModule[c];
                        // arista nb → q[i]: el vecino debe poder cruzar su propio conector
                        if (nb >= 0 && !back[nb] && CanTraverse(nb, p.linkConn[c])) { back[nb] = true; q.Add(nb); }
                    }
                }
                for (int m = 0; m < n; m++)
                {
                    if (_placed[m].removed) continue;
                    if (!fwd[m]) return false;
                    if (_s.requireReturnPath && !back[m]) return false;
                }
                return true;
            }

            public Layout ToLayout()
            {
                var layout = new Layout { valid = Validate() };
                var remap = new int[_placed.Count];
                for (int m = 0; m < _placed.Count; m++)
                {
                    if (_placed[m].removed) { remap[m] = -1; continue; }
                    remap[m] = layout.modules.Count;
                    layout.modules.Add(new PlacedModule { def = _placed[m].shape, cell = _placed[m].pos, rot = _placed[m].rot });
                }
                for (int m = 0; m < _placed.Count; m++)
                {
                    var p = _placed[m];
                    if (p.removed) continue;
                    for (int c = 0; c < p.linkModule.Length; c++)
                    {
                        int nb = p.linkModule[c];
                        if (nb < 0)
                            layout.plugs.Add(new ConnectorRef { module = remap[m], conn = c });
                        else if (nb > m || (nb == m && p.linkConn[c] > c))
                        {
                            bool aCan = CanTraverse(m, c), bCan = CanTraverse(nb, p.linkConn[c]);
                            var link = new ModuleLink { moduleA = remap[m], connA = c, moduleB = remap[nb], connB = p.linkConn[c], oneWay = aCan != bCan };
                            if (!aCan)   // sentido único: A es siempre el lado desde el que se cae
                                link = new ModuleLink { moduleA = link.moduleB, connA = link.connB, moduleB = link.moduleA, connB = link.connA, oneWay = true };
                            layout.links.Add(link);
                        }
                    }
                }
                return layout;
            }
        }
    }
}
