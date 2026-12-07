namespace Blackwake.Game;

public sealed partial class Campaign
{
    public int TotalPorts => Chart.Capitals.Length;
    public int TotalOverlords => Chart.Bosses.Count(id => id >= 0);
    public int PortsOwned => Chart.Capitals.Count(IsOwnedIsland);
    public int OverlordsDefeated => Chart.Bosses.Count(id => id >= 0 && Save.Cleared.Contains(id));
    public int Conquered => Enumerable.Range(0, TotalPorts).Count(region => ControlOf(region) == ZoneControl.Claimed);
    public bool VictoryPending => Save.VictoryDay.HasValue && !Save.VictorySeen;

    private void UpdateCampaignProgress()
    {
        Save.CompletionPercentage = (PortsOwned + OverlordsDefeated) * 100 / (TotalPorts + TotalOverlords);
        if (Save.CompletionPercentage == 100) Save.VictoryDay ??= Save.Day;
        if (Save.VictoryDay is { } day)
            Save.VictoryScore ??= new(100, day, NetWorth, true, Save.RunId);
    }
}
