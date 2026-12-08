using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEngine;

/// <summary>
/// Prueba el generador con varios pisos usando formas definidas en código (no son módulos del juego):
/// escalera 1×2 que sube un piso y agujero (DropDown → DropLanding, solo bajada).
/// </summary>
public static class MultiFloorTest
{
    static readonly Vector3Int N = new Vector3Int(0, 0, 1), S = new Vector3Int(0, 0, -1),
                               E = new Vector3Int(1, 0, 0), W = new Vector3Int(-1, 0, 0),
                               Up = new Vector3Int(0, 1, 0), Down = new Vector3Int(0, -1, 0);

    public static bool Run(int count)
    {
        var shapes = new List<ModuleShape>
        {
            Shape("t_start", new[] { "Room", "Start" }, 1f, 1, null, Cells(V(0, 0, 0)),
                Con(V(0, 0, 0), N), Con(V(0, 0, 0), E), Con(V(0, 0, 0), S), Con(V(0, 0, 0), W)),
            Shape("t_corr", new[] { "Corridor" }, 3f, -1, null, Cells(V(0, 0, 0)), Con(V(0, 0, 0), N), Con(V(0, 0, 0), S)),
            Shape("t_corner", new[] { "Corridor" }, 2f, -1, null, Cells(V(0, 0, 0)), Con(V(0, 0, 0), S), Con(V(0, 0, 0), E)),
            Shape("t_tee", new[] { "Corridor" }, 1.2f, -1, null, Cells(V(0, 0, 0)), Con(V(0, 0, 0), S), Con(V(0, 0, 0), E), Con(V(0, 0, 0), W)),
            Shape("t_room", new[] { "Room" }, 1f, -1, null, Cells(V(0, 0, 0), V(1, 0, 0)),
                Con(V(0, 0, 0), S), Con(V(1, 0, 0), N), Con(V(0, 0, 0), W), Con(V(1, 0, 0), E)),
            // Escalera: 1×2 en planta, dos pisos de alto. Entra abajo por S, sale arriba por N.
            Shape("t_stairs", new[] { "Stairs" }, 1.2f, -1, null, Cells(V(0, 0, 0), V(0, 0, 1), V(0, 1, 0), V(0, 1, 1)),
                Con(V(0, 0, 0), S), Con(V(0, 1, 1), N)),
            // Sala con agujero en el suelo y sala de aterrizaje. Sin restricción de piso: el generador no debe ponerla en el 0 (daría al vacío).
            Shape("t_drop", new[] { "Room" }, 1f, -1, null, Cells(V(0, 0, 0)),
                Con(V(0, 0, 0), S), Con(V(0, 0, 0), N), Con(V(0, 0, 0), Down, ConnectorType.DropDown)),
            Shape("t_landing", new[] { "Room" }, 1f, -1, new[] { 0 }, Cells(V(0, 0, 0)),
                Con(V(0, 0, 0), S), Con(V(0, 0, 0), E), Con(V(0, 0, 0), Up, ConnectorType.DropLanding)),
        };

        var s = new GenerationSettings { floors = 2, targetModules = 45, minModules = 15, requireReturnPath = true, maxAttempts = 30 };
        int fails = 0, valid = 0, upper = 0, drops = 0;
        for (int seed = 1; seed <= count; seed++)
        {
            var a = LayoutGenerator.Generate(shapes, s, seed, 1);
            var b = LayoutGenerator.Generate(shapes, s, seed, 1);
            string err = ProjectSetup.Check(a, shapes);
            if (err == null && Hash(a) != Hash(b)) err = "no es determinista";
            if (err == null && a.valid) err = CheckDirected(a, shapes);
            if (err == null && a.modules.Any(m => m.cell.y == 0 && shapes[m.def].connectors.Any(c => c.type == ConnectorType.DropDown)))
                err = "agujero en el piso más bajo (daría al vacío)";
            if (err != null) { fails++; if (fails <= 10) Debug.LogError($"[Test] Pisos, semilla {seed}: {err}"); continue; }
            if (a.valid) valid++;
            if (a.modules.Any(m => m.cell.y > 0)) upper++;
            drops += a.links.Count(l => l.oneWay);
        }
        foreach (var sh in shapes) Object.DestroyImmediate(sh.def);

        string msg = $"[Test] Pisos: {count} semillas · fallos {fails} · válidas {valid} · con piso 1: {upper} · agujeros usados: {drops}";
        bool ok = fails == 0 && valid == count && upper > count / 2 && drops > 0;
        if (ok) Debug.Log(msg); else Debug.LogError(msg);
        return ok;
    }

    /// <summary>Con un layout válido: todo alcanzable desde 0 respetando sentido único, y todo puede volver a 0.</summary>
    static string CheckDirected(Layout l, List<ModuleShape> shapes)
    {
        int n = l.modules.Count;
        foreach (var k in l.links)
            if (k.oneWay && shapes[l.modules[k.moduleA].def].connectors[k.connA].type != ConnectorType.DropDown)
                return "enlace de sentido único que no empieza en un DropDown";
        bool Reach(bool reverse)
        {
            var seen = new bool[n];
            var q = new List<int> { 0 };
            seen[0] = true;
            for (int i = 0; i < q.Count; i++)
                foreach (var k in l.links)
                {
                    int from = reverse ? k.moduleB : k.moduleA, to = reverse ? k.moduleA : k.moduleB;
                    if (from == q[i] && !seen[to]) { seen[to] = true; q.Add(to); }
                    if (!k.oneWay && to == q[i] && !seen[from]) { seen[from] = true; q.Add(from); }
                }
            return q.Count == n;
        }
        if (!Reach(false)) return "algo no es alcanzable desde el inicio";
        if (!Reach(true)) return "hay módulos sin camino de vuelta";
        return null;
    }

    static uint Hash(Layout l)
    {
        uint h = 2166136261u;
        void Add(int v) { unchecked { h = (h ^ (uint)v) * 16777619u; } }
        foreach (var m in l.modules) { Add(m.def); Add(m.cell.x); Add(m.cell.y); Add(m.cell.z); Add(m.rot); }
        foreach (var k in l.links) { Add(k.moduleA); Add(k.connA); Add(k.moduleB); Add(k.connB); Add(k.oneWay ? 1 : 0); }
        foreach (var p in l.plugs) { Add(p.module); Add(p.conn); }
        return h;
    }

    static Vector3Int V(int x, int y, int z) => new Vector3Int(x, y, z);
    static Vector3Int[] Cells(params Vector3Int[] c) => c;

    static ShapeConnector Con(Vector3Int owner, Vector3Int dir, ConnectorType type = ConnectorType.Normal) =>
        new ShapeConnector { owner = owner, dir = dir, type = type, allowedTags = new string[0], requiredTags = new string[0] };

    static ModuleShape Shape(string id, string[] tags, float weight, int maxCount, int[] floors, Vector3Int[] cells, params ShapeConnector[] cons)
    {
        var def = ScriptableObject.CreateInstance<ModuleDefinition>();
        def.id = id;
        def.tags = tags;
        def.weight = weight;
        def.maxCount = maxCount;
        def.allowedFloors = floors ?? new int[0];
        def.forbiddenNeighborTags = new string[0];
        return new ModuleShape { def = def, cells = cells, connectors = cons, isCorridor = tags.Contains("Corridor") };
    }
}
