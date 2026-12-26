using Voidwright.Economy;

namespace Voidwright.Persistence;

public sealed class CharacterSkills
{
    public int Command { get; set; }
    public int Commerce { get; set; }
    public int Piloting { get; set; }
    public int Engineering { get; set; }
    public int Diplomacy { get; set; }
    public int Intrigue { get; set; }
}

public sealed class CharacterTraits
{
    public int Ambition { get; set; }
    public int Greed { get; set; }
    public int Loyalty { get; set; }
    public int Caution { get; set; }
    public int Honour { get; set; }
}

public sealed class Character
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public double AgeYears { get; set; }
    public double LifespanYears { get; init; } = 85.0;
    public string Role { get; set; } = "captain"; // "ceo", "admiral", "captain", "governor", "specialist", "heir"
    public int? FirmId { get; set; }
    public int SystemId { get; set; }
    public long PersonalCredits { get; set; }
    public Dictionary<int, int> SharesByFirm { get; set; } = new(); // FirmId -> share count (0..100)
    public int? HeirCharacterId { get; set; }
    public CharacterSkills Skills { get; set; } = new();
    public CharacterTraits Traits { get; set; } = new();
    public bool Alive { get; set; } = true;
    public bool Retired { get; set; }
    public int PromotedTick { get; init; }
}

public sealed record ArchivedCharacter(
    int Id,
    string Name,
    double AgeAtDeath,
    string FinalRole,
    int? FinalFirmId,
    int DeathTick,
    string CauseOfDeath,
    int? EstateRecipientId,
    long EstateCreditsTransferred,
    Dictionary<int, int> SharesTransferred,
    int? SuccessorCeoId);

public sealed class PendingVacancy
{
    public int Id { get; init; }
    public string Role { get; init; } = "captain";
    public int? FirmId { get; init; }
    public int SystemId { get; init; }
    public int CreatedTick { get; init; }
    public int RefillTick { get; init; }
    public string Reason { get; init; } = "";
}

public sealed class DelegatedFleet
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int FirmId { get; init; }
    public int? CommanderId { get; set; }
    public int HomeSystemId { get; init; }
    public int CurrentSystemId { get; set; }
    public int Ships { get; set; } = 4;
    public string Policy { get; set; } = "Patrol"; // "Patrol", "Escort", "Responding"
    public int? RespondingDisruptionIndex { get; set; }
    public int ResponseTicksRemaining { get; set; }
    public int PatrolsCompleted { get; set; }
    public int BlockadesCleared { get; set; }
}

public sealed record HistoryRecord(
    int Tick,
    int Year,
    string Kind,
    string Summary,
    int[] RelatedIds);

public sealed class StatisticalBucket
{
    public int SystemId { get; init; }
    public long Admin { get; set; }
    public long Military { get; set; }
    public long Corporate { get; set; }
    public long Captains { get; set; }
    public long Specialists { get; set; }
    public long General { get; set; }

    public long Total => Admin + Military + Corporate + Captains + Specialists + General;
}

public sealed class AutonomyWorld
{
    public const int TicksPerYear = 120;

    public int Seed { get; init; }
    public int HardCap { get; init; } = 24;
    public int StartYear { get; init; } = 2340;
    public int Tick { get; set; }
    public int CurrentYear => StartYear + Tick / TicksPerYear;
    public ulong RngState { get; set; }
    public int NextCharacterId { get; set; } = 1;
    public int NextVacancyId { get; set; } = 1;

    public EconomyWorld Economy { get; set; } = null!;
    public Dictionary<int, int> FirmCeoByFirmId { get; set; } = new();
    public List<StatisticalBucket> StatisticalPop { get; set; } = new();
    public List<Character> ActiveCharacters { get; set; } = new();
    public List<ArchivedCharacter> ArchivedCharacters { get; set; } = new();
    public List<PendingVacancy> PendingVacancies { get; set; } = new();
    public List<DelegatedFleet> DelegatedFleets { get; set; } = new();
    public List<HistoryRecord> History { get; set; } = new();

    public int PromotionsTotal { get; set; }
    public int DeathsTotal { get; set; }
    public int CorporateExpansions { get; set; }
    public long InitialPersonalCredits { get; set; }

    public double NextRand()
    {
        ulong v = RngState += 0x9E3779B97F4A7C15UL;
        v = (v ^ (v >> 30)) * 0xBF58476D1CE4E5B9UL;
        v = (v ^ (v >> 27)) * 0x94D049BB133111EBUL;
        return ((v ^ (v >> 31)) >> 11) / 9007199254740992d;
    }

    public int NextInt(int minInclusive, int maxExclusive) =>
        minInclusive + (int)(NextRand() * (maxExclusive - minInclusive));
}
