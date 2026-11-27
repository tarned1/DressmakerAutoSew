using System.Collections.Generic;
using UnityEngine;

namespace DressmakerAutoSew
{
    // A placement rule learned with machine learning (the ml-layout project): instead of the spot that adds the
    // least fabric length, choose the spot with the smallest  Δlength + NextWeight × (length the NEXT piece adds).
    public static partial class AutoPlace
    {
        const float NextWeight = 1.55f;  // learned on real fabric from the saves: 0.002381 / 0.001541
        const float MissingNextCost = 1f; // meters: what "the next piece fits nowhere" costs, as in training (MISSING_PENALTY)
        const int LearnedCandidates = 8;
        const int LearnedSpread = 10;    // squares between candidate spots, as in the Python version

        struct Spot
        {
            public int Orient;
            public int Col;
            public int Row;
            public float Edge;
        }

        static Grid _scratch;

        /// <summary>
        /// Greedy placement where each spot is chosen by the learned rule. Same output as Greedy, so Search can
        /// compare it with the other attempts.
        /// </summary>
        static List<Choice> LearnedGreedy(List<Piece> pieces, Grid blocked, int cols, int rows, int[] order)
        {
            Grid grid = blocked.Clone();
            if (_scratch == null || _scratch.Length != grid.Length)
                _scratch = new Grid(grid.Length, cols);
            var layout = new List<Choice>();
            var undo = new List<int>();
            float length = 0f;

            for (int k = 0; k < order.Length; k++)
            {
                if (NestTimedOut())
                    break;
                Piece piece = pieces[order[k]];
                Piece next = k + 1 < order.Length ? pieces[order[k + 1]] : null;
                List<Spot> spots = SpreadSpots(piece, grid, cols, rows, length);
                if (spots.Count == 0)
                    continue;

                Spot best = spots[0];
                float bestScore = float.MaxValue;
                foreach (Spot spot in spots)
                {
                    float score = (spot.Edge - length) + NextWeight * NextAdds(piece, spot, next, grid, cols, rows);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = spot;
                    }
                }

                Paint(grid, piece.Orients[best.Orient], best.Col, best.Row, cols, order[k] + 2, undo);
                layout.Add(new Choice { Piece = order[k], Orient = best.Orient, Col = best.Col, Row = best.Row });
                length = best.Edge;
            }
            return layout;
        }

        /// <summary>
        /// Up to LearnedCandidates good spots for one piece: AutoPlace's anchors, best first by its own rule
        /// (least length, then lowest row, then leftmost column), at least LearnedSpread squares apart.
        /// The first one is exactly the spot Greedy would choose.
        /// </summary>
        static List<Spot> SpreadSpots(Piece piece, Grid grid, int cols, int rows, float length)
        {
            var all = new List<Spot>();
            List<Vector2Int> anchors = Anchors(grid, cols, rows);
            for (int o = 0; o < piece.Orients.Length; o++)
            {
                Stamp stamp = piece.Orients[o];
                if (stamp.MaxX >= cols || stamp.MaxY >= rows)
                    continue;
                foreach (Vector2Int anchor in anchors)
                {
                    if (Probe(grid, stamp, anchor.x, anchor.y, cols, rows))
                        all.Add(new Spot { Orient = o, Col = anchor.x, Row = anchor.y, Edge = Mathf.Max(length, Edge(stamp, anchor.x)) });
                }
            }
            all.Sort((a, b) =>
            {
                int byEdge = a.Edge.CompareTo(b.Edge);
                if (byEdge != 0)
                    return byEdge;
                return a.Row != b.Row ? a.Row.CompareTo(b.Row) : a.Col.CompareTo(b.Col);
            });

            var chosen = new List<Spot>();
            foreach (Spot spot in all)
            {
                bool far = true;
                foreach (Spot other in chosen)
                {
                    if (spot.Orient == other.Orient
                        && Mathf.Abs(spot.Row - other.Row) <= LearnedSpread
                        && Mathf.Abs(spot.Col - other.Col) <= LearnedSpread)
                    {
                        far = false;
                        break;
                    }
                }
                if (!far)
                    continue;
                chosen.Add(spot);
                if (chosen.Count == LearnedCandidates)
                    break;
            }
            return chosen;
        }

        /// <summary>
        /// The lookahead feature: how much fabric length the next piece adds at its best spot, if this piece goes
        /// to `spot`. Tried on a scratch copy of the grid, so the real one is untouched.
        /// </summary>
        static float NextAdds(Piece piece, Spot spot, Piece next, Grid grid, int cols, int rows)
        {
            if (next == null)
                return 0f;
            grid.CopyTo(_scratch);
            Paint(_scratch, piece.Orients[spot.Orient], spot.Col, spot.Row, cols, 2, new List<int>());
            if (!BestSpot(next, _scratch, cols, rows, spot.Edge, false, null, out _, out _, out _, out float nextEdge))
                return MissingNextCost;
            return nextEdge - spot.Edge;
        }
    }
}