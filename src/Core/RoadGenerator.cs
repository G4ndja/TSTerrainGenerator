using System;
using System.Collections.Generic;

namespace TSTerrainGenerator.Core
{
    public sealed class RoadNetworkResult
    {
        public int Width2x2 { get; }
        public int Depth2x2 { get; }
        public bool HasAnyRoads { get; set; }
        public int RoadCellCount { get; set; }
        public bool[,] IsRoad { get; }
        public bool[,] IsAutoRoad { get; }
        public bool[,] IsManualRoad { get; }
        public bool[,] IsRoadShoulder { get; }
        public float[,] FinalStepFloat { get; }

        public RoadNetworkResult(int w, int d)
        {
            Width2x2 = w;
            Depth2x2 = d;
            IsRoad = new bool[w, d];
            IsAutoRoad = new bool[w, d];
            IsManualRoad = new bool[w, d];
            IsRoadShoulder = new bool[w, d];
            FinalStepFloat = new float[w, d];
        }
    }

    /// <summary>
    /// Heightmap-aware A* least-cost pathfinding and elevation/shoulder grading engine for medieval 2x2 roads.
    /// Uses a flat-array binary min-heap for fast performance even on 128x128 (256x256 unit) maps.
    /// </summary>
    public static class RoadGenerator
    {
        private enum BorderSide
        {
            West = 0,
            East = 1,
            South = 2,
            North = 3
        }

        private struct GridPoint
        {
            public int X;
            public int Z;

            public GridPoint(int x, int z)
            {
                X = x;
                Z = z;
            }
        }

        /// <summary>
        /// High-speed array-backed binary min-heap priority queue (pure C# netstandard2.1, zero GC per pop).
        /// </summary>
        private sealed class MinHeap
        {
            private int[] _nodes;
            private float[] _priorities;
            private int _count;

            public int Count => _count;

            public MinHeap(int initialCapacity)
            {
                int cap = Math.Max(64, initialCapacity);
                _nodes = new int[cap];
                _priorities = new float[cap];
                _count = 0;
            }

            public void Clear() => _count = 0;

            public void Push(int node, float priority)
            {
                if (_count == _nodes.Length)
                {
                    int newCap = _nodes.Length * 2;
                    Array.Resize(ref _nodes, newCap);
                    Array.Resize(ref _priorities, newCap);
                }

                int i = _count++;
                _nodes[i] = node;
                _priorities[i] = priority;

                while (i > 0)
                {
                    int parent = (i - 1) >> 1;
                    if (_priorities[parent] <= _priorities[i])
                        break;

                    Swap(i, parent);
                    i = parent;
                }
            }

            public int Pop(out float priority)
            {
                int topNode = _nodes[0];
                priority = _priorities[0];
                int last = --_count;

                if (last > 0)
                {
                    _nodes[0] = _nodes[last];
                    _priorities[0] = _priorities[last];
                    SiftDown(0);
                }

                return topNode;
            }

            private void SiftDown(int i)
            {
                while (true)
                {
                    int left = (i << 1) + 1;
                    if (left >= _count)
                        break;

                    int right = left + 1;
                    int smallest = (right < _count && _priorities[right] < _priorities[left]) ? right : left;

                    if (_priorities[i] <= _priorities[smallest])
                        break;

                    Swap(i, smallest);
                    i = smallest;
                }
            }

            private void Swap(int a, int b)
            {
                int tn = _nodes[a];
                _nodes[a] = _nodes[b];
                _nodes[b] = tn;

                float tp = _priorities[a];
                _priorities[a] = _priorities[b];
                _priorities[b] = tp;
            }
        }

        private static readonly int[] OrthoDx = { 0, 1, 0, -1 };
        private static readonly int[] OrthoDz = { 1, 0, -1, 0 };

        /// <summary>
        /// Generates auto-roads (if configured), merges manual road paint/erase masks,
        /// smooths the longitudinal road profile, applies RoadElevationOffsetSteps (cut/embankment),
        /// and smoothly grades shoulders into the surrounding terrain.
        /// </summary>
        public static RoadNetworkResult Generate(
            TerrainGenSettings settings,
            float[,] combinedNormalizedHeight,
            bool[,] waterMask,
            TerrainPaintOverlay overlay,
            float[,] precomputedStepFloat = null)
        {
            int w = combinedNormalizedHeight.GetLength(0);
            int d = combinedNormalizedHeight.GetLength(1);
            var net = new RoadNetworkResult(w, d);

            bool hasPrecomputed = precomputedStepFloat != null &&
                                  precomputedStepFloat.GetLength(0) == w &&
                                  precomputedStepFloat.GetLength(1) == d;

            float maxSteps = Math.Max(0, settings.MaxElevationSteps);
            for (int gz = 0; gz < d; gz++)
                for (int gx = 0; gx < w; gx++)
                    net.FinalStepFloat[gx, gz] = hasPrecomputed
                        ? precomputedStepFloat[gx, gz]
                        : combinedNormalizedHeight[gx, gz] * maxSteps;

            if (!settings.EnableRoads)
                return net;

            bool wantsAuto = settings.AutoRoadLayout != AutoRoadLayout.Disabled;
            bool hasManualEdits = overlay != null && overlay.HasRoadEdits;
            if (!wantsAuto && !hasManualEdits)
                return net;

            // Step 1: Run heightmap-aware A* pathfinding for auto-roads
            var centerline = new bool[w, d];
            if (wantsAuto)
            {
                BuildAutoRoadCenterlines(
                    settings,
                    combinedNormalizedHeight,
                    net.FinalStepFloat,
                    waterMask,
                    centerline,
                    w,
                    d);

                // Step 2: Expand centerline to configured RoadWidthCells (1..3 cells of 2x2)
                ExpandCenterlineToWidth(centerline, net.IsAutoRoad, w, d, settings.RoadWidthCells);
            }

            // Step 3: Merge auto-roads with TerrainPaintOverlay.ManualRoadMask (1 = paint, 2 = erase)
            int roadCount = 0;
            bool useOverlayMask = overlay != null && overlay.ManualRoadMask != null &&
                                  overlay.Width2x2 == w && overlay.Depth2x2 == d;

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    byte m = useOverlayMask ? overlay.ManualRoadMask[gx, gz] : TerrainPaintOverlay.RoadMaskNone;
                    bool active;
                    bool manual = false;

                    if (m == TerrainPaintOverlay.RoadMaskErase)
                    {
                        active = false;
                    }
                    else if (m == TerrainPaintOverlay.RoadMaskPaint)
                    {
                        active = true;
                        manual = true;
                    }
                    else
                    {
                        active = net.IsAutoRoad[gx, gz];
                    }

                    net.IsRoad[gx, gz] = active;
                    net.IsManualRoad[gx, gz] = manual;
                    if (active)
                        roadCount++;
                }
            }

            net.RoadCellCount = roadCount;
            net.HasAnyRoads = roadCount > 0;
            if (!net.HasAnyRoads)
                return net;

            // Step 4: Smooth road elevation profile, apply RoadElevationOffsetSteps (cut/embankment), and grade shoulders
            ApplyRoadElevationAndShoulders(settings, net, waterMask, w, d);

            return net;
        }

        private static void BuildAutoRoadCenterlines(
            TerrainGenSettings settings,
            float[,] normHeight,
            float[,] stepField,
            bool[,] waterMask,
            bool[,] centerline,
            int w,
            int d)
        {
            var meanderNoise = new PerlinNoise2D(settings.Seed ^ 0x4A3C91B7);
            float meanderScale = Math.Max(6f, Math.Min(w, d) * 0.22f);
            float effectiveMeander = settings.AutoRoadLayout == AutoRoadLayout.WindingValleyPath
                ? Math.Max(0.45f, settings.RoadMeanderStrength * 1.45f)
                : settings.RoadMeanderStrength;

            // Precompute per-cell static traversal cost (base + meander + water + mild border margin)
            var cellCost = new float[w * d];
            float slopeWeight = PerlinNoise2D.Clamp01(settings.RoadSlopeAvoidance);

            for (int gz = 0; gz < d; gz++)
            {
                bool nearEdgeZ = (gz == 0 || gz == d - 1);
                for (int gx = 0; gx < w; gx++)
                {
                    int idx = gz * w + gx;
                    float mNoise = meanderNoise.SampleFbm01(gx, gz, meanderScale, 2, 0.5f, 2.0f);
                    float cost = 1.0f + mNoise * effectiveMeander * 2.8f;

                    // Encourage roads with high slope avoidance to hug lower valleys
                    cost += slopeWeight * normHeight[gx, gz] * 4.5f;

                    if (waterMask[gx, gz])
                        cost += settings.RoadAllowBridgesOverWater ? 3.5f : 220f;

                    if (nearEdgeZ || gx == 0 || gx == w - 1)
                        cost += 0.55f;

                    cellCost[idx] = cost;
                }
            }

            // Reusable A* working buffers across all path segments
            int total = w * d;
            var gScore = new float[total];
            var cameFrom = new int[total];
            var visitStamp = new int[total];
            var closedStamp = new int[total];
            var heap = new MinHeap(Math.Min(4096, total));
            int stamp = 0;

            switch (settings.AutoRoadLayout)
            {
                case AutoRoadLayout.SingleThroughRoad:
                {
                    bool horizontal = w > d || (w == d && (settings.Seed & 1) == 0);
                    if (horizontal)
                    {
                        var start = PickBestBorderPoint(BorderSide.West, normHeight, stepField, waterMask, settings, 11);
                        var end = PickBestBorderPoint(BorderSide.East, normHeight, stepField, waterMask, settings, 29);
                        RunAStarSegment(start, end, stepField, cellCost, slopeWeight, w, d, gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, centerline);
                    }
                    else
                    {
                        var start = PickBestBorderPoint(BorderSide.South, normHeight, stepField, waterMask, settings, 13);
                        var end = PickBestBorderPoint(BorderSide.North, normHeight, stepField, waterMask, settings, 31);
                        RunAStarSegment(start, end, stepField, cellCost, slopeWeight, w, d, gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, centerline);
                    }
                    break;
                }

                case AutoRoadLayout.Crossroads:
                {
                    var hub = PickCentralHub(normHeight, stepField, waterMask, settings, w, d);
                    var west = PickBestBorderPoint(BorderSide.West, normHeight, stepField, waterMask, settings, 17);
                    var east = PickBestBorderPoint(BorderSide.East, normHeight, stepField, waterMask, settings, 37);
                    var south = PickBestBorderPoint(BorderSide.South, normHeight, stepField, waterMask, settings, 53);
                    var north = PickBestBorderPoint(BorderSide.North, normHeight, stepField, waterMask, settings, 71);

                    RunAStarSegment(west, hub, stepField, cellCost, slopeWeight, w, d, gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, centerline);
                    RunAStarSegment(hub, east, stepField, cellCost, slopeWeight, w, d, gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, centerline);
                    RunAStarSegment(south, hub, stepField, cellCost, slopeWeight, w, d, gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, centerline);
                    RunAStarSegment(hub, north, stepField, cellCost, slopeWeight, w, d, gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, centerline);
                    break;
                }

                case AutoRoadLayout.ForkThreeWay:
                {
                    var hub = PickCentralHub(normHeight, stepField, waterMask, settings, w, d);
                    int omittedSide = ((settings.Seed % 4) + 4) % 4;
                    BorderSide[] sides = { BorderSide.West, BorderSide.North, BorderSide.East, BorderSide.South };
                    for (int i = 0; i < 4; i++)
                    {
                        if (i == omittedSide)
                            continue;
                        var anchor = PickBestBorderPoint(sides[i], normHeight, stepField, waterMask, settings, 19 + i * 23);
                        RunAStarSegment(anchor, hub, stepField, cellCost, slopeWeight, w, d, gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, centerline);
                    }
                    break;
                }

                case AutoRoadLayout.WindingValleyPath:
                {
                    bool flipDiag = (settings.Seed & 1) != 0;
                    GridPoint start;
                    GridPoint end;
                    GridPoint wp1;
                    GridPoint wp2;

                    if (!flipDiag)
                    {
                        start = PickCornerBorderPoint(BorderSide.West, 0.12f, 0.42f, normHeight, stepField, waterMask, settings, 41);
                        end = PickCornerBorderPoint(BorderSide.East, 0.58f, 0.88f, normHeight, stepField, waterMask, settings, 67);
                        wp1 = PickRegionValleyPoint(0.26f, 0.44f, 0.55f, 0.82f, normHeight, stepField, waterMask, settings, w, d);
                        wp2 = PickRegionValleyPoint(0.56f, 0.74f, 0.18f, 0.45f, normHeight, stepField, waterMask, settings, w, d);
                    }
                    else
                    {
                        start = PickCornerBorderPoint(BorderSide.West, 0.58f, 0.88f, normHeight, stepField, waterMask, settings, 43);
                        end = PickCornerBorderPoint(BorderSide.East, 0.12f, 0.42f, normHeight, stepField, waterMask, settings, 73);
                        wp1 = PickRegionValleyPoint(0.26f, 0.44f, 0.18f, 0.45f, normHeight, stepField, waterMask, settings, w, d);
                        wp2 = PickRegionValleyPoint(0.56f, 0.74f, 0.55f, 0.82f, normHeight, stepField, waterMask, settings, w, d);
                    }

                    RunAStarSegment(start, wp1, stepField, cellCost, slopeWeight, w, d, gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, centerline);
                    RunAStarSegment(wp1, wp2, stepField, cellCost, slopeWeight, w, d, gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, centerline);
                    RunAStarSegment(wp2, end, stepField, cellCost, slopeWeight, w, d, gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, centerline);
                    break;
                }
            }
        }

        private static void RunAStarSegment(
            GridPoint start,
            GridPoint goal,
            float[,] stepField,
            float[] cellCost,
            float slopeWeight,
            int w,
            int d,
            float[] gScore,
            int[] cameFrom,
            int[] visitStamp,
            int[] closedStamp,
            MinHeap heap,
            ref int stamp,
            bool[,] centerline)
        {
            stamp++;
            heap.Clear();

            int startIdx = start.Z * w + start.X;
            int goalIdx = goal.Z * w + goal.X;

            if (startIdx == goalIdx)
            {
                centerline[start.X, start.Z] = true;
                return;
            }

            visitStamp[startIdx] = stamp;
            gScore[startIdx] = 0f;
            cameFrom[startIdx] = -1;
            heap.Push(startIdx, Heuristic(start.X, start.Z, goal.X, goal.Z));

            float anchorAvgStep = 0.5f * (stepField[start.X, start.Z] + stepField[goal.X, goal.Z]);
            bool found = false;

            while (heap.Count > 0)
            {
                int current = heap.Pop(out _);
                if (closedStamp[current] == stamp)
                    continue;

                closedStamp[current] = stamp;
                if (current == goalIdx)
                {
                    found = true;
                    break;
                }

                int cx = current % w;
                int cz = current / w;
                float curStep = stepField[cx, cz];
                float curG = gScore[current];

                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = cx + OrthoDx[dir];
                    int nz = cz + OrthoDz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                        continue;

                    int nIdx = nz * w + nx;
                    if (closedStamp[nIdx] == stamp)
                        continue;

                    float nextStep = stepField[nx, nz];
                    float dh = Math.Abs(nextStep - curStep);
                    float slopePenalty = slopeWeight * (dh * 12.0f + dh * dh * 24.0f);
                    float contourPenalty = slopeWeight * Math.Abs(nextStep - anchorAvgStep) * 1.25f;
                    float edgeCost = cellCost[nIdx] + slopePenalty + contourPenalty;
                    float tentativeG = curG + edgeCost;

                    if (visitStamp[nIdx] != stamp || tentativeG < gScore[nIdx])
                    {
                        visitStamp[nIdx] = stamp;
                        gScore[nIdx] = tentativeG;
                        cameFrom[nIdx] = current;
                        float f = tentativeG + Heuristic(nx, nz, goal.X, goal.Z);
                        heap.Push(nIdx, f);
                    }
                }
            }

            if (found)
            {
                int cur = goalIdx;
                int guard = w * d + 4;
                while (cur >= 0 && guard-- > 0)
                {
                    int rx = cur % w;
                    int rz = cur / w;
                    centerline[rx, rz] = true;
                    if (cur == startIdx)
                        break;
                    cur = cameFrom[cur];
                }
            }
            else
            {
                // Fallback direct orthogonal rasterization so road layout never fails
                RasterizeFallback(start, goal, centerline);
            }
        }

        private static float Heuristic(int x, int z, int gx, int gz)
        {
            float dx = gx - x;
            float dz = gz - z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        private static void RasterizeFallback(GridPoint a, GridPoint b, bool[,] centerline)
        {
            int x = a.X;
            int z = a.Z;
            centerline[x, z] = true;
            while (x != b.X || z != b.Z)
            {
                if (Math.Abs(b.X - x) >= Math.Abs(b.Z - z))
                    x += Math.Sign(b.X - x);
                else
                    z += Math.Sign(b.Z - z);
                centerline[x, z] = true;
            }
        }

        private static GridPoint PickBestBorderPoint(
            BorderSide side,
            float[,] normHeight,
            float[,] stepField,
            bool[,] waterMask,
            TerrainGenSettings settings,
            int salt)
        {
            return PickCornerBorderPoint(side, 0.20f, 0.80f, normHeight, stepField, waterMask, settings, salt);
        }

        private static GridPoint PickCornerBorderPoint(
            BorderSide side,
            float minFrac,
            float maxFrac,
            float[,] normHeight,
            float[,] stepField,
            bool[,] waterMask,
            TerrainGenSettings settings,
            int salt)
        {
            int w = normHeight.GetLength(0);
            int d = normHeight.GetLength(1);
            bool verticalEdge = side == BorderSide.West || side == BorderSide.East;
            int span = verticalEdge ? d : w;

            int iMin = Math.Clamp((int)Math.Floor(span * minFrac), 0, span - 1);
            int iMax = Math.Clamp((int)Math.Ceiling(span * maxFrac), iMin, span - 1);

            float bestScore = float.MaxValue;
            GridPoint best = new GridPoint(0, 0);

            for (int i = iMin; i <= iMax; i++)
            {
                int gx = side == BorderSide.West ? 0 : side == BorderSide.East ? w - 1 : i;
                int gz = side == BorderSide.South ? 0 : side == BorderSide.North ? d - 1 : i;

                float score = EvaluateAnchorPenalty(gx, gz, normHeight, stepField, waterMask, settings, w, d);
                score += PerlinNoise2D.Hash01(settings.Seed, gx, gz, salt) * 0.45f;

                if (score < bestScore)
                {
                    bestScore = score;
                    best = new GridPoint(gx, gz);
                }
            }

            return best;
        }

        private static GridPoint PickCentralHub(
            float[,] normHeight,
            float[,] stepField,
            bool[,] waterMask,
            TerrainGenSettings settings,
            int w,
            int d)
        {
            return PickRegionValleyPoint(0.32f, 0.68f, 0.32f, 0.68f, normHeight, stepField, waterMask, settings, w, d);
        }

        private static GridPoint PickRegionValleyPoint(
            float minXFrac,
            float maxXFrac,
            float minZFrac,
            float maxZFrac,
            float[,] normHeight,
            float[,] stepField,
            bool[,] waterMask,
            TerrainGenSettings settings,
            int w,
            int d)
        {
            int x0 = Math.Clamp((int)Math.Floor(w * minXFrac), 0, w - 1);
            int x1 = Math.Clamp((int)Math.Ceiling(w * maxXFrac), x0, w - 1);
            int z0 = Math.Clamp((int)Math.Floor(d * minZFrac), 0, d - 1);
            int z1 = Math.Clamp((int)Math.Ceiling(d * maxZFrac), z0, d - 1);

            float cx = (x0 + x1) * 0.5f;
            float cz = (z0 + z1) * 0.5f;
            float maxDist = Math.Max(1f, (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0)));

            // Stride > 1 on huge grids for instant hub/waypoint search
            int stride = Math.Max(1, Math.Min(x1 - x0, z1 - z0) / 16);

            float bestScore = float.MaxValue;
            GridPoint best = new GridPoint((x0 + x1) / 2, (z0 + z1) / 2);

            for (int gz = z0; gz <= z1; gz += stride)
            {
                for (int gx = x0; gx <= x1; gx += stride)
                {
                    float distNorm = (float)Math.Sqrt((gx - cx) * (gx - cx) + (gz - cz) * (gz - cz)) / maxDist;
                    float score = EvaluateAnchorPenalty(gx, gz, normHeight, stepField, waterMask, settings, w, d) + distNorm * 0.65f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = new GridPoint(gx, gz);
                    }
                }
            }

            return best;
        }

        private static float EvaluateAnchorPenalty(
            int gx,
            int gz,
            float[,] normHeight,
            float[,] stepField,
            bool[,] waterMask,
            TerrainGenSettings settings,
            int w,
            int d)
        {
            float waterPen = waterMask[gx, gz] ? (settings.RoadAllowBridgesOverWater ? 4f : 120f) : 0f;
            float h = stepField[gx, gz];
            float hL = stepField[Math.Max(0, gx - 1), gz];
            float hR = stepField[Math.Min(w - 1, gx + 1), gz];
            float hD = stepField[gx, Math.Max(0, gz - 1)];
            float hU = stepField[gx, Math.Min(d - 1, gz + 1)];
            float localSlope = Math.Abs(hR - hL) * 0.5f + Math.Abs(hU - hD) * 0.5f;

            float slopeWeight = PerlinNoise2D.Clamp01(settings.RoadSlopeAvoidance);
            return waterPen + normHeight[gx, gz] * (slopeWeight * 3.5f) + localSlope * (slopeWeight * 4.0f);
        }

        private static void ExpandCenterlineToWidth(
            bool[,] centerline,
            bool[,] roadMask,
            int w,
            int d,
            int widthCells)
        {
            int width = Math.Clamp(widthCells, 1, 3);

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (!centerline[gx, gz])
                        continue;

                    if (width == 1)
                    {
                        roadMask[gx, gz] = true;
                    }
                    else if (width == 2)
                    {
                        // 2x2 brush stamp gives clean uniform 2-cell width on straights and corners
                        int maxX = Math.Min(w - 1, gx + 1);
                        int maxZ = Math.Min(d - 1, gz + 1);
                        for (int nz = gz; nz <= maxZ; nz++)
                            for (int nx = gx; nx <= maxX; nx++)
                                roadMask[nx, nz] = true;
                    }
                    else
                    {
                        // width == 3: 3x3 brush stamp gives uniform 3-cell width (6 world units)
                        int minX = Math.Max(0, gx - 1);
                        int maxX = Math.Min(w - 1, gx + 1);
                        int minZ = Math.Max(0, gz - 1);
                        int maxZ = Math.Min(d - 1, gz + 1);
                        for (int nz = minZ; nz <= maxZ; nz++)
                            for (int nx = minX; nx <= maxX; nx++)
                                roadMask[nx, nz] = true;
                    }
                }
            }
        }

        private static void ApplyRoadElevationAndShoulders(
            TerrainGenSettings settings,
            RoadNetworkResult net,
            bool[,] waterMask,
            int w,
            int d)
        {
            // Collect road cells into a flat list for fast iterative profile smoothing
            var roadCells = new List<GridPoint>(net.RoadCellCount);
            var roadStep = new float[w, d];

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (!net.IsRoad[gx, gz])
                        continue;

                    roadCells.Add(new GridPoint(gx, gz));
                    float s = net.FinalStepFloat[gx, gz];

                    // Bridges/causeways crossing global or painted water rise cleanly at least 1 slab above water surface
                    if (waterMask[gx, gz] &&
                        (settings.RoadAllowBridgesOverWater || net.IsManualRoad[gx, gz]))
                    {
                        float waterSurface = settings.EnableWaterLevel
                            ? Math.Max(s, settings.WaterLevelStep)
                            : s;
                        s = waterSurface + 1f;
                    }

                    roadStep[gx, gz] = s;
                }
            }

            // Smooth elevation profile longitudinally & laterally along connected road cells
            if (settings.RoadSmoothProfile && roadCells.Count > 1)
            {
                var nextRoadStep = new float[w, d];
                const int SmoothIterations = 6;

                for (int iter = 0; iter < SmoothIterations; iter++)
                {
                    for (int i = 0; i < roadCells.Count; i++)
                    {
                        int gx = roadCells[i].X;
                        int gz = roadCells[i].Z;
                        float sum = roadStep[gx, gz] * 2.0f;
                        float weight = 2.0f;

                        for (int dz = -1; dz <= 1; dz++)
                        {
                            int nz = gz + dz;
                            if ((uint)nz >= (uint)d) continue;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (dx == 0 && dz == 0) continue;
                                int nx = gx + dx;
                                if ((uint)nx >= (uint)w) continue;
                                if (!net.IsRoad[nx, nz]) continue;

                                float kw = (dx == 0 || dz == 0) ? 1.0f : 0.65f;
                                sum += roadStep[nx, nz] * kw;
                                weight += kw;
                            }
                        }

                        nextRoadStep[gx, gz] = sum / weight;
                    }

                    for (int i = 0; i < roadCells.Count; i++)
                    {
                        int gx = roadCells[i].X;
                        int gz = roadCells[i].Z;
                        roadStep[gx, gz] = nextRoadStep[gx, gz];
                    }
                }
            }

            // Apply RoadElevationOffsetSteps (-4..+4): negative = cut/выемка, positive = embankment/насыпь
            float maxAllowedStep = Math.Min(36f, Math.Max(settings.MaxElevationSteps, 0) + Math.Max(0, settings.RoadElevationOffsetSteps));
            for (int i = 0; i < roadCells.Count; i++)
            {
                int gx = roadCells[i].X;
                int gz = roadCells[i].Z;
                float elevated = roadStep[gx, gz] + settings.RoadElevationOffsetSteps;

                if (waterMask[gx, gz] && (settings.RoadAllowBridgesOverWater || net.IsManualRoad[gx, gz]))
                {
                    float waterSurface = settings.EnableWaterLevel
                        ? Math.Max(net.FinalStepFloat[gx, gz], settings.WaterLevelStep)
                        : net.FinalStepFloat[gx, gz];
                    elevated = Math.Max(elevated, waterSurface + 1f);
                }

                float localMax = Math.Max(maxAllowedStep, elevated);
                elevated = PerlinNoise2D.Clamp(elevated, 0f, Math.Min(36f, Math.Max(0f, localMax)));
                roadStep[gx, gz] = elevated;
                net.FinalStepFloat[gx, gz] = elevated;
            }

            // Smooth shoulder grading via ring-by-ring BFS outward up to RoadShoulderBlendCells (0..5)
            int shoulderRadius = Math.Clamp(settings.RoadShoulderBlendCells, 0, 5);
            if (shoulderRadius <= 0)
                return;

            var distGrid = new int[w, d];
            var targetRingStep = new float[w, d];
            var currentRing = new List<GridPoint>(roadCells.Count);
            var nextRing = new List<GridPoint>(roadCells.Count);

            for (int gz = 0; gz < d; gz++)
                for (int gx = 0; gx < w; gx++)
                    distGrid[gx, gz] = net.IsRoad[gx, gz] ? 0 : -1;

            for (int i = 0; i < roadCells.Count; i++)
            {
                int gx = roadCells[i].X;
                int gz = roadCells[i].Z;
                targetRingStep[gx, gz] = roadStep[gx, gz];
                currentRing.Add(roadCells[i]);
            }

            for (int ring = 1; ring <= shoulderRadius; ring++)
            {
                nextRing.Clear();
                float u = ring / (float)(shoulderRadius + 1);
                // Smooth falloff that grades banks naturally while keeping road offset strictly distinct at Ring 1
                float blend = (float)Math.Pow(1f - u, 1.35f) * 0.72f;

                for (int i = 0; i < currentRing.Count; i++)
                {
                    int cx = currentRing[i].X;
                    int cz = currentRing[i].Z;

                    for (int dir = 0; dir < 4; dir++)
                    {
                        int nx = cx + OrthoDx[dir];
                        int nz = cz + OrthoDz[dir];
                        if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                            continue;
                        if (distGrid[nx, nz] != -1)
                            continue;

                        distGrid[nx, nz] = ring;
                        nextRing.Add(new GridPoint(nx, nz));
                    }
                }

                if (nextRing.Count == 0)
                    break;

                // Compute smooth target road elevation for each cell in this ring by averaging inner-ring neighbors
                for (int i = 0; i < nextRing.Count; i++)
                {
                    int gx = nextRing[i].X;
                    int gz = nextRing[i].Z;

                    float sum = 0f;
                    float wt = 0f;
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        int nz = gz + dz;
                        if ((uint)nz >= (uint)d) continue;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            int nx = gx + dx;
                            if ((uint)nx >= (uint)w) continue;
                            if (distGrid[nx, nz] != ring - 1) continue;

                            float kw = (dx == 0 || dz == 0) ? 1.0f : 0.6f;
                            sum += targetRingStep[nx, nz] * kw;
                            wt += kw;
                        }
                    }

                    float targetStep = wt > 1e-5f ? (sum / wt) : net.FinalStepFloat[gx, gz];
                    targetRingStep[gx, gz] = targetStep;

                    // Keep water basins untouched by shoulder fill so bridges cross cleanly over water
                    if (!waterMask[gx, gz])
                    {
                        float orig = net.FinalStepFloat[gx, gz];
                        float graded = orig + (targetStep - orig) * blend;
                        net.FinalStepFloat[gx, gz] = PerlinNoise2D.Clamp(graded, 0f, Math.Max(0f, maxAllowedStep));
                        net.IsRoadShoulder[gx, gz] = true;
                    }
                }

                var tmp = currentRing;
                currentRing = nextRing;
                nextRing = tmp;
            }
        }
    }
}
