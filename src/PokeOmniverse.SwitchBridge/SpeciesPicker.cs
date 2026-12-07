namespace PokeOmniverse.SwitchBridge;

/// <summary>Datos mínimos de una especie para elegir sustitutos.</summary>
public readonly record struct SpeciesStats(int Species, int Bst, int Type1, int Type2, bool IsLegendary, bool IsBasicWithTwoEvos, bool IsUnevolved = false)
{
    public bool HasType(int type) => Type1 == type || Type2 == type;
}

/// <summary>
/// Elige especies nuevas con los mismos modos que el resto de PokeOmniverse:
/// BST parecido, mismo tipo, inicial con dos evoluciones o totalmente al azar,
/// y "atrápalos a todos" (no repite especie hasta haber usado todas).
/// </summary>
public sealed class SpeciesPicker
{
    private readonly Random _rand;
    private readonly Dictionary<int, SpeciesStats> _stats;
    private readonly List<int> _all;
    private readonly HashSet<int> _unused = new();

    public SpeciesPicker(Random rand, IEnumerable<SpeciesStats> stats)
    {
        _rand = rand;
        _stats = stats.ToDictionary(s => s.Species);
        _all = _stats.Keys.OrderBy(k => k).ToList();
    }

    public bool Knows(int species) => _stats.ContainsKey(species);

    public SpeciesStats? Get(int species) => _stats.TryGetValue(species, out var s) ? s : null;

    public IReadOnlyList<int> All => _all;

    public IReadOnlyList<int> Legendaries => _all.Where(s => _stats[s].IsLegendary).ToList();

    /// <param name="mode">SimilarBST, SameType, TwoEvos, AreaScaled, LegendaryForLegendary o CompletelyRandom.</param>
    /// <param name="filter">Condición extra (tipo del tema, BST máximo…). Si nada la cumple, se ignora.</param>
    public int Pick(int original, string mode, bool banLegendaries, bool catchEmAll = false, Func<SpeciesStats, bool>? filter = null)
    {
        var orig = Get(original);
        IEnumerable<int> pool = _all;
        if (banLegendaries) pool = pool.Where(s => !_stats[s].IsLegendary);
        if (filter != null)
        {
            var filtered = pool.Where(s => filter(_stats[s])).ToList();
            if (filtered.Count > 0) pool = filtered;
        }

        List<int> candidates = mode switch
        {
            "SimilarBST" or "AreaScaled" when orig is { } o => WidenBst(pool, o.Bst),
            "SameType" when orig is { } o => pool.Where(s => SharesType(_stats[s], o)).ToList(),
            "TwoEvos" => pool.Where(s => _stats[s].IsBasicWithTwoEvos).ToList(),
            "LegendaryForLegendary" => StrongLegends(orig, filter),
            _ => pool.ToList(),
        };
        if (candidates.Count == 0) candidates = pool.ToList();
        if (candidates.Count == 0) return original;

        if (catchEmAll)
        {
            if (_unused.Count == 0)
                foreach (var s in pool) _unused.Add(s);
            var fresh = candidates.Where(_unused.Contains).ToList();
            if (fresh.Count == 0) fresh = pool.Where(_unused.Contains).ToList();
            if (fresh.Count > 0)
            {
                int chosen = fresh[_rand.Next(fresh.Count)];
                _unused.Remove(chosen);
                return chosen;
            }
        }
        return candidates[_rand.Next(candidates.Count)];
    }

    /// <summary>
    /// Legendarios que no se quedan muy por debajo del original: sin esto, a Regigigas (670) le
    /// podía tocar Kubfu o Cosmog (legendarios bebé de 385 y 200) a nivel 100.
    /// </summary>
    private List<int> StrongLegends(SpeciesStats? orig, Func<SpeciesStats, bool>? filter)
    {
        var legends = _all.Where(s => _stats[s].IsLegendary && (filter == null || filter(_stats[s]))).ToList();
        if (orig is not { } o) return legends;
        var strong = legends.Where(s => _stats[s].Bst >= o.Bst - 100).ToList();
        return strong.Count > 0 ? strong : legends;
    }

    private static bool SharesType(SpeciesStats a, SpeciesStats b)
        => a.Type1 == b.Type1 || a.Type1 == b.Type2 || a.Type2 == b.Type1 || a.Type2 == b.Type2;

    /// <summary>±10 % del BST y, si no hay suficientes, se va ampliando.</summary>
    private List<int> WidenBst(IEnumerable<int> pool, int bst)
    {
        var list = pool.ToList();
        for (int margin = Math.Max(30, bst / 10); margin <= 400; margin += 20)
        {
            var hits = list.Where(s => Math.Abs(_stats[s].Bst - bst) <= margin).ToList();
            if (hits.Count >= 5) return hits;
        }
        return list;
    }
}
