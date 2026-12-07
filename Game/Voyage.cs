namespace Blackwake.Game;

public sealed partial class Campaign
{
    public VoyageRoutes GetRoutes()
    {
        var routes = new VoyageRoutes(Save.Position);
        if (Save.IncomingAttack.HasValue || MovesLeft == 0) return routes;

        var queue = new Queue<(int Id, int Remaining)>();
        queue.Enqueue((Save.Position, MovesLeft));
        while (queue.TryDequeue(out var next))
        {
            foreach (var id in Chart.Neighbors(next.Id))
            {
                if (!routes.Legs.TryAdd(id, (next.Id, MovesLeft - next.Remaining + 1))) continue;
                var tile = TileAt(id);
                if (next.Remaining > 1 && !((tile.Encounter.Kind == EncounterKind.Fort || IsCharted(id)) && IsThreat(tile)))
                    queue.Enqueue((id, next.Remaining - 1));
            }
        }
        return routes;
    }
}

public sealed class VoyageRoutes(int origin)
{
    internal Dictionary<int, (int From, int Cost)> Legs { get; } = new() { [origin] = (origin, 0) };

    public int CostTo(int id) => Legs.GetValueOrDefault(id).Cost;
    public IEnumerable<int> Tiles => Legs.Keys;
    public int PreviousTile(int id) => Legs[id].From;

    public string MovementOutline()
    {
        if (Legs.Count == 1) return "";
        const int cell = SeaChart.Cell;
        const int columns = SeaChart.Columns;
        const int stride = columns + 1;
        // Clockwise edges keep reachable water on the right, including around holes.
        ReadOnlySpan<int> steps = [1, stride, -1, -stride];
        var boundary = new Dictionary<int, int>();
        foreach (var id in Legs.Keys)
        {
            var column = id % columns;
            var vertex = id + id / columns;
            if (!Legs.ContainsKey(id - columns)) Edge(vertex, 0);
            if (column == columns - 1 || !Legs.ContainsKey(id + 1)) Edge(vertex + 1, 1);
            if (!Legs.ContainsKey(id + columns)) Edge(vertex + stride + 1, 2);
            if (column == 0 || !Legs.ContainsKey(id - 1)) Edge(vertex + stride, 3);
        }

        var path = new System.Text.StringBuilder();
        var visited = new HashSet<(int Vertex, int Direction)>();
        var contour = new List<(int X, int Y)>();
        foreach (var (vertex, edges) in boundary)
        for (var direction = 0; direction < 4; direction++)
        {
            if ((edges & (1 << direction)) == 0 || visited.Contains((vertex, direction))) continue;
            contour.Clear();
            var edge = (Vertex: vertex, Direction: direction);
            do
            {
                visited.Add(edge);
                var next = edge.Vertex + steps[edge.Direction];
                contour.Add(((edge.Vertex % stride + next % stride) * cell / 2,
                    (edge.Vertex / stride + next / stride) * cell / 2));

                // Keep diagonally touching cells separate at an ambiguous corner.
                var candidates = boundary[next];
                var right = (edge.Direction + 1) % 4;
                var forward = edge.Direction;
                var nextDirection = (candidates & (1 << right)) != 0 ? right :
                    (candidates & (1 << forward)) != 0 ? forward : (forward + 3) % 4;
                edge = (next, nextDirection);
            }
            while (edge != (vertex, direction));

            // Edge midpoints flatten the stair steps. Round the remaining bends locally
            // so the outline never crosses the center of a reachable or unreachable cell.
            Point('M', Toward(contour[^1], contour[0]));
            for (var i = 0; i < contour.Count; i++)
            {
                var here = contour[i];
                var before = contour[(i + contour.Count - 1) % contour.Count];
                var after = contour[(i + 1) % contour.Count];
                var incoming = (X: here.X - before.X, Y: here.Y - before.Y);
                var outgoing = (X: after.X - here.X, Y: after.Y - here.Y);
                if (incoming.X * outgoing.Y == incoming.Y * outgoing.X) continue;
                Point('L', Toward(here, before));
                Point('Q', here);
                Point(' ', Toward(here, after));
            }
            path.Append('Z');
        }
        return path.ToString();

        void Edge(int vertex, int direction) =>
            boundary[vertex] = boundary.GetValueOrDefault(vertex) | (1 << direction);
        void Point(char command, (int X, int Y) point) =>
            path.Append(command).Append(point.X).Append(',').Append(point.Y);
        static (int X, int Y) Toward((int X, int Y) from, (int X, int Y) to) =>
            (from.X + (to.X - from.X) / 4, from.Y + (to.Y - from.Y) / 4);
    }

    public int[] To(int destination)
    {
        if (CostTo(destination) == 0) return [];
        var path = new List<int>();
        for (var id = destination; id != origin; id = Legs[id].From) path.Add(id);
        path.Reverse();
        return path.ToArray();
    }
}
