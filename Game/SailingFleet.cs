namespace Blackwake.Game;

public sealed partial class Campaign
{
    private const int PursuitRange = 4;
    private const int EvasionRange = 2;
    private const int PatrolRange = 3;
    private static readonly string[] TraderNames =
        ["The Silk Road", "The Silver Kestrel", "The Mossy Crown", "The Brass Lantern", "The Juniper Star", "The Coral Duchess"];
    private static readonly string[] RaiderNames =
        ["The Ashen Wake", "The Black Squall", "The Bone Compass", "The Drowned Banner", "The Night Corsair", "The Riven Mast"];

    private Dictionary<int, Encounter> Ships => Save.SailingShips!;
    public IEnumerable<int> ChartSites => Chart.Capitals.Concat(Ships.Keys)
        .Concat(Enumerable.Range(1, SeaChart.Regions.Length - 1).Where(HasActiveOverlord).Select(BossPosition));

    private void InitializeFleet()
    {
        Save.SailingShips ??= Chart.WaterTiles.Where(id => IsMobileShip(Chart.Tiles[id].Encounter.Kind))
            .ToDictionary(id => id, id => Chart.Tiles[id].Encounter);
    }

    private int BossPosition(int region) => Save.BossPositions.GetValueOrDefault(region, Chart.Bosses[region]);

    private int? PatrolPosition(int port) =>
        Ships.Where(pair => pair.Value.PatrolPortId == port).Select(pair => (int?)pair.Key).FirstOrDefault();

    private void EnsurePortPatrol(int region)
    {
        var port = Chart.Capitals[region];
        if (ControlOf(region) != ZoneControl.Claimed || PatrolPosition(port).HasValue) return;

        var position = Chart.CoastalWaters(port, PatrolRange)
            .Where(leg => leg.Steps > 0 && Chart.Tiles[leg.Id].Region == region && IsFreeSea(leg.Id))
            .Select(leg => leg.Id).FirstOrDefault(-1);
        if (position >= 0)
            Ships.Add(position, new(EncounterKind.Patrol, $"{SeaChart.Regions[region].Port} patrol", 0, 0, PatrolPortId: port));
    }

    private void AdvancePatrol(int position, Encounter patrol, int port, Random random)
    {
        var options = Chart.Neighbors(position).Where(id => Chart.Tiles[id].Region == Chart.Tiles[port].Region &&
            SeaChart.Distance(id, port) <= PatrolRange && IsFreeSea(id)).ToArray();
        if (options.Length > 0) MoveShip(position, options[random.Next(options.Length)], patrol);
    }

    private void ReactToPlayer()
    {
        SailNearbyMerchants();
        PursuePlayer();
    }

    private void SailNearbyMerchants()
    {
        foreach (var (position, ship) in Ships.Where(pair => pair.Value.Kind == EncounterKind.Merchant &&
            pair.Value.LastEvasionDay != Save.Day && SeaChart.Distance(pair.Key, Save.Position) <= EvasionRange).ToArray())
        {
            // A single evasive move per day leaves a course the player can cut off.
            var escape = Chart.Neighbors(position).Where(IsFreeSea)
                .Where(id => SeaChart.Distance(id, Save.Position) > SeaChart.Distance(position, Save.Position))
                .OrderByDescending(id => SeaChart.Distance(id, Save.Position)).FirstOrDefault(-1);
            if (escape < 0) continue;
            MoveShip(position, escape, ship with { LastEvasionDay = Save.Day });
            Save.Revealed.Add(escape);
        }
    }

    private void PursuePlayer()
    {
        if (Save.LastDefeatDay == Save.Day) return;

        var nearby = Ships.Where(pair => pair.Value.Kind == EncounterKind.Pirate &&
            SeaChart.Distance(pair.Key, Save.Position) <= PursuitRange)
            .OrderBy(pair => SeaChart.Distance(pair.Key, Save.Position)).ToArray();
        foreach (var (position, ship) in nearby)
        {
            var next = PursuitStep(position);
            if (next != position) MoveShip(position, next, ship);
            if (QueueAttack(next)) return;
        }

        for (var region = 1; region < SeaChart.Regions.Length; region++)
        {
            if (RequiresGalleon(region) && Ship.Kind != ShipKind.Galleon) continue;
            var capital = Chart.Capitals[region];
            if (!HasActiveOverlord(region) || !(IsOwnedIsland(capital) || IsInRevolt(capital))) continue;
            var position = BossPosition(region);
            if (Chart.Tiles[Save.Position].Region != region ||
                SeaChart.Distance(position, Save.Position) > PursuitRange) continue;
            var next = PursuitStep(position, region);
            if (next != position) Save.BossPositions[region] = next;
            if (QueueAttack(next)) return;
        }
    }

    private int PursuitStep(int position, int? district = null)
    {
        if (SeaChart.Distance(position, Save.Position) <= 1) return position;
        var visited = new HashSet<int> { position };
        var queue = new Queue<(int Tile, int FirstStep, int Steps)>();
        queue.Enqueue((position, position, 0));
        while (queue.TryDequeue(out var current))
        {
            if (SeaChart.Distance(current.Tile, Save.Position) == 1) return current.FirstStep;
            if (current.Steps >= PursuitRange + 1) continue;
            foreach (var id in Chart.Neighbors(current.Tile))
            {
                if ((!district.HasValue || Chart.Tiles[id].Region == district) && IsFreeSea(id) && visited.Add(id))
                    queue.Enqueue((id, current.Steps == 0 ? id : current.FirstStep, current.Steps + 1));
            }
        }
        return position;
    }

    private bool QueueAttack(int position)
    {
        if (SeaChart.Distance(position, Save.Position) > 1) return false;
        Save.IncomingAttack = position;
        Save.Revealed.Add(position);
        return true;
    }

    private void AdvanceFleet(KeyValuePair<int, Encounter>[] underway)
    {
        var random = new Random(unchecked(Save.Seed * 977 ^ Save.Day * 131));
        random.Shuffle(underway);
        foreach (var (position, ship) in underway)
        {
            // Revolt crews created during tax collection stay by their port on their first day.
            if (!Ships.TryGetValue(position, out var current) || !ReferenceEquals(current, ship)) continue;
            if (ship.PatrolPortId is { } port)
            {
                AdvancePatrol(position, ship, port, random);
                continue;
            }
            var distance = SeaChart.Distance(position, Save.Position);
            if (distance <= (ship.Kind == EncounterKind.Merchant ? EvasionRange : PursuitRange)) continue;
            var options = Chart.Neighbors(position).Where(IsFreeSea).ToArray();
            if (options.Length > 0) MoveShip(position, options[random.Next(options.Length)], ship);
        }

        ReactToPlayer();
        SpawnShip(EncounterKind.Merchant, 55, SeaChart.Regions.Length * 3, TraderNames, random);
        SpawnShip(EncounterKind.Pirate, 35, SeaChart.Regions.Length + 8, RaiderNames, random);
        for (var region = 0; region < SeaChart.Regions.Length; region++) EnsurePortPatrol(region);
    }

    private void MoveShip(int position, int next, Encounter ship)
    {
        Ships.Remove(position);
        Ships.Add(next, ship);
    }

    private void SpawnShip(EncounterKind kind, int chance, int cap, string[] names, Random random)
    {
        if (random.Next(100) >= chance ||
            Ships.Values.Count(ship => ship.Kind == kind && !ship.RebelIslandId.HasValue) >= cap) return;

        var berths = Chart.EdgeWater.Where(id => IsFreeSea(id) &&
            SeaChart.Distance(id, Save.Position) > PursuitRange).ToArray();
        if (berths.Length == 0) return;
        var berth = Chart.Tiles[berths[random.Next(berths.Length)]];
        var name = names[random.Next(names.Length)];
        var reward = kind == EncounterKind.Merchant ? 0 : 52 + SeaChart.Difficulty(berth.Region) * 24;
        Ships.Add(berth.Id, new(kind, name, reward, SeaChart.Difficulty(berth.Region)));
    }

    private bool IsFreeSea(int id)
    {
        var tile = Chart.Tiles[id];
        return id != Save.Position && id != Chart.MermaidTile && !Chart.MysterySites.ContainsKey(id) &&
            !Ships.ContainsKey(id) && tile.Encounter.Kind != EncounterKind.Fort &&
            (!HasActiveOverlord(tile.Region) || BossPosition(tile.Region) != id);
    }

    private static bool IsMobileShip(EncounterKind kind) => kind is EncounterKind.Merchant or EncounterKind.Pirate;

    private static Encounter RebelCrew(SeaTile island, IslandLedger ledger) =>
        new(EncounterKind.Pirate, $"{island.Encounter.Name} rebels", 45 + SeaChart.Difficulty(island.Region) * 20 + ledger.Revolts * 10,
            SeaChart.Difficulty(island.Region), ledger.Revolts, island.Id);
}
