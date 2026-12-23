using System.Collections.Generic;
using UnityEngine;

/// <summary>Iconos de la interfaz: se dibujan una vez (<see cref="IconPainter"/>) y se guardan.</summary>
public static class ItemIcons
{
    /// <summary>Para poner imágenes de verdad más adelante: por itemId ("gold", "potion"...) o "scroll_" + nombre del hechizo.</summary>
    public static readonly Dictionary<string, Texture> Overrides = new Dictionary<string, Texture>();

    const int Size = 128;
    static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

    public static Texture Of(string id)
    {
        id = string.IsNullOrEmpty(id) ? "item" : id;
        if (Overrides.TryGetValue(id, out var o) && o != null) return o;
        if (Cache.TryGetValue(id, out var t) && t != null) return t;
        var p = new IconPainter(Size);
        p.Draw(id);
        return Cache[id] = Make(id, p);
    }

    public static Texture Of(Inventory.Entry e) => Of(e != null && e.item != null ? e.item.itemId : null);

    public static Texture Of(Spell s)
    {
        if (s == null) return null;
        if (s is PotionSpell) return Of("potion");
        string id = "scroll_" + s.name;
        if (Overrides.TryGetValue(id, out var o) && o != null) return o;
        if (Cache.TryGetValue(id, out var t) && t != null) return t;
        var p = new IconPainter(Size);
        p.Scroll(HandScroll.Lines(s), s.color);
        return Cache[id] = Make(id, p);
    }

    static Texture2D Make(string id, IconPainter p)
    {
        var t = new Texture2D(p.N, p.N, TextureFormat.RGBA32, true) { name = "Icon_" + id, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave };
        t.SetPixels(p.Px);
        t.Apply(true, true);
        return t;
    }
}
