namespace Blackwake.Game;

public sealed record LeaderboardEntry(string Username, int Completion, int Day, long NetWorth, bool Finished);
