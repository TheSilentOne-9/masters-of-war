using System;
using System.Collections.Generic;

namespace MastersOfWar.Core
{
    /// <summary>
    /// AI-2 (Hard): Probability Density strategy (Berry, 2011).
    /// Counts every valid horizontal and vertical placement of all remaining enemy ships
    /// consistent with the current BoardView, then fires at the Unknown cell with the highest weight.
    /// </summary>
    public sealed class ProbabilityAI : IAiPlayer
    {
        /// <summary>
        /// Builds the probability density map for the given BoardView.
        /// Each cell's value equals the weighted count of valid remaining ship placements passing through it.
        /// </summary>
        public static int[,] BuildProbabilityMap(BoardView view)
        {
            int n = view.Size;
            var weights = new int[n, n];
            bool targetMode = view.HasUnsunkHits;

            foreach (int shipSize in view.RemainingShipSizes)
            {
                for (int dir = 0; dir < 2; dir++)
                {
                    int dx = dir == 0 ? 1 : 0; // 0: horizontal, 1: vertical
                    int dy = 1 - dx;

                    for (int x = 0; x + dx * (shipSize - 1) < n; x++)
                    {
                        for (int y = 0; y + dy * (shipSize - 1) < n; y++)
                        {
                            bool valid = true;
                            int hitCount = 0;

                            for (int k = 0; k < shipSize && valid; k++)
                            {
                                CellState cell = view[x + dx * k, y + dy * k];
                                if (cell == CellState.Miss || cell == CellState.Sunk || cell == CellState.KnownEmpty)
                                {
                                    valid = false;
                                }
                                else if (cell == CellState.Hit || cell == CellState.Blocked)
                                {
                                    hitCount++;
                                }
                            }

                            if (!valid || (targetMode && hitCount == 0))
                                continue;

                            // Hedef modunda birden fazla isabetten geçen yerleşimler daha yüksek ağırlık alır
                            int weight = targetMode ? hitCount : 1;

                            for (int k = 0; k < shipSize; k++)
                            {
                                int cx = x + dx * k;
                                int cy = y + dy * k;
                                if (view[cx, cy] == CellState.Unknown)
                                {
                                    weights[cx, cy] += weight;
                                }
                            }
                        }
                    }
                }
            }

            return weights;
        }

        public GameAction ChooseAction(BoardView view, Rng rng)
        {
            // 1. Öncelik: Kalkan ile engellenmiş (Blocked) bir kare varsa doğrudan yeniden vur
            var blockedCells = new List<(int x, int y)>();
            for (int x = 0; x < view.Size; x++)
            {
                for (int y = 0; y < view.Size; y++)
                {
                    if (view[x, y] == CellState.Blocked)
                        blockedCells.Add((x, y));
                }
            }

            if (blockedCells.Count > 0)
            {
                var target = blockedCells[rng.NextInt(blockedCells.Count)];
                return new FireAction(target.x, target.y);
            }

            // 2. Olasılık haritasını hesapla ve en yüksek ağırlığa sahip Unknown kareyi seç
            int[,] map = BuildProbabilityMap(view);
            int maxWeight = -1;
            var bestCells = new List<(int x, int y)>();

            for (int x = 0; x < view.Size; x++)
            {
                for (int y = 0; y < view.Size; y++)
                {
                    if (view[x, y] != CellState.Unknown)
                        continue;

                    int w = map[x, y];
                    if (w > maxWeight)
                    {
                        maxWeight = w;
                        bestCells.Clear();
                        bestCells.Add((x, y));
                    }
                    else if (w == maxWeight)
                    {
                        bestCells.Add((x, y));
                    }
                }
            }

            if (bestCells.Count == 0)
                throw new InvalidOperationException("No valid target cells remain on the board.");

            var chosen = bestCells[rng.NextInt(bestCells.Count)];
            return new FireAction(chosen.x, chosen.y);
        }
    }
}