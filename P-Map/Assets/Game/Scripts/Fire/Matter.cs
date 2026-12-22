using System.Collections.Generic;
using UnityEngine;

/// <summary>De qué está hecho algo.</summary>
public enum Substance { Stone, Wood, Metal, Clay, Glass, Cloth, Paper, Plant, Bone }

/// <summary>
/// Materiales (2026-12-22, el usuario: "si una mesa es madera y madera quema, ¿por qué un cofre no quema? Los materiales tienen que
/// tener un sentido natural y los objetos que tienen ese material heredar esas características"). La regla vale para todo: de qué
/// es un objeto lo dice el material con el que se pinta (<see cref="Of(GameObject)"/>, el que más ocupa), y lo que hace lo dice
/// esta tabla (<see cref="Get"/>), nunca el objeto:
/// - madera, tela y papel arden y se rompen (<see cref="BurnableWood"/>);
/// - el metal conduce el rayo (<see cref="Electric"/>);
/// - cada uno suena (y hace ruido para los monstruos) a lo suyo (<see cref="ImpactNoise"/>, DungeonAudio).
/// Un mueble u objeto nuevo solo necesita el material adecuado. Una pieza nueva de otro material: añadir su nombre en 'Names'.
/// </summary>
public static class Matter
{
    public struct Traits
    {
        public bool burns, conducts;
        /// <summary>Segundos de contacto con un fuego para prender, y lo que tarda en consumirse un mueble.</summary>
        public float igniteTime, burnTime;
        /// <summary>Golpes que aguanta un mueble (vida; la espada quita 20). 0 = no se rompe.</summary>
        public float toughness;
        /// <summary>Ruido al caer o chocar.</summary>
        public float noise;
    }

    public static Traits Get(Substance s) => s switch
    {
        Substance.Wood => new Traits { burns = true, igniteTime = 1.2f, burnTime = 14f, toughness = 70f, noise = 1f },
        Substance.Cloth => new Traits { burns = true, igniteTime = 0.8f, burnTime = 7f, toughness = 30f, noise = 0.3f },
        Substance.Paper => new Traits { burns = true, igniteTime = 0.5f, burnTime = 4f, toughness = 10f, noise = 0.25f },
        Substance.Plant => new Traits { burns = true, igniteTime = 0.8f, burnTime = 6f, toughness = 10f, noise = 0.3f },
        Substance.Metal => new Traits { conducts = true, noise = 1.25f },
        Substance.Clay => new Traits { noise = 1.1f },
        Substance.Glass => new Traits { noise = 0.9f },
        Substance.Bone => new Traits { noise = 0.7f },
        _ => new Traits { noise = 1f },
    };

    /// <summary>Trozos del nombre del material → de qué es. Manda el primero que encaje.</summary>
    static readonly (string part, Substance s)[] Names =
    {
        ("charred", Substance.Stone),   // lo ya quemado no vuelve a arder
        ("swordgrip", Substance.Cloth), ("rope", Substance.Cloth), ("cloth", Substance.Cloth), ("straw", Substance.Plant),
        ("scroll", Substance.Paper), ("book", Substance.Paper), ("paper", Substance.Paper),
        ("wood", Substance.Wood), ("doorframe", Substance.Wood),
        ("metal", Substance.Metal), ("iron", Substance.Metal), ("steel", Substance.Metal), ("brass", Substance.Metal),
        ("gold", Substance.Metal), ("sentinelbody", Substance.Metal), ("dart", Substance.Metal),
        ("clay", Substance.Clay), ("waterjar", Substance.Clay),
        ("potion", Substance.Glass), ("orb", Substance.Glass), ("gem", Substance.Glass),
        ("vine", Substance.Plant), ("moss", Substance.Plant), ("teeth", Substance.Bone),
    };

    /// <summary>Material de las tablas quemadas (lo pone <see cref="DungeonMechanics"/>).</summary>
    public static Material Charred;
    /// <summary>Cuándo se montó el mapa (Time.time).</summary>
    public static float MapTime = -10f;

    static readonly Dictionary<Material, Substance> Known = new Dictionary<Material, Substance>();
    static readonly float[] Volume = new float[9];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { Known.Clear(); MapTime = -10f; }

    public static Substance Of(Material m)
    {
        if (m == null) return Substance.Stone;
        if (Known.TryGetValue(m, out var s)) return s;
        string n = m.name.ToLowerInvariant();
        s = Substance.Stone;
        foreach (var (part, sub) in Names) if (n.Contains(part)) { s = sub; break; }
        Known[m] = s;
        return s;
    }

    /// <summary>De qué está hecho un objeto: el material que más bulto hace.</summary>
    public static Substance Of(GameObject go)
    {
        if (go == null) return Substance.Stone;
        System.Array.Clear(Volume, 0, Volume.Length);
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (!Solid(r)) continue;
            var size = Vector3.Scale(r.localBounds.size, r.transform.lossyScale);
            Volume[(int)Of(r.sharedMaterial)] += Mathf.Max(0.01f, Mathf.Abs(size.x)) * Mathf.Max(0.01f, Mathf.Abs(size.y)) * Mathf.Max(0.01f, Mathf.Abs(size.z));
        }
        int best = 0;
        for (int i = 1; i < Volume.Length; i++) if (Volume[i] > Volume[best]) best = i;
        return (Substance)best;
    }

    static bool Solid(Renderer r) => r is MeshRenderer || r is SkinnedMeshRenderer;

    /// <summary>Caja del objeto en el espacio de 'space' (gira con él).</summary>
    public static bool LocalBounds(Transform space, out Bounds b)
    {
        b = default;
        bool any = false;
        foreach (var r in space.GetComponentsInChildren<Renderer>())
        {
            if (!Solid(r)) continue;
            var lb = r.localBounds;
            for (int i = 0; i < 8; i++)
            {
                var c = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = space.InverseTransformPoint(r.transform.TransformPoint(c));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        return any;
    }

    /// <summary>Le da al objeto lo que toca por su material (arder y romperse). Se puede llamar varias veces. 'visual' = la parte que
    /// arde (la hoja de una puerta); null = todo. Devuelve si arde.</summary>
    public static bool Apply(GameObject go, BurnableWood.Kind kind, Transform visual = null)
    {
        if (go == null || !Application.isPlaying) return false;
        var old = go.GetComponent<BurnableWood>();
        if (old != null)
        {
            if (old.Fire != null) return true;
            old.Discard();   // copia de un objeto (al soltarlo de la bolsa): sus enganches no se copian
        }
        if (visual == null) visual = go.transform;
        var s = Of(visual.gameObject);
        if (!Get(s).burns || !LocalBounds(visual, out var box)) return false;
        BurnableWood.Add(go, kind, visual, box, s);
        return true;
    }
}
