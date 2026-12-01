using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using MastersOfWar.Core;

namespace MastersOfWar.Simulator
{
    internal static class Program
    {
        private const int MatchCount = 10_000;
        private const int TimingMatchCount = 500;
        private const ulong BaseSeed = 1_000_000UL;

        private static void Main()
        {
            GameRules rules = GameRules.Classic();
            Stopwatch totalSw = Stopwatch.StartNew();

            Console.WriteLine("=== Masters of War · H5 Benchmark Simulator (Tablo 1) ===");
            Console.WriteLine($"Running {MatchCount:N0} matches per benchmark (C# 9 / .NET 10, deterministic SplitMix64)...\n");

            // 1. Tek oyunculu bitirme süresi (aynı 10.000 rastgele filo üzerinde)
            var ai0Turns = RunSinglePlayerSuite(rules, () => new RandomAI());
            var ai1Turns = RunSinglePlayerSuite(rules, () => new HuntTargetAI());
            var ai2Turns = RunSinglePlayerSuite(rules, () => new ProbabilityAI());

            // 2. Tek çekirdekte temiz hamle süresi ölçümü (ms / hamle)
            double ai0Ms = MeasureAvgMoveTimeMs(rules, new RandomAI());
            double ai1Ms = MeasureAvgMoveTimeMs(rules, new HuntTargetAI());
            double ai2Ms = MeasureAvgMoveTimeMs(rules, new ProbabilityAI());

            // 3. Karşılıklı maçlar (her çift 10.000 maç, ilk oynayan dönüşümlü: i % 2)
            var h2h_1v0 = RunHeadToHead(rules, () => new HuntTargetAI(), () => new RandomAI());
            var h2h_2v0 = RunHeadToHead(rules, () => new ProbabilityAI(), () => new RandomAI());
            var h2h_2v1 = RunHeadToHead(rules, () => new ProbabilityAI(), () => new HuntTargetAI());

            totalSw.Stop();

            // 4. CSV çıktıları (analysis/data/ klasörüne)
            string dataDir = Path.Combine("analysis", "data");
            Directory.CreateDirectory(dataDir);
            SaveSinglePlayerCsv(Path.Combine(dataDir, "h5_single_player_turns.csv"), ai0Turns, ai1Turns, ai2Turns);
            SaveHeadToHeadCsv(Path.Combine(dataDir, "h5_h2h_ai1_vs_ai0.csv"), h2h_1v0.Rows);
            SaveHeadToHeadCsv(Path.Combine(dataDir, "h5_h2h_ai2_vs_ai0.csv"), h2h_2v0.Rows);
            SaveHeadToHeadCsv(Path.Combine(dataDir, "h5_h2h_ai2_vs_ai1.csv"), h2h_2v1.Rows);

            // 5. Tablo 1 Özeti
            var s0 = ComputeStats(ai0Turns);
            var s1 = ComputeStats(ai1Turns);
            var s2 = ComputeStats(ai2Turns);

            Console.WriteLine("TABLO 1 · AI Seviyeleri (Klasik Kurallar, 10x10 Tahta, 10.000 Mac)");
            Console.WriteLine(new string('-', 98));
            Console.WriteLine($"{"AI Stratejisi",-28} | {"Ort.Tur",7} | {"Medyan",6} | {"%95",4} | {"vs AI-0",8} | {"vs AI-1",8} | {"Hamle(ms)",10}");
            Console.WriteLine(new string('-', 98));
            PrintRow("AI-0 · Rastgele", s0, "-", FormatPct(1.0 - h2h_1v0.WinRateA), ai0Ms);
            PrintRow("AI-1 · Avla/Hedefle+Parite", s1, FormatPct(h2h_1v0.WinRateA), "-", ai1Ms);
            PrintRow("AI-2 · Olasilik Yogunlugu", s2, FormatPct(h2h_2v0.WinRateA), FormatPct(h2h_2v1.WinRateA), ai2Ms);
            Console.WriteLine(new string('-', 98));
            Console.WriteLine($"Toplam sure: {totalSw.Elapsed.TotalSeconds:F2} sn | CSV dosyalari kaydedildi: {dataDir}");
        }

        private static void PrintRow(string name, TurnStats stats, string vsAi0, string vsAi1, double avgMs)
        {
            Console.WriteLine(
                $"{name,-28} | {stats.Mean,7:F2} | {stats.Median,6:F1} | {stats.P95,4} | {vsAi0,8} | {vsAi1,8} | {avgMs,10:F4}");
        }

        private static string FormatPct(double ratio) =>
            (ratio * 100.0).ToString("F2", CultureInfo.InvariantCulture) + "%";

        private static int[] RunSinglePlayerSuite(GameRules rules, Func<IAiPlayer> aiFactory)
        {
            int[] turns = new int[MatchCount];

            Parallel.For(0, MatchCount, i =>
            {
                ulong seed = BaseSeed + (ulong)i;
                var fleetRng = new Rng(seed);
                var aiRng = new Rng(seed ^ 0x5DEECE66DUL);
                IAiPlayer ai = aiFactory();

                turns[i] = RunSinglePlayerMatch(rules, fleetRng, ai, aiRng);
            });

            return turns;
        }

        private static int RunSinglePlayerMatch(GameRules rules, Rng fleetRng, IAiPlayer ai, Rng aiRng)
        {
            var board = new Board(rules.BoardSize);
            Game.PlaceFleetRandomly(board, rules.FleetSizes, fleetRng);

            var viewCells = new CellState[rules.BoardSize, rules.BoardSize];
            int turns = 0;

            while (!board.AreAllShipsSunk)
            {
                var remaining = new List<int>();
                foreach (Ship s in board.Ships)
                {
                    if (!s.IsSunk)
                        remaining.Add(s.Size);
                }

                var view = new BoardView(viewCells, remaining);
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
                    Ship sunk = board.GetShipAt(action.X, action.Y);
                    if (sunk != null)
                    {
                        foreach (var c in sunk.GetCells())
                            viewCells[c.x, c.y] = CellState.Sunk;
                    }
                }
            }

            return turns;
        }

        private static double MeasureAvgMoveTimeMs(GameRules rules, IAiPlayer ai)
        {
            long totalMoves = 0;
            Stopwatch sw = Stopwatch.StartNew();

            for (int i = 0; i < TimingMatchCount; i++)
            {
                ulong seed = BaseSeed + (ulong)i;
                totalMoves += RunSinglePlayerMatch(rules, new Rng(seed), ai, new Rng(seed ^ 0x5DEECE66DUL));
            }

            sw.Stop();
            return sw.Elapsed.TotalMilliseconds / totalMoves;
        }

        private static (double WinRateA, string[] Rows) RunHeadToHead(
            GameRules rules,
            Func<IAiPlayer> factoryA,
            Func<IAiPlayer> factoryB)
        {
            var rows = new string[MatchCount];
            var winsA = new int[MatchCount];

            Parallel.For(0, MatchCount, i =>
            {
                ulong seed = BaseSeed + (ulong)i;
                int firstPlayer = i % 2;
                var game = new Game(rules, new Rng(seed), startingPlayer: firstPlayer);

                var ais = new[] { factoryA(), factoryB() };
                var aiRng = new Rng(seed ^ 0x5DEECE66DUL);

                while (!game.IsGameOver)
                {
                    int current = game.CurrentPlayer;
                    GameAction action = ais[current].ChooseAction(game.GetView(current), aiRng);
                    game.Apply(action);
                }

                bool aWon = game.Winner == 0;
                winsA[i] = aWon ? 1 : 0;
                rows[i] = $"{i},{firstPlayer},{(aWon ? "A" : "B")},{game.TurnCount}";
            });

            int totalWinsA = 0;
            for (int i = 0; i < MatchCount; i++)
                totalWinsA += winsA[i];

            return ((double)totalWinsA / MatchCount, rows);
        }

        private static TurnStats ComputeStats(int[] data)
        {
            int[] sorted = (int[])data.Clone();
            Array.Sort(sorted);

            double sum = 0;
            for (int i = 0; i < sorted.Length; i++)
                sum += sorted[i];

            double mean = sum / sorted.Length;
            double median = (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2.0;
            int p95 = sorted[(int)(sorted.Length * 0.95)];

            return new TurnStats(mean, median, p95);
        }

        private static void SaveSinglePlayerCsv(string path, int[] ai0, int[] ai1, int[] ai2)
        {
            var lines = new string[MatchCount + 1];
            lines[0] = "match,ai0_turns,ai1_turns,ai2_turns";
            for (int i = 0; i < MatchCount; i++)
            {
                lines[i + 1] = $"{i},{ai0[i]},{ai1[i]},{ai2[i]}";
            }
            File.WriteAllLines(path, lines);
        }

        private static void SaveHeadToHeadCsv(string path, string[] rows)
        {
            using (var writer = new StreamWriter(path))
            {
                writer.WriteLine("match,first_player,winner,turns");
                foreach (string row in rows)
                {
                    writer.WriteLine(row);
                }
            }
        }

        private readonly struct TurnStats
        {
            public readonly double Mean;
            public readonly double Median;
            public readonly int P95;

            public TurnStats(double mean, double median, int p95)
            {
                Mean = mean;
                Median = median;
                P95 = p95;
            }
        }
    }
}