namespace YourLead.Engine;

/// <summary>The four suits. Clubs/Spades are black; Diamonds/Hearts are red.</summary>
public enum Suit
{
    Clubs,
    Diamonds,
    Hearts,
    Spades,
}

/// <summary>
/// Euchre uses a 24-card deck: 9, 10, J, Q, K, A. Numeric values are chosen so a
/// higher value means a higher natural rank.
/// </summary>
public enum Rank
{
    Nine = 9,
    Ten = 10,
    Jack = 11,
    Queen = 12,
    King = 13,
    Ace = 14,
}

/// <summary>
/// The four seats, clockwise. North+South form one partnership, East+West the other.
/// Seat order is the turn order (each player's left-hand opponent is the next seat).
/// </summary>
public enum Seat
{
    North = 0,
    East = 1,
    South = 2,
    West = 3,
}

/// <summary>The two partnerships.</summary>
public enum Team
{
    NorthSouth = 0,
    EastWest = 1,
}

/// <summary>An immutable playing card.</summary>
public readonly record struct Card(Suit Suit, Rank Rank)
{
    public override string ToString() => $"{RankText}{SuitText}";

    public string RankText => Rank switch
    {
        Rank.Nine => "9",
        Rank.Ten => "10",
        Rank.Jack => "J",
        Rank.Queen => "Q",
        Rank.King => "K",
        Rank.Ace => "A",
        _ => "?",
    };

    public string SuitText => Suit switch
    {
        Suit.Clubs => "C",
        Suit.Diamonds => "D",
        Suit.Hearts => "H",
        Suit.Spades => "S",
        _ => "?",
    };
}

/// <summary>Seat/Team/suit helpers shared across the engine.</summary>
public static class Seats
{
    public static readonly Seat[] All = { Seat.North, Seat.East, Seat.South, Seat.West };

    /// <summary>The next seat clockwise (the acting player's left-hand opponent).</summary>
    public static Seat Next(this Seat seat) => (Seat)(((int)seat + 1) % 4);

    /// <summary>The partner sitting directly across the table.</summary>
    public static Seat Partner(this Seat seat) => (Seat)(((int)seat + 2) % 4);

    /// <summary>The partnership a seat belongs to.</summary>
    public static Team Team(this Seat seat) =>
        ((int)seat % 2 == 0) ? Engine.Team.NorthSouth : Engine.Team.EastWest;

    /// <summary>The opposing partnership.</summary>
    public static Team Other(this Team team) =>
        team == Engine.Team.NorthSouth ? Engine.Team.EastWest : Engine.Team.NorthSouth;
}
