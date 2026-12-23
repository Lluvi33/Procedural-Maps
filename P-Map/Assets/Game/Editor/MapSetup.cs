using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Mapa de la mazmorra en el juego (DungeonMap): escena, test y capturas.</summary>
public static class MapSetup
{
    public static void SetupScene(MapBuilder builder)
    {
        // Se vuelve a crear para que coja los valores por defecto actuales (resolución y tintas).
        var old = builder.GetComponent<DungeonMap>();
        if (old != null) Object.DestroyImmediate(old);
        builder.gameObject.AddComponent<DungeonMap>();
    }

    static readonly Vector3Int[] Dirs =
        { new Vector3Int(0, 0, 1), new Vector3Int(1, 0, 0), new Vector3Int(0, 0, -1), new Vector3Int(-1, 0, 0) };

    public static bool TestInScene(string scenePath)
    {
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        var map = builder.GetComponent<DungeonMap>();
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Mapa: " + m); }
        if (map == null) { Fail("el MapBuilder no tiene DungeonMap"); return false; }

        int levels = builder.settings.floors;
        builder.settings.floors = 1;   // un solo piso para la prueba (se deja como estaba al final)
        builder.Generate(4242);
        map.Build(builder);
        var layout = builder.CurrentLayout;
        float Alpha(Vector3 world)
        {
            var tex = map.FloorTexture(0);
            var p = map.ToPixel(builder.transform.InverseTransformPoint(world));
            return tex.GetPixel(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y)).a;
        }
        bool IsWall(Vector3 world)
        {
            var tex = map.FloorTexture(0);
            var p = map.ToPixel(builder.transform.InverseTransformPoint(world));
            var c = tex.GetPixel(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y));
            return Mathf.Abs(c.r - map.wallInk.r) < 0.02f && Mathf.Abs(c.g - map.wallInk.g) < 0.02f && c.a > 0.9f;
        }
        Vector3 Center(int m) => builder.transform.TransformPoint(ProcGrid.CellToLocal(layout.modules[m].cell));

        // Sin descubrir no se ve nada.
        var tex0 = map.FloorTexture(0);
        if (tex0.GetPixels32().Any(c => c.a > 0)) Fail("se ve algo sin haber explorado");

        // Descubrir la sala inicial: se ve ella, no las demás.
        map.Visit(0);
        if (Alpha(builder.GetSpawnPoint().position) <= 0f) Fail("no se ve la sala inicial tras visitarla");
        int far = Enumerable.Range(1, layout.modules.Count - 1)
            .Where(m => layout.modules[m].cell.y == 0)
            .OrderByDescending(m => (Center(m) - Center(0)).sqrMagnitude).First();
        if (Alpha(Center(far)) > 0f) Fail("se ve una sala sin visitar");

        // Hueco de puerta en la sala inicial (sin pared) y pared donde no hay puerta.
        var link = layout.links.First(l => (l.moduleA == 0 || l.moduleB == 0) && !builder.Instances[l.moduleA].GetConnectors()[l.connA].IsVertical);
        var con = builder.Instances[link.moduleA].GetConnectors()[link.connA].transform;
        if (IsWall(con.position) || Alpha(con.position) <= 0f) Fail("la puerta de la sala inicial no se dibuja como hueco");
        var shape0 = builder.Shapes[layout.modules[0].def];
        var cells0 = shape0.cells.Select(c => layout.modules[0].cell + ProcGrid.Rotate(c, layout.modules[0].rot)).ToList();
        bool foundWall = false, wallOk = false;
        foreach (var c in cells0)
            foreach (var d in Dirs)
            {
                if (foundWall || cells0.Contains(c + d)) continue;
                var edge = builder.transform.TransformPoint(ProcGrid.CellToLocal(c) + (Vector3)d * (ProcGrid.HalfCell - 0.1f));
                var doorHere = layout.links.Any(l =>
                {
                    var cc = builder.Instances[l.moduleA].GetConnectors()[l.connA].transform.position;
                    return (cc - (edge + Vector3.Scale(d, Vector3.one) * 0.1f)).sqrMagnitude < 0.5f;
                });
                if (doorHere) continue;
                foundWall = true;
                wallOk = IsWall(edge);
            }
        if (foundWall && !wallOk) Fail("no se dibuja la pared de la sala inicial");

        // Todo descubierto: se ve la sala lejana.
        map.RevealAll = true;
        if (Alpha(Center(far)) <= 0f) Fail("con todo descubierto no se ve la sala lejana");
        map.RevealAll = false;

        Debug.Log($"[Test] Mapa: {map.FloorTexture(0).width}×{map.FloorTexture(0).height} px; descubrir, puertas y paredes " + (ok ? "OK" : "con fallos"));
        builder.Clear();
        builder.settings.floors = levels;
        EditorSceneManager.SaveScene(scene);
        return ok;
    }

    /// <summary>Capturas del mapa: a medio explorar (primeros módulos) y todo descubierto.</summary>
    public static void Capture(MapBuilder builder, string dir, int seed)
    {
        var map = builder.GetComponent<DungeonMap>();
        if (map == null) return;
        map.Build(builder);
        // A medio explorar: la sala inicial y lo que hay a 3 puertas o menos.
        var dist = Populator.Distances(builder.CurrentLayout);
        for (int m = 0; m < dist.Length; m++) if (dist[m] >= 0 && dist[m] <= 3) map.Visit(m);
        int first = Mathf.Max(0, builder.CurrentLayout.modules[0].cell.y - 1);   // el primer piso: la entrada es una sala sola
        Save(map.ComposePreview(first, builder.GetSpawnPoint().position), System.IO.Path.Combine(dir, $"map_{seed}_dungeonmap_partial.png"));
        map.RevealAll = true;
        Save(map.ComposePreview(first, builder.GetSpawnPoint().position), System.IO.Path.Combine(dir, $"map_{seed}_dungeonmap_all.png"));
        map.RevealAll = false;
    }

    static void Save(Texture2D t, string path)
    {
        if (t == null) return;
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
    }
}
