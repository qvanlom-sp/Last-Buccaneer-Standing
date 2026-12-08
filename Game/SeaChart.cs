namespace Blackwake.Game;

public enum EncounterKind { Water, Base, Merchant, Pirate, Fort, Overlord, Patrol }
public enum ZoneControl { Unclaimed, Overlord, Shared, Claimed }
public sealed record Encounter(EncounterKind Kind, string Name, int Reward, int Difficulty,
    int RevoltLevel = 0, int? RebelIslandId = null, int LastEvasionDay = 0, int? PatrolPortId = null);
public sealed record SeaTile(int Id, int Column, int Row, int Region, Encounter Encounter)
{
    public int X => Column * SeaChart.Cell + SeaChart.Cell / 2;
    public int Y => Row * SeaChart.Cell + SeaChart.Cell / 2;
}

public sealed class SeaChart
{
    public const int Columns = 126;
    public const int Rows = 126;
    public const int Cell = 16;
    public const int Width = Columns * Cell;
    public const int Height = Rows * Cell;
    public static readonly Region[] Regions = AtlasPlaces.Regions;
    internal static readonly Encounter Water = new(EncounterKind.Water, "Open water", 0, 0);

    private static readonly SeaTile[] Geography = Enumerable.Range(0, Columns * Rows).Select(id =>
        new SeaTile(id, id % Columns, id / Columns, AtlasGeography.RegionAt(Center(id)), Water)).ToArray();
    private static readonly bool[] Navigable = ChartWater();
    private static readonly int[] NavigableTiles = Geography.Where(tile => Navigable[tile.Id]).Select(tile => tile.Id).ToArray();
    private static readonly int[] Entrances = NavigableTiles.Where(id =>
        Adjacent(id).Any(next => !AtlasGeography.InChart(Center(next)))).ToArray();

    public static string OutlinePath => AtlasGeography.OutlinePath;
    public static string LandPath => AtlasGeography.LandPath;
    public static string[] RegionPaths => AtlasGeography.RegionPaths;

    public SeaChart(int seed)
    {
        Tiles = (SeaTile[])Geography.Clone();
        Capitals = new int[Regions.Length];
        Bosses = new int[Regions.Length];
        for (var region = 0; region < Regions.Length; region++)
        {
            var district = Regions[region];
            var point = AtlasGeography.Project(district.Longitude, district.Latitude);
            var id = NearestWater(region, point);
            Capitals[region] = id;
            Place(id, new(EncounterKind.Fort, district.Port, 95 + district.Tier * 40, district.Tier));
        }
        for (var region = 0; region < Regions.Length; region++)
        {
            var district = Regions[region];
            if (district.Overlord is null)
            {
                Bosses[region] = -1;
                continue;
            }

            // Anchor the captain in the same coastal waters as the port, on a navigable approach.
            var harbor = Capitals[region];
            var approaches = CoastalWaters(harbor, 9).Where(leg => leg.Steps >= 3 && Tiles[leg.Id].Region == region &&
                Tiles[leg.Id].Encounter.Kind == EncounterKind.Water).ToArray();
            var id = approaches.Length == 0 ? NearestWater(region, Center(harbor)) :
                approaches.MinBy(leg => Math.Abs(leg.Steps - 6)).Id;
            Bosses[region] = id;
            Place(id, new(EncounterKind.Overlord, district.Overlord, 145 + district.Tier * 75, district.Tier));
        }

        var campeche = Array.FindIndex(Regions, region => region.Port == "Campeche");
        MermaidTile = NearestWater(campeche, AtlasGeography.Project(-93.25, 23.45));

        var random = new Random(seed);
        for (var region = 0; region < Regions.Length; region++)
        {
            var harbor = Capitals[region];
            var available = CoastalWaters(harbor, 15).Where(leg => leg.Steps >= 5 && leg.Id != MermaidTile &&
                Tiles[leg.Id].Encounter.Kind == EncounterKind.Water && Distance(leg.Id, Home) >= 6)
                .Select(leg => leg.Id).ToArray();
            random.Shuffle(available);
            for (var index = 0; index < Math.Min(available.Length, 3); index++)
            {
                var kind = index < 2 ? EncounterKind.Merchant : EncounterKind.Pirate;
                var name = kind == EncounterKind.Merchant ? $"{Regions[region].Port} trader {index + 1}" : $"{Regions[region].Name} corsair";
                Place(available[index], new(kind, name, kind == EncounterKind.Pirate ? 52 + Difficulty(region) * 24 : 0, Difficulty(region)));
            }
        }

        MysterySites = ScatterMysteries(seed);
        Ports = Capitals.Select(id => Tiles[id]).ToArray();
        OffshoreHome = Neighbors(Home).First(id => Tiles[id].Encounter.Kind == EncounterKind.Water);
    }

    public SeaTile[] Tiles { get; }
    public int[] WaterTiles => NavigableTiles;
    public int[] EdgeWater => Entrances;
    public SeaTile[] Ports { get; }
    public int[] Bosses { get; }
    public int[] Capitals { get; }
    public int MermaidTile { get; }
    public IReadOnlyDictionary<int, MysterySite> MysterySites { get; }
    public int Home => Capitals[0];
    public int OffshoreHome { get; }
    public static int Difficulty(int region) => Regions[region].Tier;

    public IEnumerable<int> Neighbors(int id) => Adjacent(id).Where(next => Navigable[next]);

    public static int Distance(int first, int second) =>
        Math.Abs(first % Columns - second % Columns) + Math.Abs(first / Columns - second / Columns);

    private void Place(int id, Encounter encounter) => Tiles[id] = Tiles[id] with { Encounter = encounter };

    private Dictionary<int, MysterySite> ScatterMysteries(int seed)
    {
        var random = new Random(unchecked(seed ^ 0x59B45617));
        var types = Enum.GetValues<MysteryKind>().Where(kind => kind != MysteryKind.Mermaid).ToArray();
        var candidates = WaterTiles.Where(id => Tiles[id].Encounter.Kind == EncounterKind.Water &&
            Distance(id, MermaidTile) >= 8 && Distance(id, Home) >= 9 &&
            Distance(id, Capitals[Tiles[id].Region]) >= 5 &&
            (Bosses[Tiles[id].Region] < 0 || Distance(id, Bosses[Tiles[id].Region]) >= 5)).ToArray();
        var chosen = new List<int>(types.Length * 2);
        var regions = new HashSet<int>();
        var spacing = new int[candidates.Length];
        Array.Fill(spacing, int.MaxValue);
        for (var index = 0; index < types.Length * 2; index++)
        {
            // Pick among the most widely separated sites, keeping at most one per region.
            var best = 0;
            for (var i = 0; i < candidates.Length; i++)
                if (!regions.Contains(Tiles[candidates[i]].Region)) best = Math.Max(best, spacing[i]);
            var shortlist = Enumerable.Range(0, candidates.Length)
                .Where(i => spacing[i] >= best - 10 && !regions.Contains(Tiles[candidates[i]].Region)).ToArray();
            var id = candidates[shortlist[random.Next(shortlist.Length)]];
            chosen.Add(id);
            regions.Add(Tiles[id].Region);
            for (var i = 0; i < candidates.Length; i++)
                spacing[i] = Math.Min(spacing[i], Distance(candidates[i], id));
        }

        // Put one copy of each encounter in each geographic half of the spread.
        chosen.Sort();
        var sites = new Dictionary<int, MysterySite>(chosen.Count);
        for (var copy = 0; copy < 2; copy++)
        {
            random.Shuffle(types);
            for (var i = 0; i < types.Length; i++)
                sites.Add(chosen[copy * types.Length + i], new(types[i], copy));
        }
        return sites;
    }

    private int NearestWater(int region, ChartPoint point) =>
        WaterTiles.Where(id => Geography[id].Region == region && Tiles[id].Encounter.Kind == EncounterKind.Water)
            .MinBy(id => Center(id).DistanceSquared(point));

    internal IEnumerable<(int Id, int Steps)> CoastalWaters(int harbor, int range)
    {
        var seen = new HashSet<int> { harbor };
        var queue = new Queue<(int Id, int Steps)>();
        queue.Enqueue((harbor, 0));
        while (queue.TryDequeue(out var leg))
        {
            yield return leg;
            if (leg.Steps == range) continue;
            foreach (var next in Neighbors(leg.Id))
                if (seen.Add(next)) queue.Enqueue((next, leg.Steps + 1));
        }
    }

    private static bool[] ChartWater()
    {
        var water = Geography.Select(tile => AtlasGeography.InWater(Center(tile.Id))).ToArray();
        var harbor = AtlasGeography.Project(-77.34, 25.08);
        var start = Geography.Where(tile => water[tile.Id]).MinBy(tile => Center(tile.Id).DistanceSquared(harbor))!.Id;
        var connected = new bool[water.Length];
        connected[start] = true;
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var id))
        {
            foreach (var next in Adjacent(id))
            {
                if (!water[next] || connected[next]) continue;
                connected[next] = true;
                queue.Enqueue(next);
            }
        }
        return connected;
    }

    private static ChartPoint Center(int id) => new(id % Columns * Cell + Cell / 2, id / Columns * Cell + Cell / 2);

    private static IEnumerable<int> Adjacent(int id)
    {
        var col = id % Columns;
        if (col > 0) yield return id - 1;
        if (col + 1 < Columns) yield return id + 1;
        if (id >= Columns) yield return id - Columns;
        if (id < Columns * (Rows - 1)) yield return id + Columns;
    }
}
