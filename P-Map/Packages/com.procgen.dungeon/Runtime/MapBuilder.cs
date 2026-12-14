using System;
using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace ProcGen
{
    /// <summary>
    /// Para los que colocan cosas en <see cref="MapBuilder.Generated"/> y se miran unos a otros (antorchas, puertas, jaulas,
    /// enredaderas, objetos): se les avisa de menor a mayor, estén como estén ordenados los componentes en la escena.
    /// Sin esto, la misma semilla podría dar cosas distintas en otra escena o en otro equipo.
    /// Quien no lo implementa va después, en el orden en que se apuntó.
    /// </summary>
    public interface IGeneratedOrder
    {
        int GeneratedOrder { get; }
    }

    /// <summary>
    /// Genera el layout con una semilla e instancia el mapa: módulos, puertas, tapones, NavMesh y plan de poblado.
    /// En online: el host elige la semilla y la envía; los clientes llaman a Generate(semilla).
    /// </summary>
    public class MapBuilder : MonoBehaviour
    {
        public ModuleSet moduleSet;
        public GenerationSettings settings = new GenerationSettings();
        public PopulationSettings population = new PopulationSettings();

        [Header("Semilla")]
        public int seed = 12345;
        [Tooltip("Al darle a Play elige una semilla nueva (solo el host; los clientes reciben la suya).")]
        public bool randomSeedOnPlay = true;
        public bool generateOnStart = true;

        [Header("Opciones")]
        public bool buildNavMesh = true;
        [Tooltip("Jugador que se coloca en el spawn de la sala inicial (opcional).")]
        public Transform player;
        [Tooltip("Dibuja en la vista Scene el plan de poblado (salida, loot, enemigos).")]
        public bool drawPopulationGizmos = true;

        public Layout CurrentLayout { get; private set; }
        public PopulationPlan CurrentPopulation { get; private set; }
        public uint CurrentHash { get; private set; }
        public Transform MapRoot { get; private set; }
        public List<Module> Instances { get; } = new List<Module>();
        public List<ModuleShape> Shapes { get; private set; }

        readonly Dictionary<Vector3Int, int> _cellOwner = new Dictionary<Vector3Int, int>();

        /// <summary>Se lanza al terminar de construir el mapa (aquí se enganchan antorchas, culling, red...).</summary>
        public event Action<MapBuilder> Generated;

        /// <summary>
        /// Se lanza con las salas, marcos y tapones montados, antes del NavMesh y de Generated. Para lo que forma parte de la
        /// estructura: los suelos frágiles tapan agujeros, y lo demás (NavMesh, antorchas, objetos) los ve como suelo.
        /// </summary>
        public event Action<MapBuilder> Built;

        void Start()
        {
            if (!generateOnStart) return;
            if (randomSeedOnPlay) seed = NewSeed();
            Generate(seed);
        }

        /// <summary>Semilla nueva para el host. No forma parte de la generación (que es determinista).</summary>
        public static int NewSeed() => new System.Random().Next(1, int.MaxValue);

        /// <param name="structureOnly">Solo salas y pasillos: no avisa con Generated, así que no se ponen antorchas, puertas ni barriles.</param>
        public void Generate(int newSeed, bool structureOnly = false)
        {
            seed = newSeed;
            Clear();
            if (moduleSet == null || moduleSet.startModule == null) { Debug.LogError("[ProcGen] MapBuilder sin ModuleSet o sin módulo inicial.", this); return; }

            var defs = moduleSet.GetAll();
            Shapes = LayoutGenerator.BuildShapes(moduleSet, settings.corridorTag);
            CurrentLayout = LayoutGenerator.Generate(Shapes, settings, seed, moduleSet.version);
            CurrentHash = CurrentLayout.ComputeHash(defs);
            CurrentPopulation = Populator.Plan(CurrentLayout, Shapes, population);
            Build(CurrentLayout, defs, structureOnly);
            PlacePlayer();

            Debug.Log($"[ProcGen] Mapa generado. Semilla {seed}, versión {CurrentLayout.version}, " +
                      $"{CurrentLayout.modules.Count} módulos, {CurrentLayout.links.Count} conexiones, " +
                      $"{CurrentLayout.plugs.Count} tapones, intento {CurrentLayout.attempt}, válido {CurrentLayout.valid}, " +
                      $"hash {CurrentHash:X8}. Salidas {CurrentPopulation.escapes.Count}, loot {CurrentPopulation.loot.Count}, " +
                      $"enemigos {CurrentPopulation.enemies.Count}.", this);
            if (!structureOnly) RaiseGenerated();
        }

        /// <summary>Avisa a los de Generated en orden fijo (<see cref="IGeneratedOrder"/>); OrderBy respeta el orden en los empates.</summary>
        void RaiseGenerated()
        {
            var calls = Generated?.GetInvocationList();
            if (calls == null) return;
            foreach (var d in calls.OrderBy(d => d.Target is IGeneratedOrder o ? o.GeneratedOrder : int.MaxValue))
                ((Action<MapBuilder>)d)(this);
        }

        public void Clear()
        {
            Instances.Clear();
            _cellOwner.Clear();
            var old = transform.Find("Map");
            if (old != null)
            {
                old.name = "Map (old)";
                old.gameObject.SetActive(false);   // quita también su NavMesh al momento
                if (Application.isPlaying) Destroy(old.gameObject);
                else DestroyImmediate(old.gameObject);
            }
            MapRoot = null;
        }

        void Build(Layout layout, List<ModuleDefinition> defs, bool structureOnly)
        {
            MapRoot = new GameObject("Map").transform;
            MapRoot.SetParent(transform, false);

            for (int i = 0; i < layout.modules.Count; i++)
            {
                var pm = layout.modules[i];
                var def = defs[pm.def];
                var pos = transform.TransformPoint(ProcGrid.CellToLocal(pm.cell));
                var rot = transform.rotation * Quaternion.Euler(0f, 90f * pm.rot, 0f);
                var inst = Instantiate(def.prefab, pos, rot, MapRoot);
                inst.name = $"{i:000}_{def.id}";
                Instances.Add(inst);
                foreach (var c in Shapes[pm.def].cells)
                    _cellOwner[pm.cell + ProcGrid.Rotate(c, pm.rot)] = i;
            }

            if (moduleSet.doorPrefab != null)
                foreach (var l in layout.links)
                {
                    var con = Instances[l.moduleA].GetConnectors()[l.connA];
                    if (con.IsVertical || con.type == ConnectorType.Large) continue;   // pasillo con pasillo: abierto, sin marco
                    var door = Instantiate(moduleSet.doorPrefab, con.transform.position, con.transform.rotation, Instances[l.moduleA].transform);
                    door.name = $"Door_{l.moduleA}_{l.moduleB}";
                }

            foreach (var p in layout.plugs)
            {
                var con = Instances[p.module].GetConnectors()[p.conn];
                var prefab = con.IsVertical ? moduleSet.verticalPlugPrefab
                           : con.type == ConnectorType.Large ? moduleSet.largePlugPrefab : moduleSet.plugPrefab;
                if (prefab == null) continue;
                var plug = Instantiate(prefab, con.transform.position, con.transform.rotation, Instances[p.module].transform);
                plug.name = $"Plug_{con.name}";
            }

            if (!structureOnly) Built?.Invoke(this);

            if (buildNavMesh)
            {
                var surface = MapRoot.gameObject.AddComponent<NavMeshSurface>();
                surface.collectObjects = CollectObjects.Children;
                surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                surface.BuildNavMesh();
            }
        }

        // ------------------------------------------------------------------ consultas

        /// <summary>Índice del módulo que ocupa esa posición del mundo, o -1.</summary>
        public int ModuleIndexAt(Vector3 worldPos)
        {
            var cell = ProcGrid.LocalToCell(transform.InverseTransformPoint(worldPos));
            return _cellOwner.TryGetValue(cell, out int m) ? m : -1;
        }

        /// <summary>Transform de un slot del plan (o el pivote del módulo si slot = -1).</summary>
        public Transform SlotTransform(SlotRef r)
        {
            if (r.module < 0 || r.module >= Instances.Count) return null;
            var slots = Instances[r.module].GetSlots();
            return r.slot >= 0 && r.slot < slots.Length ? slots[r.slot].transform : Instances[r.module].transform;
        }

        /// <summary>Punto de aparición del jugador 'index' (se reparte entre los spawns de la sala inicial).</summary>
        public Transform GetSpawnPoint(int index = 0)
        {
            if (Instances.Count == 0 || CurrentPopulation == null || CurrentPopulation.spawns.Count == 0) return null;
            return SlotTransform(CurrentPopulation.spawns[index % CurrentPopulation.spawns.Count]);
        }

        void PlacePlayer()
        {
            if (player == null) return;
            var sp = GetSpawnPoint();
            if (sp == null) return;
            var cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.SetPositionAndRotation(sp.position + Vector3.up * 0.05f, Quaternion.Euler(0f, sp.eulerAngles.y, 0f));
            if (cc != null) cc.enabled = true;
            Physics.SyncTransforms();
        }

        void OnDrawGizmos()
        {
            if (!drawPopulationGizmos || CurrentPopulation == null || Instances.Count == 0) return;
            Draw(CurrentPopulation.escapes, Color.yellow, 0.6f);
            Draw(CurrentPopulation.loot, new Color(0.6f, 0.4f, 1f), 0.3f);
            Draw(CurrentPopulation.enemies, Color.red, 0.45f);
        }

        void Draw(List<SlotRef> list, Color c, float r)
        {
            Gizmos.color = c;
            foreach (var s in list)
            {
                var t = SlotTransform(s);
                if (t == null) continue;
                Gizmos.DrawSphere(t.position + Vector3.up * (r + 0.05f), r);
                Gizmos.DrawLine(t.position, t.position + Vector3.up * 3f);
            }
        }
    }
}
