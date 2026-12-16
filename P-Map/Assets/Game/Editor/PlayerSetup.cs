using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Kit del personaje de prueba: espada en la mano izquierda (clic izquierdo), barra de hechizos (E lanza, rueda / 1-9 elige)
/// con dos hechizos de prueba, y su test. La antorcha va en la derecha (TorchSetup).
/// </summary>
public static class PlayerSetup
{
    public const string SpellDir = "Assets/Game/Spells";
    public const string FireboltPath = SpellDir + "/SP_Firebolt.asset";
    public const string PushPath = SpellDir + "/SP_Push.asset";

    /// <summary>Crea los hechizos de prueba si no existen (no pisa los cambios que se les hagan).</summary>
    public static void CreateSpells()
    {
        if (!AssetDatabase.IsValidFolder(SpellDir)) AssetDatabase.CreateFolder("Assets/Game", "Spells");
        if (AssetDatabase.LoadAssetAtPath<FireboltSpell>(FireboltPath) == null)
        {
            var f = ScriptableObject.CreateInstance<FireboltSpell>();
            f.displayName = "Bola de fuego";
            f.color = new Color(1f, 0.45f, 0.1f);
            f.cooldown = 0.8f;
            f.material = TorchSetup.FlameMaterial();
            AssetDatabase.CreateAsset(f, FireboltPath);
        }
        if (AssetDatabase.LoadAssetAtPath<PushSpell>(PushPath) == null)
        {
            var p = ScriptableObject.CreateInstance<PushSpell>();
            p.displayName = "Empujón";
            p.color = new Color(0.55f, 0.8f, 1f);
            p.cooldown = 1.2f;
            AssetDatabase.CreateAsset(p, PushPath);
        }
        AssetDatabase.SaveAssets();
    }

    /// <summary>Pone la espada y la barra de hechizos en la cámara del jugador.</summary>
    public static void SetupPlayer(Transform cameraPivot)
    {
        CreateSpells();
        CreateSword(cameraPivot);
        var bar = cameraPivot.GetComponent<SpellBar>();
        if (bar == null) bar = cameraPivot.gameObject.AddComponent<SpellBar>();
        // 2026-12-16: los pergaminos se gastan y se encuentran por el mapa: se empieza sin ninguno (F8 da uno de cada).
        bar.startingSpells = new List<Spell>();
        bar.testScrolls = new List<Spell>
        {
            AssetDatabase.LoadAssetAtPath<Spell>(FireboltPath),
            AssetDatabase.LoadAssetAtPath<Spell>(PushPath),
        };
        EditorUtility.SetDirty(bar);
    }

    public static HandSword CreateSword(Transform cameraPivot)
    {
        for (int i = cameraPivot.childCount - 1; i >= 0; i--)
            if (cameraPivot.GetChild(i).name.StartsWith("HandSword")) Object.DestroyImmediate(cameraPivot.GetChild(i).gameObject);
        var steel = ProjectSetup.Mat("M_SwordSteel", new Color(0.62f, 0.64f, 0.68f), null);
        var grip = ProjectSetup.Mat("M_SwordGrip", new Color(0.25f, 0.15f, 0.08f), null);
        var brass = ProjectSetup.Mat("M_SwordBrass", new Color(0.55f, 0.42f, 0.18f), null);
        var hand = new GameObject("HandSword");
        hand.transform.SetParent(cameraPivot, false);
        var sw = hand.AddComponent<HandSword>();
        hand.transform.localPosition = sw.restPosition;
        hand.transform.localRotation = Quaternion.Euler(sw.restEuler);
        // La empuñadura en el origen (la mano); la hoja hacia +Y.
        Part(hand.transform, "Grip", new Vector3(0f, -0.02f, 0f), new Vector3(0.035f, 0.16f, 0.035f), grip);
        Part(hand.transform, "Pommel", new Vector3(0f, -0.11f, 0f), new Vector3(0.05f, 0.04f, 0.05f), brass);
        Part(hand.transform, "Guard", new Vector3(0f, 0.07f, 0f), new Vector3(0.2f, 0.03f, 0.045f), brass);
        Part(hand.transform, "Blade", new Vector3(0f, 0.43f, 0f), new Vector3(0.05f, 0.7f, 0.012f), steel);
        Part(hand.transform, "Tip", new Vector3(0f, 0.79f, 0f), new Vector3(0.035f, 0.035f, 0.012f), steel, new Vector3(0f, 0f, 45f));
        return sw;
    }

    static void Part(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.transform.localRotation = Quaternion.Euler(euler);
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
    }

    // ------------------------------------------------------------------ test

    public static bool TestInScene(string scenePath)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        bool ok = true;
        void Fail(string m) { ok = false; Debug.LogError("[Test] Controles: " + m); }
        var temp = new List<GameObject>();
        var o = new Vector3(1040f, 0f, 0f);
        var simMode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        try
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            temp.Add(floor);
            floor.transform.position = o + new Vector3(0f, -0.5f, 5f);
            floor.transform.localScale = new Vector3(20f, 1f, 30f);

            // Jugador de prueba: raíz + ojos a 1,6 m mirando a +Z, con espada y barra de hechizos.
            var root = new GameObject("TestPlayer");
            temp.Add(root);
            root.transform.position = o;
            var eye = new GameObject("Eye").transform;
            eye.SetParent(root.transform, false);
            eye.localPosition = new Vector3(0f, 1.6f, 0f);
            var sword = CreateSword(eye);
            var bar = eye.gameObject.AddComponent<SpellBar>();

            Health Dummy(Vector3 at)
            {
                var d = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                temp.Add(d);
                d.transform.position = at;
                return d.AddComponent<Health>();
            }
            void Clean() { Physics.SyncTransforms(); }

            // ---- Espada: daña lo de delante, no lo de detrás ni a través de una pared; empuja; abre puertas; espera entre golpes.
            var front = Dummy(o + new Vector3(0.3f, 1f, 1.2f));
            var back = Dummy(o + new Vector3(0f, 1f, -1.2f));
            var walled = Dummy(o + new Vector3(-1.45f, 1f, 0f));
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            temp.Add(wall);
            wall.transform.position = o + new Vector3(-0.75f, 1.5f, 0f);
            wall.transform.localScale = new Vector3(0.1f, 3f, 1.6f);
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            temp.Add(box);
            box.transform.position = o + new Vector3(-0.5f, 1.1f, 1.1f);
            box.transform.localScale = Vector3.one * 0.3f;
            var boxRb = box.AddComponent<Rigidbody>();
            boxRb.mass = 2f;
            boxRb.useGravity = false;
            Clean();
            if (!sword.Swing()) Fail("no empieza el espadazo");
            if (sword.Swing()) Fail("se puede volver a golpear sin esperar");
            for (int i = 0; i < 20; i++) sword.Step(0.02f);
            Physics.Simulate(0.02f);
            if (front.Current >= front.max) Fail("la espada no daña lo de delante");
            if (back.Current < back.max) Fail("la espada daña lo de detrás");
            if (boxRb.linearVelocity.magnitude < 1f) Fail($"la espada no empuja un objeto suelto (vel. {boxRb.linearVelocity.magnitude:0.0})");
            string swordHits = $"{sword.LastHits} golpes, vida {front.Current:0}/{front.max:0}";
            // Gira hacia la pared: lo de detrás de ella no recibe.
            eye.rotation = Quaternion.LookRotation(Vector3.left);
            for (int i = 0; i < 25; i++) sword.Step(0.02f);
            sword.Swing();
            for (int i = 0; i < 20; i++) sword.Step(0.02f);
            if (walled.Current < walled.max) Fail("la espada golpea a través de una pared");
            eye.rotation = Quaternion.identity;
            Object.DestroyImmediate(front.gameObject);
            Object.DestroyImmediate(box);

            // Puerta delante: un espadazo la abre.
            var doorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DoorSetup.SwingPath).GetComponent<SwingDoor>();
            Object.DestroyImmediate(wall);
            var door = Object.Instantiate(doorPrefab, o + new Vector3(-0.4f, 0f, 1.3f), Quaternion.identity);
            temp.Add(door.gameObject);
            Clean();
            for (int i = 0; i < 25; i++) sword.Step(0.02f);
            sword.Swing();
            for (int i = 0; i < 20; i++) sword.Step(0.02f);
            for (int i = 0; i < 40; i++) door.Step(0.02f);
            float swordDoor = door.Angle;
            if (!door.Free || Mathf.Abs(swordDoor) < 20f) Fail($"un espadazo no abre la puerta (ángulo {swordDoor:0})");

            // ---- Barra (2026-12-16): hueco 1 = espada; pergaminos apilados, de un solo uso.
            var fire = AssetDatabase.LoadAssetAtPath<FireboltSpell>(FireboltPath);
            var push = AssetDatabase.LoadAssetAtPath<PushSpell>(PushPath);
            if (!bar.MeleeSelected) Fail("no empieza con la espada elegida");
            if (!bar.Add(fire) || !bar.Add(fire) || bar.Total(fire) != 2 || bar.Get(1) != fire) Fail("dos pergaminos iguales no se apilan en el hueco 2");
            var pickup = new GameObject("Pickup").AddComponent<SpellPickup>();
            temp.Add(pickup.gameObject);
            pickup.spell = push;
            if (!pickup.GiveTo(bar) || bar.Get(2) != push || pickup.gameObject.activeSelf) Fail("coger un pergamino del mapa no lo mete en la barra");
            bar.Add(push);
            if (bar.Total(push) != 2) Fail("un segundo pergamino de empujón no se suma");
            bar.Cycle(1);
            if (bar.Current != fire) Fail("la rueda no pasa al primer pergamino");
            bar.Cycle(1);
            bar.Cycle(1);
            if (!bar.MeleeSelected) Fail("la rueda no vuelve a la espada saltando huecos vacíos");
            bar.Select(5);
            if (!bar.MeleeSelected) Fail("se puede elegir un hueco vacío");
            if (bar.CastCurrent()) Fail("lee un pergamino con la espada elegida");
            for (int i = 0; i < 25; i++) sword.Step(0.02f);
            if (!bar.UseCurrent() || !sword.IsSwinging) Fail("con la espada elegida, usar no da un espadazo");
            for (int i = 0; i < 25; i++) sword.Step(0.02f);

            // ---- Empujón: abre la puerta de golpe hacia el otro lado y lanza un objeto ligero.
            door.SetTarget(0f, 1000f);
            for (int i = 0; i < 10; i++) door.Step(0.02f);
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            temp.Add(ball);
            ball.transform.position = o + new Vector3(3f, 1.4f, 2.5f);
            ball.transform.localScale = Vector3.one * 0.3f;
            var ballRb = ball.AddComponent<Rigidbody>();
            ballRb.mass = 1f;
            Clean();
            eye.rotation = Quaternion.LookRotation(new Vector3(-0.2f, -0.4f, 1.3f));
            bar.Select(2);
            if (!bar.CastCurrent()) Fail("no se lanza el empujón");
            if (bar.Total(push) != 1) Fail("leer el empujón no gasta el pergamino");
            if (bar.CastCurrent()) Fail("el empujón no espera su tiempo");
            for (int i = 0; i < 40; i++) door.Step(0.02f);
            float pushDoor = door.Angle;
            if (Mathf.Abs(pushDoor) < 45f) Fail($"el empujón no abre la puerta (ángulo {pushDoor:0})");
            eye.rotation = Quaternion.LookRotation(ball.transform.position - eye.position);
            bar.Tick(2f);
            if (!bar.CastCurrent()) Fail("tras esperar no se vuelve a lanzar");
            if (bar.Has(push) || bar.Get(2) != null || bar.Current != fire) Fail("al gastar el último empujón no desaparece su hueco o no pasa al de la izquierda");
            Physics.Simulate(0.02f);
            float ballSpeed = ballRb.linearVelocity.magnitude;
            if (ballSpeed < 2f) Fail($"el empujón no lanza un objeto ligero (vel. {ballSpeed:0.0})");
            Object.DestroyImmediate(door.gameObject);

            // ---- Bola de fuego: vuela, prende una antorcha apagada y pone en llamas lo que tiene vida.
            var torchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TorchSetup.TorchPath).GetComponent<TorchItem>();
            var torch = Object.Instantiate(torchPrefab, o + new Vector3(-1f, 1.2f, 6f), Quaternion.identity);
            temp.Add(torch.gameObject);
            torch.Fire.SetBurning(false, true);
            var trb = torch.GetComponent<Rigidbody>();
            if (trb != null) trb.isKinematic = true;
            var backstop = GameObject.CreatePrimitive(PrimitiveType.Cube);
            temp.Add(backstop);
            backstop.transform.position = o + new Vector3(-1f, 1.5f, 6.5f);
            backstop.transform.localScale = new Vector3(3f, 3f, 0.2f);
            var target = Dummy(o + new Vector3(2f, 1f, 7f));
            Clean();
            bar.Select(1);
            Firebolt Shoot(Vector3 at)
            {
                eye.rotation = Quaternion.LookRotation(at - eye.position);
                bar.Tick(5f);
                if (!bar.CastCurrent()) { Fail("no se lanza la bola de fuego"); return null; }
                var fb = Object.FindObjectsByType<Firebolt>(FindObjectsSortMode.None);
                var bolt = fb.Length > 0 ? fb[0] : null;
                if (bolt == null) { Fail("la bola de fuego no aparece"); return null; }
                temp.Add(bolt.gameObject);
                for (int i = 0; i < 100 && bolt != null && !bolt.Exploded; i++) bolt.Step(0.02f);
                return bolt;
            }
            Shoot(torch.Fire.FirePosition);
            if (!torch.Fire.IsBurning) Fail("la bola de fuego no prende una antorcha apagada");
            Shoot(target.transform.position);
            if (target.Current >= target.max || !OnFire.IsOnFire(target.gameObject)) Fail($"la bola de fuego no quema lo que tiene vida (vida {target.Current:0}, en llamas {OnFire.IsOnFire(target.gameObject)})");
            if (Object.FindObjectsByType<Firebolt>(FindObjectsSortMode.None).Length > 0) Fail("la bola de fuego no desaparece al chocar");
            if (bar.Count != 0 || !bar.MeleeSelected) Fail($"gastados todos, la barra no vuelve a la espada ({bar.Count} montones)");

            Debug.Log($"[Test] Controles: espada ({swordHits}, puerta a {swordDoor:0}°), barra (espada + pergaminos apilados que se gastan), empujón (puerta {pushDoor:0}°, bola a {ballSpeed:0.0} m/s), bola de fuego (antorcha y en llamas) " + (ok ? "OK" : "con fallos"));
        }
        catch (System.Exception e) { Debug.LogException(e); ok = false; }
        finally
        {
            Physics.simulationMode = simMode;
            foreach (var go in temp) if (go != null) Object.DestroyImmediate(go);
            foreach (var fb in Object.FindObjectsByType<Firebolt>(FindObjectsSortMode.None)) Object.DestroyImmediate(fb.gameObject);
        }
        return ok;
    }
}
