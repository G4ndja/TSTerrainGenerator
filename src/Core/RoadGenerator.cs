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
        public float[,] RoadDistance { get; }
        public float[,] RoadCutDepth { get; }
        public float[,] RoadFillHeight { get; }
        public float[,] NearbyRoadCut { get; }
        public float[,] NearbyRoadFill { get; }

        public RoadNetworkResult(int w, int d)
        {
            Width2x2 = w;
            Depth2x2 = d;
            IsRoad = new bool[w, d];
            IsAutoRoad = new bool[w, d];
            IsManualRoad = new bool[w, d];
            IsRoadShoulder = new bool[w, d];
            FinalStepFloat = new float[w, d];
            RoadDistance = new float[w, d];
            RoadCutDepth = new float[w, d];
            RoadFillHeight = new float[w, d];
            NearbyRoadCut = new float[w, d];
            NearbyRoadFill = new float[w, d];

            for (int gz = 0; gz < d; gz++)
                for (int gx = 0; gx < w; gx++)
                    RoadDistance[gx, gz] = 999f;
        }
    }

    /// <summary>
    /// Heightmap-aware 8-way A* least-cost pathfinding and civil-engineering cut/embankment terraforming engine
    /// for both procedural and brush-painted medieval 2x2 roads:
    /// - Routes procedural roads smoothly around steep cliffs, crags, and water bodies via natural passes/valleys.
    /// - Extracts a topology-preserving medial spine for ANY road mask (1..16+ cells wide, junctions, curves),
    ///   smooths longitudinal hills/dips into realistic cuts (выемки) and valley embankments (насыпи) while
    ///   preserving macro-topography, and levels every perpendicular road cross-section 100% flat.
    /// - Grades adaptive lateral cut & embankment slopes outward with smooth S-curves and stone-retaining metrics.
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

        private static readonly int[] Dir8Dx = { 0, 1, 0, -1, 1, 1, -1, -1 };
        private static readonly int[] Dir8Dz = { 1, 0, -1, 0, 1, -1, -1, 1 };
        private static readonly float[] Dir8StepLen =
        {
            1.0f, 1.0f, 1.0f, 1.0f,
            1.41421356f, 1.41421356f, 1.41421356f, 1.41421356f
        };

        // Clockwise 8-ring around cell p for Rosenfeld (8,4) simple-point topology test
        private static readonly int[] Ring8Dx = { 0, 1, 1, 1, 0, -1, -1, -1 };
        private static readonly int[] Ring8Dz = { 1, 1, 0, -1, -1, -1, 0, 1 };

        /// <summary>
        /// Generates auto-roads (if configured), merges manual road paint/erase masks,
        /// carves hill cuts & builds valley embankments along a smooth medial spine while keeping
        /// cross-sections 100% level, and grades adaptive lateral cut/embankment slopes.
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

            // Step 1: Run 8-way obstacle-avoiding A* pathfinding for procedural auto-roads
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

            // Step 4: Unified transverse leveling, longitudinal cut/embankment terraforming & lateral slope grading
            ApplyRoadElevationAndShoulders(settings, net, waterMask, w, d);

            return net;
        }

        private struct BridgePortalEdge
        {
            public int TargetIdx;
            public float Cost;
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
            float meanderScale = Math.Max(8f, Math.Min(w, d) * 0.24f);
            float effectiveMeander = settings.AutoRoadLayout == AutoRoadLayout.WindingValleyPath
                ? Math.Max(0.45f, settings.RoadMeanderStrength * 1.45f)
                : settings.RoadMeanderStrength;

            float[,] macroStep = ComputeMacroSmoothedField(stepField, w, d, passes: 4);
            float minStep = float.MaxValue;
            float maxStep = float.MinValue;
            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    float ms = macroStep[gx, gz];
                    if (ms < minStep) minStep = ms;
                    if (ms > maxStep) maxStep = ms;
                }
            }
            float span = Math.Max(1.0f, maxStep - minStep);

            // Compute exact 8-way Euclidean distance from EVERY cell to the nearest water cell.
            // Procedural roads are strictly forbidden closer than 5 full 2x2 tiles (outer road edge -> water edge),
            // except along clean straight 90-degree bridge portals across narrow rivers/streams!
            int total = w * d;
            var waterDist = new float[w, d];
            var distHeap = new MinHeap(Math.Min(4096, total));
            bool anyWaterOnMap = false;

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (waterMask[gx, gz])
                    {
                        waterDist[gx, gz] = 0f;
                        distHeap.Push(gz * w + gx, 0f);
                        anyWaterOnMap = true;
                    }
                    else
                    {
                        waterDist[gx, gz] = 999f;
                    }
                }
            }

            if (anyWaterOnMap)
            {
                while (distHeap.Count > 0)
                {
                    int cur = distHeap.Pop(out float curDist);
                    int cx = cur % w;
                    int cz = cur / w;
                    if (curDist > waterDist[cx, cz] + 1e-4f)
                        continue;

                    for (int dir = 0; dir < 8; dir++)
                    {
                        int nx = cx + Dir8Dx[dir];
                        int nz = cz + Dir8Dz[dir];
                        if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                            continue;

                        float nextDist = curDist + Dir8StepLen[dir];
                        if (nextDist + 1e-4f < waterDist[nx, nz])
                        {
                            waterDist[nx, nz] = nextDist;
                            distHeap.Push(nz * w + nx, nextDist);
                        }
                    }
                }
            }

            int roadW = Math.Clamp(settings.RoadWidthCells, 1, 3);
            float widthPad = roadW == 1 ? 0.15f : 1.45f; // Accounts for ExpandCenterlineToWidth so outer road edge stays >= 5 tiles from water!
            float targetClearance = 5.0f + widthPad;
            float minWaterClearance = anyWaterOnMap
                ? Math.Min(targetClearance, Math.Max(2.5f, Math.Min(w, d) * 0.28f))
                : 0f;

            // Compute local 8-neighbor cliff gradient & dry traversal costs
            var localMaxGrad = new float[w, d];
            var cellCost = new float[total];
            float slopeWeight = PerlinNoise2D.Clamp01(settings.RoadSlopeAvoidance);
            float effAvoid = 0.22f + slopeWeight * 0.78f;

            for (int gz = 0; gz < d; gz++)
            {
                bool nearEdgeZ = (gz == 0 || gz == d - 1);
                for (int gx = 0; gx < w; gx++)
                {
                    int idx = gz * w + gx;
                    float curH = stepField[gx, gz];
                    float maxGrad = 0f;

                    for (int dir = 0; dir < 8; dir++)
                    {
                        int nx = gx + Dir8Dx[dir];
                        int nz = gz + Dir8Dz[dir];
                        if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                            continue;

                        float g = Math.Abs(stepField[nx, nz] - curH) / Dir8StepLen[dir];
                        if (g > maxGrad)
                            maxGrad = g;
                    }
                    localMaxGrad[gx, gz] = maxGrad;

                    float mNoise = meanderNoise.SampleFbm01(gx, gz, meanderScale, 2, 0.5f, 2.0f);
                    float cost = 1.0f + mNoise * effectiveMeander * 2.6f;

                    // Valley & saddle preference: gently guides roads around hills via passes while allowing highland climbs
                    float relMacro = PerlinNoise2D.Clamp01((macroStep[gx, gz] - minStep) / span);
                    cost += effAvoid * (relMacro * 3.0f + relMacro * relMacro * 8.5f);

                    // Strong summit / crag avoidance on steep mountain ridges
                    if (relMacro > 0.76f)
                    {
                        float peak = (relMacro - 0.76f) / 0.24f;
                        cost += effAvoid * peak * peak * 58.0f;
                    }

                    // Critical obstacle avoidance: steep cliffs & abrupt escarpments
                    if (maxGrad > 0.95f)
                    {
                        float ex = maxGrad - 0.95f;
                        cost += effAvoid * (ex * 12.0f + ex * ex * 28.0f);
                        if (maxGrad >= 2.1f)
                        {
                            float cliff = maxGrad - 2.0f;
                            cost += effAvoid * cliff * cliff * 65.0f;
                        }
                    }

                    // Soft feather just outside the hard 5-tile exclusion ring (5..7 tiles) so roads curve gracefully past shores
                    float wd = waterDist[gx, gz];
                    if (wd >= minWaterClearance && wd < minWaterClearance + 2.5f)
                    {
                        float t = 1f - (wd - minWaterClearance) / 2.5f;
                        cost += t * t * 3.2f;
                    }

                    if (nearEdgeZ || gx == 0 || gx == w - 1)
                        cost += 0.65f;

                    cellCost[idx] = cost;
                }
            }

            // Build clean 90-degree straight bridge portals across narrow rivers/streams ( NEVER lakes/seas, NEVER grazing banks!)
            Dictionary<int, List<BridgePortalEdge>> bridgePortals = null;
            if (anyWaterOnMap && settings.RoadAllowBridgesOverWater)
            {
                bridgePortals = BuildOrthogonalBridgePortals(
                    waterMask,
                    waterDist,
                    stepField,
                    localMaxGrad,
                    minWaterClearance,
                    roadW,
                    effAvoid,
                    w,
                    d);
            }

            var gScore = new float[total];
            var cameFrom = new int[total];
            var viaPortal = new bool[total];
            var visitStamp = new int[total];
            var closedStamp = new int[total];
            var heap = new MinHeap(Math.Min(4096, total));
            int stamp = 0;

            bool westFlooded = IsBorderMostlyWater(BorderSide.West, waterMask, waterDist, minWaterClearance, w, d);
            bool eastFlooded = IsBorderMostlyWater(BorderSide.East, waterMask, waterDist, minWaterClearance, w, d);
            bool southFlooded = IsBorderMostlyWater(BorderSide.South, waterMask, waterDist, minWaterClearance, w, d);
            bool northFlooded = IsBorderMostlyWater(BorderSide.North, waterMask, waterDist, minWaterClearance, w, d);

            switch (settings.AutoRoadLayout)
            {
                case AutoRoadLayout.SingleThroughRoad:
                {
                    bool horizontal = w > d || (w == d && (settings.Seed & 1) == 0);
                    // On SeaCoast / GreatLake maps where one edge is open water, run a scenic coastal highway parallel to the shore!
                    if (horizontal && (westFlooded || eastFlooded) && !southFlooded && !northFlooded)
                        horizontal = false;
                    else if (!horizontal && (southFlooded || northFlooded) && !westFlooded && !eastFlooded)
                        horizontal = true;

                    if (horizontal)
                    {
                        var start = PickBestBorderPoint(BorderSide.West, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, 11);
                        var end = PickBestBorderPoint(BorderSide.East, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, 29);
                        RunAStarSegment(start, end, stepField, macroStep, cellCost, waterDist, minWaterClearance, bridgePortals, effAvoid, w, d, gScore, cameFrom, viaPortal, visitStamp, closedStamp, heap, ref stamp, centerline);
                    }
                    else
                    {
                        var start = PickBestBorderPoint(BorderSide.South, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, 13);
                        var end = PickBestBorderPoint(BorderSide.North, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, 31);
                        RunAStarSegment(start, end, stepField, macroStep, cellCost, waterDist, minWaterClearance, bridgePortals, effAvoid, w, d, gScore, cameFrom, viaPortal, visitStamp, closedStamp, heap, ref stamp, centerline);
                    }
                    break;
                }

                case AutoRoadLayout.Crossroads:
                {
                    var hub = PickCentralHub(normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, w, d);
                    BorderSide[] sides = { BorderSide.West, BorderSide.East, BorderSide.South, BorderSide.North };
                    bool[] sideFlooded = { westFlooded, eastFlooded, southFlooded, northFlooded };
                    int[] salts = { 17, 37, 53, 71 };

                    for (int i = 0; i < 4; i++)
                    {
                        GridPoint target = sideFlooded[i]
                            ? PickDryCoastalLanding(sides[i], hub, normHeight, localMaxGrad, waterDist, minWaterClearance, settings, w, d)
                            : PickBestBorderPoint(sides[i], normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, salts[i]);
                        RunAStarSegment(hub, target, stepField, macroStep, cellCost, waterDist, minWaterClearance, bridgePortals, effAvoid, w, d, gScore, cameFrom, viaPortal, visitStamp, closedStamp, heap, ref stamp, centerline);
                    }
                    break;
                }

                case AutoRoadLayout.ForkThreeWay:
                {
                    var hub = PickCentralHub(normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, w, d);
                    BorderSide[] sides = { BorderSide.West, BorderSide.North, BorderSide.East, BorderSide.South };
                    bool[] sideFlooded = { westFlooded, northFlooded, eastFlooded, southFlooded };

                    int omittedSide = -1;
                    for (int i = 0; i < 4; i++)
                    {
                        if (sideFlooded[i])
                        {
                            omittedSide = i;
                            break;
                        }
                    }
                    if (omittedSide < 0)
                        omittedSide = ((settings.Seed % 4) + 4) % 4;

                    for (int i = 0; i < 4; i++)
                    {
                        if (i == omittedSide)
                            continue;
                        GridPoint anchor = sideFlooded[i]
                            ? PickDryCoastalLanding(sides[i], hub, normHeight, localMaxGrad, waterDist, minWaterClearance, settings, w, d)
                            : PickBestBorderPoint(sides[i], normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, 19 + i * 23);
                        RunAStarSegment(anchor, hub, stepField, macroStep, cellCost, waterDist, minWaterClearance, bridgePortals, effAvoid, w, d, gScore, cameFrom, viaPortal, visitStamp, closedStamp, heap, ref stamp, centerline);
                    }
                    break;
                }

                case AutoRoadLayout.WindingValleyPath:
                {
                    bool flipDiag = (settings.Seed & 1) != 0;
                    BorderSide startSide = BorderSide.West;
                    BorderSide endSide = BorderSide.East;
                    if ((westFlooded || eastFlooded) && !southFlooded && !northFlooded)
                    {
                        startSide = BorderSide.South;
                        endSide = BorderSide.North;
                    }

                    GridPoint start;
                    GridPoint end;
                    GridPoint wp1;
                    GridPoint wp2;

                    if (!flipDiag)
                    {
                        start = PickCornerBorderPoint(startSide, 0.12f, 0.44f, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, 41);
                        end = PickCornerBorderPoint(endSide, 0.56f, 0.88f, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, 67);
                        wp1 = PickRegionValleyPoint(0.24f, 0.46f, 0.52f, 0.84f, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, w, d);
                        wp2 = PickRegionValleyPoint(0.54f, 0.76f, 0.16f, 0.48f, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, w, d);
                    }
                    else
                    {
                        start = PickCornerBorderPoint(startSide, 0.56f, 0.88f, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, 43);
                        end = PickCornerBorderPoint(endSide, 0.12f, 0.44f, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, 73);
                        wp1 = PickRegionValleyPoint(0.24f, 0.46f, 0.16f, 0.48f, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, w, d);
                        wp2 = PickRegionValleyPoint(0.54f, 0.76f, 0.52f, 0.84f, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, w, d);
                    }

                    RunAStarSegment(start, wp1, stepField, macroStep, cellCost, waterDist, minWaterClearance, bridgePortals, effAvoid, w, d, gScore, cameFrom, viaPortal, visitStamp, closedStamp, heap, ref stamp, centerline);
                    RunAStarSegment(wp1, wp2, stepField, macroStep, cellCost, waterDist, minWaterClearance, bridgePortals, effAvoid, w, d, gScore, cameFrom, viaPortal, visitStamp, closedStamp, heap, ref stamp, centerline);
                    RunAStarSegment(wp2, end, stepField, macroStep, cellCost, waterDist, minWaterClearance, bridgePortals, effAvoid, w, d, gScore, cameFrom, viaPortal, visitStamp, closedStamp, heap, ref stamp, centerline);
                    break;
                }
            }
        }

        /// <summary>
        /// Scans narrow river/stream channels (1..6 cells wide) and builds straight 90-degree cardinal bridge portals
        /// connecting bank anchors at >= minWaterClearance on opposite sides of the channel.
        /// Guarantees 0% bank-grazing longitudinal bridges and >= 5 tiles of straight perpendicular bank approach!
        /// </summary>
        private static Dictionary<int, List<BridgePortalEdge>> BuildOrthogonalBridgePortals(
            bool[,] waterMask,
            float[,] waterDist,
            float[,] stepField,
            float[,] localMaxGrad,
            float minWaterClearance,
            int roadWidthCells,
            float effAvoid,
            int w,
            int d)
        {
            var portals = new Dictionary<int, List<BridgePortalEdge>>(64);
            int approachLen = Math.Max(3, (int)Math.Ceiling(minWaterClearance));
            int latMin = roadWidthCells == 3 ? -1 : 0;
            int latMax = roadWidthCells >= 2 ? 1 : 0;
            const int MaxBridgeWaterSpan = 6;

            void AddPortal(int ax, int az, int bx, int bz, int waterSpan)
            {
                int idxA = az * w + ax;
                int idxB = bz * w + bx;
                float totalDist = Math.Abs(bx - ax) + Math.Abs(bz - az);
                float hDiff = Math.Abs(stepField[bx, bz] - stepField[ax, az]);
                float avgGrad = 0.5f * (localMaxGrad[ax, az] + localMaxGrad[bx, bz]);
                float cost = totalDist * 1.85f + waterSpan * 14.5f + effAvoid * (hDiff * 4.5f + avgGrad * 5.0f);

                if (!portals.TryGetValue(idxA, out var listA))
                {
                    listA = new List<BridgePortalEdge>(2);
                    portals[idxA] = listA;
                }
                listA.Add(new BridgePortalEdge { TargetIdx = idxB, Cost = cost });

                if (!portals.TryGetValue(idxB, out var listB))
                {
                    listB = new List<BridgePortalEdge>(2);
                    portals[idxB] = listB;
                }
                listB.Add(new BridgePortalEdge { TargetIdx = idxA, Cost = cost });
            }

            // 1. Horizontal (East <-> West) bridges across North-South river segments
            for (int gz = Math.Max(2, -latMin + 1); gz < d - Math.Max(2, latMax + 1); gz++)
            {
                int gx = 1;
                while (gx < w - 1)
                {
                    if (!waterMask[gx, gz])
                    {
                        gx++;
                        continue;
                    }

                    int x0 = gx;
                    while (gx < w - 1 && waterMask[gx, gz])
                        gx++;
                    int x1 = gx - 1;
                    int waterSpan = x1 - x0 + 1;
                    if (waterSpan > MaxBridgeWaterSpan)
                        continue;

                    int xm = (x0 + x1) >> 1;
                    bool wetBelow = waterMask[xm, gz - 1] || (xm > 0 && waterMask[xm - 1, gz - 1]) || (xm + 1 < w && waterMask[xm + 1, gz - 1]);
                    bool wetAbove = waterMask[xm, gz + 1] || (xm > 0 && waterMask[xm - 1, gz + 1]) || (xm + 1 < w && waterMask[xm + 1, gz + 1]);
                    if (!wetBelow || !wetAbove)
                        continue;

                    int xA = x0 - approachLen;
                    int xB = x1 + approachLen;
                    if (xA < 0 || xB >= w)
                        continue;
                    if (waterDist[xA, gz] + 0.05f < minWaterClearance || waterDist[xB, gz] + 0.05f < minWaterClearance)
                        continue;

                    bool cleanApproaches = true;
                    for (int dz = latMin; dz <= latMax && cleanApproaches; dz++)
                    {
                        int rz = gz + dz;
                        // Left approach (allow 1-cell bank irregularity right at x0 - 1, require 100% dry across xA .. x0 - 2)
                        for (int tx = xA; tx <= x0 - 2; tx++)
                        {
                            if (waterMask[tx, rz]) { cleanApproaches = false; break; }
                        }
                        if (waterMask[x0 - 1, gz]) cleanApproaches = false;

                        // Right approach
                        for (int tx = x1 + 2; tx <= xB && cleanApproaches; tx++)
                        {
                            if (waterMask[tx, rz]) { cleanApproaches = false; break; }
                        }
                        if (waterMask[x1 + 1, gz]) cleanApproaches = false;
                    }

                    if (cleanApproaches)
                        AddPortal(xA, gz, xB, gz, waterSpan);
                }
            }

            // 2. Vertical (North <-> South) bridges across East-West river segments
            for (int gx = Math.Max(2, -latMin + 1); gx < w - Math.Max(2, latMax + 1); gx++)
            {
                int gz = 1;
                while (gz < d - 1)
                {
                    if (!waterMask[gx, gz])
                    {
                        gz++;
                        continue;
                    }

                    int z0 = gz;
                    while (gz < d - 1 && waterMask[gx, gz])
                        gz++;
                    int z1 = gz - 1;
                    int waterSpan = z1 - z0 + 1;
                    if (waterSpan > MaxBridgeWaterSpan)
                        continue;

                    int zm = (z0 + z1) >> 1;
                    bool wetLeft = waterMask[gx - 1, zm] || (zm > 0 && waterMask[gx - 1, zm - 1]) || (zm + 1 < d && waterMask[gx - 1, zm + 1]);
                    bool wetRight = waterMask[gx + 1, zm] || (zm > 0 && waterMask[gx + 1, zm - 1]) || (zm + 1 < d && waterMask[gx + 1, zm + 1]);
                    if (!wetLeft || !wetRight)
                        continue;

                    int zA = z0 - approachLen;
                    int zB = z1 + approachLen;
                    if (zA < 0 || zB >= d)
                        continue;
                    if (waterDist[gx, zA] + 0.05f < minWaterClearance || waterDist[gx, zB] + 0.05f < minWaterClearance)
                        continue;

                    bool cleanApproaches = true;
                    for (int dx = latMin; dx <= latMax && cleanApproaches; dx++)
                    {
                        int rx = gx + dx;
                        for (int tz = zA; tz <= z0 - 2; tz++)
                        {
                            if (waterMask[rx, tz]) { cleanApproaches = false; break; }
                        }
                        if (waterMask[gx, z0 - 1]) cleanApproaches = false;

                        for (int tz = z1 + 2; tz <= zB && cleanApproaches; tz++)
                        {
                            if (waterMask[rx, tz]) { cleanApproaches = false; break; }
                        }
                        if (waterMask[gx, z1 + 1]) cleanApproaches = false;
                    }

                    if (cleanApproaches)
                        AddPortal(gx, zA, gx, zB, waterSpan);
                }
            }

            return portals;
        }

        private static bool IsBorderMostlyWater(BorderSide side, bool[,] waterMask, float[,] waterDist, float minWaterClearance, int w, int d)
        {
            bool vertical = side == BorderSide.West || side == BorderSide.East;
            int span = vertical ? d : w;
            int wetOrBlocked = 0;
            for (int i = 0; i < span; i++)
            {
                int gx = side == BorderSide.West ? 0 : (side == BorderSide.East ? w - 1 : i);
                int gz = side == BorderSide.South ? 0 : (side == BorderSide.North ? d - 1 : i);
                if (waterMask[gx, gz] || waterDist[gx, gz] < minWaterClearance)
                    wetOrBlocked++;
            }
            return span > 0 && (wetOrBlocked / (float)span) >= 0.72f;
        }

        private static GridPoint PickDryCoastalLanding(
            BorderSide seaSide,
            GridPoint hub,
            float[,] normHeight,
            float[,] localMaxGrad,
            float[,] waterDist,
            float minWaterClearance,
            TerrainGenSettings settings,
            int w,
            int d)
        {
            // March from seaSide inward until we reach the strict >= 5-tile dry coastal setback!
            bool vertical = seaSide == BorderSide.West || seaSide == BorderSide.East;
            int span = vertical ? d : w;
            int iMin = Math.Clamp((int)(span * 0.20f), 1, span - 2);
            int iMax = Math.Clamp((int)(span * 0.80f), iMin, span - 2);

            GridPoint best = hub;
            float bestScore = float.MaxValue;

            for (int i = iMin; i <= iMax; i += Math.Max(1, span / 28))
            {
                int depth = vertical ? w : d;
                int dryX = -1, dryZ = -1;
                for (int stepIn = 0; stepIn < depth - 2; stepIn++)
                {
                    int gx = seaSide == BorderSide.West ? stepIn
                           : seaSide == BorderSide.East ? (w - 1 - stepIn)
                           : i;
                    int gz = seaSide == BorderSide.South ? stepIn
                           : seaSide == BorderSide.North ? (d - 1 - stepIn)
                           : i;

                    if (waterDist[gx, gz] >= minWaterClearance)
                    {
                        dryX = gx;
                        dryZ = gz;
                        break;
                    }
                }

                if (dryX < 0)
                    continue;

                float lateralDist = vertical ? Math.Abs(dryZ - hub.Z) / (float)Math.Max(1, d) : Math.Abs(dryX - hub.X) / (float)Math.Max(1, w);
                float score = normHeight[dryX, dryZ] * 3.0f + localMaxGrad[dryX, dryZ] * 3.5f + lateralDist * 1.4f +
                              PerlinNoise2D.Hash01(settings.Seed, dryX, dryZ, 787) * 0.35f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = new GridPoint(dryX, dryZ);
                }
            }

            return best;
        }

        private static void RunAStarSegment(
            GridPoint start,
            GridPoint goal,
            float[,] stepField,
            float[,] macroStep,
            float[] cellCost,
            float[,] waterDist,
            float minWaterClearance,
            Dictionary<int, List<BridgePortalEdge>> bridgePortals,
            float effAvoid,
            int w,
            int d,
            float[] gScore,
            int[] cameFrom,
            bool[] viaPortal,
            int[] visitStamp,
            int[] closedStamp,
            MinHeap heap,
            ref int stamp,
            bool[,] centerline)
        {
            if (waterDist[start.X, start.Z] <= 0.01f && waterDist[goal.X, goal.Z] <= 0.01f)
                return;

            stamp++;
            heap.Clear();

            int startIdx = start.Z * w + start.X;
            int goalIdx = goal.Z * w + goal.X;

            if (startIdx == goalIdx)
            {
                if (waterDist[start.X, start.Z] >= minWaterClearance)
                    centerline[start.X, start.Z] = true;
                return;
            }

            visitStamp[startIdx] = stamp;
            gScore[startIdx] = 0f;
            cameFrom[startIdx] = -1;
            viaPortal[startIdx] = false;
            heap.Push(startIdx, Heuristic(start.X, start.Z, goal.X, goal.Z));

            float startMacro = macroStep[start.X, start.Z];
            float goalMacro = macroStep[goal.X, goal.Z];
            float totalSpanDist = Math.Max(1f, Heuristic(start.X, start.Z, goal.X, goal.Z));
            bool found = false;
            int closestReachableIdx = startIdx;
            float closestReachableDist = Heuristic(start.X, start.Z, goal.X, goal.Z);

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
                float remToGoal = Heuristic(cx, cz, goal.X, goal.Z);
                if (remToGoal < closestReachableDist && waterDist[cx, cz] >= minWaterClearance)
                {
                    closestReachableDist = remToGoal;
                    closestReachableIdx = current;
                }

                float curStep = stepField[cx, cz];
                float curMacro = macroStep[cx, cz];
                float curWaterDist = waterDist[cx, cz];
                float curG = gScore[current];

                // 1. Standard 8-way dry terrain steps (strictly forbidden inside the 5-tile water buffer!)
                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = cx + Dir8Dx[dir];
                    int nz = cz + Dir8Dz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                        continue;

                    int nIdx = nz * w + nx;
                    if (closedStamp[nIdx] == stamp)
                        continue;

                    float nextWaterDist = waterDist[nx, nz];
                    if (nextWaterDist < minWaterClearance)
                    {
                        // Only allow escaping outward if start itself had to be placed slightly inside a tight border corner
                        if (!(curWaterDist < minWaterClearance && nextWaterDist > curWaterDist + 0.2f))
                            continue;
                    }

                    // For diagonal steps, verify both shared orthogonal corners also respect the 5-tile water buffer
                    if (dir >= 4 && (waterDist[nx, cz] < minWaterClearance || waterDist[cx, nz] < minWaterClearance))
                        continue;

                    float stepLen = Dir8StepLen[dir];
                    float nextStep = stepField[nx, nz];
                    float nextMacro = macroStep[nx, nz];

                    float microGrade = Math.Abs(nextStep - curStep) / stepLen;
                    float macroGrade = Math.Abs(nextMacro - curMacro) / stepLen;
                    float grade = microGrade * 0.65f + macroGrade * 0.35f;

                    float slopePenalty = effAvoid * (
                        grade * 11.0f +
                        grade * grade * 30.0f +
                        (grade > 1.35f ? (grade - 1.35f) * (grade - 1.35f) * 65.0f : 0f));

                    float remFrac = PerlinNoise2D.Clamp01(1f - Heuristic(nx, nz, goal.X, goal.Z) / totalSpanDist);
                    float idealLineH = startMacro + (goalMacro - startMacro) * remFrac;
                    float aboveIdeal = Math.Max(0f, nextMacro - idealLineH);
                    float ridgeDetourPenalty = effAvoid * aboveIdeal * 1.85f;

                    float baseCost = dir < 4
                        ? cellCost[nIdx]
                        : 0.5f * (cellCost[nIdx] + Math.Min(cellCost[cz * w + nx], cellCost[nz * w + cx]));

                    if (centerline[nx, nz])
                        baseCost = Math.Max(1.0f, baseCost * 0.45f);

                    float edgeCost = baseCost * stepLen + (slopePenalty + ridgeDetourPenalty) * stepLen;
                    float tentativeG = curG + edgeCost;

                    if (visitStamp[nIdx] != stamp || tentativeG < gScore[nIdx])
                    {
                        visitStamp[nIdx] = stamp;
                        gScore[nIdx] = tentativeG;
                        cameFrom[nIdx] = current;
                        viaPortal[nIdx] = false;
                        heap.Push(nIdx, tentativeG + Heuristic(nx, nz, goal.X, goal.Z));
                    }
                }

                // 2. Straight 90-degree Bridge Portal jumps across narrow rivers/streams
                if (bridgePortals != null && bridgePortals.TryGetValue(current, out var portalList))
                {
                    for (int p = 0; p < portalList.Count; p++)
                    {
                        BridgePortalEdge pe = portalList[p];
                        int nIdx = pe.TargetIdx;
                        if (closedStamp[nIdx] == stamp)
                            continue;

                        int nx = nIdx % w;
                        int nz = nIdx / w;
                        float tentativeG = curG + pe.Cost;

                        if (visitStamp[nIdx] != stamp || tentativeG < gScore[nIdx])
                        {
                            visitStamp[nIdx] = stamp;
                            gScore[nIdx] = tentativeG;
                            cameFrom[nIdx] = current;
                            viaPortal[nIdx] = true;
                            heap.Push(nIdx, tentativeG + Heuristic(nx, nz, goal.X, goal.Z));
                        }
                    }
                }
            }

            int endTraceIdx = found ? goalIdx : closestReachableIdx;
            if (endTraceIdx == startIdx)
                return;

            var rawRev = new List<GridPoint>(w + d);
            var lockedRev = new List<bool>(w + d);
            int curNode = endTraceIdx;
            int guard = w * d + 4;
            while (curNode >= 0 && guard-- > 0)
            {
                bool usedPortal = viaPortal[curNode];
                rawRev.Add(new GridPoint(curNode % w, curNode / w));
                lockedRev.Add(usedPortal);

                if (curNode == startIdx)
                    break;

                int prevNode = cameFrom[curNode];
                if (usedPortal && prevNode >= 0 && lockedRev.Count > 0)
                {
                    // Lock both ends of a straight bridge portal so curve fairing never bends a bridge or its 5-tile approaches!
                    curNode = prevNode;
                    rawRev.Add(new GridPoint(curNode % w, curNode / w));
                    lockedRev.Add(true);
                    if (curNode == startIdx)
                        break;
                    curNode = cameFrom[curNode];
                }
                else
                {
                    curNode = prevNode;
                }
            }
            rawRev.Reverse();
            lockedRev.Reverse();

            // Obstacle-safe curve fairing: rounds stiff 90/45-degree A* grid corners into graceful bends
            // while NEVER entering the 5-tile water exclusion buffer and NEVER bending straight bridge portals!
            if (rawRev.Count >= 4)
            {
                int nPts = rawRev.Count;
                var fx = new float[nPts];
                var fz = new float[nPts];
                var nxArr = new float[nPts];
                var nzArr = new float[nPts];
                for (int i = 0; i < nPts; i++)
                {
                    fx[i] = rawRev[i].X;
                    fz[i] = rawRev[i].Z;
                }

                for (int iter = 0; iter < 6; iter++)
                {
                    nxArr[0] = fx[0];
                    nzArr[0] = fz[0];
                    nxArr[nPts - 1] = fx[nPts - 1];
                    nzArr[nPts - 1] = fz[nPts - 1];

                    for (int i = 1; i < nPts - 1; i++)
                    {
                        if (lockedRev[i])
                        {
                            nxArr[i] = fx[i];
                            nzArr[i] = fz[i];
                            continue;
                        }

                        float candX = 0.50f * fx[i] + 0.25f * (fx[i - 1] + fx[i + 1]);
                        float candZ = 0.50f * fz[i] + 0.25f * (fz[i - 1] + fz[i + 1]);
                        int rx = Math.Clamp((int)Math.Round(candX), 0, w - 1);
                        int rz = Math.Clamp((int)Math.Round(candZ), 0, d - 1);
                        int ox = Math.Clamp((int)Math.Round(fx[i]), 0, w - 1);
                        int oz = Math.Clamp((int)Math.Round(fz[i]), 0, d - 1);

                        bool violatesWaterBuffer = waterDist[rx, rz] < minWaterClearance;
                        bool jumpsCliff = Math.Abs(stepField[rx, rz] - stepField[ox, oz]) > 2.2f;
                        if (!violatesWaterBuffer && !jumpsCliff)
                        {
                            nxArr[i] = candX;
                            nzArr[i] = candZ;
                        }
                        else
                        {
                            nxArr[i] = fx[i];
                            nzArr[i] = fz[i];
                        }
                    }

                    Array.Copy(nxArr, fx, nPts);
                    Array.Copy(nzArr, fz, nPts);
                }

                rawRev.Clear();
                for (int i = 0; i < nPts; i++)
                {
                    GridPoint pt = new GridPoint(
                        Math.Clamp((int)Math.Round(fx[i]), 0, w - 1),
                        Math.Clamp((int)Math.Round(fz[i]), 0, d - 1));
                    if (rawRev.Count == 0 || rawRev[rawRev.Count - 1].X != pt.X || rawRev[rawRev.Count - 1].Z != pt.Z)
                        rawRev.Add(pt);
                }
            }

            // Stamp 100% 4-connected orthogonal path between smoothed points (avoiding elbow steps into < 5-tile water buffer)
            for (int i = 0; i < rawRev.Count; i++)
            {
                if (i == 0)
                {
                    centerline[rawRev[0].X, rawRev[0].Z] = true;
                    continue;
                }

                int x = rawRev[i - 1].X;
                int z = rawRev[i - 1].Z;
                int tx = rawRev[i].X;
                int tz = rawRev[i].Z;

                while (x != tx || z != tz)
                {
                    int dx = tx - x;
                    int dz = tz - z;
                    if (dx != 0 && dz != 0)
                    {
                        int cAx = x + Math.Sign(dx), cAz = z;
                        int cBx = x, cBz = z + Math.Sign(dz);
                        bool okA = waterDist[cAx, cAz] >= minWaterClearance;
                        bool okB = waterDist[cBx, cBz] >= minWaterClearance;
                        float costA = cellCost[cAz * w + cAx] + (okA ? 0f : 5000f);
                        float costB = cellCost[cBz * w + cBx] + (okB ? 0f : 5000f);
                        if (okA != okB)
                        {
                            if (okA) x = cAx; else z = cBz;
                        }
                        else if (Math.Abs(dx) > Math.Abs(dz) || (Math.Abs(dx) == Math.Abs(dz) && costA <= costB))
                        {
                            x = cAx;
                        }
                        else
                        {
                            z = cBz;
                        }
                    }
                    else if (dx != 0)
                    {
                        x += Math.Sign(dx);
                    }
                    else
                    {
                        z += Math.Sign(dz);
                    }
                    centerline[x, z] = true;
                }
            }
        }

        private static float Heuristic(int x, int z, int gx, int gz)
        {
            float dx = gx - x;
            float dz = gz - z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        private static GridPoint PickBestBorderPoint(
            BorderSide side,
            float[,] normHeight,
            float[,] macroStep,
            float[,] localMaxGrad,
            float[,] waterDist,
            float minWaterClearance,
            TerrainGenSettings settings,
            int salt)
        {
            return PickCornerBorderPoint(side, 0.14f, 0.86f, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, salt);
        }

        private static GridPoint PickCornerBorderPoint(
            BorderSide side,
            float minFrac,
            float maxFrac,
            float[,] normHeight,
            float[,] macroStep,
            float[,] localMaxGrad,
            float[,] waterDist,
            float minWaterClearance,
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
            bool foundOutsideBuffer = false;

            // Pass 1: Search the requested range, then widen to full border [0..span-1] if needed to respect the 5-tile water buffer!
            for (int pass = 0; pass < 2 && !foundOutsideBuffer; pass++)
            {
                int s0 = pass == 0 ? iMin : 0;
                int s1 = pass == 0 ? iMax : (span - 1);

                for (int i = s0; i <= s1; i++)
                {
                    int gx = side == BorderSide.West ? 0 : side == BorderSide.East ? w - 1 : i;
                    int gz = side == BorderSide.South ? 0 : side == BorderSide.North ? d - 1 : i;

                    int inX = side == BorderSide.West ? Math.Min(w - 1, 2) : (side == BorderSide.East ? Math.Max(0, w - 3) : gx);
                    int inZ = side == BorderSide.South ? Math.Min(d - 1, 2) : (side == BorderSide.North ? Math.Max(0, d - 3) : gz);

                    bool outsideBuf = waterDist[gx, gz] >= minWaterClearance && waterDist[inX, inZ] >= minWaterClearance;
                    if (foundOutsideBuffer && !outsideBuf)
                        continue;

                    float score = 0.55f * EvaluateAnchorPenalty(gx, gz, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings) +
                                  0.45f * EvaluateAnchorPenalty(inX, inZ, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings);
                    score += PerlinNoise2D.Hash01(settings.Seed, gx, gz, salt) * 0.45f;

                    if ((outsideBuf && !foundOutsideBuffer) || score < bestScore)
                    {
                        foundOutsideBuffer = outsideBuf;
                        bestScore = score;
                        best = new GridPoint(gx, gz);
                    }
                }
            }

            return best;
        }

        private static GridPoint PickCentralHub(
            float[,] normHeight,
            float[,] macroStep,
            float[,] localMaxGrad,
            float[,] waterDist,
            float minWaterClearance,
            TerrainGenSettings settings,
            int w,
            int d)
        {
            return PickRegionValleyPoint(0.24f, 0.76f, 0.24f, 0.76f, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings, w, d);
        }

        private static GridPoint PickRegionValleyPoint(
            float minXFrac,
            float maxXFrac,
            float minZFrac,
            float maxZFrac,
            float[,] normHeight,
            float[,] macroStep,
            float[,] localMaxGrad,
            float[,] waterDist,
            float minWaterClearance,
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
            int stride = Math.Max(1, Math.Min(x1 - x0, z1 - z0) / 22);

            float bestScore = float.MaxValue;
            GridPoint best = new GridPoint((x0 + x1) / 2, (z0 + z1) / 2);

            for (int gz = z0; gz <= z1; gz += stride)
            {
                for (int gx = x0; gx <= x1; gx += stride)
                {
                    float distNorm = (float)Math.Sqrt((gx - cx) * (gx - cx) + (gz - cz) * (gz - cz)) / maxDist;
                    float score = EvaluateAnchorPenalty(gx, gz, normHeight, macroStep, localMaxGrad, waterDist, minWaterClearance, settings) + distNorm * 0.70f;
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
            float[,] macroStep,
            float[,] localMaxGrad,
            float[,] waterDist,
            float minWaterClearance,
            TerrainGenSettings settings)
        {
            _ = macroStep;
            float wd = waterDist[gx, gz];
            float waterPen = wd < minWaterClearance
                ? 5000f + (minWaterClearance - wd) * 1000f
                : (wd < minWaterClearance + 2f ? (minWaterClearance + 2f - wd) * 2.5f : 0f);

            float slopeWeight = 0.25f + PerlinNoise2D.Clamp01(settings.RoadSlopeAvoidance) * 0.75f;
            float grad = localMaxGrad[gx, gz];
            float cliffPen = grad > 1.2f ? (grad - 1.2f) * (grad - 1.2f) * 18f : 0f;
            return waterPen + normHeight[gx, gz] * (slopeWeight * 4.5f) + grad * (slopeWeight * 5.0f) + cliffPen * slopeWeight;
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
                        int maxX = Math.Min(w - 1, gx + 1);
                        int maxZ = Math.Min(d - 1, gz + 1);
                        for (int nz = gz; nz <= maxZ; nz++)
                            for (int nx = gx; nx <= maxX; nx++)
                                roadMask[nx, nz] = true;
                    }
                    else
                    {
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
            var origStep = (float[,])net.FinalStepFloat.Clone();
            var roadCells = new List<GridPoint>(net.RoadCellCount);
            var inwardDist = new float[w, d];
            var waterDist = new float[w, d];
            var heap = new MinHeap(Math.Min(4096, w * d));
            bool hasNonRoad = false;
            bool anyWater = false;

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (waterMask[gx, gz])
                    {
                        waterDist[gx, gz] = 0f;
                        heap.Push(gz * w + gx, 0f);
                        anyWater = true;
                    }
                    else
                    {
                        waterDist[gx, gz] = 999f;
                    }
                }
            }

            if (anyWater)
            {
                while (heap.Count > 0)
                {
                    int cur = heap.Pop(out float curWDist);
                    int cx = cur % w;
                    int cz = cur / w;
                    if (curWDist > waterDist[cx, cz] + 1e-4f)
                        continue;

                    for (int dir = 0; dir < 8; dir++)
                    {
                        int nx = cx + Dir8Dx[dir];
                        int nz = cz + Dir8Dz[dir];
                        if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                            continue;
                        float nextWDist = curWDist + Dir8StepLen[dir];
                        if (nextWDist + 1e-4f < waterDist[nx, nz])
                        {
                            waterDist[nx, nz] = nextWDist;
                            heap.Push(nz * w + nx, nextWDist);
                        }
                    }
                }
                heap.Clear();
            }

            // 1. Compute inward distance from lateral road boundaries (ignoring map outer border so border-touching roads stay centered)
            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (net.IsRoad[gx, gz])
                    {
                        roadCells.Add(new GridPoint(gx, gz));
                        inwardDist[gx, gz] = 999f;
                    }
                    else
                    {
                        hasNonRoad = true;
                        inwardDist[gx, gz] = 0f;
                        heap.Push(gz * w + gx, 0f);
                    }
                }
            }

            if (roadCells.Count == 0)
                return;

            if (hasNonRoad)
            {
                while (heap.Count > 0)
                {
                    int cur = heap.Pop(out float curDist);
                    int cx = cur % w;
                    int cz = cur / w;
                    if (curDist > inwardDist[cx, cz] + 1e-4f)
                        continue;

                    for (int dir = 0; dir < 8; dir++)
                    {
                        int nx = cx + Dir8Dx[dir];
                        int nz = cz + Dir8Dz[dir];
                        if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                            continue;
                        if (!net.IsRoad[nx, nz])
                            continue;

                        float nextDist = curDist + Dir8StepLen[dir];
                        if (nextDist + 1e-4f < inwardDist[nx, nz])
                        {
                            inwardDist[nx, nz] = nextDist;
                            heap.Push(nz * w + nx, nextDist);
                        }
                    }
                }
            }
            else
            {
                for (int i = 0; i < roadCells.Count; i++)
                    inwardDist[roadCells[i].X, roadCells[i].Z] = 1f;
            }

            // 2. Extract topology-preserving 1-cell medial spine of IsRoad via inward-distance-ordered Rosenfeld (8,4) thinning
            var spineMask = new bool[w, d];
            for (int i = 0; i < roadCells.Count; i++)
                spineMask[roadCells[i].X, roadCells[i].Z] = true;

            var sortedByInward = new GridPoint[roadCells.Count];
            var keys = new float[roadCells.Count];
            for (int i = 0; i < roadCells.Count; i++)
            {
                var p = roadCells[i];
                sortedByInward[i] = p;
                // Deterministic tie-breaker keeps peeling symmetric
                keys[i] = inwardDist[p.X, p.Z] + ((p.X * 73856093 ^ p.Z * 19349663) & 0xFFFF) * 1e-7f;
            }
            Array.Sort(keys, sortedByInward);

            bool peeledAny = true;
            int maxPeelPasses = 24;
            while (peeledAny && maxPeelPasses-- > 0)
            {
                peeledAny = false;
                for (int i = 0; i < sortedByInward.Length; i++)
                {
                    int gx = sortedByInward[i].X;
                    int gz = sortedByInward[i].Z;
                    if (!spineMask[gx, gz])
                        continue;

                    if (IsSimpleSpinePoint84(spineMask, gx, gz, w, d))
                    {
                        spineMask[gx, gz] = false;
                        peeledAny = true;
                    }
                }
            }

            // Prune short brush-rasterization side-spurs while preserving real forks, crossroads, and endpoints
            TrimShortSpineSpurs(spineMask, inwardDist, w, d);

            // Collect indexed spine nodes
            var spineNodes = new List<GridPoint>(Math.Max(16, roadCells.Count / 2));
            var spineIndexGrid = new int[w, d];
            for (int gz = 0; gz < d; gz++)
                for (int gx = 0; gx < w; gx++)
                    spineIndexGrid[gx, gz] = -1;

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (!spineMask[gx, gz])
                        continue;
                    spineIndexGrid[gx, gz] = spineNodes.Count;
                    spineNodes.Add(new GridPoint(gx, gz));
                }
            }

            if (spineNodes.Count == 0)
            {
                GridPoint fallback = sortedByInward[sortedByInward.Length - 1];
                spineMask[fallback.X, fallback.Z] = true;
                spineIndexGrid[fallback.X, fallback.Z] = 0;
                spineNodes.Add(fallback);
            }

            int spineCount = spineNodes.Count;

            // Build compact adjacency list (<= 8 neighbors per spine node) & fair 2D spine coordinates (sx, sz)
            var adjCounts = new int[spineCount];
            var adjList = new int[spineCount * 8];
            var sx = new float[spineCount];
            var sz = new float[spineCount];

            for (int s = 0; s < spineCount; s++)
            {
                int cx = spineNodes[s].X;
                int cz = spineNodes[s].Z;
                sx[s] = cx;
                sz[s] = cz;

                int cnt = 0;
                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = cx + Dir8Dx[dir];
                    int nz = cz + Dir8Dz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                        continue;
                    int nbIdx = spineIndexGrid[nx, nz];
                    if (nbIdx < 0)
                        continue;

                    // Skip redundant diagonal edge if a shared orthogonal spine bridge already connects s and nbIdx
                    if (dir >= 4 && (spineMask[nx, cz] || spineMask[cx, nz]))
                        continue;

                    adjList[s * 8 + cnt++] = nbIdx;
                }
                adjCounts[s] = cnt;
            }

            // Fair degree-2 spine coordinates into a smooth floating-point 2D curve so cross-sections are orthogonal at any angle
            if (spineCount >= 3)
            {
                var nextSx = new float[spineCount];
                var nextSz = new float[spineCount];
                for (int iter = 0; iter < 4; iter++)
                {
                    for (int s = 0; s < spineCount; s++)
                    {
                        if (adjCounts[s] == 2)
                        {
                            int n0 = adjList[s * 8];
                            int n1 = adjList[s * 8 + 1];
                            nextSx[s] = 0.50f * sx[s] + 0.25f * (sx[n0] + sx[n1]);
                            nextSz[s] = 0.50f * sz[s] + 0.25f * (sz[n0] + sz[n1]);
                        }
                        else
                        {
                            nextSx[s] = sx[s];
                            nextSz[s] = sz[s];
                        }
                    }
                    Array.Copy(nextSx, sx, spineCount);
                    Array.Copy(nextSz, sz, spineCount);
                }
            }

            // 3. Voronoi mapping inside IsRoad: assign every road cell to its nearest spine node
            var nearestSpine = new int[w, d];
            var distToSpine = new float[w, d];
            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    nearestSpine[gx, gz] = -1;
                    distToSpine[gx, gz] = 999f;
                }
            }

            heap.Clear();
            for (int s = 0; s < spineCount; s++)
            {
                int gx = spineNodes[s].X;
                int gz = spineNodes[s].Z;
                nearestSpine[gx, gz] = s;
                distToSpine[gx, gz] = 0f;
                heap.Push(gz * w + gx, 0f);
            }

            while (heap.Count > 0)
            {
                int cur = heap.Pop(out float curDist);
                int cx = cur % w;
                int cz = cur / w;
                if (curDist > distToSpine[cx, cz] + 1e-4f)
                    continue;

                int owner = nearestSpine[cx, cz];
                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = cx + Dir8Dx[dir];
                    int nz = cz + Dir8Dz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                        continue;
                    if (!net.IsRoad[nx, nz])
                        continue;

                    float nextDist = curDist + Dir8StepLen[dir];
                    if (nextDist + 1e-4f < distToSpine[nx, nz])
                    {
                        distToSpine[nx, nz] = nextDist;
                        nearestSpine[nx, nz] = owner;
                        heap.Push(nz * w + nx, nextDist);
                    }
                }
            }

            // 4. Sample cross-sectional terrain average onto each spine node & detect bridge clearance over water
            var sliceSum = new float[spineCount];
            var sliceCount = new int[spineCount];
            var minBridgeZ = new float[spineCount];
            for (int s = 0; s < spineCount; s++)
                minBridgeZ[s] = -999f;

            for (int i = 0; i < roadCells.Count; i++)
            {
                int gx = roadCells[i].X;
                int gz = roadCells[i].Z;
                int s = nearestSpine[gx, gz];
                if (s < 0)
                    continue;

                float cellOrig = origStep[gx, gz];
                if (waterMask[gx, gz])
                {
                    float waterSurf = settings.EnableWaterLevel
                        ? Math.Max(cellOrig, settings.WaterLevelStep)
                        : cellOrig;

                    // Give bridges real 3D open-air clearance (+2 slabs = 1.0u above multi-cell rivers; +1.6 slabs over tiny brooks)
                    int adjWet = 0;
                    for (int dir = 0; dir < 4; dir++)
                    {
                        int nx = gx + OrthoDx[dir];
                        int nz = gz + OrthoDz[dir];
                        if ((uint)nx < (uint)w && (uint)nz < (uint)d && waterMask[nx, nz])
                            adjWet++;
                    }
                    float bridgeClearance = adjWet >= 2 ? 2.25f : 2.0f;
                    float reqBridge = waterSurf + bridgeClearance;
                    if (reqBridge > minBridgeZ[s])
                        minBridgeZ[s] = reqBridge;
                    cellOrig = Math.Max(cellOrig, reqBridge);
                }

                sliceSum[s] += cellOrig;
                sliceCount[s]++;
            }

            var rawSpineZ = new float[spineCount];
            var spineZ = new float[spineCount];
            for (int s = 0; s < spineCount; s++)
            {
                int gx = spineNodes[s].X;
                int gz = spineNodes[s].Z;
                float avg = sliceCount[s] > 0 ? (sliceSum[s] / sliceCount[s]) : origStep[gx, gz];
                if (minBridgeZ[s] > -100f)
                    avg = Math.Max(avg, minBridgeZ[s]);
                rawSpineZ[s] = avg;
                spineZ[s] = avg;
            }

            // 5. Longitudinal Cut & Embankment Filter on Spine:
            //    - Cuts through hill crests (spineZ < origStep)
            //    - Raises embankments across dips/hollows between hills (spineZ > origStep)
            //    - Preserves broad macro-topography (natural uphill climbs and downhill descents)
            if (spineCount > 1)
            {
                int smoothIters = settings.RoadSmoothProfile ? 52 : 10;
                var nextZ = new float[spineCount];

                for (int iter = 0; iter < smoothIters; iter++)
                {
                    for (int s = 0; s < spineCount; s++)
                    {
                        int cnt = adjCounts[s];
                        if (cnt == 0)
                        {
                            nextZ[s] = spineZ[s];
                            continue;
                        }

                        // Soft macro-tether at endpoints keeps overall hillside climbs/descents anchored without pinning sharp bumps
                        float selfW = cnt == 1 ? 2.4f : 2.0f;
                        float sum = spineZ[s] * selfW;
                        float wt = selfW;

                        for (int k = 0; k < cnt; k++)
                        {
                            int nb = adjList[s * 8 + k];
                            float dx = sx[nb] - sx[s];
                            float dz = sz[nb] - sz[s];
                            float invLen = 1.0f / Math.Max(0.75f, (float)Math.Sqrt(dx * dx + dz * dz));
                            sum += spineZ[nb] * invLen;
                            wt += invLen;
                        }

                        float val = sum / wt;
                        if (cnt == 1)
                            val = val * 0.94f + rawSpineZ[s] * 0.06f;

                        if (minBridgeZ[s] > -100f && val < minBridgeZ[s])
                            val = minBridgeZ[s];

                        nextZ[s] = val;
                    }

                    Array.Copy(nextZ, spineZ, spineCount);
                }

                // Symmetric Mass-Balanced Max-Grade Relaxation:
                // Prevents steep staircases on abrupt escarpments by cutting deeper at the cliff top
                // and building an approach ramp embankment at the cliff bottom, while leaving gentle natural slopes untouched.
                if (settings.RoadSmoothProfile)
                {
                    float maxGradePerCell;
                    switch (settings.RoadType)
                    {
                        case RoadType.IntercityHighway:
                            maxGradePerCell = 0.27f;
                            break;
                        case RoadType.Trail:
                            maxGradePerCell = 0.40f;
                            break;
                        case RoadType.CountryRoad:
                        default:
                            maxGradePerCell = 0.33f;
                            break;
                    }

                    for (int pass = 0; pass < 28; pass++)
                    {
                        bool forward = (pass & 1) == 0;
                        for (int idx = 0; idx < spineCount; idx++)
                        {
                            int s = forward ? idx : (spineCount - 1 - idx);
                            int cnt = adjCounts[s];
                            for (int k = 0; k < cnt; k++)
                            {
                                int nb = adjList[s * 8 + k];
                                if (nb <= s)
                                    continue;

                                float dx = sx[nb] - sx[s];
                                float dz = sz[nb] - sz[s];
                                float segLen = Math.Max(0.85f, (float)Math.Sqrt(dx * dx + dz * dz));
                                float maxDelta = maxGradePerCell * segLen;
                                float diff = spineZ[nb] - spineZ[s];

                                if (Math.Abs(diff) > maxDelta)
                                {
                                    float excess = Math.Abs(diff) - maxDelta;
                                    float sign = diff > 0f ? 1f : -1f;
                                    spineZ[s] += sign * excess * 0.5f;
                                    spineZ[nb] -= sign * excess * 0.5f;

                                    if (minBridgeZ[s] > -100f && spineZ[s] < minBridgeZ[s])
                                        spineZ[s] = minBridgeZ[s];
                                    if (minBridgeZ[nb] > -100f && spineZ[nb] < minBridgeZ[nb])
                                        spineZ[nb] = minBridgeZ[nb];
                                }
                            }
                        }
                    }

                    // Final micro-polish pass (3 iterations) so slope-clamped transitions curve smoothly
                    for (int iter = 0; iter < 3; iter++)
                    {
                        for (int s = 0; s < spineCount; s++)
                        {
                            int cnt = adjCounts[s];
                            if (cnt < 2)
                            {
                                nextZ[s] = spineZ[s];
                                continue;
                            }
                            float sum = spineZ[s] * 3.0f;
                            float wt = 3.0f;
                            for (int k = 0; k < cnt; k++)
                            {
                                sum += spineZ[adjList[s * 8 + k]];
                                wt += 1.0f;
                            }
                            float val = sum / wt;
                            if (minBridgeZ[s] > -100f && val < minBridgeZ[s])
                                val = minBridgeZ[s];
                            nextZ[s] = val;
                        }
                        Array.Copy(nextZ, spineZ, spineCount);
                    }
                }
            }

            // Apply explicit RoadElevationOffsetSteps (-4..+4) while keeping bridges safely above water
            float maxAllowedStep = Math.Min(36f, Math.Max(settings.MaxElevationSteps, 0) + Math.Max(0, settings.RoadElevationOffsetSteps) + 2f);
            for (int s = 0; s < spineCount; s++)
            {
                float elevated = spineZ[s] + settings.RoadElevationOffsetSteps;
                if (minBridgeZ[s] > -100f && elevated < minBridgeZ[s])
                    elevated = minBridgeZ[s];
                spineZ[s] = PerlinNoise2D.Clamp(elevated, 0f, maxAllowedStep);
            }

            // 6. Project every road cell perpendicularly onto the smoothed spine polyline segments -> 100% flat cross-sections!
            for (int i = 0; i < roadCells.Count; i++)
            {
                int gx = roadCells[i].X;
                int gz = roadCells[i].Z;
                int s0 = nearestSpine[gx, gz];

                float resolvedZ = EvaluateProjectedSpineHeight(
                    gx,
                    gz,
                    s0,
                    sx,
                    sz,
                    spineZ,
                    adjCounts,
                    adjList);

                if (waterMask[gx, gz])
                {
                    float waterSurf = settings.EnableWaterLevel
                        ? Math.Max(origStep[gx, gz], settings.WaterLevelStep)
                        : origStep[gx, gz];
                    resolvedZ = Math.Max(resolvedZ, waterSurf + 2.0f);
                }

                resolvedZ = PerlinNoise2D.Clamp(resolvedZ, 0f, maxAllowedStep);
                net.FinalStepFloat[gx, gz] = resolvedZ;
                net.RoadDistance[gx, gz] = 0f;

                float orig = origStep[gx, gz];
                float cut = Math.Max(0f, orig - resolvedZ);
                float fill = Math.Max(0f, resolvedZ - orig);
                net.RoadCutDepth[gx, gz] = cut;
                net.RoadFillHeight[gx, gz] = fill;
                net.NearbyRoadCut[gx, gz] = cut;
                net.NearbyRoadFill[gx, gz] = fill;
            }

            // 7. Outward 8-way Chamfer Distance Field & Adaptive Lateral Cut / Embankment Slopes
            const float MaxLateralSearch = 11.5f;
            var refRoadZ = new float[w, d];
            var orderedSlopeCells = new List<GridPoint>(Math.Min(w * d, roadCells.Count * 6));
            heap.Clear();

            for (int i = 0; i < roadCells.Count; i++)
            {
                int gx = roadCells[i].X;
                int gz = roadCells[i].Z;
                refRoadZ[gx, gz] = net.FinalStepFloat[gx, gz];
                heap.Push(gz * w + gx, 0f);
            }

            while (heap.Count > 0)
            {
                int cur = heap.Pop(out float curDist);
                int cx = cur % w;
                int cz = cur / w;
                if (curDist > net.RoadDistance[cx, cz] + 1e-4f)
                    continue;

                if (curDist > 0f)
                    orderedSlopeCells.Add(new GridPoint(cx, cz));

                if (curDist >= MaxLateralSearch)
                    continue;

                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = cx + Dir8Dx[dir];
                    int nz = cz + Dir8Dz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                        continue;

                    float nextDist = curDist + Dir8StepLen[dir];
                    if (nextDist + 1e-4f < net.RoadDistance[nx, nz] && nextDist <= MaxLateralSearch)
                    {
                        net.RoadDistance[nx, nz] = nextDist;
                        refRoadZ[nx, nz] = refRoadZ[cx, cz];
                        net.NearbyRoadCut[nx, nz] = net.NearbyRoadCut[cx, cz];
                        net.NearbyRoadFill[nx, nz] = net.NearbyRoadFill[cx, cz];
                        heap.Push(nz * w + nx, nextDist);
                    }
                }
            }

            // Smoothly average refRoadZ, NearbyRoadCut & NearbyRoadFill outward across neighbors for seamless slope fans on bends
            for (int i = 0; i < orderedSlopeCells.Count; i++)
            {
                int gx = orderedSlopeCells[i].X;
                int gz = orderedSlopeCells[i].Z;
                float myDist = net.RoadDistance[gx, gz];

                float sumZ = 0f, sumCut = 0f, sumFill = 0f, wt = 0f;
                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = gx + Dir8Dx[dir];
                    int nz = gz + Dir8Dz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                        continue;
                    float nd = net.RoadDistance[nx, nz];
                    if (nd < myDist - 0.15f)
                    {
                        float kw = dir < 4 ? 1.0f : 0.7f;
                        sumZ += refRoadZ[nx, nz] * kw;
                        sumCut += net.NearbyRoadCut[nx, nz] * kw;
                        sumFill += net.NearbyRoadFill[nx, nz] * kw;
                        wt += kw;
                    }
                }

                if (wt > 1e-5f)
                {
                    refRoadZ[gx, gz] = sumZ / wt;
                    net.NearbyRoadCut[gx, gz] = sumCut / wt;
                    net.NearbyRoadFill[gx, gz] = sumFill / wt;
                }
            }

            int shoulderSetting = Math.Clamp(settings.RoadShoulderBlendCells, 0, 5);
            if (shoulderSetting <= 0)
            {
                // Sharp retaining cut/wall mode: mark immediate 1-cell verge for obstacle clearing & retaining masonry
                for (int i = 0; i < orderedSlopeCells.Count; i++)
                {
                    int gx = orderedSlopeCells[i].X;
                    int gz = orderedSlopeCells[i].Z;
                    if (net.RoadDistance[gx, gz] <= 1.15f && !waterMask[gx, gz])
                        net.IsRoadShoulder[gx, gz] = true;
                }
                return;
            }

            float slopeWidthFactor = 0.90f + shoulderSetting * 0.34f; // 1.24 .. 2.60 cells per slab of cut/fill
            float maxSlopeRate = shoulderSetting >= 3 ? 0.76f : (shoulderSetting == 2 ? 0.92f : 1.20f);

            for (int i = 0; i < orderedSlopeCells.Count; i++)
            {
                int gx = orderedSlopeCells[i].X;
                int gz = orderedSlopeCells[i].Z;
                if (waterMask[gx, gz])
                    continue;

                float dist = net.RoadDistance[gx, gz];
                float orig = origStep[gx, gz];
                float rZ = refRoadZ[gx, gz];
                float diff = orig - rZ; // > 0: hill cut (выемка), < 0: valley embankment (насыпь)
                float absDiff = Math.Abs(diff);

                float effWidth = PerlinNoise2D.Clamp(
                    Math.Max(shoulderSetting + 0.75f, absDiff * slopeWidthFactor + 0.85f),
                    1.45f,
                    10.5f);

                if (dist > effWidth)
                    continue;

                float graded;
                if (absDiff < 0.08f)
                {
                    graded = orig;
                }
                else if (diff > 0f)
                {
                    // Hill Cut Slope (откос выемки):
                    // Narrow drainage verge at dist ~ 1.0, then smooth concave-to-S-curve slope rising into the hillside
                    float u = PerlinNoise2D.Clamp01(dist / effWidth);
                    float sCurve = u * u * (3f - 2f * u);
                    float concave = (float)Math.Pow(u, 1.28f);
                    float t = 0.55f * sCurve + 0.45f * concave;
                    graded = rZ + diff * t;

                    // Enforce maximum cut-face steepness near the roadbed so deep cuts open into broad mountain passes
                    float capRise = rZ + dist * maxSlopeRate;
                    if (u < 0.72f)
                    {
                        float capW = 1f - PerlinNoise2D.SmoothStep(0.32f, 0.72f, u);
                        float capped = Math.Min(graded, capRise);
                        graded += (capped - graded) * capW;
                    }
                    graded = Math.Min(orig, Math.Max(rZ, graded));
                }
                else
                {
                    // Valley Embankment Slope (откос насыпи):
                    // Smoothly flares outward and downward from the raised roadbed crest to the valley floor
                    float u = PerlinNoise2D.Clamp01(dist / effWidth);
                    float sCurve = u * u * (3f - 2f * u);
                    graded = rZ + diff * sCurve; // diff < 0 -> steps smoothly down toward orig

                    float capDrop = rZ - dist * maxSlopeRate;
                    if (u < 0.72f)
                    {
                        float capW = 1f - PerlinNoise2D.SmoothStep(0.32f, 0.72f, u);
                        float capped = Math.Max(graded, capDrop);
                        graded += (capped - graded) * capW;
                    }
                    graded = Math.Max(orig, Math.Min(rZ, graded));

                    // NEVER let road embankments lift river/stream banks into vertical walls near water!
                    // Keep shorelines at their natural gentle valley slope (0% embankment fill within 2.2 tiles of water).
                    if (anyWater && graded > orig && waterDist[gx, gz] < 5.6f)
                    {
                        float bankSafeScale = PerlinNoise2D.SmoothStep(2.2f, 5.6f, waterDist[gx, gz]);
                        graded = orig + (graded - orig) * bankSafeScale;
                    }
                }

                // Never pull a dry shoreline bank below an immediately adjacent water cell
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = gx + OrthoDx[dir];
                    int nz = gz + OrthoDz[dir];
                    if ((uint)nx < (uint)w && (uint)nz < (uint)d && waterMask[nx, nz])
                    {
                        if (graded < origStep[nx, nz])
                            graded = origStep[nx, nz];
                    }
                }

                graded = PerlinNoise2D.Clamp(graded, 0f, maxAllowedStep);
                net.FinalStepFloat[gx, gz] = graded;

                if (dist <= Math.Max(1.45f, shoulderSetting + 0.35f) || Math.Abs(graded - orig) >= 0.16f)
                    net.IsRoadShoulder[gx, gz] = true;
            }

            // Gentle 1-pass lateral smoothing across graded cut/embankment slopes so diagonal contours blend organically
            var smoothedSlope = (float[,])net.FinalStepFloat.Clone();
            for (int i = 0; i < orderedSlopeCells.Count; i++)
            {
                int gx = orderedSlopeCells[i].X;
                int gz = orderedSlopeCells[i].Z;
                if (!net.IsRoadShoulder[gx, gz] || waterMask[gx, gz])
                    continue;
                if (net.RoadDistance[gx, gz] <= 1.05f)
                    continue;

                float sum = net.FinalStepFloat[gx, gz] * 2.6f;
                float wt = 2.6f;
                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = gx + Dir8Dx[dir];
                    int nz = czSafe(gz + Dir8Dz[dir], d);
                    if ((uint)nx >= (uint)w || (uint)(gz + Dir8Dz[dir]) >= (uint)d)
                        continue;
                    if (waterMask[nx, nz])
                        continue;
                    if (anyWater && net.IsRoad[nx, nz] && waterDist[nx, nz] < 4.2f)
                        continue;
                    float kw = dir < 4 ? 1.0f : 0.65f;
                    sum += net.FinalStepFloat[nx, nz] * kw;
                    wt += kw;
                }
                smoothedSlope[gx, gz] = sum / wt;
            }

            for (int i = 0; i < orderedSlopeCells.Count; i++)
            {
                int gx = orderedSlopeCells[i].X;
                int gz = orderedSlopeCells[i].Z;
                if (waterMask[gx, gz])
                    continue;

                if (net.IsRoadShoulder[gx, gz] && net.RoadDistance[gx, gz] > 1.05f)
                {
                    float val = smoothedSlope[gx, gz];
                    for (int dir = 0; dir < 4; dir++)
                    {
                        int nx = gx + OrthoDx[dir];
                        int nz = gz + OrthoDz[dir];
                        if ((uint)nx < (uint)w && (uint)nz < (uint)d && waterMask[nx, nz] && val < origStep[nx, nz])
                            val = origStep[nx, nz];
                    }
                    net.FinalStepFloat[gx, gz] = val;
                }

                float finalH = net.FinalStepFloat[gx, gz];
                float orig = origStep[gx, gz];
                net.RoadCutDepth[gx, gz] = Math.Max(0f, orig - finalH);
                net.RoadFillHeight[gx, gz] = Math.Max(0f, finalH - orig);
            }
        }

        private static int czSafe(int val, int d) => val < 0 ? 0 : (val >= d ? d - 1 : val);

        private static float EvaluateProjectedSpineHeight(
            int gx,
            int gz,
            int s0,
            float[] sx,
            float[] sz,
            float[] spineZ,
            int[] adjCounts,
            int[] adjList)
        {
            if (s0 < 0)
                return 0f;

            int cnt0 = adjCounts[s0];
            if (cnt0 == 0)
                return spineZ[s0];

            float bestDistSq = float.MaxValue;
            float bestZ = spineZ[s0];

            // Check segments attached to s0 and 1-hop neighbors of s0 (~2..6 segments total)
            for (int k = 0; k < cnt0; k++)
            {
                int s1 = adjList[s0 * 8 + k];
                ProjectOntoSegment(gx, gz, s0, s1, sx, sz, spineZ, ref bestDistSq, ref bestZ);

                int cnt1 = adjCounts[s1];
                for (int m = 0; m < cnt1; m++)
                {
                    int s2 = adjList[s1 * 8 + m];
                    if (s2 != s0)
                        ProjectOntoSegment(gx, gz, s1, s2, sx, sz, spineZ, ref bestDistSq, ref bestZ);
                }
            }

            return bestZ;
        }

        private static void ProjectOntoSegment(
            int gx,
            int gz,
            int u,
            int v,
            float[] sx,
            float[] sz,
            float[] spineZ,
            ref float bestDistSq,
            ref float bestZ)
        {
            float ux = sx[u];
            float uz = sz[u];
            float dx = sx[v] - ux;
            float dz = sz[v] - uz;
            float lenSq = dx * dx + dz * dz;

            float t = lenSq > 1e-5f
                ? PerlinNoise2D.Clamp01(((gx - ux) * dx + (gz - uz) * dz) / lenSq)
                : 0f;

            float px = ux + t * dx;
            float pz = uz + t * dz;
            float ex = gx - px;
            float ez = gz - pz;
            float distSq = ex * ex + ez * ez;

            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestZ = spineZ[u] + t * (spineZ[v] - spineZ[u]);
            }
        }

        /// <summary>
        /// Exact Rosenfeld (8,4) digital-topology simple-point test:
        /// Returns true iff removing (gx, gz) preserves 8-connectivity of spineMask, preserves all endpoints (count >= 2),
        /// and never creates a 4-hole in !spineMask.
        /// </summary>
        private static bool IsSimpleSpinePoint84(bool[,] spineMask, int gx, int gz, int w, int d)
        {
            Span<bool> nb = stackalloc bool[8];
            int fgCount = 0;
            bool has4Background = false;

            for (int k = 0; k < 8; k++)
            {
                int nx = gx + Ring8Dx[k];
                int nz = gz + Ring8Dz[k];
                bool on = (uint)nx < (uint)w && (uint)nz < (uint)d && spineMask[nx, nz];
                nb[k] = on;
                if (on)
                    fgCount++;
                else if ((k & 1) == 0) // N0, N2, N4, N6 are the 4 orthogonal neighbors
                    has4Background = true;
            }

            // Keep isolated points & endpoints (fgCount <= 1), and never punch holes in interior points (!has4Background)
            if (fgCount < 2 || !has4Background)
                return false;

            // Check that all foreground neighbors in 3x3 \ {p} form a single 8-connected component
            int first = -1;
            for (int k = 0; k < 8; k++)
            {
                if (nb[k])
                {
                    first = k;
                    break;
                }
            }

            Span<bool> visited = stackalloc bool[8];
            Span<int> stack = stackalloc int[8];
            visited[first] = true;
            stack[0] = first;
            int sp = 1;
            int reached = 0;

            while (sp > 0)
            {
                int u = stack[--sp];
                reached++;
                int ux = Ring8Dx[u];
                int uz = Ring8Dz[u];

                for (int v = 0; v < 8; v++)
                {
                    if (!nb[v] || visited[v])
                        continue;
                    if (Math.Max(Math.Abs(ux - Ring8Dx[v]), Math.Abs(uz - Ring8Dz[v])) <= 1)
                    {
                        visited[v] = true;
                        stack[sp++] = v;
                    }
                }
            }

            return reached == fgCount;
        }

        private static void TrimShortSpineSpurs(bool[,] spineMask, float[,] inwardDist, int w, int d)
        {
            var branch = new List<GridPoint>(16);

            for (int pass = 0; pass < 3; pass++)
            {
                var tips = new List<GridPoint>(32);
                for (int gz = 0; gz < d; gz++)
                {
                    for (int gx = 0; gx < w; gx++)
                    {
                        if (!spineMask[gx, gz])
                            continue;
                        if (CountSpineNeighbors8(spineMask, gx, gz, w, d) == 1)
                            tips.Add(new GridPoint(gx, gz));
                    }
                }

                bool removedAny = false;
                for (int t = 0; t < tips.Count; t++)
                {
                    GridPoint cur = tips[t];
                    if (!spineMask[cur.X, cur.Z] || CountSpineNeighbors8(spineMask, cur.X, cur.Z, w, d) != 1)
                        continue;

                    branch.Clear();
                    GridPoint prev = new GridPoint(-1, -1);
                    int junctionDeg = 0;
                    GridPoint junctionPt = cur;

                    while (branch.Count <= 16)
                    {
                        branch.Add(cur);
                        int deg = 0;
                        GridPoint next = default;

                        for (int dir = 0; dir < 8; dir++)
                        {
                            int nx = cur.X + Dir8Dx[dir];
                            int nz = cur.Z + Dir8Dz[dir];
                            if ((uint)nx >= (uint)w || (uint)nz >= (uint)d || !spineMask[nx, nz])
                                continue;
                            deg++;
                            if (nx != prev.X || nz != prev.Z)
                                next = new GridPoint(nx, nz);
                        }

                        if (branch.Count > 1 && deg != 2)
                        {
                            junctionDeg = deg;
                            junctionPt = cur;
                            break;
                        }

                        if (branch.Count == 1 && deg != 1)
                            break;

                        prev = cur;
                        cur = next;
                        int nextDeg = CountSpineNeighbors8(spineMask, cur.X, cur.Z, w, d);
                        if (nextDeg >= 3)
                        {
                            junctionDeg = nextDeg;
                            junctionPt = cur;
                            break;
                        }
                        if (nextDeg <= 1)
                        {
                            // End-to-end standalone stroke with zero junctions -> never trim!
                            junctionDeg = 1;
                            break;
                        }
                    }

                    if (junctionDeg >= 3)
                    {
                        int maxSpurLen = Math.Max(2, (int)Math.Ceiling(inwardDist[junctionPt.X, junctionPt.Z] + 1.15f));
                        if (branch.Count <= maxSpurLen)
                        {
                            for (int b = 0; b < branch.Count; b++)
                                spineMask[branch[b].X, branch[b].Z] = false;
                            removedAny = true;
                        }
                    }
                }

                if (!removedAny)
                    break;
            }
        }

        private static int CountSpineNeighbors8(bool[,] spineMask, int gx, int gz, int w, int d)
        {
            int c = 0;
            for (int dir = 0; dir < 8; dir++)
            {
                int nx = gx + Dir8Dx[dir];
                int nz = gz + Dir8Dz[dir];
                if ((uint)nx < (uint)w && (uint)nz < (uint)d && spineMask[nx, nz])
                    c++;
            }
            return c;
        }

        private static float[,] ComputeMacroSmoothedField(float[,] src, int w, int d, int passes)
        {
            var cur = (float[,])src.Clone();
            var next = new float[w, d];

            for (int p = 0; p < passes; p++)
            {
                for (int gz = 0; gz < d; gz++)
                {
                    for (int gx = 0; gx < w; gx++)
                    {
                        float sum = 0f;
                        float wt = 0f;
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            int nz = gz + dz;
                            if ((uint)nz >= (uint)d) continue;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = gx + dx;
                                if ((uint)nx >= (uint)w) continue;
                                float kw = (dx == 0 && dz == 0) ? 4f : ((dx == 0 || dz == 0) ? 2f : 1f);
                                sum += cur[nx, nz] * kw;
                                wt += kw;
                            }
                        }
                        next[gx, gz] = sum / wt;
                    }
                }

                var tmp = cur;
                cur = next;
                next = tmp;
            }

            return cur;
        }
    }
}
