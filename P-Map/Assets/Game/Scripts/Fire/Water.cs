using UnityEngine;

/// <summary>
/// Agua contra fuego (2026-12-16, petición: "agua contra fuego"). <see cref="Douse"/> apaga en un radio todo lo que arde:
/// antorchas (también la tuya), braseros, mechas, cuerdas, aceite (se lava), enredaderas, carbones, lo que esté "en llamas"
/// y la madera que arde. Al Cinder le hace daño y le apaga un rato. Lo usan el cántaro de agua (<see cref="WaterJar"/>), su
/// charco (<see cref="WaterPuddle"/>) y el pilón de las fuentes (<see cref="WaterZone"/>).
/// </summary>
public static class Water
{
    static readonly Collider[] Overlap = new Collider[64];

    /// <summary>Apaga lo que arde a ≤ 'radius' de 'center'. Devuelve cuántas cosas ha apagado.</summary>
    public static int Douse(Vector3 center, float radius, GameObject source = null)
    {
        int n = 0;
        for (int i = Flammable.All.Count - 1; i >= 0; i--)
        {
            if (i >= Flammable.All.Count) continue;
            var f = Flammable.All[i];
            if (f == null || !f.IsBurning) continue;
            if (FireSystem.Gap(center, 0f, f.FirePosition, f.catchRadius) > radius) continue;   // distancia a su fuego (con su disco)
            f.SetBurning(false);
            n++;
        }
        for (int i = OilSpill.All.Count - 1; i >= 0; i--)
            if (i < OilSpill.All.Count && OilSpill.All[i] != null) n += OilSpill.All[i].Douse(center, radius);
        for (int i = Vine.All.Count - 1; i >= 0; i--)
            if (i < Vine.All.Count && Vine.All[i] != null) n += Vine.All[i].Douse(center, radius);
        int c = Physics.OverlapSphereNonAlloc(center, radius, Overlap, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < c; i++)
        {
            var col = Overlap[i];
            if (col == null) continue;
            var cinder = col.GetComponentInParent<CinderTraits>();
            if (cinder != null) { if (cinder.Douse(source)) n++; continue; }
            var fire = col.GetComponentInParent<OnFire>();
            if (fire != null) { fire.Extinguish(); n++; }
        }
        return n;
    }
}
