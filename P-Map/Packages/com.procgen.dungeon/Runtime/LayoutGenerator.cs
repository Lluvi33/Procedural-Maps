using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProcGen
{
    public enum LayoutStyle
    {
        Planned,   // salas en una rejilla unidas por pasillos rectos de una pieza (2026-12-14): parece una mazmorra
        Organic    // el de antes: crece al azar desde cualquier hueco (sale un laberinto)
    }

    [Serializable]
    public class GenerationSettings
    {
        [Tooltip("Planned: salas en una rejilla unidas por pasillos rectos, con bucles y salas de paso en los pasillos. Organic: el de antes.")]
        public LayoutStyle style = LayoutStyle.Planned;
        [Tooltip("Planned: parte de las uniones que sobran tras unirlo todo que se ponen igualmente (bucles; 0 = árbol, sin bucles).")]
        [Range(0f, 1f)] public float loopChance = 0.6f;
        [Tooltip("Planned: parte de las habitaciones que van en medio de un pasillo (salas de paso; si no caben, a un lado); el resto, en la rejilla.")]
        [Range(0f, 0.6f)] public float sideRoomShare = 0.3f;
        [Tooltip("Habitaciones que debe tener el mapa, contando la inicial. 0 = sin número fijo (mandan targetModules y minModules).")]
        [Min(0)] public int targetRooms = 0;
        [Tooltip("Cantidad de pasillos. 100 = normal; menos = habitaciones más juntas; más = recorridos más largos.")]
        [Range(25, 300)] public int corridorPercent = 100;
        [Tooltip("Módulos que intenta colocar (salas + pasillos). Solo si targetRooms = 0.")]
        [Min(1)] public int targetModules = 40;
        [Tooltip("Si sale un mapa con menos módulos, se reintenta con otra semilla derivada. Solo si targetRooms = 0.")]
        [Min(1)] public int minModules = 15;
        [Tooltip("Pisos de la mazmorra, sin contar la entrada. Se empieza arriba y se baja; todos tienen habitaciones.")]
        [Min(1)] public int depth = 3;
        [Tooltip("Arriba del todo, una sala de entrada sola, con una escalera que baja al primer piso (2026-12-23). Solo con estilo Planned.")]
        public bool entrance = true;
        /// <summary>Niveles en total, contando la entrada. Ponerlo a 1 deja un solo piso sin entrada; a más, entrada y el resto.</summary>
        public int floors
        {
            get => Mathf.Max(1, depth) + (entrance ? 1 : 0);
            set { entrance = value > 1; depth = Mathf.Max(1, entrance ? value - 1 : 1); }
        }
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
        public bool alignLanding;   // agujero grande: aterrizaje con el mismo giro (ver Connector.alignLanding)
        public bool fragileFloor;   // agujero que empieza siempre tapado (ver Connector.fragileFloor)
    }

    /// <summary>
    /// Genera el layout (solo datos). Determinista: PcgRandom, enteros y listas en orden fijo.
    /// Los HashSet/Dictionary solo se usan para consultar, nunca se recorren para decidir.
    /// </summary>
    public static partial class LayoutGenerator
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
                            alignLanding = cons[i].alignLanding,
                            fragileFloor = cons[i].fragileFloor,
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
                if (layout.valid && size >= needed && floorsOk && st.TreasureOk) return layout;
                int score = (layout.valid ? 100000 : 0) + (floorsOk ? 50000 : 0) + (st.TreasureOk ? 20000 : 0) + size;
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

        sealed partial class State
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
                for (int y = 0; y < _roomsOnFloor.Length; y++)
                    if (_roomsOnFloor[y] < (_s.entrance && y == _roomsOnFloor.Length - 1 ? 1 : _minRoomsOnFloor)) return false;   // la entrada es una sala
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
                if (_s.style == LayoutStyle.Planned)
                {
                    int planned = RunPlanned(rng);   // 1 bien, 0 no ha salido (se reintenta), -1 el set no tiene sus piezas
                    if (planned >= 0) { _failed = planned == 0; return; }
                }
                Place(0, new Vector3Int(0, _s.floors - 1, 0), 0);   // arriba: se baja

                // Por habitaciones, el tope de módulos es solo un seguro para no crecer sin fin.
                int maxModules = _s.targetRooms > 0 ? 50 + _s.targetRooms * 20 : _s.targetModules;
                // Salas con agujero: se ponen al final, cuando ya existe el piso de abajo (ver HolePass). Con número fijo de
                // habitaciones se les guarda sitio (sala + aterrizaje por piso) y lo que no se use se crece después.
                // Dos grupos: suelos que se hunden enteros (primero: son los más grandes) y agujeros a la vista.
                var fragileShapes = HoleShapes(true);
                var holeShapes = HoleShapes(false);
                int groups = (fragileShapes.Count > 0 ? 1 : 0) + (holeShapes.Count > 0 ? 1 : 0);
                int reserve = _s.targetRooms > 0 ? Mathf.Min(2 * groups * (_s.floors - 1), _s.targetRooms / 4) : 0;
                Grow(rng, maxModules, _s.targetRooms - reserve);
                if (groups > 0)
                {
                    _holePass = true;
                    if (fragileShapes.Count > 0) HolePass(fragileShapes, rng, true);
                    if (holeShapes.Count > 0) HolePass(holeShapes, rng, false);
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

            /// <summary>Formas con un solo agujero que pueden salir (con más de un piso): con suelo frágil siempre, o las demás.</summary>
            List<int> HoleShapes(bool fragile)
            {
                var list = new List<int>();
                if (!_multiFloor) return list;
                for (int i = 0; i < _shapes.Count; i++)
                    if (_shapes[i].def.weight > 0f && CountDropDowns(_shapes[i]) == 1 && _floorsTall[i] <= _s.floors
                        && HasFragileFloor(_shapes[i]) == fragile) list.Add(i);
                return list;
            }

            /// <summary>
            /// Tras crecer, en cada piso con otro debajo: con probabilidad = peso de la sala con agujero (máx. 1), busca un hueco libre
            /// de ese piso donde quepa, con su sala de aterrizaje debajo pegada por una puerta a algo del piso de abajo (FindLanding).
            /// Así hay muchos más sitios que mientras crece, cuando el piso de abajo aún está vacío.
            /// </summary>
            /// <param name="tryAll">Si la sala sorteada no cabe, prueba con las demás (una como mucho por piso).</param>
            void HolePass(List<int> holeShapes, PcgRandom rng, bool tryAll)
            {
                var spots = new List<(int m, int c)>();
                var left = new List<int>();
                for (int y = _s.floors - 1; y >= 1; y--)
                {
                    left.Clear();
                    left.AddRange(holeShapes);
                    while (left.Count > 0)
                    {
                        int pick = rng.Range(left.Count);
                        int hs = left[pick];
                        left.RemoveAt(pick);
                        if (_s.targetRooms > 0 && Rooms + 2 > _s.targetRooms) return;
                        if (PlaceHole(hs, y, spots, rng) || !tryAll) break;
                    }
                }
            }

            /// <summary>Intenta poner la sala con agujero 'hs' en el piso y (con probabilidad = su peso).</summary>
            bool PlaceHole(int hs, int y, List<(int m, int c)> spots, PcgRandom rng)
            {
                var def = _shapes[hs].def;
                if (rng.Range(1000) >= Mathf.RoundToInt(Mathf.Min(1f, def.weight) * 1000f)) return false;
                if (def.maxCount >= 0 && _counts[hs] >= def.maxCount) return false;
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
                        if (a.y != y || _occupied.Contains(ProcGrid.Partner(a, WorldDir(m, c)))) continue;
                        spots.Add((m, c));
                    }
                }
                int k0 = spots.Count > 0 ? rng.Range(spots.Count) : 0;
                for (int k = 0; k < spots.Count; k++)
                {
                    var (m, c) = spots[(k0 + k) % spots.Count];
                    if (TryShape(m, c, hs, rng)) return true;
                }
                return false;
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
                if (_occupied.Contains(ProcGrid.Partner(a, d))) return false;   // lo verá ConnectLoops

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
                    if (LandingOnly(_shapes[i])) continue;      // sala de aterrizaje de un agujero grande: solo con su agujero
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
                        var pos = ProcGrid.Partner(a, d) - ProcGrid.Rotate(sc.owner, rot);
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
                            int last = li, lastConn = landing.doorConn;
                            if (landing.bridge)
                                foreach (var b in _bridge)
                                {
                                    int bi = Place(b.shape, b.pos, b.rot);
                                    Link(last, lastConn, bi, b.connIn);
                                    last = bi;
                                    lastConn = b.connOut;
                                }
                            Link(last, lastConn, landing.neighbor, landing.neighborConn);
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
                        var target = ProcGrid.Partner(WorldOwner(m, c), WorldDir(m, c));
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
                public bool bridge;   // entre la sala de abajo y lo ya puesto van los pasillos de _bridge (si no da directamente a nada)
            }

            struct BridgePart
            {
                public int shape, rot, connIn, connOut;
                public Vector3Int pos;
            }

            const int MaxBridge = 3;   // pasillos como mucho entre la sala de aterrizaje y lo ya puesto
            readonly List<BridgePart> _bridge = new List<BridgePart>();
            readonly HashSet<Vector3Int> _bridgeCells = new HashSet<Vector3Int>();   // lo que se va a colocar a la vez
            readonly HashSet<(Vector3Int, Vector3Int, ConnectorType, string, int)> _bridgeFailed = new HashSet<(Vector3Int, Vector3Int, ConnectorType, string, int)>();

            static bool HasFragileFloor(ModuleShape shape)
            {
                foreach (var c in shape.connectors) if (c.type == ConnectorType.DropDown && c.fragileFloor) return true;
                return false;
            }

            static bool HasDropDown(ModuleShape shape)
            {
                foreach (var c in shape.connectors) if (c.type == ConnectorType.DropDown) return true;
                return false;
            }

            /// <summary>
            /// Para una sala con agujero que se pondría en (pos, rot): una sala con DropLanding que quepa justo debajo del agujero
            /// y tenga una puerta enfrentada a un hueco libre de un módulo ya puesto o, si no hay ninguna, que se una con unos
            /// pocos pasillos de por medio (hasta MaxBridge; cuantos menos, mejor). Una sola sala con agujero por agujero (el primero).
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
                var lcells = new HashSet<Vector3Int>();
                if (_holePass) CollectBridgeTargets(a.y + d.y);
                // Pasillos de por medio (0: puerta con puerta). Al crecer no se añaden: saldrían demasiados agujeros; de que haya se ocupa HolePass.
                for (int pass = 0; pass <= (_holePass ? MaxBridge : 0); pass++)
                for (int ks = 0; ks < n; ks++)
                {
                    int si = (s0 + ks) % n;
                    var shape = _shapes[si];
                    if (shape.def.weight <= 0f || (shape.def.maxCount >= 0 && _counts[si] >= shape.def.maxCount)) continue;
                    for (int ci = 0; ci < shape.connectors.Length; ci++)
                    {
                        if (shape.connectors[ci].type != ConnectorType.DropLanding) continue;
                        // Cada agujero con su sala de aterrizaje (tags de los dos conectores).
                        if (!TagsOk(hs.connectors[hk], shape.def) || !TagsOk(shape.connectors[ci], hs.def)) continue;
                        bool align = hs.connectors[hk].alignLanding || shape.connectors[ci].alignLanding;
                        for (int kr = 0; kr < 4; kr++)
                        {
                            int r = (r0 + kr) % 4;
                            if (ProcGrid.Rotate(shape.connectors[ci].dir, r) != -d) continue;
                            if (align && r != rot) continue;   // agujero grande: su techo abierto justo debajo
                            var lpos = ProcGrid.Partner(a, d) - ProcGrid.Rotate(shape.connectors[ci].owner, r);
                            if (!Fits(si, lpos, r, true)) continue;
                            bool overlap = false;
                            lcells.Clear();
                            foreach (var cell in shape.cells) lcells.Add(lpos + ProcGrid.Rotate(cell, r));
                            foreach (var cell in lcells) if (holeCells.Contains(cell)) overlap = true;
                            if (overlap) continue;
                            // Vecinos prohibidos ("sala con sala, no"): es cosa de puertas. Una sala y la que tiene debajo para caer van juntas.
                            if (!align && (hs.def.HasAnyTag(shape.def.forbiddenNeighborTags) || shape.def.HasAnyTag(hs.def.forbiddenNeighborTags))) continue;
                            _bridgeFailed.Clear();
                            // Una puerta de la sala de abajo enfrentada a un hueco libre de algo ya puesto.
                            for (int dc = 0; dc < shape.connectors.Length; dc++)
                            {
                                var sc = shape.connectors[dc];
                                if (sc.type == ConnectorType.DropLanding || sc.type == ConnectorType.DropDown) continue;
                                var w = lpos + ProcGrid.Rotate(sc.owner, r);
                                var wd = ProcGrid.Rotate(sc.dir, r);
                                if (pass > 0)
                                {
                                    if (_occupied.Contains(ProcGrid.Partner(w, wd))) continue;
                                    _bridge.Clear();
                                    _bridgeCells.Clear();
                                    _bridgeCells.UnionWith(lcells);
                                    _bridgeCells.UnionWith(holeCells);
                                    if (!FindBridge(shape.def, sc, ProcGrid.Partner(w, wd), wd, pass, ref best)) continue;
                                    best.shape = si; best.pos = lpos; best.rot = r; best.conn = ci; best.holeConn = hk; best.doorConn = dc;
                                    best.bridge = true;
                                    return true;
                                }
                                if (!FreeConnector(shape.def, sc, ProcGrid.Partner(w, wd), wd, ref best)) continue;
                                best.shape = si; best.pos = lpos; best.rot = r; best.conn = ci; best.holeConn = hk; best.doorConn = dc;
                                return true;
                            }
                        }
                    }
                }
                return false;
            }

            /// <summary>
            /// Camino de 'depth' pasillos desde la puerta 'sc' de 'from', que da a la celda 'at' hacia 'wd', hasta un hueco libre de
            /// algo ya puesto. Lo deja en _bridge. No puede pisar lo que se va a colocar a la vez (_bridgeCells).
            /// Entra por cualquier hueco del pasillo y sale por cualquier otro (los que sobran se tapan).
            /// </summary>
            bool FindBridge(ModuleDefinition from, ShapeConnector sc, Vector3Int at, Vector3Int wd, int depth, ref Landing best)
            {
                // Los pasillos se cruzan en muchos sitios: lo que ya se ha visto que no lleva a nada no se vuelve a mirar.
                var key = (at, wd, sc.type, from.id, depth);
                if (_bridgeFailed.Contains(key)) return false;
                if (!InReach(at, depth)) { _bridgeFailed.Add(key); return false; }
                for (int bi = 0; bi < _shapes.Count; bi++)
                {
                    var bs = _shapes[bi];
                    if (!bs.isCorridor || _floorsTall[bi] != 1 || bs.def.weight <= 0f) continue;
                    if (bs.def.maxCount >= 0 || bs.def.minDistanceSameType > 1) continue;   // pasillos con reglas propias: no se fuerzan
                    if (bs.def.HasAnyTag(from.forbiddenNeighborTags) || from.HasAnyTag(bs.def.forbiddenNeighborTags)) continue;
                    for (int ic = 0; ic < bs.connectors.Length; ic++)
                    {
                        var inc = bs.connectors[ic];
                        if (inc.dir.y != 0 || !Connector.AreCompatible(sc.type, inc.type)) continue;
                        if (!TagsOk(sc, bs.def) || !TagsOk(inc, from)) continue;
                        for (int r = 0; r < 4; r++)
                        {
                            if (ProcGrid.Rotate(inc.dir, r) != -wd) continue;
                            var pos = at - ProcGrid.Rotate(inc.owner, r);
                            // Antes de lo caro (que quepa: ~100 celdas), lo barato: que alguna salida lleve a algo. En el último
                            // pasillo, a un hueco libre ya puesto; en los demás, a una celda libre. Da lo mismo, mucho más deprisa.
                            if (!AnyExit(bs, ic, pos, r, depth, from)) continue;
                            if (!Fits(bi, pos, r, true)) continue;
                            bool overlap = false;
                            foreach (var cell in bs.cells) if (_bridgeCells.Contains(pos + ProcGrid.Rotate(cell, r))) overlap = true;
                            if (overlap) continue;
                            for (int oc = 0; oc < bs.connectors.Length; oc++)
                            {
                                var outc = bs.connectors[oc];
                                if (oc == ic || outc.dir.y != 0) continue;
                                var od = ProcGrid.Rotate(outc.dir, r);
                                var target = ProcGrid.Partner(pos + ProcGrid.Rotate(outc.owner, r), od);
                                bool found;
                                _bridge.Add(new BridgePart { shape = bi, pos = pos, rot = r, connIn = ic, connOut = oc });
                                if (depth > 1)
                                {
                                    if (_occupied.Contains(target)) found = false;
                                    else
                                    {
                                        foreach (var cell in bs.cells) _bridgeCells.Add(pos + ProcGrid.Rotate(cell, r));
                                        found = FindBridge(bs.def, outc, target, od, depth - 1, ref best);
                                        foreach (var cell in bs.cells) _bridgeCells.Remove(pos + ProcGrid.Rotate(cell, r));
                                    }
                                }
                                else found = FreeConnector(bs.def, outc, target, od, ref best);
                                if (found) return true;
                                _bridge.RemoveAt(_bridge.Count - 1);
                            }
                        }
                    }
                }
                _bridgeFailed.Add(key);
                return false;
            }

            // Poda de los puentes: lo que avanza como mucho un pasillo (distancia Manhattan entre la celda por la que entra y la de
            // delante de su salida) y, en el piso de la sala de abajo, la distancia de cada celda al hueco libre más cercano (a donde
            // tiene que llegar el último pasillo). Se rehace solo cuando cambia lo colocado o el piso.
            int _bridgeReach = -1;
            int _dfY = int.MinValue, _dfPlaced = -1, _dfX0, _dfZ0, _dfW, _dfH;
            int[] _df;

            void CollectBridgeTargets(int y)
            {
                if (_bridgeReach < 0)
                {
                    _bridgeReach = 0;
                    foreach (var bs in _shapes)
                    {
                        if (!bs.isCorridor) continue;
                        foreach (var i in bs.connectors)
                            foreach (var o in bs.connectors)
                            {
                                if (i.dir.y != 0 || o.dir.y != 0) continue;
                                var dlt = ProcGrid.Partner(o.owner, o.dir) - i.owner;
                                _bridgeReach = Mathf.Max(_bridgeReach, Mathf.Abs(dlt.x) + Mathf.Abs(dlt.z));
                            }
                    }
                }
                if (y == _dfY && _placed.Count == _dfPlaced) return;
                _dfY = y;
                _dfPlaced = _placed.Count;
                _df = null;
                var targets = new List<Vector3Int>();
                int x0 = int.MaxValue, x1 = int.MinValue, z0 = int.MaxValue, z1 = int.MinValue;
                for (int m = 0; m < _placed.Count; m++)
                {
                    if (_placed[m].removed) continue;
                    var conns = _shapes[_placed[m].shape].connectors;
                    for (int c = 0; c < conns.Length; c++)
                    {
                        if (_placed[m].linkModule[c] >= 0 || conns[c].dir.y != 0) continue;
                        var w = WorldOwner(m, c);
                        if (w.y != y || _occupied.Contains(ProcGrid.Partner(w, WorldDir(m, c)))) continue;
                        targets.Add(w);
                        x0 = Mathf.Min(x0, w.x); x1 = Mathf.Max(x1, w.x); z0 = Mathf.Min(z0, w.z); z1 = Mathf.Max(z1, w.z);
                    }
                }
                if (targets.Count == 0) return;
                // Fuera de este rectángulo todo queda más lejos de lo que avanzan MaxBridge pasillos.
                int pad = MaxBridge * _bridgeReach + 1;
                _dfX0 = x0 - pad; _dfZ0 = z0 - pad;
                _dfW = x1 - x0 + 1 + 2 * pad; _dfH = z1 - z0 + 1 + 2 * pad;
                _df = new int[_dfW * _dfH];
                for (int i = 0; i < _df.Length; i++) _df[i] = int.MaxValue / 2;
                foreach (var t in targets) _df[(t.z - _dfZ0) * _dfW + (t.x - _dfX0)] = 0;
                // Distancia Manhattan exacta en dos pasadas.
                for (int k = 0; k < _dfH; k++)
                    for (int i = 0; i < _dfW; i++)
                    {
                        int idx = k * _dfW + i, v = _df[idx];
                        if (i > 0) v = Mathf.Min(v, _df[idx - 1] + 1);
                        if (k > 0) v = Mathf.Min(v, _df[idx - _dfW] + 1);
                        _df[idx] = v;
                    }
                for (int k = _dfH - 1; k >= 0; k--)
                    for (int i = _dfW - 1; i >= 0; i--)
                    {
                        int idx = k * _dfW + i, v = _df[idx];
                        if (i < _dfW - 1) v = Mathf.Min(v, _df[idx + 1] + 1);
                        if (k < _dfH - 1) v = Mathf.Min(v, _df[idx + _dfW] + 1);
                        _df[idx] = v;
                    }
            }

            /// <summary>¿Puede llegar desde 'at' a algún hueco libre con 'depth' pasillos? (Si no, no hace falta probar.)</summary>
            bool InReach(Vector3Int at, int depth)
            {
                if (_df == null || at.y != _dfY) return false;
                int i = at.x - _dfX0, k = at.z - _dfZ0;
                if (i < 0 || k < 0 || i >= _dfW || k >= _dfH) return false;
                return _df[k * _dfW + i] <= depth * _bridgeReach;
            }

            /// <summary>¿Alguna salida del pasillo puente (puesto en pos, r) puede seguir? Mismas condiciones que FindBridge, sin colocar nada.</summary>
            bool AnyExit(ModuleShape bs, int ic, Vector3Int pos, int r, int depth, ModuleDefinition from)
            {
                Landing tmp = default;
                for (int oc = 0; oc < bs.connectors.Length; oc++)
                {
                    var outc = bs.connectors[oc];
                    if (oc == ic || outc.dir.y != 0) continue;
                    var od = ProcGrid.Rotate(outc.dir, r);
                    var target = ProcGrid.Partner(pos + ProcGrid.Rotate(outc.owner, r), od);
                    if (depth > 1 ? !_occupied.Contains(target) && InReach(target, depth - 1) : FreeConnector(bs.def, outc, target, od, ref tmp)) return true;
                }
                return false;
            }

            /// <summary>¿Hay en la celda 'target' un módulo ya puesto con un hueco libre enfrentado a 'sc' (que mira hacia 'dir')?</summary>
            bool FreeConnector(ModuleDefinition from, ShapeConnector sc, Vector3Int target, Vector3Int dir, ref Landing best)
            {
                if (!_cellOwner.TryGetValue(target, out int other)) return false;
                var os = _shapes[_placed[other].shape];
                if (from.HasAnyTag(os.def.forbiddenNeighborTags) || os.def.HasAnyTag(from.forbiddenNeighborTags)) return false;
                for (int nc = 0; nc < os.connectors.Length; nc++)
                {
                    if (_placed[other].linkModule[nc] >= 0) continue;
                    if (WorldOwner(other, nc) != target || WorldDir(other, nc) != -dir) continue;
                    if (!Connector.AreCompatible(sc.type, os.connectors[nc].type)) continue;
                    if (!TagsOk(sc, os.def) || !TagsOk(os.connectors[nc], from)) continue;
                    best = new Landing { neighbor = other, neighborConn = nc };
                    return true;
                }
                return false;
            }

            /// <summary>Sala de aterrizaje de un agujero grande: solo sale debajo de él (FindLanding), nunca al crecer.</summary>
            static bool LandingOnly(ModuleShape shape)
            {
                foreach (var c in shape.connectors) if (c.type == ConnectorType.DropLanding && c.alignLanding) return true;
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
                    var target = ProcGrid.Partner(pos + ProcGrid.Rotate(c.owner, rot), ProcGrid.Rotate(c.dir, rot));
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
                var layout = new Layout { valid = !_failed && Validate() };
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
                            link.fragile = link.oneWay && _shapes[_placed[aCan ? m : nb].shape].connectors[link.connA].fragileFloor;
                            layout.links.Add(link);
                        }
                    }
                }
                return layout;
            }
        }
    }
}
