using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

/// <summary>
/// Información "vanilla" (original) de los Pokémon estáticos de cada juego: especie, nivel, categoría y lugar.
/// Los datos están en Resources/vanilla_statics.json (recurso incrustado), indexados por código de juego
/// y por SlotId de PokeRandoZX. Especie y nivel se generaron leyendo cada ROM original con PokeOmniInspector,
/// así que coinciden exactamente con el juego sin randomizar.
/// </summary>
public static class StaticPokemonDatabase
{
	private class StaticTemplate
	{
		public int OriginalSpeciesId { get; set; }

		public string OriginalSpeciesName { get; set; } = string.Empty;

		public int OriginalLevel { get; set; }

		public string Category { get; set; } = "Estático";

		public string Location { get; set; } = string.Empty;
	}

	private const string ResourceName = "PokeOmniverse.Core.Resources.vanilla_statics.json";

	private static readonly Lazy<Dictionary<string, Dictionary<int, StaticTemplate>>> _vanillaStatics = new(LoadVanillaStatics);

	private static Dictionary<string, Dictionary<int, StaticTemplate>> VanillaStatics => _vanillaStatics.Value;

	private static Dictionary<string, Dictionary<int, StaticTemplate>> LoadVanillaStatics()
	{
		var result = new Dictionary<string, Dictionary<int, StaticTemplate>>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
				?? throw new InvalidOperationException($"No se encontró el recurso {ResourceName}");
			var raw = JsonSerializer.Deserialize<Dictionary<string, Dictionary<int, StaticTemplate>>>(stream);
			if (raw != null)
			{
				foreach (var kv in raw) result[kv.Key] = kv.Value;
			}
		}
		catch (Exception ex)
		{
			SystemLogger.Instance.Error("STATICS", $"No se pudo cargar la base de datos de estáticos: {ex.Message}");
		}
		return result;
	}

	/// <summary>Códigos de juego con datos de estáticos (para tests y diagnóstico).</summary>
	public static IReadOnlyCollection<string> KnownGameKeys => VanillaStatics.Keys;

	/// <summary>Número de estáticos conocidos para un código de juego (0 si no hay datos).</summary>
	public static int CountFor(string gameKey) => VanillaStatics.TryGetValue(gameKey, out var d) ? d.Count : 0;

	/// <summary>
	/// Traduce el código de juego que devuelve PokeRandoZX (p. ej. "IRBS", "CTR-P-EKJA") a la clave de datos que le corresponde.
	/// Las versiones gemelas comparten tabla (Negro/Blanco, X/Y, Ultrasol/Ultraluna...). Devuelve null si no hay datos.
	/// </summary>
	public static string? ResolveGameKey(string gameCode)
	{
		if (string.IsNullOrWhiteSpace(gameCode)) return null;
		if (VanillaStatics.ContainsKey(gameCode)) return gameCode;

		string upper = gameCode.ToUpperInvariant();
		// Gen 5 (Teselia). B2W2 va primero porque "BLACK2" también contiene "BLACK".
		if (upper.StartsWith("IRE") || upper.StartsWith("IRD") || upper.Contains("BLACK2") || upper.Contains("WHITE2") || upper.Contains("NEGRO2") || upper.Contains("BLANCO2"))
			return "IRES";
		if (upper.StartsWith("IRA") || upper.StartsWith("IRB") || upper.Contains("WHITE") || upper.Contains("BLACK") || upper.Contains("NEGRO") || upper.Contains("BLANCO"))
			return "IRAS";
		// Gen 4 (Sinnoh / Johto)
		if (upper.StartsWith("ADA") || upper.StartsWith("APA")) return "ADAS";
		if (upper.StartsWith("CPU")) return "CPUS";
		if (upper.StartsWith("IPK") || upper.StartsWith("IPG")) return "IPKS";
		// Gen 6 (3DS): X = EKJA, Y = EK2A, Rubí Omega = ECRA, Zafiro Alfa = ECLA
		if (upper.Contains("EKJA") || upper.Contains("EK2A") || upper.Contains("POKEMON_X") || upper.Contains("POKEMON_Y") || upper == "X" || upper == "Y") return "CTR-P-EK2A";
		if (upper.Contains("ECRA") || upper.Contains("OMEGA")) return "CTR-P-ECRA";
		if (upper.Contains("ECLA") || upper.Contains("ALPHA")) return "CTR-P-ECLA";
		// Gen 7 (3DS): Ultrasol = A2AA, Ultraluna = A2BA (cada uno con su tabla). Sol/Luna (BNDA/BNEA) no tienen datos todavía.
		if (upper.Contains("A2AA")) return "CTR-P-A2AA";
		if (upper.Contains("A2BA")) return "CTR-P-A2BA";
		return null;
	}

	public static void EnhanceStaticsWithVanillaInfo(RomAnalysisResult result)
	{
		if (result == null || result.Statics == null || result.Statics.Count == 0)
		{
			return;
		}
		string text = result.GameCode ?? "";
		string? gameKey = ResolveGameKey(text);
		Dictionary<int, StaticTemplate>? value = null;
		bool flag = gameKey != null && VanillaStatics.TryGetValue(gameKey, out value);
		foreach (RomStaticPokemon @static in result.Statics)
		{
			// Lugar leído de la propia ROM por el inspector (Gen 4 y 5); tiene prioridad sobre la tabla.
			string romLocation = @static.Location;
			@static.InitialRomSpeciesId = @static.CurrentSpeciesId;
			@static.InitialRomLevel = @static.CurrentLevel;
			if (flag && value != null && value.TryGetValue(@static.SlotId, out var value2) && value2 != null)
			{
				@static.OriginalSpeciesId = value2.OriginalSpeciesId;
				@static.OriginalSpeciesName = value2.OriginalSpeciesName;
				@static.OriginalLevel = value2.OriginalLevel;
				@static.Category = value2.Category;
				@static.Location = value2.Location;
			}
			else
			{
				@static.OriginalSpeciesId = @static.CurrentSpeciesId;
				@static.OriginalSpeciesName = $"Estático #{@static.SlotId}";
				@static.OriginalLevel = @static.CurrentLevel;
				if (@static.IsStarter)
				{
					@static.Category = "Inicial";
				}
				else if (@static.CanMegaEvolve)
				{
					@static.Category = "Regalo & Mega";
				}
				else if (@static.CurrentLevel >= 60)
				{
					@static.Category = "Legendarios";
				}
				else
				{
					@static.Category = "Estático";
				}
				@static.Location = $"Desconocido #{@static.SlotId + 1}";
			}

			if (text.ToUpperInvariant().StartsWith("IRD") || text.ToUpperInvariant().Contains("WHITE2") || text.ToUpperInvariant().Contains("BLANCO2"))
			{
				if (@static.SlotId == 6) { @static.OriginalSpeciesId = 644; @static.OriginalSpeciesName = "Zekrom"; }
				else if (@static.SlotId == 7) { @static.OriginalSpeciesId = 643; @static.OriginalSpeciesName = "Reshiram"; }
				else if (@static.SlotId == 11) { @static.OriginalSpeciesId = 381; @static.OriginalSpeciesName = "Latios"; }
				else if (@static.SlotId == 12) { @static.OriginalSpeciesId = 380; @static.OriginalSpeciesName = "Latias"; }
				else if (@static.SlotId == 22) { @static.OriginalSpeciesId = 628; @static.OriginalSpeciesName = "Braviary"; }
				else if (@static.SlotId == 23) { @static.OriginalSpeciesId = 630; @static.OriginalSpeciesName = "Mandibuzz"; }
				else if (@static.SlotId == 30) { @static.OriginalSpeciesId = 147; @static.OriginalSpeciesName = "Dratini"; }
				else if (@static.SlotId == 31) { @static.OriginalSpeciesId = 443; @static.OriginalSpeciesName = "Gible"; }
			}

			if (!string.IsNullOrWhiteSpace(romLocation))
			{
				@static.Location = romLocation;
			}

			int[] fosiles = new int[] { 138, 140, 142, 345, 347, 408, 410, 564, 566, 696, 698 };
			int[] regalos = new int[] { 131, 448, 351, 374, 133, 137, 175, 447, 440, 179, 194, 218, 360, 442, 772, 789, 479 };
			int[] intercambios = new int[] { 83, 95 };
			int[] basuras = new int[] { 568, 569, 354 };

			if (flag && value != null && value.TryGetValue(@static.SlotId, out var templ) && !string.IsNullOrEmpty(templ.Category) && templ.Category != "Estático")
			{
				@static.Category = templ.Category;
			}
			else if (Array.IndexOf(fosiles, @static.OriginalSpeciesId) >= 0)
			{
				@static.Category = "Fósil";
			}
			else if (Array.IndexOf(regalos, @static.OriginalSpeciesId) >= 0 || @static.CanMegaEvolve)
			{
				@static.Category = "Regalo & Mega";
			}
			else if (Array.IndexOf(intercambios, @static.OriginalSpeciesId) >= 0)
			{
				@static.Category = "Intercambio";
			}
			else if (Array.IndexOf(basuras, @static.OriginalSpeciesId) >= 0)
			{
				@static.Category = "Cubos de Basura";
			}
			else if (@static.OriginalLevel >= 60 || @static.OriginalSpeciesId == 150 || @static.OriginalSpeciesId == 493 || @static.OriginalSpeciesId == 384 || @static.OriginalSpeciesId == 386)
			{
				@static.Category = "Legendarios";
			}
			else if (@static.IsStarter)
			{
				@static.Category = "Inicial";
			}
			else
			{
				@static.Category = "Estático";
			}

			if (@static.CurrentSpeciesId > 0)
			{
				@static.CurrentSpeciesName = RomAnalysisService.GetLocalizedSpecies(@static.CurrentSpeciesId, @static.CurrentSpeciesName);
			}
			if (@static.OriginalSpeciesId > 0)
			{
				@static.OriginalSpeciesName = RomAnalysisService.GetLocalizedSpecies(@static.OriginalSpeciesId, @static.OriginalSpeciesName);
			}
		}
	}
}



