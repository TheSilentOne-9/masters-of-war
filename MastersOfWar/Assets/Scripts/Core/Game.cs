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
    /// Read-only observation view of the opponent's board for a specific player or AI.
    /// Guarantees by the type system that an AI cannot peek at hidden enemy ships.
    /// </summary>
    public sealed class BoardView
    {
        private readonly CellState[,] cells;
        public readonly int Size;
        public readonly List<int> RemainingShipSizes;

        public BoardView(CellState[,] cells, List<int> remainingShipSizes)
        {
            this.cells = cells;
            Size = cells.GetLength(0);
            RemainingShipSizes = remainingShipSizes;
        }

        public CellState this[int x, int y] => cells[x, y];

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
    /// Core game controller managing state transitions, turn order, observation views, and action history.
    /// </summary>
    public sealed class Game
    {
        public readonly GameRules Rules;
        public readonly Board[] Boards;
        public readonly List<GameAction> ActionHistory = new List<GameAction>();

        private readonly CellState[][,] views;

        public GamePhase Phase { get; private set; }
        public int CurrentPlayer { get; private set; }
        public int Winner { get; private set; } = -1;
        public int TurnCount { get; private set; }

        public bool IsGameOver => Phase == GamePhase.GameOver;
        public Board ActiveBoard => Boards[CurrentPlayer];
        public Board OpponentBoard => Boards[1 - CurrentPlayer];

        /// <summary>
        /// Creates a new game starting in the Placement phase (for manual placement or unit tests).
        /// </summary>
        public Game(GameRules rules, int startingPlayer = 0)
        {
            Rules = rules;
            Boards = new[] { new Board(rules.BoardSize), new Board(rules.BoardSize) };
            views = new[]
            {
                new CellState[rules.BoardSize, rules.BoardSize],
                new CellState[rules.BoardSize, rules.BoardSize]
            };
            CurrentPlayer = startingPlayer;
            Phase = GamePhase.Placement;
        }

        /// <summary>
        /// Creates a new game with randomly placed fleets and starts immediately in PlayerTurn phase.
        /// Used by the headless simulator and Quick Match mode.
        /// </summary>
        public Game(GameRules rules, Rng rng, int startingPlayer = 0)
            : this(rules, startingPlayer)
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
                    break;

                case ShotResult.Blocked:
                    attackerView[x, y] = CellState.Blocked;
                    break;

                case ShotResult.Sunk:
                    Ship sunkShip = targetBoard.GetShipAt(x, y);
                    if (sunkShip != null)
                    {
                        foreach (var cell in sunkShip.GetCells())
                        {
                            attackerView[cell.x, cell.y] = CellState.Sunk;
                        }
                    }
                    break;
            }

            return result;
        }

        /// <summary>
        /// Returns an observation snapshot of the opponent's board for the requested player.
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

            return new BoardView(copy, remaining);
        }
    }
}