using System.Text.Json.Serialization;

namespace Blackwake.Game;

public enum CannonKind { Roundshot, Heavy, Scatter, Fire, Rapid }
public enum UpgradeKind { Hull, Rigging, Sails, CrowsNest }

public sealed record CannonSpec(string Name, string Description, int Cost, float Damage, float Reload, float Speed);
public sealed record UpgradeSpec(string Name, string Description, int Cost);

public sealed class CampaignSave
{
    public Guid RunId { get; set; } = Guid.NewGuid();
    public int Seed { get; set; } = Random.Shared.Next();
    public int Day { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Moves { get; set; }
    public int SailedToday { get; set; }
    public int Gold { get; set; } = 99;
    public int Position { get; set; } = -1;
    public int ShipHeading { get; set; }
    public int BaseCamp { get; set; } = -1;
    public Dictionary<int, int> BossPositions { get; set; } = [];
    public int? IncomingAttack { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LastDefeatDay { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CannonKind?[]? Layout { get; set; }
    public Loadout? Loadout { get; set; }
    public int[] Stock { get; set; } = [2, 0, 0, 0, 0];
    public int[] Upgrades { get; set; } = [0, 0, 0, 0];
    public HashSet<int> Revealed { get; set; } = [];
    public HashSet<int> Cleared { get; set; } = [];
    public HashSet<int> SecuredRegions { get; set; } = [];
    public int CompletionPercentage { get; set; }
    public int? VictoryDay { get; set; }
    public LeaderboardScore? VictoryScore { get; set; }
    public List<WorthPoint> WorthHistory { get; set; } = [];
    public bool VictorySeen { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MermaidInvestigated { get; set; }
    public HashSet<int> InvestigatedMysteries { get; set; } = [];
    public Dictionary<int, int> RevoltWarnings { get; set; } = [];
    public Encounter? MysteryAmbush { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AutoEndDay { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TaxRate { get; set; }
    public int UniversalTaxRate { get; set; } = IslandTaxes.DefaultRate;
    public Dictionary<int, IslandLedger> IslandLedgers { get; set; } = [];
    public Dictionary<int, Encounter>? SailingShips { get; set; }
    public PirateCard? MercyOffer { get; set; }
    public BattleReport? Report { get; set; }
}

[JsonSerializable(typeof(CampaignSave))]
[JsonSerializable(typeof(LeaderboardEntry[]))]
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
internal partial class SaveJson : JsonSerializerContext;

public sealed record BattleReport(string Title, string Detail);

public sealed partial class Campaign
{
    public const int MaxUpgrade = 6;
    public const int MaxShipNameLength = 32;
    public static readonly CannonSpec[] Cannons =
    [
        new("Roundshot", "Balanced damage and reload", 43, 11, 1.12f, 310),
        new("Heavy bomb", "Slow, hard-hitting shot", 108, 25, 1.9f, 228),
        new("Grapeshot", "Three pellets in a spread", 82, 5, 1.25f, 330),
        new("Fire cannon", "Ignites the hull on impact", 125, 13, 1.42f, 285),
        new("Rapid-fire cannon", "Fast reload and light shot", 92, 4.7f, .55f, 365)
    ];
    public static readonly UpgradeSpec[] Improvements =
    [
        new("Reinforced hull", "+18% hull at levels 1–3, then +10% per level", 78),
        new("Improved rigging", "+12% speed at levels 1–3, then +5% per level", 66),
        new("Sails", "+10% of base daily moves per level", 90),
        new("Crow’s Nest", "+1 tile of scouting range per level", 75)
    ];

    public Campaign(CampaignSave? save = null)
    {
        Save = save ?? new();
        Chart = new(Save.Seed);
        if (Save.Position < 0)
        {
            Save.Position = Save.BaseCamp = Chart.Home;
            Save.Cleared.Add(Chart.Home);
        }
        Save.Loadout ??= MigrateLoadout();
        if (Save.Stock.Length < Cannons.Length)
        {
            var stock = Save.Stock;
            Array.Resize(ref stock, Cannons.Length);
            Save.Stock = stock;
        }
        if (Save.Upgrades.Length < Improvements.Length)
        {
            var upgrades = Save.Upgrades;
            Array.Resize(ref upgrades, Improvements.Length);
            Save.Upgrades = upgrades;
        }
        InitializeFleet();
        RemoveRetiredPorts();
        if (Save.IncomingAttack.HasValue && BattleRestriction(BattleTarget) is not null) Save.IncomingAttack = null;
        MigrateTaxRates();
        for (var region = 0; region < SeaChart.Regions.Length; region++)
            RecordSecuredRegion(region);
        UpdateCampaignProgress();
        RecordWorth();
        if (Save.Revealed.Count == 0) Reveal();
    }

    public CampaignSave Save { get; }
    public SeaChart Chart { get; }
    public SeaTile Here => TileAt(Save.Position);
    public Loadout Loadout => Save.Loadout!;
    public PirateCard GetPirate(int id)
    {
        if (Loadout.MercyRecruits.Find(card => card.Id == id) is { } elite) return elite;
        var card = Shipyard.GetPirate(id);
        return Loadout.HiredCrewRatings.TryGetValue(id, out var rating) ? Shipyard.WithRating(card, rating) : card;
    }
    public ShipSpec Ship => Shipyard.GetShip(Loadout.Ship);
    public string ShipName(ShipKind kind) => Loadout.ShipNames.GetValueOrDefault(kind) ?? Shipyard.GetShip(kind).Name;

    public bool RenameShip(string name)
    {
        name = name.Trim();
        if (!CanOutfit || name.Length is 0 or > MaxShipNameLength || name.Any(char.IsControl)) return false;
        if (name == Ship.Name) Loadout.ShipNames.Remove(Ship.Kind);
        else Loadout.ShipNames[Ship.Kind] = name;
        return true;
    }

    public bool AtBasecamp => IsBasecamp(Chart.Tiles[Save.Position]);
    public bool CanOutfit => !Save.IncomingAttack.HasValue;
    public BasecampMarket? Market => AtBasecamp ? Shipyard.GetMarket(Here) : null;
    public IEnumerable<PirateCard> AvailableRecruits => Market is { } market
        ? Shipyard.ScaleRecruits(market.Recruits, PortsOwned).Where(card => !Loadout.Crew.Contains(card.Id))
        : [];
    public bool IsThreat(SeaTile tile) =>
        tile.Encounter.Kind is EncounterKind.Merchant or EncounterKind.Pirate or EncounterKind.Overlord ||
        tile.Encounter.Kind == EncounterKind.Fort && !IsOwnedIsland(tile.Id);
    public SeaTile BattleTarget => Save.IncomingAttack is { } id ? TileAt(id) : Here;
    public string? BattleRestriction(SeaTile target) =>
        target.Encounter.Kind == EncounterKind.Overlord && RequiresGalleon(target.Region) && Ship.Kind != ShipKind.Galleon
            ? "You need a galleon to challenge Blackbeard." : null;

    internal static bool RequiresGalleon(int region) => SeaChart.Regions[region].PortraitSlug == "blackbeard";
    public bool HasActiveOverlord(int region) => region != 0 && !Save.Cleared.Contains(Chart.Bosses[region]);
    public ZoneControl ControlOf(int region) => (IsOwnedIsland(Chart.Capitals[region]), HasActiveOverlord(region)) switch
    {
        (true, true) => ZoneControl.Shared,
        (true, false) => ZoneControl.Claimed,
        (false, true) => ZoneControl.Overlord,
        _ => ZoneControl.Unclaimed
    };
    public bool IsCharted(int id) => Save.Revealed.Contains(id) || ControlOf(Chart.Tiles[id].Region) == ZoneControl.Claimed;
    public int Hull => (int)Math.Round(Ship.Hull * UpgradeScale(UpgradeKind.Hull, .18, .10));
    private double SpeedScale => UpgradeScale(UpgradeKind.Rigging, .12, .05);
    private double UpgradeScale(UpgradeKind kind, double early, double advanced) =>
        1 + Math.Min(3, Level(kind)) * early + Math.Max(0, Level(kind) - 3) * advanced;
    public int Speed => (int)Math.Round(Ship.Speed * SpeedScale);
    public int DailyMoves => (int)Math.Round(Ship.Moves * (SpeedScale + .10 * Level(UpgradeKind.Sails)),
        MidpointRounding.AwayFromZero);
    public int ScoutingRange => 4 + Level(UpgradeKind.CrowsNest);
    public int MovesLeft => Math.Max(0, DailyMoves - Save.SailedToday);
    public bool ShouldAutoEndDay(bool deferLocalMystery = false) =>
        Save.AutoEndDay && MovesLeft == 0 && !Save.IncomingAttack.HasValue && Save.MercyOffer is null &&
        !VictoryPending && !IsThreat(Here) && (deferLocalMystery || NearbyMystery is null) &&
        !Save.RevoltWarnings.Any(warning => IsOwnedIsland(warning.Key) && GetTaxRate(warning.Key) > warning.Value);
    public int Level(UpgradeKind upgrade) => Save.Upgrades[(int)upgrade];
    public int Available(CannonKind cannon) => Save.Stock[(int)cannon] - Loadout.Mounts.Count(mount => mount.Cannon == cannon);
    public int AvailableBarricades => Loadout.Barricades - Loadout.Mounts.Count(mount => mount.Barricade);
    public int MannedCannons => Loadout.Mounts.Count(mount => mount.GunnerId.HasValue);
    public bool HasMannedCannon => MannedCannons > 0;
    public DeckMount? MountAt(DeckPosition position) => Loadout.Mounts.Find(mount => mount.Position == position);

    public bool SailStep(int destination)
    {
        if (MovesLeft == 0 || Save.IncomingAttack.HasValue ||
            !Chart.Neighbors(Save.Position).Contains(destination)) return false;
        var from = Chart.Tiles[Save.Position];
        var to = Chart.Tiles[destination];
        Save.ShipHeading = (int)Math.Round(Math.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI);
        Save.Position = destination;
        Save.SailedToday++;
        Save.Report = null;
        Reveal();
        if (AtBasecamp) Save.BaseCamp = destination;
        ReactToPlayer();
        return true;
    }

    public int NextDay()
    {
        if (Save.IncomingAttack.HasValue) return 0;
        Save.Day++;
        Save.SailedToday = 0;
        var underway = Ships.OrderBy(ship => ship.Key).ToArray();
        var income = CollectTaxes();
        UpdateCampaignProgress();
        if (Save.Report is { Title: IslandTaxes.RevoltTitle } revolt)
            RecordWorth(WorthEvent.Revolt, revolt.Detail);
        else
            RecordWorth(WorthEvent.Daily, income > 0 ? $"Taxes collected · +{income:N0} Doubloons" : null);
        AdvanceFleet(underway);
        return income;
    }

    public bool Buy(CannonKind cannon)
    {
        if (!PayAtBasecamp(CannonCost(cannon))) return false;
        Save.Stock[(int)cannon]++;
        return true;
    }

    public bool BuyBarricade()
    {
        if (!PayAtBasecamp(BarricadeCost)) return false;
        Loadout.Barricades++;
        return true;
    }

    public bool Fit(DeckPosition position, CannonKind? cannon, bool barricade = false)
    {
        if (!CanOutfit || !Ship.Contains(position)) return false;
        var current = MountAt(position);
        if (barricade && current?.Barricade != true && AvailableBarricades <= 0 ||
            cannon is { } kind && current?.Cannon != kind && Available(kind) <= 0) return false;
        if (current is not null) Loadout.Mounts.Remove(current);
        if (barricade) Loadout.Mounts.Add(new(position, null, true));
        else if (cannon.HasValue) Loadout.Mounts.Add(new(position, cannon, GunnerId: current?.GunnerId));
        return true;
    }

    public bool MoveMount(DeckPosition source, DeckPosition destination)
    {
        if (!CanOutfit || source == destination || !Ship.Contains(source) || !Ship.Contains(destination)) return false;
        var mounts = Loadout.Mounts;
        var sourceIndex = mounts.FindIndex(mount => mount.Position == source);
        if (sourceIndex < 0) return false;
        var targetIndex = mounts.FindIndex(mount => mount.Position == destination);
        mounts[sourceIndex] = mounts[sourceIndex] with { Position = destination };
        if (targetIndex >= 0) mounts[targetIndex] = mounts[targetIndex] with { Position = source };
        return true;
    }

    public bool Assign(DeckPosition position, int? pirate)
    {
        if (!CanOutfit || MountAt(position) is not { Cannon: not null } mount ||
            pirate is { } id && !Loadout.Crew.Contains(id)) return false;
        for (var index = 0; index < Loadout.Mounts.Count; index++)
        {
            var item = Loadout.Mounts[index];
            if (item == mount) Loadout.Mounts[index] = item with { GunnerId = pirate };
            else if (pirate.HasValue && item.GunnerId == pirate) Loadout.Mounts[index] = item with { GunnerId = null };
        }
        return true;
    }

    public void UnassignAll()
    {
        if (!CanOutfit) return;
        for (var index = 0; index < Loadout.Mounts.Count; index++)
        {
            var mount = Loadout.Mounts[index];
            if (mount.GunnerId.HasValue) Loadout.Mounts[index] = mount with { GunnerId = null };
        }
    }

    public void ClearLayout()
    {
        if (CanOutfit) Loadout.Mounts.Clear();
    }

    public bool Hire(int pirate, int? replacement = null)
    {
        var recruit = AvailableRecruits.FirstOrDefault(card => card.Id == pirate);
        if (recruit is null || !CanAddCrew(replacement) ||
            !PayAtBasecamp(HireCost(recruit))) return false;
        if (replacement is { } id) RemoveCrew(id);
        Loadout.Crew.Add(pirate);
        Loadout.HiredCrewRatings[pirate] = recruit.Overall;
        return true;
    }

    public bool Commission(ShipKind ship, IReadOnlyCollection<int>? releasedCrew = null) =>
        Market?.Ship == ship && !Loadout.Fleet.Contains(ship) && ChangeShip(ship, releasedCrew, purchase: true);

    public bool SwitchShip(ShipKind ship, IReadOnlyCollection<int>? releasedCrew = null) =>
        Loadout.Fleet.Contains(ship) && ChangeShip(ship, releasedCrew, purchase: false);

    public int CrewToRelease(ShipKind ship) => Math.Max(0, Loadout.Crew.Count - Shipyard.GetShip(ship).CrewCapacity);

    private bool ChangeShip(ShipKind ship, IReadOnlyCollection<int>? releasedCrew, bool purchase)
    {
        if (!AtBasecamp || ship == Loadout.Ship || (releasedCrew?.Count ?? 0) != CrewToRelease(ship)) return false;
        if (releasedCrew is not null && (releasedCrew.Distinct().Count() != releasedCrew.Count ||
            releasedCrew.Any(id => !Loadout.Crew.Contains(id)))) return false;
        var spec = Shipyard.GetShip(ship);
        if (purchase && !PayAtBasecamp(spec.Cost)) return false;
        if (releasedCrew is not null)
            foreach (var id in releasedCrew) RemoveCrew(id);
        if (purchase) Loadout.Fleet.Add(ship);
        Loadout.Ship = ship;
        Loadout.Mounts.RemoveAll(mount => !spec.Contains(mount.Position));
        return true;
    }

    public bool Upgrade(UpgradeKind upgrade)
    {
        if (Level(upgrade) >= MaxUpgrade || !PayAtBasecamp(UpgradeCost(upgrade))) return false;
        Save.Upgrades[(int)upgrade]++;
        if (upgrade == UpgradeKind.CrowsNest) Reveal();
        return true;
    }

    public void Resolve(Battle battle, Random? recruitmentRandom = null)
    {
        var targetTile = BattleTarget;
        if (battle.Settled || battle.Result == BattleResult.InProgress || battle.Encounter != targetTile.Encounter) return;
        battle.Settled = true;
        Save.IncomingAttack = null;
        var wasAmbush = Save.MysteryAmbush is not null;
        Save.MysteryAmbush = null;

        if (battle.Result == BattleResult.Defeat)
        {
            Save.LastDefeatDay = Save.Day;
            var loss = (Save.Gold + 4) / 5;
            battle.DoubloonsLost = loss;
            // Merchant loot already recovered stays aboard, even if the raid ends in defeat.
            Save.Gold += battle.Loot - loss;
            Save.Position = Save.BaseCamp;
            Reveal();
            Save.Report = new("Driven back to port",
                $"Lost {loss} Doubloons and regrouped {(AtBasecamp ? $"at {Here.Encounter.Name}" : "off Nassau")}."
                + (battle.Loot > 0 ? $" Recovered {battle.Loot} from the merchant." : ""));
            RecordWorth(WorthEvent.Defeat, battle.Retreated
                ? $"Retreated from {targetTile.Encounter.Name} · −{loss:N0} Doubloons"
                : $"Defeated by {targetTile.Encounter.Name} · −{loss:N0} Doubloons");
            return;
        }

        var target = targetTile.Encounter;
        var hadWon = Save.VictoryDay.HasValue;
        Save.Gold += target.Reward + battle.Loot;
        if (IsMobileShip(target.Kind))
        {
            if (!wasAmbush) Ships.Remove(targetTile.Id);
        }
        else if (target.Kind == EncounterKind.Overlord)
        {
            Save.Cleared.Add(Chart.Bosses[targetTile.Region]);
            Save.BossPositions.Remove(targetTile.Region);
        }
        else Save.Cleared.Add(targetTile.Id);
        if (target.Kind is EncounterKind.Fort or EncounterKind.Overlord)
        {
            RecordSecuredRegion(targetTile.Region);
            UpdateCampaignProgress();
        }
        if (target.Kind == EncounterKind.Fort) Save.BaseCamp = targetTile.Id;
        if (Save.MercyOffer is null)
            battle.MercyOffer = Save.MercyOffer = RollMercyOffer(battle, recruitmentRandom ?? Random.Shared);
        Save.Report = target.Kind switch
        {
            EncounterKind.Merchant => new("Raid complete", $"Recovered {battle.Loot} Doubloons from {target.Name}."),
            EncounterKind.Fort when target.RevoltLevel > 0 => new("Port reclaimed", $"+{target.Reward} Doubloons. {target.Name} can pay taxes again tomorrow."),
            EncounterKind.Fort => new("Port captured", $"+{target.Reward} Doubloons. {target.Name} is your new basecamp."),
            EncounterKind.Overlord when ControlOf(targetTile.Region) == ZoneControl.Claimed =>
                new("Region conquered", $"{SeaChart.Regions[targetTile.Region].Name} flies your flag. +{target.Reward} Doubloons."),
            EncounterKind.Overlord =>
                new("Overlord defeated", $"Capture {Chart.Tiles[Chart.Capitals[targetTile.Region]].Encounter.Name} to claim the region. +{target.Reward} Doubloons."),
            _ => new("Rival defeated", $"{target.Name} struck its colors. +{target.Reward} Doubloons.")
        };
        RecordWorth(target.Kind == EncounterKind.Merchant ? WorthEvent.Raid : WorthEvent.Victory,
            $"{Save.Report.Title} · {target.Name} · +{battle.Prize:N0} Doubloons");
        if (!hadWon && Save.VictoryDay.HasValue) RecordWorth(WorthEvent.Victory, "Campaign won · final run score recorded");
    }

    private void Reveal()
    {
        var sight = ScoutingRange;
        var row = Save.Position / SeaChart.Columns;
        var column = Save.Position % SeaChart.Columns;
        for (var y = Math.Max(0, row - sight); y <= Math.Min(SeaChart.Rows - 1, row + sight); y++)
        {
            var width = sight - Math.Abs(row - y);
            for (var x = Math.Max(0, column - width); x <= Math.Min(SeaChart.Columns - 1, column + width); x++)
                Save.Revealed.Add(y * SeaChart.Columns + x);
        }
    }

    private void RecordSecuredRegion(int region)
    {
        if (ControlOf(region) != ZoneControl.Claimed) return;
        Save.SecuredRegions.Add(region);
        EnsurePortPatrol(region);
    }

    private bool PayAtBasecamp(int cost)
    {
        if (!AtBasecamp || Save.Gold < cost) return false;
        Save.Gold -= cost;
        return true;
    }

    private Loadout MigrateLoadout()
    {
        var loadout = new Loadout();
        var legacyLayout = Save.Layout ?? [null, CannonKind.Roundshot, CannonKind.Roundshot, null, null];
        DeckPosition[] positions = [new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(1, 2, 0), new(0, 2, 0)];
        var nextGunner = 0;
        for (var slot = 0; slot < legacyLayout.Length && slot < positions.Length; slot++)
        {
            if (legacyLayout[slot] is not { } cannon) continue;
            int? gunner = nextGunner < loadout.Crew.Count ? loadout.Crew[nextGunner++] : null;
            loadout.Mounts.Add(new(positions[slot], cannon, GunnerId: gunner));
        }

        if (Save.Upgrades.Length >= 4)
        {
            // Retired upgrades are refunded at the original purchase prices.
            for (var level = 0; level < Save.Upgrades[1]; level++) Save.Gold += 65 + 40 * level;
            for (var level = 0; level < Save.Upgrades[2]; level++) Save.Gold += 55 + 40 * level;
            Save.Upgrades = [Save.Upgrades[0], Save.Upgrades[3]];
        }
        if (Save.Moves is { } remaining) Save.SailedToday = Math.Max(0, 7 - remaining);
        Save.Layout = null;
        Save.Moves = null;
        return loadout;
    }
}
