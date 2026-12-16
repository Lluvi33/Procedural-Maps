using UnityEngine;

/// <summary>Bendiciones (primero) y maldiciones de la guía, solo las que tocan sistemas que ya hay (2026-12-16, pruebas).</summary>
public enum ItemEffect
{
    None,
    // Benditos
    Ligereza, Vitalidad, Vision, Sigilo, Fortaleza, Regeneracion, Proteccion, Salvacion, Vigor,
    // Malditos
    Pesadez, Confusion, Oscuridad, Atraccion, Avaricia, Fragilidad, Torpeza,
}

/// <summary>
/// Objetos benditos y malditos (2026-12-16, de la guía, sección 4; andamio de pruebas: la versión de verdad es de Jordi).
/// Un objeto de botín sale bendito (12 %) o maldito (12 %) con un efecto al azar; brilla dorado o violeta. El efecto actúa
/// mientras lo llevas en la bolsa (<see cref="Inventory"/>) y se acumula con los demás, con topes. Lo maldito vale más.
/// Benditos: Ligereza (+15 % velocidad), Vitalidad (+25 vida máx.), Visión (antorcha +2 m y algo más de luz ambiente),
/// Sigilo (ruido ×0,5), Fortaleza (−25 % daño), Regeneración (+1 vida/s), Protección (para un golpe cada 20 s), Salvación
/// (evita una muerte y se gasta), Vigor (2026-12-16, con la stamina: −40 % de gasto y +25 % de recuperación por objeto).
/// Malditos: Pesadez (−20 % velocidad, +50 % valor), Confusión (controles invertidos, +100 %), Oscuridad (antorcha −2,5 m y
/// menos luz, +75 %), Atracción (ruido ×2, +100 %), Avaricia (no se puede soltar, +150 %), Fragilidad (+30 % daño, +75 %),
/// Torpeza (cada ~30-50 s se te cae algo de la bolsa, +50 %).
/// </summary>
public static class ItemEffects
{
    public static bool IsBlessing(ItemEffect e) => e >= ItemEffect.Ligereza && e <= ItemEffect.Vigor;
    public static bool IsCurse(ItemEffect e) => e >= ItemEffect.Pesadez;

    public static float ValueBonus(ItemEffect e) => e switch
    {
        ItemEffect.Pesadez => 0.5f, ItemEffect.Confusion => 1f, ItemEffect.Oscuridad => 0.75f, ItemEffect.Atraccion => 1f,
        ItemEffect.Avaricia => 1.5f, ItemEffect.Fragilidad => 0.75f, ItemEffect.Torpeza => 0.5f, _ => 0f,
    };

    public static string Name(ItemEffect e) => e switch
    {
        ItemEffect.Vision => "Visión", ItemEffect.Regeneracion => "Regeneración", ItemEffect.Proteccion => "Protección",
        ItemEffect.Salvacion => "Salvación", ItemEffect.Confusion => "Confusión", ItemEffect.Atraccion => "Atracción",
        _ => e.ToString(),
    };

    public static string Describe(ItemEffect e) => e switch
    {
        ItemEffect.Ligereza => "+15 % velocidad",
        ItemEffect.Vitalidad => "+25 vida máxima",
        ItemEffect.Vision => "antorcha +2 m, más luz",
        ItemEffect.Sigilo => "haces la mitad de ruido",
        ItemEffect.Fortaleza => "−25 % daño recibido",
        ItemEffect.Regeneracion => "+1 vida por segundo",
        ItemEffect.Proteccion => "para un golpe cada 20 s",
        ItemEffect.Salvacion => "evita una muerte (se gasta)",
        ItemEffect.Vigor => "la stamina dura más (−40 % gasto, +25 % recuperación)",
        ItemEffect.Pesadez => "−20 % velocidad",
        ItemEffect.Confusion => "controles invertidos",
        ItemEffect.Oscuridad => "antorcha −2,5 m, menos luz",
        ItemEffect.Atraccion => "haces el doble de ruido",
        ItemEffect.Avaricia => "no se puede soltar",
        ItemEffect.Fragilidad => "+30 % daño recibido",
        ItemEffect.Torpeza => "se te caen cosas",
        _ => "",
    };

    /// <summary>Tirada con un hash: bendito, maldito o nada; y cuál.</summary>
    public static ItemEffect Roll(uint h, float blessed, float cursed)
    {
        float r = (h % 10000) / 10000f;
        uint k = h / 10000;
        if (r < blessed) return (ItemEffect)((int)ItemEffect.Ligereza + k % 9);
        if (r < blessed + cursed) return (ItemEffect)((int)ItemEffect.Pesadez + k % 7);
        return ItemEffect.None;
    }

    /// <summary>Brillo para reconocerlo (dorado o violeta): luz pequeña sin sombra. En la mazmorra a oscuras se ve.</summary>
    public static void AddGlow(LootItem item)
    {
        if (item.transform.Find("AuraGlow") != null) return;
        var go = new GameObject("AuraGlow");
        go.transform.SetParent(item.transform, false);
        go.transform.localPosition = Vector3.up * 0.15f;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 1.3f;
        l.intensity = 0.8f;
        l.shadows = LightShadows.None;
        l.color = item.Blessed ? new Color(1f, 0.82f, 0.35f) : new Color(0.65f, 0.25f, 1f);
    }
}
