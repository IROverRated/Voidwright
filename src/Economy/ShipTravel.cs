namespace Voidwright.Economy;

// Shared leg/fuel advance for Hauler (lane routes) and Miner (intra-system
// legs). Owns the fuel-burn accounting so both ship types burn identically:
// burn is charged only for distance actually travelled, and a leg is never
// started when the remaining fuel cannot complete it.
public static class ShipTravel
{
    public enum LegStatus { Moving, Arrived, Blocked }

    // Advance one leg of length legLength from progress (distance already
    // covered on this leg) using up to speed units of travel. Returns the
    // new progress and whether the leg completed. Fuel is debited by ref;
    // consumed fuel is booked to ConsumedByDemand[Fuel] for conservation.
    public static (LegStatus Status, double NewProgress, int NewFuel) AdvanceLeg(EconomyWorld world, double legLength, double progress,
        double speed, int fuel)
    {
        if (legLength <= 0 || progress + 1e-6 >= legLength) return (LegStatus.Arrived, progress, fuel);
        int remainingBurn = (int)Math.Floor(legLength * world.FuelUnitsPerDistance)
            - (int)Math.Floor(progress * world.FuelUnitsPerDistance);
        if (fuel < remainingBurn) return (LegStatus.Blocked, progress, fuel);
        double stepDist = Math.Min(speed, legLength - progress);
        int burn = (int)Math.Floor((progress + stepDist) * world.FuelUnitsPerDistance)
                 - (int)Math.Floor(progress * world.FuelUnitsPerDistance);
        if (burn > 0)
        {
            int actualBurn = Math.Min(burn, fuel);
            fuel -= actualBurn;
            world.Inventory.ConsumedByDemand[Commodity.Fuel] += actualBurn;
        }
        double newProgress = progress + stepDist;
        return (newProgress + 1e-6 >= legLength ? LegStatus.Arrived : LegStatus.Moving, newProgress, fuel);
    }

    // Advance a multi-system route (Hauler). Mutates contract RouteStep /
    // LegProgress and the ship's current system via the supplied accessors.
    public static (Simulator.MoveStatus Status, int Fuel, int CurrentSystemId) AdvanceAlongRoute(EconomyWorld world, int currentSystemId,
        double speed, int fuel, TradeContract c)
    {
        if (c.Route.Length == 0 || c.RouteStep >= c.Route.Length - 1) return (Simulator.MoveStatus.Arrived, fuel, currentSystemId);
        double remainingSpeed = speed;
        while (remainingSpeed > 1e-6 && c.RouteStep < c.Route.Length - 1)
        {
            int fromSys = c.Route[c.RouteStep];
            int toSys = c.Route[c.RouteStep + 1];
            if (Pathfinding.IsLaneDisrupted(world, fromSys, toSys)) return (Simulator.MoveStatus.Blocked, fuel, currentSystemId);
            double legLen = Math.Max(1.0, Pathfinding.Distance(world.Map, fromSys, toSys));
            var (status, newProgress, newFuel) = AdvanceLeg(world, legLen, c.LegProgress, remainingSpeed, fuel);
            if (status == LegStatus.Blocked) return (Simulator.MoveStatus.Blocked, fuel, currentSystemId);
            remainingSpeed -= newProgress - c.LegProgress;
            c.LegProgress = newProgress;
            fuel = newFuel;
            if (status == LegStatus.Arrived)
            {
                c.RouteStep++;
                c.LegProgress = 0;
                currentSystemId = toSys;
                world.LaneTransitLog.Add((world.Tick, fromSys, toSys));
                if (world.LaneTransitLog.Count > 2000) world.LaneTransitLog.RemoveAt(0);
            }
        }
        return (c.RouteStep >= c.Route.Length - 1 ? Simulator.MoveStatus.Arrived : Simulator.MoveStatus.Moving, fuel, currentSystemId);
    }
}
