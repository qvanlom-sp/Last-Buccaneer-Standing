namespace Blackwake.Game;

public sealed record MermaidOutcome(string Title, string Detail, bool Rewarded);

public sealed partial class Campaign
{
    public bool MermaidRevealed => !Save.MermaidInvestigated && Save.Revealed.Contains(Chart.MermaidTile);
    public bool CanInvestigateMermaid => Save.Position == Chart.MermaidTile && MermaidRevealed &&
        !Save.IncomingAttack.HasValue && !IsThreat(Here);

    public MermaidOutcome? InvestigateMermaid(Random? random = null)
    {
        if (!CanInvestigateMermaid) return null;
        Save.MermaidInvestigated = true;
        random ??= Random.Shared;

        MermaidOutcome outcome;
        if (random.Next(2) == 0)
        {
            var reward = random.Next(125, 300);
            Save.Gold += reward;
            outcome = new("The mermaid’s gift",
                $"The mermaid lifted a sea-worn purse from the shallows and tossed you {reward:N0} Doubloons.", true);
        }
        else if (Loadout.Crew.Count > 0)
        {
            var id = Loadout.Crew[random.Next(Loadout.Crew.Count)];
            var name = GetPirate(id).Name;
            RemoveCrew(id);
            outcome = new("The mermaid’s song", $"{name} followed the mermaid into the surf and never returned.", false);
        }
        else
        {
            outcome = new("The mermaid’s song", "Her song drifted over the empty deck. No crewmate answered.", false);
        }

        RecordWorth(WorthEvent.Discovery, $"{outcome.Title} · {outcome.Detail}");
        return outcome;
    }
}
