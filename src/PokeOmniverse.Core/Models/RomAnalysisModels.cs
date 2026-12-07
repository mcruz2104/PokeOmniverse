using System.Text.Json.Serialization;

namespace PokeOmniverse.Core.Models;

public class RomAnalysisResult
{
    [JsonPropertyName("game_name")]
    public string GameName { get; set; } = string.Empty;

    [JsonPropertyName("game_code")]
    public string GameCode { get; set; } = string.Empty;

    public string RomPath { get; set; } = string.Empty;

    [JsonPropertyName("routes")]
    public List<RomRoute> Routes { get; set; } = new();

    [JsonPropertyName("trainers")]
    public RomTrainersData Trainers { get; set; } = new();

    [JsonPropertyName("pokedex")]
    public List<RomPokemon> Pokedex { get; set; } = new();

    [JsonPropertyName("shops")]
    public List<RomShop> Shops { get; set; } = new();

    [JsonPropertyName("items")]
    public List<RomItemPrice> Items { get; set; } = new();

    [JsonPropertyName("tm_moves")]
    public List<int> TmMoves { get; set; } = new();

    [JsonPropertyName("hm_moves")]
    public List<int> HmMoves { get; set; } = new();

    [JsonPropertyName("field_items")]
    public List<RomFieldItem> FieldItems { get; set; } = new();

    [JsonPropertyName("field_tms")]
    public List<RomFieldTm> FieldTms { get; set; } = new();

    [JsonPropertyName("statics")]
    public List<RomStaticPokemon> Statics { get; set; } = new();

    /// <summary>Objetos de suelo con la zona donde están, leídos de la ROM (vacío si la generación no está soportada).</summary>
    [JsonPropertyName("item_locations")]
    public List<RomLocatedItem> ItemLocations { get; set; } = new();

    public int TotalRoutes => Routes.Count;
    public int TotalTrainers => Trainers.Gym.Count + Trainers.Boss.Count + Trainers.Regular.Count;
    public int TotalPokemon => Pokedex.Count;
    public int TotalShops => Shops.Count;
    public int TotalItems => Items.Count;
    public int TotalFieldItems => FieldItems.Count;
    public int TotalFieldTms => FieldTms.Count;
    public int TotalStatics => Statics.Count;
}

/// <summary>Un objeto de suelo con su ubicación en el mapa, tal como lo localiza PokeOmniItemLocator.</summary>
public class RomLocatedItem
{
    [JsonPropertyName("field_index")]
    public int FieldIndex { get; set; }

    [JsonPropertyName("item_id")]
    public int ItemId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("hidden")]
    public bool Hidden { get; set; }

    [JsonPropertyName("tm")]
    public bool Tm { get; set; }

    [JsonPropertyName("berry_pile")]
    public bool BerryPile { get; set; }

    /// <summary>Entrada de relleno que el juego no coloca en ningún mapa (no se muestra).</summary>
    [JsonPropertyName("unused")]
    public bool Unused { get; set; }

    /// <summary>Índice para setRegularFieldItems (-1 si no es un objeto normal).</summary>
    [JsonPropertyName("regular_slot")]
    public int RegularSlot { get; set; } = -1;

    /// <summary>Índice para setFieldTMs (-1 si no es una MT).</summary>
    [JsonPropertyName("tm_slot")]
    public int TmSlot { get; set; } = -1;

    /// <summary>Nombres de zona tal y como los usa PokeRandoZX (los mismos que en las rutas).</summary>
    [JsonPropertyName("locations")]
    public List<string> Locations { get; set; } = new();

    /// <summary>Nombres de zona en español leídos de la ROM (solo 3DS).</summary>
    [JsonPropertyName("local_locations")]
    public List<string> LocalLocations { get; set; } = new();
}

public class RomRoute
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    public string OriginalName { get; set; } = string.Empty;

    [JsonPropertyName("zones")]
    public List<RomZone> Zones { get; set; } = new();

    [JsonPropertyName("items")]
    public List<RomRouteItem> Items { get; set; } = new();

    public int TotalEncounters => Zones.Sum(z => z.Slots.Count);
    public int TotalItems => Items.Count;
    public string Subtitle => Items.Count > 0 
        ? $"{Zones.Count} sub-zonas • {TotalEncounters} encuentros • {TotalItems} objetos"
        : $"{Zones.Count} sub-zonas • {TotalEncounters} encuentros";
}

public class RomZone
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("icon")]
    public string Icon { get; set; } = "trees";

    [JsonPropertyName("slots")]
    public List<RomEncounterSlot> Slots { get; set; } = new();
}

public class RomEncounterSlot
{
    [JsonPropertyName("id")]
    public int SpeciesId { get; set; }

    [JsonPropertyName("name")]
    public string SpeciesName { get; set; } = string.Empty;

    [JsonPropertyName("min_lvl")]
    public int MinLevel { get; set; }

    [JsonPropertyName("max_lvl")]
    public int MaxLevel { get; set; }

    [JsonPropertyName("rate")]
    public int Rate { get; set; }

    public string LevelDisplay => MinLevel == MaxLevel ? $"Nv. {MinLevel}" : $"Nv. {MinLevel} - {MaxLevel}";
    public string RateDisplay => $"{Rate}%";
    public string SpeciesDisplay => $"#{SpeciesId:D3} {SpeciesName}";
    public string SpriteUrl => Services.SpriteCacheService.GetPokemonSpriteUrl(SpeciesId);
}

public class RomTrainersData
{
    [JsonPropertyName("gym")]
    public List<RomTrainer> Gym { get; set; } = new();

    [JsonPropertyName("boss")]
    public List<RomTrainer> Boss { get; set; } = new();

    [JsonPropertyName("regular")]
    public List<RomTrainer> Regular { get; set; } = new();

    public List<RomTrainer> GetAll() => Gym.Concat(Boss).Concat(Regular).ToList();
}

public class RomTrainer
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    public string OriginalName { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("trainer_class")]
    public string TrainerClass { get; set; } = string.Empty;

    [JsonPropertyName("trainer_class_id")]
    public int TrainerClassId { get; set; }

    [JsonPropertyName("badge")]
    public string Badge { get; set; } = string.Empty;

    [JsonPropertyName("location")]
    public string Location { get; set; } = string.Empty;

    [JsonPropertyName("team")]
    public List<RomTrainerPokemon> Team { get; set; } = new();

    public string Category { get; set; } = "regular";
    public int TeamSize => Team.Count;
    public string TeamSummary => Team.Count > 0 
        ? $"{Team.Count} Pokémon • Nv. {Team.Min(p => p.Level)} - {Team.Max(p => p.Level)}"
        : "Sin Pokémon";
}

public class RomTrainerPokemon
{
    [JsonPropertyName("id")]
    public int SpeciesId { get; set; }

    [JsonPropertyName("name")]
    public string SpeciesName { get; set; } = string.Empty;

    [JsonPropertyName("level")]
    public int Level { get; set; }

    [JsonPropertyName("held_item")]
    public string HeldItem { get; set; } = "Ninguno";

    [JsonPropertyName("held_item_id")]
    public int HeldItemId { get; set; }

    [JsonPropertyName("ability")]
    public string Ability { get; set; } = "Habilidad Estándar";

    [JsonPropertyName("ability_id")]
    public int AbilityId { get; set; }

    [JsonPropertyName("ability_slot")]
    public int AbilitySlot { get; set; }

    [JsonPropertyName("nature")]
    public string Nature { get; set; } = "Aleatoria";

    [JsonPropertyName("nature_id")]
    public int NatureId { get; set; } = -1;

    [JsonPropertyName("is_nature_random")]
    public bool IsNatureRandom { get; set; } = true;

    [JsonPropertyName("ivs")]
    public int Ivs { get; set; } = 31;

    [JsonPropertyName("hp")]
    public int BaseHp { get; set; }

    [JsonPropertyName("atk")]
    public int BaseAtk { get; set; }

    [JsonPropertyName("def")]
    public int BaseDef { get; set; }

    [JsonPropertyName("spa")]
    public int BaseSpA { get; set; }

    [JsonPropertyName("spd")]
    public int BaseSpD { get; set; }

    [JsonPropertyName("spe")]
    public int BaseSpe { get; set; }

    [JsonPropertyName("bst")]
    public int Bst { get; set; }

    [JsonPropertyName("moves")]
    public List<int> MoveIds { get; set; } = new();

    [JsonIgnore]
    public List<string> Moves { get; set; } = new();

    public string LevelDisplay => $"Nv. {Level}";
    public string SpeciesDisplay => $"#{SpeciesId:D3} {SpeciesName}";
    public string MovesDisplay => Moves.Count > 0 ? string.Join(" • ", Moves) : "Placaje";
    public string SpriteUrl => Services.SpriteCacheService.GetPokemonSpriteUrl(SpeciesId);
    public string HeldItemDisplay => string.IsNullOrWhiteSpace(HeldItem) || HeldItem.Equals("none", StringComparison.OrdinalIgnoreCase) ? "Ninguno" : HeldItem;
    public bool HasHeldItem => !string.IsNullOrWhiteSpace(HeldItem) && !HeldItem.Equals("none", StringComparison.OrdinalIgnoreCase) && !HeldItem.Equals("Ninguno", StringComparison.OrdinalIgnoreCase);

    public bool HasStats => Bst > 0;
    public string BstDisplay => Bst > 0 ? $"BST: {Bst}" : string.Empty;

    public int CombatHp => BaseHp <= 1 ? 1 : (int)Math.Floor(((2.0 * BaseHp + Ivs) * Level) / 100.0) + Level + 10;
    public int CombatAtk => (int)Math.Floor(((2.0 * BaseAtk + Ivs) * Level) / 100.0) + 5;
    public int CombatDef => (int)Math.Floor(((2.0 * BaseDef + Ivs) * Level) / 100.0) + 5;
    public int CombatSpA => (int)Math.Floor(((2.0 * BaseSpA + Ivs) * Level) / 100.0) + 5;
    public int CombatSpD => (int)Math.Floor(((2.0 * BaseSpD + Ivs) * Level) / 100.0) + 5;
    public int CombatSpe => (int)Math.Floor(((2.0 * BaseSpe + Ivs) * Level) / 100.0) + 5;

    public string NatureDisplay => (IsNatureRandom || NatureId < 0) ? "Aleatoria" : Nature;
}

public class RomPokemon
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("type1")]
    public string Type1 { get; set; } = "Normal";

    [JsonPropertyName("type2")]
    public string Type2 { get; set; } = "None";

    [JsonPropertyName("stats")]
    public PokemonStats Stats { get; set; } = new();

    [JsonPropertyName("ability1_id")]
    public int Ability1Id { get; set; }
    public string Ability1 { get; set; } = string.Empty;

    [JsonPropertyName("ability2_id")]
    public int Ability2Id { get; set; }
    public string Ability2 { get; set; } = string.Empty;

    [JsonPropertyName("ability_hidden_id")]
    public int AbilityHiddenId { get; set; }
    public string AbilityHidden { get; set; } = string.Empty;

    [JsonPropertyName("catch_rate")]
    public int CatchRate { get; set; }

    [JsonPropertyName("base_exp")]
    public int BaseExp { get; set; }

    [JsonPropertyName("gender_ratio")]
    public int GenderRatio { get; set; }

    [JsonPropertyName("growth_rate")]
    public string GrowthRate { get; set; } = "Medium Fast";

    [JsonPropertyName("evolutions")]
    public List<RomEvolution> Evolutions { get; set; } = new();

    [JsonPropertyName("learnset")]
    public List<RomLearnsetMove> Learnset { get; set; } = new();

    [JsonIgnore]
    public bool IsEdited { get; set; }

    public string FormattedId => $"#{Id:D3}";
    public string SpriteUrl => Services.SpriteCacheService.GetPokemonSpriteUrl(Id);
    public string ArtworkUrl => Services.SpriteCacheService.GetPokemonArtworkUrl(Id);
    public string Type1Es { get; set; } = "Normal";
    public string Type2Es { get; set; } = "";
    public string Type1Color { get; set; } = "#9FA19F";
    public string Type2Color { get; set; } = "#334155";
    public bool HasType2 => !string.IsNullOrEmpty(Type2Es) && Type2Es != "None" && Type2Es != "Ninguno" && Type2Es != Type1Es;
    public string TypesDisplay => HasType2 ? $"{Type1Es} / {Type2Es}" : Type1Es;
    public string DisplayName => $"{FormattedId} {Name}";
    public string Type1ColorBrush => Type1Color;
    public string Type2ColorBrush => Type2Color;
    public string HasType2Visibility => HasType2 ? "Visible" : "Collapsed";
    public string AbilitiesDisplay
    {
        get
        {
            var abs = new List<string>();
            if (!string.IsNullOrEmpty(Ability1)) abs.Add(Ability1);
            if (!string.IsNullOrEmpty(Ability2) && Ability2 != Ability1) abs.Add(Ability2);
            if (!string.IsNullOrEmpty(AbilityHidden) && AbilityHidden != Ability1 && AbilityHidden != Ability2) abs.Add($"(Oc) {AbilityHidden}");
            return abs.Count > 0 ? string.Join(", ", abs) : "Estándar";
        }
    }

    public RomPokemon Clone()
    {
        return new RomPokemon
        {
            Id = Id,
            Name = Name,
            Type1 = Type1,
            Type2 = Type2,
            Stats = new PokemonStats
            {
                Hp = Stats.Hp,
                Atk = Stats.Atk,
                Def = Stats.Def,
                Spe = Stats.Spe,
                SpA = Stats.SpA,
                SpD = Stats.SpD,
                Bst = Stats.Bst
            },
            Ability1Id = Ability1Id,
            Ability1 = Ability1,
            Ability2Id = Ability2Id,
            Ability2 = Ability2,
            AbilityHiddenId = AbilityHiddenId,
            AbilityHidden = AbilityHidden,
            CatchRate = CatchRate,
            BaseExp = BaseExp,
            GenderRatio = GenderRatio,
            GrowthRate = GrowthRate,
            Evolutions = Evolutions.Select(e => new RomEvolution
            {
                ToId = e.ToId,
                ToName = e.ToName,
                Level = e.Level,
                Method = e.Method
            }).ToList(),
            Learnset = Learnset.Select(m => m.Clone()).ToList(),
            Type1Es = Type1Es,
            Type2Es = Type2Es,
            Type1Color = Type1Color,
            Type2Color = Type2Color,
            IsEdited = IsEdited
        };
    }
}

public class PokemonStats
{
    private int _bst;

    [JsonPropertyName("hp")]
    public int Hp { get; set; }

    [JsonPropertyName("atk")]
    public int Atk { get; set; }

    [JsonPropertyName("def")]
    public int Def { get; set; }

    [JsonPropertyName("spe")]
    public int Spe { get; set; }

    [JsonPropertyName("spa")]
    public int SpA { get; set; }

    [JsonPropertyName("spd")]
    public int SpD { get; set; }

    [JsonPropertyName("bst")]
    public int Bst
    {
        get => _bst > 0 ? _bst : (Hp + Atk + Def + Spe + SpA + SpD);
        set => _bst = value;
    }
}

public class RomEvolution
{
    [JsonPropertyName("to_id")]
    public int ToId { get; set; }

    [JsonPropertyName("to_name")]
    public string ToName { get; set; } = string.Empty;

    [JsonPropertyName("level")]
    public int Level { get; set; }

    [JsonPropertyName("method")]
    public string Method { get; set; } = "Level";

    public string Description => Level > 0 ? $"Nivel {Level}" : Method;
}

public class RomLearnsetMove
{
    [JsonPropertyName("level")]
    public int Level { get; set; }

    [JsonPropertyName("move_id")]
    public int MoveId { get; set; }

    public string MoveName { get; set; } = string.Empty;
    public string LevelDisplay => Level == 0 ? "Evolución" : (Level == 1 ? "Inicio" : $"Nv. {Level}");

    public RomLearnsetMove Clone() => new RomLearnsetMove
    {
        Level = Level,
        MoveId = MoveId,
        MoveName = MoveName
    };
}

public class RomPokemonEditPatch
{
    [JsonPropertyName("species_id")]
    public int SpeciesId { get; set; }

    [JsonPropertyName("ability1")]
    public int Ability1 { get; set; } = -1;

    [JsonPropertyName("ability2")]
    public int Ability2 { get; set; } = -1;

    [JsonPropertyName("ability_hidden")]
    public int AbilityHidden { get; set; } = -1;

    [JsonPropertyName("learnset")]
    public List<RomLearnsetMovePatch>? Learnset { get; set; }
}

public class RomLearnsetMovePatch
{
    [JsonPropertyName("level")]
    public int Level { get; set; }

    [JsonPropertyName("move_id")]
    public int MoveId { get; set; }
}

public class RomShop
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("is_main_game")]
    public bool IsMainGame { get; set; } = true;

    [JsonPropertyName("items")]
    public List<RomShopItem> Items { get; set; } = new();

    [JsonPropertyName("max_items")]
    public int MaxItems { get; set; }

    public int ItemCount => Items.Count;
    public string DisplayTitle => string.IsNullOrWhiteSpace(Name) ? $"Tienda #{Id}" : Name;
    public string Subtitle => MaxItems > 0 ? $"{Items.Count} / {MaxItems} objetos a la venta" : $"{Items.Count} objetos a la venta";
    public bool IsEdited { get; set; }

    public RomShop Clone()
    {
        return new RomShop
        {
            Id = Id,
            Name = Name,
            IsMainGame = IsMainGame,
            MaxItems = MaxItems,
            IsEdited = IsEdited,
            Items = Items.Select(i => i.Clone()).ToList()
        };
    }
}

public class RomShopItem
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("price")]
    public int Price { get; set; }

    public int SellPrice => Price / 2;
    public string DisplayPrice => $"{Price:N0} ₽";
    public string DisplaySellPrice => $"{SellPrice:N0} ₽";
    public string DisplayName => $"#{Id:D3} {Name}";
    public string SpriteUrl => Services.SpriteCacheService.GetItemSpriteUrl(Id, Name);

    public RomShopItem Clone()
    {
        return new RomShopItem
        {
            Id = Id,
            Name = Name,
            Price = Price
        };
    }
}

public class RomItemPrice
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("buy_price")]
    public int BuyPrice { get; set; }

    [JsonPropertyName("sell_price")]
    public int SellPrice { get; set; }

    public int OriginalBuyPrice { get; set; }
    public bool IsModified => BuyPrice != OriginalBuyPrice;
    public string DisplayBuyPrice => $"{BuyPrice:N0} ₽";
    public string DisplaySellPrice => $"{SellPrice:N0} ₽";
    public string DisplayName => $"#{Id:D3} {Name}";
    public string SpriteUrl => Services.SpriteCacheService.GetItemSpriteUrl(Id, Name);

    public RomItemPrice Clone()
    {
        return new RomItemPrice
        {
            Id = Id,
            Name = Name,
            BuyPrice = BuyPrice,
            SellPrice = SellPrice,
            OriginalBuyPrice = OriginalBuyPrice
        };
    }
}

public class RomShopPatch
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("items")]
    public List<int> Items { get; set; } = new();
}

public class RomItemPricePatch
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("buy_price")]
    public int BuyPrice { get; set; }
}

public class RomShopSavePayload
{
    [JsonPropertyName("shops")]
    public List<RomShopPatch> Shops { get; set; } = new();

    [JsonPropertyName("prices")]
    public List<RomItemPricePatch> Prices { get; set; } = new();

    [JsonPropertyName("apply_balanced_prices")]
    public bool ApplyBalancedPrices { get; set; } = false;
}

public class RomFieldItem
{
    [JsonPropertyName("slot_id")]
    public int SlotId { get; set; }

    [JsonPropertyName("item_id")]
    public int ItemId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("is_tm")]
    public bool IsTm { get; set; }

    [JsonPropertyName("is_hidden")]
    public bool IsHidden { get; set; }

    [JsonPropertyName("price")]
    public int Price { get; set; }

    public string OriginalName { get; set; } = string.Empty;
    public string DisplayName => $"#{SlotId:D3} {Name}";
    public string SpriteUrl => Services.SpriteCacheService.GetItemSpriteUrl(ItemId, !string.IsNullOrEmpty(OriginalName) ? OriginalName : Name);
    public string CategoryDisplay => IsTm ? "MT de Campo" : (IsHidden ? "Objeto Oculto (Zahorí)" : "Objeto Visible (Suelo)");
}

public class RomFieldTm
{
    [JsonPropertyName("slot_id")]
    public int SlotId { get; set; }

    [JsonPropertyName("tm_item_id")]
    public int TmItemId { get; set; }

    [JsonPropertyName("tm_number")]
    public int TmNumber { get; set; }

    [JsonPropertyName("move_id")]
    public int MoveId { get; set; }

    [JsonPropertyName("move_name")]
    public string MoveName { get; set; } = string.Empty;

    [JsonPropertyName("display_name")]
    public string DisplayName { get; set; } = string.Empty;

    public string FormattedTitle => !string.IsNullOrEmpty(DisplayName) ? DisplayName : $"MT{TmNumber:D2}";
    public string SpriteUrl => Services.SpriteCacheService.GetItemSpriteUrl(TmItemId, "TM");
}



