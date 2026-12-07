using System.Text.Json;

namespace PokeOmniverse.Core.Services;

public class PresetsService
{
    private readonly Dictionary<string, object> _presets = new(StringComparer.OrdinalIgnoreCase);

    public PresetsService()
    {
        _presets["Dualocke"] = new
        {
            name = "Dualocke",
            description = "The ultimate co-op / race Nuzlocke preset. Balanced BST starters & wild encounters, competitive boss trainers with strategic items, $5 Rare Candies, and no game-breaking softlocks.",
            options = new Dictionary<string, object>
            {
                ["preset_name"] = "Dualocke",
                ["starters_mode"] = "themed_trio",
                ["starters_held_items"] = "competitive",
                ["starters_random_moves"] = true,
                ["rival_keeps_starter"] = true,
                ["wild_mode"] = "similar_bst",
                ["wild_bst_tolerance"] = 15,
                ["wild_level_modifier"] = 0,
                ["wild_min_catch_rate"] = 45,
                ["wild_random_held_items"] = true,
                ["trainers_regular_mode"] = "similar_bst",
                ["trainers_gym_mode"] = "type_themed",
                ["trainers_boss_mode"] = "competitive_scaled",
                ["trainers_gym_items"] = "competitive",
                ["trainers_boss_items"] = "competitive",
                ["trainers_gym_smart_ai"] = true,
                ["trainers_boss_smart_ai"] = true,
                ["trainers_gym_max_ivs"] = true,
                ["trainers_boss_max_ivs"] = true,
                ["trainers_gym_mega_sync"] = true,
                ["trainers_boss_mega_sync"] = true,
                ["cheap_rare_candies"] = true,
                ["ban_wonder_guard"] = true,
                ["fix_impossible_trade_evos"] = true,
                ["fast_text_and_cinematics"] = true,
                ["national_dex_at_start"] = true
            }
        };

        _presets["Extreme Chaos"] = new
        {
            name = "Extreme Chaos",
            description = "Total mayhem! Uncapped random Pokémon everywhere, Wonder Guard allowed, random types, shuffled stats, metronome movesets, and extreme trainer teams.",
            options = new Dictionary<string, object>
            {
                ["preset_name"] = "Extreme Chaos",
                ["starters_mode"] = "completely_random",
                ["starters_held_items"] = "random",
                ["starters_random_moves"] = true,
                ["wild_mode"] = "random_unrestricted",
                ["wild_bst_tolerance"] = 50,
                ["wild_level_modifier"] = 10,
                ["wild_min_catch_rate"] = 30,
                ["trainers_regular_mode"] = "random_unrestricted",
                ["trainers_gym_mode"] = "random_unrestricted",
                ["trainers_boss_mode"] = "random_unrestricted"
            }
        };
    }

    public string GetPresetJson(string name)
    {
        if (_presets.TryGetValue(name, out var preset))
        {
            return JsonSerializer.Serialize(preset);
        }
        return JsonSerializer.Serialize(_presets["Dualocke"]);
    }
}
