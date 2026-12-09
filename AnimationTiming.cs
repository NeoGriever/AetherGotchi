namespace AetherGotchi;

public static class AnimationTiming
{
    public const int IdleStepMs = 650;
    public const int FeedingStepMs = 500;
    public const int FeedingSteps = 6;
    public const int CareStepMs = 400;
    public const int EvolutionStepMs = 350;
    public const int RebirthDurationMs = 1400;

    public static int Duration(string kind) => kind switch
    {
        "MEAL" or "SNACK" => FeedingStepMs * FeedingSteps,
        "EVOLUTION" or "HATCH" => EvolutionStepMs * 6,
        "REBIRTH" => RebirthDurationMs,
        _ => CareStepMs * 4
    };

    public static int PingPong(long elapsedMs, int stepMs, int positions)
    {
        if (positions < 2) return 0;
        var period = 2 * (positions - 1);
        var frame = (int)(Math.Max(0, elapsedMs) / stepMs % period);
        return frame < positions ? frame : period - frame;
    }

    public static int FeedingStep(int elapsedMs) =>
        Math.Clamp(elapsedMs / FeedingStepMs, 0, FeedingSteps - 1);

    public static int VisibleFoodColumns(int width, int step) =>
        (int)Math.Ceiling(width *
            (FeedingSteps - 1 - Math.Clamp(step, 0, FeedingSteps - 1)) / (double)(FeedingSteps - 1));
}
