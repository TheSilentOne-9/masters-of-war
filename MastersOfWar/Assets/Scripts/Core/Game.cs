using System;
using System.Collections.Generic;

namespace MastersOfWar.Core
{
    public enum GamePhase
    {
        Placement,
        PlayerTurn,
        GameOver
    }

    /// <summary>
    /// Configurable rule set (parametric board size and fleet composition).
    /// </summary>
    public sealed class GameRules
    {
        public readonly int BoardSize;
        public readonly int[] FleetSizes;

        public GameRules(int boardSize, int[] fleetSizes)
        {
            BoardSize = boardSize;
            FleetSizes = fleetSizes;
        }

        public static GameRules Classic() => new GameRules(10, new[] { 5, 4, 3, 3, 2 });
    }

    /// <summary>
    /// Command pattern base class: every player or AI move is encapsulated as an action object.
    /// </summary>
    public abstract class GameAction
    {
        public int PlayerIndex { get; internal set; }
        public abstract void Execute(Game game);
    }

    /// <summary>
    /// Standard single-cell shot command.
    /// </summary>
    public sealed class FireAction : GameAction
    {
        public readonly int X;
        public readonly int Y;
        public ShotResult Result { get; private set; }

        public FireAction(int x, int y)
        {
            X = x;
            Y = y;
        }

        public override void Execute(Game game)
        {
            Result = game.ResolveShot(X, Y);
        }
    }

    /// <summary>
    /// Read-only observation view for a specific player or AI.
    /// Guarantees by the type system that an AI cannot peek at hidden enemy ships.
    /// </summary>
    public sealed class BoardView
    {
        private readonly CellState[,] cells;
        private readonly int[] availableCharges;

        public readonly int Size;
        public readonly List<int> RemainingShipSizes;
        public readonly List<SonarZone> ActiveSonarZones;
        public readonly List<int> DamagedUnsunkOwnShipIndices;

        public BoardView(CellState[,] cells, List<int> remainingShipSizes)
            : this(cells, remainingShipSizes, new int[5], new List<SonarZone>(), new List<int>())
        {
        }

        public BoardView(
            CellState[,] cells,
            List<int> remainingShipSizes,
            int[] availableCharges,
            List<SonarZone> activeSonarZones,
            List<int> damagedUnsunkOwnShipIndices)
        {
            this.cells = cells;
            Size = cells.GetLength(0);
            RemainingShipSizes = remainingShipSizes;
            this.availableCharges = availableCharges;
            ActiveSonarZones = activeSonarZones;
            DamagedUnsunkOwnShipIndices = damagedUnsunkOwnShipIndices;
        }

        public CellState this[int x, int y] => cells[x, y];

        public int GetCharges(AbilityType type) => availableCharges[(int)type];

        public bool CanUse(AbilityType type) => availableCharges[(int)type] > 0;

        public int ShortestRemainingShip
        {
            get
            {
                int min = int.MaxValue;
                foreach (int s in RemainingShipSizes)
                {
                    if (s < min) min = s;
                }
                return min == int.MaxValue ? 1 : min;
            }
        }

        public bool HasUnsunkHits
        {
            get
            {
                for (int x = 0; x < Size; x++)
                    for (int y = 0; y < Size; y++)
                        if (cells[x, y] == CellState.Hit || cells[x, y] == CellState.Blocked)
                            return true;
                return false;
            }
        }
    }

    /// <summary>
    /// Core game controller managing state transitions, turn order, abilities, observation views, and action history.
    /// </summary>
    public sealed class Game
    {
        public readonly GameRules Rules;
        public readonly Board[] Boards;
        public readonly List<GameAction> ActionHistory = new List<GameAction>();

        private readonly CellState[][,] views;
        private readonly AbilityLoadout[] remainingCharges;
        private readonly List<SonarZone>[] sonarZones;

        public GamePhase Phase { get; private set; }
        public int CurrentPlayer { get; private set; }
        public int Winner { get; private set; } = -1;
        public int TurnCount { get; private set; }

        public bool IsGameOver => Phase == GamePhase.GameOver;
        public Board ActiveBoard => Boards[CurrentPlayer];
        public Board OpponentBoard => Boards[1 - CurrentPlayer];

        public Game(GameRules rules, int startingPlayer = 0)
            : this(rules, AbilityLoadout.None(), AbilityLoadout.None(), startingPlayer)
        {
        }

        public Game(GameRules rules, AbilityLoadout p0Loadout, AbilityLoadout p1Loadout, int startingPlayer = 0)
        {
            Rules = rules;
            Boards = new[] { new Board(rules.BoardSize), new Board(rules.BoardSize) };
            views = new[]
            {
                new CellState[rules.BoardSize, rules.BoardSize],
                new CellState[rules.BoardSize, rules.BoardSize]
            };
            remainingCharges = new[]
            {
                (p0Loadout ?? AbilityLoadout.None()).Clone(),
                (p1Loadout ?? AbilityLoadout.None()).Clone()
            };
            sonarZones = new[]
            {
                new List<SonarZone>(),
                new List<SonarZone>()
            };
            CurrentPlayer = startingPlayer;
            Phase = GamePhase.Placement;
        }

        public Game(GameRules rules, Rng rng, int startingPlayer = 0)
            : this(rules, rng, AbilityLoadout.None(), AbilityLoadout.None(), startingPlayer)
        {
        }

        public Game(
            GameRules rules,
            Rng rng,
            AbilityLoadout p0Loadout,
            AbilityLoadout p1Loadout,
            int startingPlayer = 0)
            : this(rules, p0Loadout, p1Loadout, startingPlayer)
        {
            PlaceFleetRandomly(Boards[0], rules.FleetSizes, rng);
            PlaceFleetRandomly(Boards[1], rules.FleetSizes, rng);
            StartBattle();
        }

        public static void PlaceFleetRandomly(Board board, int[] fleetSizes, Rng rng)
        {
            foreach (int shipSize in fleetSizes)
            {
                bool placed = false;
                for (int attempt = 0; attempt < 1000 && !placed; attempt++)
                {
                    bool horizontal = rng.NextBool();
                    int maxX = horizontal ? board.Size - shipSize + 1 : board.Size;
                    int maxY = horizontal ? board.Size : board.Size - shipSize + 1;

                    int x = rng.NextInt(maxX);
                    int y = rng.NextInt(maxY);

                    placed = board.TryPlaceShip(shipSize, x, y, horizontal);
                }

                if (!placed)
                    throw new InvalidOperationException($"Failed to place ship of size {shipSize} on board.");
            }
        }

        public void StartBattle()
        {
            if (Boards[0].Ships.Count == 0 || Boards[1].Ships.Count == 0)
                throw new InvalidOperationException("Both players must have ships placed before starting battle.");

            Phase = GamePhase.PlayerTurn;
        }

        /// <summary>
        /// Returns the ship bound to the given ability on the specified player's board.
        /// </summary>
        public Ship GetAbilityOwnerShip(int playerIndex, AbilityType ability)
        {
            List<Ship> ships = Boards[playerIndex].Ships;
            switch (ability)
            {
                case AbilityType.Sonar:
                    return ships.Find(s => s.Size == 2);
                case AbilityType.HeavyAttack:
                    return ships.Find(s => s.Size == 3);
                case AbilityType.Shield:
                    return ships.Find(s => s.Size == 4);
                case AbilityType.SmokeScreen:
                    // Second 3-cell ship if present, otherwise first 3-cell ship
                    int found = 0;
                    Ship fallback = null;
                    foreach (Ship s in ships)
                    {
                        if (s.Size == 3)
                        {
                            fallback = s;
                            found++;
                            if (found == 2) return s;
                        }
                    }
                    return fallback;
                case AbilityType.Torpedo:
                    return ships.Find(s => s.Size == 5);
                default:
                    return null;
            }
        }

        /// <summary>
        /// Signature rule: an ability can only be used if charges remain AND its owner ship is still alive.
        /// </summary>
        public bool CanUseAbility(int playerIndex, AbilityType ability)
        {
            if (remainingCharges[playerIndex][ability] <= 0)
                return false;

            Ship owner = GetAbilityOwnerShip(playerIndex, ability);
            return owner != null && !owner.IsSunk;
        }

        public int GetAvailableCharges(int playerIndex, AbilityType ability) =>
            CanUseAbility(playerIndex, ability) ? remainingCharges[playerIndex][ability] : 0;

        private void ConsumeAbilityCharge(int playerIndex, AbilityType ability)
        {
            if (!CanUseAbility(playerIndex, ability))
                throw new InvalidOperationException($"Player {playerIndex} cannot use ability {ability} (no charges or owner ship sunk).");

            remainingCharges[playerIndex][ability]--;
        }

        /// <summary>
        /// Single entry point for applying any human or AI action (Command pattern).
        /// </summary>
        public void Apply(GameAction action)
        {
            if (Phase != GamePhase.PlayerTurn)
                throw new InvalidOperationException($"Cannot apply action during phase: {Phase}");

            action.PlayerIndex = CurrentPlayer;
            action.Execute(this);
            ActionHistory.Add(action);
            TurnCount++;

            if (OpponentBoard.AreAllShipsSunk)
            {
                Winner = CurrentPlayer;
                Phase = GamePhase.GameOver;
            }
            else
            {
                CurrentPlayer = 1 - CurrentPlayer;
            }
        }

        internal ShotResult ResolveShot(int x, int y)
        {
            Board targetBoard = OpponentBoard;
            CellState[,] attackerView = views[CurrentPlayer];

            ShotResult result = targetBoard.FireAt(x, y);

            switch (result)
            {
                case ShotResult.Miss:
                    attackerView[x, y] = CellState.Miss;
                    break;

                case ShotResult.Hit:
                    attackerView[x, y] = CellState.Hit;
                    sonarZones[CurrentPlayer].RemoveAll(z => z.Contains(x, y));
                    break;

                case ShotResult.Blocked:
                    attackerView[x, y] = CellState.Blocked;
                    sonarZones[CurrentPlayer].RemoveAll(z => z.Contains(x, y));
                    break;

                case ShotResult.Sunk:
                    Ship sunkShip = targetBoard.GetShipAt(x, y);
                    if (sunkShip != null)
                    {
                        foreach (var cell in sunkShip.GetCells())
                        {
                            attackerView[cell.x, cell.y] = CellState.Sunk;
                            sonarZones[CurrentPlayer].RemoveAll(z => z.Contains(cell.x, cell.y));
                        }
                    }
                    break;
            }

            return result;
        }

        internal bool ResolveSonar(int x, int y)
        {
            ConsumeAbilityCharge(CurrentPlayer, AbilityType.Sonar);

            if (x < 0 || x > Rules.BoardSize - 2 || y < 0 || y > Rules.BoardSize - 2)
                throw new ArgumentOutOfRangeException($"Sonar 2x2 origin out of bounds: ({x}, {y})");

            bool detected = false;
            for (int dx = 0; dx < 2; dx++)
            {
                for (int dy = 0; dy < 2; dy++)
                {
                    if (OpponentBoard.HasIntactShipAt(x + dx, y + dy))
                        detected = true;
                }
            }

            CellState[,] attackerView = views[CurrentPlayer];
            if (!detected)
            {
                for (int dx = 0; dx < 2; dx++)
                {
                    for (int dy = 0; dy < 2; dy++)
                    {
                        int cx = x + dx;
                        int cy = y + dy;
                        if (attackerView[cx, cy] == CellState.Unknown)
                            attackerView[cx, cy] = CellState.KnownEmpty;
                    }
                }
            }
            else
            {
                sonarZones[CurrentPlayer].Add(new SonarZone(x, y));
            }

            return detected;
        }

        internal (ShotResult first, ShotResult second) ResolveHeavyAttack(int x, int y, bool isHorizontal)
        {
            ConsumeAbilityCharge(CurrentPlayer, AbilityType.HeavyAttack);

            int x2 = isHorizontal ? x + 1 : x;
            int y2 = isHorizontal ? y : y + 1;

            if (!OpponentBoard.IsWithinBounds(x, y) || !OpponentBoard.IsWithinBounds(x2, y2))
                throw new ArgumentOutOfRangeException($"HeavyAttack coordinates out of bounds: ({x},{y}) and ({x2},{y2})");

            if (OpponentBoard.IsShot(x, y) || OpponentBoard.IsShot(x2, y2))
                throw new InvalidOperationException("Both HeavyAttack target cells must be unshot.");

            ShotResult first = ResolveShot(x, y);
            ShotResult second = ShotResult.Miss;

            if (!OpponentBoard.AreAllShipsSunk && !OpponentBoard.IsShot(x2, y2))
            {
                second = ResolveShot(x2, y2);
            }

            return (first, second);
        }

        internal void ResolveShield(int shipIndex)
        {
            ConsumeAbilityCharge(CurrentPlayer, AbilityType.Shield);

            List<Ship> ownShips = ActiveBoard.Ships;
            if (shipIndex < 0 || shipIndex >= ownShips.Count)
                throw new ArgumentOutOfRangeException(nameof(shipIndex));

            Ship target = ownShips[shipIndex];
            if (target.IsSunk)
                throw new InvalidOperationException("Cannot shield a sunk ship.");
            if (target.IsShielded)
                throw new InvalidOperationException("Ship is already shielded.");

            target.IsShielded = true;
        }

        /// <summary>
        /// Returns an observation snapshot for the requested player (no hidden enemy info leaked).
        /// </summary>
        public BoardView GetView(int playerIndex)
        {
            int size = Rules.BoardSize;
            CellState[,] copy = new CellState[size, size];
            Array.Copy(views[playerIndex], copy, views[playerIndex].Length);

            Board opponent = Boards[1 - playerIndex];
            List<int> remaining = new List<int>();
            foreach (Ship ship in opponent.Ships)
            {
                if (!ship.IsSunk)
                    remaining.Add(ship.Size);
            }

            int[] charges = new int[5];
            for (int i = 0; i < 5; i++)
            {
                charges[i] = GetAvailableCharges(playerIndex, (AbilityType)i);
            }

            // Yalnızca hâlâ en az bir bilinmeyen kare içeren aktif Sonar bölgelerini aktar
            var activeZones = new List<SonarZone>();
            foreach (SonarZone z in sonarZones[playerIndex])
            {
                bool hasUnknown = false;
                for (int dx = 0; dx < 2 && !hasUnknown; dx++)
                    for (int dy = 0; dy < 2 && !hasUnknown; dy++)
                        if (copy[z.X + dx, z.Y + dy] == CellState.Unknown)
                            hasUnknown = true;

                if (hasUnknown)
                    activeZones.Add(z);
            }

            // Kalkan politikası için oyuncunun hasarlı ama batmamış ve kalkansız kendi gemileri
            var damagedOwn = new List<int>();
            List<Ship> ownShips = Boards[playerIndex].Ships;
            for (int i = 0; i < ownShips.Count; i++)
            {
                Ship s = ownShips[i];
                if (s.Damage > 0 && !s.IsSunk && !s.IsShielded)
                    damagedOwn.Add(i);
            }

            return new BoardView(copy, remaining, charges, activeZones, damagedOwn);
        }
    }
}