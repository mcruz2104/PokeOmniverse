#nullable enable
using System;
using System.Text.RegularExpressions;
using PKHeX.Core;

namespace PokeOmniverse.Core.Services;

/// <summary>
/// Authoritative lookup service for Technical Machines (TMs), Hidden Machines (HMs),
/// and Technical Records (TRs) across all Pokémon game generations.
/// </summary>
public static class TMHMDataService
{
    private static readonly Regex MachineRegex = new(@"^(?:MT|TM|MO|HM|DT|TR)(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Gen 1: RBY
    private static readonly ushort[] Gen1_TM = new ushort[] { 5, 13, 14, 18, 25, 92, 32, 34, 36, 38, 61, 55, 58, 59, 63, 6, 66, 68, 69, 99, 72, 76, 82, 85, 87, 89, 90, 91, 94, 100, 102, 104, 115, 117, 118, 120, 121, 126, 129, 130, 135, 138, 143, 156, 86, 149, 153, 157, 161, 164 };
    private static readonly ushort[] Gen1_HM = new ushort[] { 15, 19, 57, 70, 148 };

    // Gen 2: GSC
    private static readonly ushort[] Gen2_TM = new ushort[] { 223, 29, 174, 205, 46, 92, 192, 249, 244, 237, 241, 230, 173, 59, 63, 196, 182, 240, 202, 203, 218, 76, 231, 225, 87, 89, 216, 91, 94, 247, 189, 104, 8, 207, 214, 188, 201, 126, 129, 111, 9, 138, 197, 156, 213, 168, 211, 7, 210, 171 };
    private static readonly ushort[] Gen2_HM = new ushort[] { 15, 19, 57, 70, 148, 250, 127 };

    // Gen 3: RSE / FRLG
    private static readonly ushort[] Gen3_TM = new ushort[] { 264, 337, 352, 347, 46, 92, 258, 339, 331, 237, 241, 269, 58, 59, 63, 113, 182, 240, 202, 219, 218, 76, 231, 85, 87, 89, 216, 91, 94, 247, 280, 104, 115, 351, 53, 188, 201, 126, 317, 332, 259, 263, 290, 156, 213, 168, 211, 285, 289, 315 };
    private static readonly ushort[] Gen3_HM = new ushort[] { 15, 19, 57, 70, 148, 249, 127, 291 };

    // Gen 4: DPPt / HGSS
    private static readonly ushort[] Gen4_TM = new ushort[] { 264, 337, 352, 347, 46, 92, 258, 339, 331, 237, 241, 269, 58, 59, 63, 113, 182, 240, 202, 219, 218, 76, 231, 85, 87, 89, 216, 91, 94, 247, 280, 104, 115, 351, 53, 188, 201, 126, 317, 332, 259, 263, 290, 156, 213, 168, 211, 285, 289, 315, 355, 411, 412, 206, 362, 374, 451, 203, 406, 409, 261, 318, 373, 153, 421, 371, 278, 416, 397, 148, 444, 419, 86, 360, 14, 446, 244, 445, 399, 157, 404, 214, 363, 398, 138, 447, 207, 365, 369, 164, 430, 433 };
    private static readonly ushort[] Gen4_HM = new ushort[] { 15, 19, 57, 70, 432, 249, 127, 431 };

    // Gen 5: BW / B2W2
    private static readonly ushort[] Gen5_TM = new ushort[] { 468, 337, 473, 347, 46, 92, 258, 339, 474, 237, 241, 269, 58, 59, 63, 113, 182, 240, 477, 219, 218, 76, 479, 85, 87, 89, 216, 91, 94, 247, 280, 104, 115, 482, 53, 188, 201, 126, 317, 332, 259, 263, 488, 156, 213, 168, 490, 496, 497, 315, 502, 411, 412, 206, 503, 374, 451, 507, 510, 511, 261, 512, 373, 153, 421, 371, 514, 416, 397, 148, 444, 521, 86, 360, 14, 522, 244, 523, 524, 157, 404, 525, 526, 398, 138, 447, 207, 365, 369, 164, 430, 433, 528, 249, 555 };
    private static readonly ushort[] Gen5_HM = new ushort[] { 15, 19, 57, 70, 127, 291 };

    // Gen 6: XY / ORAS
    private static readonly ushort[] Gen6_TM = new ushort[] { 468, 337, 473, 347, 46, 92, 258, 339, 474, 237, 241, 269, 58, 59, 63, 113, 182, 240, 355, 219, 218, 76, 479, 85, 87, 89, 216, 91, 94, 247, 280, 104, 115, 482, 53, 188, 201, 126, 317, 332, 259, 263, 488, 156, 213, 168, 490, 496, 497, 315, 211, 411, 412, 206, 503, 374, 451, 507, 510, 511, 261, 512, 373, 153, 421, 371, 514, 416, 397, 148, 444, 521, 86, 360, 14, 522, 244, 523, 524, 157, 404, 525, 611, 398, 138, 447, 207, 214, 369, 164, 430, 433, 528, 249, 555, 267, 399, 612, 605, 590 };
    private static readonly ushort[] Gen6_HM = new ushort[] { 15, 19, 57, 70, 127, 249, 291 };

    // Gen 7: SM / USUM
    private static readonly ushort[] Gen7_TM = new ushort[] { 526, 337, 473, 347, 46, 92, 258, 339, 474, 237, 241, 269, 58, 59, 63, 113, 182, 240, 355, 219, 218, 76, 479, 85, 87, 89, 216, 141, 94, 247, 280, 104, 115, 482, 53, 188, 201, 126, 317, 332, 259, 263, 488, 156, 213, 168, 490, 496, 497, 315, 211, 411, 412, 206, 503, 374, 451, 507, 693, 511, 261, 512, 373, 153, 421, 371, 684, 416, 397, 694, 444, 521, 86, 360, 14, 19, 244, 523, 524, 157, 404, 525, 611, 398, 138, 447, 207, 214, 369, 164, 430, 433, 528, 57, 555, 267, 399, 127, 605, 590 };

    // Gen 8: SwSh
    private static readonly ushort[] Gen8_SwSh_TM = new ushort[] { 5, 25, 6, 7, 8, 9, 19, 42, 63, 416, 345, 76, 669, 83, 86, 91, 103, 113, 115, 219, 120, 156, 157, 168, 173, 182, 184, 196, 202, 204, 211, 213, 201, 240, 241, 258, 250, 251, 261, 263, 129, 270, 279, 280, 286, 291, 311, 313, 317, 328, 331, 333, 340, 341, 350, 362, 369, 371, 372, 374, 384, 385, 683, 409, 419, 421, 422, 423, 424, 427, 433, 472, 478, 440, 474, 490, 496, 506, 512, 514, 521, 523, 527, 534, 541, 555, 566, 577, 580, 581, 604, 678, 595, 598, 206, 403, 684, 693, 707, 784 };
    private static readonly ushort[] Gen8_SwSh_TR = new ushort[] { 14, 34, 53, 56, 57, 58, 59, 67, 85, 87, 89, 94, 97, 116, 118, 126, 127, 133, 141, 161, 164, 179, 188, 191, 200, 473, 203, 214, 224, 226, 227, 231, 242, 247, 248, 253, 257, 269, 271, 276, 285, 299, 304, 315, 322, 330, 334, 337, 339, 347, 348, 349, 360, 370, 390, 394, 396, 398, 399, 402, 404, 405, 406, 408, 411, 412, 413, 414, 417, 428, 430, 437, 438, 441, 442, 444, 446, 447, 482, 484, 486, 492, 500, 502, 503, 526, 528, 529, 535, 542, 583, 599, 605, 663, 667, 675, 676, 706, 710, 776 };

    // Gen 9: SV
    private static readonly ushort[] Gen9_TM = new ushort[] { 36, 204, 313, 97, 189, 184, 182, 424, 422, 423, 352, 67, 491, 512, 522, 60, 109, 168, 574, 885, 884, 886, 451, 83, 263, 342, 332, 523, 506, 555, 232, 129, 345, 196, 341, 317, 577, 488, 490, 314, 500, 101, 374, 525, 474, 419, 203, 521, 241, 240, 201, 883, 684, 473, 91, 331, 206, 280, 428, 369, 421, 492, 706, 339, 403, 34, 7, 9, 8, 214, 402, 486, 409, 115, 113, 350, 127, 337, 605, 118, 447, 86, 398, 707, 156, 157, 269, 14, 776, 191, 390, 286, 430, 399, 141, 598, 19, 285, 442, 349, 408, 441, 164, 334, 404, 529, 261, 242, 271, 710, 202, 396, 366, 247, 406, 446, 304, 257, 412, 94, 484, 227, 57, 861, 53, 85, 583, 133, 347, 270, 676, 226, 414, 179, 58, 604, 580, 678, 581, 417, 126, 56, 59, 519, 518, 520, 528, 188, 89, 444, 566, 416, 307, 308, 338, 200, 315, 411, 437, 542, 433, 405, 63, 413, 394, 87, 370, 76, 434, 796, 851, 46, 268, 114, 92, 328, 180, 356, 479, 360, 282, 450, 162, 410, 679, 667, 333, 503, 535, 669, 253, 264, 803, 804, 807, 812, 814, 809, 808, 799, 802, 220, 244, 38, 283, 572, 915, 250, 330, 916, 527, 813, 811, 482, 815, 297, 248, 797, 806, 800, 675, 784, 319, 174, 912, 913, 914, 917, 918 };

    /// <summary>
    /// Returns the localized move name for a given TM/HM/TR item index and name.
    /// </summary>
    public static string? GetMoveName(SaveFile? sav, int itemIndex, string baseItemName, GameStrings strings)
    {
        int moveId = GetMoveId(sav, itemIndex, baseItemName);
        if (moveId > 0 && moveId < strings.Move.Count)
        {
            return strings.Move[moveId];
        }
        return null;
    }

    /// <summary>
    /// Resolves the move ID taught by this TM/HM/TR machine.
    /// </summary>
    public static int GetMoveId(SaveFile? sav, int itemIndex, string baseItemName)
    {
        if (string.IsNullOrWhiteSpace(baseItemName))
            return 0;

        var match = MachineRegex.Match(baseItemName);
        if (!match.Success)
            return 0;

        string prefix = baseItemName[..2].ToUpperInvariant();
        if (!int.TryParse(match.Groups[1].Value, out int number))
            return 0;

        int gen = sav?.Generation ?? 6;
        var version = sav?.Version ?? GameVersion.Y;

        bool isHM = prefix == "MO" || prefix == "HM";
        bool isTR = prefix == "DT" || prefix == "TR";

        if (isTR)
        {
            // Gen 8 TRs (TR00 to TR99)
            if (number >= 0 && number < Gen8_SwSh_TR.Length)
                return Gen8_SwSh_TR[number];
            return 0;
        }

        if (isHM)
        {
            switch (gen)
            {
                case 1:
                    if (number >= 1 && number <= Gen1_HM.Length) return Gen1_HM[number - 1];
                    break;
                case 2:
                    if (number >= 1 && number <= Gen2_HM.Length) return Gen2_HM[number - 1];
                    break;
                case 3:
                    if (number >= 1 && number <= Gen3_HM.Length) return Gen3_HM[number - 1];
                    break;
                case 4:
                    if (number == 5 && (version == GameVersion.HG || version == GameVersion.SS))
                        return 250; // Whirlpool in HGSS
                    if (number >= 1 && number <= Gen4_HM.Length) return Gen4_HM[number - 1];
                    break;
                case 5:
                    if (number >= 1 && number <= Gen5_HM.Length) return Gen5_HM[number - 1];
                    break;
                case 6:
                default:
                    // Gen 6 HMs (HM01-HM05 in XY, HM01-HM07 in ORAS)
                    if (number >= 1 && number <= Gen6_HM.Length) return Gen6_HM[number - 1];
                    break;
            }
            return 0;
        }

        // TM Machines
        switch (gen)
        {
            case 1:
                if (number >= 1 && number <= Gen1_TM.Length) return Gen1_TM[number - 1];
                break;
            case 2:
                if (number >= 1 && number <= Gen2_TM.Length) return Gen2_TM[number - 1];
                break;
            case 3:
                if (number >= 1 && number <= Gen3_TM.Length) return Gen3_TM[number - 1];
                break;
            case 4:
                if (number >= 1 && number <= Gen4_TM.Length) return Gen4_TM[number - 1];
                break;
            case 5:
                if (number >= 1 && number <= Gen5_TM.Length) return Gen5_TM[number - 1];
                break;
            case 6:
                if (number == 94 && (version == GameVersion.OR || version == GameVersion.AS))
                    return 290; // Secret Power in ORAS
                if (number >= 1 && number <= Gen6_TM.Length) return Gen6_TM[number - 1];
                break;
            case 7:
                if (number >= 1 && number <= Gen7_TM.Length) return Gen7_TM[number - 1];
                break;
            case 8:
                // Check if BDSP or SwSh
                if (version == GameVersion.BD || version == GameVersion.SP)
                {
                    if (number >= 1 && number <= Gen4_TM.Length) return Gen4_TM[number - 1];
                }
                else
                {
                    if (number >= 0 && number < Gen8_SwSh_TM.Length) return Gen8_SwSh_TM[number];
                }
                break;
            case 9:
                if (number >= 1 && number <= Gen9_TM.Length) return Gen9_TM[number - 1];
                break;
            default:
                if (number >= 1 && number <= Gen6_TM.Length) return Gen6_TM[number - 1];
                break;
        }

        return 0;
    }
}
