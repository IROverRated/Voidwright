using Voidwright.Economy;

namespace Voidwright.Persistence;

public static class PersistenceChecks
{
    public static void Validate(AutonomyWorld world)
    {
        // 1. Underlying economic ledger & mass-balance must reconcile
        EconomyChecks.Reconcile(world.Economy);

        // 2. Active character ceiling is absolute
        if (world.ActiveCharacters.Count > world.HardCap)
            throw new InvalidDataException($"Active character count {world.ActiveCharacters.Count} exceeds HardCap {world.HardCap}.");

        // 3. No double-counting or resurrection between active and archived pools
        var activeIds = new HashSet<int>();
        foreach (var ch in world.ActiveCharacters)
        {
            if (!ch.Alive)
                throw new InvalidDataException($"Dead character {ch.Id} ({ch.Name}) still in ActiveCharacters.");
            if (!activeIds.Add(ch.Id))
                throw new InvalidDataException($"Duplicate active character ID {ch.Id}.");
            if (ch.PersonalCredits < 0)
                throw new InvalidDataException($"Negative personal credits for {ch.Name}.");
        }

        var archivedIds = new HashSet<int>();
        foreach (var arch in world.ArchivedCharacters)
        {
            if (activeIds.Contains(arch.Id))
                throw new InvalidDataException($"Character {arch.Id} ({arch.Name}) present in both Active and Archived pools!");
            if (!archivedIds.Add(arch.Id))
                throw new InvalidDataException($"Duplicate archived character ID {arch.Id}.");
        }

        // 4. Every assigned corporate CEO must be alive in ActiveCharacters
        foreach (var (firmId, ceoId) in world.FirmCeoByFirmId)
        {
            if (!activeIds.Contains(ceoId))
                throw new InvalidDataException($"Firm {firmId} CEO {ceoId} is not an active living character.");
        }

        // 5. Statistical populations cannot go negative
        foreach (var b in world.StatisticalPop)
        {
            if (b.Admin < 0 || b.Military < 0 || b.Corporate < 0 || b.Captains < 0 || b.Specialists < 0 || b.General < 0)
                throw new InvalidDataException($"Negative statistical population in system {b.SystemId}.");
        }
    }
}
