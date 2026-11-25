using System;
using System.Collections.Generic;

namespace MastersOfWar.Core
{
    /// <summary>
    /// Strategy pattern interface for all AI difficulty levels (AI-0, AI-1, AI-2).
    /// Receives only a read-only BoardView so an AI can never inspect hidden enemy ships.
    /// </summary>
    public interface IAiPlayer
    {
        GameAction ChooseAction(BoardView view, Rng rng);
    }

    /// <summary>
    /// AI-0 (Easy / Baseline): Selects uniformly at random among all unshot cells.
    /// Analytical expected turns to sink 17 ship cells on a 10x10 board: 17 * 101 / 18 ≈ 95.39.
    /// </summary>
    public sealed class RandomAI : IAiPlayer
    {
        public GameAction ChooseAction(BoardView view, Rng rng)
        {
            var candidates = new List<(int x, int y)>();

            for (int x = 0; x < view.Size; x++)
            {
                for (int y = 0; y < view.Size; y++)
                {
                    if (view[x, y] == CellState.Unknown || view[x, y] == CellState.Blocked)
                    {
                        candidates.Add((x, y));
                    }
                }
            }

            if (candidates.Count == 0)
                throw new InvalidOperationException("No valid target cells remain on the board.");

            var chosen = candidates[rng.NextInt(candidates.Count)];
            return new FireAction(chosen.x, chosen.y);
        }
    }
}