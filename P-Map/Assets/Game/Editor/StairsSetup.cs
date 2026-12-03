using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.ProBuilder;

/// <summary>
/// Módulo de escalera (Corridor_Stairs): un pasillo que sube un piso. Se crea una sola vez; después es un módulo más del usuario.
/// Planta de 1×3 celdas: abajo ocupa las dos primeras, arriba las dos últimas. Entra por el sur y sale por el norte, un piso más arriba.
/// </summary>
public static class StairsSetup
{
    const string Name = "Corridor_Stairs";
    const string DefPath = ProjectSetup.Root + "/Definitions/MD_" + Name + ".asset";

    const float H = 3.6f;                          // altura libre
    const float T = 0.2f;                          // grosor de pared
    const float W = 2f;                            // ancho libre, como los pasillos
    const float Rise = ProcGrid.FloorHeight;
    const int Steps = 20;                          // peldaños de 20 cm
    const float StairEnd = 6f, StairLength = 5f;   // de z = 1 a 6 (huella de 25 cm): deja sitio para abrir una puerta y 2,4 m de altura bajo el techo de la entrada

    [MenuItem("Tools/ProcGen/4. Crear el módulo de escalera (solo si no existe)")]
    public static void CreateModule()
    {
        var set = AssetDatabase.LoadAssetAtPath<ModuleSet>(ProjectSetup.SetPath);
        if (set == null) { Debug.LogError("[Setup] No existe " + ProjectSetup.SetPath); return; }
        if (AssetDatabase.LoadAssetAtPath<ModuleDefinition>(DefPath) != null)
        {
            Debug.Log("[Setup] Ya existe " + DefPath + ": no se toca.");
            return;
        }

        // Es un pasillo más (tag Corridor): si no lleva a ningún sitio, el generador lo quita.
        var def = ProjectSetup.SaveModule(Build(), new[] { "Corridor", "Stairs" }, 0.6f, -1, 6, new[] { "Stairs" });
        set.modules.Add(def);
        set.version++;
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Setup] Creado {Name} y añadido a {ProjectSetup.SetPath} (versión {set.version}).");
    }

    static GameObject Build()
    {
        var floor = Mat("M_CorridorFloor");
        var wall = Mat("M_Wall");
        var ceil = Mat("M_Ceiling");
        var go = new GameObject(Name);
        var geo = ProjectSetup.Child(go.transform, "Geometry");
        const float outer = W + 2f * T, side = W / 2f + T / 2f;

        // Cajas por sus límites: más fácil de leer que centro y tamaño.
        void Box(string name, float x0, float x1, float y0, float y1, float z0, float z1, Material mat) =>
            ProjectSetup.Box(geo, name, new Vector3(x0 + x1, y0 + y1, z0 + z1) / 2f, new Vector3(x1 - x0, y1 - y0, z1 - z0), mat);

        // Entrada, abajo (celda 0).
        Box("Floor", -outer / 2f, outer / 2f, -0.2f, 0f, -2f, 2f, floor);
        Box("Ceiling", -outer / 2f, outer / 2f, H, H + 0.2f, -2f, 2f, ceil);
        // Salida, arriba (celda 2).
        Box("Floor_Top", -outer / 2f, outer / 2f, Rise - 0.2f, Rise, 6f, 10f, floor);
        Box("Ceiling_Top", -outer / 2f, outer / 2f, Rise + H, Rise + H + 0.2f, 2f, 10f, ceil);
        // Cierra el hueco de la escalera por encima del techo de la entrada.
        Box("Wall_Shaft", -W / 2f, W / 2f, H, Rise + H, 2f, 2f + T, wall);
        foreach (int s in new[] { -1, 1 })
        {
            string n = s < 0 ? "W" : "E";
            float a = s * side - T / 2f, b = s * side + T / 2f;
            Box("Wall_" + n, a, b, 0f, H, -2f, 2f, wall);
            Box("Wall_Stairs_" + n, a, b, 0f, Rise + H, 2f, 6f, wall);
            Box("Wall_Top_" + n, a, b, Rise, Rise + H, 6f, 10f, wall);
        }

        // Peldaños: una sola malla de ProBuilder, sin collider. Se pisa una rampa invisible que pasa por el borde de cada
        // peldaño: el jugador sube sin saltitos, los monstruos tienen NavMesh y los barriles ruedan.
        float z = StairEnd - StairLength, run = StairLength / Steps;
        var stairs = ShapeGenerator.GenerateStair(PivotLocation.Center, new Vector3(W, Rise, StairLength), Steps, false);
        stairs.gameObject.name = "Steps";
        stairs.transform.SetParent(geo, false);
        stairs.transform.localPosition = Vector3.zero;
        stairs.TranslateVertices(Enumerable.Range(0, stairs.vertexCount).ToArray(), new Vector3(0f, Rise / 2f, z + StairLength / 2f));
        stairs.SetMaterial(stairs.faces, floor);
        stairs.ToMesh();
        stairs.Refresh();

        Vector3 foot = new Vector3(0f, 0f, z - run), top = new Vector3(0f, Rise, StairEnd - run);
        var ramp = ProjectSetup.Child(geo, "Ramp_Collider");
        ramp.localRotation = Quaternion.LookRotation(top - foot);
        ramp.localPosition = (foot + top) / 2f - ramp.localRotation * Vector3.up * 0.1f;
        ramp.gameObject.AddComponent<BoxCollider>().size = new Vector3(W, 0.2f, (top - foot).magnitude);
        var landing = ProjectSetup.Child(geo, "Landing_Collider").gameObject.AddComponent<BoxCollider>();   // último peldaño
        landing.center = new Vector3(0f, Rise - 0.1f, StairEnd - run / 2f);
        landing.size = new Vector3(W, 0.2f, run);

        Connector("Conn_Bottom_S", new Vector3(0f, 0f, -2f), Vector3.back);
        Connector("Conn_Top_N", new Vector3(0f, Rise, 10f), Vector3.forward);
        void Connector(string name, Vector3 pos, Vector3 dir)
        {
            var t = ProjectSetup.Child(go.transform, name);
            t.localPosition = pos;
            t.localRotation = Quaternion.LookRotation(dir);
            t.gameObject.AddComponent<Connector>().type = ConnectorType.Normal;
        }

        // Antorchas a mano: buscándolas solas, alguna quedaría dentro de los peldaños.
        ProjectSetup.Slot(go.transform, "Torch_Bottom", new Vector3(-W / 2f, 1.7f, 0.3f), SlotType.Torch).transform.localRotation = Quaternion.LookRotation(Vector3.right);
        ProjectSetup.Slot(go.transform, "Torch_Top", new Vector3(W / 2f, Rise + 1.7f, 7.5f), SlotType.Torch).transform.localRotation = Quaternion.LookRotation(Vector3.left);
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
                var up = Walk(root.TransformPoint(0f, 0.05f, -1.2f), root.TransformPoint(0f, Rise, 9f), speed, builder.transform, out float airUp);
                var down = Walk(root.TransformPoint(0f, Rise + 0.05f, 9f), root.TransformPoint(0f, 0f, -1.2f), speed, builder.transform, out float airDown);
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
