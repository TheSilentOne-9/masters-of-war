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
        private const int BudgetPairCount = 20;
        private const int BudgetMatchesPerPair = 2_000;
        private const ulong BaseSeed = 2_000_000UL;

        private static void Main()
        {
            // Danışman uyarısı (Madde 3): CSV ondalık ayracının her zaman '.' olması için InvariantCulture
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            GameRules rules = GameRules.Classic();
            Stopwatch totalSw = Stopwatch.StartNew();

            string dataDir = Path.Combine("analysis", "data");
            Directory.CreateDirectory(dataDir);

            Console.WriteLine("=== Masters of War · H6-7 Yetenek Dengesi & Puan Butcesi Simulatoru ===");
            Console.WriteLine($"Her deney: {MatchCount:N0} eslestirilmis / ayna mac (C# 9 / .NET 10, SplitMix64)...\n");

            // 1. Sonar tau kalibrasyonu: tau in {0.02, 0.03, 0.04}
            int[] baseSpTurns = RunSinglePlayerAbilitySuite(rules, AbilityLoadout.None(), shieldOnDefender: false, sonarTau: 0.03);
            double[] taus = { 0.02, 0.03, 0.04 };
            double bestTau = 0.03;
            double bestSonarEq = double.NegativeInfinity;
            int[] bestSonarSpTurns = null;

            Console.WriteLine("--- Sonar Belirsizlik Esigi (tau) Kalibrasyonu (10.000 eslestirilmis filo) ---");
            foreach (double tau in taus)
            {
                int[] sonarTurns = RunSinglePlayerAbilitySuite(rules, AbilityLoadout.Only(AbilityType.Sonar, 2), shieldOnDefender: false, sonarTau: tau);
                var eq = ComputePairedDiffStats(baseSpTurns, sonarTurns);
                Console.WriteLine($"  tau = {tau * 100:F0}% -> Sonar (2 hak) Atis Esdegeri = {eq.Mean:+0.00;-0.00;0.00} +/- {eq.Ci95:F2} atis");
                if (eq.Mean > bestSonarEq)
                {
                    bestSonarEq = eq.Mean;
                    bestTau = tau;
                    bestSonarSpTurns = sonarTurns;
                }
            }
            Console.WriteLine($"Secilen en iyi tau = {bestTau * 100:F0}%\n");

            // 2. Tek oyunculu eslestirilmis atis esdegeri olcumleri (ayni 10.000 filo)
            int[] heavySpTurns = RunSinglePlayerAbilitySuite(rules, AbilityLoadout.Only(AbilityType.HeavyAttack, 1), shieldOnDefender: false, sonarTau: bestTau);
            int[] shieldSpTurns = RunSinglePlayerAbilitySuite(rules, AbilityLoadout.None(), shieldOnDefender: true, sonarTau: bestTau);

            SaveSinglePlayerAbilityCsv(
                Path.Combine(dataDir, "h6_single_player_abilities.csv"),
                baseSpTurns, bestSonarSpTurns, heavySpTurns, shieldSpTurns);

            var eqSonar = ComputePairedDiffStats(baseSpTurns, bestSonarSpTurns);
            var eqHeavy = ComputePairedDiffStats(baseSpTurns, heavySpTurns);
            // Kalkan savunanda oldugu icin saldiranin harcadigi EKSTRA tur sayisini olceriz (shield - base)
            var eqShield = ComputePairedDiffStats(shieldSpTurns, baseSpTurns);

            // 3. Tablo 2 · Ayna Maclar (AI-2 <-> AI-2, 10.000 mac, ilk oynayan donusumlu)
            var mBase = RunMirrorSuite(rules, AbilityLoadout.None(), AbilityLoadout.None(), bestTau);
            var mSonar = RunMirrorSuite(rules, AbilityLoadout.Only(AbilityType.Sonar, 2), AbilityLoadout.None(), bestTau);
            var mHeavy = RunMirrorSuite(rules, AbilityLoadout.Only(AbilityType.HeavyAttack, 1), AbilityLoadout.None(), bestTau);
            var mShield = RunMirrorSuite(rules, AbilityLoadout.Only(AbilityType.Shield, 1), AbilityLoadout.None(), bestTau);
            var mFull = RunMirrorSuite(rules, AbilityLoadout.CoreThree(), AbilityLoadout.CoreThree(), bestTau);

            SaveMirrorCsv(Path.Combine(dataDir, "h6_mirror_baseline.csv"), mBase.Rows);
            SaveMirrorCsv(Path.Combine(dataDir, "h6_mirror_sonar.csv"), mSonar.Rows);
            SaveMirrorCsv(Path.Combine(dataDir, "h6_mirror_heavy.csv"), mHeavy.Rows);
            SaveMirrorCsv(Path.Combine(dataDir, "h6_mirror_shield.csv"), mShield.Rows);
            SaveMirrorCsv(Path.Combine(dataDir, "h6_mirror_fullset.csv"), mFull.Rows);

            Console.WriteLine($"TABLO 2 · Yetenek Degeri ve Denge (AI-2 <-> AI-2, tau={bestTau * 100:F0}%, {MatchCount:N0} Mac)");
            Console.WriteLine(new string('-', 104));
            Console.WriteLine($"{"A Yetenekleri (B'de yok)",-26} | {"Atis Esd. (+/-GA)",18} | {"A Kazanma (+/-GA)",19} | {"Ort.Tur",8} | {"Ilk Oyuncu",10}");
            Console.WriteLine(new string('-', 104));
            PrintTablo2Row("Yok (taban cizgisi)", "0", mBase);
            PrintTablo2Row("Sonar (2 hak)", $"{eqSonar.Mean:F2} +/- {eqSonar.Ci95:F2}", mSonar);
            PrintTablo2Row("Agir Saldiri (1 hak)", $"{eqHeavy.Mean:F2} +/- {eqHeavy.Ci95:F2}", mHeavy);
            PrintTablo2Row("Kalkan (1 hak, savunma)", $"{eqShield.Mean:F2} +/- {eqShield.Ci95:F2}", mShield);
            PrintTablo2Row("Tam set <-> tam set", "-", mFull);
            Console.WriteLine(new string('-', 104));
            Console.WriteLine();

            // 4. Tablo 3 · Puan Butcesi Denge Deneyi (20 rastgele set cifti x 2.000 mac)
            // Her kullanim hakkinin maliyeti: olculen tek-hak atis esdegerine orantili tam sayi (en az 1 puan)
            int costSonar = Math.Max(1, (int)Math.Round(Math.Max(0.5, eqSonar.Mean / 2.0) * 2.0));
            int costHeavy = Math.Max(1, (int)Math.Round(Math.Max(0.5, eqHeavy.Mean) * 2.0));
            int costShield = 1;

            Console.WriteLine($"Puan Maliyetleri (1 hak basina, olculen degere gore): Sonar={costSonar}p, AgirSaldiri={costHeavy}p, Kalkan={costShield}p");

            var budgetCsvLines = new List<string> { "mode,pair_id,loadout_a,loadout_b,win_rate_a,abs_dev_pct,significant_95" };
            var equalChargesSummary = RunBudgetExperiment(
                rules, bestTau, "EsitHak",
                GenerateEqualChargeLoadouts(totalCharges: 3),
                budgetCsvLines);

            int budgetPoints = 4;
            var equalBudgetSummary = RunBudgetExperiment(
                rules, bestTau, "EsitButce",
                GenerateEqualBudgetLoadouts(budgetPoints, costSonar, costHeavy, costShield),
                budgetCsvLines);

            File.WriteAllLines(Path.Combine(dataDir, "h6_budget_comparison.csv"), budgetCsvLines);

            Console.WriteLine($"\nTABLO 3 · Puan Butcesi ({BudgetPairCount} rastgele set cifti x {BudgetMatchesPerPair:N0} mac)");
            Console.WriteLine(new string('-', 86));
            Console.WriteLine($"{"Kurulum",-26} | {"Ort. |Kaz.-50%|",16} | {"En Dengesiz Cift",16} | {"Anlamli Sapan",14}");
            Console.WriteLine(new string('-', 86));
            Console.WriteLine($"{"Esit hak sayisi (3 hak)",-26} | {equalChargesSummary.MeanAbsDevPct,14:F2} p | {equalChargesSummary.MaxWinRatePct,15:F2}% | {equalChargesSummary.SignificantCount,10} / {BudgetPairCount}");
            Console.WriteLine($"{"Esit puan butcesi (" + budgetPoints + "p)",-26} | {equalBudgetSummary.MeanAbsDevPct,14:F2} p | {equalBudgetSummary.MaxWinRatePct,15:F2}% | {equalBudgetSummary.SignificantCount,10} / {BudgetPairCount}");
            Console.WriteLine(new string('-', 86));

            totalSw.Stop();
            Console.WriteLine($"\nToplam sure: {totalSw.Elapsed.TotalSeconds:F2} sn | CSV dosyalari kaydedildi: {dataDir}");
        }

        private static void PrintTablo2Row(string label, string shotEq, MirrorResult r)
        {
            string winStr = $"{r.WinRateA * 100:F2}% +/- {r.WinCi95 * 100:F2}";
            Console.WriteLine($"{label,-26} | {shotEq,18} | {winStr,19} | {r.MeanTurns,8:F2} | {r.FirstPlayerWinRate * 100,9:F2}%");
        }

        // --- Tek Oyunculu Eslestirilmis Olcum ---

        private static int[] RunSinglePlayerAbilitySuite(GameRules rules, AbilityLoadout attackerLoadout, bool shieldOnDefender, double sonarTau)
        {
            int[] turns = new int[MatchCount];

            Parallel.For(0, MatchCount, i =>
            {
                ulong seed = BaseSeed + (ulong)i;
                var fleetRng = new Rng(seed);
                var aiRng = new Rng(seed ^ 0x5DEECE66DUL);

                // Player 0 (saldiran) yetenekli, Player 1 (savunan) sabit filo
                var game = new Game(
                    rules,
                    fleetRng,
                    attackerLoadout,
                    shieldOnDefender ? AbilityLoadout.Only(AbilityType.Shield, 1) : AbilityLoadout.None(),
                    startingPlayer: 0);

                var attackerAi = new ProbabilityAI(sonarTau);
                int attackerTurns = 0;

                while (!game.IsGameOver)
                {
                    if (game.CurrentPlayer == 0)
                    {
                        GameAction action = attackerAi.ChooseAction(game.GetView(0), aiRng);
                        game.Apply(action);
                        attackerTurns++;
                    }
                    else
                    {
                        // Tek oyunculu testte savunan oyuncu saldirmaz; sadece kalkan testi aktifse hasarli gemisine kalkan verir
                        BoardView defView = game.GetView(1);
                        if (shieldOnDefender && defView.CanUse(AbilityType.Shield) && defView.DamagedUnsunkOwnShipIndices.Count > 0)
                        {
                            game.Apply(new ShieldAction(defView.DamagedUnsunkOwnShipIndices[0]));
                        }
                        else
                        {
                            // Savunan pas gecer (saldiranin tahtasina dokunmadan sirayi geri verir)
                            game.Apply(new PassAction());
                        }
                    }
                }

                turns[i] = attackerTurns;
            });

            return turns;
        }

        /// <summary>
        /// Tek oyunculu eşleştirilmiş ölçümde savunan tarafın saldırmadan sırayı devretmesi için yardımcı eylem.
        /// </summary>
        private sealed class PassAction : GameAction
        {
            public override void Execute(Game game) { }
        }

        // --- Ayna Maclar (AI-2 <-> AI-2) ---

        private static MirrorResult RunMirrorSuite(GameRules rules, AbilityLoadout loadoutA, AbilityLoadout loadoutB, double sonarTau)
        {
            return RunMirrorMatches(rules, loadoutA, loadoutB, sonarTau, MatchCount, BaseSeed);
        }

        private static MirrorResult RunMirrorMatches(
            GameRules rules,
            AbilityLoadout loadoutA,
            AbilityLoadout loadoutB,
            double sonarTau,
            int count,
            ulong seedOffset)
        {
            var rows = new string[count];
            var winsA = new int[count];
            var firstWins = new int[count];
            var turns = new int[count];

            Parallel.For(0, count, i =>
            {
                ulong seed = seedOffset + (ulong)i;
                int firstPlayer = i % 2;
                var game = new Game(rules, new Rng(seed), loadoutA, loadoutB, startingPlayer: firstPlayer);

                var aiA = new ProbabilityAI(sonarTau);
                var aiB = new ProbabilityAI(sonarTau);
                var aiRng = new Rng(seed ^ 0x5DEECE66DUL);

                while (!game.IsGameOver)
                {
                    int current = game.CurrentPlayer;
                    IAiPlayer actor = current == 0 ? aiA : aiB;
                    game.Apply(actor.ChooseAction(game.GetView(current), aiRng));
                }

                bool aWon = game.Winner == 0;
                bool firstWon = game.Winner == firstPlayer;

                winsA[i] = aWon ? 1 : 0;
                firstWins[i] = firstWon ? 1 : 0;
                turns[i] = game.TurnCount;
                rows[i] = $"{i},{firstPlayer},{(aWon ? "A" : "B")},{game.TurnCount}";
            });

            int totalWinsA = 0;
            int totalFirstWins = 0;
            long totalTurns = 0;
            for (int i = 0; i < count; i++)
            {
                totalWinsA += winsA[i];
                totalFirstWins += firstWins[i];
                totalTurns += turns[i];
            }

            double p = (double)totalWinsA / count;
            double ci95 = 1.96 * Math.Sqrt(p * (1.0 - p) / count);

            return new MirrorResult(p, ci95, (double)totalTurns / count, (double)totalFirstWins / count, rows);
        }

        // --- Tablo 3 · Puan Butcesi Yardimcilari ---

        private static List<AbilityLoadout> GenerateEqualChargeLoadouts(int totalCharges)
        {
            var list = new List<AbilityLoadout>();
            for (int s = 0; s <= totalCharges; s++)
            {
                for (int h = 0; h <= totalCharges - s; h++)
                {
                    int sh = totalCharges - s - h;
                    var l = new AbilityLoadout();
                    l[AbilityType.Sonar] = s;
                    l[AbilityType.HeavyAttack] = h;
                    l[AbilityType.Shield] = sh;
                    list.Add(l);
                }
            }
            return list;
        }

        private static List<AbilityLoadout> GenerateEqualBudgetLoadouts(int budget, int cSonar, int cHeavy, int cShield)
        {
            var list = new List<AbilityLoadout>();
            for (int s = 0; s * cSonar <= budget; s++)
            {
                for (int h = 0; s * cSonar + h * cHeavy <= budget; h++)
                {
                    int rem = budget - (s * cSonar + h * cHeavy);
                    if (rem % cShield == 0)
                    {
                        int sh = rem / cShield;
                        var l = new AbilityLoadout();
                        l[AbilityType.Sonar] = s;
                        l[AbilityType.HeavyAttack] = h;
                        l[AbilityType.Shield] = sh;
                        list.Add(l);
                    }
                }
            }
            return list;
        }

        private static BudgetSummary RunBudgetExperiment(
            GameRules rules,
            double sonarTau,
            string modeLabel,
            List<AbilityLoadout> pool,
            List<string> csvLines)
        {
            var pairRng = new Rng(999_999UL);
            double sumAbsDev = 0;
            double maxWinPct = 50.0;
            int sigCount = 0;

            for (int p = 0; p < BudgetPairCount; p++)
            {
                int idxA = pairRng.NextInt(pool.Count);
                int idxB = pairRng.NextInt(pool.Count);
                while (idxB == idxA && pool.Count > 1)
                    idxB = pairRng.NextInt(pool.Count);

                AbilityLoadout lA = pool[idxA];
                AbilityLoadout lB = pool[idxB];

                var res = RunMirrorMatches(rules, lA, lB, sonarTau, BudgetMatchesPerPair, BaseSeed + 500_000UL + (ulong)(p * 10_000));
                double winPct = res.WinRateA * 100.0;
                double absDev = Math.Abs(winPct - 50.0);
                double maxSidePct = Math.Max(winPct, 100.0 - winPct);

                // %95 guven duzeyinde %50'den anlamli sapma (z > 1.96)
                double z = Math.Abs(res.WinRateA - 0.5) / Math.Sqrt(0.25 / BudgetMatchesPerPair);
                bool significant = z > 1.96;

                sumAbsDev += absDev;
                if (maxSidePct > maxWinPct) maxWinPct = maxSidePct;
                if (significant) sigCount++;

                csvLines.Add($"{modeLabel},{p},{FormatLoadout(lA)},{FormatLoadout(lB)},{res.WinRateA:F4},{absDev:F2},{(significant ? 1 : 0)}");
            }

            return new BudgetSummary(sumAbsDev / BudgetPairCount, maxWinPct, sigCount);
        }

        private static string FormatLoadout(AbilityLoadout l) =>
            $"S{l[AbilityType.Sonar]}_H{l[AbilityType.HeavyAttack]}_K{l[AbilityType.Shield]}";

        // --- Istatistik ve CSV ---

        private static PairedStats ComputePairedDiffStats(int[] baseline, int[] test)
        {
            int n = baseline.Length;
            double sum = 0;
            for (int i = 0; i < n; i++)
                sum += baseline[i] - test[i];

            double mean = sum / n;
            double varSum = 0;
            for (int i = 0; i < n; i++)
            {
                double d = (baseline[i] - test[i]) - mean;
                varSum += d * d;
            }
            double std = Math.Sqrt(varSum / (n - 1));
            double ci95 = 1.96 * std / Math.Sqrt(n);
            return new PairedStats(mean, ci95);
        }

        private static void SaveSinglePlayerAbilityCsv(string path, int[] baseT, int[] sonarT, int[] heavyT, int[] shieldT)
        {
            var lines = new string[baseT.Length + 1];
            lines[0] = "fleet,turns_base,turns_sonar,turns_heavy,turns_shield";
            for (int i = 0; i < baseT.Length; i++)
                lines[i + 1] = $"{i},{baseT[i]},{sonarT[i]},{heavyT[i]},{shieldT[i]}";
            File.WriteAllLines(path, lines);
        }

        private static void SaveMirrorCsv(string path, string[] rows)
        {
            using (var writer = new StreamWriter(path))
            {
                writer.WriteLine("match,first_player,winner,turns");
                foreach (string row in rows)
                    writer.WriteLine(row);
            }
        }

        private readonly struct PairedStats
        {
            public readonly double Mean;
            public readonly double Ci95;
            public PairedStats(double mean, double ci95) { Mean = mean; Ci95 = ci95; }
        }

        private readonly struct MirrorResult
        {
            public readonly double WinRateA;
            public readonly double WinCi95;
            public readonly double MeanTurns;
            public readonly double FirstPlayerWinRate;
            public readonly string[] Rows;

            public MirrorResult(double winRateA, double winCi95, double meanTurns, double firstPlayerWinRate, string[] rows)
            {
                WinRateA = winRateA;
                WinCi95 = winCi95;
                MeanTurns = meanTurns;
                FirstPlayerWinRate = firstPlayerWinRate;
                Rows = rows;
            }
        }

        private readonly struct BudgetSummary
        {
            public readonly double MeanAbsDevPct;
            public readonly double MaxWinRatePct;
            public readonly int SignificantCount;

            public BudgetSummary(double meanAbsDevPct, double maxWinRatePct, int significantCount)
            {
                MeanAbsDevPct = meanAbsDevPct;
                MaxWinRatePct = maxWinRatePct;
                SignificantCount = significantCount;
            }
        }
    }
}