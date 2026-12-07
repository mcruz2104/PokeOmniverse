using System.Text.Json;
using System.Text.Json.Nodes;

namespace PokeOmniverse.Core.Services;

public class PokedexService
{
    private readonly string _pokedexJsonPath;
    private JsonArray? _pokedexArray;
    private readonly object _lock = new();

    public PokedexService(string basePath)
    {
        _pokedexJsonPath = FindFile(basePath, "pokedex.json");
        Load();
    }

    private static string FindFile(string startDir, string fileName)
    {
        string current = startDir;
        for (int i = 0; i < 5; i++)
        {
            string candidate = Path.Combine(current, "core", fileName);
            if (File.Exists(candidate)) return candidate;

            candidate = Path.Combine(current, fileName);
            if (File.Exists(candidate)) return candidate;

            var parent = Directory.GetParent(current);
            if (parent == null) break;
            current = parent.FullName;
        }
        return Path.Combine(startDir, fileName);
    }

    private void Load()
    {
        lock (_lock)
        {
            if (File.Exists(_pokedexJsonPath))
            {
                try
                {
                    string json = File.ReadAllText(_pokedexJsonPath);
                    _pokedexArray = JsonSerializer.Deserialize<JsonArray>(json);
                    SystemLogger.Instance.Info("POKEDEX", $"Loaded {_pokedexArray?.Count ?? 0} Pokémon from {_pokedexJsonPath}");
                }
                catch (Exception ex)
                {
                    SystemLogger.Instance.Error("POKEDEX", $"Failed to load pokedex.json: {ex.Message}");
                }
            }
            _pokedexArray ??= new JsonArray();
        }
    }

    public string GetPokemonListJson()
    {
        lock (_lock)
        {
            return _pokedexArray != null ? _pokedexArray.ToJsonString() : "[]";
        }
    }

    public string GetPokemonDetailJson(int id)
    {
        lock (_lock)
        {
            if (_pokedexArray != null)
            {
                foreach (var node in _pokedexArray)
                {
                    if (node is JsonObject obj && obj["id"]?.GetValue<int>() == id)
                    {
                        return obj.ToJsonString();
                    }
                }
            }

            return JsonSerializer.Serialize(new
            {
                id = id,
                name = $"Pokemon #{id}",
                stats = new { hp = 50, atk = 50, def = 50, spa = 50, spd = 50, spe = 50, bst = 300 },
                type1 = "Normal",
                type2 = (string?)null,
                abilities = new[] { "None" }
            });
        }
    }
}
