using System.Collections.Generic;
using System.Linq;
using ProcGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Prefabs de puertas (batiente y guillotina), su colocación en la escena y su test. Son piezas, no módulos.</summary>
public static class DoorSetup
{
    public const string SwingPath = "Assets/ProcGen/Prefabs/Parts/PG_SwingDoor.prefab";
    public const string GuillotinePath = "Assets/ProcGen/Prefabs/Parts/PG_Guillotine.prefab";

    // Hueco de puerta: DoorSize (2,6 × 3,2 m desde el 2026-12-16; antes 2 × 2,5); el marco (PG_DoorFrame) deja libre
    // de x = -1,28 a 1,28 y hasta y = 3,18.
    const float InnerHalfW = DoorSize.Width / 2f - 0.02f;
    const float InnerH = DoorSize.Height - 0.02f;
    const float LeafW = InnerHalfW * 2f - 0.06f;   // hoja: 2,5 m
    const float LeafH = InnerH - 0.06f;

    /// <summary>¿Las puertas ya creadas son de otro tamaño de hueco?</summary>
    static bool Outdated()
    {
        var sw = AssetDatabase.LoadAssetAtPath<GameObject>(SwingPath);
        var door = sw != null ? sw.GetComponent<SwingDoor>() : null;
        var leaf = door != null ? door.leaf : null;
        return leaf != null && Mathf.Abs(leaf.size.x * leaf.transform.localScale.x - LeafW) > 0.05f;
    }

    public static void CreateParts(bool rebuild)
    {
        if (!rebuild && Outdated()) { rebuild = true; Debug.Log($"[Setup] Puertas para huecos de {DoorSize.Width} × {DoorSize.Height} m: rehaciendo batiente y guillotina."); }
        if (!rebuild && AssetDatabase.LoadAssetAtPath<GameObject>(SwingPath) != null && AssetDatabase.LoadAssetAtPath<GameObject>(GuillotinePath) != null)
        {
            TorchSetup.UpgradeFlameFx(GuillotinePath, TorchSetup.RopeFx);   // cuerdas con fuego de partículas (2026-12-09)
            return;
        }

        var wood = ProjectSetup.Mat("M_DoorWood", new Color(0.34f, 0.21f, 0.12f), null);
        var iron = ProjectSetup.Mat("M_DoorIron", new Color(0.17f, 0.17f, 0.19f), null);
        var rope = ProjectSetup.Mat("M_Rope", new Color(0.55f, 0.44f, 0.28f), null);
        var flameMat = TorchSetup.FlameMaterial();

        // ---- Puerta batiente. Pivote en el conector (centro del hueco, suelo), +Z hacia fuera.
        var swing = new GameObject("PG_SwingDoor");
        var hinge = new GameObject("Hinge").transform;
        hinge.SetParent(swing.transform, false);
        hinge.localPosition = new Vector3(-LeafW / 2f, 0f, 0f);
        var hingeRb = hinge.gameObject.AddComponent<Rigidbody>();
        hingeRb.isKinematic = true;
        hingeRb.interpolation = RigidbodyInterpolation.Interpolate;
        var leaf = Box(hinge, "Leaf", new Vector3(LeafW / 2f, 0.04f + LeafH / 2f, 0f), new Vector3(LeafW, LeafH, 0.06f), wood, true);
        foreach (float y in new[] { 0.45f, LeafH / 2f + 0.05f, LeafH - 0.4f })
            Box(hinge, "Band", new Vector3(LeafW / 2f, y, 0f), new Vector3(LeafW - 0.04f, 0.08f, 0.075f), iron, false);
        foreach (float z in new[] { 0.06f, -0.06f })
            Box(hinge, "Handle", new Vector3(LeafW - 0.18f, 1.05f, z), new Vector3(0.05f, 0.18f, 0.04f), iron, false);
        var sd = swing.AddComponent<SwingDoor>();
        // Hoja de 2,5 m (antes 1,9): con 20 kg gira con un golpe como la de antes con 35 (inercia m·L²/3 parecida).
        sd.mass = 20f;
        var header = Box(swing.transform, "Header", new Vector3(0f, sd.headerBottom + 0.5f, 0f), new Vector3(InnerHalfW * 2f + 0.44f, 1f, 0.3f), wood, false);
        header.SetActive(false);
        sd.header = header.transform;
        sd.hinge = hinge;
        sd.hingeBody = hingeRb;
        sd.leaf = leaf.GetComponent<BoxCollider>();
        Save(swing, SwingPath);

        // ---- Guillotina: reja que baja en el plano del hueco (z = 0). Empieza subida.
        var guil = new GameObject("PG_Guillotine");
        var gd = guil.AddComponent<GuillotineDoor>();
        var gate = new GameObject("Gate").transform;
        gate.SetParent(guil.transform, false);
        gate.localPosition = new Vector3(0f, gd.openHeight, 0f);
        var gateRb = gate.gameObject.AddComponent<Rigidbody>();
        gateRb.isKinematic = true;
        gateRb.interpolation = RigidbodyInterpolation.Interpolate;
        var gateCol = gate.gameObject.AddComponent<BoxCollider>();
        gateCol.center = new Vector3(0f, InnerH / 2f, 0f);
        gateCol.size = new Vector3(InnerHalfW * 2f, InnerH, gd.gateDepth);
        int bars = Mathf.RoundToInt((InnerHalfW * 2f - 0.2f) / 0.22f) + 1;
        for (int i = 0; i < bars; i++)
        {
            float x = -(InnerHalfW - 0.1f) + i * (InnerHalfW * 2f - 0.2f) / (bars - 1);
            Box(gate, "Bar", new Vector3(x, InnerH / 2f, 0f), new Vector3(0.05f, InnerH, 0.05f), iron, false);
            Box(gate, "Spike", new Vector3(x, 0.03f, 0f), new Vector3(0.07f, 0.06f, 0.07f), iron, false);
        }
        for (float y = 0.3f; y < InnerH - 0.1f; y += 0.65f)
            Box(gate, "Rail", new Vector3(0f, y, 0f), new Vector3(InnerHalfW * 2f, 0.06f, 0.06f), iron, false);

        // Cuerdas: por la cara interior del poste derecho, una a cada lado de la reja.
        var ropes = new List<Flammable>();
        foreach (float z in new[] { -0.2f, 0.2f })
        {
            var r = new GameObject(z < 0f ? "Rope_Back" : "Rope_Front");
            r.transform.SetParent(guil.transform, false);
            r.transform.localPosition = new Vector3(InnerHalfW - 0.03f, 0f, z);
            // De la cornamusa (1,05 m) hasta la reja subida.
            float top = gd.openHeight + 0.1f;
            Cylinder(r.transform, "RopeMesh", new Vector3(0f, (1.05f + top) / 2f, 0f), new Vector3(0.035f, (top - 1.05f) / 2f, 0.035f), rope);
            var fp = new GameObject("FirePoint").transform;
            fp.SetParent(r.transform, false);
            fp.localPosition = new Vector3(0f, 1.5f, 0f);
            var fl = TorchSetup.Flame(fp, flameMat, 1.2f, 4f, new Vector3(0.06f, 0.14f, 0.06f), 0, TorchSetup.RopeFx);
            fl.SetActive(false);
            var f = r.AddComponent<Flammable>();
            f.flame = fl;
            f.firePoint = fp;
            f.igniteTime = 0.5f;
            f.spreadsFire = false;
            f.burnTime = 1.5f;
            ropes.Add(f);
            Box(guil.transform, "Cleat", new Vector3(InnerHalfW - 0.02f, 1.02f, z), new Vector3(0.05f, 0.06f, 0.1f), iron, false);
        }

        // Manivelas: en la cara interior del poste izquierdo, una a cada lado (accesibles aunque la reja esté bajada).
        var wheels = new List<Transform>();
        foreach (float z in new[] { -0.2f, 0.2f })
        {
            var c = new GameObject(z < 0f ? "Crank_Back" : "Crank_Front");
            c.transform.SetParent(guil.transform, false);
            c.transform.localPosition = new Vector3(-InnerHalfW + 0.05f, 1.15f, z);
            var col = c.AddComponent<BoxCollider>();
            col.size = new Vector3(0.1f, 0.26f, 0.22f);
            c.AddComponent<GuillotineCrank>().door = gd;
            var wheel = new GameObject("Wheel").transform;
            wheel.SetParent(c.transform, false);
            wheel.localRotation = Quaternion.Euler(0f, 90f, 0f);   // su Z local = eje X de la puerta
            Cylinder(wheel, "Disc", Vector3.zero, new Vector3(0.22f, 0.02f, 0.22f), iron, new Vector3(90f, 0f, 0f));
            Box(wheel, "Handle", new Vector3(0.09f, 0f, -0.05f), new Vector3(0.03f, 0.03f, 0.1f), wood, false);
            wheels.Add(wheel);
        }
        // Cajón sobre el marco: tapa la reja subida donde no hay pared encima (unión de dos pasillos).
        var housing = Box(guil.transform, "Housing", new Vector3(0f, gd.housingBottom + 0.5f, 0f), new Vector3(InnerHalfW * 2f + 0.44f, 1f, 0.34f), wood, false);
        gd.housing = housing.transform;
        gd.FitHousing(3.6f);
        gd.gate = gate;
        gd.gateBody = gateRb;
        gd.ropes = ropes.ToArray();
        gd.crankWheels = wheels.ToArray();
        gd.doorWidth = InnerHalfW * 2f;
        Save(guil, GuillotinePath);
        AssetDatabase.SaveAssets();
        Debug.Log("[Setup] Prefabs de puertas creados.");
    }

    static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, bool collider) =>
        Prim(PrimitiveType.Cube, parent, name, pos, scale, Vector3.zero, mat, collider);

    static GameObject Cylinder(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default) =>
        Prim(PrimitiveType.Cylinder, parent, name, pos, scale, euler, mat, false);

    static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Vector3 euler, Material mat, bool collider)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.transform.localRotation = Quaternion.Euler(euler);
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.On;   // una puerta cerrada tapa la luz de las antorchas
        return go;
    }

    static void Save(GameObject go, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
    }

    // ------------------------------------------------------------------ escena

    public static void SetupScene(MapBuilder builder)
    {
        var placer = builder.GetComponent<DoorPlacer>();
        if (placer == null) placer = builder.gameObject.AddComponent<DoorPlacer>();
        placer.swingDoorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SwingPath).GetComponent<SwingDoor>();
        placer.guillotinePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GuillotinePath).GetComponent<GuillotineDoor>();
    }

    // ------------------------------------------------------------------ test

    public static bool TestInScene(string scenePath)
    {
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var builder = Object.FindFirstObjectByType<MapBuilder>();
        var placer = builder.GetComponent<DoorPlacer>();
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Puertas: " + m); }

        // ---- Colocación: sola al generar, determinista, nunca en la sala inicial.
        int totalS = 0, totalG = 0, seeds = 0, headers = 0;
        foreach (int seed in new[] { 4242, 777, 12345, 99, 2024 })
        {
            builder.Generate(seed);
            var first = Snapshot(placer);
            builder.Generate(seed);
            if (!first.SequenceEqual(Snapshot(placer))) Fail($"no deterministas (semilla {seed})");
            foreach (var id in placer.SwingDoors.Select(d => d.Id).Concat(placer.Guillotines.Select(g => g.Id)))
            {
                var l = builder.CurrentLayout.links[id];
                if (l.moduleA == 0 || l.moduleB == 0) Fail($"puerta en la sala inicial (semilla {seed})");
            }
            foreach (var g in placer.Guillotines)
                if (Mathf.Abs(g.PlaneOffset) > 0.25f) Fail($"reja desplazada {g.PlaneOffset:0.00} m (fuera del marco)");
            headers += placer.SwingDoors.Count(d => d.header != null && d.header.gameObject.activeSelf);
            totalS += placer.SwingDoors.Count;
            totalG += placer.Guillotines.Count;
            seeds++;
        }
        if (totalS == 0) Fail("ninguna puerta batiente en 5 mapas");
        if (totalG == 0) Fail("ninguna guillotina en 5 mapas");
        builder.Clear();

        ok &= TestSwing(placer.swingDoorPrefab);
        ok &= TestGuillotine(placer.guillotinePrefab);

        Debug.Log($"[Test] Puertas: {seeds} mapas, {totalS} batientes y {totalG} guillotinas en total ({headers} batientes con relleno encima); " + (ok ? "OK" : "con fallos"));
        EditorSceneManager.SaveScene(scene);
        return ok;
    }

    static List<string> Snapshot(DoorPlacer p) =>
        p.SwingDoors.Select(d => $"S{d.Id}:{d.transform.position}")
            .Concat(p.Guillotines.Select(g => $"G{g.Id}:{g.transform.position}")).ToList();

    static bool TestSwing(SwingDoor prefab)
    {
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Puerta batiente: " + m); }
        var d = Object.Instantiate(prefab, new Vector3(1000f, 0f, 0f), Quaternion.identity);
        var temp = new List<GameObject> { d.gameObject };
        Physics.SyncTransforms();
        void Run(int steps) { for (int i = 0; i < steps; i++) d.Step(0.02f); }
        Vector3 LeafCenter() => d.leaf.transform.TransformPoint(d.leaf.center);

        // Desde +Z se abre hacia -Z (lejos de quien la abre) y luego se cierra.
        d.Toggle(d.transform.position + Vector3.forward * 2f);
        Run(60);
        if (Mathf.Abs(d.Angle - d.openAngle) > 0.1f) Fail($"no se abre del todo (ángulo {d.Angle:0})");
        if (LeafCenter().z > d.transform.position.z - 0.5f) Fail("se abre hacia quien la abre");
        d.Toggle(Vector3.zero);
        Run(60);
        if (Mathf.Abs(d.Angle) > 0.1f) Fail("no se cierra");

        // Algo fijo en el camino la para; al quitarlo sigue.
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        temp.Add(block);
        block.transform.position = d.transform.position + new Vector3(-0.5f, 1f, -1f);
        block.transform.localScale = Vector3.one * 0.3f;
        Physics.SyncTransforms();
        d.Toggle(d.transform.position + Vector3.forward * 2f);
        Run(60);
        if (!d.Blocked || d.Angle < 10f || d.Angle > 85f) Fail($"no se para con un obstáculo (ángulo {d.Angle:0}, bloqueada {d.Blocked})");
        Object.DestroyImmediate(block);
        Physics.SyncTransforms();
        Run(60);
        if (Mathf.Abs(d.Angle - d.openAngle) > 0.1f) Fail("no sigue al quitar el obstáculo");

        // Una explosión delante la abre de golpe hacia el otro lado.
        d.Toggle(Vector3.zero);
        Run(60);
        Physics.SyncTransforms();
        Hazards.Explosion(d.transform.position + Vector3.forward * 1.5f + Vector3.up * 1.2f, 3f, 0f, 6f);
        Run(10);
        if (d.Angle < 45f) Fail($"una explosión no la abre (ángulo {d.Angle:0})");

        // Físicas: empujarla andando la abre hacia el otro lado, sin frenar a quien empuja, y sigue sola un poco.
        d.SetTarget(0f, 1000f);
        Run(5);
        var front = d.transform.position + Vector3.forward * 0.1f + Vector3.up * 1f;
        d.PushBy(front, Vector3.back * 4f);   // anda hacia -Z a 4 m/s, en el centro de la puerta
        if (!d.Free || d.AngularSpeed <= 0f) Fail($"empujarla andando no la mueve (vel. {d.AngularSpeed:0})");
        // Velocidad de la hoja donde empuja (a la distancia real de la bisagra: 1,25 m con la puerta de 2,6; antes 0,95).
        var arm = front - d.hinge.position; arm.y = 0f;
        float tip = d.AngularSpeed * Mathf.Deg2Rad * arm.magnitude;
        if (tip < 4f) Fail($"empujada a 4 m/s, la hoja va a {tip:0.0} m/s (frenaría al jugador)");
        Run(25);
        float pushed = d.Angle;
        if (pushed < 60f) Fail($"empujada andando no se abre bastante (ángulo {pushed:0} en 0,5 s)");
        Run(200);
        if (Mathf.Abs(d.AngularSpeed) > 0.01f) Fail($"no se para sola (vel. {d.AngularSpeed:0})");
        if (d.Angle > d.openAngle + 0.01f) Fail($"pasa del tope (ángulo {d.Angle:0})");
        float rest = d.Angle;

        // Un golpe flojo en la punta la mueve poco; uno fuerte, mucho. Golpear cerca de la bisagra apenas la mueve.
        d.SetTarget(0f, 1000f);
        Run(5);
        var tipPoint = d.transform.position + new Vector3(0.8f, 1f, 0f);
        d.Hit(tipPoint, Vector3.back * 8f);
        Run(50);
        float soft = d.Angle;
        d.SetTarget(0f, 1000f);
        Run(5);
        d.Hit(tipPoint, Vector3.back * 40f);
        Run(50);
        float hard = d.Angle;
        d.SetTarget(0f, 1000f);
        Run(5);
        d.Hit(d.transform.position + new Vector3(-0.85f, 1f, 0f), Vector3.back * 40f);
        Run(50);
        float nearHinge = d.Angle;
        if (!(soft > 1f && hard > soft * 2f && nearHinge < hard * 0.3f)) Fail($"golpes: flojo {soft:0}°, fuerte {hard:0}°, junto a la bisagra {nearHinge:0}°");
        // Desde el otro lado se abre al revés.
        d.SetTarget(0f, 1000f);
        Run(5);
        d.Hit(tipPoint, Vector3.forward * 40f);
        Run(50);
        if (d.Angle > -10f) Fail($"un golpe desde el otro lado no la abre al revés (ángulo {d.Angle:0})");
        // Con E vuelve a ir a motor.
        d.Toggle(Vector3.zero);
        Run(80);
        if (d.Free || Mathf.Abs(d.Angle) > 0.1f) Fail("E no la cierra tras moverla a golpes");
        // Muebles con física detrás (2026-12-09: "si abro una puerta y hay algo detrás que se empuje, nunca que quede atrancada"):
        // abrirla con F o de un golpe aparta el cofre y la mesa y llega hasta el tope.
        string furniture = "";
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        temp.Add(floor);
        floor.transform.position = d.transform.position + new Vector3(0f, -0.1f, 0f);
        floor.transform.localScale = new Vector3(8f, 0.2f, 8f);
        var simMode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        void RunSim(int steps)
        {
            for (int i = 0; i < steps; i++) { d.Step(0.02f); Physics.SyncTransforms(); Physics.Simulate(0.02f); }
        }
        // Lo que abre el mismo golpe sin nada detrás (con muebles tiene que abrir lo mismo: la puerta no se frena con ellos).
        var hitPoint = d.transform.position + new Vector3(0.8f, 1f, 0.05f);
        d.SetTarget(0f, 1000f);
        Run(5);
        d.Hit(hitPoint, Vector3.back * 60f);
        RunSim(150);
        float freeHit = d.Angle;
        foreach (var (path, label) in new[] { (LootSetup.ChestPath, "cofre"), (LootSetup.TablePath, "mesa") })
        {
            var prefabGo = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefabGo == null || prefabGo.GetComponent<Rigidbody>() == null) { Fail($"el {label} no tiene física"); continue; }
            foreach (bool byHit in new[] { false, true })
            {
                d.SetTarget(0f, 1000f);
                Run(5);
                var piece = (GameObject)PrefabUtility.InstantiatePrefab(prefabGo);
                temp.Add(piece);
                var start = d.transform.position + new Vector3(0.1f, 0.01f, -1.05f);
                piece.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 90f, 0f));
                Physics.SyncTransforms();
                RunSim(10);   // que se asiente
                start = piece.transform.position;
                if (byHit) d.Hit(hitPoint, Vector3.back * 60f);
                else d.Toggle(d.transform.position + Vector3.forward * 2f);
                RunSim(150);
                float moved = Vector3.Distance(piece.transform.position, start);
                bool reached = byHit ? d.Angle > freeHit - 3f : Mathf.Abs(d.Angle - d.openAngle) < 1f;
                if (!reached || d.Blocked) Fail($"{label} detrás: la puerta se atasca ({(byHit ? "golpe" : "F")}, ángulo {d.Angle:0}, bloqueada {d.Blocked})");
                if (moved < 0.1f) Fail($"{label} detrás: la puerta no lo aparta ({moved:0.00} m)");
                furniture += $"{label} {(byHit ? "golpe" : "F")} {d.Angle:0}°/{moved:0.0} m; ";
                Object.DestroyImmediate(piece);
                Physics.SyncTransforms();
            }
        }
        Physics.simulationMode = simMode;
        Debug.Log($"[Test] Puerta batiente: empujada a 4 m/s → {pushed:0}° en 0,5 s (se para en {rest:0}°); golpes flojo {soft:0}°, fuerte {hard:0}°, junto a la bisagra {nearHinge:0}°; muebles detrás (el golpe sin nada: {freeHit:0}°): {furniture}");

        foreach (var go in temp) if (go != null) Object.DestroyImmediate(go);
        return ok;
    }

    static bool TestGuillotine(GuillotineDoor prefab)
    {
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Guillotina: " + m); }
        var g = Object.Instantiate(prefab, new Vector3(1010f, 0f, 0f), Quaternion.identity);
        var temp = new List<GameObject> { g.gameObject };
        g.HookRopes();
        void Run(int steps) { for (int i = 0; i < steps; i++) g.Step(0.02f); }
        if (!g.IsOpen) Fail("no empieza subida");

        // Quemar la cuerda: el fuego la prende y, al consumirse, cae la reja y aplasta lo de debajo.
        var dummy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        temp.Add(dummy);
        dummy.transform.position = g.transform.position + Vector3.up * 0.9f;
        dummy.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
        var hp = dummy.AddComponent<Health>();
        Physics.SyncTransforms();
        var rope = g.ropes[0];
        FireSystem.Expose(rope.FirePosition + Vector3.right * 0.1f, 0.5f, 0.6f, Flammable.All);
        if (!rope.IsBurning) Fail("la cuerda no prende con una antorcha");
        rope.BurnOut();
        if (!g.IsFalling) Fail("no cae al quemarse la cuerda");
        if (g.ropes.Any(r => r.gameObject.activeSelf)) Fail("las cuerdas no desaparecen al cortarse");
        Run(100);
        if (!g.IsClosed) Fail($"no llega abajo (altura {g.Height:0.00})");
        if (hp.Current >= hp.max) Fail("no aplasta lo que hay debajo");
        string crushed = $"{hp.Current:0}/{hp.max:0}";
        Object.DestroyImmediate(dummy);

        // La manivela la sube despacio y arriba vuelve a atar las cuerdas.
        var crank = g.GetComponentInChildren<GuillotineCrank>();
        crank.InteractHold(null, 1f);
        if (g.Height < 0.2f || g.Height > 0.4f) Fail($"la manivela no sube despacio (altura {g.Height:0.00} tras 1 s)");
        for (int i = 0; i < 10; i++) crank.InteractHold(null, 1f);
        if (!g.IsOpen) Fail("la manivela no la sube del todo");
        if (g.ropes.Any(r => !r.gameObject.activeSelf || !r.canIgnite)) Fail("arriba no se vuelven a atar las cuerdas");

        // Un objeto pesado debajo la atasca.
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        temp.Add(box);
        box.transform.position = g.transform.position + Vector3.up * 0.4f;
        box.transform.localScale = Vector3.one * 0.8f;
        box.AddComponent<Rigidbody>().mass = 30f;
        Physics.SyncTransforms();
        GuillotineDoor.DropRequest(g);
        Run(100);
        if (!g.IsJammed || g.Height < 0.7f) Fail($"un objeto pesado no la atasca (altura {g.Height:0.00})");

        Debug.Log($"[Test] Guillotina: cae al quemar la cuerda, aplasta (vida {crushed}), manivela, atasco a {g.Height:0.00} m");
        foreach (var go in temp) if (go != null) Object.DestroyImmediate(go);
        return ok;
    }
}
