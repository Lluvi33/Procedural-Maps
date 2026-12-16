namespace ProcGen
{
    /// <summary>
    /// Medidas del hueco de las puertas (conector Normal), en un solo sitio: módulos, marco, tapón, puertas batiente y
    /// guillotina, zonas de paso libre y el mapa del juego las leen de aquí.
    /// 2026-12-16 (petición: "las puertas más grandes, que puedan pasar monstruos"): 2,6 × 3,2 m (antes 2 × 2,5). El golem
    /// mide 2,4 m de alto. Los pasillos tienen 3,6 m de alto libre (quedan 0,4 m de pared encima) y la escalera 2,6 de ancho
    /// libre (el hueco es todo su ancho). Los conectores no se mueven: los mapas salen iguales.
    /// </summary>
    public static class DoorSize
    {
        public const float Width = 2.6f;
        public const float Height = 3.2f;
        /// <summary>Medidas de antes (para pasar los prefabs ya creados).</summary>
        public const float OldWidth = 2f, OldHeight = 2.5f;
    }
}
