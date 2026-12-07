namespace Blackwake.Game;

public enum DiscountItem { Roundshot, Heavy, Scatter, Fire, Rapid, Barricade, Hull, Rigging, Sails, CrowsNest }

public sealed record PortDiscount(DiscountItem Item, int Percent)
{
    public string ItemName => Item switch
    {
        DiscountItem.Barricade => "Barricades",
        DiscountItem.Hull => "Reinforced hull",
        DiscountItem.Rigging => "Improved rigging",
        DiscountItem.Sails => "Sails",
        DiscountItem.CrowsNest => "Crow’s Nest",
        _ => Campaign.Cannons[(int)Item].Name
    };
}

public sealed partial class Campaign
{
    private static readonly PortDiscount[] PortDiscounts =
    [
        new(DiscountItem.Rapid, 20), new(DiscountItem.Barricade, 18), new(DiscountItem.Heavy, 18),
        new(DiscountItem.Rigging, 16), new(DiscountItem.Hull, 14), new(DiscountItem.Fire, 16),
        new(DiscountItem.Scatter, 20), new(DiscountItem.Roundshot, 23), new(DiscountItem.Rapid, 23),
        new(DiscountItem.CrowsNest, 22), new(DiscountItem.Heavy, 22), new(DiscountItem.Hull, 19),
        new(DiscountItem.Rigging, 21), new(DiscountItem.Fire, 22), new(DiscountItem.Sails, 26),
        new(DiscountItem.Hull, 24), new(DiscountItem.Scatter, 25)
    ];

    public static PortDiscount DiscountAt(int region) => PortDiscounts[region];
    public PortDiscount LocalDiscount => DiscountAt(Here.Region);

    public int CannonListPrice(CannonKind cannon)
    {
        var added = Math.Max(0, Save.Stock.Sum() - 2);
        return EquipmentPrice(Cannons[(int)cannon].Cost, added, 15);
    }

    public int CannonCost(CannonKind cannon) => Discount(CannonListPrice(cannon), (DiscountItem)cannon);
    public int BarricadeListPrice => EquipmentPrice(Shipyard.BarricadeCost, Loadout.Barricades, 22);
    public int BarricadeCost => Discount(BarricadeListPrice, DiscountItem.Barricade);
    public int HireCost(PirateCard recruit) => recruit.Cost + 12 + Math.Max(0, recruit.Overall - 35) * 2;

    internal static int UpgradeListPrice(UpgradeKind kind, int level) =>
        Improvements[(int)kind].Cost + level * (kind == UpgradeKind.Hull ? 62 + 25 * level : 52 + 22 * level);

    public int UpgradeCost(UpgradeKind kind) =>
        Discount(UpgradeListPrice(kind, Level(kind)), kind switch
        {
            UpgradeKind.Hull => DiscountItem.Hull,
            UpgradeKind.Rigging => DiscountItem.Rigging,
            UpgradeKind.Sails => DiscountItem.Sails,
            UpgradeKind.CrowsNest => DiscountItem.CrowsNest,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        });

    private int Discount(int price, DiscountItem item) =>
        LocalDiscount.Item == item ? (int)((price * (100L - LocalDiscount.Percent) + 50) / 100) : price;

    private static int EquipmentPrice(int basePrice, int owned, int surcharge) =>
        (int)Math.Min(1_000_000_000L, basePrice + (surcharge + 4L * owned) * owned);
}
