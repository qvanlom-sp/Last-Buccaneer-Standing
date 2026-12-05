using System.Globalization;

namespace Blackwake.Game;

public enum EncounterKind { Water, Base, Merchant, Pirate, Fort, Overlord }
public enum ZoneControl { Unclaimed, Overlord, Shared, Claimed }
public sealed record Region(string Name, string Color);
public sealed record Encounter(EncounterKind Kind, string Name, int Reward, int Difficulty,
    int RevoltLevel = 0, int? RebelIslandId = null, int LastEvasionDay = 0);
public sealed record SeaTile(int Id, int Column, int Row, int Region, Encounter Encounter)
{
    public int X => Column * SeaChart.Cell + SeaChart.Cell / 2;
    public int Y => Row * SeaChart.Cell + SeaChart.Cell / 2;
}

public sealed class SeaChart
{
    public const int Columns = 68;
    public const int Rows = 40;
    public const int Cell = 16;
    public const int Width = Columns * Cell;
    public const int Height = Rows * Cell;

    public static readonly Region[] Regions =
    [
        new("Bahama Banks", "#67dbc9"),
        new("Western Caribbean", "#ecb76c"),
        new("Greater Antilles", "#baa8ee"),
        new("Lesser Antilles", "#f08b8f")
    ];
    internal static readonly Encounter Water = new(EncounterKind.Water, "Open water", 0, 0);
    private static readonly (int X, int Y)[] Outline =
        [(2, 6), (12, 3), (19, 1), (29, 2), (41, 5), (49, 12), (60, 16), (67, 23),
         (67, 37), (58, 39), (33, 39), (22, 39), (14, 35), (7, 34), (3, 25), (2, 17)];

    // Each square represents roughly half a degree. Coastlines are simplified for the sailing grid.
    private static readonly (int X, int Y)[][] Land =
    [
        // Yucatán and Central America
        [(0, 14), (3, 13), (7, 13), (10, 14), (10, 16), (8, 18), (8, 21), (7, 24),
         (12, 24), (15, 26), (13, 28), (12, 31), (14, 33), (16, 35), (19, 37), (23, 37),
         (27, 38), (25, 41), (0, 41)],
        // Colombia, Venezuela and the Guianas
        [(24, 41), (26, 38), (29, 35), (32, 34), (34, 32), (38, 32), (41, 30), (42, 32),
         (44, 33), (44, 31), (47, 32), (50, 34), (55, 34), (59, 33), (61, 34),
         (63, 36), (68, 38), (69, 41)],
        // Florida and the Keys
        [(19, 0), (24, 0), (24, 3), (23, 5), (21, 6), (20, 6), (22, 4), (21, 2)],
        // Cuba and Isla de la Juventud
        [(14, 12), (17, 10), (20, 9), (25, 10), (28, 12), (33, 13), (36, 15), (35, 16),
         (31, 16), (28, 15), (28, 14), (25, 14), (23, 12), (20, 12), (19, 11), (16, 12)],
        [(18, 12), (20, 12), (20, 14), (18, 14)],
        // Great Bahama Bank and islands
        [(26, 4), (28, 4), (29, 5), (26, 5)],
        [(27, 6), (29, 6), (29, 9), (28, 9), (27, 8)],
        [(30, 5), (31, 5), (31, 7), (30, 6)],
        [(31, 7), (32, 7), (33, 9), (32, 9)],
        [(34, 9), (35, 9), (36, 11), (35, 11)],
        [(37, 12), (39, 12), (39, 13), (37, 13)],
        // Jamaica, Hispaniola, Puerto Rico
        [(27, 19), (29, 19), (32, 20), (31, 21), (28, 21), (26, 20)],
        [(35, 15), (39, 15), (42, 16), (46, 17), (47, 19), (44, 19), (41, 20),
         (40, 19), (36, 20), (35, 19), (38, 18), (37, 17), (35, 17)],
        [(49, 19), (53, 19), (53, 21), (50, 21), (49, 20)],
        // Virgin Islands and the Lesser Antilles
        [(54, 19), (55, 19), (56, 20), (54, 20)],
        [(57, 21), (58, 21), (58, 22), (57, 22)],
        [(59, 21), (60, 21), (60, 22), (59, 22)],
        [(59, 23), (61, 23), (60, 25), (59, 24)],
        [(60, 25), (61, 25), (61, 26), (60, 26)],
        [(61, 27), (62, 27), (62, 28), (61, 29)],
        [(61, 29), (62, 29), (62, 30), (61, 30)],
        [(60, 31), (61, 31), (61, 32), (60, 32)],
        [(64, 29), (65, 29), (65, 31), (64, 31)],
        [(61, 34), (63, 33), (63, 35), (61, 36)],
        [(43, 31), (44, 31), (44, 32), (43, 32)],
        [(46, 32), (47, 32), (47, 33), (46, 33)]
    ];

    private static readonly (int X, int Y)[] WestBorder = [(25, 0), (24, 12), (33, 24), (38, 40)];
    private static readonly (int X, int Y)[] EastBorder = [(52, 0), (54, 16), (55, 23), (52, 33), (55, 40)];
    private static readonly (int X, int Y)[] HomeBorder = [(24, 12), (29, 12), (39, 14), (54, 16)];

    public static string OutlinePath { get; } = Path(Outline);
    public static string LandPath { get; } = string.Join(' ', Land.Select(land => Path(land)));
    public static string[] RegionPaths { get; } =
    [
        Path([(25, 0), (52, 0), ..HomeBorder.Reverse()]),
        Path([(0, 0), ..WestBorder, (0, 40)]),
        Path([..HomeBorder, ..EastBorder.Skip(2), (38, 40), (33, 24)]),
        Path([..EastBorder, (68, 40), (68, 0)])
    ];

    public SeaChart(int seed)
    {
        Tiles = new SeaTile[Columns * Rows];
        var water = new bool[Tiles.Length];
        for (var row = 0; row < Rows; row++)
        for (var col = 0; col < Columns; col++)
        {
            var id = row * Columns + col;
            var x = col + .5;
            var y = row + .5;
            var region = x < Interpolate(WestBorder, y) ? 1 : x >= Interpolate(EastBorder, y) ? 3 :
                y < Interpolate(HomeBorder, x, true) ? 0 : 2;
            Tiles[id] = new(id, col, row, region, Water);
            water[id] = Contains(Outline, x, y) && !Land.Any(land => Contains(land, x, y));
        }
        Navigable = water;
        foreach (var tile in Tiles)
            if (water[tile.Id] && !Neighbors(tile.Id).Any()) water[tile.Id] = false;
        WaterTiles = Tiles.Where(tile => water[tile.Id]).Select(tile => tile.Id).ToArray();

        Home = Port("Nassau", 25.08, -77.34, 0, 55);
        Capitals = [Home, Port("Port Royal", 17.94, -76.84, 1, 115),
            Port("Santo Domingo", 18.47, -69.90, 2, 155), Port("Fort-de-France", 14.60, -61.07, 3, 210)];

        Bosses = [-1, Site("Captain Cinder", EncounterKind.Overlord, 18.4, -78.6, 1, 180),
            Site("Admiral Voss", EncounterKind.Overlord, 17.8, -68.2, 2, 245),
            Site("The Widow Queen", EncounterKind.Overlord, 15.3, -60.2, 3, 310)];

        var random = new Random(seed);
        for (var region = 0; region < Regions.Length; region++)
        {
            var zone = region;
            var available = WaterTiles.Where(id => Tiles[id].Region == zone &&
                Tiles[id].Encounter.Kind == EncounterKind.Water && Distance(id, Home) >= 4).ToArray();
            random.Shuffle(available);
            for (var index = 0; index < 3; index++)
            {
                var id = available[index];
                var kind = index < 2 ? EncounterKind.Merchant : EncounterKind.Pirate;
                Tiles[id] = Tiles[id] with { Encounter = new(kind,
                    kind == EncounterKind.Merchant ? $"Trade schooner {zone * 2 + index + 1}" : $"Corsair crew {zone + 1}",
                    kind == EncounterKind.Pirate ? 65 + zone * 25 : 0, Difficulty(zone)) };
            }
        }

        Ports = Capitals.Select(id => Tiles[id]).ToArray();
        OffshoreHome = Neighbors(Home).First(id => Tiles[id].Encounter.Kind == EncounterKind.Water);
        EdgeWater = WaterTiles.Where(id =>
        {
            var tile = Tiles[id];
            return OffChart(tile.Column - 1, tile.Row) || OffChart(tile.Column + 1, tile.Row) ||
                OffChart(tile.Column, tile.Row - 1) || OffChart(tile.Column, tile.Row + 1);
        }).ToArray();
    }

    public SeaTile[] Tiles { get; }
    private bool[] Navigable { get; }
    public int[] WaterTiles { get; }
    public int[] EdgeWater { get; }
    public SeaTile[] Ports { get; }
    public int[] Bosses { get; }
    public int[] Capitals { get; }
    public int Home { get; }
    public int OffshoreHome { get; }
    public static int Difficulty(int region) => Math.Max(0, region - 1);

    public IEnumerable<int> Neighbors(int id)
    {
        var col = id % Columns;
        if (col > 0 && Navigable[id - 1]) yield return id - 1;
        if (col < Columns - 1 && Navigable[id + 1]) yield return id + 1;
        if (id >= Columns && Navigable[id - Columns]) yield return id - Columns;
        if (id < Navigable.Length - Columns && Navigable[id + Columns]) yield return id + Columns;
    }

    public static int Distance(int first, int second) =>
        Math.Abs(first % Columns - second % Columns) + Math.Abs(first / Columns - second / Columns);

    private int Port(string name, double latitude, double longitude, int region, int reward) =>
        Site(name, EncounterKind.Fort, latitude, longitude, region, reward);

    private int Site(string name, EncounterKind kind, double latitude, double longitude, int region, int reward)
    {
        var x = (longitude + 92) * 2;
        var y = (28 - latitude) * 2;
        var id = WaterTiles.Where(id => Tiles[id].Region == region && Tiles[id].Encounter.Kind == EncounterKind.Water)
            .MinBy(id => Math.Pow(Tiles[id].Column + .5 - x, 2) + Math.Pow(Tiles[id].Row + .5 - y, 2));
        Tiles[id] = Tiles[id] with { Encounter = new(kind, name, reward, Difficulty(region)) };
        return id;
    }

    private static bool OffChart(int col, int row) =>
        col < 0 || col >= Columns || row < 0 || row >= Rows || !Contains(Outline, col + .5, row + .5);

    private static double Interpolate((int X, int Y)[] points, double coordinate, bool alongX = false)
    {
        if (coordinate <= (alongX ? points[0].X : points[0].Y)) return alongX ? points[0].Y : points[0].X;
        for (var i = 1; i < points.Length; i++)
        {
            var (x1, y1) = points[i - 1];
            var (x2, y2) = points[i];
            if (alongX) (x1, y1, x2, y2) = (y1, x1, y2, x2);
            if (coordinate <= y2) return x1 + (x2 - x1) * (coordinate - y1) / (y2 - y1);
        }
        return alongX ? points[^1].Y : points[^1].X;
    }

    private static bool Contains((int X, int Y)[] polygon, double x, double y)
    {
        var inside = false;
        for (var i = 0; i < polygon.Length; i++)
        {
            var (x1, y1) = polygon[i];
            var (x2, y2) = polygon[(i + 1) % polygon.Length];
            if ((y1 > y) != (y2 > y) && x < x1 + (x2 - x1) * (y - y1) / (y2 - y1))
                inside = !inside;
        }
        return inside;
    }

    private static string Path((int X, int Y)[] points, bool closed = true) =>
        "M" + string.Join(" ", points.Select(point => string.Create(CultureInfo.InvariantCulture,
            $"{point.X * Cell},{point.Y * Cell}"))) + (closed ? "Z" : "");
}
