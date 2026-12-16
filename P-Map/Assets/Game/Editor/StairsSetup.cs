using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.ProBuilder;

/// <summary>
/// Módulo de escalera (Corridor_Stairs): un pasillo que sube un piso (5 m). Lo crea DungeonModulesSetup junto a los demás.
/// Planta de 3 × 12 m (rejilla de 0,5 m): entrada llana abajo (z 0-2,75), peldaños (2,75-9) y salida llana arriba (9-12).
/// Abajo ocupa z 0-9 y arriba z 3,5-12. Entra por el sur y sale por el norte, un piso más arriba.
/// </summary>
public static class StairsSetup
{
    const string Name = "Corridor_Stairs";
    const string DefPath = ProjectSetup.Root + "/Definitions/MD_" + Name + ".asset";

    const float H = 3.6f;                          // altura libre, como los pasillos
    const float T = 0.2f;                          // grosor de pared
    const float Outer = 3f;                        // ancho exterior
    const float W = Outer - 2f * T;                // ancho libre (2,6 m)
    const float Length = 12f;
    const float Rise = ProcGrid.FloorHeight;       // 5 m
    const int Steps = 25;                          // peldaños de 20 cm
    const float StairEnd = 9f, StairLength = 6.25f; // de z = 2,75 a 9 (huella de 25 cm, 38,7° como antes): sitio para abrir una puerta en cada extremo
    const float LowCeilingEnd = 3.5f;              // techo de la entrada hasta aquí: debajo quedan 2,8 m sobre la rampa (con 4,5 quedaban 2,2 y al bajar se chocaba la cabeza: 2026-12-14)
    static readonly Vector3 Corner = new Vector3(ProcGrid.HalfCell, 0f, ProcGrid.HalfCell);   // dibujado desde la esquina; pivote a 0,25 m

    /// <summary>La escalera, con su Module y sus celdas (sin guardar). La guarda DungeonModulesSetup.</summary>
    internal static GameObject Build()
    {
        var floor = Mat("M_CorridorFloor");
        var wall = Mat("M_Wall");
        var ceil = Mat("M_Ceiling");
        var go = new GameObject(Name);
        var geo = ProjectSetup.Child(go.transform, "Geometry");
        const float cx = Outer / 2f;   // eje de la escalera (desde la esquina)

        // Cajas por sus límites, medidas desde la esquina sur-oeste del módulo.
        void Box(string name, float x0, float x1, float y0, float y1, float z0, float z1, Material mat) =>
            ProjectSetup.Box(geo, name, new Vector3(x0 + x1, y0 + y1, z0 + z1) / 2f - Corner, new Vector3(x1 - x0, y1 - y0, z1 - z0), mat);

        // Abajo: suelo hasta el final de los peldaños y techo de la entrada.
        Box("Floor", 0f, Outer, -0.2f, 0f, 0f, StairEnd, floor);
        Box("Ceiling", 0f, Outer, H, H + 0.2f, 0f, LowCeilingEnd, ceil);
        // Arriba: salida llana y techo sobre todo el hueco de la escalera.
        Box("Floor_Top", 0f, Outer, Rise - 0.2f, Rise, StairEnd, Length, floor);
        Box("Ceiling_Top", 0f, Outer, Rise + H, Rise + H + 0.2f, LowCeilingEnd, Length, ceil);
        // Cierra el hueco de la escalera por encima del techo de la entrada.
        Box("Wall_Shaft", T, Outer - T, H + 0.2f, Rise + H, LowCeilingEnd, LowCeilingEnd + T, wall);
        foreach (int s in new[] { 0, 1 })
        {
            string n = s == 0 ? "W" : "E";
            float a = s == 0 ? 0f : Outer - T, b = a + T;
            Box("Wall_" + n, a, b, 0f, H, 0f, LowCeilingEnd, wall);
            Box("Wall_Stairs_" + n, a, b, 0f, Rise + H, LowCeilingEnd, StairEnd, wall);
            Box("Wall_Top_" + n, a, b, Rise, Rise + H, StairEnd, Length, wall);
        }

        // Peldaños: una sola malla de ProBuilder, sin collider. Se pisa una rampa invisible que pasa por el borde de cada
        // peldaño: el jugador sube sin saltitos, los monstruos tienen NavMesh y los barriles ruedan.
        float z = StairEnd - StairLength, run = StairLength / Steps;
        var stairs = ShapeGenerator.GenerateStair(PivotLocation.Center, new Vector3(W, Rise, StairLength), Steps, false);
        stairs.gameObject.name = "Steps";
        stairs.transform.SetParent(geo, false);
        stairs.transform.localPosition = Vector3.zero;
        stairs.TranslateVertices(Enumerable.Range(0, stairs.vertexCount).ToArray(), new Vector3(cx, Rise / 2f, z + StairLength / 2f) - Corner);
        stairs.SetMaterial(stairs.faces, floor);
        stairs.ToMesh();
        stairs.Refresh();

        Vector3 foot = new Vector3(cx, 0f, z - run) - Corner, top = new Vector3(cx, Rise, StairEnd - run) - Corner;
        var ramp = ProjectSetup.Child(geo, "Ramp_Collider");
        ramp.localRotation = Quaternion.LookRotation(top - foot);
        ramp.localPosition = (foot + top) / 2f - ramp.localRotation * Vector3.up * 0.1f;
        ramp.gameObject.AddComponent<BoxCollider>().size = new Vector3(W, 0.2f, (top - foot).magnitude);
        var landing = ProjectSetup.Child(geo, "Landing_Collider").gameObject.AddComponent<BoxCollider>();   // último peldaño
        landing.center = new Vector3(cx, Rise - 0.1f, StairEnd - run / 2f) - Corner;
        landing.size = new Vector3(W, 0.2f, run);

        // Conectores en el centro de cada hueco (la escalera tiene los extremos abiertos: el hueco de 2,6 m es todo su ancho libre).
        Connector("Conn_Bottom_S", new Vector3(cx, 0f, 0f), Vector3.back);
        Connector("Conn_Top_N", new Vector3(cx, Rise, Length), Vector3.forward);
        void Connector(string name, Vector3 pos, Vector3 dir)
        {
            var t = ProjectSetup.Child(go.transform, name);
            t.localPosition = pos - Corner;
            t.localRotation = Quaternion.LookRotation(dir);
            t.gameObject.AddComponent<Connector>().type = ConnectorType.Normal;
        }

        // Antorchas a mano: buscándolas solas, alguna quedaría dentro de los peldaños.
        ProjectSetup.Slot(go.transform, "Torch_Bottom", new Vector3(T, 1.7f, 1.2f) - Corner, SlotType.Torch).transform.localRotation = Quaternion.LookRotation(Vector3.right);
        ProjectSetup.Slot(go.transform, "Torch_Top", new Vector3(Outer - T, Rise + 1.7f, 10.5f) - Corner, SlotType.Torch).transform.localRotation = Quaternion.LookRotation(Vector3.left);

        // Celdas: abajo hasta el final de los peldaños; arriba desde donde acaba el techo de la entrada.
        var mod = go.AddComponent<Module>();
        mod.cells = DungeonModulesSetup.Cells(0, Outer, StairEnd);
        mod.cells.AddRange(DungeonModulesSetup.Cells(1, Outer, Length, LowCeilingEnd));
        return go;
    }

    static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{ProjectSetup.Root}/Materials/{name}.mat");

    // ------------------------------------------------------------------ test

    /// <summary>Con los módulos reales: todos los pisos tienen habitaciones y se puede subir y bajar (jugador, NavMesh y puertas).</summary>
    public static bool TestInScene(string scenePath)
    {
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        var set = builder.moduleSet;
        var shapes = LayoutGenerator.BuildShapes(set, builder.settings.corridorTag);
        if (!shapes.Any(s => s.Floors > 1)) { Debug.Log("[Test] Escaleras: el ModuleSet no tiene ninguna, no se prueba."); return true; }
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Escaleras: " + m); }

        // ---- Datos: 2 y 3 pisos.
        var defs = set.GetAll();
        int maps = 0, stairs = 0, retries = 0, minStairs = int.MaxValue;
        foreach (var (floors, rooms) in new[] { (2, 0), (2, 10), (2, 25), (3, 0), (3, 6), (3, 12), (3, 40) })
            for (int seed = 1; seed <= 100; seed++)
            {
                var s = new GenerationSettings { floors = floors, targetRooms = rooms };
                var l = LayoutGenerator.Generate(shapes, s, seed, set.version);
                var perFloor = new int[floors];
                foreach (var m in l.modules) if (defs[m.def].HasTag(s.roomTag)) perFloor[m.cell.y]++;
                string err = ProjectSetup.Check(l, shapes);
                if (err == null && !l.valid) err = "no válido";
                if (err == null && perFloor.Any(n => n == 0)) err = $"un piso sin habitaciones ({string.Join(" + ", perFloor)})";
                if (err == null && rooms > 0 && perFloor.Sum() != rooms) err = $"salen {perFloor.Sum()} habitaciones de {rooms}";
                if (err == null && l.ComputeHash(defs) != LayoutGenerator.Generate(shapes, s, seed, set.version).ComputeHash(defs)) err = "no es determinista";
                if (err != null) Fail($"{floors} pisos, {rooms} habitaciones, semilla {seed}: {err}");
                int n2 = l.modules.Count(m => shapes[m.def].Floors > 1);
                maps++;
                stairs += n2;
                minStairs = Mathf.Min(minStairs, n2);
                if (l.attempt > 0) retries++;
            }

        // ---- Escena: un mapa de dos pisos.
        builder.settings.floors = 2;
        builder.settings.targetRooms = 15;
        builder.Generate(4242);
        var layout = builder.CurrentLayout;
        var start = builder.GetSpawnPoint().position;
        int unreachable = 0;
        for (int m = 0; m < layout.modules.Count; m++)
        {
            if (!defs[layout.modules[m].def].HasTag("Room")) continue;
            var path = new NavMeshPath();
            bool found = NavMesh.SamplePosition(builder.Instances[m].transform.position, out var hit, 1.5f, NavMesh.AllAreas)
                         && NavMesh.CalculatePath(start, hit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
            if (!found) unreachable++;
        }
        if (unreachable > 0) Fail($"{unreachable} habitaciones sin camino por el NavMesh");

        int st = layout.modules.FindIndex(m => shapes[m.def].Floors > 1);
        string walk = "";
        if (st < 0) Fail("el mapa de prueba no tiene escalera");
        else
        {
            var root = builder.Instances[st].transform;
            // Las puertas cercanas (cerradas) estorbarían al muñeco de prueba.
            foreach (var d in Object.FindObjectsByType<SwingDoor>(FindObjectsSortMode.None)) d.gameObject.SetActive(false);
            foreach (var g in Object.FindObjectsByType<GuillotineDoor>(FindObjectsSortMode.None)) g.gameObject.SetActive(false);
            Physics.SyncTransforms();
            foreach (float speed in new[] { 4f, 7f })
            {
                Vector3 bottom = new Vector3(Outer / 2f, 0f, 0.8f) - Corner, upper = new Vector3(Outer / 2f, Rise, Length - 1f) - Corner;
                var up = Walk(root.TransformPoint(bottom + Vector3.up * 0.05f), root.TransformPoint(upper), speed, builder.transform, out float airUp);
                var down = Walk(root.TransformPoint(upper + Vector3.up * 0.05f), root.TransformPoint(bottom), speed, builder.transform, out float airDown);
                if (up != null) Fail($"a {speed} m/s no se llega arriba: {up}");
                if (down != null) Fail($"a {speed} m/s no se llega abajo: {down}");
                if (airUp > 10f || airDown > 10f) Fail($"a {speed} m/s va a saltitos");
                walk += $" · a {speed} m/s en el aire {airUp:0} % subiendo y {airDown:0} % bajando";
            }

            // Una puerta en cada extremo se abre del todo hacia la escalera.
            var prefab = builder.GetComponent<DoorPlacer>().swingDoorPrefab;
            foreach (var con in builder.Instances[st].GetConnectors())
            {
                var door = Object.Instantiate(prefab, con.transform.position, con.transform.rotation);
                Physics.SyncTransforms();
                door.Toggle(con.transform.position + con.transform.forward * 2f);   // desde fuera: abre hacia dentro
                for (int i = 0; i < 60; i++) door.Step(0.02f);
                if (Mathf.Abs(door.Angle) < 85f) Fail($"la puerta de {con.name} no se abre del todo hacia la escalera ({door.Angle:0}°)");
                Object.DestroyImmediate(door.gameObject);
            }
        }

        Debug.Log($"[Test] Escaleras: {maps} mapas de 2 y 3 pisos, {stairs / (float)maps:0.0} escaleras de media (mín. {minStairs}), reintentos {retries}{walk} · " + (ok ? "OK" : "con fallos"));
        builder.Clear();   // la escena no se guarda: solo se ha cambiado para probar
        return ok;
    }

    /// <summary>Mueve un CharacterController como el del jugador, en línea recta. Devuelve dónde se queda (null = llega) y el % de pasos sin tocar el suelo.</summary>
    static string Walk(Vector3 from, Vector3 to, float speed, Transform parent, out float airPercent)
    {
        var go = new GameObject("Walker");
        go.transform.position = from;
        var cc = go.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.stepOffset = 0.4f;
        Physics.SyncTransforms();
        float v = 0f;
        int air = 0, steps = 0;
        bool arrived = false;
        const float dt = 1f / 60f;
        for (; steps < 600 && !arrived; steps++)
        {
            var dir = to - go.transform.position;
            dir.y = 0f;
            bool grounded = cc.isGrounded;
            if (grounded) { if (v < 0f) v = -2f; } else air++;
            v += -20f * dt;
            var move = dir.normalized * speed + Vector3.up * v;
            if (grounded) move.y -= FirstPersonController.SlopeStick(move, cc.slopeLimit);
            cc.Move(move * dt);
            arrived = (go.transform.position - to).magnitude < 0.35f;
        }
        airPercent = 100f * air / Mathf.Max(1, steps);
        string stuck = arrived ? null : $"se queda en {go.transform.position}, yendo de {from} a {to}";
        Object.DestroyImmediate(go);
        return stuck;
    }
}
