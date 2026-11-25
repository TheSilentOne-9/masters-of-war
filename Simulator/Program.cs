using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using MastersOfWar.Core;

namespace MastersOfWar.Simulator
{
    internal static class Program
    {
        private static void Main()
        {
            const int matchCount = 10_000;
            GameRules rules = GameRules.Classic();
            int[] turnsPerMatch = new int[matchCount];

            Stopwatch sw = Stopwatch.StartNew();

            Parallel.For(0, matchCount, i =>
            {
                ulong seed = 1_000_000UL + (ulong)i;
                var fleetRng = new Rng(seed);
                var aiRng = new Rng(seed ^ 0x5DEECE66DUL);
                IAiPlayer ai = new RandomAI();

                turnsPerMatch[i] = RunSinglePlayerMatch(rules, fleetRng, ai, aiRng);
            });

            sw.Stop();

            // İstatistik hesaplamaları (Ortalama, Medyan, 95. Yüzdelik)
            Array.Sort(turnsPerMatch);
            double sum = 0;
            for (int i = 0; i < matchCount; i++)
                sum += turnsPerMatch[i];

            double mean = sum / matchCount;
            double median = (turnsPerMatch[matchCount / 2 - 1] + turnsPerMatch[matchCount / 2]) / 2.0;
            int p95 = turnsPerMatch[(int)(matchCount * 0.95)];

            Console.WriteLine("=== Masters of War · Headless Simulator (H3-4 Verification) ===");
            Console.WriteLine($"AI Strategy     : AI-0 (RandomAI)");
            Console.WriteLine($"Matches Run     : {matchCount:N0} (in {sw.ElapsedMilliseconds} ms)");
            Console.WriteLine($"Mean Turns      : {mean:F2}  (Analytical expected: 95.39)");
            Console.WriteLine($"Median Turns    : {median:F1}");
            Console.WriteLine($"95th Percentile : {p95}");
        }

        private static int RunSinglePlayerMatch(GameRules rules, Rng fleetRng, IAiPlayer ai, Rng aiRng)
        {
            var board = new Board(rules.BoardSize);
            Game.PlaceFleetRandomly(board, rules.FleetSizes, fleetRng);

            var viewCells = new CellState[rules.BoardSize, rules.BoardSize];
            int turns = 0;

            while (!board.AreAllShipsSunk)
            {
                var remainingSizes = new List<int>();
                foreach (Ship s in board.Ships)
                {
                    if (!s.IsSunk)
                        remainingSizes.Add(s.Size);
                }

                var view = new BoardView(viewCells, remainingSizes);
                var action = (FireAction)ai.ChooseAction(view, aiRng);

                ShotResult result = board.FireAt(action.X, action.Y);
                turns++;

                if (result == ShotResult.Miss)
                {
                    viewCells[action.X, action.Y] = CellState.Miss;
                }
                else if (result == ShotResult.Hit)
                {
                    viewCells[action.X, action.Y] = CellState.Hit;
                }
                else if (result == ShotResult.Sunk)
                {
                    Ship sunkShip = board.GetShipAt(action.X, action.Y);
                    if (sunkShip != null)
                    {
                        foreach (var cell in sunkShip.GetCells())
                            viewCells[cell.x, cell.y] = CellState.Sunk;
                    }
                }
            }

            return turns;
        }
    }
}