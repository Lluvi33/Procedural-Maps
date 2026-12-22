using UnityEngine;

/// <summary>
/// Agua contra fuego (2026-12-16, petición: "agua contra fuego"). <see cref="Douse"/> apaga en un radio todo lo que arde:
/// antorchas (también la tuya), braseros, mechas, cuerdas, aceite (se lava), enredaderas, carbones, lo que esté "en llamas"
/// y la madera que arde. Al Cinder le hace daño y le apaga un rato. Lo usan el cántaro de agua (<see cref="WaterJar"/>), su
/// charco (<see cref="WaterPuddle"/>), el pilón de las fuentes (<see cref="WaterZone"/>) y las salas que se inundan
/// (<see cref="Flood"/>).
/// Regla (2026-12-22, petición: "que estas físicas interaccionen todas entre sí. Mecha encendida = fuego. Agua → apaga
/// fuego"): todo lo que arde es <see cref="Flammable"/>, <see cref="OilSpill"/>, <see cref="Vine"/> u <see cref="OnFire"/>, y toda
/// agua nueva (un hechizo, una tubería...) solo tiene que llamar aquí para que funcione con todo ello.
/// </summary>
public static class Water
{
    static readonly Collider[] Overlap = new Collider[64];

    /// <summary>Lo que tarda en poder volver a arder: la madera, un rato; una antorcha, casi nada (hay que poder reencenderla).</summary>
    static float WetTime(Flammable f) => f.GetComponent<TorchItem>() != null ? 1.5f : 8f;
    /// <summary>Un monstruo mojado se electrocuta más (<see cref="LightningBeam"/>).</summary>
    const float MonsterWet = 6f;

    /// <summary>Apaga lo que arde a ≤ 'radius' de 'center'. Devuelve cuántas cosas ha apagado.</summary>
    public static int Douse(Vector3 center, float radius, GameObject source = null)
    {
        int n = 0;
        for (int i = Flammable.All.Count - 1; i >= 0; i--)
        {
            if (i >= Flammable.All.Count) continue;
            var f = Flammable.All[i];
            if (f == null || f.GapTo(center, 0f) > radius) continue;   // distancia a su fuego (con su disco)
            f.Wet(WetTime(f));
            if (!f.IsBurning) continue;
            f.SetBurning(false);
            n++;
        }
        for (int i = OilSpill.All.Count - 1; i >= 0; i--)
            if (i < OilSpill.All.Count && OilSpill.All[i] != null) n += OilSpill.All[i].Douse(center, radius) > 0 ? 1 : 0;
        for (int i = Vine.All.Count - 1; i >= 0; i--)
            if (i < Vine.All.Count && Vine.All[i] != null) n += Vine.All[i].Douse(center, radius) > 0 ? 1 : 0;
        for (int i = Firebolt.All.Count - 1; i >= 0; i--)
            if (Firebolt.All[i] != null && (Firebolt.All[i].transform.position - center).sqrMagnitude <= radius * radius) { Object.Destroy(Firebolt.All[i].gameObject); n++; }
        int c = Physics.OverlapSphereNonAlloc(center, radius, Overlap, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < c; i++)
        {
            var col = Overlap[i];
            if (col == null) continue;
            var mon = col.GetComponentInParent<MonsterAI>();
            if (mon != null) mon.WetUntil = Time.time + MonsterWet;
            var cinder = col.GetComponentInParent<CinderTraits>();
            if (cinder != null) { if (cinder.Douse(source)) n++; continue; }
            var fire = col.GetComponentInParent<OnFire>();
            if (fire != null) { fire.Extinguish(); n++; }
        }
        if (n > 0) Doused?.Invoke(center, n);
        return n;
    }

    /// <summary>Ha apagado algo (centro, cuántas cosas). Para el sonido.</summary>
    public static event System.Action<Vector3, int> Doused;

    /// <summary>Agua hasta la altura 'waterY' dentro de 'area': apaga todo lo que arde por debajo (llamarla varias veces por segundo).</summary>
    public static int Flood(Bounds area, float waterY, GameObject source = null)
    {
        bool Under(Vector3 p) => p.y < waterY && p.y > area.min.y - 0.5f && p.x > area.min.x && p.x < area.max.x && p.z > area.min.z && p.z < area.max.z;
        int n = 0;
        for (int i = Flammable.All.Count - 1; i >= 0; i--)
        {
            if (i >= Flammable.All.Count) continue;
            var f = Flammable.All[i];
            if (f == null || !Under(f.FirePosition)) continue;
            f.Wet(WetTime(f));
            if (!f.IsBurning) continue;
            f.SetBurning(false);
            n++;
        }
        for (int i = OilSpill.All.Count - 1; i >= 0; i--)
            if (i < OilSpill.All.Count && OilSpill.All[i] != null) n += OilSpill.All[i].Douse(Under) > 0 ? 1 : 0;
        for (int i = Vine.All.Count - 1; i >= 0; i--)
            if (i < Vine.All.Count && Vine.All[i] != null) n += Vine.All[i].Douse(Under) > 0 ? 1 : 0;
        foreach (var fire in Object.FindObjectsByType<OnFire>(FindObjectsSortMode.None))
            if (Under(fire.transform.position + Vector3.up * 0.5f)) { fire.Extinguish(); n++; }
        for (int i = MonsterAI.All.Count - 1; i >= 0; i--)
        {
            if (i >= MonsterAI.All.Count || MonsterAI.All[i] == null || !Under(MonsterAI.All[i].transform.position + Vector3.up * 0.5f)) continue;
            var cinder = MonsterAI.All[i].GetComponent<CinderTraits>();
            if (cinder != null && !cinder.IsDoused && cinder.Douse(source)) n++;
        }
        for (int i = Firebolt.All.Count - 1; i >= 0; i--)
            if (Firebolt.All[i] != null && Under(Firebolt.All[i].transform.position)) { Object.Destroy(Firebolt.All[i].gameObject); n++; }
        if (n > 0) Doused?.Invoke(new Vector3(area.center.x, waterY, area.center.z), n);
        return n;
    }
}
