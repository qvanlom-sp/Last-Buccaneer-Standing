namespace Blackwake.Game;

public readonly record struct CrewDeparture(int PirateId, bool WalkPlank);

public sealed partial class Campaign
{
    private PirateCard? RollMercyOffer(Battle battle, Random random)
    {
        var chance = battle.Encounter.Kind switch
        {
            EncounterKind.Pirate => 8,
            EncounterKind.Overlord => 14,
            _ => 0
        };
        if (chance == 0 || random.Next(100) >= chance) return null;
        var veteran = battle.Enemy.Guns.Select(gun => gun.Gunner)
            .OfType<PirateCard>().MaxBy(card => card.Overall);
        if (veteran is null) return null;

        var best = Loadout.Crew.Select(id => GetPirate(id).Overall).DefaultIfEmpty(30).Max();
        var rating = Math.Min(100, best + random.Next(4, 8));
        var difference = Math.Clamp((veteran.Swiftness - veteran.Accuracy) / 2, -8, 8);
        difference = Math.Clamp(difference, -Math.Min(rating, 100 - rating), Math.Min(rating, 100 - rating));
        var id = Loadout.MercyRecruits.Count == 0 ? CrewPortrait.FirstVeteranId : Loadout.MercyRecruits[^1].Id + 1;
        return new(id, veteran.Name, $"A veteran gunner from {battle.Encounter.Name}.",
            rating + difference, rating - difference, 0)
        {
            PortraitDesign = CrewPortrait.ChooseVeteranDesign(Loadout.MercyRecruits, random)
        };
    }

    public bool CrewFull => Loadout.Crew.Count >= Ship.CrewCapacity;

    public (int Filled, int Replaced) AutoAssignCrew()
    {
        if (!CanOutfit) return default;
        var cannons = Loadout.Mounts.Select((mount, index) => (mount, index))
            .Where(slot => slot.mount.Cannon.HasValue).ToArray();
        var assignedIds = cannons.Select(slot => slot.mount.GunnerId).OfType<int>().ToHashSet();
        var available = Loadout.Crew.Where(id => !assignedIds.Contains(id))
            .Select(GetPirate).OrderByDescending(card => card.Overall).ToArray();
        if (available.Length == 0) return default;

        var filled = 0;
        foreach (var (mount, index) in cannons)
        {
            if (mount.GunnerId.HasValue) continue;
            Loadout.Mounts[index] = mount with { GunnerId = available[filled++].Id };
            if (filled == available.Length) return (filled, 0);
        }

        var replaced = 0;
        var incumbents = cannons.Where(slot => slot.mount.GunnerId.HasValue)
            .Select(slot => (slot.index, slot.mount, Rating: GetPirate(slot.mount.GunnerId!.Value).Overall))
            .OrderBy(gunner => gunner.Rating);
        foreach (var (index, mount, rating) in incumbents)
        {
            var next = available[filled + replaced];
            if (next.Overall <= rating) break;
            Loadout.Mounts[index] = mount with { GunnerId = next.Id };
            if (filled + ++replaced == available.Length) break;
        }
        return (filled, replaced);
    }

    private bool CanAddCrew(int? replacement) =>
        replacement is { } id ? Loadout.Crew.Count <= Ship.CrewCapacity && Loadout.Crew.Contains(id) : !CrewFull;

    public bool DismissCrew(int id) => CanOutfit && RemoveCrew(id);

    public bool TrimCrewForOffer(int id) =>
        Save.MercyOffer is not null && Loadout.Crew.Count > Ship.CrewCapacity && RemoveCrew(id);

    private bool RemoveCrew(int id)
    {
        if (!Loadout.Crew.Remove(id)) return false;
        Loadout.HiredCrewRatings.Remove(id);
        Loadout.MercyRecruits.RemoveAll(card => card.Id == id);
        for (var i = 0; i < Loadout.Mounts.Count; i++)
        {
            var mount = Loadout.Mounts[i];
            if (mount.GunnerId == id) Loadout.Mounts[i] = mount with { GunnerId = null };
        }
        return true;
    }

    public bool AnswerMercyOffer(bool accept, int? replacement = null)
    {
        if (Save.MercyOffer is not { } offer || (accept && !CanAddCrew(replacement))) return false;
        Save.MercyOffer = null;
        if (!accept) return true;
        if (replacement is { } id) RemoveCrew(id);
        Loadout.MercyRecruits.Add(offer);
        Loadout.Crew.Add(offer.Id);
        Save.Report = new("A new crewmate", $"{offer.Name} joined your crew for free.");
        return true;
    }
}
