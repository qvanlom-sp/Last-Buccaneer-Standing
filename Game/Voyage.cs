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
        var path = new System.Text.StringBuilder();
        const int cell = SeaChart.Cell;
        const int columns = SeaChart.Columns;
        foreach (var id in Legs.Keys)
        {
            var column = id % columns;
            var x = column * cell;
            var y = id / columns * cell;
            if (!Legs.ContainsKey(id - columns)) Edge(x, y, 'h');
            if (!Legs.ContainsKey(id + columns)) Edge(x, y + cell, 'h');
            if (column == 0 || !Legs.ContainsKey(id - 1)) Edge(x, y, 'v');
            if (column == columns - 1 || !Legs.ContainsKey(id + 1)) Edge(x + cell, y, 'v');
        }
        return path.ToString();

        void Edge(int x, int y, char direction) =>
            path.Append('M').Append(x).Append(',').Append(y).Append(direction).Append(cell);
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
