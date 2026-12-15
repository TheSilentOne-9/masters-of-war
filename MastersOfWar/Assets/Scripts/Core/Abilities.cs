using System;

namespace MastersOfWar.Core
{
    /// <summary>
    /// All ship-bound special abilities in Masters of War.
    /// Each ability is tied to a specific ship in the fleet; when that ship sinks, the ability is lost.
    /// </summary>
    public enum AbilityType
    {
        Sonar = 0,       // Size 2 ship (Submarine)
        HeavyAttack = 1, // Size 3 ship #1 (Destroyer)
        Shield = 2,      // Size 4 ship (Battleship)
        SmokeScreen = 3, // Size 3 ship #2 (Cruiser) - Phase 2
        Torpedo = 4      // Size 5 ship (Carrier) - Phase 2
    }

    /// <summary>
    /// Stores starting ability charges for a single player (used for Tablo 2 & Tablo 3 experiments).
    /// </summary>
    public sealed class AbilityLoadout
    {
        public readonly int[] Charges = new int[5];

        public int this[AbilityType type]
        {
            get => Charges[(int)type];
            set => Charges[(int)type] = value;
        }

        public AbilityLoadout Clone()
        {
            var copy = new AbilityLoadout();
            Array.Copy(Charges, copy.Charges, Charges.Length);
            return copy;
        }

        public static AbilityLoadout None() => new AbilityLoadout();

        public static AbilityLoadout Only(AbilityType type, int charges)
        {
            var loadout = new AbilityLoadout();
            loadout[type] = charges;
            return loadout;
        }

        /// <summary>
        /// Core three abilities from the thesis plan: Sonar (2), Heavy Attack (1), Shield (1).
        /// </summary>
        public static AbilityLoadout CoreThree()
        {
            var loadout = new AbilityLoadout();
            loadout[AbilityType.Sonar] = 2;
            loadout[AbilityType.HeavyAttack] = 1;
            loadout[AbilityType.Shield] = 1;
            return loadout;
        }
    }

    /// <summary>
    /// Represents a 2x2 area where Sonar detected at least one intact enemy ship segment.
    /// </summary>
    public readonly struct SonarZone
    {
        public readonly int X;
        public readonly int Y;

        public SonarZone(int x, int y)
        {
            X = x;
            Y = y;
        }

        public bool Contains(int cx, int cy) =>
            cx >= X && cx <= X + 1 && cy >= Y && cy <= Y + 1;
    }

    /// <summary>
    /// Command: Scans a 2x2 area (X..X+1, Y..Y+1) for intact enemy ship segments without dealing damage.
    /// </summary>
    public sealed class SonarAction : GameAction
    {
        public readonly int X;
        public readonly int Y;
        public bool ShipDetected { get; private set; }

        public SonarAction(int x, int y)
        {
            X = x;
            Y = y;
        }

        public override void Execute(Game game)
        {
            ShipDetected = game.ResolveSonar(X, Y);
        }
    }

    /// <summary>
    /// Command: Fires at two adjacent cells (1x2 horizontal or 2x1 vertical) in a single turn.
    /// </summary>
    public sealed class HeavyAttackAction : GameAction
    {
        public readonly int X;
        public readonly int Y;
        public readonly bool IsHorizontal;
        public ShotResult FirstResult { get; private set; }
        public ShotResult SecondResult { get; private set; }

        public HeavyAttackAction(int x, int y, bool isHorizontal)
        {
            X = x;
            Y = y;
            IsHorizontal = isHorizontal;
        }

        public override void Execute(Game game)
        {
            var results = game.ResolveHeavyAttack(X, Y, IsHorizontal);
            FirstResult = results.first;
            SecondResult = results.second;
        }
    }

    /// <summary>
    /// Command: Applies a one-hit shield to one of the player's own unsunk ships (selected by ship index).
    /// </summary>
    public sealed class ShieldAction : GameAction
    {
        public readonly int ShipIndex;

        public ShieldAction(int shipIndex)
        {
            ShipIndex = shipIndex;
        }

        public override void Execute(Game game)
        {
            game.ResolveShield(ShipIndex);
        }
    }
}