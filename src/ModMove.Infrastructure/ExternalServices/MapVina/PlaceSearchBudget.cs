namespace ModMove.Infrastructure.ExternalServices.MapVina;

/// <summary>
/// What MapVina last said about the key's daily allowance (header X-RateLimit-Remaining-Day, shared by every MapVina API of the
/// key). Address suggestions stop when little is left, so the fare estimate and the order lookups of the day are never starved.
/// </summary>
public sealed class PlaceSearchBudget(TimeProvider time)
{
    /// <summary>Suggestions are refused below this many calls left in the day; fare estimates (3 calls each) keep using them.</summary>
    public const int Reserve = 1000;

    private (int Remaining, DateTimeOffset ResetAt)? _last;

    public void Record(int remaining, int secondsToReset) =>
        _last = (remaining, time.GetUtcNow().AddSeconds(Math.Max(secondsToReset, 0)));

    /// <summary>False once MapVina reported fewer than <see cref="Reserve"/> calls left and the day has not reset yet.</summary>
    public bool HasRoom()
    {
        var last = _last;
        return last is null || time.GetUtcNow() >= last.Value.ResetAt || last.Value.Remaining >= Reserve;
    }
}
