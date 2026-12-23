using System;
using System.Collections.Generic;
using ProcGen;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Mapa de la mazmorra en el juego: mantén Tab para mirarlo. Se va descubriendo: solo aparecen los módulos
/// en los que has estado. Las puertas hacia zonas sin explorar se ven como un hueco abierto.
/// Se dibuja en tinta sobre pergamino (planta actual, norte arriba) con tu posición, los fuegos encendidos,
/// los barriles y las guillotinas bajadas. F2 = descubrirlo todo (pruebas).
/// Online: cada jugador tiene el suyo. <see cref="Visit"/> y <see cref="Discovered"/> sirven para compartirlo.
/// </summary>
[RequireComponent(typeof(MapBuilder))]
public class DungeonMap : MonoBehaviour
{
    public Key showKey = Key.Tab;
    public Key revealAllKey = Key.F2;
    [Tooltip("Resolución del dibujo.")]
    public float pixelsPerMeter = 12f;
    [Tooltip("Alto de la ventana del mapa respecto a la pantalla (deja espacio libre alrededor).")]
    [Range(0.3f, 1f)] public float screenFraction = 0.65f;
    [Tooltip("Metros que caben de alto en la ventana. Si el mapa es más grande, la vista sigue al jugador.")]
    public float metersVisible = 44f;

    Vector2 _view;
    bool _hasView;

    [Header("Tinta")]
    public Color floorInk = new Color(0.55f, 0.45f, 0.31f, 0.9f);
    public Color stubInk = new Color(0.55f, 0.45f, 0.31f, 0.35f);
    public Color wallInk = new Color(0.22f, 0.14f, 0.08f, 1f);
    public Color playerInk = new Color(0.7f, 0.08f, 0.05f, 1f);
    public Color fireInk = new Color(0.95f, 0.5f, 0.1f, 1f);
    public Color barrelInk = new Color(0.55f, 0.05f, 0.03f, 1f);
    [Tooltip("PRUEBAS (2026-12-16): los monstruos se ven siempre en el mapa (punto rojo grande con borde), en la planta en la que estás. Quitarlo fuera del testeo.")]
    public bool showMonsters = true;
    public Color monsterInk = new Color(1f, 0.08f, 0.05f, 1f);

    public event Action<int> Discovered;
    public bool IsShowing { get; private set; }
    bool _revealAll;
    /// <summary>Todo descubierto (pruebas, o un pergamino de revelación en el futuro).</summary>
    public bool RevealAll
    {
        get => _revealAll;
        set
        {
            if (_revealAll == value) return;
            _revealAll = value;
            foreach (var t in _textures.Keys) _dirty.Add(t);
        }
    }

    MapBuilder _b;
    bool[] _visited = new bool[0];
    readonly Dictionary<Vector3Int, int> _owner = new Dictionary<Vector3Int, int>();
    readonly List<(Vector3 pos, Vector3Int dir, float half)> _doors = new List<(Vector3, Vector3Int, float)>();   // local del builder; half = medio ancho del hueco
    readonly Dictionary<int, Texture2D> _textures = new Dictionary<int, Texture2D>();
    readonly HashSet<int> _dirty = new HashSet<int>();
    int _minX, _maxX, _minZ, _maxZ;
    Texture2D _paper, _dot, _arrow;
    GUIStyle _label;

    static readonly Vector3Int[] Dirs =
        { new Vector3Int(0, 0, 1), new Vector3Int(1, 0, 0), new Vector3Int(0, 0, -1), new Vector3Int(-1, 0, 0) };

    /// <summary>Huecos que no se dibujan (en mundo): paredes falsas de las salas secretas sin descubrir. Los pone DungeonEvents.</summary>
    public readonly List<Vector3> HiddenDoors = new List<Vector3>();
    /// <summary>Vuelve a dibujarlo todo (se ha descubierto una pared falsa).</summary>
    public void Repaint() { foreach (var f in _textures.Keys) _dirty.Add(f); }

    bool IsHidden(Vector3 local)
    {
        if (RevealAll || HiddenDoors.Count == 0) return false;
        var w = Builder.transform.TransformPoint(local);
        foreach (var h in HiddenDoors) if ((h - w).sqrMagnitude < 0.5f) return true;
        return false;
    }

    MapBuilder Builder => _b != null ? _b : (_b = GetComponent<MapBuilder>());

    void OnEnable()
    {
        Builder.Generated += Build;
        if (Builder.CurrentLayout != null) Build(Builder);
    }

    void OnDisable()
    {
        if (_b != null) _b.Generated -= Build;
    }

    // ------------------------------------------------------------------ datos

    /// <summary>Prepara el mapa de un mapa recién generado (todo sin descubrir).</summary>
    public void Build(MapBuilder b)
    {
        _b = b;
        _owner.Clear();
        _doors.Clear();
        foreach (var t in _textures.Values) if (t != null) DestroyTex(t);
        _textures.Clear();
        _dirty.Clear();
        var layout = b.CurrentLayout;
        if (layout == null) { _visited = new bool[0]; return; }
        _visited = new bool[layout.modules.Count];
        _minX = _minZ = int.MaxValue;
        _maxX = _maxZ = int.MinValue;

        for (int m = 0; m < layout.modules.Count; m++)
        {
            var pm = layout.modules[m];
            foreach (var c in b.Shapes[pm.def].cells)
            {
                var g = pm.cell + ProcGrid.Rotate(c, pm.rot);
                _owner[g] = m;
                _minX = Mathf.Min(_minX, g.x); _maxX = Mathf.Max(_maxX, g.x);
                _minZ = Mathf.Min(_minZ, g.z); _maxZ = Mathf.Max(_maxZ, g.z);
            }
        }
        foreach (var l in layout.links)
        {
            var con = b.Instances[l.moduleA].GetConnectors()[l.connA];
            if (con.IsVertical) continue;
            var p = b.transform.InverseTransformPoint(con.transform.position);
            var f = b.transform.InverseTransformDirection(con.transform.forward);
            var d = new Vector3Int(Mathf.RoundToInt(f.x), 0, Mathf.RoundToInt(f.z));
            _doors.Add((p, d, con.HalfWidth));
        }
    }

    public bool IsVisited(int module) => module >= 0 && module < _visited.Length && (_visited[module] || RevealAll);

    /// <summary>Descubre un módulo (al entrar; online también por lo que descubran los demás).</summary>
    public void Visit(int module)
    {
        if (module < 0 || module >= _visited.Length || _visited[module]) return;
        _visited[module] = true;
        MarkDirty(module);
        Discovered?.Invoke(module);
    }

    void MarkDirty(int module)
    {
        var layout = Builder.CurrentLayout;
        var pm = layout.modules[module];
        foreach (var c in Builder.Shapes[pm.def].cells) _dirty.Add((pm.cell + ProcGrid.Rotate(c, pm.rot)).y);
    }

    void Update()
    {
        var b = Builder;
        if (b.player != null && _visited.Length > 0) Visit(b.ModuleIndexAt(b.player.position));
        var kb = Keyboard.current;
        IsShowing = kb != null && kb[showKey].isPressed && b.CurrentLayout != null;
        if (!IsShowing) _hasView = false;   // al abrirlo, la vista empieza ya en el jugador
        if (kb != null && kb[revealAllKey].wasPressedThisFrame) RevealAll = !RevealAll;
    }

    // ------------------------------------------------------------------ dibujo

    const int Solid = -3;   // roca maciza en el dibujo
    float CellPx => ProcGrid.CellSize * pixelsPerMeter;
    const int Margin = 12;
    int Width => Mathf.CeilToInt((_maxX - _minX + 1) * CellPx) + Margin * 2;
    int Height => Mathf.CeilToInt((_maxZ - _minZ + 1) * CellPx) + Margin * 2;

    /// <summary>Metros (local del builder) → píxel del dibujo.</summary>
    public Vector2 ToPixel(Vector3 local) => new Vector2(
        (local.x - (_minX * ProcGrid.CellSize - ProcGrid.HalfCell)) * pixelsPerMeter + Margin,
        (local.z - (_minZ * ProcGrid.CellSize - ProcGrid.HalfCell)) * pixelsPerMeter + Margin);

    /// <summary>Dibujo de una planta (se rehace si cambió algo).</summary>
    public Texture2D FloorTexture(int floor)
    {
        if (_visited.Length == 0) return null;
        if (!_textures.TryGetValue(floor, out var tex) || tex == null)
        {
            tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _textures[floor] = tex;
            _dirty.Add(floor);
        }
        if (_dirty.Remove(floor)) Paint(floor, tex);
        return tex;
    }

    void Paint(int floor, Texture2D tex)
    {
        int w = tex.width, h = tex.height;
        var own = new int[w * h];
        var door = new bool[w * h];
        for (int i = 0; i < own.Length; i++) own[i] = -1;
        var layout = Builder.CurrentLayout;

        void Fill(float x0, float z0, float x1, float z1, int value, bool onlyEmpty)
        {
            var a = ToPixel(new Vector3(x0, 0f, z0));
            var c = ToPixel(new Vector3(x1, 0f, z1));
            int px0 = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(a.x, c.x)), 0, w), px1 = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(a.x, c.x)), 0, w);
            int py0 = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(a.y, c.y)), 0, h), py1 = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(a.y, c.y)), 0, h);
            for (int y = py0; y < py1; y++)
                for (int x = px0; x < px1; x++)
                {
                    int i = y * w + x;
                    if (value == int.MinValue) { door[i] = true; continue; }
                    if (onlyEmpty && own[i] != -1) continue;
                    own[i] = value;
                }
        }

        // Suelo de los módulos descubiertos: salas y pasillos (anchos) llenan sus celdas.
        for (int m = 0; m < layout.modules.Count; m++)
        {
            if (!IsVisited(m)) continue;
            var pm = layout.modules[m];
            var shape = Builder.Shapes[pm.def];
            float hc = ProcGrid.HalfCell;
            foreach (var c in shape.cells)
            {
                var g = pm.cell + ProcGrid.Rotate(c, pm.rot);
                if (g.y != floor) continue;
                var ctr = ProcGrid.CellToLocal(g);
                Fill(ctr.x - hc, ctr.z - hc, ctr.x + hc, ctr.z + hc, m, false);
            }
        }

        // Huecos de puerta (2 m) y uniones anchas de pasillo (4 m), 0,5 m a cada lado. Hacia lo desconocido, un trozo abierto.
        foreach (var (p, d, half) in _doors)
        {
            if (ProcGrid.IndexY(p.y + 0.01f) != floor) continue;
            var lat = new Vector3(Mathf.Abs(d.z), 0f, Mathf.Abs(d.x));
            // El centro del hueco cae en una esquina de celda: se mira un poco de lado para no quedar justo en la raya.
            _owner.TryGetValue(ProcGrid.LocalToCell(p - (Vector3)d * ProcGrid.HalfCell + lat * 0.1f), out int ma);
            _owner.TryGetValue(ProcGrid.LocalToCell(p + (Vector3)d * ProcGrid.HalfCell + lat * 0.1f), out int mb);
            if (!IsVisited(ma) && !IsVisited(mb)) continue;
            if (IsHidden(p)) continue;
            var a0 = p - lat * half - (Vector3)d * 0.5f;
            var a1 = p + lat * half + (Vector3)d * 0.5f;
            Fill(a0.x, a0.z, a1.x, a1.z, int.MinValue, false);
            Fill(a0.x, a0.z, a1.x, a1.z, -2, true);
        }

        FillSmallHoles(own, w, h, Mathf.RoundToInt(2f * 2f * pixelsPerMeter * pixelsPerMeter * 1.2f));

        // Color: suelo, trozos de puerta y paredes (borde con otro módulo o con nada, salvo en los huecos de puerta).
        int wallPx = Mathf.Max(1, Mathf.RoundToInt(pixelsPerMeter * 0.2f));
        var px = new Color32[w * h];
        Color32 clear = new Color32(0, 0, 0, 0), floorC = floorInk, stubC = stubInk, wallC = wallInk;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                int o = own[i];
                if (o == -1) { px[i] = clear; continue; }
                if (o == Solid) { px[i] = wallC; continue; }
                bool wall = false;
                for (int k = 1; k <= wallPx && !wall; k++)
                {
                    wall |= Edge(x + k, y) || Edge(x - k, y) || Edge(x, y + k) || Edge(x, y - k);
                }
                px[i] = wall ? wallC : o == -2 ? stubC : floorC;

                bool Edge(int qx, int qy)
                {
                    if (o == -2) return false;                      // el trozo de puerta hacia lo desconocido no lleva pared
                    if (qx < 0 || qy < 0 || qx >= w || qy >= h) return true;
                    int q = qy * w + qx;
                    if (own[q] == o) return false;
                    return !(door[i] && door[q]);                   // dentro del hueco de puerta no hay pared
                }
            }
        PaintStairs(floor, px, w, h);
        tex.SetPixels32(px);
        tex.Apply(false);
    }

    /// <summary>
    /// Peldaños en las escaleras descubiertas: rayas a lo ancho que se acortan hacia arriba (el lado estrecho es el que sube).
    /// El tramo son las celdas que un módulo ocupa a la vez en esta planta y en la de arriba o la de abajo.
    /// </summary>
    void PaintStairs(int floor, Color32[] px, int w, int h)
    {
        var layout = Builder.CurrentLayout;
        for (int m = 0; m < layout.modules.Count; m++)
        {
            var pm = layout.modules[m];
            var shape = Builder.Shapes[pm.def];
            if (!IsVisited(m) || shape.Floors < 2) continue;

            // Hacia dónde sube: de las celdas más bajas a las más altas.
            int minY = int.MaxValue, maxY = int.MinValue;
            foreach (var c in shape.cells) { minY = Mathf.Min(minY, c.y); maxY = Mathf.Max(maxY, c.y); }
            Vector3 low = Vector3.zero, high = Vector3.zero;
            int nLow = 0, nHigh = 0;
            foreach (var c in shape.cells)
            {
                if (c.y == minY) { low += ProcGrid.Rotate(c, pm.rot); nLow++; }
                if (c.y == maxY) { high += ProcGrid.Rotate(c, pm.rot); nHigh++; }
            }
            var up = high / nHigh - low / nLow;
            bool alongX = Mathf.Abs(up.x) > Mathf.Abs(up.z);
            float sign = (alongX ? up.x : up.z) < 0f ? -1f : 1f;

            // Límites del tramo en esta planta (metros, local del builder).
            Vector3 lo = Vector3.one * float.MaxValue, hi = Vector3.one * float.MinValue;
            foreach (var c in shape.cells)
            {
                var g = pm.cell + ProcGrid.Rotate(c, pm.rot);
                bool run = _owner.TryGetValue(g + Vector3Int.up, out int o) && o == m || _owner.TryGetValue(g + Vector3Int.down, out o) && o == m;
                if (g.y != floor || !run) continue;
                var ctr = ProcGrid.CellToLocal(g);
                lo = Vector3.Min(lo, ctr - Vector3.one * ProcGrid.HalfCell);
                hi = Vector3.Max(hi, ctr + Vector3.one * ProcGrid.HalfCell);
            }
            if (lo.x > hi.x) continue;
            float len = alongX ? hi.x - lo.x : hi.z - lo.z, wid = alongX ? hi.z - lo.z : hi.x - lo.x;
            var mid0 = (lo + hi) * 0.5f;
            int n = Mathf.Max(2, Mathf.RoundToInt(len / 0.6f));
            for (int i = 0; i < n; i++)
            {
                float t = (i + 0.5f) / n, along = (t - 0.5f) * len * sign;
                float half = Mathf.Lerp(0.4f, 0.12f, t) * wid;
                var mid = new Vector3(mid0.x, 0f, mid0.z) + (alongX ? new Vector3(along, 0f, 0f) : new Vector3(0f, 0f, along));
                var ext = alongX ? new Vector3(0.08f, 0f, half) : new Vector3(half, 0f, 0.08f);
                Vector2 p0 = ToPixel(mid - ext), p1 = ToPixel(mid + ext);
                for (int y = Mathf.Max(0, Mathf.RoundToInt(p0.y)); y < Mathf.Min(h, Mathf.RoundToInt(p1.y)); y++)
                    for (int x = Mathf.Max(0, Mathf.RoundToInt(p0.x)); x < Mathf.Min(w, Mathf.RoundToInt(p1.x)); x++)
                        px[y * w + x] = wallInk;
            }
        }
    }

    /// <summary>
    /// Huecos pequeños totalmente rodeados por lo dibujado (roca entre pasillos y salas) → macizo.
    /// Los grandes no se tocan: pueden ser zonas sin explorar.
    /// </summary>
    static void FillSmallHoles(int[] own, int w, int h, int maxPixels)
    {
        var seen = new bool[own.Length];
        var region = new List<int>();
        var stack = new Stack<int>();
        for (int start = 0; start < own.Length; start++)
        {
            if (seen[start] || own[start] != -1) continue;
            region.Clear();
            bool touchesBorder = false;
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                region.Add(i);
                int x = i % w, y = i / w;
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1) touchesBorder = true;
                if (x > 0) Push(i - 1);
                if (x < w - 1) Push(i + 1);
                if (y > 0) Push(i - w);
                if (y < h - 1) Push(i + w);
            }
            if (!touchesBorder && region.Count <= maxPixels)
                foreach (int i in region) own[i] = Solid;
        }

        void Push(int j)
        {
            if (seen[j] || own[j] != -1) return;
            seen[j] = true;
            stack.Push(j);
        }
    }

    // ------------------------------------------------------------------ pantalla

    void OnGUI()
    {
        if (!IsShowing || Event.current.type != EventType.Repaint) return;
        var b = Builder;
        int floor = b.player != null ? ProcGrid.IndexY(b.transform.InverseTransformPoint(b.player.position).y + 0.5f) : 0;
        var tex = FloorTexture(floor);
        if (tex == null) return;
        EnsureAssets();

        // Ventana centrada que no ocupa toda la pantalla. Escala fija: si el mapa no cabe, sigue al jugador.
        float vh = Screen.height * screenFraction;
        float vw = Mathf.Min(Screen.width * screenFraction, vh * 1.4f);
        var view = new Rect((Screen.width - vw) * 0.5f, (Screen.height - vh) * 0.5f, vw, vh);
        var paper = new Rect(view.x - 24f, view.y - 34f, view.width + 48f, view.height + 58f);
        float scale = vh / metersVisible / pixelsPerMeter;      // píxel del dibujo → píxel de pantalla
        float tw = tex.width * scale, th = tex.height * scale;

        // Centro de la vista en píxeles del dibujo: el jugador (suavizado), o el centro si cabe.
        Vector2 target = new Vector2(tex.width * 0.5f, tex.height * 0.5f);
        if (b.player != null) target = ToPixel(b.transform.InverseTransformPoint(b.player.position));
        target.x = Follow(target.x, tex.width, vw / scale);
        target.y = Follow(target.y, tex.height, vh / scale);
        if (!_hasView || (target - _view).sqrMagnitude > 400f * 400f) _view = target;
        else _view = Vector2.Lerp(_view, target, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
        _hasView = true;
        // Esquina del dibujo dentro de la ventana (la Y de la textura va hacia arriba, la de la pantalla hacia abajo).
        var area = new Rect(vw * 0.5f - _view.x * scale, vh * 0.5f - (tex.height - _view.y) * scale, tw, th);

        GUI.DrawTexture(paper, _paper);
        GUI.BeginGroup(view);
        GUI.DrawTexture(area, tex);

        Vector2 ToScreen(Vector3 world)
        {
            var p = ToPixel(b.transform.InverseTransformPoint(world));
            return new Vector2(area.x + p.x * scale, area.yMax - p.y * scale);
        }
        bool Here(Vector3 world, out int m)
        {
            m = b.ModuleIndexAt(world);
            return IsVisited(m) && ProcGrid.IndexY(b.transform.InverseTransformPoint(world).y + 0.5f) == floor;
        }

        // Fuegos encendidos, barriles y guillotinas bajadas de lo descubierto.
        foreach (var f in Flammable.All)
            if (f != null && f.IsBurning && !HeldTorch(f) && Here(f.FirePosition, out _))
                Dot(ToScreen(f.FirePosition), 7f, fireInk);
        foreach (var bar in FindObjectsByType<PowderBarrel>(FindObjectsSortMode.None))
            if (Here(bar.transform.position, out _)) Dot(ToScreen(bar.transform.position), 6f, barrelInk);
        // Monstruos (pruebas): siempre, aunque no se haya descubierto su sala.
        if (showMonsters)
            foreach (var mon in MonsterAI.All)
                if (mon != null && mon.Current != MonsterAI.State.Dead && ProcGrid.IndexY(b.transform.InverseTransformPoint(mon.transform.position).y + 0.5f) == floor)
                {
                    var mp = ToScreen(mon.transform.position);
                    Dot(mp, 15f, new Color(0.1f, 0f, 0f, 1f));
                    Dot(mp, 11f, monsterInk);
                }
        var doors = b.GetComponent<DoorPlacer>();
        if (doors != null)
            foreach (var g in doors.Guillotines)
                if (g != null && !g.IsOpen && (Here(g.transform.position + g.transform.forward, out _) || Here(g.transform.position - g.transform.forward, out _)))
                {
                    var a = ToScreen(g.transform.position - g.transform.right);
                    var c = ToScreen(g.transform.position + g.transform.right);
                    Line(a, c, 4f, wallInk);
                }

        // Jugador: flecha hacia donde mira.
        if (b.player != null)
        {
            var p = ToScreen(b.player.position);
            var fwd = b.transform.InverseTransformDirection(b.player.forward);
            float angle = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, p);
            var old = GUI.color;
            GUI.color = playerInk;
            GUI.DrawTexture(new Rect(p.x - 9f, p.y - 11f, 18f, 22f), _arrow);
            GUI.color = old;
            GUI.matrix = m;
        }
        GUI.EndGroup();

        int depth = b.CurrentLayout != null && b.CurrentLayout.modules.Count > 0 ? b.CurrentLayout.modules[0].cell.y - floor : 0;
        string title = depth <= 0 ? "Entrada" : $"Piso {depth}";
        GUI.Label(new Rect(paper.x + 20f, paper.y + 6f, 400f, 24f), title + (RevealAll ? "  (todo descubierto · F2)" : ""), _label);
    }

    /// <summary>
    /// Centro de la vista en un eje: si el dibujo cabe, su centro; si no, el jugador,
    /// sin dejar ver más allá del borde del dibujo.
    /// </summary>
    static float Follow(float player, float size, float window)
    {
        if (size <= window) return size * 0.5f;
        return Mathf.Clamp(player, window * 0.5f, size - window * 0.5f);
    }

    static bool HeldTorch(Flammable f)
    {
        var t = f.GetComponent<TorchItem>();
        return t != null && t.Holder != null;
    }

    void Dot(Vector2 p, float size, Color c)
    {
        var old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(new Rect(p.x - size * 0.5f, p.y - size * 0.5f, size, size), _dot);
        GUI.color = old;
    }

    void Line(Vector2 a, Vector2 b, float width, Color c)
    {
        var m = GUI.matrix;
        float angle = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
        GUIUtility.RotateAroundPivot(angle, a);
        var old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, Vector2.Distance(a, b), width), Texture2D.whiteTexture);
        GUI.color = old;
        GUI.matrix = m;
    }

    void EnsureAssets()
    {
        if (_paper == null) _paper = MakePaper(256);
        if (_dot == null) _dot = MakeDot(32);
        if (_arrow == null) _arrow = MakeArrow(32);
        if (_label == null)
        {
            _label = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
            _label.normal.textColor = wallInk;
        }
    }

    /// <summary>Pergamino: beige con manchas suaves y bordes más oscuros.</summary>
    public static Texture2D MakePaper(int size)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.04f, y * 0.04f) * 0.6f + Mathf.PerlinNoise(x * 0.15f + 30f, y * 0.15f) * 0.4f;
                float ex = Mathf.Min(x, size - 1 - x) / (size * 0.5f), ey = Mathf.Min(y, size - 1 - y) / (size * 0.5f);
                float edge = Mathf.Clamp01(Mathf.Min(ex, ey) * 4f);
                float v = Mathf.Lerp(0.55f, 1f, edge) * (0.88f + 0.12f * n);
                px[y * size + x] = new Color(0.93f * v, 0.85f * v, 0.68f * v, 0.97f);
            }
        t.SetPixels32(px);
        t.Apply(false);
        return t;
    }

    /// <summary>Imagen del mapa sobre pergamino (para capturas y pruebas), con un punto en 'marker' si se da.</summary>
    public Texture2D ComposePreview(int floor, Vector3? markerWorld = null)
    {
        var map = FloorTexture(floor);
        if (map == null) return null;
        int w = map.width + 48, h = map.height + 48;
        var paper = MakePaper(256);
        var outTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var mp = map.GetPixels32();
        var res = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = paper.GetPixelBilinear(x / (float)w, y / (float)h);
                int mx = x - 24, my = y - 24;
                if (mx >= 0 && my >= 0 && mx < map.width && my < map.height)
                {
                    Color m = mp[my * map.width + mx];
                    c = Color.Lerp(c, new Color(m.r, m.g, m.b, 1f), m.a);
                }
                if (markerWorld.HasValue)
                {
                    var p = ToPixel(Builder.transform.InverseTransformPoint(markerWorld.Value)) + new Vector2(24f, 24f);
                    if ((new Vector2(x, y) - p).sqrMagnitude < 25f) c = playerInk;
                }
                c.a = 1f;
                res[y * w + x] = c;
            }
        outTex.SetPixels32(res);
        outTex.Apply(false);
        DestroyTex(paper);
        return outTex;
    }

    static Texture2D MakeDot(int size)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(r - d)));
            }
        t.Apply(false);
        return t;
    }

    /// <summary>Flecha blanca que apunta hacia arriba (se tiñe con GUI.color).</summary>
    static Texture2D MakeArrow(int size)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // En GUI la Y va hacia abajo: la punta está en la fila de arriba de la textura (y alto).
                float v = y / (float)(size - 1);            // 0 abajo, 1 punta
                float half = (1f - v) * 0.5f;               // anchura del triángulo
                float u = Mathf.Abs(x / (float)(size - 1) - 0.5f);
                bool inside = u <= half;
                t.SetPixel(x, y, inside ? Color.white : new Color(1f, 1f, 1f, 0f));
            }
        t.Apply(false);
        return t;
    }

    static void DestroyTex(Texture2D t)
    {
        if (Application.isPlaying) Destroy(t); else DestroyImmediate(t);
    }
}
