using pkNX.Structures;

namespace PokeOmniverse.SwitchBridge;

/// <summary>
/// Grupos de objetos de Espada/Escudo (números de objeto de la 8.ª generación) para las
/// opciones de objetos: equipables útiles, consumibles, objetos "malos", demasiado buenos…
/// </summary>
public static class ItemLists
{
    /// <summary>Objetos inútiles o que perjudican al que los lleva.</summary>
    public static readonly HashSet<int> Bad = new()
    {
        137, 138, 139, 140, 141, 142, 143, 144, 145, 146, 147, 148, // cartas
        215, 216, 218, 223, 224, 228, 229, 272, 273, 278, 279, 280, 288, // Brazal Firme, Repartir Exp., Campana Alivio, Moneda Amuleto, Amuleto, Bola Humo, Piedra Eterna, Toxisfera, Llamasfera, Bola Férrea, Cola Plúmbea, Lazo Destino, Toxiestrella
        289, 290, 291, 292, 293, 294, 316, 319, 320, 543, // objetos de entrenamiento, inciensos inútiles, Blanco
    };

    /// <summary>Se gastan en combate (bayas, hierbas, Banda Focus…).</summary>
    public static readonly HashSet<int> Consumable = new HashSet<int>(Legal.Pouch_Berries_SWSH.Select(i => (int)i))
    {
        214, 219, 271, 275, 541, 542, 545, 546, 547, 639, 648, 649, 846, 1118, 1119, 1121, 1122,
    };

    /// <summary>Equipables que tienen sentido en un combate (además de los consumibles).</summary>
    public static readonly HashSet<int> Sensible = new HashSet<int>(Consumable)
    {
        213, 217, 220, 221, 230, 232, 233, 234, 237, 238, 239, 240, 241, 242, 243, 244, 245, 246, 247, 248,
        249, 250, 251, 253, 265, 266, 267, 268, 269, 270, 276, 277, 281, 287, 296, 297, 538, 540, 640, 1120, 1123,
    };

    /// <summary>Demasiado buenos para venderlos o dejarlos tirados.</summary>
    public static readonly HashSet<int> Overpowered = new()
    {
        1, 50, 53, 645, 795, 796, 1105, 1127, 1128, 1606,
    };

    /// <summary>Piedras y objetos para evolucionar.</summary>
    public static readonly int[] Evolution =
    {
        80, 81, 82, 83, 84, 85, 107, 108, 109, 110, 221, 226, 227, 233, 235, 252, 321, 322, 323, 324, 325, 326, 327,
        537, 646, 647, 849, 1109, 1110, 1111, 1112, 1113, 1114, 1115, 1116, 1117, 1253, 1254,
    };

    /// <summary>Objetos X, Directo y Protección X.</summary>
    public static readonly int[] XItems = { 55, 56, 57, 58, 59, 60, 61, 62 };

    /// <summary>MT, DT y objetos clave: nunca se cambian ni se reparten.</summary>
    public static readonly HashSet<int> Untouchable = new(
        Legal.Pouch_TMHM_SWSH.Concat(Legal.Pouch_TM_SWSH).Concat(Legal.Pouch_TR_SWSH).Select(i => (int)i));

    /// <summary>Cristales Dinamax (★…) e ingredientes de curry: no pintan nada como objeto equipado, en el suelo ni en tiendas especiales.</summary>
    public static readonly HashSet<int> Junk = new(
        Legal.Dynamax_Crystals_SWSH.Concat(Legal.Pouch_Ingredients_SWSH).Select(i => (int)i));

    /// <summary>Poké Balls y objetos de valor: se pueden llevar, pero equipados no sirven.</summary>
    public static readonly HashSet<int> UselessHeld = new(
        Legal.Pouch_Ball_SWSH.Concat(Legal.Pouch_Treasure_SWSH).Select(i => (int)i));

    /// <summary>Objetos que se pueden equipar en Espada/Escudo (sin cristales ni ingredientes).</summary>
    public static readonly HashSet<int> Holdable = new(Legal.HeldItems_SWSH.Select(i => (int)i).Where(i => i > 0 && !Junk.Contains(i)));
}
