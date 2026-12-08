using System.Text.Json.Serialization;

namespace Blackwake.Game;

public sealed class IslandLedger
{
    public int Revolts { get; set; }
    public int? LastPayment { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LastPaymentDay { get; set; }
    public int? TaxRate { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RaiderTileId { get; set; }
}

public static class IslandTaxes
{
    public const int DefaultRate = 9;
    public const int MaximumRate = 30;
    public const string RevoltTitle = "Port revolt";
    public static int DailyEstimate(SeaTile island, int rate) =>
        ((island.Region == 0 ? 52 : 76 + SeaChart.Difficulty(island.Region) * 34) * rate + 50) / 100;
}

public sealed partial class Campaign
{
    public IEnumerable<SeaTile> TaxIslands => Chart.Ports.Where(tile => IsOwnedIsland(tile.Id));

    public bool IsOwnedIsland(int id) =>
        Chart.Tiles[id].Encounter.Kind == EncounterKind.Fort && Save.Cleared.Contains(id);
    public bool IsInRevolt(int id) =>
        !IsOwnedIsland(id) && GetIslandLedger(id) is { Revolts: > 0 };
    public IslandLedger? GetIslandLedger(int id) => Save.IslandLedgers.GetValueOrDefault(id);
    public int? GetLatestDailyPayment(int id) =>
        GetIslandLedger(id) is { } ledger && (ledger.LastPaymentDay ?? Save.Day) == Save.Day
            ? ledger.LastPayment : null;
    public int GetTaxRate(int id) => GetIslandLedger(id)?.TaxRate ?? Save.UniversalTaxRate;
    public bool PaysHalfTax(int id) => IsOwnedIsland(id) && HasActiveOverlord(Chart.Tiles[id].Region);

    public void SetTaxRate(int id, int rate)
    {
        if (!IsOwnedIsland(id) && !IsInRevolt(id)) return;
        var clamped = Math.Clamp(rate, 0, IslandTaxes.MaximumRate);
        EnsureLedger(id).TaxRate = clamped == Save.UniversalTaxRate ? null : clamped;
    }

    public void SetUniversalTaxRate(int rate)
    {
        Save.UniversalTaxRate = Math.Clamp(rate, 0, IslandTaxes.MaximumRate);
        foreach (var ledger in Save.IslandLedgers.Values) ledger.TaxRate = null;
    }

    public int RevoltChance(int id)
    {
        var pirates = Ships.Count(ship => ship.Value.Kind == EncounterKind.Pirate &&
            SeaChart.Distance(ship.Key, id) <= 4);
        return Math.Max(1, GetTaxRate(id) - 5) + 3 * pirates;
    }

    private IslandLedger EnsureLedger(int id)
    {
        if (!Save.IslandLedgers.TryGetValue(id, out var ledger))
            Save.IslandLedgers.Add(id, ledger = new());
        return ledger;
    }

    private void MigrateTaxRates()
    {
        if (Save.TaxRate is not { } legacyRate) return;
        Save.UniversalTaxRate = Math.Clamp(legacyRate, 0, IslandTaxes.MaximumRate);
        Save.TaxRate = null;
    }

    public SeaTile TileAt(int id)
    {
        var tile = Chart.Tiles[id];
        if (Save.IncomingAttack == id && Save.MysteryAmbush is { } ambush)
            return tile with { Encounter = ambush };
        if (Ships.TryGetValue(id, out var ship)) return tile with { Encounter = ship };
        if (HasActiveOverlord(tile.Region) && BossPosition(tile.Region) == id)
            return tile with { Encounter = Chart.Tiles[Chart.Bosses[tile.Region]].Encounter };
        if (tile.Encounter.Kind == EncounterKind.Fort)
            return GetIslandLedger(id) is { Revolts: > 0 } ledger
                ? tile with { Encounter = tile.Encounter with { RevoltLevel = ledger.Revolts } }
                : tile;
        return tile with { Encounter = SeaChart.Water };
    }

    private bool IsBasecamp(SeaTile tile) => IsOwnedIsland(tile.Id);

    private int CollectTaxes()
    {
        var random = new Random(unchecked(Save.Seed * 397 ^ Save.Day));
        List<string> revolts = [];
        var total = 0;
        var collected = false;
        // Roll against the positions shown on the chart before any ship moves or new rebels spawn.
        var islands = TaxIslands
            .Select(tile => (Island: tile, Chance: RevoltChance(tile.Id))).ToArray();
        foreach (var (island, chance) in islands)
        {
            var ledger = EnsureLedger(island.Id);

            var roll = random.Next(100);
            var revoltsToday = Save.RevoltWarnings.TryGetValue(island.Id, out var safeRate)
                ? GetTaxRate(island.Id) > safeRate
                : roll < chance;
            if (revoltsToday)
            {
                Revolt(island, ledger);
                revolts.Add(island.Encounter.Name);
                continue;
            }

            var estimate = IslandTaxes.DailyEstimate(island, GetTaxRate(island.Id));
            var variance = estimate > 0 ? Math.Max(1, estimate / 10) : 0;
            var payment = Math.Max(0, estimate + random.Next(-variance, variance + 1));
            if (PaysHalfTax(island.Id)) payment /= 2;
            ledger.LastPayment = payment;
            ledger.LastPaymentDay = Save.Day;
            total += payment;
            collected = true;
        }

        Save.RevoltWarnings.Clear();
        Save.Gold += total;
        RefreshBasecamp();

        if (revolts.Count > 0)
        {
            var names = string.Join(", ", revolts);
            var income = collected ? $" Other ports paid {total} Doubloons." : "";
            Save.Report = new(IslandTaxes.RevoltTitle, $"{names} broke away. You lost control and tax income until you reclaim the {(revolts.Count == 1 ? "port" : "ports")}.{income}");
        }
        else Save.Report = null;
        return total;
    }

    private void Revolt(SeaTile island, IslandLedger ledger)
    {
        Save.Cleared.Remove(island.Id);
        ledger.Revolts++;
        if (ledger.LastPayment.HasValue) ledger.LastPaymentDay ??= Save.Day - 1;
        // Each island can support one rebel crew. A later revolt replaces any crew still at large.
        var priorCrew = Ships.FirstOrDefault(pair => pair.Value.RebelIslandId == island.Id);
        if (priorCrew.Value is not null) Ships.Remove(priorCrew.Key);
        var rebelTile = PatrolPosition(island.Id) ?? Chart.WaterTiles.Where(IsFreeSea)
            .MinBy(id => SeaChart.Distance(id, island.Id));
        Ships[rebelTile] = RebelCrew(island, ledger);
        Save.Revealed.RemoveWhere(id => id != Save.Position &&
            (SeaChart.Distance(id, island.Id) <= 3 || id == rebelTile));
    }

    private void RefreshBasecamp()
    {
        if (IsOwnedIsland(Save.BaseCamp)) return;
        Save.BaseCamp = Chart.Ports.Where(tile => IsOwnedIsland(tile.Id))
            .OrderBy(tile => SeaChart.Distance(tile.Id, Save.Position))
            .Select(tile => tile.Id)
            .FirstOrDefault(Chart.OffshoreHome);
    }

    private void RemoveRetiredPorts()
    {
        Save.Cleared.RemoveWhere(id => Chart.Tiles[id].Encounter.Kind is not (EncounterKind.Fort or EncounterKind.Overlord));
        foreach (var id in Save.IslandLedgers.Keys.Where(id => Chart.Tiles[id].Encounter.Kind != EncounterKind.Fort).ToArray())
            Save.IslandLedgers.Remove(id);
        foreach (var (id, ship) in Ships.Where(pair => pair.Value.RebelIslandId is { } port &&
            Chart.Tiles[port].Encounter.Kind != EncounterKind.Fort).ToArray())
            Ships[id] = ship with { RebelIslandId = null };
        foreach (var (id, ship) in Ships.Where(pair => pair.Value.PatrolPortId is { } port &&
            (!IsOwnedIsland(port) || HasActiveOverlord(Chart.Tiles[port].Region))).ToArray())
            Ships.Remove(id);
        RefreshBasecamp();
    }
}
