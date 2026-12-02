using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProcGen
{
    [Serializable]
    public class PopulationSettings
    {
        [Tooltip("Salidas a colocar (en las salas más lejanas del inicio).")]
        [Min(0)] public int escapes = 1;
        [Min(0)] public int loot = 12;
        [Tooltip("Máximo de loot por módulo.")]
        [Min(1)] public int maxLootPerModule = 2;
        [Min(0)] public int enemies = 3;
        [Tooltip("Saltos mínimos (módulos) entre el inicio y un enemigo.")]
        [Min(0)] public int minEnemyDistance = 3;
        public string roomTag = "Room";
    }

    /// <summary>Un slot concreto del mapa. slot = -1 → el pivote del módulo (si el módulo no tiene slots de ese tipo).</summary>
    [Serializable]
    public struct SlotRef
    {
        public int module, slot;
        public SlotRef(int m, int s) { module = m; slot = s; }
    }

    /// <summary>Qué va en cada sitio. Solo datos: los objetos dinámicos los crea el host (online).</summary>
    [Serializable]
    public class PopulationPlan
    {
        public List<SlotRef> spawns = new List<SlotRef>();
        public List<SlotRef> escapes = new List<SlotRef>();
        public List<SlotRef> loot = new List<SlotRef>();
        public List<SlotRef> enemies = new List<SlotRef>();
        public int[] distance;   // saltos desde el inicio por módulo (-1 = inalcanzable)
    }

    /// <summary>Fase de poblado. Determinista: mismo layout + semilla = mismo plan.</summary>
    public static class Populator
    {
        public static PopulationPlan Plan(Layout layout, IList<ModuleShape> shapes, PopulationSettings s)
        {
            var plan = new PopulationPlan();
            int n = layout.modules.Count;
            plan.distance = Distances(layout);
            var rng = new PcgRandom(PcgRandom.Mix(layout.seed, 1000 + layout.attempt));

            // Spawns: todos los slots Spawn del módulo inicial.
            var start = shapes[layout.modules[0].def];
            for (int i = 0; i < start.slots.Length; i++)
                if (start.slots[i].type == SlotType.Spawn) plan.spawns.Add(new SlotRef(0, i));
            if (plan.spawns.Count == 0) plan.spawns.Add(new SlotRef(0, -1));

            // Salidas: en salas, de la más lejana a la más cercana (empate: índice menor).
            var order = new List<int>();
            for (int m = 1; m < n; m++)
                if (plan.distance[m] >= 0 && shapes[layout.modules[m].def].def.HasTag(s.roomTag)) order.Add(m);
            order.Sort((a, b) => plan.distance[a] != plan.distance[b] ? plan.distance[b].CompareTo(plan.distance[a]) : a.CompareTo(b));
            var usedModules = new HashSet<int>();
            foreach (int m in order)
            {
                if (plan.escapes.Count >= s.escapes) break;
                plan.escapes.Add(new SlotRef(m, FirstSlot(shapes[layout.modules[m].def], SlotType.Escape)));
                usedModules.Add(m);
            }

            // Loot: slots Loot de cualquier módulo menos el inicial y las salidas.
            var lootCand = new List<SlotRef>();
            for (int m = 1; m < n; m++)
            {
                if (usedModules.Contains(m) || plan.distance[m] < 0) continue;
                var sh = shapes[layout.modules[m].def];
                for (int i = 0; i < sh.slots.Length; i++)
                    if (sh.slots[i].type == SlotType.Loot) lootCand.Add(new SlotRef(m, i));
            }
            var perModule = new int[n];
            while (plan.loot.Count < s.loot && lootCand.Count > 0)
            {
                int k = rng.Range(lootCand.Count);
                var c = lootCand[k];
                lootCand.RemoveAt(k);
                if (perModule[c.module] >= s.maxLootPerModule) continue;
                perModule[c.module]++;
                plan.loot.Add(c);
            }

            // Enemigos: slots Enemy lejos del inicio; si no hay, salas lejos del inicio (pivote).
            var enemyCand = new List<SlotRef>();
            for (int m = 1; m < n; m++)
            {
                if (plan.distance[m] < s.minEnemyDistance) continue;
                var sh = shapes[layout.modules[m].def];
                for (int i = 0; i < sh.slots.Length; i++)
                    if (sh.slots[i].type == SlotType.Enemy) enemyCand.Add(new SlotRef(m, i));
            }
            if (enemyCand.Count == 0)
                for (int m = 1; m < n; m++)
                    if (plan.distance[m] >= s.minEnemyDistance && shapes[layout.modules[m].def].def.HasTag(s.roomTag))
                        enemyCand.Add(new SlotRef(m, -1));
            while (plan.enemies.Count < s.enemies && enemyCand.Count > 0)
            {
                int k = rng.Range(enemyCand.Count);
                plan.enemies.Add(enemyCand[k]);
                enemyCand.RemoveAt(k);
            }
            return plan;
        }

        static int FirstSlot(ModuleShape sh, SlotType type)
        {
            for (int i = 0; i < sh.slots.Length; i++)
                if (sh.slots[i].type == type) return i;
            return -1;
        }

        /// <summary>Saltos desde el inicio siguiendo las conexiones en su sentido.</summary>
        public static int[] Distances(Layout layout)
        {
            int n = layout.modules.Count;
            var adj = new List<int>[n];
            for (int i = 0; i < n; i++) adj[i] = new List<int>();
            foreach (var l in layout.links)
            {
                adj[l.moduleA].Add(l.moduleB);
                if (!l.oneWay) adj[l.moduleB].Add(l.moduleA);
            }
            var dist = new int[n];
            for (int i = 0; i < n; i++) dist[i] = -1;
            if (n == 0) return dist;
            var q = new List<int> { 0 };
            dist[0] = 0;
            for (int i = 0; i < q.Count; i++)
                foreach (int nb in adj[q[i]])
                    if (dist[nb] < 0) { dist[nb] = dist[q[i]] + 1; q.Add(nb); }
            return dist;
        }
    }
}
