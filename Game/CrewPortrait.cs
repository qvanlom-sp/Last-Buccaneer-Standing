namespace Blackwake.Game;

internal readonly record struct CrewPortrait(int Tile, int Variant)
{
    public const int FirstVeteranId = 1000;
    // Named crewmates use fixed tiles. Captured gunners have a separate pool.
    private static readonly int[] VeteranTiles = [2, 4, 11, 15, 19, 20, 21, 22, 23];
    private const int StyleCount = 8;

    public int X => Tile % 5 * 25;
    public int Y => Tile / 5 * 25;
    public int Lighting => Variant / 2;
    public bool Mirrored => Variant % 2 == 1;

    public static CrewPortrait For(PirateCard card)
    {
        if (card.Id >= FirstVeteranId)
        {
            var design = VeteranDesign(card);
            return new(VeteranTiles[design % VeteranTiles.Length], design / VeteranTiles.Length);
        }

        var tile = card.Id switch
        {
            1 => 0, 2 => 1,
            10 => 5, 11 => 8, 12 => 9,
            20 => 3, 21 => 7, 22 => 6,
            30 => 12, 31 => 13, 32 => 16, 33 => 18,
            40 => 24, 41 => 14, 42 => 10, 43 => 17,
            _ => 2
        };
        return new(tile, 0);
    }

    public static int ChooseVeteranDesign(IEnumerable<PirateCard> roster, Random random)
    {
        var faces = VeteranTiles.Length;
        var count = faces * StyleCount;
        var start = random.Next(count);
        var used = roster.Select(VeteranDesign).ToHashSet();
        var usedFaces = used.Select(design => design % faces).ToHashSet();
        for (var offset = 0; offset < faces; offset++)
        {
            var face = (start + offset) % faces;
            if (!usedFaces.Contains(face)) return start / faces * faces + face;
        }
        for (var offset = 0; offset < count; offset++)
        {
            var design = (start + offset) % count;
            if (!used.Contains(design)) return design;
        }
        return start;
    }

    private static int VeteranDesign(PirateCard card) =>
        Math.Max(0, card.PortraitDesign ?? card.Id - FirstVeteranId) % (VeteranTiles.Length * StyleCount);
}
