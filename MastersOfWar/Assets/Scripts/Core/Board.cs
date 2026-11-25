using System;
using System.Collections.Generic;

namespace MastersOfWar.Core
{
    /// <summary>
    /// Observation state of an opponent's board cell from the attacking player's perspective.
    /// </summary>
    public enum CellState
    {
        Unknown,
        Miss,
        Hit,
        Sunk,
        KnownEmpty,
        Blocked
    }

    /// <summary>
    /// Result of a standard shot fired at a coordinate.
    /// </summary>
    public enum ShotResult
    {
        Miss,
        Hit,
        Sunk,
        Blocked
    }

    /// <summary>
    /// Represents a single ship placed on a board (pure C#, no UnityEngine dependency).
    /// </summary>
    public sealed class Ship
    {
        public readonly int Size;
        public readonly int X;
        public readonly int Y;
        public readonly bool IsHorizontal;

        public int Damage;
        public bool IsShielded;

        public bool IsSunk => Damage >= Size;

        public Ship(int size, int x, int y, bool isHorizontal)
        {
            Size = size;
            X = x;
            Y = y;
            IsHorizontal = isHorizontal;
        }

        /// <summary>
        /// Returns true if the given coordinate (x, y) is occupied by this ship.
        /// </summary>
        public bool Occupies(int x, int y) =>
            IsHorizontal
                ? (y == Y && x >= X && x < X + Size)
                : (x == X && y >= Y && y < Y + Size);

        /// <summary>
        /// Yields all grid coordinates occupied by this ship.
        /// </summary>
        public IEnumerable<(int x, int y)> GetCells()
        {
            for (int i = 0; i < Size; i++)
            {
                yield return IsHorizontal ? (X + i, Y) : (X, Y + i);
            }
        }
    }

    /// <summary>
    /// Manages a 10x10 (or N x N) board, ship placement validation, and shot resolution.
    /// </summary>
    public sealed class Board
    {
        public readonly int Size;
        public readonly List<Ship> Ships = new List<Ship>();
        private readonly bool[,] shotGrid;

        public Board(int size = 10)
        {
            Size = size;
            shotGrid = new bool[size, size];
        }

        public bool IsWithinBounds(int x, int y) =>
            x >= 0 && x < Size && y >= 0 && y < Size;

        public bool IsShot(int x, int y) =>
            IsWithinBounds(x, y) && shotGrid[x, y];

        /// <summary>
        /// Checks whether a ship fits inside the board and does not overlap existing ships.
        /// </summary>
        public bool CanPlaceShip(int shipSize, int x, int y, bool isHorizontal)
        {
            if (shipSize <= 0)
                return false;

            for (int i = 0; i < shipSize; i++)
            {
                int cx = isHorizontal ? x + i : x;
                int cy = isHorizontal ? y : y + i;

                if (!IsWithinBounds(cx, cy))
                    return false;

                if (GetShipAt(cx, cy) != null)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Places a ship on the board if valid and returns true; otherwise returns false.
        /// </summary>
        public bool TryPlaceShip(int shipSize, int x, int y, bool isHorizontal)
        {
            if (!CanPlaceShip(shipSize, x, y, isHorizontal))
                return false;

            Ships.Add(new Ship(shipSize, x, y, isHorizontal));
            return true;
        }

        public Ship GetShipAt(int x, int y) =>
            Ships.Find(s => s.Occupies(x, y));

        public bool HasIntactShipAt(int x, int y)
        {
            if (!IsWithinBounds(x, y))
                return false;

            Ship ship = GetShipAt(x, y);
            return ship != null && !ship.IsSunk && !shotGrid[x, y];
        }

        /// <summary>
        /// Fires a shot at (x, y). If the hit ship is shielded, consumes the shield and leaves the cell targetable.
        /// </summary>
        public ShotResult FireAt(int x, int y)
        {
            if (!IsWithinBounds(x, y))
                throw new ArgumentOutOfRangeException($"Coordinate out of bounds: ({x}, {y})");

            if (shotGrid[x, y])
                throw new InvalidOperationException($"Cell ({x}, {y}) has already been shot.");

            Ship ship = GetShipAt(x, y);
            if (ship == null)
            {
                shotGrid[x, y] = true;
                return ShotResult.Miss;
            }

            if (ship.IsShielded)
            {
                ship.IsShielded = false;
                return ShotResult.Blocked; // Cell remains unshot so it can be targeted again
            }

            shotGrid[x, y] = true;
            ship.Damage++;
            return ship.IsSunk ? ShotResult.Sunk : ShotResult.Hit;
        }

        public bool AreAllShipsSunk => Ships.Count > 0 && Ships.TrueForAll(s => s.IsSunk);
    }
}