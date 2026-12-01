using System;
using System.Collections.Generic;

namespace MastersOfWar.Core
{
    /// <summary>
    /// AI-1 (Medium): Hunt/Target strategy with parity optimization.
    /// - Hunt mode: fires only at parity cells based on the shortest remaining enemy ship.
    /// - Target mode: probes orthogonal neighbors of unsunk hits; once 2+ hits align on a row or column,
    ///   prioritizes extending along that line until the ship sinks.
    /// </summary>
    public sealed class HuntTargetAI : IAiPlayer
    {
        private static readonly (int dx, int dy)[] Directions =
        {
            (1, 0), (-1, 0), (0, 1), (0, -1)
        };

        public GameAction ChooseAction(BoardView view, Rng rng)
        {
            // 1. Öncelik: Kalkan tarafından engellenmiş (Blocked) bir kare varsa doğrudan tekrar vur
            for (int x = 0; x < view.Size; x++)
            {
                for (int y = 0; y < view.Size; y++)
                {
                    if (view[x, y] == CellState.Blocked)
                        return new FireAction(x, y);
                }
            }

            // 2. Hedefleme (Target) Modu: Batmamış isabet (Hit) varsa etrafını tara
            var unsunkHits = CollectUnsunkHits(view);
            if (unsunkHits.Count > 0)
            {
                var lineTargets = CollectLineExtensionTargets(view, unsunkHits);
                if (lineTargets.Count > 0)
                {
                    var chosen = lineTargets[rng.NextInt(lineTargets.Count)];
                    return new FireAction(chosen.x, chosen.y);
                }

                var neighborTargets = CollectOrthogonalNeighbors(view, unsunkHits);
                if (neighborTargets.Count > 0)
                {
                    var chosen = neighborTargets[rng.NextInt(neighborTargets.Count)];
                    return new FireAction(chosen.x, chosen.y);
                }
            }

            // 3. Avlama (Hunt) Modu: En kısa kalan gemi boyuna göre parite karelerine ateş et
            int parity = view.ShortestRemainingShip;
            var parityCandidates = new List<(int x, int y)>();
            var fallbackCandidates = new List<(int x, int y)>();

            for (int x = 0; x < view.Size; x++)
            {
                for (int y = 0; y < view.Size; y++)
                {
                    if (view[x, y] != CellState.Unknown)
                        continue;

                    fallbackCandidates.Add((x, y));
                    if ((x + y) % parity == 0)
                        parityCandidates.Add((x, y));
                }
            }

            var pool = parityCandidates.Count > 0 ? parityCandidates : fallbackCandidates;
            if (pool.Count == 0)
                throw new InvalidOperationException("No valid target cells remain on the board.");

            var pick = pool[rng.NextInt(pool.Count)];
            return new FireAction(pick.x, pick.y);
        }

        private static List<(int x, int y)> CollectUnsunkHits(BoardView view)
        {
            var hits = new List<(int x, int y)>();
            for (int x = 0; x < view.Size; x++)
            {
                for (int y = 0; y < view.Size; y++)
                {
                    if (view[x, y] == CellState.Hit)
                        hits.Add((x, y));
                }
            }
            return hits;
        }

        /// <summary>
        /// İki veya daha fazla batmamış isabet yatay ya da dikey aynı hizadaysa,
        /// yalnızca o doğrultudaki bilinmeyen uç kareleri toplar.
        /// </summary>
        private static List<(int x, int y)> CollectLineExtensionTargets(BoardView view, List<(int x, int y)> hits)
        {
            var targets = new List<(int x, int y)>();
            var seen = new HashSet<(int x, int y)>();

            foreach (var h in hits)
            {
                bool hasHorizontalNeighborHit =
                    IsHit(view, h.x - 1, h.y) || IsHit(view, h.x + 1, h.y);
                bool hasVerticalNeighborHit =
                    IsHit(view, h.x, h.y - 1) || IsHit(view, h.x, h.y + 1);

                if (hasHorizontalNeighborHit)
                {
                    TryAddUnknown(view, h.x - 1, h.y, targets, seen);
                    TryAddUnknown(view, h.x + 1, h.y, targets, seen);
                }

                if (hasVerticalNeighborHit)
                {
                    TryAddUnknown(view, h.x, h.y - 1, targets, seen);
                    TryAddUnknown(view, h.x, h.y + 1, targets, seen);
                }
            }

            return targets;
        }

        private static List<(int x, int y)> CollectOrthogonalNeighbors(BoardView view, List<(int x, int y)> hits)
        {
            var targets = new List<(int x, int y)>();
            var seen = new HashSet<(int x, int y)>();

            foreach (var h in hits)
            {
                foreach (var d in Directions)
                {
                    TryAddUnknown(view, h.x + d.dx, h.y + d.dy, targets, seen);
                }
            }

            return targets;
        }

        private static bool IsHit(BoardView view, int x, int y) =>
            x >= 0 && x < view.Size && y >= 0 && y < view.Size && view[x, y] == CellState.Hit;

        private static void TryAddUnknown(
            BoardView view,
            int x,
            int y,
            List<(int x, int y)> list,
            HashSet<(int x, int y)> seen)
        {
            if (x < 0 || x >= view.Size || y < 0 || y >= view.Size)
                return;

            if (view[x, y] == CellState.Unknown && seen.Add((x, y)))
            {
                list.Add((x, y));
            }
        }
    }
}