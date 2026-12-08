using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProcGen
{
    [Serializable]
    public class GenerationSettings
    {
        [Tooltip("Habitaciones que debe tener el mapa, contando la inicial. 0 = sin número fijo (mandan targetModules y minModules).")]
        [Min(0)] public int targetRooms = 0;
        [Tooltip("Cantidad de pasillos. 100 = normal; menos = habitaciones más juntas; más = recorridos más largos.")]
        [Range(25, 300)] public int corridorPercent = 100;
        [Tooltip("Módulos que intenta colocar (salas + pasillos). Solo si targetRooms = 0.")]
        [Min(1)] public int targetModules = 40;
        [Tooltip("Si sale un mapa con menos módulos, se reintenta con otra semilla derivada. Solo si targetRooms = 0.")]
        [Min(1)] public int minModules = 15;
        [Tooltip("Pisos (0 .. floors-1). Con más de uno y módulos de escalera, todos tendrán habitaciones.")]
        [Min(1)] public int floors = 1;
        [Tooltip("Une huecos que quedan enfrentados para crear bucles.")]
        public bool connectLoops = true;
        [Tooltip("Quita pasillos que no llevan a ninguna parte.")]
        public bool pruneDeadEndCorridors = true;
        public string corridorTag = "Corridor";
        public string roomTag = "Room";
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

        /// <summary>Pisos que ocupa de alto (una escalera, 2).</summary>
        public int Floors
        {
            get
            {
                if (cells.Length == 0) return 1;
                int min = cells[0].y, max = min;
                foreach (var c in cells) { min = Mathf.Min(min, c.y); max = Mathf.Max(max, c.y); }
                return max - min + 1;
            }
        }

        /// <summary>Permite cambiar de piso: escalera, o conector vertical.</summary>
        public bool ChangesFloor
        {
            get
            {
                foreach (var c in connectors) if (c.dir.y != 0) return true;
                return Floors > 1;
            }
        }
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

        /// <summary>Versión con formas ya preparadas (la usan los tests y la ventana del generador; shapes[0] = módulo inicial).</summary>
        public static Layout Generate(List<ModuleShape> shapes, GenerationSettings s, int seed, int version, bool warn = true)
        {
            foreach (var c in shapes[0].cells)
                if (c.y < 0 || c.y >= s.floors)
                    Debug.LogError($"[ProcGen] El módulo inicial ocupa el piso {c.y}, fuera de 0..{s.floors - 1}. Sube 'floors' o revisa sus celdas.");
            if (shapes[0].connectors.Length == 0)
                Debug.LogError("[ProcGen] El módulo inicial no tiene conectores: el mapa será solo esa sala.");
            Layout best = null;
            int bestScore = 0;
            int needed = s.targetRooms > 0 ? s.targetRooms : s.minModules;
            for (int attempt = 0; attempt < Mathf.Max(1, s.maxAttempts); attempt++)
            {
                var st = new State(shapes, s);
                st.Run(new PcgRandom(PcgRandom.Mix(seed, attempt)));
                var layout = st.ToLayout();
                layout.seed = seed;
                layout.version = version;
                layout.attempt = attempt;
                int size = s.targetRooms > 0 ? st.Rooms : layout.modules.Count;
                bool floorsOk = st.FloorsOk();
                if (layout.valid && size >= needed && floorsOk) return layout;
                int score = (layout.valid ? 100000 : 0) + (floorsOk ? 50000 : 0) + size;
                if (best == null || score > bestScore) { best = layout; bestScore = score; }
            }
            if (warn) Debug.LogWarning($"[ProcGen] Semilla {seed}: sin mapa ideal tras {s.maxAttempts} intentos " +
                             $"({best.modules.Count} módulos, válido: {best.valid}). Revisa módulos/reglas.");
            return best;
        }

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
            const int SeekFloorBoost = 4;

            readonly List<ModuleShape> _shapes;
            readonly GenerationSettings _s;
            readonly List<Placed> _placed = new List<Placed>();
            readonly HashSet<Vector3Int> _occupied = new HashSet<Vector3Int>();
            readonly Dictionary<Vector3Int, int> _cellOwner = new Dictionary<Vector3Int, int>();
            readonly List<(int m, int c)> _open = new List<(int, int)>();
            readonly int[] _counts;
            readonly int[] _floorsTall;
            readonly int[] _roomsOnFloor;
            readonly int[] _sizeOnFloor;    // lo que se reparte entre pisos: habitaciones o, si no hay número fijo, módulos
            readonly bool _multiFloor;      // hay más de un piso y módulos para cambiar de uno a otro
            readonly int _minRoomsOnFloor, _maxSizeOnFloor;
            int _alive;
            bool _holePass;   // en HolePass el tope de tamaño por piso no cuenta (el piso ya está hecho)

            /// <summary>Habitaciones colocadas, contando la inicial. La limpieza final solo quita pasillos, así que no cambia.</summary>
            public int Rooms { get; private set; }

            public State(List<ModuleShape> shapes, GenerationSettings s)
            {
                _shapes = shapes;
                _s = s;
                _counts = new int[shapes.Count];
                _floorsTall = new int[shapes.Count];
                _roomsOnFloor = new int[s.floors];
                _sizeOnFloor = new int[s.floors];
                for (int i = 0; i < shapes.Count; i++)
                {
                    _floorsTall[i] = shapes[i].Floors;
                    if (s.floors > 1 && shapes[i].ChangesFloor) _multiFloor = true;
                }
                _minRoomsOnFloor = Mathf.Max(1, s.targetRooms / (2 * s.floors));
                _maxSizeOnFloor = int.MaxValue;
                if (_multiFloor)
                {
                    // Cada piso admite como mucho un 25 % más de lo que le toca, y siempre dejando sitio para el mínimo de otro:
                    // al llenarse, hay que subir o bajar.
                    int size = s.targetRooms > 0 ? s.targetRooms : s.targetModules;
                    int share = (size + s.floors - 1) / s.floors, min = Mathf.Max(1, size / (2 * s.floors));
                    _maxSizeOnFloor = Mathf.Max(share, Mathf.Min((share * 5 + 3) / 4, (size - min) / (s.floors - 1)));
                }
            }

            /// <summary>Con varios pisos, ninguno se queda vacío: como mínimo, la mitad de las habitaciones que le tocan.</summary>
            public bool FloorsOk()
            {
                if (!_multiFloor || (_s.targetRooms > 0 && _s.targetRooms < _s.floors)) return true;
                foreach (int n in _roomsOnFloor) if (n < _minRoomsOnFloor) return false;
                return true;
            }

            bool SomeFloorEmpty()
            {
                if (_multiFloor) foreach (int rooms in _roomsOnFloor) if (rooms == 0) return true;
                return false;
            }

            bool CountsForFloor(int shape) =>
                _s.targetRooms > 0 ? _shapes[shape].def.HasTag(_s.roomTag) : _floorsTall[shape] == 1;

            public void Run(PcgRandom rng)
            {
                Place(0, Vector3Int.zero, 0);

                // Por habitaciones, el tope de módulos es solo un seguro para no crecer sin fin.
                int maxModules = _s.targetRooms > 0 ? 50 + _s.targetRooms * 20 : _s.targetModules;
                // Salas con agujero: se ponen al final, cuando ya existe el piso de abajo (ver HolePass). Con número fijo de
                // habitaciones se les guarda sitio (sala + aterrizaje por piso) y lo que no se use se crece después.
                var holeShapes = HoleShapes();
                int reserve = _s.targetRooms > 0 && holeShapes.Count > 0 ? Mathf.Min(2 * (_s.floors - 1), _s.targetRooms / 4) : 0;
                Grow(rng, maxModules, _s.targetRooms - reserve);
                if (holeShapes.Count > 0)
                {
                    _holePass = true;
                    HolePass(holeShapes, rng);
                    _holePass = false;
                    if (reserve > 0) Grow(rng, maxModules, _s.targetRooms);
                }

                if (_s.connectLoops) ConnectLoops();
                if (_s.pruneDeadEndCorridors) PruneDeadEnds();
            }

            void Grow(PcgRandom rng, int maxModules, int roomCap)
            {
                // Sin número fijo, se alarga un poco si algún piso sigue sin habitaciones.
                while ((_alive < maxModules || (_alive < maxModules * 2 && SomeFloorEmpty())) && _open.Count > 0 && (_s.targetRooms <= 0 || Rooms < roomCap))
                {
                    int i = rng.Range(_open.Count);
                    var (m, c) = _open[i];
                    _open.RemoveAt(i);
                    TryAttach(m, c, rng);
                }
            }

            /// <summary>Formas con un solo agujero que pueden salir (con más de un piso).</summary>
            List<int> HoleShapes()
            {
                var list = new List<int>();
                if (!_multiFloor) return list;
                for (int i = 0; i < _shapes.Count; i++)
                    if (_shapes[i].def.weight > 0f && CountDropDowns(_shapes[i]) == 1 && _floorsTall[i] <= _s.floors) list.Add(i);
                return list;
            }

            /// <summary>
            /// Tras crecer, en cada piso con otro debajo: con probabilidad = peso de la sala con agujero (máx. 1), busca un hueco libre
            /// de ese piso donde quepa, con su sala de aterrizaje debajo pegada por una puerta a algo del piso de abajo (FindLanding).
            /// Así hay muchos más sitios que mientras crece, cuando el piso de abajo aún está vacío.
            /// </summary>
            void HolePass(List<int> holeShapes, PcgRandom rng)
            {
                var spots = new List<(int m, int c)>();
                for (int y = _s.floors - 1; y >= 1; y--)
                {
                    int hs = holeShapes[rng.Range(holeShapes.Count)];
                    var def = _shapes[hs].def;
                    if (rng.Range(1000) >= Mathf.RoundToInt(Mathf.Min(1f, def.weight) * 1000f)) continue;
                    if (def.maxCount >= 0 && _counts[hs] >= def.maxCount) continue;
                    if (_s.targetRooms > 0 && Rooms + 2 > _s.targetRooms) return;
                    spots.Clear();
                    for (int m = 0; m < _placed.Count; m++)
                    {
                        if (_placed[m].removed) continue;
                        var conns = _shapes[_placed[m].shape].connectors;
                        for (int c = 0; c < conns.Length; c++)
                        {
                            if (_placed[m].linkModule[c] >= 0) continue;
                            if (conns[c].type == ConnectorType.DropDown || conns[c].type == ConnectorType.DropLanding) continue;
                            var a = WorldOwner(m, c);
                            if (a.y != y || _occupied.Contains(a + WorldDir(m, c))) continue;
                            spots.Add((m, c));
                        }
                    }
                    int k0 = spots.Count > 0 ? rng.Range(spots.Count) : 0;
                    for (int k = 0; k < spots.Count; k++)
                    {
                        var (m, c) = spots[(k0 + k) % spots.Count];
                        if (TryShape(m, c, hs, rng)) break;
                    }
                }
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
                if (shape.def.HasTag(_s.roomTag))
                {
                    Rooms++;
                    if (pos.y >= 0 && pos.y < _s.floors) _roomsOnFloor[pos.y]++;
                }
                if (pos.y >= 0 && pos.y < _s.floors && CountsForFloor(shapeIdx)) _sizeOnFloor[pos.y]++;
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

                // Mientras quede algún piso sin habitaciones, lo que cambia de piso sale más.
                bool seekFloor = SomeFloorEmpty();

                // Candidatos en orden aleatorio ponderado (pesos enteros).
                var cand = new List<int>();
                var weights = new List<int>();
                for (int i = 0; i < _shapes.Count; i++)
                {
                    var def = _shapes[i].def;
                    int w = Mathf.RoundToInt(def.weight * 1000f);
                    if (_floorsTall[i] > 1) { if (seekFloor) w *= SeekFloorBoost; }
                    else if (_shapes[i].isCorridor) w = w * _s.corridorPercent / 100;
                    if (w <= 0 || _shapes[i].connectors.Length == 0) continue;
                    if (_floorsTall[i] > _s.floors) continue;   // con un solo piso, las escaleras ni se sortean: no cambian los mapas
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

                    if (TryShape(m, c, si, rng)) return true;
                }
                return false;
            }

            /// <summary>Intenta colgar la forma 'si' del hueco (m, c). La sala con agujero va con su sala de aterrizaje.</summary>
            bool TryShape(int m, int c, int si, PcgRandom rng)
            {
                var a = WorldOwner(m, c);
                var d = WorldDir(m, c);
                var type = _shapes[_placed[m].shape].connectors[c].type;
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
                        if (!Fits(si, pos, rot, type == ConnectorType.DropDown)) continue;
                        if (!RulesOk(m, c, si, ci)) continue;
                        // Sala con agujero: solo si debajo cabe ya su sala de aterrizaje, pegada por una puerta al resto del piso
                        // (así quien cae puede volver). Se ponen las dos a la vez.
                        Landing landing = default;
                        bool hasHole = HasDropDown(shape);
                        if (hasHole)
                        {
                            if (_s.targetRooms > 0 && Rooms + 2 > _s.targetRooms) continue;   // no caben las dos
                            if (!FindLanding(si, pos, rot, rng, out landing)) continue;
                        }
                        int idx = Place(si, pos, rot);
                        Link(m, c, idx, ci);
                        if (hasHole)
                        {
                            int li = Place(landing.shape, landing.pos, landing.rot);
                            Link(idx, landing.holeConn, li, landing.conn);
                            Link(li, landing.doorConn, landing.neighbor, landing.neighborConn);
                        }
                        return true;
                    }
                }
                return false;
            }

            /// <param name="underHole">Se cuelga de un agujero: la sala de aterrizaje no cuenta para el tope de tamaño del piso.</param>
            bool Fits(int shapeIdx, Vector3Int pos, int rot, bool underHole = false)
            {
                var shape = _shapes[shapeIdx];
                if (!shape.def.IsFloorAllowed(pos.y)) return false;
                if (HoleIntoVoid(shape, pos, rot)) return false;
                if (!underHole && !_holePass && pos.y >= 0 && pos.y < _s.floors && _sizeOnFloor[pos.y] >= _maxSizeOnFloor && CountsForFloor(shapeIdx)) return false;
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

            struct Landing
            {
                public int shape, rot, conn, holeConn, doorConn, neighbor, neighborConn;
                public Vector3Int pos;
            }

            static bool HasDropDown(ModuleShape shape)
            {
                foreach (var c in shape.connectors) if (c.type == ConnectorType.DropDown) return true;
                return false;
            }

            /// <summary>
            /// Para una sala con agujero que se pondría en (pos, rot): una sala con DropLanding que quepa justo debajo del agujero
            /// y tenga una puerta enfrentada a un hueco libre de un módulo ya puesto. Una sola sala con agujero por agujero (el primero).
            /// </summary>
            bool FindLanding(int holeShape, Vector3Int pos, int rot, PcgRandom rng, out Landing best)
            {
                best = default;
                var hs = _shapes[holeShape];
                int hk = -1;
                for (int k = 0; k < hs.connectors.Length; k++) if (hs.connectors[k].type == ConnectorType.DropDown) { hk = k; break; }
                if (hk < 0 || hs.connectors.Length > 0 && CountDropDowns(hs) > 1) return false;
                var a = pos + ProcGrid.Rotate(hs.connectors[hk].owner, rot);
                var d = ProcGrid.Rotate(hs.connectors[hk].dir, rot);
                var holeCells = new HashSet<Vector3Int>();
                foreach (var cell in hs.cells) holeCells.Add(pos + ProcGrid.Rotate(cell, rot));

                int n = _shapes.Count, s0 = rng.Range(n), r0 = rng.Range(4);
                for (int ks = 0; ks < n; ks++)
                {
                    int si = (s0 + ks) % n;
                    var shape = _shapes[si];
                    if (shape.def.weight <= 0f || (shape.def.maxCount >= 0 && _counts[si] >= shape.def.maxCount)) continue;
                    for (int ci = 0; ci < shape.connectors.Length; ci++)
                    {
                        if (shape.connectors[ci].type != ConnectorType.DropLanding) continue;
                        for (int kr = 0; kr < 4; kr++)
                        {
                            int r = (r0 + kr) % 4;
                            if (ProcGrid.Rotate(shape.connectors[ci].dir, r) != -d) continue;
                            var lpos = a + d - ProcGrid.Rotate(shape.connectors[ci].owner, r);
                            if (!Fits(si, lpos, r, true)) continue;
                            bool overlap = false;
                            foreach (var cell in shape.cells) if (holeCells.Contains(lpos + ProcGrid.Rotate(cell, r))) overlap = true;
                            if (overlap) continue;
                            if (hs.def.HasAnyTag(shape.def.forbiddenNeighborTags) || shape.def.HasAnyTag(hs.def.forbiddenNeighborTags)) continue;
                            // Una puerta de la sala de abajo enfrentada a un hueco libre de algo ya puesto.
                            for (int dc = 0; dc < shape.connectors.Length; dc++)
                            {
                                var sc = shape.connectors[dc];
                                if (sc.type == ConnectorType.DropLanding || sc.type == ConnectorType.DropDown) continue;
                                var w = lpos + ProcGrid.Rotate(sc.owner, r);
                                var wd = ProcGrid.Rotate(sc.dir, r);
                                if (!_cellOwner.TryGetValue(w + wd, out int other)) continue;
                                var os = _shapes[_placed[other].shape];
                                for (int oc = 0; oc < os.connectors.Length; oc++)
                                {
                                    if (_placed[other].linkModule[oc] >= 0) continue;
                                    if (WorldOwner(other, oc) != w + wd || WorldDir(other, oc) != -wd) continue;
                                    if (!Connector.AreCompatible(sc.type, os.connectors[oc].type)) continue;
                                    if (!TagsOk(sc, os.def) || !TagsOk(os.connectors[oc], shape.def)) continue;
                                    if (shape.def.HasAnyTag(os.def.forbiddenNeighborTags) || os.def.HasAnyTag(shape.def.forbiddenNeighborTags)) continue;
                                    best = new Landing { shape = si, pos = lpos, rot = r, conn = ci, holeConn = hk, doorConn = dc, neighbor = other, neighborConn = oc };
                                    return true;
                                }
                            }
                        }
                    }
                }
                return false;
            }

            static int CountDropDowns(ModuleShape shape)
            {
                int n = 0;
                foreach (var c in shape.connectors) if (c.type == ConnectorType.DropDown) n++;
                return n;
            }

            /// <summary>
            /// Regla inviolable: un agujero (DropDown) nunca puede dar al vacío. Su celda de destino tiene que estar dentro de los pisos,
            /// así que el piso más bajo (0) no tiene agujeros. Si el agujero no llega a enlazarse, lo tapa el verticalPlugPrefab.
            /// </summary>
            static bool HoleIntoVoid(ModuleShape shape, Vector3Int pos, int rot)
            {
                foreach (var c in shape.connectors)
                {
                    if (c.type != ConnectorType.DropDown) continue;
                    var target = pos + ProcGrid.Rotate(c.owner, rot) + ProcGrid.Rotate(c.dir, rot);
                    if (target.y < 0) return true;
                }
                return false;
            }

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
                    if (HoleIntoVoid(_shapes[_placed[m].shape], _placed[m].pos, _placed[m].rot)) return false;   // nunca (el inicial no pasa por Fits)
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
