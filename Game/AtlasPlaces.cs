namespace Blackwake.Game;

public sealed record Region(string Name, string Color, string Port, double Longitude, double Latitude,
    string? Overlord, int Tier, int Market, int Skulls, string History, string? PortraitSlug = null);

internal static class AtlasPlaces
{
    // Captains and dates are drawn from several eras. Their simultaneous rule is fictional.
    internal static readonly Region[] Regions =
    [
        new("Bahama Banks", "#69d8c9", "Nassau", -77.34, 25.08, null, 0, 0, 1, "A pirate haven on New Providence."),
        new("Florida Straits", "#e9af69", "St. Augustine", -81.29, 29.89, "Robert Searles", 0, 1, 2,
            "An English raider who struck Spanish St. Augustine by night in 1668.", "robert-searles"),
        new("Lowcountry", "#cab2ee", "Charles Town", -79.93, 32.78, "Charles Vane", 1, 2, 3,
            "A pirate of the Bahamas who preyed on shipping outside Charles Town in 1718.", "charles-vane"),
        new("Cape Fear", "#e8ad8a", "Cape Fear Inlet", -78.00, 33.84, "Stede Bonnet", 0, 1, 2,
            "Known as the Gentleman Pirate, Bonnet left a life of privilege in Barbados and was captured at Cape Fear in 1718.", "stede-bonnet"),
        new("Outer Banks", "#90c9ff", "Beaufort Inlet", -76.67, 34.69, "Edward “Blackbeard” Teach", 2, 3, 5,
            "Blackbeard sailed the Carolina coast aboard Queen Anne’s Revenge, which ran aground near Beaufort.", "blackbeard"),
        new("Cuban Waters", "#f39098", "Havana", -82.37, 23.14, "Jacques de Sores", 0, 1, 2,
            "A French corsair who captured and burned Havana in 1555.", "jacques-de-sores"),
        new("Jamaican Waters", "#f3cc83", "Port Royal", -76.84, 17.94, "John “Calico Jack” Rackham", 1, 2, 3,
            "Calico Jack sailed with Anne Bonny and Mary Read before he was tried for piracy in Jamaica in 1720.", "calico-jack"),
        new("Windward Passage", "#b6adfa", "Tortuga", -72.79, 20.06, "François l’Olonnais", 1, 2, 3,
            "A feared French buccaneer who used Tortuga as a base for raids on the Spanish Main.", "francois-lolonnais"),
        new("Bay of Campeche", "#deb481", "Campeche", -90.54, 19.85, "Laurens “Lorencillo” de Graaf", 1, 2, 3,
            "A Dutch buccaneer nicknamed Lorencillo, de Graaf helped lead the raid on Campeche in 1685.", "laurens-de-graaf"),
        new("Spanish Main", "#71c9d3", "Portobelo", -79.65, 9.56, "Henry Morgan", 2, 3, 4,
            "The Welsh buccaneer led the 1668 sack of Portobelo and later became lieutenant governor of Jamaica.", "henry-morgan"),
        new("Cartagena Roads", "#f59d79", "Cartagena", -75.55, 10.42, "Jean-Baptiste du Casse", 2, 3, 4,
            "A French naval officer who brought buccaneers to the 1697 expedition against Cartagena.", "jean-baptiste-du-casse"),
        new("Puerto Rico Passage", "#9dd9a1", "San Juan", -66.11, 18.47, "Francis Drake", 1, 2, 3,
            "The Elizabethan privateer circumnavigated the globe and later led a failed attack on San Juan in 1595.", "francis-drake"),
        new("Lesser Antilles", "#e993cb", "Saint-Pierre", -61.18, 14.74, "Olivier “La Buse” Levasseur", 1, 2, 3,
            "A French pirate called La Buse, Levasseur raided in the Caribbean before sailing for the Indian Ocean.", "olivier-levasseur"),
        new("Pernambuco Coast", "#e6be88", "Recife", -34.87, -8.05, "James Lancaster", 2, 3, 4,
            "An English privateer who led the 1595 raid on Recife, then commanded the East India Company’s first voyage.", "james-lancaster"),
        new("Bay of All Saints", "#84dcc0", "Salvador", -38.52, -12.97, "Bartholomew “Black Bart” Roberts", 2, 3, 5,
            "Known as Black Bart, Roberts intercepted a Portuguese fleet in the Bay of All Saints in 1719.", "bartholomew-roberts"),
        new("Guanabara Bay", "#b3b5ff", "Rio de Janeiro", -43.17, -22.91, "René Duguay-Trouin", 2, 3, 5,
            "The French privateer turned naval officer captured Rio de Janeiro and held it for ransom in 1711.", "rene-duguay-trouin"),
        new("São Vicente Coast", "#ed9c90", "Santos", -46.31, -23.96, "Thomas Cavendish", 2, 3, 4,
            "An Elizabethan circumnavigator who occupied and plundered Santos on his final voyage in 1591.", "thomas-cavendish")
    ];
}
