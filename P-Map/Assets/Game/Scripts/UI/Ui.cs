using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Piezas para dibujar la interfaz (2026-12-23, bolsa y barra nuevas): cajas redondeadas, barras, iconos y texto con sombra, todo en
/// medidas para una pantalla de 720 de alto que se multiplican por <see cref="S"/> (se ve igual de grande en cualquier ventana).
/// </summary>
public static class Ui
{
    public static readonly Color Back = new Color(0.075f, 0.065f, 0.06f, 0.94f);
    public static readonly Color Cell = new Color(0.15f, 0.135f, 0.125f, 0.95f);
    public static readonly Color CellHover = new Color(0.23f, 0.205f, 0.18f, 0.98f);
    public static readonly Color Line = new Color(0.36f, 0.31f, 0.25f, 0.9f);
    public static readonly Color Accent = new Color(1f, 0.72f, 0.32f);
    public static readonly Color Text = new Color(0.93f, 0.9f, 0.85f);
    public static readonly Color Dim = new Color(0.64f, 0.6f, 0.55f);
    public static readonly Color Blessed = new Color(1f, 0.83f, 0.35f);
    public static readonly Color Cursed = new Color(0.76f, 0.49f, 1f);
    public static readonly Color Bad = new Color(1f, 0.42f, 0.3f);

    /// <summary>Tamaño general de la interfaz (2026-12-23, petición: "aumenta un poco el tamaño de la UI"). Todo crece con este número.</summary>
    public static float Size = 1.18f;

    /// <summary>Escala de la interfaz: el alto de la ventana por <see cref="Size"/>.</summary>
    public static float S => Mathf.Clamp(Screen.height / 720f, 0.75f, 3f) * Size;

    /// <summary>Tamaño de letra para los textos sueltos que usan su propio GUIStyle.</summary>
    public static int Font(float size) => Mathf.RoundToInt(size * S);

    static bool Painting => Event.current != null && Event.current.type == EventType.Repaint;

    public static void Box(Rect r, Color c, float radius = 6f)
    {
        if (Painting) GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, radius);
    }

    public static void Frame(Rect r, Color c, float width = 1.5f, float radius = 6f)
    {
        if (Painting) GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, width, radius);
    }

    public static void Icon(Rect r, Texture t, float alpha = 1f)
    {
        if (Painting && t != null) GUI.DrawTexture(r, t, ScaleMode.ScaleToFit, true, 0f, new Color(1f, 1f, 1f, alpha), 0f, 0f);
    }

    public static void Bar(Rect r, float share, Color c)
    {
        Box(r, new Color(0f, 0f, 0f, 0.55f), r.height * 0.5f);
        share = Mathf.Clamp01(share);
        if (share > 0.01f) Box(new Rect(r.x, r.y, Mathf.Max(r.height, r.width * share), r.height), c, r.height * 0.5f);
    }

    static readonly Dictionary<(int, TextAnchor, bool, bool), GUIStyle> Styles = new Dictionary<(int, TextAnchor, bool, bool), GUIStyle>();

    static GUIStyle Style(float size, TextAnchor anchor, bool bold, bool wrap)
    {
        var key = (Mathf.Max(8, Mathf.RoundToInt(size)), anchor, bold, wrap);
        if (Styles.TryGetValue(key, out var st) && st != null) return st;
        st = new GUIStyle(GUI.skin.label)
        {
            fontSize = key.Item1, alignment = anchor, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal, wordWrap = wrap, richText = true,
            clipping = TextClipping.Overflow, padding = new RectOffset(), margin = new RectOffset(),
        };
        Styles[key] = st;
        return st;
    }

    /// <summary>Texto ('size' ya en píxeles de pantalla).</summary>
    public static void Label(Rect r, string text, float size, Color c, TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = false, bool wrap = false, bool shadow = true)
    {
        if (!Painting || string.IsNullOrEmpty(text)) return;
        var st = Style(size, anchor, bold, wrap);
        if (shadow)
        {
            st.normal.textColor = new Color(0f, 0f, 0f, 0.8f * c.a);
            float o = Mathf.Max(1f, size * 0.07f);
            st.Draw(new Rect(r.x + o, r.y + o, r.width, r.height), text, false, false, false, false);
        }
        st.normal.textColor = c;
        st.Draw(r, text, false, false, false, false);
    }

    public static float Width(string text, float size, bool bold = false) =>
        Style(size, TextAnchor.MiddleLeft, bold, false).CalcSize(new GUIContent(text)).x;

    /// <summary>Una tecla dibujada como tecla.</summary>
    public static void Key(Rect r, string key, float size)
    {
        Box(r, new Color(0.9f, 0.86f, 0.78f, 0.92f), 3f);
        Label(r, key, size, new Color(0.12f, 0.1f, 0.08f), TextAnchor.MiddleCenter, true, false, false);
    }
}
