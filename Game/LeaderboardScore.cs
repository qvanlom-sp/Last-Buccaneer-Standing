namespace Blackwake.Game;

public sealed record LeaderboardScore(int Completion, int Day, long NetWorth, bool Finished, Guid RunId);
