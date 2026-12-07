namespace Blackwake.Game;

public enum MysteryKind { Mermaid, ReefWreck, Castaway, FogLantern, SmugglerBuoy, Bottle }

public sealed record MysterySite(MysteryKind Kind, int Copy = 0)
{
    public const string Wreckers = "The Lantern Wreckers";
    public const int SmugglerStake = 55;

    public string Title => Kind switch
    {
        MysteryKind.ReefWreck => "Wreck on the reef",
        MysteryKind.Castaway => "Castaway’s signal",
        MysteryKind.FogLantern => "Lantern in the fog",
        MysteryKind.SmugglerBuoy => "Smuggler’s buoy",
        MysteryKind.Bottle => "Message in a bottle",
        _ => "Something moves in the shallows"
    };

    public string Hint => Kind switch
    {
        MysteryKind.ReefWreck => "There’s a cannon showing through the broken deck. The surf keeps pushing the wreck farther onto the reef.",
        MysteryKind.Castaway => "A lone sailor is waving torn canvas. Something darker moves on the horizon.",
        MysteryKind.FogLantern => "A steady light usually marks safe water. This one keeps moving.",
        MysteryKind.SmugglerBuoy => $"A smuggler’s mark promises a cut-price cannon. Leave {SmugglerStake} Doubloons to open the cache. Empty or full, the stake stays.",
        MysteryKind.Bottle => "A sealed bottle bumps against the hull. Something is rolled inside.",
        _ => ""
    };

    public string Action => Kind switch
    {
        MysteryKind.ReefWreck => "Salvage the wreck",
        MysteryKind.Castaway => "Rescue the sailor",
        MysteryKind.FogLantern => "Follow the light",
        MysteryKind.SmugglerBuoy => $"Stake {SmugglerStake} Doubloons",
        MysteryKind.Bottle => "Open the bottle",
        _ => "Investigate?"
    };

    public string Art
    {
        get
        {
            var slug = Kind switch
            {
                MysteryKind.ReefWreck => "wreck",
                MysteryKind.Castaway => "castaway",
                MysteryKind.FogLantern => "lantern",
                MysteryKind.SmugglerBuoy => "buoy",
                MysteryKind.Bottle => "bottle",
                _ => "mermaid"
            };
            return $"art/encounters/{slug}{(Copy == 1 ? "-2" : "")}.jpg";
        }
    }
}

public sealed record MysteryOutcome(string Title, string Detail, bool Favorable);

public sealed partial class Campaign
{
    private static readonly MysterySite Mermaid = new(MysteryKind.Mermaid);
    private static readonly CannonKind[] ReefSalvage = [CannonKind.Roundshot, CannonKind.Scatter, CannonKind.Heavy];
    private static readonly CannonKind[] SmugglerStock = [CannonKind.Heavy, CannonKind.Fire, CannonKind.Rapid];

    public IEnumerable<int> VisibleMysteryTiles =>
        Chart.MysterySites.Keys.Where(id => MysteryAt(id) is not null)
            .Concat(MermaidRevealed ? [Chart.MermaidTile] : []);

    public MysterySite? MysteryAt(int id)
    {
        if (id == Chart.MermaidTile) return MermaidRevealed ? Mermaid : null;
        return Save.Revealed.Contains(id) && !Save.InvestigatedMysteries.Contains(id)
            ? Chart.MysterySites.GetValueOrDefault(id) : null;
    }

    public MysterySite? NearbyMystery =>
        Save.IncomingAttack.HasValue || Save.MercyOffer is not null || IsThreat(Here) ? null : MysteryAt(Save.Position);

    public bool CanResolveMystery(MysterySite site) =>
        NearbyMystery == site && (site.Kind != MysteryKind.SmugglerBuoy || Save.Gold >= MysterySite.SmugglerStake);

    public MysteryOutcome? ResolveMystery(MysterySite site, Random? random = null)
    {
        if (!CanResolveMystery(site)) return null;
        if (site.Kind == MysteryKind.Mermaid)
            return InvestigateMermaid(random) is { } mermaid ? new(mermaid.Title, mermaid.Detail, mermaid.Rewarded) : null;

        Save.InvestigatedMysteries.Add(Save.Position);
        random ??= Random.Shared;
        var roll = random.Next(100);
        var outcome = site.Kind switch
        {
            MysteryKind.ReefWreck => SearchReef(roll, random),
            MysteryKind.Castaway => SearchCastaway(roll, site.Copy, random),
            MysteryKind.FogLantern => FollowLantern(roll),
            MysteryKind.SmugglerBuoy => SearchCache(roll, random),
            _ => ReadBottle(roll, random)
        };
        RecordWorth(WorthEvent.Discovery, $"{site.Title} · {outcome.Detail}");
        return outcome;
    }

    private MysteryOutcome SearchReef(int roll, Random random)
    {
        if (roll < 60)
            return RecoverCannon(ReefSalvage[random.Next(ReefSalvage.Length)], "Cannon salvaged", "You hauled a");

        var lost = MovesLeft;
        Save.SailedToday = Math.Max(Save.SailedToday, DailyMoves);
        return new("Run aground", lost == 0 ? "The tide pinned your ship to the reef until morning." :
            $"The reef cost you your remaining {(lost == 1 ? "move" : $"{lost} moves")} today.", false);
    }

    private MysteryOutcome SearchCastaway(int roll, int copy, Random random)
    {
        if (roll >= 65) return QueueMysteryAmbush("The False Colors", "Pirates sail out from behind the castaway’s signal.");

        var rating = Math.Clamp(34 + (PortsOwned - 1) * 4 + random.Next(3, 9), 35, 96);
        var name = copy == 0 ? "Silas Drift" : "Jonah Flint";
        var id = Loadout.MercyRecruits.Count == 0 ? CrewPortrait.FirstVeteranId : Loadout.MercyRecruits[^1].Id + 1;
        Save.MercyOffer = new(id, name, "A gunner rescued off a wreck. They offer to sail with you for free.",
            rating - 3, rating + 3, 0)
        {
            IsCastaway = true,
            PortraitDesign = CrewPortrait.ChooseVeteranDesign(Loadout.MercyRecruits, random)
        };
        return new("A sailor rescued", $"{name}, a {rating}-rated gunner, offered to join for free.", true);
    }

    private MysteryOutcome FollowLantern(int roll)
    {
        if (roll >= 65)
            return QueueMysteryAmbush(MysterySite.Wreckers, "The lantern was bait. The wreckers attack under a lightning storm.");

        var origin = Save.Position;
        var routes = new VoyageRoutes(origin);
        var queue = new Queue<int>();
        queue.Enqueue(origin);
        while (queue.TryDequeue(out var id))
        {
            if (Chart.Tiles[id].Encounter.Kind == EncounterKind.Fort && !IsOwnedIsland(id))
            {
                var port = Chart.Tiles[id].Encounter.Name;
                foreach (var leg in routes.To(id).Take(14))
                {
                    Save.Revealed.Add(leg);
                    Save.Revealed.UnionWith(Chart.Neighbors(leg));
                }
                return new("The pilot’s lantern", $"A pilot charted hidden waters toward {port}. Your ship stayed where it was.", true);
            }

            var cost = routes.CostTo(id) + 1;
            foreach (var next in Chart.Neighbors(id))
                if (routes.Legs.TryAdd(next, (id, cost))) queue.Enqueue(next);
        }

        Save.Gold += 40;
        return new("The pilot’s lantern", "The pilot had no new ports to show you and shared 40 Doubloons instead.", true);
    }

    private MysteryOutcome SearchCache(int roll, Random random)
    {
        Save.Gold -= MysterySite.SmugglerStake;
        return roll < 70
            ? RecoverCannon(SmugglerStock[random.Next(SmugglerStock.Length)], "The smuggler’s bargain", "Your stake bought a")
            : new("An empty cache", $"The cache was picked clean. Your {MysterySite.SmugglerStake} Doubloons are gone.", false);
    }

    private MysteryOutcome ReadBottle(int roll, Random random)
    {
        if (roll >= 70 && TaxIslands.MinBy(port => SeaChart.Distance(Save.Position, port.Id)) is { } port)
        {
            var rate = Math.Max(0, GetTaxRate(port.Id) - 5);
            Save.RevoltWarnings[port.Id] = rate;
            return new("A warning from shore",
                $"{port.Encounter.Name} will revolt at the next dawn unless its tax rate is {rate}% or lower. Use the Taxes menu before ending the day.", false);
        }

        var gold = random.Next(45, 116);
        Save.Gold += gold;
        return new("Buried savings", $"The note led you to a sandbar cache of {gold} Doubloons.", true);
    }

    private MysteryOutcome RecoverCannon(CannonKind cannon, string title, string lead)
    {
        Save.Stock[(int)cannon]++;
        return new(title, $"{lead} {Cannons[(int)cannon].Name.ToLowerInvariant()} aboard. It’s ready in the outfitter.", true);
    }

    private MysteryOutcome QueueMysteryAmbush(string name, string detail)
    {
        var difficulty = SeaChart.Difficulty(Here.Region);
        Save.MysteryAmbush = new(EncounterKind.Pirate, name, 52 + difficulty * 24, difficulty);
        Save.IncomingAttack = Save.Position;
        return new("An ambush", detail, false);
    }
}
