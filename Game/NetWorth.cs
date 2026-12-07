namespace Blackwake.Game;

public enum WorthEvent { Daily, Assets, Raid, Victory, Defeat, Revolt, Discovery }

public sealed record WorthPoint(int Day, long Value, WorthEvent Kind, string? Detail);

public sealed partial class Campaign
{
    private const int HistoryLimit = 1024;

    public long NetWorth
    {
        get
        {
            long value = Save.Gold;
            for (var kind = 0; kind < Cannons.Length; kind++)
                value += (long)Save.Stock[kind] * Cannons[kind].Cost;
            value += (long)Loadout.Barricades * Shipyard.BarricadeCost;
            foreach (var ship in Loadout.Fleet) value += Shipyard.GetShip(ship).Cost;
            foreach (var id in Loadout.Crew)
            {
                var card = GetPirate(id);
                value += card.Cost > 0 ? HireCost(card) : card.Overall * 2;
            }
            foreach (var kind in Enum.GetValues<UpgradeKind>())
            {
                var level = Level(kind);
                for (var purchased = 0; purchased < level; purchased++) value += UpgradeListPrice(kind, purchased);
            }
            return value;
        }
    }

    public LeaderboardScore CurrentScore => Save.VictoryScore ?? new(Save.CompletionPercentage, Save.Day, NetWorth, false, Save.RunId);

    public void RecordWorth(WorthEvent kind = WorthEvent.Assets, string? detail = null)
    {
        var history = Save.WorthHistory;
        var point = new WorthPoint(Save.Day, NetWorth, kind, detail);
        if (history.Count > 0)
        {
            var previous = history[^1];
            if (detail is null && previous.Day == point.Day && previous.Value == point.Value) return;
            if (kind == WorthEvent.Assets && previous.Kind == WorthEvent.Assets && previous.Day == point.Day)
            {
                history[^1] = point;
                return;
            }
        }
        if (history.Count >= HistoryLimit) history.RemoveRange(0, history.Count - HistoryLimit + 1);
        history.Add(point);
    }
}
