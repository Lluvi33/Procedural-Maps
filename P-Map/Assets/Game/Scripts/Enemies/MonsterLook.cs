using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// El aspecto de cada monstruo (2026-12-22, el usuario: "los enemigos al ser todos iguales no sé cuál es cuál"). Todos salen del
/// mismo golem; aquí cada tipo se viste con piezas propias enganchadas a sus huesos, otras proporciones, otro color y ojos que
/// brillan, de forma que se reconozca por la silueta y que lo que lleva diga qué hace: el Listener es todo orejas y no tiene
/// ojos, el Snuffer lleva un apagavelas, el Brutus cuernos, el Dozer un gorro de dormir, el Boomer una barriga que se hincha...
/// Hecho en runtime con primitivas (sin prefabs). Lo pone <see cref="MonsterRig"/> al empezar, según <see cref="MonsterAI.KindName"/>.
/// Medidas en metros sobre el golem de 2 m de alto, de pie y mirando a +Z, con el origen entre los pies.
/// </summary>
public class MonsterLook : MonoBehaviour
{
    enum Shape { Box, Ball, Tube, Cone }
    enum Mat { Body, Dark, Extra, Glow }

    struct Part
    {
        public string bone;
        public Shape shape;
        public Vector3 pos, size, euler;
        public Mat mat;
    }

    class Look
    {
        /// <summary>Color del cuerpo, de los detalles y de los ojos (negro = sin ojos).</summary>
        public Color body, extra, eyes;
        /// <summary>Proporciones del cuerpo entero, de los brazos y de la cabeza.</summary>
        public Vector3 scale = Vector3.one;
        public float arms = 1f, head = 1f;
        /// <summary>Mallas del golem que no se ven (Arms, Body, Head).</summary>
        public string hide = "";
        public Part[] parts = new Part[0];
    }

    static Part P(string bone, Shape shape, Mat mat, float x, float y, float z, float sx, float sy, float sz, float rx = 0f, float ry = 0f, float rz = 0f) =>
        new Part { bone = bone, shape = shape, mat = mat, pos = new Vector3(x, y, z), size = new Vector3(sx, sy, sz), euler = new Vector3(rx, ry, rz) };

    static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>
    {
        // El de siempre: roca, con peñascos a la espalda.
        ["Golem"] = new Look
        {
            body = new Color(0.3f, 0.28f, 0.25f), extra = new Color(0.22f, 0.3f, 0.14f), eyes = new Color(1f, 0.6f, 0.15f),
            parts = new[]
            {
                P("Spine2", Shape.Box, Mat.Body, 0.32f, 1.62f, -0.3f, 0.5f, 0.45f, 0.45f, 25f, 30f, 15f),
                P("Spine2", Shape.Box, Mat.Body, -0.3f, 1.55f, -0.36f, 0.42f, 0.5f, 0.4f, -15f, 55f, 20f),
                P("Spine2", Shape.Box, Mat.Extra, 0.05f, 1.78f, -0.2f, 0.45f, 0.12f, 0.4f, 8f, 20f, 5f),
            },
        },
        // Guardián del objeto: oro, corona y un gran disco solar a la espalda.
        ["Guardian"] = new Look
        {
            body = new Color(0.62f, 0.45f, 0.14f), extra = new Color(0.95f, 0.72f, 0.2f), eyes = new Color(1f, 0.85f, 0.4f), scale = Vector3.one * 1.08f,
            parts = new[]
            {
                P("Spine2", Shape.Tube, Mat.Extra, 0f, 1.7f, -0.42f, 1.5f, 0.06f, 1.5f, 90f, 0f, 0f),
                P("Spine2", Shape.Tube, Mat.Dark, 0f, 1.7f, -0.4f, 1.1f, 0.07f, 1.1f, 90f, 0f, 0f),
                P("Spine2", Shape.Cone, Mat.Extra, 0f, 2.4f, -0.42f, 0.16f, 0.42f, 0.08f),
                P("Spine2", Shape.Cone, Mat.Extra, 0.5f, 2.2f, -0.42f, 0.16f, 0.4f, 0.08f, 0f, 0f, -45f),
                P("Spine2", Shape.Cone, Mat.Extra, -0.5f, 2.2f, -0.42f, 0.16f, 0.4f, 0.08f, 0f, 0f, 45f),
                P("Head", Shape.Tube, Mat.Extra, 0f, 1.42f, 0.5f, 0.46f, 0.12f, 0.46f),
                P("Head", Shape.Cone, Mat.Extra, 0f, 1.46f, 0.7f, 0.12f, 0.24f, 0.06f),
                P("Head", Shape.Cone, Mat.Extra, 0.19f, 1.46f, 0.56f, 0.12f, 0.2f, 0.06f, 0f, 70f, 0f),
                P("Head", Shape.Cone, Mat.Extra, -0.19f, 1.46f, 0.56f, 0.12f, 0.2f, 0.06f, 0f, -70f, 0f),
            },
        },
        // Incendiario: flaco, con púas al rojo por la espalda y los hombros (además arde).
        ["Cinder"] = new Look
        {
            body = new Color(0.16f, 0.06f, 0.03f), extra = new Color(1f, 0.35f, 0.05f), eyes = new Color(1f, 0.8f, 0.3f), scale = new Vector3(0.82f, 1.05f, 0.85f), arms = 0.85f,
            parts = new[]
            {
                P("Spine2", Shape.Cone, Mat.Glow, 0f, 1.5f, -0.38f, 0.2f, 0.75f, 0.2f, -35f, 0f, 0f),
                P("Spine2", Shape.Cone, Mat.Glow, 0.28f, 1.45f, -0.32f, 0.17f, 0.6f, 0.17f, -35f, 0f, -22f),
                P("Spine2", Shape.Cone, Mat.Glow, -0.28f, 1.45f, -0.32f, 0.17f, 0.6f, 0.17f, -35f, 0f, 22f),
                P("Spine2", Shape.Cone, Mat.Glow, 0f, 1.1f, -0.42f, 0.17f, 0.5f, 0.17f, -60f, 0f, 0f),
                P("Head", Shape.Cone, Mat.Glow, 0.1f, 1.36f, 0.45f, 0.11f, 0.36f, 0.11f, -20f, 0f, -15f),
                P("Head", Shape.Cone, Mat.Glow, -0.1f, 1.36f, 0.45f, 0.11f, 0.36f, 0.11f, -20f, 0f, 15f),
                P("Spine2", Shape.Box, Mat.Glow, 0f, 1.1f, 0.5f, 0.06f, 0.5f, 0.05f, 0f, 0f, 18f),
                P("Spine2", Shape.Box, Mat.Glow, 0.14f, 0.95f, 0.5f, 0.05f, 0.34f, 0.05f, 0f, 0f, -30f),
            },
        },
        // Armadura que solo se mueve si no la miras: yelmo alto con visera roja, hombreras, escudo y lanza.
        ["Sentinel"] = new Look
        {
            body = new Color(0.42f, 0.45f, 0.5f), extra = new Color(0.55f, 0.08f, 0.07f), eyes = new Color(1f, 0.1f, 0.05f), scale = new Vector3(0.88f, 1.06f, 0.9f), arms = 0.88f, hide = "Head Eyes",
            parts = new[]
            {
                P("Spine2", Shape.Tube, Mat.Body, 0f, 1.88f, 0.12f, 0.46f, 0.62f, 0.5f),
                P("Spine2", Shape.Cone, Mat.Body, 0f, 2.19f, 0.12f, 0.46f, 0.26f, 0.5f),
                P("Spine2", Shape.Box, Mat.Glow, 0f, 1.93f, 0.36f, 0.34f, 0.05f, 0.05f),
                P("Spine2", Shape.Box, Mat.Dark, 0f, 1.76f, 0.365f, 0.05f, 0.24f, 0.04f),
                P("Spine2", Shape.Box, Mat.Extra, 0f, 2.42f, 0.02f, 0.06f, 0.4f, 0.55f, -12f, 0f, 0f),
                P("LeftHand", Shape.Box, Mat.Body, -0.95f, 0.85f, 0.42f, 0.72f, 1.25f, 0.08f, 0f, -18f, 0f),
                P("LeftHand", Shape.Box, Mat.Extra, -0.965f, 0.85f, 0.47f, 0.14f, 1.1f, 0.05f, 0f, -18f, 0f),
                P("LeftHand", Shape.Box, Mat.Extra, -0.965f, 1f, 0.47f, 0.6f, 0.14f, 0.05f, 0f, -18f, 0f),
                P("RightHand", Shape.Tube, Mat.Dark, 0.98f, 1.3f, 0.34f, 0.06f, 2.6f, 0.06f),
                P("RightHand", Shape.Cone, Mat.Body, 0.98f, 2.55f, 0.34f, 0.2f, 0.5f, 0.06f),
            },
        },
        // Sombra: sin cuerpo ni piernas; un manto negro hecho jirones, garras largas y dos ojos blancos.
        ["Gloom"] = new Look
        {
            body = new Color(0.012f, 0.012f, 0.018f), extra = new Color(0.03f, 0.03f, 0.05f), eyes = new Color(0.8f, 0.95f, 1f), scale = new Vector3(0.95f, 1.25f, 0.95f), hide = "Arms Body Head Eyes",
            parts = new[]
            {
                P("Spine", Shape.Cone, Mat.Body, 0f, 0.35f, 0f, 1.05f, 1.7f, 0.85f),
                P("Spine", Shape.Cone, Mat.Extra, 0.3f, 0.62f, 0.1f, 0.4f, 0.62f, 0.25f, 180f, 0f, 8f),
                P("Spine", Shape.Cone, Mat.Extra, -0.28f, 0.62f, 0.12f, 0.42f, 0.55f, 0.25f, 180f, 0f, -10f),
                P("Spine", Shape.Cone, Mat.Extra, 0f, 0.6f, -0.18f, 0.5f, 0.6f, 0.3f, 180f, 0f, 0f),
                P("Spine", Shape.Cone, Mat.Body, 0f, 0.55f, 0.2f, 0.4f, 0.5f, 0.25f, 180f, 0f, 3f),
                P("Spine2", Shape.Ball, Mat.Body, 0f, 1.75f, 0.12f, 0.5f, 0.6f, 0.5f),
                P("Spine2", Shape.Cone, Mat.Body, 0f, 1.85f, 0.02f, 0.46f, 0.55f, 0.46f, -25f, 0f, 0f),
                P("Spine2", Shape.Ball, Mat.Glow, 0.1f, 1.76f, 0.35f, 0.1f, 0.06f, 0.05f, 0f, 0f, 15f),
                P("Spine2", Shape.Ball, Mat.Glow, -0.1f, 1.76f, 0.35f, 0.1f, 0.06f, 0.05f, 0f, 0f, -15f),
                P("RightArm", Shape.Tube, Mat.Extra, 0.5f, 1.05f, 0.15f, 0.08f, 0.95f, 0.08f, -10f, 0f, 14f),
                P("LeftArm", Shape.Tube, Mat.Extra, -0.5f, 1.05f, 0.15f, 0.08f, 0.95f, 0.08f, -10f, 0f, -14f),
                P("RightHand", Shape.Cone, Mat.Extra, 0.68f, 0.6f, 0.26f, 0.06f, 0.4f, 0.06f, 170f, 0f, 0f),
                P("RightHand", Shape.Cone, Mat.Extra, 0.61f, 0.6f, 0.28f, 0.06f, 0.42f, 0.06f, 165f, 0f, 12f),
                P("RightHand", Shape.Cone, Mat.Extra, 0.55f, 0.6f, 0.26f, 0.06f, 0.36f, 0.06f, 165f, 0f, 24f),
                P("LeftHand", Shape.Cone, Mat.Extra, -0.68f, 0.6f, 0.26f, 0.06f, 0.4f, 0.06f, 170f, 0f, 0f),
                P("LeftHand", Shape.Cone, Mat.Extra, -0.61f, 0.6f, 0.28f, 0.06f, 0.42f, 0.06f, 165f, 0f, -12f),
                P("LeftHand", Shape.Cone, Mat.Extra, -0.55f, 0.6f, 0.26f, 0.06f, 0.36f, 0.06f, 165f, 0f, -24f),
            },
        },
        // Apaga los fuegos: un apagavelas de latón por cabeza y otro, con mango, en la mano.
        ["Snuffer"] = new Look
        {
            body = new Color(0.2f, 0.27f, 0.36f), extra = new Color(0.5f, 0.42f, 0.22f), eyes = new Color(0.25f, 0.6f, 1f), scale = new Vector3(0.78f, 1.02f, 0.8f), arms = 0.85f, hide = "Head Eyes",
            parts = new[]
            {
                P("Head", Shape.Cone, Mat.Extra, 0f, 1.3f, 0.35f, 0.95f, 1f, 0.95f),
                P("Head", Shape.Tube, Mat.Extra, 0f, 1.3f, 0.35f, 1.02f, 0.08f, 1.02f),
                P("Head", Shape.Ball, Mat.Extra, 0f, 2.32f, 0.35f, 0.16f, 0.16f, 0.16f),
                P("Head", Shape.Ball, Mat.Dark, 0f, 1.24f, 0.36f, 0.5f, 0.4f, 0.5f),
                P("Head", Shape.Ball, Mat.Glow, 0.11f, 1.18f, 0.59f, 0.11f, 0.11f, 0.06f),
                P("Head", Shape.Ball, Mat.Glow, -0.11f, 1.18f, 0.59f, 0.11f, 0.11f, 0.06f),
                P("RightHand", Shape.Tube, Mat.Dark, 0.95f, 1.15f, 0.4f, 0.05f, 2.1f, 0.05f, 8f, 0f, 0f),
                P("RightHand", Shape.Cone, Mat.Extra, 0.95f, 2f, 0.55f, 0.4f, 0.42f, 0.4f),
            },
        },
        // Ciego: sin ojos, orejas enormes de murciélago y una boca; pálido y flaco.
        ["Listener"] = new Look
        {
            body = new Color(0.6f, 0.45f, 0.4f), extra = new Color(0.75f, 0.35f, 0.33f), eyes = Color.black, scale = new Vector3(0.72f, 0.98f, 0.8f), head = 1.15f, hide = "Arms Eyes",
            parts = new[]
            {
                P("Head", Shape.Cone, Mat.Body, 0.16f, 1.28f, 0.42f, 0.55f, 1.15f, 0.1f, -8f, -18f, -38f),
                P("Head", Shape.Cone, Mat.Extra, 0.18f, 1.32f, 0.47f, 0.36f, 0.92f, 0.08f, -8f, -18f, -38f),
                P("Head", Shape.Cone, Mat.Body, -0.16f, 1.28f, 0.42f, 0.55f, 1.15f, 0.1f, -8f, 18f, 38f),
                P("Head", Shape.Cone, Mat.Extra, -0.18f, 1.32f, 0.47f, 0.36f, 0.92f, 0.08f, -8f, 18f, 38f),
                P("Head", Shape.Box, Mat.Dark, 0f, 1.12f, 0.74f, 0.24f, 0.07f, 0.05f),
                P("Head", Shape.Cone, Mat.Body, 0f, 1.24f, 0.72f, 0.1f, 0.1f, 0.06f, 60f, 0f, 0f),
                P("RightArm", Shape.Tube, Mat.Body, 0.62f, 1.08f, 0f, 0.15f, 0.85f, 0.15f, 0f, 0f, 6f),
                P("RightHand", Shape.Tube, Mat.Body, 0.68f, 0.45f, 0.08f, 0.12f, 0.6f, 0.12f, -14f, 0f, 2f),
                P("RightHand", Shape.Cone, Mat.Extra, 0.62f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, 14f),
                P("RightHand", Shape.Cone, Mat.Extra, 0.68f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, 0f),
                P("RightHand", Shape.Cone, Mat.Extra, 0.74f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, -14f),
                P("LeftArm", Shape.Tube, Mat.Body, -0.62f, 1.08f, 0f, 0.15f, 0.85f, 0.15f, 0f, 0f, -6f),
                P("LeftHand", Shape.Tube, Mat.Body, -0.68f, 0.45f, 0.08f, 0.12f, 0.6f, 0.12f, -14f, 0f, -2f),
                P("LeftHand", Shape.Cone, Mat.Extra, -0.74f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, 14f),
                P("LeftHand", Shape.Cone, Mat.Extra, -0.68f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, 0f),
                P("LeftHand", Shape.Cone, Mat.Extra, -0.62f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, -14f),
            },
        },
        // Grita: huesudo y blanco, cabeza enorme que es casi toda boca, y pelo largo.
        ["Screamer"] = new Look
        {
            body = new Color(0.72f, 0.7f, 0.64f), extra = new Color(0.12f, 0.1f, 0.09f), eyes = new Color(1f, 0.95f, 0.7f), scale = new Vector3(0.62f, 1f, 0.7f), hide = "Arms Head Eyes",
            parts = new[]
            {
                P("Head", Shape.Ball, Mat.Body, 0f, 1.62f, 0.42f, 0.78f, 0.95f, 0.62f),
                P("Head", Shape.Ball, Mat.Dark, 0f, 1.45f, 0.64f, 0.44f, 0.6f, 0.26f),
                P("Head", Shape.Ball, Mat.Glow, 0.19f, 1.83f, 0.66f, 0.13f, 0.13f, 0.08f),
                P("Head", Shape.Ball, Mat.Glow, -0.19f, 1.83f, 0.66f, 0.13f, 0.13f, 0.08f),
                P("Head", Shape.Cone, Mat.Body, 0.1f, 1.73f, 0.72f, 0.07f, 0.14f, 0.05f, 180f, 0f, 0f),
                P("Head", Shape.Cone, Mat.Body, -0.1f, 1.73f, 0.72f, 0.07f, 0.14f, 0.05f, 180f, 0f, 0f),
                P("Head", Shape.Cone, Mat.Body, 0f, 1.2f, 0.72f, 0.07f, 0.14f, 0.05f),
                P("Head", Shape.Box, Mat.Extra, 0.4f, 1.45f, 0.3f, 0.1f, 1.1f, 0.4f, 0f, 0f, 5f),
                P("Head", Shape.Box, Mat.Extra, -0.4f, 1.45f, 0.3f, 0.1f, 1.1f, 0.4f, 0f, 0f, -5f),
                P("Head", Shape.Box, Mat.Extra, 0f, 1.45f, 0.1f, 0.75f, 1.3f, 0.1f),
                P("Head", Shape.Ball, Mat.Extra, 0f, 1.98f, 0.33f, 0.8f, 0.35f, 0.6f),
                P("Spine2", Shape.Tube, Mat.Body, 0f, 1.3f, 0.2f, 0.18f, 0.5f, 0.18f, 30f, 0f, 0f),
                P("RightArm", Shape.Tube, Mat.Body, 0.62f, 1.08f, 0f, 0.15f, 0.85f, 0.15f, 0f, 0f, 6f),
                P("RightHand", Shape.Tube, Mat.Body, 0.68f, 0.45f, 0.08f, 0.12f, 0.6f, 0.12f, -14f, 0f, 2f),
                P("RightHand", Shape.Cone, Mat.Extra, 0.62f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, 14f),
                P("RightHand", Shape.Cone, Mat.Extra, 0.68f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, 0f),
                P("RightHand", Shape.Cone, Mat.Extra, 0.74f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, -14f),
                P("LeftArm", Shape.Tube, Mat.Body, -0.62f, 1.08f, 0f, 0.15f, 0.85f, 0.15f, 0f, 0f, -6f),
                P("LeftHand", Shape.Tube, Mat.Body, -0.68f, 0.45f, 0.08f, 0.12f, 0.6f, 0.12f, -14f, 0f, -2f),
                P("LeftHand", Shape.Cone, Mat.Extra, -0.74f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, 14f),
                P("LeftHand", Shape.Cone, Mat.Extra, -0.68f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, 0f),
                P("LeftHand", Shape.Cone, Mat.Extra, -0.62f, 0.2f, 0.16f, 0.05f, 0.3f, 0.05f, 165f, 0f, -14f),
            },
        },
        // Embiste: toro, cuernos enormes, colmillos y púas en los hombros.
        ["Brutus"] = new Look
        {
            body = new Color(0.34f, 0.08f, 0.05f), extra = new Color(0.82f, 0.74f, 0.58f), eyes = new Color(1f, 0.12f, 0.02f), scale = new Vector3(1.08f, 1f, 1.12f), arms = 1.06f, head = 1.35f,
            parts = new[]
            {
                P("Head", Shape.Tube, Mat.Extra, 0.36f, 1.42f, 0.5f, 0.2f, 0.42f, 0.2f, 0f, 0f, -80f),
                P("Head", Shape.Tube, Mat.Extra, -0.36f, 1.42f, 0.5f, 0.2f, 0.42f, 0.2f, 0f, 0f, 80f),
                P("Head", Shape.Cone, Mat.Extra, 0.52f, 1.42f, 0.5f, 0.2f, 0.62f, 0.2f, 50f, 0f, -18f),
                P("Head", Shape.Cone, Mat.Extra, -0.52f, 1.42f, 0.5f, 0.2f, 0.62f, 0.2f, 50f, 0f, 18f),
                P("Head", Shape.Box, Mat.Body, 0f, 1.08f, 0.8f, 0.36f, 0.26f, 0.28f),
                P("Head", Shape.Cone, Mat.Extra, 0.13f, 0.98f, 0.92f, 0.08f, 0.2f, 0.08f),
                P("Head", Shape.Cone, Mat.Extra, -0.13f, 0.98f, 0.92f, 0.08f, 0.2f, 0.08f),
                P("LeftArm", Shape.Cone, Mat.Extra, -0.85f, 1.85f, 0f, 0.2f, 0.42f, 0.2f, 0f, 0f, 25f),
                P("RightArm", Shape.Cone, Mat.Extra, 0.85f, 1.85f, 0f, 0.2f, 0.42f, 0.2f, 0f, 0f, -25f),
            },
        },
        // Sonámbulo: gorro de dormir con borla, barrigón y azul; los ojos solo se le encienden despierto.
        ["Dozer"] = new Look
        {
            body = new Color(0.2f, 0.25f, 0.48f), extra = new Color(0.75f, 0.72f, 0.65f), eyes = new Color(1f, 0.75f, 0.2f), scale = new Vector3(1.02f, 0.96f, 1.02f), head = 1.2f,
            parts = new[]
            {
                P("Head", Shape.Tube, Mat.Extra, 0f, 1.42f, 0.48f, 0.56f, 0.13f, 0.56f, -8f, 0f, 0f),
                P("Head", Shape.Cone, Mat.Body, 0f, 1.46f, 0.47f, 0.5f, 0.55f, 0.5f, -12f, 0f, -14f),
                P("Head", Shape.Cone, Mat.Body, 0.1f, 1.8f, 0.4f, 0.28f, 0.6f, 0.28f, -20f, 0f, -110f),
                P("Head", Shape.Ball, Mat.Extra, 0.66f, 1.58f, 0.32f, 0.22f, 0.22f, 0.22f),
                P("Spine", Shape.Ball, Mat.Extra, 0f, 0.72f, 0.24f, 1.02f, 0.95f, 0.85f),
            },
        },
        // Onda expansiva: una bola hinchada con grietas verdes que brillan; cabeza y brazos pequeños.
        ["Boomer"] = new Look
        {
            body = new Color(0.2f, 0.3f, 0.12f), extra = new Color(0.3f, 0.36f, 0.14f), eyes = new Color(0.55f, 1f, 0.2f), scale = new Vector3(0.9f, 0.9f, 0.9f), arms = 0.68f, head = 0.85f,
            parts = new[]
            {
                P("Spine", Shape.Ball, Mat.Extra, 0f, 1.05f, 0f, 1.65f, 1.55f, 1.5f),
                P("Spine", Shape.Ball, Mat.Glow, 0.42f, 1.35f, 0.52f, 0.3f, 0.3f, 0.2f, -20f, 40f, 0f),
                P("Spine", Shape.Ball, Mat.Glow, -0.4f, 0.95f, 0.6f, 0.36f, 0.36f, 0.2f, 5f, -32f, 0f),
                P("Spine", Shape.Ball, Mat.Glow, 0.25f, 0.62f, 0.56f, 0.22f, 0.22f, 0.18f, 30f, 20f, 0f),
                P("Spine", Shape.Ball, Mat.Glow, 0.72f, 0.9f, -0.12f, 0.2f, 0.32f, 0.32f),
                P("Spine", Shape.Ball, Mat.Glow, -0.68f, 1.35f, -0.12f, 0.2f, 0.28f, 0.28f),
                P("Spine", Shape.Ball, Mat.Glow, 0.1f, 1.3f, -0.68f, 0.4f, 0.4f, 0.2f),
                P("Spine", Shape.Tube, Mat.Dark, 0f, 1.85f, -0.05f, 0.3f, 0.2f, 0.3f),
            },
        },
    };

    // ------------------------------------------------------------------ montaje

    Look _look;
    Transform _head, _armL, _armR;
    Vector3 _headScale, _armLScale, _armRScale;
    Material _glow;
    Color _glowColor;
    DozerTraits _dozer;
    MonsterAI _ai;

    public static MonsterLook Dress(MonsterRig rig, string kind)
    {
        if (rig == null || rig.model == null || !Looks.TryGetValue(kind, out var look) || rig.GetComponent<MonsterLook>() != null) return null;
        var l = rig.gameObject.AddComponent<MonsterLook>();
        l.Build(rig, look);
        return l;
    }

    void Build(MonsterRig rig, Look look)
    {
        _look = look;
        _ai = GetComponent<MonsterAI>();
        _dozer = GetComponent<DozerTraits>();
        rig.RestPose();

        // Materiales: copias de los del golem con otro color. El cuerpo brilla un poquito para que se adivine a oscuras.
        Renderer bodyR = null;
        foreach (var r in rig.model.GetComponentsInChildren<Renderer>(true))
        {
            if (r.name == "Body") bodyR = r;
        }
        if (bodyR == null) return;
        Material baseMat = bodyR.sharedMaterial;
        foreach (var m in bodyR.sharedMaterials) if (m != null && !m.name.Contains("Outline")) baseMat = m;
        var body = RoomArea.Tint(baseMat, look.body);
        if (_ai.KindName == "Guardian") body.name = "M_GoldBody";   // de oro: conduce el rayo (Matter)
        Faint(body, look.body, _ai.name.Contains("Gloom") ? 0f : 0.035f);
        var extra = RoomArea.Tint(baseMat, look.extra);
        Faint(extra, look.extra, 0.05f);
        var dark = RoomArea.Tint(baseMat, new Color(0.015f, 0.013f, 0.012f));
        _glowColor = look.eyes.maxColorComponent > 0.01f ? look.eyes : look.extra;
        if (gameObject.GetComponent<CinderTraits>() != null) _glowColor = look.extra;
        _glow = RoomArea.Tint(baseMat, _glowColor, 3.5f);

        foreach (var r in rig.model.GetComponentsInChildren<Renderer>(true))
        {
            if (look.hide.Contains(r.name)) { r.enabled = false; r.gameObject.SetActive(false); continue; }
            if (r.name != "Body" && r.name != "Arms" && r.name != "Head" && r.name != "Eyes") continue;
            r.SetPropertyBlock(null);
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                r.SetPropertyBlock(null, i);   // el color de antes (DungeonEvents.Tint)
                if (mats[i] == null || mats[i].name.Contains("Outline")) continue;
                mats[i] = r.name == "Eyes" ? _glow : body;
            }
            r.sharedMaterials = mats;
        }

        // Piezas: se colocan con el monstruo de pie y quieto, y luego van con su hueso.
        var spine = rig.Bone("Spine");   // el modelo está centrado por su bulto, no por la columna
        var off = spine != null ? transform.InverseTransformPoint(spine.position) : Vector3.zero;
        off.y = 0f;
        foreach (var p in look.parts)
        {
            var bone = rig.Bone(p.bone);
            if (bone == null) bone = rig.model;
            var go = new GameObject("Look_" + p.shape);
            go.transform.SetPositionAndRotation(transform.TransformPoint(p.pos + off), transform.rotation * Quaternion.Euler(p.euler));
            float s = transform.lossyScale.x;
            go.transform.localScale = new Vector3(p.size.x, p.shape == Shape.Tube ? p.size.y * 0.5f : p.size.y, p.size.z) * s;
            go.AddComponent<MeshFilter>().sharedMesh = MeshOf(p.shape);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = p.mat == Mat.Body ? body : p.mat == Mat.Extra ? extra : p.mat == Mat.Dark ? dark : _glow;
            if (p.mat == Mat.Glow) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.SetParent(bone, true);
        }

        rig.model.localScale = Vector3.Scale(rig.model.localScale, look.scale);
        _head = rig.Bone("Head"); _armL = rig.Bone("LeftArm"); _armR = rig.Bone("RightArm");
        if (_head != null) _headScale = _head.localScale * look.head;
        if (_armL != null) _armLScale = _armL.localScale * look.arms;
        if (_armR != null) _armRScale = _armR.localScale * look.arms;
        Scale();
    }

    static void Faint(Material m, Color c, float k)
    {
        if (m == null || !m.HasProperty("_EmissionColor")) return;
        if (k > 0f) m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", c * k);
    }

    void LateUpdate()
    {
        Scale();   // el clip de correr puede traer su propia escala
        if (_glow == null) return;
        // Los ojos se apagan al morir (y el Dozer solo los abre despierto); cazando, laten.
        float k = _ai.Current == MonsterAI.State.Dead ? 0f : _dozer != null && !_dozer.Awake_ ? 0f : _ai.Hunting ? 4f + 1.5f * Mathf.Sin(Time.time * 9f) : 3f;
        _glow.SetColor("_EmissionColor", _glowColor * k);
    }

    void Scale()
    {
        if (_head != null) _head.localScale = _headScale;
        if (_armL != null) _armL.localScale = _armLScale;
        if (_armR != null) _armR.localScale = _armRScale;
    }

    // ------------------------------------------------------------------ mallas

    static readonly Dictionary<Shape, Mesh> Meshes = new Dictionary<Shape, Mesh>();

    static Mesh MeshOf(Shape s)
    {
        if (Meshes.TryGetValue(s, out var m) && m != null) return m;
        if (s == Shape.Cone) m = Cone(9);
        else
        {
            var tmp = GameObject.CreatePrimitive(s == Shape.Box ? PrimitiveType.Cube : s == Shape.Ball ? PrimitiveType.Sphere : PrimitiveType.Cylinder);
            m = tmp.GetComponent<MeshFilter>().sharedMesh;
            tmp.SetActive(false);
            Destroy(tmp);
        }
        Meshes[s] = m;
        return m;
    }

    /// <summary>Cono de 1 m de alto y 1 m de base, con la base en el origen y la punta arriba. Caras planas, como el golem.</summary>
    static Mesh Cone(int n)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n, b = (i + 1) * Mathf.PI * 2f / n;
            var pa = new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f);
            var pb = new Vector3(Mathf.Cos(b) * 0.5f, 0f, Mathf.Sin(b) * 0.5f);
            int k = v.Count;
            v.Add(pa); v.Add(Vector3.up); v.Add(pb);
            v.Add(pa); v.Add(pb); v.Add(Vector3.zero);
            for (int j = 0; j < 6; j++) t.Add(k + j);
        }
        var m = new Mesh { name = "LookCone" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
