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
                if (next.Remaining > 1 && !(IsCharted(id) && IsThreat(TileAt(id))))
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
    public int PreviousTile(int id) => Legs[id].From;

    public int[] To(int destination)
    {
        if (CostTo(destination) == 0) return [];
        var path = new List<int>();
        for (var id = destination; id != origin; id = Legs[id].From) path.Add(id);
        path.Reverse();
        return path.ToArray();
    }
}
