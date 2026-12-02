using System.Text.Json;

namespace AetherGotchi;

public sealed class CharacterRule
{
    public int H { get; set; }
    public int J { get; set; }
    public int Ill { get; set; }
    public int? Grow { get; set; }
    public int Min { get; set; }
    public int Max { get; set; }
    public int Doses { get; set; }
    public int Disc { get; set; }
    public int Count { get; set; }
    public double Win { get; set; }
    public string? Sleep { get; set; }
    public string? Wake { get; set; }
}

public sealed class AgingRule
{
    public int[] H { get; set; } = [];
    public int[] J { get; set; } = [];
}

public sealed class SimulationRules
{
    public Dictionary<string, CharacterRule> CharacterRules { get; set; } = new();
    public Dictionary<string, AgingRule> AgingRates { get; set; } = new();
}

public sealed class PetSimulation
{
    private static readonly Dictionary<string, int> AdultDays = new()
    {
        ["MAMETCHI"] = 16, ["GINJIROTCHI"] = 12, ["MASKUTCHI"] = 16,
        ["KUCHIPATCHI"] = 6, ["NYOROTCHI"] = 3, ["TARAKOTCHI"] = 4, ["BILL"] = 16
    };
    private readonly SimulationRules rules;

    public PetSimulation(string path) => rules = JsonSerializer.Deserialize<SimulationRules>(
        File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    public PetState Fresh(DateTime now, int? clock = null)
    {
        var seed = unchecked((uint)new DateTimeOffset(now).ToUnixTimeMilliseconds());
        return new PetState
        {
            LastUtc = now, Clock = clock ?? (DateTime.Now.Hour * 60 + DateTime.Now.Minute),
            Rng = unchecked((int)(seed == 0 ? 1u : seed))
        };
    }

    private CharacterRule Rule(PetState s) => rules.CharacterRules[s.Character];
    private static int Clamp(int x, int min, int max) => Math.Clamp(x, min, max);
    private static void Call(PetState s, string key)
    {
        if (!s.Calls.ContainsKey(key)) s.Calls[key] = new CallState { Until = s.Minutes + 15, Stage = s.Stage };
    }

    private void Reconcile(PetState s)
    {
        if (s.Phase is "EGG" or "DEAD") return;
        if (s.Hungry == 0) { s.ZeroH ??= s.Awake; Call(s, "HUNGER"); }
        else { s.ZeroH = null; s.Calls.Remove("HUNGER"); }
        if (s.Happy == 0) { s.ZeroJ ??= s.Awake; Call(s, "HAPPINESS"); }
        else { s.ZeroJ = null; s.Calls.Remove("HAPPINESS"); }
        if (s.Asleep && s.Light) Call(s, "LIGHT"); else s.Calls.Remove("LIGHT");
        if (!s.Asleep && s.Sick == 0 && s.Hungry > 0 && s.Happy > 0 &&
            s.DisciplineRemaining > 0 && s.DisciplineCountdown <= 0 && !s.Calls.ContainsKey("DISCIPLINE"))
        {
            Call(s, "DISCIPLINE");
            s.DisciplineRemaining--;
            s.DisciplineCountdown = Rule(s).Count;
        }
    }
    private void Illness(PetState s)
    {
        if (s.Sick == 0) { s.Sick = Rule(s).Doses; s.SickAt = s.Awake; }
    }
    private static void Death(PetState s, string reason)
    {
        s.Phase = "DEAD"; s.DeathReason = reason; s.Calls.Clear(); s.Paused = false;
    }
    private (int h, int j) Intervals(PetState s)
    {
        if (!rules.AgingRates.TryGetValue(s.Character, out var a)) return (Rule(s).H, Rule(s).J);
        return (a.H[Math.Min(s.Aging, a.H.Length - 1)], a.J[Math.Min(s.Aging, a.J.Length - 1)]);
    }
    private void Enter(PetState s, string character, string phase, int? discipline = null)
    {
        var previous = s.Character;
        s.Character = character; s.Phase = phase; s.Stage++;
        s.StageAge = s.StageAwake = s.Mistakes = s.Aging = 0;
        s.AgingStarted = false;
        var r = Rule(s);
        s.Disc = discipline ?? r.Disc;
        s.Weight = Clamp(s.Weight, r.Min, r.Max);
        s.HNext = s.Awake + r.H; s.JNext = s.Awake + r.J;
        s.PoopNext = s.Awake + (phase == "CHILD" ? 5 : 180);
        s.IllNext = s.Awake + r.Ill;
        s.DisciplineCountdown = r.Count;
        s.DisciplineRemaining = r.Count > 0 ? 4 - s.Disc : 0;
        s.Calls.Remove("DISCIPLINE");
        if (phase is "BABY" or "CHILD")
        {
            s.Hungry = phase == "BABY" ? 0 : 4; s.Happy = s.Hungry;
            s.Weight = r.Min; s.Calls.Clear(); s.PoopTimes.Clear();
            s.Sick = 0; s.ZeroH = s.ZeroJ = null; s.Snacks.Clear();
            s.Asleep = false; s.Light = true;
        }
        if (phase == "ADULT") s.Origin = previous;
        Reconcile(s);
    }
    public static string ChooseAdult(string teen, int type, int mistakes, int discipline)
    {
        if (teen == "TAMATCHI" && mistakes <= 2)
        {
            if (type == 1 && discipline == 4) return "MAMETCHI";
            if ((type == 1 && discipline == 3) || (type == 2 && discipline == 4)) return "GINJIROTCHI";
            return "MASKUTCHI";
        }
        if (type == 1 && discipline == 4) return "KUCHIPATCHI";
        if ((type == 1 && discipline == 3) || (type == 2 && discipline == 4)) return "NYOROTCHI";
        return "TARAKOTCHI";
    }
    private static int ClockMinutes(string value)
    {
        var parts = value.Split(':'); return int.Parse(parts[0]) * 60 + int.Parse(parts[1]);
    }
    private void SleepCheck(PetState s)
    {
        if (!rules.CharacterRules.TryGetValue(s.Character, out var r)) return;
        var desired = s.Phase == "BABY"
            ? s.StageAge >= 40 && s.StageAge < 45
            : s.Clock >= ClockMinutes(r.Sleep!) || s.Clock < ClockMinutes(r.Wake!);
        if (s.Asleep == desired) return;
        s.Asleep = desired;
        if (desired) { if (s.Light) Call(s, "LIGHT"); }
        else
        {
            s.Age++; s.Light = true; s.Calls.Remove("LIGHT");
            if (s.AgingStarted)
            {
                s.Aging = Math.Min(11, s.Aging + 1);
                var (h, j) = Intervals(s);
                s.HNext = s.Awake + h; s.JNext = s.Awake + j;
            }
        }
    }
    private void Tick(PetState s)
    {
        s.Minutes++; s.Clock = (s.Clock + 1) % 1440;
        if (s.Phase == "DEAD") return;
        s.StageAge++;
        if (s.Phase == "EGG") { if (s.StageAge >= 5) Enter(s, "BABYTCHI", "BABY"); return; }
        if (!s.Asleep) { s.Awake++; s.StageAwake++; }
        var r = Rule(s);
        if (s.Phase != "BABY")
        {
            var zero = Math.Max(s.ZeroH is null ? 0 : s.Awake - s.ZeroH.Value,
                s.ZeroJ is null ? 0 : s.Awake - s.ZeroJ.Value);
            if (zero >= 360 || (s.Sick > 0 && s.Awake - s.SickAt >= 180) || (s.Sick > 0 && zero >= 60))
            { Death(s, "neglect"); return; }
            if (AdultDays.TryGetValue(s.Character, out var days) &&
                s.StageAge >= Math.Max(1440, days * 1440 - 120 * s.Mistakes))
            { Death(s, "age"); return; }
        }
        foreach (var (key, call) in s.Calls.ToArray())
        {
            if (call.Missed || s.Minutes < call.Until) continue;
            if (key == "DISCIPLINE") { s.DiscMiss++; s.Calls.Remove(key); }
            else { call.Missed = true; s.TotalMistakes++; if (call.Stage == s.Stage) s.Mistakes++; }
        }
        SleepCheck(s);
        if (s.Phase == "BABY" && s.StageAwake >= 60) { Enter(s, "MARUTCHI", "CHILD"); SleepCheck(s); return; }
        if (s.Phase == "CHILD" && s.StageAwake >= r.Grow) 
        {
            var character = s.Mistakes <= 2 ? "TAMATCHI" : "KUCHITAMATCHI";
            s.TeenType = s.Disc >= 3 ? 1 : 2;
            Enter(s, character, "TEEN", s.TeenType == 1 ? 2 : 0); SleepCheck(s); return;
        }
        if (s.Phase == "TEEN" && s.StageAwake >= r.Grow)
        {
            Enter(s, ChooseAdult(s.Character, s.TeenType, s.Mistakes, s.Disc), "ADULT"); SleepCheck(s); return;
        }
        if (s.Character == "MASKUTCHI" && s.Origin == "TAMATCHI" && s.TeenType == 2 &&
            s.DiscTotal == 0 && s.StageAwake >= 2880)
        { Enter(s, "BILL", "SECRET"); SleepCheck(s); return; }
        if (s.Phase == "BABY")
        {
            if (s.StageAge is 15 or 45 && s.PoopTimes.Count < 4) s.PoopTimes.Add(s.Awake);
            if (s.StageAge == 33) Illness(s);
        }
        else if (!s.Asleep)
        {
            if (s.Awake >= s.PoopNext)
            { if (s.PoopTimes.Count < 4) s.PoopTimes.Add(s.Awake); s.PoopNext = s.Awake + 180; }
            if (s.Awake >= s.IllNext)
            { Illness(s); s.IllNext = s.Awake + r.Ill; if (AdultDays.ContainsKey(s.Character)) s.AgingStarted = true; }
        }
        if (s.PoopTimes.Count > 0 && s.Awake - s.PoopTimes[0] >= 180) Illness(s);
        if (!s.Asleep)
        {
            var (h, j) = Intervals(s);
            if (s.Awake >= s.HNext)
            { s.Hungry = Math.Max(0, s.Hungry - 1); s.HNext = s.Awake + h; s.DisciplineCountdown--; }
            if (s.Awake >= s.JNext)
            { s.Happy = Math.Max(0, s.Happy - 1); s.JNext = s.Awake + j; s.DisciplineCountdown--; }
        }
        Reconcile(s);
    }
    public bool Advance(PetState s, DateTime now)
    {
        if (now < s.LastUtc) { s.LastUtc = now; return true; }
        var count = (long)Math.Floor((now - s.LastUtc).TotalMinutes);
        if (count < 1) return false;
        s.LastUtc = s.LastUtc.AddMinutes(count);
        while (count > 0 && s.Phase != "DEAD") { Tick(s); count--; }
        if (count > 0) s.Clock = (int)((s.Clock + count) % 1440);
        return true;
    }
    public bool Action(PetState s, string action)
    {
        if (s.Phase is "EGG" or "DEAD") return false;
        var r = Rule(s); var misbehave = s.Calls.ContainsKey("DISCIPLINE");
        var ok = false;
        if (action == "MEAL" && !s.Asleep && s.Sick == 0 && !misbehave && s.Hungry < 4)
        { s.Hungry++; s.Weight = Clamp(s.Weight + 1, r.Min, r.Max); ok = true; }
        if (action == "SNACK" && !s.Asleep && s.Sick == 0)
        {
            s.Happy = Math.Min(4, s.Happy + 1); s.Weight = Clamp(s.Weight + 2, r.Min, r.Max);
            s.Snacks.RemoveAll(t => s.Awake - t >= 60); s.Snacks.Add(s.Awake);
            if (s.Phase == "BABY" && s.Snacks.Count >= 12) Death(s, "overfeed");
            else if (s.Snacks.Count >= 8) Illness(s);
            ok = true;
        }
        if (action == "CLEAN" && s.PoopTimes.Count > 0) { s.PoopTimes.Clear(); ok = true; }
        if (action == "MEDICINE" && s.Sick > 0) { s.Sick--; if (s.Sick == 0) s.SickAt = 0; ok = true; }
        if (action == "DISCIPLINE" && misbehave)
        { s.Disc = Math.Min(4, s.Disc + 1); s.DiscTotal++; s.Calls.Remove("DISCIPLINE"); ok = true; }
        if (action is "LIGHT_ON" or "LIGHT_OFF") { s.Light = action == "LIGHT_ON"; ok = true; }
        Reconcile(s);
        return ok;
    }
    public bool CanGame(PetState s) => rules.CharacterRules.ContainsKey(s.Character) &&
        s.Phase != "DEAD" && !s.Asleep && s.Sick == 0 && !s.Calls.ContainsKey("DISCIPLINE");
    public int Guess(PetState s, int direction)
    {
        uint x = unchecked((uint)s.Rng); x ^= x << 13; x ^= x >> 17; x ^= x << 5;
        s.Rng = unchecked((int)(x == 0 ? 1 : x));
        return ((uint)s.Rng / 4294967296.0) < Rule(s).Win ? direction : 1 - direction;
    }
    public void FinishGame(PetState s, int wins)
    {
        if (s.Phase == "DEAD" || !rules.CharacterRules.TryGetValue(s.Character, out var r)) return;
        s.Weight = Clamp(s.Weight - 1, r.Min, r.Max);
        if (wins >= 3) s.Happy = Math.Min(4, s.Happy + 1);
        Reconcile(s);
    }
}
