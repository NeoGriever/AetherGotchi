using System.Diagnostics;

namespace AetherGotchi;

public sealed class DeviceController
{
    private readonly PetSimulation simulation;
    private readonly Action<string> sound;
    private readonly Action save;
    private readonly Func<PetState> pet;
    public string Screen { get; private set; } = "HOME";
    public int Selection { get; private set; } = -1;
    public int Menu { get; private set; }
    public int Page { get; private set; }
    public int Round { get; private set; }
    public int Wins { get; private set; }
    public int? Direction { get; private set; }
    public bool Correct { get; private set; }
    public bool DeadAge { get; private set; }
    private DisplayAnimation? animation;
    private DateTime roundUntil;
    private bool roundLocked;
    private int roundStage;
    private int armedMenuIcon = -1;

    public DeviceController(PetSimulation simulation, Func<PetState> pet, Action<string> sound, Action save)
    { this.simulation = simulation; this.pet = pet; this.sound = sound; this.save = save; }

    public void Home(bool clearSelection = false)
    { Screen = "HOME"; if (clearSelection) Selection = -1; armedMenuIcon = -1; Direction = null; roundLocked = false; animation = null; }
    public void Animate(string kind, string previous = "")
    { animation = new DisplayAnimation(kind, previous, Stopwatch.GetTimestamp(), AnimationTiming.Duration(kind)); }
    public DisplayAnimationFrame? ActiveAnimation()
    {
        if (animation is not { } current) return null;
        var elapsed = (int)Stopwatch.GetElapsedTime(current.Started).TotalMilliseconds;
        if (elapsed < current.DurationMs)
            return new DisplayAnimationFrame(current.Kind, current.PreviousCharacter, elapsed);
        animation = null;
        return null;
    }
    public void Update(DateTime now)
    {
        if (!roundLocked || now < roundUntil) return;
        roundLocked = false;
        if (Screen != "GAME" || pet().Stage != roundStage || pet().Phase == "DEAD") return;
        Round++;
        if (Round == 5)
        { simulation.FinishGame(pet(), Wins); Screen = "RESULT"; save(); }
        Direction = null;
    }
    private void Care(string action)
    {
        var ok = simulation.Action(pet(), action);
        Home(); Animate(ok ? action : "REFUSE"); sound(ok ? "accept" : "refuse"); save();
    }
    private void StartGame()
    {
        if (!simulation.CanGame(pet())) { Care("REFUSE"); return; }
        Screen = "GAME"; Round = Wins = 0; Direction = null; roundLocked = false;
    }
    public void Press(int button)
    {
        var s = pet(); var key = "ABC"[button];
        armedMenuIcon = -1;
        animation = null;
        if (Screen == "CLOCK_SET")
        {
            if (key == 'A') s.Clock = (s.Clock + 60) % 1440;
            else if (key == 'B') s.Clock = (s.Clock + 1) % 1440;
            else Home();
            sound("button"); save(); return;
        }
        if (s.Phase == "DEAD") { if (key == 'C') DeadAge = !DeadAge; return; }
        if (Screen == "CLOCK") { if (key != 'A') Home(); }
        else if (Screen is "FOOD" or "LIGHT")
        {
            if (key == 'A') Menu = 1 - Menu;
            else if (key == 'C') Home();
            else
            {
                Care(Screen == "FOOD" ? (Menu == 0 ? "MEAL" : "SNACK") : (Menu == 0 ? "LIGHT_ON" : "LIGHT_OFF"));
                return;
            }
        }
        else if (Screen == "STATUS")
        { if (key == 'B') Page = (Page + 1) % 4; else if (key == 'C') Home(); }
        else if (Screen == "GAME")
        {
            if (key == 'C') Home();
            else if (!roundLocked)
            {
                var guess = key == 'A' ? 0 : 1;
                Direction = simulation.Guess(s, guess); Correct = Direction == guess;
                if (Correct) Wins++;
                roundStage = s.Stage; roundLocked = true; roundUntil = DateTime.UtcNow.AddMilliseconds(650);
            }
        }
        else if (Screen == "RESULT") { if (key == 'C') Home(); else StartGame(); }
        else
        {
            if (key == 'A') Selection = Selection >= 6 ? -1 : Selection + 1;
            else if (key == 'C') Selection = -1;
            else if (Selection < 0) Screen = "CLOCK";
            else if (s.Phase == "EGG") { Home(); sound("refuse"); return; }
            else
            {
                switch (Selection)
                {
                    case 0: Screen = "FOOD"; Menu = 0; break;
                    case 1: Screen = "LIGHT"; Menu = 0; break;
                    case 2: StartGame(); break;
                    case 3: Care("MEDICINE"); return;
                    case 4: Care("CLEAN"); return;
                    case 5: Screen = "STATUS"; Page = 0; break;
                    case 6: Care("DISCIPLINE"); return;
                }
            }
        }
        sound("button"); save();
    }
    public void ClickMenuIcon(int index)
    {
        if (index is < 0 or > 6 || pet().Phase == "DEAD") return;
        if (Screen == "HOME" && Selection == index && armedMenuIcon == index)
        {
            Press(1);
            return;
        }
        Home();
        Selection = index;
        armedMenuIcon = index;
        sound("button");
        save();
    }
    public void Rebirth(Action reset)
    {
        if (pet().Phase != "DEAD") return;
        reset();
        Home(true);
        DeadAge = false;
        Animate("REBIRTH");
        save();
    }
}

internal sealed record DisplayAnimation(string Kind, string PreviousCharacter, long Started, int DurationMs);
public readonly record struct DisplayAnimationFrame(string Kind, string PreviousCharacter, int ElapsedMs);
