namespace AetherGotchi;

public sealed class PetState
{
    public int Version { get; set; } = 2;
    public DateTime LastUtc { get; set; } = DateTime.UtcNow;
    public long Minutes { get; set; }
    public string Phase { get; set; } = "EGG";
    public string Character { get; set; } = "EGG";
    public int Stage { get; set; }
    public int StageAge { get; set; }
    public int StageAwake { get; set; }
    public int Awake { get; set; }
    public int Age { get; set; }
    public int Hungry { get; set; }
    public int Happy { get; set; }
    public int Weight { get; set; } = 5;
    public int Disc { get; set; }
    public int Mistakes { get; set; }
    public int TotalMistakes { get; set; }
    public int DiscMiss { get; set; }
    public int DiscTotal { get; set; }
    public int TeenType { get; set; } = 2;
    public string Origin { get; set; } = "";
    public Dictionary<string, CallState> Calls { get; set; } = new();
    public List<int> PoopTimes { get; set; } = new();
    public int Sick { get; set; }
    public int SickAt { get; set; }
    public List<int> Snacks { get; set; } = new();
    public int? ZeroH { get; set; }
    public int? ZeroJ { get; set; }
    public bool Asleep { get; set; }
    public bool Light { get; set; } = true;
    public int HNext { get; set; }
    public int JNext { get; set; }
    public int PoopNext { get; set; }
    public int IllNext { get; set; }
    public int DisciplineCountdown { get; set; }
    public int DisciplineRemaining { get; set; }
    public int Aging { get; set; }
    public bool AgingStarted { get; set; }
    public int Clock { get; set; } = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
    public bool Paused { get; set; }
    public int Rng { get; set; } = Environment.TickCount;
    public string? DeathReason { get; set; }

    public int StageMinutes { get; set; }
    public int AgeDays { get; set; }
    public int Discipline { get; set; }
    public int CareMistakes { get; set; }
    public int Poop { get; set; }
    public int SickDoses { get; set; }
    public bool LightOn { get; set; } = true;
    public bool Dead { get; set; }
    public int RandomSeed { get; set; }

    public void Migrate()
    {
        if (Version >= 2) return;
        StageAge = StageMinutes;
        StageAwake = StageMinutes;
        Age = AgeDays;
        Disc = Discipline;
        Mistakes = CareMistakes;
        Sick = SickDoses;
        Light = LightOn;
        if (Poop > 0) PoopTimes = Enumerable.Repeat(0, Math.Min(Poop, 4)).ToList();
        if (RandomSeed != 0) Rng = RandomSeed;
        if (Dead) Phase = "DEAD";
        Paused = false;
        Version = 2;
    }
}

public sealed class CallState
{
    public long Until { get; set; }
    public int Stage { get; set; }
    public bool Missed { get; set; }
}
