using System.Collections.Generic;
using UnityEngine;

namespace ProcGen
{
    /// <summary>
    /// Estilo Planned (2026-12-14, tras "parece un laberinto en vez de una mazmorra", con un dibujo del usuario):
    /// la mazmorra se planifica en vez de crecer al azar.
    ///  1. Rejilla de nudos (columnas y filas con separaciones de 18-28 m al azar), la misma para todos los pisos.
    ///  2. Se baja (2026-12-23, el usuario: "siempre una entrada con unas escaleras que bajen al primer piso"): el nivel 0 es la entrada,
    ///     una sala sola con su escalera; debajo, los pisos. En cada uno se activan nudos vecinos al azar desde donde llega la escalera.
    ///     Cada nudo activo es una sala, centrada en el nudo. En todo el plan 'f' es la profundidad (0 = arriba); la altura real, WorldY(f).
    ///  3. Escalera entre pisos: de la puerta de una sala de un piso a la de la sala del nudo de al lado en el de abajo.
    ///  4. Pasillos rectos de una pieza, de puerta a puerta, entre salas de la misma fila o columna (sin salas por medio):
    ///     primero un árbol (todo unido) y luego algunos más para hacer bucles (loopChance). Nunca un pasillo sin salida.
    ///  5. Salas de paso en medio de los pasillos largos (sideRoomShare de las habitaciones): el pasillo entra por un lado y sale
    ///     por el otro, así no son callejones. Solo si no caben, salitas a un lado (con una sola puerta).
    ///  6. Sala del tesoro (2026-12-23, tag "Treasure"): una por mapa, más grande que las demás, en el piso más bajo y lejos de su escalera.
    ///  7. Salas que se hunden: un nudo activo en dos pisos seguidos se convierte en la sala de arriba y su sala de abajo.
    /// Todo en celdas de 0,5 m y con números enteros; las salas son cuadradas con una puerta en el centro de cada lado.
    /// </summary>
    public static partial class LayoutGenerator
    {
        sealed partial class State
        {
            bool _failed;

            // ---------- piezas ----------

            readonly List<int> _pRooms = new List<int>();             // salas normales (también la forma de la inicial)
            readonly List<(int top, int bottom)> _pFragile = new List<(int, int)>();
            int[] _pRunByLen;                                          // forma del pasillo de una pieza por largo en celdas (-1 = no hay)
            int _pStairs = -1;
            int _pTreasure = -1;                                       // sala del tesoro (-1 = el set no tiene)

            /// <summary>El mapa tiene su sala del tesoro (o no le toca: sin módulo o con muy pocas salas).</summary>
            public bool TreasureOk { get; private set; } = true;

            static int SizeCells(ModuleShape s)
            {
                int n = 0;
                foreach (var c in s.cells) if (c.y == 0) n = Mathf.Max(n, c.x + 1);
                return n;
            }

            static int LengthCells(ModuleShape s)
            {
                int n = 0;
                foreach (var c in s.cells) n = Mathf.Max(n, c.z + 1);
                return n;
            }

            /// <summary>Puerta (Normal) del módulo con esa dirección local; -1 si no hay.</summary>
            static int ConnByDir(ModuleShape s, Vector3Int dir)
            {
                for (int c = 0; c < s.connectors.Length; c++)
                    if (s.connectors[c].type == ConnectorType.Normal && s.connectors[c].dir == dir) return c;
                return -1;
            }

            static bool IsPlainRoom(ModuleShape s)
            {
                if (s.Floors != 1 || s.def.weight <= 0f) return false;
                foreach (var c in s.connectors) if (c.dir.y != 0) return false;
                foreach (var d in Dirs) if (ConnByDir(s, d) < 0) return false;
                return true;
            }

            static readonly Vector3Int[] Dirs = { new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0), new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1) };
            static readonly Vector3Int North = new Vector3Int(0, 0, 1), South = new Vector3Int(0, 0, -1);

            bool ReadPieces()
            {
                int maxLen = 0;
                for (int i = 0; i < _shapes.Count; i++)
                    if (_shapes[i].def.HasTag("Run")) maxLen = Mathf.Max(maxLen, LengthCells(_shapes[i]));
                if (maxLen == 0) return false;
                _pRunByLen = new int[maxLen + 1];
                for (int i = 0; i <= maxLen; i++) _pRunByLen[i] = -1;

                for (int i = 0; i < _shapes.Count; i++)
                {
                    var sh = _shapes[i];
                    var def = sh.def;
                    if (def.HasTag("Run"))
                    {
                        if (ConnByDir(sh, South) >= 0 && ConnByDir(sh, North) >= 0 && _pRunByLen[LengthCells(sh)] < 0) _pRunByLen[LengthCells(sh)] = i;
                    }
                    else if (def.HasTag("Stairs") && _floorsTall[i] == 2)
                    {
                        if (_pStairs < 0 && ConnByDir(sh, South) >= 0 && ConnByDir(sh, North) >= 0) _pStairs = i;
                    }
                    else if (def.HasTag("Treasure"))
                    {
                        if (_pTreasure < 0 && IsPlainRoom(sh)) _pTreasure = i;
                    }
                    else if (def.HasTag(_s.roomTag))
                    {
                        if (HasFragileFloor(sh))
                        {
                            // Su sala de abajo: la que pide su DropDown (requiredTags) y tiene el mismo tamaño.
                            var dd = default(ShapeConnector);
                            foreach (var c in sh.connectors) if (c.type == ConnectorType.DropDown) dd = c;
                            for (int j = 0; j < _shapes.Count; j++)
                                if (LandingOnly(_shapes[j]) && TagsOk(dd, _shapes[j].def) && SizeCells(_shapes[j]) == SizeCells(sh))
                                {
                                    _pFragile.Add((i, j));
                                    break;
                                }
                        }
                        else if (IsPlainRoom(sh)) _pRooms.Add(i);
                    }
                }
                return _pRooms.Count > 0 && _pRooms[0] == 0;   // la inicial tiene que ser una sala de las de la rejilla
            }

            // ---------- plan ----------

            int _cols, _rows, _floorsPlan;
            /// <summary>Piso real (hacia arriba) del nivel f del plan (hacia abajo).</summary>
            int WorldY(int f) => _floorsPlan - 1 - f;
            int[] _gx, _gz;          // coordenada (esquina de celda) de cada columna y fila
            int[,,] _node;           // forma de la sala de cada nudo [piso, columna, fila]; -1 = no hay
            int[,,] _nodeModule;     // módulo colocado en cada nudo
            bool[,,] _fixedNode;     // sala que ya no puede cambiar de tamaño (la inicial, los extremos de una escalera, salas que se hunden)
            readonly HashSet<long> _blockedEdge = new HashSet<long>();   // tramos de rejilla ocupados por una escalera (solo se consulta)

            static long EdgeKey(int f, int c1, int r1, int c2, int r2)
            {
                if (c2 < c1 || (c2 == c1 && r2 < r1)) { (c1, c2) = (c2, c1); (r1, r2) = (r2, r1); }
                return ((((long)f * 256 + c1) * 256 + r1) * 256 + c2) * 256 + r2;
            }

            int PickWeighted(List<int> shapes, PcgRandom rng, System.Func<int, int> weight)
            {
                int total = 0;
                foreach (var s in shapes) total += weight(s);
                if (total <= 0) return shapes[0];
                int r = rng.Range(total);
                foreach (var s in shapes)
                {
                    r -= weight(s);
                    if (r < 0) return s;
                }
                return shapes[shapes.Count - 1];
            }

            int RoomWeight(int s) => Mathf.RoundToInt(_shapes[s].def.weight * 1000f);

            /// <summary>1 = bien; 0 = no ha salido (se reintenta con otra semilla derivada); -1 = el set no tiene las piezas.</summary>
            int RunPlanned(PcgRandom rng)
            {
                if (!ReadPieces()) return -1;
                int floors = _s.floors > 1 && _pStairs >= 0 ? _s.floors : 1;
                _floorsPlan = floors;

                // Cuántas habitaciones: en la rejilla y a los lados de los pasillos.
                int rooms = _s.targetRooms > 0 ? _s.targetRooms : Mathf.Max(5, Mathf.RoundToInt(_s.targetModules * 0.4f)) + (floors > 1 && _s.entrance ? 1 : 0);
                int top = floors > 1 && _s.entrance ? 1 : 0;   // niveles que son solo la entrada
                int side = Mathf.RoundToInt(rooms * _s.sideRoomShare);
                // Con varios pisos y pocas salas, primero las de la rejilla (2 por piso): las salitas necesitan pasillos.
                if (floors > 1) side = Mathf.Max(0, Mathf.Min(side, rooms - top - 2 * (floors - top)));
                int nodesTotal = Mathf.Max(floors, rooms - side);
                var perFloor = new int[floors];
                // Las que sobran, a los de más abajo: el último tiene además la sala del tesoro.
                if (top > 0) perFloor[0] = 1;
                int share = (nodesTotal - top) / (floors - top), extra = (nodesTotal - top) % (floors - top);
                for (int f = top; f < floors; f++) perFloor[f] = share + (floors - f <= extra ? 1 : 0);
                int maxPer = 0;
                foreach (int n in perFloor) maxPer = Mathf.Max(maxPer, n);

                // Rejilla: algo más de nudos de los que se usan, para que haya huecos y formas distintas (con muchos huecos
                // salen pocos bucles y muchas salas con una sola puerta).
                int cells = Mathf.CeilToInt(maxPer * 1.35f) + 1;
                _cols = Mathf.Max(2, Mathf.CeilToInt(Mathf.Sqrt(cells * 4f / 3f)));
                _rows = Mathf.Max(2, (cells + _cols - 1) / _cols);
                _gx = new int[_cols];
                _gz = new int[_rows];
                for (int c = 1; c < _cols; c++) _gx[c] = _gx[c - 1] + Spacing(rng);
                for (int r = 1; r < _rows; r++) _gz[r] = _gz[r - 1] + Spacing(rng);
                _node = new int[floors, _cols, _rows];
                _nodeModule = new int[floors, _cols, _rows];
                _fixedNode = new bool[floors, _cols, _rows];
                for (int f = 0; f < floors; f++)
                    for (int c = 0; c < _cols; c++)
                        for (int r = 0; r < _rows; r++) { _node[f, c, r] = -1; _nodeModule[f, c, r] = -1; }

                // Pisos: nudos activos, salas y escaleras (cada escalera llega al nudo del que crece el piso de abajo).
                var stairsPlan = new List<(int f, int ca, int ra, int cb, int rb)>();
                var active = new List<(int c, int r)>[floors];
                (int c, int r) seed = (_cols / 2, _rows / 2);
                _node[0, seed.c, seed.r] = 0;   // la sala inicial
                _fixedNode[0, seed.c, seed.r] = true;
                for (int f = 0; f < floors; f++)
                {
                    active[f] = Grow(f, seed, perFloor[f], rng);
                    if (f + 1 >= floors) break;
                    if (!PlanStairs(f, active[f], rng, out var st)) return 0;
                    stairsPlan.Add(st);
                    _blockedEdge.Add(EdgeKey(f, st.ca, st.ra, st.cb, st.rb));
                    _blockedEdge.Add(EdgeKey(f + 1, st.ca, st.ra, st.cb, st.rb));
                    _fixedNode[f, st.ca, st.ra] = true;
                    _fixedNode[f + 1, st.cb, st.rb] = true;
                    seed = (st.cb, st.rb);
                }

                PlanTreasure(active, stairsPlan, perFloor[floors - 1], rng);

                // Salas que se hunden: un nudo activo en dos pisos seguidos (no la inicial ni el pie o el final de una escalera).
                var fragilePlan = new List<(int f, int c, int r)>();
                if (_pFragile.Count > 0)
                    for (int f = top; f + 1 < floors; f++)   // f = la de arriba
                    {
                        var pair = _pFragile[rng.Range(_pFragile.Count)];
                        if (rng.Range(1000) >= Mathf.RoundToInt(Mathf.Min(1f, _shapes[pair.top].def.weight) * 1000f)) continue;
                        var cand = new List<(int c, int r)>();
                        foreach (var (c, r) in active[f])
                        {
                            if (_node[f + 1, c, r] < 0 || _fixedNode[f, c, r] || _fixedNode[f + 1, c, r]) continue;
                            bool stairsEnd = false;
                            foreach (var st in stairsPlan)
                                if ((st.ca == c && st.ra == r) || (st.cb == c && st.rb == r)) stairsEnd = true;
                            if (!stairsEnd) cand.Add((c, r));
                        }
                        if (cand.Count == 0) continue;
                        var pick = cand[rng.Range(cand.Count)];
                        _node[f, pick.c, pick.r] = pair.top;
                        _node[f + 1, pick.c, pick.r] = pair.bottom;
                        _fixedNode[f, pick.c, pick.r] = _fixedNode[f + 1, pick.c, pick.r] = true;   // con 3 pisos, no dos en el mismo nudo
                        fragilePlan.Add((f, pick.c, pick.r));
                    }

                // 1. Salas de los nudos (la inicial primero: es el módulo 0).
                if (!PlaceNode(0, _cols / 2, _rows / 2)) return 0;
                for (int f = 0; f < floors; f++)
                    foreach (var (c, r) in active[f])
                        if (_nodeModule[f, c, r] < 0 && !PlaceNode(f, c, r)) return 0;

                // 2. Agujeros de las salas que se hunden: la de arriba con la de abajo.
                foreach (var (f, c, r) in fragilePlan)
                {
                    int upper = _nodeModule[f, c, r], bottom = _nodeModule[f + 1, c, r];
                    int dd = -1, dl = -1;
                    var ts = _shapes[_placed[upper].shape].connectors;
                    var bs = _shapes[_placed[bottom].shape].connectors;
                    for (int k = 0; k < ts.Length; k++) if (ts[k].type == ConnectorType.DropDown) dd = k;
                    for (int k = 0; k < bs.Length; k++) if (bs[k].type == ConnectorType.DropLanding) dl = k;
                    if (dd < 0 || dl < 0 || ProcGrid.Partner(WorldOwner(upper, dd), WorldDir(upper, dd)) != WorldOwner(bottom, dl)) return 0;
                    Link(upper, dd, bottom, dl);
                }

                // 3. Escaleras: de puerta a puerta, con un pasillo de una pieza detrás si sobra sitio.
                foreach (var st in stairsPlan)
                    if (!PlaceStairs(st.f, st.ca, st.ra, st.cb, st.rb)) return 0;

                // 4. Pasillos: árbol en cada piso y luego bucles, con salas de paso en medio de algunos.
                _inlineLeft = side;
                _unusedEdges.Clear();
                int nodesLeft = nodesTotal;
                for (int f = 0; f < floors; f++)
                {
                    _inlineQuota = nodesLeft > 0 ? (_inlineLeft * perFloor[f] + nodesLeft - 1) / nodesLeft : _inlineLeft;
                    nodesLeft -= perFloor[f];
                    if (!Corridors(f, active[f], rng)) return 0;
                }

                // 5. Las salas de paso que falten: en uniones que no se han usado (más bucles) y, si no, a un lado de un pasillo.
                _inlineQuota = _inlineLeft;
                foreach (var (f, ca, ra, cb, rb) in _unusedEdges)
                    if (_inlineLeft > 0) ConnectInline(f, ca, ra, cb, rb, rng);
                SideRooms(_inlineLeft, rng);
                return 1;
            }

            /// <summary>
            /// Sala del tesoro: en el piso más bajo, uno de los nudos más lejanos (saltos por la rejilla y las escaleras), que no sea la inicial ni
            /// el pie o el final de una escalera (en ningún piso: el hueco de la escalera llega hasta ahí) y donde quepa con un pasillo
            /// de 2 m o más hasta la sala más grande de al lado.
            /// </summary>
            void PlanTreasure(List<(int c, int r)>[] active, List<(int f, int ca, int ra, int cb, int rb)> stairsPlan, int lowestRooms, PcgRandom rng)
            {
                if (_pTreasure < 0) return;
                int size = SizeCells(_shapes[_pTreasure]), biggest = 0;
                foreach (int s in _pRooms) biggest = Mathf.Max(biggest, SizeCells(_shapes[s]));
                foreach (var p in _pFragile) biggest = Mathf.Max(biggest, SizeCells(_shapes[p.top]));
                int need = (size + biggest) / 2 + 4;
                // Distancia en salas desde la entrada.
                var hops = new int[_floorsPlan, _cols, _rows];
                for (int f = 0; f < _floorsPlan; f++) for (int c = 0; c < _cols; c++) for (int r = 0; r < _rows; r++) hops[f, c, r] = -1;
                var q = new List<(int f, int c, int r)> { (0, _cols / 2, _rows / 2) };
                hops[0, _cols / 2, _rows / 2] = 0;
                for (int i = 0; i < q.Count; i++)
                {
                    var (f, c, r) = q[i];
                    void Visit(int f2, int c2, int r2)
                    {
                        if (hops[f2, c2, r2] >= 0) return;
                        hops[f2, c2, r2] = hops[f, c, r] + 1;
                        q.Add((f2, c2, r2));
                    }
                    foreach (var d in Dirs)
                    {
                        int nc = c + d.x, nr = r + d.z;
                        if (nc < 0 || nr < 0 || nc >= _cols || nr >= _rows || _node[f, nc, nr] < 0 || _blockedEdge.Contains(EdgeKey(f, c, r, nc, nr))) continue;
                        Visit(f, nc, nr);
                    }
                    foreach (var st in stairsPlan)
                    {
                        if (st.f == f && st.ca == c && st.ra == r) Visit(f + 1, st.cb, st.rb);
                        if (st.f + 1 == f && st.cb == c && st.rb == r) Visit(f - 1, st.ca, st.ra);
                    }
                }
                var cand = new List<(int f, int c, int r)>();
                int max = 0;
                for (int f = _floorsPlan - 1; f < _floorsPlan; f++)   // solo el más bajo
                    foreach (var (c, r) in active[f])
                    {
                        if (_fixedNode[f, c, r] || hops[f, c, r] < 1) continue;
                        bool stairs = false;
                        foreach (var st in stairsPlan)
                            if ((st.f == f || st.f + 1 == f) && ((st.ca == c && st.ra == r) || (st.cb == c && st.rb == r))) stairs = true;
                        if (stairs) continue;
                        if (c > 0 && _gx[c] - _gx[c - 1] < need) continue;
                        if (c + 1 < _cols && _gx[c + 1] - _gx[c] < need) continue;
                        if (r > 0 && _gz[r] - _gz[r - 1] < need) continue;
                        if (r + 1 < _rows && _gz[r + 1] - _gz[r] < need) continue;
                        cand.Add((f, c, r));
                        max = Mathf.Max(max, hops[f, c, r]);
                    }
                cand.RemoveAll(k => hops[k.f, k.c, k.r] < Mathf.Max(1, max - 1));
                if (cand.Count == 0) { TreasureOk = lowestRooms < 3; return; }   // con otro intento saldrá
                var pick = cand[rng.Range(cand.Count)];
                _node[pick.f, pick.c, pick.r] = _pTreasure;
                _fixedNode[pick.f, pick.c, pick.r] = true;
            }

            /// <summary>Separación entre columnas o filas (celdas, par): 18-28 m, por corridorPercent.</summary>
            int Spacing(PcgRandom rng)
            {
                int cells = 36 + 2 * rng.Range(11);
                cells = cells * _s.corridorPercent / 100;
                // Como mucho, lo que deja entre dos salas pequeñas el pasillo más largo que hay.
                return Mathf.Clamp(cells / 2 * 2, 32, (_pRunByLen.Length - 1 + 2 * SizeCells(_shapes[SmallestOf(_pRooms)]) / 2) / 2 * 2);
            }

            /// <summary>Activa 'count' nudos vecinos del piso f empezando por 'seed' (que ya puede tener su sala) y les da sala.</summary>
            List<(int c, int r)> Grow(int f, (int c, int r) seed, int count, PcgRandom rng)
            {
                var list = new List<(int c, int r)> { seed };
                var inList = new bool[_cols, _rows];
                inList[seed.c, seed.r] = true;
                if (_node[f, seed.c, seed.r] < 0) _node[f, seed.c, seed.r] = PickWeighted(_pRooms, rng, RoomWeight);
                var cand = new List<(int c, int r)>();
                while (list.Count < count)
                {
                    cand.Clear();
                    foreach (var (c, r) in list)
                        foreach (var d in Dirs)
                        {
                            int nc = c + d.x, nr = r + d.z;
                            if (nc < 0 || nr < 0 || nc >= _cols || nr >= _rows || inList[nc, nr] || cand.Contains((nc, nr))) continue;
                            if (_blockedEdge.Contains(EdgeKey(f, c, r, nc, nr))) continue;   // ahí va una escalera: no los uniría
                            cand.Add((nc, nr));
                        }
                    if (cand.Count == 0) break;
                    // Mejor los nudos que tocan a dos salas ya puestas: forma compacta, con bucles posibles y pocas puntas.
                    // Y los que tendrían pasillo hacia dos lados o más (no serían un callejón).
                    int total = 0;
                    foreach (var k in cand) total += GrowWeight(f, k, inList);
                    int roll = rng.Range(total);
                    var pick = cand[cand.Count - 1];
                    foreach (var k in cand)
                    {
                        roll -= GrowWeight(f, k, inList);
                        if (roll < 0) { pick = k; break; }
                    }
                    inList[pick.c, pick.r] = true;
                    list.Add(pick);
                    _node[f, pick.c, pick.r] = PickWeighted(_pRooms, rng, RoomWeight);
                }
                RepairLeaves(f, list, inList, rng);
                return list;
            }

            int GrowWeight(int f, (int c, int r) k, bool[,] inList) =>
                1 + (Touching(k, inList) >= 2 ? 2 : 0) + (LineDirs(f, k, inList) >= 2 ? 4 : 0)
                + (f > 0 && _node[f - 1, k.c, k.r] >= 0 ? 3 : 0);   // debajo de una sala: puede ser una sala que se hunde

            /// <summary>
            /// Hacia cuántos lados podría salir un pasillo desde el nudo k: lados con alguna sala en su fila o columna (los pasillos
            /// cruzan nudos vacíos), sin contar un tramo ocupado por una escalera.
            /// </summary>
            int LineDirs(int f, (int c, int r) k, bool[,] inList)
            {
                int n = 0;
                foreach (var d in Dirs)
                {
                    int c = k.c + d.x, r = k.r + d.z;
                    if (c < 0 || r < 0 || c >= _cols || r >= _rows || _blockedEdge.Contains(EdgeKey(f, k.c, k.r, c, r))) continue;
                    for (; c >= 0 && r >= 0 && c < _cols && r < _rows; c += d.x, r += d.z)
                        if (inList[c, r]) { n++; break; }
                }
                return n;
            }

            /// <summary>
            /// Callejones: un nudo con pasillo hacia un solo lado (y sin escalera) se cambia por otro del borde que tenga hacia dos,
            /// si quitarlo no parte el piso. Se repite mientras mejore.
            /// </summary>
            void RepairLeaves(int f, List<(int c, int r)> list, bool[,] inList, PcgRandom rng)
            {
                for (int iter = 0; iter < list.Count * 2; iter++)
                {
                    int leaf = -1;
                    for (int i = 1; i < list.Count; i++)   // el primero es la semilla (inicial o llegada de la escalera)
                        if (!_fixedNode[f, list[i].c, list[i].r] && LineDirs(f, list[i], inList) <= 1) { leaf = i; break; }
                    if (leaf < 0) return;
                    var old = list[leaf];
                    inList[old.c, old.r] = false;
                    var cand = new List<(int c, int r)>();
                    if (AdjConnected(f, list, leaf, inList))
                        foreach (var (c, r) in list)
                            foreach (var d in Dirs)
                            {
                                int nc = c + d.x, nr = r + d.z;
                                if (nc < 0 || nr < 0 || nc >= _cols || nr >= _rows || inList[nc, nr] || (nc == old.c && nr == old.r)) continue;
                                if (cand.Contains((nc, nr)) || _blockedEdge.Contains(EdgeKey(f, c, r, nc, nr))) continue;
                                if (LineDirs(f, (nc, nr), inList) >= 2) cand.Add((nc, nr));
                            }
                    if (cand.Count == 0)
                    {
                        inList[old.c, old.r] = true;
                        return;   // no hay arreglo (pocos nudos o no se puede quitar)
                    }
                    var pick = cand[rng.Range(cand.Count)];
                    inList[pick.c, pick.r] = true;
                    list[leaf] = pick;
                    _node[f, pick.c, pick.r] = _node[f, old.c, old.r];
                    _node[f, old.c, old.r] = -1;
                }
            }

            /// <summary>¿Siguen unidos por vecinos los nudos de la lista sin el de 'skip'? (inList ya no lo tiene.)</summary>
            bool AdjConnected(int f, List<(int c, int r)> list, int skip, bool[,] inList)
            {
                var seen = new bool[_cols, _rows];
                var q = new List<(int c, int r)> { list[0] };
                seen[list[0].c, list[0].r] = true;
                for (int i = 0; i < q.Count; i++)
                    foreach (var d in Dirs)
                    {
                        int nc = q[i].c + d.x, nr = q[i].r + d.z;
                        if (nc < 0 || nr < 0 || nc >= _cols || nr >= _rows || seen[nc, nr] || !inList[nc, nr]) continue;
                        if (_blockedEdge.Contains(EdgeKey(f, q[i].c, q[i].r, nc, nr))) continue;
                        seen[nc, nr] = true;
                        q.Add((nc, nr));
                    }
                for (int i = 0; i < list.Count; i++) if (i != skip && !seen[list[i].c, list[i].r]) return false;
                return true;
            }

            int Touching((int c, int r) k, bool[,] inList)
            {
                int n = 0;
                foreach (var d in Dirs)
                {
                    int nc = k.c + d.x, nr = k.r + d.z;
                    if (nc >= 0 && nr >= 0 && nc < _cols && nr < _rows && inList[nc, nr]) n++;
                }
                return n;
            }

            /// <summary>
            /// Escalera del piso f al f+1: de un nudo activo de f al nudo de al lado (en fila o columna), que será el primero del
            /// piso de abajo. Cabe si entre las dos salas queda justo la escalera o la escalera y un pasillo (2 m o más).
            /// </summary>
            bool PlanStairs(int f, List<(int c, int r)> active, PcgRandom rng, out (int f, int ca, int ra, int cb, int rb) plan)
            {
                plan = default;
                int stairsLen = LengthCells(_shapes[_pStairs]);
                var cand = new List<(int c, int r, int d)>();
                foreach (var (c, r) in active)
                    for (int d = 0; d < 4; d++)
                    {
                        int nc = c + Dirs[d].x, nr = r + Dirs[d].z;
                        if (nc < 0 || nr < 0 || nc >= _cols || nr >= _rows || _blockedEdge.Contains(EdgeKey(f, c, r, nc, nr))) continue;
                        // Si en este piso también hay sala en el otro extremo, quitar ese tramo no puede partir el piso en dos.
                        if (_node[f, nc, nr] >= 0 && !ConnectedWithout(f, active, c, r, nc, nr)) continue;
                        cand.Add((c, r, d));
                    }
                // Orden al azar (Fisher-Yates) y luego primero las salas que serían un callejón (la escalera les da otra salida)
                // y las que no quitan un pasillo posible en este piso.
                for (int i = cand.Count - 1; i > 0; i--)
                {
                    int j = rng.Range(i + 1);
                    (cand[i], cand[j]) = (cand[j], cand[i]);
                }
                var inFloor = new bool[_cols, _rows];
                foreach (var (c, r) in active) inFloor[c, r] = true;
                int Rank((int c, int r, int d) k)
                {
                    bool leaf = LineDirs(f, (k.c, k.r), inFloor) <= 1;
                    bool free = _node[f, k.c + Dirs[k.d].x, k.r + Dirs[k.d].z] < 0;
                    return (leaf ? 0 : 2) + (free ? 0 : 1);
                }
                var ranked = new List<(int c, int r, int d)>();
                for (int rank = 0; rank < 4; rank++)
                    foreach (var k in cand) if (Rank(k) == rank) ranked.Add(k);
                cand = ranked;
                foreach (var (c, r, d) in cand)
                {
                    int nc = c + Dirs[d].x, nr = r + Dirs[d].z;
                    int dist = Dirs[d].x != 0 ? Mathf.Abs(_gx[nc] - _gx[c]) : Mathf.Abs(_gz[nr] - _gz[r]);
                    // La sala de arriba puede encogerse (si no es la inicial) y la de abajo se elige para que quepa.
                    var aOptions = new List<int> { _node[f, c, r] };
                    if (!_fixedNode[f, c, r]) foreach (var s in _pRooms) if (!aOptions.Contains(s)) aOptions.Add(s);
                    foreach (int a in aOptions)
                    {
                        int na = SizeCells(_shapes[a]);
                        int b0 = rng.Range(_pRooms.Count);
                        for (int k = 0; k < _pRooms.Count; k++)
                        {
                            int b = _pRooms[(b0 + k) % _pRooms.Count];
                            int gap = dist - (na + SizeCells(_shapes[b])) / 2 - stairsLen;
                            if (gap != 0 && (gap < MinStairsRun || gap >= _pRunByLen.Length || _pRunByLen[gap] < 0)) continue;   // nada de pasillitos de 1 m
                            _node[f, c, r] = a;
                            _node[f + 1, nc, nr] = b;
                            plan = (f, c, r, nc, nr);
                            return true;
                        }
                    }
                }
                return false;
            }

            /// <summary>¿Siguen unidos todos los nudos activos del piso por tramos de rejilla libres, sin el tramo (c1,r1)-(c2,r2)?</summary>
            bool ConnectedWithout(int f, List<(int c, int r)> active, int c1, int r1, int c2, int r2)
            {
                long cut = EdgeKey(f, c1, r1, c2, r2);
                var seen = new bool[_cols, _rows];
                var q = new List<(int c, int r)> { active[0] };
                seen[active[0].c, active[0].r] = true;
                for (int i = 0; i < q.Count; i++)
                    foreach (var d in Dirs)
                    {
                        int nc = q[i].c + d.x, nr = q[i].r + d.z;
                        if (nc < 0 || nr < 0 || nc >= _cols || nr >= _rows || seen[nc, nr] || _node[f, nc, nr] < 0) continue;
                        long k = EdgeKey(f, q[i].c, q[i].r, nc, nr);
                        if (k == cut || _blockedEdge.Contains(k)) continue;
                        seen[nc, nr] = true;
                        q.Add((nc, nr));
                    }
                foreach (var (c, r) in active) if (!seen[c, r]) return false;
                return true;
            }

            const int MinStairsRun = 8;   // pasillo mínimo (4 m) entre la escalera y la sala, si no llega directa
            const int MinInlineRun = 8;   // pasillo mínimo (4 m) a cada lado de una sala de paso

            int _inlineLeft, _inlineQuota;   // salas de paso que faltan (en total y en este piso)
            readonly List<(int f, int ca, int ra, int cb, int rb)> _unusedEdges = new List<(int, int, int, int, int)>();

            /// <summary>
            /// Pasillo de la puerta (m, c) a la (mb, cb) partido por una sala de paso: pasillo, sala (entra por una puerta y sale por
            /// la de enfrente) y pasillo. Antes de poner nada comprueba que caben las tres piezas.
            /// </summary>
            bool PlaceRunInline(int m, int c, int mb, int cb, PcgRandom rng)
            {
                if (_placed[m].linkModule[c] >= 0 || _placed[mb].linkModule[cb] >= 0) return false;
                var a = WorldOwner(m, c);
                var d = WorldDir(m, c);
                var b = WorldOwner(mb, cb);
                if (WorldDir(mb, cb) != -d) return false;
                int len = (b.x - a.x) * d.x + (b.z - a.z) * d.z - 1;
                var sizes = new List<int>();
                foreach (var s in _pRooms)
                    if (SizeCells(_shapes[s]) <= 16 && len - SizeCells(_shapes[s]) >= 2 * MinInlineRun) sizes.Add(s);
                if (sizes.Count == 0) return false;
                int min = SizeCells(_shapes[SmallestOf(sizes)]);
                int si = PickWeighted(sizes, rng, s => SizeCells(_shapes[s]) == min ? 3 : 1);
                int n = SizeCells(_shapes[si]);
                int l1 = MinInlineRun + 2 * rng.Range((len - n - 2 * MinInlineRun) / 2 + 1);
                int l2 = len - n - l1;
                if (l1 >= _pRunByLen.Length || l2 >= _pRunByLen.Length || _pRunByLen[l1] < 0 || _pRunByLen[l2] < 0) return false;

                int r1 = _pRunByLen[l1], r2 = _pRunByLen[l2];
                var s1 = _shapes[r1];
                int r1s = ConnByDir(s1, South), r1n = ConnByDir(s1, North);
                int rs = ConnByDir(_shapes[si], South), rn = ConnByDir(_shapes[si], North);
                var s2 = _shapes[r2];
                int r2s = ConnByDir(s2, South), r2n = ConnByDir(s2, North);
                if (rs < 0 || rn < 0) return false;

                if (!PoseAt(a, d, r1, r1s, out var p1, out int o1)) return false;
                ExitOf(r1, r1n, p1, o1, out var a2, out var d2);
                if (!PoseAt(a2, d2, si, rs, out var pr, out int orr)) return false;
                ExitOf(si, rn, pr, orr, out var a3, out var d3);
                if (!PoseAt(a3, d3, r2, r2s, out var p2, out int o2)) return false;
                ExitOf(r2, r2n, p2, o2, out var a4, out var d4);
                if (ProcGrid.Partner(a4, d4) != b) return false;   // no están en línea
                if (!Fits(r1, p1, o1, true) || !Fits(si, pr, orr, true) || !Fits(r2, p2, o2, true)) return false;
                if (!Clearance(si, pr, orr, -1, SideGap)) return false;

                int i1 = Place(r1, p1, o1);
                int ir = Place(si, pr, orr);
                int i2 = Place(r2, p2, o2);
                Link(m, c, i1, r1s);
                Link(i1, r1n, ir, rs);
                Link(ir, rn, i2, r2s);
                Link(i2, r2n, mb, cb);
                return true;
            }

            /// <summary>Dónde va la forma si su conector ci se une a un hueco cuya celda dueña es 'a' y mira hacia 'd'.</summary>
            bool PoseAt(Vector3Int a, Vector3Int d, int si, int ci, out Vector3Int pos, out int rot)
            {
                var sc = _shapes[si].connectors[ci];
                for (rot = 0; rot < 4; rot++)
                    if (ProcGrid.Rotate(sc.dir, rot) == -d)
                    {
                        pos = ProcGrid.Partner(a, d) - ProcGrid.Rotate(sc.owner, rot);
                        return true;
                    }
                pos = default;
                rot = 0;
                return false;
            }

            /// <summary>Celda dueña y dirección (mundo) del conector ci de la forma puesta en (pos, rot), sin colocarla.</summary>
            void ExitOf(int si, int ci, Vector3Int pos, int rot, out Vector3Int owner, out Vector3Int dir)
            {
                var sc = _shapes[si].connectors[ci];
                owner = pos + ProcGrid.Rotate(sc.owner, rot);
                dir = ProcGrid.Rotate(sc.dir, rot);
            }

            /// <summary>Unión con sala de paso (si quedan) o, si no cabe, pasillo normal.</summary>
            bool ConnectMaybeInline(int f, int ca, int ra, int cb, int rb, PcgRandom rng)
            {
                if (_inlineQuota > 0 && _inlineLeft > 0 && ConnectInline(f, ca, ra, cb, rb, rng)) return true;
                return Connect(f, ca, ra, cb, rb);
            }

            bool ConnectInline(int f, int ca, int ra, int cb, int rb, PcgRandom rng)
            {
                int ma = _nodeModule[f, ca, ra], mb = _nodeModule[f, cb, rb];
                var dir = new Vector3Int(System.Math.Sign(cb - ca), 0, System.Math.Sign(rb - ra));
                int da = DoorFacing(ma, dir), db = DoorFacing(mb, -dir);
                if (da < 0 || db < 0 || !PlaceRunInline(ma, da, mb, db, rng)) return false;
                _inlineLeft--;
                _inlineQuota--;
                return true;
            }

            bool PlaceNode(int f, int c, int r)
            {
                int si = _node[f, c, r];
                int n = SizeCells(_shapes[si]);
                var pos = new Vector3Int(_gx[c] - n / 2, WorldY(f), _gz[r] - n / 2);
                if (!Fits(si, pos, 0, true)) return false;
                _nodeModule[f, c, r] = Place(si, pos, 0);
                return true;
            }

            /// <summary>Puerta de la sala del módulo m que mira hacia 'dir' (en el mundo).</summary>
            int DoorFacing(int m, Vector3Int dir)
            {
                var conns = _shapes[_placed[m].shape].connectors;
                for (int c = 0; c < conns.Length; c++)
                    if (conns[c].type == ConnectorType.Normal && WorldDir(m, c) == dir) return c;
                return -1;
            }

            /// <summary>Dónde iría la forma si (su conector ci) se cuelga del conector c del módulo m. False si no hay giro posible.</summary>
            bool AttachPose(int m, int c, int si, int ci, out Vector3Int pos, out int rot)
            {
                return PoseAt(WorldOwner(m, c), WorldDir(m, c), si, ci, out pos, out rot);
            }

            /// <summary>Pasillo de una pieza de la puerta (m, c) a la puerta (mb, cb), que tienen que estar enfrentadas en línea.</summary>
            bool PlaceRun(int m, int c, int mb, int cb)
            {
                if (_placed[m].linkModule[c] >= 0 || _placed[mb].linkModule[cb] >= 0) return false;
                var a = WorldOwner(m, c);
                var d = WorldDir(m, c);
                var b = WorldOwner(mb, cb);
                if (WorldDir(mb, cb) != -d) return false;
                int len = (b.x - a.x) * d.x + (b.z - a.z) * d.z - 1;
                if (len <= 0 || len >= _pRunByLen.Length || _pRunByLen[len] < 0) return false;
                int si = _pRunByLen[len];
                var sh = _shapes[si];
                int cs = ConnByDir(sh, South), cn = ConnByDir(sh, North);
                if (!AttachPose(m, c, si, cs, out var pos, out int rot)) return false;
                var far = pos + ProcGrid.Rotate(sh.connectors[cn].owner, rot);
                if (ProcGrid.Partner(far, ProcGrid.Rotate(sh.connectors[cn].dir, rot)) != b) return false;   // no están en línea
                if (!Fits(si, pos, rot, true)) return false;
                int idx = Place(si, pos, rot);
                Link(m, c, idx, cs);
                Link(idx, cn, mb, cb);
                return true;
            }

            /// <summary>Escalera que baja de la sala (ca, ra) del nivel f a la (cb, rb) del siguiente.</summary>
            bool PlaceStairs(int f, int ca, int ra, int cb, int rb)
            {
                int ma = _nodeModule[f, ca, ra], mb = _nodeModule[f + 1, cb, rb];
                var dir = new Vector3Int(System.Math.Sign(cb - ca), 0, System.Math.Sign(rb - ra));
                int da = DoorFacing(ma, dir), db = DoorFacing(mb, -dir);
                if (da < 0 || db < 0) return false;
                var sh = _shapes[_pStairs];
                int cs = ConnByDir(sh, South), cn = ConnByDir(sh, North);
                if (!AttachPose(ma, da, _pStairs, cn, out var pos, out int rot) || !Fits(_pStairs, pos, rot, true)) return false;
                int idx = Place(_pStairs, pos, rot);
                Link(ma, da, idx, cn);
                // Abajo: directamente a la sala o con un pasillo de por medio.
                var foot = pos + ProcGrid.Rotate(sh.connectors[cs].owner, rot);
                if (ProcGrid.Partner(foot, ProcGrid.Rotate(sh.connectors[cs].dir, rot)) == WorldOwner(mb, db))
                {
                    Link(idx, cs, mb, db);
                    return true;
                }
                return PlaceRun(idx, cs, mb, db);
            }

            /// <summary>Pasillos del piso f: todo unido (árbol) y luego bucles con probabilidad loopChance.</summary>
            bool Corridors(int f, List<(int c, int r)> active, PcgRandom rng)
            {
                // Uniones posibles: salas seguidas en una fila o columna (con nudos vacíos por medio, el pasillo los cruza).
                var edges = new List<(int ca, int ra, int cb, int rb, int key)>();
                for (int r = 0; r < _rows; r++)
                {
                    int prev = -1;
                    for (int c = 0; c < _cols; c++)
                    {
                        if (_node[f, c, r] < 0) continue;
                        if (prev >= 0) AddEdge(prev, r, c, r);
                        prev = c;
                    }
                }
                for (int c = 0; c < _cols; c++)
                {
                    int prev = -1;
                    for (int r = 0; r < _rows; r++)
                    {
                        if (_node[f, c, r] < 0) continue;
                        if (prev >= 0) AddEdge(c, prev, c, r);
                        prev = r;
                    }
                }
                void AddEdge(int c1, int r1, int c2, int r2)
                {
                    if (_blockedEdge.Contains(EdgeKey(f, c1, r1, c2, r2))) return;
                    bool skip = c2 - c1 + r2 - r1 > 1;
                    edges.Add((c1, r1, c2, r2, rng.Range(1000) + (skip ? 700 : 0)));
                }
                // Orden: clave al azar (las que cruzan un nudo vacío, al final) y, a igual clave, el orden en que salen.
                var order = new List<int>();
                for (int i = 0; i < edges.Count; i++) order.Add(i);
                order.Sort((x, y) => edges[x].key != edges[y].key ? edges[x].key.CompareTo(edges[y].key) : x.CompareTo(y));

                // Árbol (Kruskal con unión-búsqueda sobre los nudos del piso).
                var parent = new int[_cols * _rows];
                for (int i = 0; i < parent.Length; i++) parent[i] = i;
                int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
                var used = new bool[edges.Count];
                foreach (int i in order)
                {
                    var e = edges[i];
                    int a = Find(e.ca * _rows + e.ra), b = Find(e.cb * _rows + e.rb);
                    if (a == b) continue;
                    if (!ConnectMaybeInline(f, e.ca, e.ra, e.cb, e.rb, rng)) continue;
                    parent[a] = b;
                    used[i] = true;
                }
                int root = Find(active[0].c * _rows + active[0].r);
                foreach (var (c, r) in active)
                    if (Find(c * _rows + r) != root) return false;   // no se ha podido unir todo

                // Sin callejones: cada sala con una sola salida se une a otra si puede (el usuario: "no me gustan los dead ends").
                foreach (int i in order)
                {
                    if (used[i]) continue;
                    var e = edges[i];
                    if (Doors(_nodeModule[f, e.ca, e.ra]) <= 1 || Doors(_nodeModule[f, e.cb, e.rb]) <= 1)
                        used[i] = ConnectMaybeInline(f, e.ca, e.ra, e.cb, e.rb, rng);
                }

                // Bucles.
                int loop = Mathf.RoundToInt(_s.loopChance * 1000f);
                foreach (int i in order)
                {
                    if (used[i] || rng.Range(1000) >= loop) continue;
                    var e = edges[i];
                    used[i] = ConnectMaybeInline(f, e.ca, e.ra, e.cb, e.rb, rng);
                }
                foreach (int i in order)
                    if (!used[i]) _unusedEdges.Add((f, edges[i].ca, edges[i].ra, edges[i].cb, edges[i].rb));
                return true;
            }

            /// <summary>Puertas usadas del módulo (sin contar el agujero).</summary>
            int Doors(int m)
            {
                int n = 0;
                var conns = _shapes[_placed[m].shape].connectors;
                for (int c = 0; c < conns.Length; c++)
                    if (conns[c].dir.y == 0 && _placed[m].linkModule[c] >= 0) n++;
                return n;
            }

            bool Connect(int f, int ca, int ra, int cb, int rb)
            {
                int ma = _nodeModule[f, ca, ra], mb = _nodeModule[f, cb, rb];
                var dir = new Vector3Int(System.Math.Sign(cb - ca), 0, System.Math.Sign(rb - ra));
                int da = DoorFacing(ma, dir), db = DoorFacing(mb, -dir);
                return da >= 0 && db >= 0 && PlaceRun(ma, da, mb, db);
            }

            /// <summary>Salitas en las puertas laterales de los pasillos: sobre todo pequeñas, alguna mediana.</summary>
            void SideRooms(int count, PcgRandom rng)
            {
                if (count <= 0) return;
                var doors = new List<(int m, int c)>();
                for (int m = 0; m < _placed.Count; m++)
                {
                    var sh = _shapes[_placed[m].shape];
                    if (!sh.def.HasTag("Run")) continue;
                    for (int c = 0; c < sh.connectors.Length; c++)
                        if (sh.connectors[c].dir.x != 0 && _placed[m].linkModule[c] < 0) doors.Add((m, c));
                }
                for (int i = doors.Count - 1; i > 0; i--)
                {
                    int j = rng.Range(i + 1);
                    (doors[i], doors[j]) = (doors[j], doors[i]);
                }
                // Pesos: cuanto más pequeña, más sale (una pequeña 3 veces más que una mediana); las grandes, no.
                var sizes = new List<int>();
                foreach (var s in _pRooms) if (SizeCells(_shapes[s]) <= 16) sizes.Add(s);
                if (sizes.Count == 0) return;
                int min = int.MaxValue;
                foreach (var s in sizes) min = Mathf.Min(min, SizeCells(_shapes[s]));
                int made = 0;
                foreach (var (m, c) in doors)
                {
                    if (made >= count) break;
                    if (_placed[m].linkModule[c] >= 0) continue;
                    int si = PickWeighted(sizes, rng, s => SizeCells(_shapes[s]) == min ? 3 : 1);
                    if (!TrySide(m, c, si) && (SizeCells(_shapes[si]) == min || !TrySide(m, c, SmallestOf(sizes)))) continue;
                    made++;
                }
            }

            const int SideGap = 4;   // celdas libres (2 m) alrededor de una salita, salvo el pasillo del que cuelga

            /// <summary>¿No hay nada (salvo el módulo 'except') a menos de 'gap' celdas de la forma puesta en (pos, rot)?</summary>
            bool Clearance(int si, Vector3Int pos, int rot, int except, int gap)
            {
                int x0 = int.MaxValue, x1 = int.MinValue, z0 = int.MaxValue, z1 = int.MinValue, y = pos.y;
                foreach (var cell in _shapes[si].cells)
                {
                    var w = pos + ProcGrid.Rotate(cell, rot);
                    x0 = Mathf.Min(x0, w.x); x1 = Mathf.Max(x1, w.x); z0 = Mathf.Min(z0, w.z); z1 = Mathf.Max(z1, w.z);
                }
                for (int x = x0 - gap; x <= x1 + gap; x++)
                    for (int z = z0 - gap; z <= z1 + gap; z++)
                    {
                        if (x >= x0 && x <= x1 && z >= z0 && z <= z1) continue;
                        if (_cellOwner.TryGetValue(new Vector3Int(x, y, z), out int o) && o != except) return false;
                    }
                return true;
            }

            int SmallestOf(List<int> list)
            {
                int best = list[0];
                foreach (var s in list) if (SizeCells(_shapes[s]) < SizeCells(_shapes[best])) best = s;
                return best;
            }

            bool TrySide(int m, int c, int si)
            {
                int ci = ConnByDir(_shapes[si], South);
                if (ci < 0 || !AttachPose(m, c, si, ci, out var pos, out int rot) || !Fits(si, pos, rot, true)) return false;
                if (!Clearance(si, pos, rot, m, SideGap)) return false;
                int idx = Place(si, pos, rot);
                Link(m, c, idx, ci);
                return true;
            }
        }
    }
}
