using System;
using System.Collections.Generic;

namespace MastersOfWar.Core
{
    /// <summary>
    /// AI-2 (Hard): Probability Density strategy (Berry, 2011) extended with rule-based ability policies
    /// for Sonar (uncertainty threshold tau), Heavy Attack (line extension / max adjacent pair), and Shield.
    /// </summary>
    public sealed class ProbabilityAI : IAiPlayer
    {
        public readonly double SonarUncertaintyThreshold;

        public ProbabilityAI(double sonarUncertaintyThreshold = 0.03)
        {
            SonarUncertaintyThreshold = sonarUncertaintyThreshold;
        }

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
            // 1. Kalkan Politikası: Kendi gemilerinden biri ilk isabeti aldıktan sonraki turda, batmamışsa o gemiye kalkan ver
            if (view.CanUse(AbilityType.Shield) && view.DamagedUnsunkOwnShipIndices.Count > 0)
            {
                int shipIndex = view.DamagedUnsunkOwnShipIndices[0];
                return new ShieldAction(shipIndex);
            }

            // 2. Kalkan Engeli (Blocked) Önceliği: Engellenmiş bir rakip karesi varsa hemen yeniden vur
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

            // 3. Olasılık haritasını hesapla
            int[,] map = BuildProbabilityMap(view);
            bool targetMode = view.HasUnsunkHits;

            // 4. Ağır Saldırı Politikası:
            // Hedef modunda gemi yönü belliyse hat boyunca sonraki 2 bilinmeyen kareye;
            // değilse haritada toplamı en yüksek bitişik bilinmeyen kare çiftine ateş et.
            if (view.CanUse(AbilityType.HeavyAttack))
            {
                HeavyAttackAction heavy = TryBuildHeavyAttack(view, map, targetMode, rng);
                if (heavy != null)
                    return heavy;
            }

            // 5. Sonar Politikası:
            // Avlama modunda (ve çözülmemiş pozitif Sonar bölgesi yokken) en yüksek karenin payı tau'nun altındaysa
            // toplamı en yüksek 2x2 pencereyi tara.
            if (view.CanUse(AbilityType.Sonar) && !targetMode && view.ActiveSonarZones.Count == 0)
            {
                SonarAction sonar = TryBuildSonar(view, map, rng);
                if (sonar != null)
                    return sonar;
            }

            // 6. Pozitif Sonar Bölgesi Hedeflemesi:
            // Avlama modundaysak ama Sonar "gemi var" dediyse, penceredeki en yüksek ağırlıklı bilinmeyen kareye ateş et.
            if (!targetMode && view.ActiveSonarZones.Count > 0)
            {
                FireAction sonarFollowUp = TryPickBestCellInSonarZones(view, map, rng);
                if (sonarFollowUp != null)
                    return sonarFollowUp;
            }

            // 7. Standart Atış: Haritadaki en yüksek ağırlıklı bilinmeyen kareyi seç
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

        private SonarAction TryBuildSonar(BoardView view, int[,] map, Rng rng)
        {
            int n = view.Size;
            long totalWeight = 0;
            int maxWeight = 0;

            for (int x = 0; x < n; x++)
            {
                for (int y = 0; y < n; y++)
                {
                    if (view[x, y] == CellState.Unknown)
                    {
                        int w = map[x, y];
                        totalWeight += w;
                        if (w > maxWeight) maxWeight = w;
                    }
                }
            }

            if (totalWeight <= 0)
                return null;

            double topShare = (double)maxWeight / totalWeight;
            if (topShare >= SonarUncertaintyThreshold)
                return null;

            int bestSum = -1;
            var bestWindows = new List<(int x, int y)>();

            for (int wx = 0; wx <= n - 2; wx++)
            {
                for (int wy = 0; wy <= n - 2; wy++)
                {
                    int unknownCount = 0;
                    int sum = 0;
                    for (int dx = 0; dx < 2; dx++)
                    {
                        for (int dy = 0; dy < 2; dy++)
                        {
                            if (view[wx + dx, wy + dy] == CellState.Unknown)
                            {
                                unknownCount++;
                                sum += map[wx + dx, wy + dy];
                            }
                        }
                    }

                    // En az 2 bilinmeyen kare içermeyen pencereye Sonar harcama
                    if (unknownCount < 2)
                        continue;

                    if (sum > bestSum)
                    {
                        bestSum = sum;
                        bestWindows.Clear();
                        bestWindows.Add((wx, wy));
                    }
                    else if (sum == bestSum)
                    {
                        bestWindows.Add((wx, wy));
                    }
                }
            }

            if (bestWindows.Count == 0)
                return null;

            var pick = bestWindows[rng.NextInt(bestWindows.Count)];
            return new SonarAction(pick.x, pick.y);
        }

        private static HeavyAttackAction TryBuildHeavyAttack(BoardView view, int[,] map, bool targetMode, Rng rng)
        {
            int n = view.Size;

            // Hedef modunda gemi hattı belliyse (2+ ardışık isabet), hat boyunca ardışık 2 bilinmeyen kare ara
            if (targetMode)
            {
                var linePairs = new List<(int x, int y, bool horizontal, int score)>();

                for (int x = 0; x < n; x++)
                {
                    for (int y = 0; y < n; y++)
                    {
                        if (view[x, y] != CellState.Hit)
                            continue;

                        // Yatay hat kontrolü
                        if (x + 1 < n && view[x + 1, y] == CellState.Hit)
                        {
                            // Sağa doğru 2 bilinmeyen kare
                            if (x + 3 < n && view[x + 2, y] == CellState.Unknown && view[x + 3, y] == CellState.Unknown)
                                linePairs.Add((x + 2, y, true, map[x + 2, y] + map[x + 3, y]));
                            // Sola doğru 2 bilinmeyen kare
                            if (x - 2 >= 0 && view[x - 2, y] == CellState.Unknown && view[x - 1, y] == CellState.Unknown)
                                linePairs.Add((x - 2, y, true, map[x - 2, y] + map[x - 1, y]));
                        }

                        // Dikey hat kontrolü
                        if (y + 1 < n && view[x, y + 1] == CellState.Hit)
                        {
                            // Aşağı doğru 2 bilinmeyen kare
                            if (y + 3 < n && view[x, y + 2] == CellState.Unknown && view[x, y + 3] == CellState.Unknown)
                                linePairs.Add((x, y + 2, false, map[x, y + 2] + map[x, y + 3]));
                            // Yukarı doğru 2 bilinmeyen kare
                            if (y - 2 >= 0 && view[x, y - 2] == CellState.Unknown && view[x, y - 1] == CellState.Unknown)
                                linePairs.Add((x, y - 2, false, map[x, y - 2] + map[x, y - 1]));
                        }
                    }
                }

                if (linePairs.Count > 0)
                {
                    int bestScore = -1;
                    var bestLinePairs = new List<(int x, int y, bool horizontal)>();
                    foreach (var p in linePairs)
                    {
                        if (p.score > bestScore)
                        {
                            bestScore = p.score;
                            bestLinePairs.Clear();
                            bestLinePairs.Add((p.x, p.y, p.horizontal));
                        }
                        else if (p.score == bestScore)
                        {
                            bestLinePairs.Add((p.x, p.y, p.horizontal));
                        }
                    }

                    var chosenLine = bestLinePairs[rng.NextInt(bestLinePairs.Count)];
                    return new HeavyAttackAction(chosenLine.x, chosenLine.y, chosenLine.horizontal);
                }
            }

            // Aksi halde haritada toplamı en yüksek bitişik bilinmeyen kare çiftini seç
            int maxPairSum = -1;
            var bestPairs = new List<(int x, int y, bool horizontal)>();

            for (int x = 0; x < n; x++)
            {
                for (int y = 0; y < n; y++)
                {
                    if (view[x, y] != CellState.Unknown)
                        continue;

                    // Yatay çift: (x, y) ve (x + 1, y)
                    if (x + 1 < n && view[x + 1, y] == CellState.Unknown)
                    {
                        int sum = map[x, y] + map[x + 1, y];
                        if (sum > maxPairSum)
                        {
                            maxPairSum = sum;
                            bestPairs.Clear();
                            bestPairs.Add((x, y, true));
                        }
                        else if (sum == maxPairSum)
                        {
                            bestPairs.Add((x, y, true));
                        }
                    }

                    // Dikey çift: (x, y) ve (x, y + 1)
                    if (y + 1 < n && view[x, y + 1] == CellState.Unknown)
                    {
                        int sum = map[x, y] + map[x, y + 1];
                        if (sum > maxPairSum)
                        {
                            maxPairSum = sum;
                            bestPairs.Clear();
                            bestPairs.Add((x, y, false));
                        }
                        else if (sum == maxPairSum)
                        {
                            bestPairs.Add((x, y, false));
                        }
                    }
                }
            }

            if (bestPairs.Count == 0)
                return null;

            var chosen = bestPairs[rng.NextInt(bestPairs.Count)];
            return new HeavyAttackAction(chosen.x, chosen.y, chosen.horizontal);
        }

        private static FireAction TryPickBestCellInSonarZones(BoardView view, int[,] map, Rng rng)
        {
            int maxWeight = -1;
            var candidates = new List<(int x, int y)>();
            var seen = new HashSet<(int x, int y)>();

            foreach (SonarZone zone in view.ActiveSonarZones)
            {
                for (int dx = 0; dx < 2; dx++)
                {
                    for (int dy = 0; dy < 2; dy++)
                    {
                        int cx = zone.X + dx;
                        int cy = zone.Y + dy;
                        if (view[cx, cy] != CellState.Unknown || !seen.Add((cx, cy)))
                            continue;

                        int w = map[cx, cy];
                        if (w > maxWeight)
                        {
                            maxWeight = w;
                            candidates.Clear();
                            candidates.Add((cx, cy));
                        }
                        else if (w == maxWeight)
                        {
                            candidates.Add((cx, cy));
                        }
                    }
                }
            }

            if (candidates.Count == 0)
                return null;

            var chosen = candidates[rng.NextInt(candidates.Count)];
            return new FireAction(chosen.x, chosen.y);
        }
    }
}