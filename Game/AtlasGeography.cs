using System.Globalization;

namespace Blackwake.Game;

internal readonly record struct ChartPoint(double X, double Y)
{
    public double DistanceSquared(ChartPoint other) =>
        (X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y);
}

internal static class AtlasGeography
{
    private static readonly ChartPoint[] Outline =
    [
        AtlasGrid(0, 2), AtlasGrid(48, 2), AtlasGrid(65, 12), AtlasGrid(84, 24), AtlasGrid(96, 44), AtlasGrid(105, 61),
        AtlasGrid(105, 88), AtlasGrid(94, 101), AtlasGrid(86, 105), AtlasGrid(75, 105), AtlasGrid(69, 94), AtlasGrid(58, 84),
        AtlasGrid(46, 73), AtlasGrid(28, 64), AtlasGrid(8, 55), AtlasGrid(0, 42)
    ];
    private static readonly ChartPoint[][] Land = AtlasCoastline.Data.Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ParsePoint).ToArray()).ToArray();
    private static readonly (ChartPoint[] Points, double Left, double Right, double Top, double Bottom)[] CoastBounds =
        Land.Select(points => (points, points.Min(p => p.X), points.Max(p => p.X), points.Min(p => p.Y), points.Max(p => p.Y))).ToArray();
    private static readonly ChartPoint[] ZoneCenters = AtlasPlaces.Regions
        .Select(region => Project(region.Longitude, region.Latitude)).ToArray();
    private static readonly ChartPoint[][] ZoneShapes = ZoneCenters.Select((center, index) => ZoneShape(center, index)).ToArray();

    internal static string OutlinePath { get; } = Path(Outline);
    internal static string LandPath { get; } = string.Join(' ', Land.Select(Path));
    internal static string[] RegionPaths { get; } = ZoneShapes.Select(Path).ToArray();
    internal static (int X, int Y, int Size)[] RegionLabels { get; } = LocateRegionLabels();

    internal static bool InChart(ChartPoint point) => Contains(Outline, point);
    internal static bool InWater(ChartPoint point) => InChart(point) && !CoastBounds.Any(coast =>
        point.X >= coast.Left && point.X <= coast.Right && point.Y >= coast.Top && point.Y <= coast.Bottom &&
        Contains(coast.Points, point));
    internal static ChartPoint Project(double longitude, double latitude) =>
        Grid((longitude + 94) * 2, (37 - latitude) * 2);

    internal static int RegionAt(ChartPoint point)
    {
        var closest = 0;
        for (var index = 1; index < ZoneCenters.Length; index++)
            if (point.DistanceSquared(ZoneCenters[index]) < point.DistanceSquared(ZoneCenters[closest]))
                closest = index;
        return closest;
    }

    private static (int X, int Y, int Size)[] LocateRegionLabels()
    {
        var best = new (ChartPoint Point, double Clearance)[ZoneCenters.Length];
        for (var y = 8; y < SeaChart.Height; y += 24)
        for (var x = 8; x < SeaChart.Width; x += 24)
        {
            var point = new ChartPoint(x, y);
            if (!InChart(point)) continue;
            var region = RegionAt(point);
            var clearance = Math.Min(EdgeDistance(point, Outline), EdgeDistance(point, ZoneShapes[region]));
            if (clearance > best[region].Clearance) best[region] = (point, clearance);
        }
        return best.Select(item => ((int)item.Point.X, (int)item.Point.Y,
            Math.Clamp((int)(item.Clearance * .35), 18, 38))).ToArray();
    }

    private static double EdgeDistance(ChartPoint point, ChartPoint[] shape)
    {
        var closest = double.PositiveInfinity;
        for (var i = 0; i < shape.Length; i++)
        {
            var a = shape[i];
            var b = shape[(i + 1) % shape.Length];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var length = a.DistanceSquared(b);
            if (length == 0) continue;
            var fraction = Math.Clamp(((point.X - a.X) * dx + (point.Y - a.Y) * dy) / length, 0, 1);
            closest = Math.Min(closest, point.DistanceSquared(new(a.X + fraction * dx, a.Y + fraction * dy)));
        }
        return Math.Sqrt(closest);
    }

    private static ChartPoint[] ZoneShape(ChartPoint center, int region)
    {
        var shape = new[] { Grid(0, 0), Grid(SeaChart.Columns, 0),
            Grid(SeaChart.Columns, SeaChart.Rows), Grid(0, SeaChart.Rows) };
        for (var neighbor = 0; neighbor < ZoneCenters.Length; neighbor++)
        {
            if (neighbor == region) continue;
            var other = ZoneCenters[neighbor];
            var clipped = new List<ChartPoint>();
            for (var i = 0; i < shape.Length; i++)
            {
                var a = shape[i];
                var b = shape[(i + 1) % shape.Length];
                var first = a.DistanceSquared(center) - a.DistanceSquared(other);
                var second = b.DistanceSquared(center) - b.DistanceSquared(other);
                if (first <= 0) clipped.Add(a);
                if ((first <= 0) == (second <= 0)) continue;
                var fraction = first / (first - second);
                clipped.Add(new(a.X + fraction * (b.X - a.X), a.Y + fraction * (b.Y - a.Y)));
            }
            shape = clipped.ToArray();
        }
        return shape;
    }

    private static bool Contains(ChartPoint[] polygon, ChartPoint point)
    {
        var inside = false;
        for (var index = 0; index < polygon.Length; index++)
        {
            var (x1, y1) = polygon[index];
            var (x2, y2) = polygon[(index + 1) % polygon.Length];
            if ((y1 > point.Y) != (y2 > point.Y) && point.X < x1 + (x2 - x1) * (point.Y - y1) / (y2 - y1))
                inside = !inside;
        }
        return inside;
    }

    private static ChartPoint Grid(double x, double y) => new(x * SeaChart.Cell, y * SeaChart.Cell);
    private static ChartPoint AtlasGrid(double x, double y) => Grid(x * 1.2, y * 1.2);

    private static ChartPoint ParsePoint(string raw)
    {
        var comma = raw.IndexOf(',');
        return new(int.Parse(raw.AsSpan(0, comma), CultureInfo.InvariantCulture) * 1.2,
            int.Parse(raw.AsSpan(comma + 1), CultureInfo.InvariantCulture) * 1.2);
    }

    private static string Path(ChartPoint[] points) =>
        "M" + string.Join(' ', points.Select(point => FormattableString.Invariant($"{point.X:0.##},{point.Y:0.##}"))) + "Z";
}
