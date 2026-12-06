using System;
using System.Collections.Generic;

namespace TSTerrainGenerator.Core
{
    public sealed class HydrologyResult
    {
        public int Width2x2 { get; }
        public int Depth2x2 { get; }
        public bool[,] IsWater { get; }
        public bool[,] IsManualWater { get; }
        public WaterBodyKind[,] WaterKind { get; }
        public bool[,] ForcedDry { get; }
        public float[,] StepFloat { get; }
        public float[,] ShoreDistance { get; }
        public int[,] NearestWaterStep { get; }
        public WaterBodyKind[,] NearestWaterKind { get; }
        public int[,] WaterDepthSteps { get; }
        public float[,] InwardWaterDistance { get; }
        public int MaxWaterStep { get; set; }

        public HydrologyResult(int w, int d)
        {
            Width2x2 = w;
            Depth2x2 = d;
            IsWater = new bool[w, d];
            IsManualWater = new bool[w, d];
            WaterKind = new WaterBodyKind[w, d];
            ForcedDry = new bool[w, d];
            StepFloat = new float[w, d];
            ShoreDistance = new float[w, d];
            NearestWaterStep = new int[w, d];
            NearestWaterKind = new WaterBodyKind[w, d];
            WaterDepthSteps = new int[w, d];
            InwardWaterDistance = new float[w, d];

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    ShoreDistance[gx, gz] = 999f;
                    NearestWaterStep[gx, gz] = 0;
                }
            }
        }
    }

    /// <summary>
    /// Heightmap-aware procedural & manual hydrology engine:
    /// - Routes procedural rivers & tributary streams around hills through the lowest natural valleys (8-way A*).
    /// - Forms natural low-basin lakes with organic warped shorelines and connected outflow rivers.
    /// - Carves monotonically non-increasing hydraulic channels for BOTH procedural and brush-painted rivers/streams
    ///   so water NEVER climbs over hills or splits sideways across its width.
    /// - Performs wide multi-ring concave valley & littoral beach grading so shorelines blend flush into water
    ///   with zero vertical block walls.
    /// Pure C# (netstandard2.1) with zero Unity dependencies.
    /// </summary>
    public static class HydrologyGenerator
    {
        private enum BorderSide
        {
            West = 0,
            East = 1,
            South = 2,
            North = 3
        }

        private struct GridPt
        {
            public int X;
            public int Z;

            public GridPt(int x, int z)
            {
                X = x;
                Z = z;
            }
        }

        private sealed class LakeBasin
        {
            public int CenterX;
            public int CenterZ;
            public int LakeStep;
            public List<GridPt> Cells = new List<GridPt>();
            public List<GridPt> RimCells = new List<GridPt>();
        }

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
                int top = _nodes[0];
                priority = _priorities[0];
                int last = --_count;
                if (last > 0)
                {
                    _nodes[0] = _nodes[last];
                    _priorities[0] = _priorities[last];
                    SiftDown(0);
                }
                return top;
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

        public static HydrologyResult Generate(
            TerrainGenSettings settings,
            TerrainPaintOverlay overlay,
            float[,] combinedHeight,
            float[,] initialStepFloat)
        {
            int w = initialStepFloat.GetLength(0);
            int d = initialStepFloat.GetLength(1);
            var hydro = new HydrologyResult(w, d);

            bool hasWaterOverlay = overlay != null && overlay.HasWaterEdits &&
                                   overlay.ManualWaterMask != null &&
                                   overlay.Width2x2 == w && overlay.Depth2x2 == d;

            float minMapStep = float.MaxValue;
            float maxMapStep = float.MinValue;

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    float s = initialStepFloat[gx, gz];
                    hydro.StepFloat[gx, gz] = s;
                    if (s < minMapStep) minMapStep = s;
                    if (s > maxMapStep) maxMapStep = s;

                    if (hasWaterOverlay && overlay.ManualWaterMask[gx, gz] == TerrainPaintOverlay.WaterMaskErase)
                        hydro.ForcedDry[gx, gz] = true;
                }
            }

            if (minMapStep == float.MaxValue) minMapStep = 0f;
            if (maxMapStep == float.MinValue) maxMapStep = 0f;

            // Macro-smoothed heightfield (3 passes) locates genuine valleys/basins rather than 1-cell noise dimples
            float[,] macroStep = ComputeMacroSmoothedField(hydro.StepFloat, w, d, passes: 3);

            // 1. Apply global lowland/coastal water (Water Level) first so island estuaries & coastal rivers know sea level
            if (settings.EnableWaterLevel)
            {
                for (int gz = 0; gz < d; gz++)
                {
                    for (int gx = 0; gx < w; gx++)
                    {
                        if (hydro.ForcedDry[gx, gz])
                            continue;

                        int preStep = settings.MaxElevationSteps > 0
                            ? Math.Clamp((int)Math.Round(hydro.StepFloat[gx, gz]), 0, settings.MaxElevationSteps)
                            : 0;

                        if (preStep <= settings.WaterLevelStep)
                        {
                            hydro.IsWater[gx, gz] = true;
                            hydro.WaterKind[gx, gz] = WaterBodyKind.Natural;
                            hydro.StepFloat[gx, gz] = settings.WaterLevelStep;
                            if (settings.WaterLevelStep > hydro.MaxWaterStep)
                                hydro.MaxWaterStep = settings.WaterLevelStep;
                        }
                    }
                }
            }

            // 2. Procedural Hydrology (ThroughRiver, RiverAndTributaries, Lakeland)
            if (settings.WaterPreset != AutoWaterPreset.None)
            {
                GenerateProceduralHydrology(
                    settings,
                    hydro,
                    initialStepFloat,
                    macroStep,
                    minMapStep,
                    maxMapStep,
                    w,
                    d);
            }

            // 3. Manual Water Overlay (Lake / River / Stream / Erase) with hydraulic valley carving (zero hill climbing)
            if (hasWaterOverlay)
            {
                ApplyManualWaterOverlay(
                    settings,
                    overlay,
                    hydro,
                    initialStepFloat,
                    macroStep,
                    w,
                    d);
            }

            // 4. Unified multi-ring concave valley & flush beach grading across ALL water bodies
            GradeShorelineValleysAndComputeDistanceField(settings, hydro, w, d);

            // 5. Smooth underwater bathymetry (1-slab shallow littoral shelf -> 2..3-slab deeper channels/basins)
            ComputeUnderwaterBathymetry(settings, hydro, w, d);

            // 6. Sync combinedHeight so downstream RoadGenerator A* & Biome resolution see the carved valleys & banks
            if (settings.MaxElevationSteps > 0)
            {
                float invMax = 1f / settings.MaxElevationSteps;
                for (int gz = 0; gz < d; gz++)
                    for (int gx = 0; gx < w; gx++)
                        combinedHeight[gx, gz] = PerlinNoise2D.Clamp01(hydro.StepFloat[gx, gz] * invMax);
            }

            return hydro;
        }

        private static void GenerateProceduralHydrology(
            TerrainGenSettings settings,
            HydrologyResult hydro,
            float[,] origStepFloat,
            float[,] macroStep,
            float minMapStep,
            float maxMapStep,
            int w,
            int d)
        {
            var meanderNoise = new PerlinNoise2D(settings.Seed ^ 0x3D6A91C7);
            float meanderScale = Math.Max(12f, Math.Min(w, d) * 0.32f);
            float span = Math.Max(1.0f, maxMapStep - minMapStep);

            // Build strongly nonlinear valley-seeking traversal cost grid:
            // Hills & ridges get heavy cubic elevation penalties so rivers ALWAYS route around hills via lowest valleys.
            var cellCost = new float[w * d];
            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    int idx = gz * w + gx;
                    float relH = PerlinNoise2D.Clamp01((macroStep[gx, gz] - minMapStep) / span);
                    float microRelH = PerlinNoise2D.Clamp01((origStepFloat[gx, gz] - minMapStep) / span);
                    float effH = relH * 0.80f + microRelH * 0.20f;

                    float mNoise = meanderNoise.SampleFbm01(gx, gz, meanderScale, 2, 0.45f, 2.0f);
                    float cost = 1.0f + mNoise * 1.25f;

                    // Superlinear valley attraction: valleys cost ~1.5-3, mid hills ~35, peaks ~110+
                    cost += effH * 9.5f + effH * effH * 36.0f + effH * effH * effH * 88.0f;

                    if (hydro.ForcedDry[gx, gz])
                        cost += 600f;

                    cellCost[idx] = cost;
                }
            }

            int total = w * d;
            var gScore = new float[total];
            var cameFrom = new int[total];
            var visitStamp = new int[total];
            var closedStamp = new int[total];
            var heap = new MinHeap(Math.Min(4096, total));
            int stamp = 0;

            bool bordersFlooded = AreBordersMostlyFlooded(hydro.IsWater, w, d);
            int minFloorStep = settings.EnableWaterLevel ? settings.WaterLevelStep : 0;

            if (settings.WaterPreset == AutoWaterPreset.Lakeland)
            {
                GenerateLakeland(
                    settings,
                    hydro,
                    origStepFloat,
                    macroStep,
                    cellCost,
                    minFloorStep,
                    bordersFlooded,
                    gScore,
                    cameFrom,
                    visitStamp,
                    closedStamp,
                    heap,
                    ref stamp,
                    w,
                    d);
                return;
            }

            if (settings.WaterPreset == AutoWaterPreset.GreatLake)
            {
                GenerateGreatBorderLake(
                    settings,
                    hydro,
                    origStepFloat,
                    macroStep,
                    cellCost,
                    minFloorStep,
                    gScore,
                    cameFrom,
                    visitStamp,
                    closedStamp,
                    heap,
                    ref stamp,
                    w,
                    d);
                return;
            }

            if (settings.WaterPreset == AutoWaterPreset.SeaCoast)
            {
                GenerateSeaCoastline(
                    settings,
                    hydro,
                    origStepFloat,
                    macroStep,
                    cellCost,
                    minFloorStep,
                    gScore,
                    cameFrom,
                    visitStamp,
                    closedStamp,
                    heap,
                    ref stamp,
                    w,
                    d);
                return;
            }

            // ThroughRiver & RiverAndTributaries
            List<GridPt> mainRiverPath;
            if (bordersFlooded)
            {
                mainRiverPath = RouteIslandEstuaryRiver(
                    settings,
                    hydro,
                    macroStep,
                    origStepFloat,
                    cellCost,
                    gScore,
                    cameFrom,
                    visitStamp,
                    closedStamp,
                    heap,
                    ref stamp,
                    w,
                    d);
            }
            else
            {
                mainRiverPath = RouteContinentalRiver(
                    settings,
                    macroStep,
                    origStepFloat,
                    cellCost,
                    gScore,
                    cameFrom,
                    visitStamp,
                    closedStamp,
                    heap,
                    ref stamp,
                    w,
                    d);
            }

            if (mainRiverPath == null || mainRiverPath.Count == 0)
                return;

            int[] mainRiverSteps = ComputeMonotonicChannelSteps(
                mainRiverPath,
                origStepFloat,
                macroStep,
                minFloorStep,
                maxTotalDrop: Math.Max(2, (int)Math.Round(settings.MaxElevationSteps * 0.25f)),
                carveDepth: 1.45f,
                forcedDownstreamStep: bordersFlooded ? minFloorStep : (int?)null);

            var riverStepLookup = new int[w, d];
            for (int gz = 0; gz < d; gz++)
                for (int gx = 0; gx < w; gx++)
                    riverStepLookup[gx, gz] = -1;

            StampChannelWithCrossWidth(
                hydro,
                mainRiverPath,
                mainRiverSteps,
                settings.RiverWidthCells,
                WaterBodyKind.River,
                riverStepLookup,
                settings.Seed,
                w,
                d);

            if (settings.WaterPreset == AutoWaterPreset.RiverAndTributaries)
            {
                GenerateTributaryStreams(
                    settings,
                    hydro,
                    mainRiverPath,
                    riverStepLookup,
                    origStepFloat,
                    macroStep,
                    cellCost,
                    minMapStep,
                    span,
                    minFloorStep,
                    gScore,
                    cameFrom,
                    visitStamp,
                    closedStamp,
                    heap,
                    ref stamp,
                    w,
                    d);
            }
        }

        private static List<GridPt> RouteContinentalRiver(
            TerrainGenSettings settings,
            float[,] macroStep,
            float[,] origStepFloat,
            float[] cellCost,
            float[] gScore,
            int[] cameFrom,
            int[] visitStamp,
            int[] closedStamp,
            MinHeap heap,
            ref int stamp,
            int w,
            int d)
        {
            // Candidate 1: Vertical (North <-> South)
            GridPt northValley = PickLowestBorderSaddle(BorderSide.North, macroStep, settings.Seed, 17, w, d);
            GridPt southValley = PickLowestBorderSaddle(BorderSide.South, macroStep, settings.Seed, 31, w, d);
            bool northHigher = macroStep[northValley.X, northValley.Z] >= macroStep[southValley.X, southValley.Z];
            GridPt vStart = northHigher ? northValley : southValley;
            GridPt vEnd = northHigher ? southValley : northValley;

            // Candidate 2: Horizontal (West <-> East)
            GridPt westValley = PickLowestBorderSaddle(BorderSide.West, macroStep, settings.Seed, 43, w, d);
            GridPt eastValley = PickLowestBorderSaddle(BorderSide.East, macroStep, settings.Seed, 59, w, d);
            bool westHigher = macroStep[westValley.X, westValley.Z] >= macroStep[eastValley.X, eastValley.Z];
            GridPt hStart = westHigher ? westValley : eastValley;
            GridPt hEnd = westHigher ? eastValley : westValley;

            if (settings.RiverDirection == RiverFlowDirection.TopToBottom)
            {
                return FindLowestValleyPath(
                    vStart, vEnd, origStepFloat, cellCost, w, d,
                    gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, out _);
            }

            if (settings.RiverDirection == RiverFlowDirection.Horizontal)
            {
                return FindLowestValleyPath(
                    hStart, hEnd, origStepFloat, cellCost, w, d,
                    gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, out _);
            }

            // AutoByRelief: evaluate both N-S and W-E valley routes and choose the one that naturally avoids hills best
            List<GridPt> vPath = FindLowestValleyPath(
                vStart, vEnd, origStepFloat, cellCost, w, d,
                gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, out float vTotalCost);

            List<GridPt> hPath = FindLowestValleyPath(
                hStart, hEnd, origStepFloat, cellCost, w, d,
                gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, out float hTotalCost);

            float vNormCost = vTotalCost / Math.Max(1f, d);
            float hNormCost = hTotalCost / Math.Max(1f, w);

            // Mild deterministic seed jitter (+/- 7%) so equally open plains alternate between N-S and W-E across seeds
            float seedJitter = 0.93f + PerlinNoise2D.Hash01(settings.Seed, 7, 13, 91) * 0.14f;
            return (vNormCost * seedJitter <= hNormCost) ? vPath : hPath;
        }

        private static List<GridPt> RouteIslandEstuaryRiver(
            TerrainGenSettings settings,
            HydrologyResult hydro,
            float[,] macroStep,
            float[,] origStepFloat,
            float[] cellCost,
            float[] gScore,
            int[] cameFrom,
            int[] visitStamp,
            int[] closedStamp,
            MinHeap heap,
            ref int stamp,
            int w,
            int d)
        {
            // Find an interior upland valley hollow on the island
            int x0 = Math.Clamp((int)(w * 0.34f), 1, w - 2);
            int x1 = Math.Clamp((int)(w * 0.66f), x0, w - 2);
            int z0 = Math.Clamp((int)(d * 0.34f), 1, d - 2);
            int z1 = Math.Clamp((int)(d * 0.66f), z0, d - 2);

            GridPt spring = new GridPt(w / 2, d / 2);
            float bestSpringScore = float.MaxValue;
            float targetStep = settings.WaterLevelStep + Math.Max(1.5f, settings.MaxElevationSteps * 0.28f);

            for (int gz = z0; gz <= z1; gz++)
            {
                for (int gx = x0; gx <= x1; gx++)
                {
                    if (hydro.IsWater[gx, gz] || hydro.ForcedDry[gx, gz])
                        continue;
                    float diff = Math.Abs(macroStep[gx, gz] - targetStep);
                    float score = diff + PerlinNoise2D.Hash01(settings.Seed, gx, gz, 103) * 0.5f;
                    if (score < bestSpringScore)
                    {
                        bestSpringScore = score;
                        spring = new GridPt(gx, gz);
                    }
                }
            }

            // Pick coastal water target matching requested RiverDirection
            BorderSide preferredSide;
            if (settings.RiverDirection == RiverFlowDirection.TopToBottom)
                preferredSide = (settings.Seed & 1) == 0 ? BorderSide.South : BorderSide.North;
            else if (settings.RiverDirection == RiverFlowDirection.Horizontal)
                preferredSide = (settings.Seed & 1) == 0 ? BorderSide.East : BorderSide.West;
            else
                preferredSide = (BorderSide)((Math.Abs(settings.Seed) >> 2) & 3);

            GridPt mouth = PickLowestBorderSaddle(preferredSide, macroStep, settings.Seed, 127, w, d);
            List<GridPt> full = FindLowestValleyPath(
                spring, mouth, origStepFloat, cellCost, w, d,
                gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, out _);

            // Trim once the river enters coastal ocean water by 2 cells so we don't overwrite deep ocean kind unnecessarily
            var trimmed = new List<GridPt>(full.Count);
            int oceanEntered = 0;
            for (int i = 0; i < full.Count; i++)
            {
                var pt = full[i];
                trimmed.Add(pt);
                if (hydro.IsWater[pt.X, pt.Z] && hydro.WaterKind[pt.X, pt.Z] == WaterBodyKind.Natural)
                {
                    oceanEntered++;
                    if (oceanEntered >= 2)
                        break;
                }
            }

            return trimmed;
        }

        private static void GenerateTributaryStreams(
            TerrainGenSettings settings,
            HydrologyResult hydro,
            List<GridPt> mainRiverPath,
            int[,] riverStepLookup,
            float[,] origStepFloat,
            float[,] macroStep,
            float[] cellCost,
            float minMapStep,
            float span,
            int minFloorStep,
            float[] gScore,
            int[] cameFrom,
            int[] visitStamp,
            int[] closedStamp,
            MinHeap heap,
            ref int stamp,
            int w,
            int d)
        {
            int minDim = Math.Min(w, d);
            int desiredTributaries = minDim < 44 ? 1 : (minDim < 92 ? 2 : 3);
            if (mainRiverPath.Count < 8)
                return;

            // Compute rough Manhattan distance to main river so springs spawn well away from the main channel
            var distToRiver = new int[w, d];
            var q = new Queue<GridPt>(mainRiverPath.Count * 2);
            for (int gz = 0; gz < d; gz++)
                for (int gx = 0; gx < w; gx++)
                    distToRiver[gx, gz] = -1;

            for (int i = 0; i < mainRiverPath.Count; i++)
            {
                var p = mainRiverPath[i];
                if (distToRiver[p.X, p.Z] == -1)
                {
                    distToRiver[p.X, p.Z] = 0;
                    q.Enqueue(p);
                }
            }

            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                int nextD = distToRiver[cur.X, cur.Z] + 1;
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = cur.X + OrthoDx[dir];
                    int nz = cur.Z + OrthoDz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d) continue;
                    if (distToRiver[nx, nz] != -1) continue;
                    distToRiver[nx, nz] = nextD;
                    q.Enqueue(new GridPt(nx, nz));
                }
            }

            GridPt rStart = mainRiverPath[0];
            GridPt rEnd = mainRiverPath[mainRiverPath.Count - 1];
            float rdx = rEnd.X - rStart.X;
            float rdz = rEnd.Z - rStart.Z;

            int minSpringDist = Math.Max(5, (int)Math.Round(minDim * 0.20f));
            int maxSpringDist = Math.Max(minSpringDist + 4, (int)Math.Round(minDim * 0.52f));
            int margin = Math.Max(2, minDim / 12);
            int stride = Math.Max(1, minDim / 32);

            var placedSprings = new List<GridPt>(desiredTributaries);

            for (int tIdx = 0; tIdx < desiredTributaries; tIdx++)
            {
                // Alternate sides of the main river vector via cross product sign
                int wantedSideSign = (tIdx % 2 == 0) ? 1 : -1;
                if ((settings.Seed & 2) != 0)
                    wantedSideSign = -wantedSideSign;

                float bestScore = float.MaxValue;
                bool foundSpring = false;
                GridPt chosenSpring = default;

                for (int gz = margin; gz < d - margin; gz += stride)
                {
                    for (int gx = margin; gx < w - margin; gx += stride)
                    {
                        if (hydro.IsWater[gx, gz] || hydro.ForcedDry[gx, gz])
                            continue;

                        int dr = distToRiver[gx, gz];
                        if (dr < minSpringDist || dr > maxSpringDist)
                            continue;

                        bool tooCloseToOther = false;
                        for (int s = 0; s < placedSprings.Count; s++)
                        {
                            int sdx = gx - placedSprings[s].X;
                            int sdz = gz - placedSprings[s].Z;
                            if (sdx * sdx + sdz * sdz < (minDim * 0.28f) * (minDim * 0.28f))
                            {
                                tooCloseToOther = true;
                                break;
                            }
                        }
                        if (tooCloseToOther)
                            continue;

                        float cross = rdx * (gz - rStart.Z) - rdz * (gx - rStart.X);
                        int sideSign = cross >= 0f ? 1 : -1;
                        float sidePenalty = (tIdx < 2 && sideSign != wantedSideSign) ? 4.5f : 0f;

                        float relH = PerlinNoise2D.Clamp01((macroStep[gx, gz] - minMapStep) / span);
                        // Prefer gentle upland hollows (relH ~ 0.35..0.58), never extreme mountain peaks
                        float elevScore = Math.Abs(relH - 0.44f) * 6.0f + (relH > 0.72f ? (relH - 0.72f) * 25f : 0f);
                        float score = elevScore + sidePenalty + PerlinNoise2D.Hash01(settings.Seed, gx, gz, 211 + tIdx * 37) * 1.4f;

                        if (score < bestScore)
                        {
                            bestScore = score;
                            chosenSpring = new GridPt(gx, gz);
                            foundSpring = true;
                        }
                    }
                }

                if (!foundSpring)
                    continue;

                placedSprings.Add(chosenSpring);

                // Pick a natural downstream confluence point on the middle-to-lower reach of the main river
                int cMin = Math.Clamp((int)(mainRiverPath.Count * 0.25f), 0, mainRiverPath.Count - 1);
                int cMax = Math.Clamp((int)(mainRiverPath.Count * 0.85f), cMin, mainRiverPath.Count - 1);
                GridPt bestConf = mainRiverPath[(cMin + cMax) / 2];
                float bestConfScore = float.MaxValue;

                for (int i = cMin; i <= cMax; i += Math.Max(1, (cMax - cMin) / 16))
                {
                    GridPt cand = mainRiverPath[i];
                    float dx = cand.X - chosenSpring.X;
                    float dz = cand.Z - chosenSpring.Z;
                    float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                    // Slight downstream bias so tributary joins at a natural flow angle
                    float downstreamBias = (1f - (i / (float)Math.Max(1, mainRiverPath.Count - 1))) * (minDim * 0.18f);
                    float cScore = dist + downstreamBias;
                    if (cScore < bestConfScore)
                    {
                        bestConfScore = cScore;
                        bestConf = cand;
                    }
                }

                List<GridPt> tribFull = FindLowestValleyPath(
                    chosenSpring, bestConf, origStepFloat, cellCost, w, d,
                    gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, out _);

                if (tribFull == null || tribFull.Count < 3)
                    continue;

                // Stop right as the tributary enters the main river channel
                var tribTrimmed = new List<GridPt>(tribFull.Count);
                int confluenceStep = minFloorStep;
                for (int i = 0; i < tribFull.Count; i++)
                {
                    var pt = tribFull[i];
                    tribTrimmed.Add(pt);
                    if (riverStepLookup[pt.X, pt.Z] >= 0)
                    {
                        confluenceStep = riverStepLookup[pt.X, pt.Z];
                        break;
                    }
                    if (hydro.IsWater[pt.X, pt.Z])
                    {
                        confluenceStep = Math.Max(0, (int)Math.Round(hydro.StepFloat[pt.X, pt.Z]));
                        break;
                    }
                }

                int[] streamSteps = ComputeMonotonicChannelSteps(
                    tribTrimmed,
                    origStepFloat,
                    macroStep,
                    confluenceStep,
                    maxTotalDrop: 3,
                    carveDepth: 0.95f,
                    forcedDownstreamStep: confluenceStep);

                StampChannelWithCrossWidth(
                    hydro,
                    tribTrimmed,
                    streamSteps,
                    widthCells: 1,
                    kind: WaterBodyKind.Stream,
                    stepLookupOut: null,
                    seed: settings.Seed ^ (0x51F + tIdx * 97),
                    w: w,
                    d: d);
            }
        }

        private static void GenerateLakeland(
            TerrainGenSettings settings,
            HydrologyResult hydro,
            float[,] origStepFloat,
            float[,] macroStep,
            float[] cellCost,
            int minFloorStep,
            bool bordersFlooded,
            float[] gScore,
            int[] cameFrom,
            int[] visitStamp,
            int[] closedStamp,
            MinHeap heap,
            ref int stamp,
            int w,
            int d)
        {
            int minDim = Math.Min(w, d);
            int desiredLakes = minDim < 36 ? 1 : (minDim < 76 ? 2 : 3);
            float minBaseRadius = Math.Min(3.0f, Math.Max(1.2f, minDim * 0.35f));
            float baseRadius = PerlinNoise2D.Clamp(minDim * 0.135f, minBaseRadius, 11.5f);

            int minMarginX = w <= 5 ? 1 : 2;
            int minMarginZ = d <= 5 ? 1 : 2;
            int maxMarginX = Math.Max(minMarginX, (w - 1) / 3);
            int maxMarginZ = Math.Max(minMarginZ, (d - 1) / 3);
            int marginX = Math.Clamp((int)Math.Ceiling(baseRadius + 3f), minMarginX, maxMarginX);
            int marginZ = Math.Clamp((int)Math.Ceiling(baseRadius + 3f), minMarginZ, maxMarginZ);
            float minLakeSeparation = minDim * 0.36f;
            int searchStride = Math.Max(1, minDim / 36);

            var lakeShapeNoise = new PerlinNoise2D(settings.Seed ^ 0x6C1E49B3);
            var lakes = new List<LakeBasin>(desiredLakes);
            var rawMask = new bool[w, d];
            var cleanMask = new bool[w, d];

            for (int k = 0; k < desiredLakes; k++)
            {
                float bestScore = float.MaxValue;
                int bestCx = -1;
                int bestCz = -1;

                for (int gz = marginZ; gz < d - marginZ; gz += searchStride)
                {
                    for (int gx = marginX; gx < w - marginX; gx += searchStride)
                    {
                        if (hydro.IsWater[gx, gz] || hydro.ForcedDry[gx, gz])
                            continue;

                        bool tooClose = false;
                        for (int j = 0; j < lakes.Count; j++)
                        {
                            float dx = gx - lakes[j].CenterX;
                            float dz = gz - lakes[j].CenterZ;
                            if (dx * dx + dz * dz < minLakeSeparation * minLakeSeparation)
                            {
                                tooClose = true;
                                break;
                            }
                        }
                        if (tooClose)
                            continue;

                        float score = macroStep[gx, gz] + PerlinNoise2D.Hash01(settings.Seed, gx, gz, 313 + k * 41) * 0.45f;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestCx = gx;
                            bestCz = gz;
                        }
                    }
                }

                if (bestCx < 0)
                    break;

                float radiusScale = k == 0 ? 1.08f : (k == 1 ? 0.86f : 0.74f);
                float minR = Math.Min(2.6f, Math.Max(1.1f, minDim * 0.32f));
                float r = Math.Max(minR, baseRadius * radiusScale);
                int boundR = (int)Math.Ceiling(r * 1.65f);

                int lx0 = Math.Max(1, bestCx - boundR);
                int lx1 = Math.Min(w - 2, bestCx + boundR);
                int lz0 = Math.Max(1, bestCz - boundR);
                int lz1 = Math.Min(d - 2, bestCz + boundR);

                float centerMacro = macroStep[bestCx, bestCz];
                float maxBasinRim = centerMacro + Math.Max(2.0f, settings.MaxElevationSteps * 0.25f);

                var candidateHeights = new List<float>(128);

                for (int gz = lz0; gz <= lz1; gz++)
                {
                    for (int gx = lx0; gx <= lx1; gx++)
                    {
                        rawMask[gx, gz] = false;
                        cleanMask[gx, gz] = false;
                        if (hydro.ForcedDry[gx, gz])
                            continue;

                        float dx = gx - bestCx;
                        float dz = gz - bestCz;
                        float dist = (float)Math.Sqrt(dx * dx + dz * dz);

                        float warp = (lakeShapeNoise.SampleWarpedFbm01(gx + k * 53f, gz + k * 29f, Math.Max(5f, r * 1.35f), 2, 0.5f, 2.0f, 0.45f) - 0.5f) * 0.72f;
                        float effR = r * (1.0f + warp);

                        // Organic contour + hill avoidance so lakes form natural coves around hills instead of slicing peaks
                        if (dist <= effR && macroStep[gx, gz] <= maxBasinRim)
                        {
                            rawMask[gx, gz] = true;
                            candidateHeights.Add(origStepFloat[gx, gz]);
                        }
                    }
                }

                int minLakeCells = Math.Min(4, Math.Max(2, minDim - 1));
                if (candidateHeights.Count < minLakeCells)
                {
                    ClearMaskBox(rawMask, lx0, lx1, lz0, lz1);
                    continue;
                }

                // Keep only the main 4-connected component containing (bestCx, bestCz) and fill 1-cell interior holes
                ExtractConnectedLakeAndFillPinholeInto(rawMask, cleanMask, bestCx, bestCz, lx0, lx1, lz0, lz1, hydro.ForcedDry, w, d);
                candidateHeights.Sort();
                float lowP20 = candidateHeights[Math.Clamp((int)(candidateHeights.Count * 0.18f), 0, candidateHeights.Count - 1)];
                int lakeStep = Math.Max(minFloorStep, (int)Math.Round(lowP20 - 0.85f));

                var basin = new LakeBasin
                {
                    CenterX = bestCx,
                    CenterZ = bestCz,
                    LakeStep = lakeStep
                };

                for (int gz = lz0; gz <= lz1; gz++)
                {
                    for (int gx = lx0; gx <= lx1; gx++)
                    {
                        if (!cleanMask[gx, gz])
                            continue;

                        basin.Cells.Add(new GridPt(gx, gz));
                        hydro.IsWater[gx, gz] = true;
                        hydro.WaterKind[gx, gz] = WaterBodyKind.Lake;
                        hydro.StepFloat[gx, gz] = lakeStep;
                        if (lakeStep > hydro.MaxWaterStep)
                            hydro.MaxWaterStep = lakeStep;
                    }
                }

                for (int i = 0; i < basin.Cells.Count; i++)
                {
                    var p = basin.Cells[i];
                    for (int dir = 0; dir < 4; dir++)
                    {
                        int nx = p.X + OrthoDx[dir];
                        int nz = p.Z + OrthoDz[dir];
                        if ((uint)nx < (uint)w && (uint)nz < (uint)d && !cleanMask[nx, nz])
                        {
                            basin.RimCells.Add(p);
                            break;
                        }
                    }
                }

                ClearMaskBox(rawMask, lx0, lx1, lz0, lz1);
                ClearMaskBox(cleanMask, lx0, lx1, lz0, lz1);

                if (basin.Cells.Count > 0)
                    lakes.Add(basin);
            }

            if (lakes.Count == 0)
                return;

            // Choose overall map border outflow target first so multi-lake chains order cleanly from inland -> exit
            int avgLx = 0, avgLz = 0;
            for (int i = 0; i < lakes.Count; i++)
            {
                avgLx += lakes[i].CenterX;
                avgLz += lakes[i].CenterZ;
            }
            avgLx /= lakes.Count;
            avgLz /= lakes.Count;

            PickLowestOverallBorderSaddle(settings, macroStep, avgLx, avgLz, w, d, out GridPt borderExit);

            // Sort lakes from upstream (higher step / farther from borderExit) to downstream (lower step / closer to borderExit)
            lakes.Sort((a, b) =>
            {
                int stepCmp = b.LakeStep.CompareTo(a.LakeStep);
                if (Math.Abs(a.LakeStep - b.LakeStep) >= 2 && stepCmp != 0)
                    return stepCmp;

                float distA = Heuristic(a.CenterX, a.CenterZ, borderExit.X, borderExit.Z);
                float distB = Heuristic(b.CenterX, b.CenterZ, borderExit.X, borderExit.Z);
                int distCmp = distB.CompareTo(distA);
                return distCmp != 0 ? distCmp : stepCmp;
            });

            // Enforce non-increasing LakeStep along the sorted chain so connectors never flow uphill
            for (int i = 1; i < lakes.Count; i++)
            {
                if (lakes[i].LakeStep > lakes[i - 1].LakeStep)
                {
                    lakes[i].LakeStep = lakes[i - 1].LakeStep;
                    for (int c = 0; c < lakes[i].Cells.Count; c++)
                    {
                        var pt = lakes[i].Cells[c];
                        hydro.StepFloat[pt.X, pt.Z] = lakes[i].LakeStep;
                    }
                }
            }

            for (int i = 0; i + 1 < lakes.Count; i++)
            {
                LakeBasin upper = lakes[i];
                LakeBasin lower = lakes[i + 1];
                PickClosestRimPair(upper, lower, out GridPt rimA, out GridPt rimB);

                List<GridPt> linkPath = FindLowestValleyPath(
                    rimA, rimB, origStepFloat, cellCost, w, d,
                    gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, out _);

                int linkWidth = Math.Max(1, settings.RiverWidthCells - 1);
                WaterBodyKind linkKind = linkWidth >= 2 ? WaterBodyKind.River : WaterBodyKind.Stream;
                int[] linkSteps = ComputeLakeToTargetSteps(linkPath, upper.LakeStep, lower.LakeStep);

                StampLakeConnector(hydro, linkPath, linkSteps, linkWidth, linkKind, settings.Seed ^ (0x771 + i * 53), w, d);
            }

            // Drain downstream-most lake out to borderExit via a natural valley river
            LakeBasin lowestLake = lakes[lakes.Count - 1];
            GridPt startRim = PickRimClosestTo(lowestLake, borderExit);
            List<GridPt> outflowPath = FindLowestValleyPath(
                startRim, borderExit, origStepFloat, cellCost, w, d,
                gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, out _);

            int exitStep = bordersFlooded
                ? minFloorStep
                : Math.Max(minFloorStep, Math.Min(lowestLake.LakeStep, (int)Math.Round(macroStep[borderExit.X, borderExit.Z] - 1.2f)));

            int[] outflowSteps = ComputeLakeToTargetSteps(outflowPath, lowestLake.LakeStep, exitStep);
            StampLakeConnector(hydro, outflowPath, outflowSteps, settings.RiverWidthCells, WaterBodyKind.River, settings.Seed ^ 0x9B3, w, d);
        }

        private static BorderSide PickBestWaterEdgeSide(
            TerrainGenSettings settings,
            float[,] macroStep,
            int w,
            int d)
        {
            BorderSide[] candidates;
            if (settings.RiverDirection == RiverFlowDirection.TopToBottom)
                candidates = new[] { BorderSide.South, BorderSide.North };
            else if (settings.RiverDirection == RiverFlowDirection.Horizontal)
                candidates = new[] { BorderSide.East, BorderSide.West };
            else
                candidates = new[] { BorderSide.South, BorderSide.East, BorderSide.North, BorderSide.West };

            BorderSide bestSide = candidates[0];
            float bestScore = float.MaxValue;

            for (int i = 0; i < candidates.Length; i++)
            {
                BorderSide side = candidates[i];
                bool vertical = side == BorderSide.West || side == BorderSide.East;
                int span = vertical ? d : w;
                float sum = 0f;
                int count = 0;

                for (int k = 0; k < span; k++)
                {
                    int gx = side == BorderSide.West ? 1 : (side == BorderSide.East ? Math.Max(0, w - 2) : k);
                    int gz = side == BorderSide.South ? 1 : (side == BorderSide.North ? Math.Max(0, d - 2) : k);
                    sum += macroStep[gx, gz];
                    count++;
                }

                float avg = count > 0 ? (sum / count) : 0f;
                float jitter = PerlinNoise2D.Hash01(settings.Seed, (int)side * 19 + 3, w, 613) * 0.85f;
                float score = avg + jitter;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestSide = side;
                }
            }

            return bestSide;
        }

        private static void ComputeEdgeCoordinates(
            BorderSide edgeSide,
            int gx,
            int gz,
            int w,
            int d,
            out float inland01,
            out float along01)
        {
            float nx = w > 1 ? gx / (float)(w - 1) : 0.5f;
            float nz = d > 1 ? gz / (float)(d - 1) : 0.5f;

            switch (edgeSide)
            {
                case BorderSide.South:
                    inland01 = nz;
                    along01 = nx;
                    break;
                case BorderSide.North:
                    inland01 = 1f - nz;
                    along01 = nx;
                    break;
                case BorderSide.West:
                    inland01 = nx;
                    along01 = nz;
                    break;
                case BorderSide.East:
                default:
                    inland01 = 1f - nx;
                    along01 = nz;
                    break;
            }
        }

        /// <summary>
        /// Generates a vast Great Lake ALWAYS anchored along one edge of the map, with wide sandy/pebble beaches,
        /// organic bays & headlands, and 1-2 inflowing rivers/streams descending from the inland hills.
        /// </summary>
        private static void GenerateGreatBorderLake(
            TerrainGenSettings settings,
            HydrologyResult hydro,
            float[,] origStepFloat,
            float[,] macroStep,
            float[] cellCost,
            int minFloorStep,
            float[] gScore,
            int[] cameFrom,
            int[] visitStamp,
            int[] closedStamp,
            MinHeap heap,
            ref int stamp,
            int w,
            int d)
        {
            BorderSide lakeSide = PickBestWaterEdgeSide(settings, macroStep, w, d);
            var bayNoise = new PerlinNoise2D(settings.Seed ^ 0x52A91E47);
            var detailNoise = new PerlinNoise2D(settings.Seed ^ 0x1D8C472B);

            int inlandSpan = (lakeSide == BorderSide.South || lakeSide == BorderSide.North) ? d : w;
            int alongSpan = (lakeSide == BorderSide.South || lakeSide == BorderSide.North) ? w : d;
            float warpScale = 24f; // Isotropic cell scale -> cropping/extending board never stretches bays!
            float maxDepthForSpan = Math.Max(1.2f, (inlandSpan - 1) * 0.42f);
            float minDepthForSpan = Math.Min(6f, Math.Max(1.0f, (inlandSpan - 1) * 0.20f));
            float targetLakeDepthCells = PerlinNoise2D.Clamp(inlandSpan * 0.26f, minDepthForSpan, Math.Min(40f, maxDepthForSpan));
            float shelfWidthCells = PerlinNoise2D.Clamp(inlandSpan * 0.22f, Math.Min(8f, Math.Max(1.5f, inlandSpan * 0.22f)), 34f);
            float bayCenterAlong = 0.38f + PerlinNoise2D.Hash01(settings.Seed, 17, 29, 701) * 0.24f; // 0.38..0.62

            // Sample border elevation to pick a low, natural basin level for the Great Lake
            var borderSamples = new List<float>(alongSpan * 3);
            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    ComputeEdgeCoordinates(lakeSide, gx, gz, w, d, out float inland01, out float along01);
                    float inlandCells = inland01 * Math.Max(1, inlandSpan - 1);
                    if (inlandCells <= targetLakeDepthCells * 0.9f && Math.Abs(along01 - bayCenterAlong) <= 0.42f)
                        borderSamples.Add(origStepFloat[gx, gz]);
                }
            }
            borderSamples.Sort();
            float lowRef = borderSamples.Count > 0
                ? borderSamples[Math.Clamp((int)(borderSamples.Count * 0.16f), 0, borderSamples.Count - 1)]
                : minFloorStep;
            int lakeStep = Math.Max(minFloorStep, Math.Min(Math.Max(minFloorStep + 1, settings.MaxElevationSteps / 4), (int)Math.Round(lowRef * 0.65f)));

            var rawMask = new bool[w, d];
            int seedX = w / 2, seedZ = d / 2;
            float bestSeedDist = float.MaxValue;

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (hydro.ForcedDry[gx, gz])
                        continue;

                    ComputeEdgeCoordinates(lakeSide, gx, gz, w, d, out float inland01, out float along01);
                    float inlandCells = inland01 * Math.Max(1, inlandSpan - 1);

                    // Broad arcuate bay spanning 88%..100% of the map border in isotropic cell depth
                    float alongDist = Math.Abs(along01 - bayCenterAlong) / 0.58f;
                    float bayArch = Math.Max(0.45f, 1f - alongDist * alongDist * 0.45f);

                    float macroWave = (bayNoise.SampleWarpedFbm01(gx, gz, warpScale, 3, 0.5f, 2.0f, 0.45f) - 0.5f) * (targetLakeDepthCells * 0.52f);
                    float coveWave = (detailNoise.SampleFbm01(gx + 31f, gz + 17f, 10f, 2, 0.5f, 2.0f) - 0.5f) * (targetLakeDepthCells * 0.22f);
                    float minReach = Math.Min(3.5f, Math.Max(0.8f, targetLakeDepthCells * 0.65f));
                    float maxReach = Math.Max(minReach, (inlandSpan - 1) * 0.52f);
                    float reachCells = PerlinNoise2D.Clamp((targetLakeDepthCells + macroWave + coveWave) * bayArch, minReach, maxReach);

                    // Gently grade coastal basin shelf down toward lakeStep in isotropic cell distance
                    float shelfEndCells = reachCells + shelfWidthCells;
                    if (inlandCells < shelfEndCells)
                    {
                        float t = PerlinNoise2D.Clamp01((inlandCells - reachCells * 0.85f) / Math.Max(4f, shelfEndCells - reachCells * 0.85f));
                        float smoothT = t * t * (3f - 2f * t);
                        float lowered = lakeStep + (hydro.StepFloat[gx, gz] - lakeStep) * smoothT;
                        hydro.StepFloat[gx, gz] = Math.Min(hydro.StepFloat[gx, gz], lowered);
                        origStepFloat[gx, gz] = hydro.StepFloat[gx, gz];
                        macroStep[gx, gz] = Math.Min(macroStep[gx, gz], lakeStep + (macroStep[gx, gz] - lakeStep) * smoothT);
                    }

                    // High rocky headlands resist flooding slightly to form scenic peninsulas
                    float relHigh = settings.MaxElevationSteps > 0
                        ? PerlinNoise2D.Clamp01((macroStep[gx, gz] - lakeStep) / Math.Max(2f, settings.MaxElevationSteps * 0.65f))
                        : 0f;
                    float minEffReach = Math.Min(2.5f, minReach * 0.8f);
                    float effectiveReachCells = Math.Max(minEffReach, reachCells - relHigh * (targetLakeDepthCells * 0.20f));

                    if (inlandCells <= effectiveReachCells)
                    {
                        rawMask[gx, gz] = true;
                        float dEdge = inlandCells + Math.Abs(along01 - bayCenterAlong) * 6f;
                        if (dEdge < bestSeedDist)
                        {
                            bestSeedDist = dEdge;
                            seedX = gx;
                            seedZ = gz;
                        }
                    }
                }
            }

            var cleanMask = ExtractConnectedLakeAndFillPinhole(rawMask, seedX, seedZ, 0, w - 1, 0, d - 1, hydro.ForcedDry, w, d);
            var basin = new LakeBasin { CenterX = seedX, CenterZ = seedZ, LakeStep = lakeStep };

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (!cleanMask[gx, gz])
                        continue;
                    basin.Cells.Add(new GridPt(gx, gz));
                    hydro.IsWater[gx, gz] = true;
                    hydro.WaterKind[gx, gz] = WaterBodyKind.Lake;
                    hydro.StepFloat[gx, gz] = lakeStep;
                    if (lakeStep > hydro.MaxWaterStep)
                        hydro.MaxWaterStep = lakeStep;
                }
            }

            for (int i = 0; i < basin.Cells.Count; i++)
            {
                var p = basin.Cells[i];
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = p.X + OrthoDx[dir];
                    int nz = p.Z + OrthoDz[dir];
                    if ((uint)nx < (uint)w && (uint)nz < (uint)d && !cleanMask[nx, nz])
                    {
                        basin.RimCells.Add(p);
                        break;
                    }
                }
            }

            // Route 1 main river (and 1 tributary stream on medium/large maps) from the opposite upland border into the Great Lake!
            RouteInflowRiversToCoastalBody(
                settings,
                hydro,
                basin,
                lakeSide,
                lakeStep,
                origStepFloat,
                macroStep,
                cellCost,
                gScore,
                cameFrom,
                visitStamp,
                closedStamp,
                heap,
                ref stamp,
                w,
                d);
        }

        /// <summary>
        /// Generates a sweeping Sea Coastline ALWAYS spanning an entire edge of the map:
        /// - Shapes a continental coastal plain sloping down from inland hills to wide sandy bays & rocky headlands.
        /// - Marks sea cells with WaterBodyKind.Sea (enabling wide multi-zone surf/beach/dune tiles & marine decor).
        /// - Routes an inland river + estuary delta flowing out into a coastal bay.
        /// </summary>
        private static void GenerateSeaCoastline(
            TerrainGenSettings settings,
            HydrologyResult hydro,
            float[,] origStepFloat,
            float[,] macroStep,
            float[] cellCost,
            int minFloorStep,
            float[] gScore,
            int[] cameFrom,
            int[] visitStamp,
            int[] closedStamp,
            MinHeap heap,
            ref int stamp,
            int w,
            int d)
        {
            BorderSide seaSide = PickBestWaterEdgeSide(settings, macroStep, w, d);
            var coastMacroNoise = new PerlinNoise2D(settings.Seed ^ 0x7B3E19A5);
            var coastDetailNoise = new PerlinNoise2D(settings.Seed ^ 0x2F64D813);

            int inlandSpan = (seaSide == BorderSide.South || seaSide == BorderSide.North) ? d : w;
            int alongSpan = (seaSide == BorderSide.South || seaSide == BorderSide.North) ? w : d;

            // Isotropic world-cell scales so narrowing or lengthening a board crops/extends the coast instead of stretching it!
            const float macroScale = 30f;
            const float detailScale = 11f;
            float maxSeaDepthForSpan = Math.Max(1.3f, (inlandSpan - 1) * 0.44f);
            float minSeaDepthForSpan = Math.Min(6f, Math.Max(1.0f, (inlandSpan - 1) * 0.22f));
            float baseSeaDepthCells = PerlinNoise2D.Clamp(inlandSpan * 0.28f, minSeaDepthForSpan, Math.Min(44f, maxSeaDepthForSpan));
            float coastalBeltCells = PerlinNoise2D.Clamp(inlandSpan * 0.28f, Math.Min(10f, Math.Max(1.5f, inlandSpan * 0.28f)), 42f);

            int seaStep = settings.EnableWaterLevel
                ? settings.WaterLevelStep
                : Math.Max(minFloorStep, Math.Min(2, settings.MaxElevationSteps / 6));

            var rawSea = new bool[w, d];
            int seedX = 0, seedZ = 0;
            bool hasSeed = false;

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (hydro.ForcedDry[gx, gz])
                        continue;

                    ComputeEdgeCoordinates(seaSide, gx, gz, w, d, out float inland01, out float along01);
                    float inlandCells = inland01 * Math.Max(1, inlandSpan - 1);
                    float alongCells = along01 * Math.Max(1, alongSpan - 1);

                    // Sweeping bays & capes in isotropic cell units spanning 100% of the map border
                    float capeWave = (coastMacroNoise.SampleWarpedFbm01(gx, gz, macroScale, 3, 0.5f, 2.0f, 0.50f) - 0.5f) * (baseSeaDepthCells * 0.55f);
                    float coveWave = (coastDetailNoise.SampleFbm01(gx + 47f, gz + 83f, detailScale, 2, 0.5f, 2.0f) - 0.5f) * (baseSeaDepthCells * 0.20f);
                    float harmonic = (float)Math.Sin((alongCells / 44.0) * Math.PI * 2.0 + (settings.Seed & 7) * 0.7) * (baseSeaDepthCells * 0.14f);

                    float maxCoast = Math.Min((inlandSpan - 1) * 0.52f, baseSeaDepthCells * 1.48f);
                    float minCoast = Math.Min(maxCoast, Math.Max(Math.Min(4f, minSeaDepthForSpan * 0.75f), baseSeaDepthCells * 0.52f));
                    float baseCoastCells = PerlinNoise2D.Clamp(
                        baseSeaDepthCells + capeWave + coveWave + harmonic,
                        minCoast,
                        maxCoast);

                    // Prominent inland mountain ridges jut seaward slightly as dramatic rocky headlands
                    float ridgeRel = settings.MaxElevationSteps > 0
                        ? PerlinNoise2D.Clamp01(macroStep[gx, gz] / Math.Max(1f, settings.MaxElevationSteps))
                        : 0f;
                    float headlandPushCells = ridgeRel > 0.68f ? (ridgeRel - 0.68f) * (baseSeaDepthCells * 0.45f) : 0f;
                    float minCoastLine = Math.Min(3.5f, minCoast);
                    float coastLineCells = Math.Max(minCoastLine, baseCoastCells - headlandPushCells);

                    // Continental coastal plain envelope: smoothly grades terrain over a wide coastal belt down to sea level
                    float beltEndCells = coastLineCells + coastalBeltCells;
                    if (inlandCells < beltEndCells)
                    {
                        float u = PerlinNoise2D.Clamp01((inlandCells - coastLineCells) / Math.Max(5f, beltEndCells - coastLineCells));
                        float plainCurve = u * u * (0.55f + 0.45f * u);
                        if (ridgeRel > 0.75f && u > 0.12f)
                            plainCurve = Math.Min(1f, plainCurve * 1.35f);

                        float shaped = seaStep + (hydro.StepFloat[gx, gz] - seaStep) * plainCurve;
                        hydro.StepFloat[gx, gz] = Math.Min(hydro.StepFloat[gx, gz], shaped);
                        origStepFloat[gx, gz] = hydro.StepFloat[gx, gz];
                        macroStep[gx, gz] = Math.Min(macroStep[gx, gz], seaStep + (macroStep[gx, gz] - seaStep) * plainCurve);
                    }

                    if (inlandCells <= coastLineCells)
                    {
                        rawSea[gx, gz] = true;
                        if (!hasSeed && inlandCells <= 1.5f)
                        {
                            seedX = gx;
                            seedZ = gz;
                            hasSeed = true;
                        }
                    }
                }
            }

            if (!hasSeed)
            {
                seedX = seaSide == BorderSide.West ? 0 : (seaSide == BorderSide.East ? w - 1 : w / 2);
                seedZ = seaSide == BorderSide.South ? 0 : (seaSide == BorderSide.North ? d - 1 : d / 2);
                rawSea[seedX, seedZ] = true;
            }

            var cleanSea = ExtractConnectedLakeAndFillPinhole(rawSea, seedX, seedZ, 0, w - 1, 0, d - 1, hydro.ForcedDry, w, d);
            var seaBasin = new LakeBasin { CenterX = seedX, CenterZ = seedZ, LakeStep = seaStep };

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (!cleanSea[gx, gz])
                        continue;

                    seaBasin.Cells.Add(new GridPt(gx, gz));
                    hydro.IsWater[gx, gz] = true;
                    hydro.WaterKind[gx, gz] = WaterBodyKind.Sea;
                    hydro.StepFloat[gx, gz] = seaStep;
                    if (seaStep > hydro.MaxWaterStep)
                        hydro.MaxWaterStep = seaStep;
                }
            }

            for (int i = 0; i < seaBasin.Cells.Count; i++)
            {
                var p = seaBasin.Cells[i];
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = p.X + OrthoDx[dir];
                    int nz = p.Z + OrthoDz[dir];
                    if ((uint)nx < (uint)w && (uint)nz < (uint)d && !cleanSea[nx, nz])
                    {
                        seaBasin.RimCells.Add(p);
                        break;
                    }
                }
            }

            // Route an inland river + estuary mouth down into the deepest bay of the sea
            RouteInflowRiversToCoastalBody(
                settings,
                hydro,
                seaBasin,
                seaSide,
                seaStep,
                origStepFloat,
                macroStep,
                cellCost,
                gScore,
                cameFrom,
                visitStamp,
                closedStamp,
                heap,
                ref stamp,
                w,
                d);
        }

        private static void RouteInflowRiversToCoastalBody(
            TerrainGenSettings settings,
            HydrologyResult hydro,
            LakeBasin targetBasin,
            BorderSide waterSide,
            int waterStep,
            float[,] origStepFloat,
            float[,] macroStep,
            float[] cellCost,
            float[] gScore,
            int[] cameFrom,
            int[] visitStamp,
            int[] closedStamp,
            MinHeap heap,
            ref int stamp,
            int w,
            int d)
        {
            if (targetBasin.RimCells.Count == 0)
                return;

            BorderSide oppositeSide = waterSide == BorderSide.South ? BorderSide.North
                : waterSide == BorderSide.North ? BorderSide.South
                : waterSide == BorderSide.West ? BorderSide.East
                : BorderSide.West;

            GridPt headwater = PickLowestBorderSaddle(oppositeSide, macroStep, settings.Seed, 739, w, d);
            GridPt estuaryMouth = PickRimClosestTo(targetBasin, headwater);

            List<GridPt> riverPath = FindLowestValleyPath(
                headwater, estuaryMouth, origStepFloat, cellCost, w, d,
                gScore, cameFrom, visitStamp, closedStamp, heap, ref stamp, out _);

            if (riverPath == null || riverPath.Count < 5)
                return;

            var trimmed = new List<GridPt>(riverPath.Count);
            for (int i = 0; i < riverPath.Count; i++)
            {
                var pt = riverPath[i];
                trimmed.Add(pt);
                if (i >= 2 && hydro.IsWater[pt.X, pt.Z] &&
                    (hydro.WaterKind[pt.X, pt.Z] == WaterBodyKind.Sea || hydro.WaterKind[pt.X, pt.Z] == WaterBodyKind.Lake))
                {
                    break;
                }
            }

            int[] riverSteps = ComputeMonotonicChannelSteps(
                trimmed,
                origStepFloat,
                macroStep,
                waterStep,
                maxTotalDrop: Math.Max(2, (int)Math.Round(settings.MaxElevationSteps * 0.25f)),
                carveDepth: 1.35f,
                forcedDownstreamStep: waterStep);

            var riverStepLookup = new int[w, d];
            for (int gz = 0; gz < d; gz++)
                for (int gx = 0; gx < w; gx++)
                    riverStepLookup[gx, gz] = -1;

            int n = trimmed.Count;
            for (int i = 0; i < n; i++)
            {
                int localW = settings.RiverWidthCells;
                // Subtle estuary widening right where the river meets the Sea / Great Lake
                if (n >= 8 && i >= n - 4)
                    localW = Math.Min(4, localW + 1);

                StampDiskCell(
                    hydro,
                    trimmed[i].X,
                    trimmed[i].Z,
                    localW,
                    riverSteps[i],
                    WaterBodyKind.River,
                    preserveLakes: true,
                    riverStepLookup,
                    settings.Seed ^ 0xA41,
                    i,
                    w,
                    d);
            }

            // Add 1 upland tributary stream on maps >= 44 cells so coastal hinterlands feel alive
            if (Math.Min(w, d) >= 44 && trimmed.Count >= 10)
            {
                float minMap = float.MaxValue, maxMap = float.MinValue;
                for (int gz = 0; gz < d; gz++)
                {
                    for (int gx = 0; gx < w; gx++)
                    {
                        float ms = macroStep[gx, gz];
                        if (ms < minMap) minMap = ms;
                        if (ms > maxMap) maxMap = ms;
                    }
                }

                GenerateTributaryStreams(
                    settings,
                    hydro,
                    trimmed,
                    riverStepLookup,
                    origStepFloat,
                    macroStep,
                    cellCost,
                    minMap,
                    Math.Max(1f, maxMap - minMap),
                    waterStep,
                    gScore,
                    cameFrom,
                    visitStamp,
                    closedStamp,
                    heap,
                    ref stamp,
                    w,
                    d);
            }
        }

        private static int[] ComputeLakeToTargetSteps(List<GridPt> path, int startStep, int endStep)
        {
            int n = path.Count;
            var steps = new int[n];
            int lo = Math.Min(startStep, endStep);
            int hi = Math.Max(startStep, endStep);
            for (int i = 0; i < n; i++)
            {
                float t = n > 1 ? i / (float)(n - 1) : 1f;
                float val = hi + (lo - hi) * t;
                int s = (int)Math.Round(val);
                if (i > 0 && s > steps[i - 1])
                    s = steps[i - 1];
                steps[i] = Math.Max(0, s);
            }
            return steps;
        }

        private static void StampLakeConnector(
            HydrologyResult hydro,
            List<GridPt> path,
            int[] steps,
            int widthCells,
            WaterBodyKind kind,
            int seed,
            int w,
            int d)
        {
            // Never overwrite existing Lake cells so lake surfaces remain 100% flat and preserve Lake flora
            int width = Math.Clamp(widthCells, 1, 4);
            for (int i = 0; i < path.Count; i++)
            {
                int cx = path[i].X;
                int cz = path[i].Z;
                int wStep = steps[i];

                StampDiskCell(hydro, cx, cz, width, wStep, kind, preserveLakes: true, null, seed, i, w, d);
            }
        }

        private static int[] ComputeMonotonicChannelSteps(
            List<GridPt> path,
            float[,] origStepFloat,
            float[,] macroStep,
            int minFloorStep,
            int maxTotalDrop,
            float carveDepth,
            int? forcedDownstreamStep)
        {
            int n = path.Count;
            var prof = new float[n];
            if (n == 0)
                return Array.Empty<int>();

            float endRaw = forcedDownstreamStep.HasValue
                ? forcedDownstreamStep.Value
                : Math.Max(minFloorStep, Math.Min(macroStep[path[n - 1].X, path[n - 1].Z], origStepFloat[path[n - 1].X, path[n - 1].Z]) - carveDepth);

            // Also inspect the lowest valley point reached anywhere along the lower 40% of the path
            for (int i = (int)(n * 0.60f); i < n; i++)
            {
                float cand = Math.Max(minFloorStep, macroStep[path[i].X, path[i].Z] - carveDepth);
                if (!forcedDownstreamStep.HasValue && cand < endRaw)
                    endRaw = cand;
            }

            float maxStartStep = endRaw + Math.Max(1, maxTotalDrop);
            float startRaw = Math.Max(
                endRaw,
                Math.Min(maxStartStep, Math.Max(minFloorStep, macroStep[path[0].X, path[0].Z] - carveDepth * 0.85f)));

            for (int i = 0; i < n; i++)
            {
                float t = n > 1 ? i / (float)(n - 1) : 1f;
                float gradeCap = startRaw + (endRaw - startRaw) * t;
                float localCarved = Math.Max(minFloorStep, origStepFloat[path[i].X, path[i].Z] - carveDepth);
                float cur = Math.Min(localCarved, gradeCap);
                if (cur < endRaw)
                    cur = endRaw;
                prof[i] = i == 0 ? cur : Math.Min(cur, prof[i - 1]);
            }

            prof[n - 1] = endRaw;

            // Smooth longitudinally while preserving downstream anchor & monotonic non-increasing flow
            if (n > 3)
            {
                var next = new float[n];
                for (int iter = 0; iter < 6; iter++)
                {
                    next[0] = prof[0];
                    next[n - 1] = prof[n - 1];
                    for (int i = 1; i < n - 1; i++)
                        next[i] = (prof[i - 1] + prof[i] * 2f + prof[i + 1]) * 0.25f;
                    for (int i = 1; i < n; i++)
                        prof[i] = Math.Min(next[i], prof[i - 1]);
                }
            }

            var intSteps = new int[n];
            for (int i = 0; i < n; i++)
            {
                int s = Math.Max(minFloorStep, (int)Math.Round(prof[i]));
                if (i > 0 && s > intSteps[i - 1])
                    s = intSteps[i - 1];
                intSteps[i] = s;
            }

            if (forcedDownstreamStep.HasValue)
                intSteps[n - 1] = Math.Min(intSteps[n - 1], forcedDownstreamStep.Value);

            return intSteps;
        }

        private static void StampChannelWithCrossWidth(
            HydrologyResult hydro,
            List<GridPt> path,
            int[] steps,
            int widthCells,
            WaterBodyKind kind,
            int[,] stepLookupOut,
            int seed,
            int w,
            int d)
        {
            int width = Math.Clamp(widthCells, 1, 4);
            for (int i = 0; i < path.Count; i++)
            {
                int cx = path[i].X;
                int cz = path[i].Z;
                int wStep = steps[i];

                // Subtle organic width breathing on wide rivers (e.g. width 3->4 or 4->5 occasionally widens on bends)
                int localW = width;
                if (width >= 3 && PerlinNoise2D.Hash01(seed, cx, cz, 409) < 0.18f)
                    localW = Math.Min(5, width + 1);

                StampDiskCell(hydro, cx, cz, localW, wStep, kind, preserveLakes: true, stepLookupOut, seed, i, w, d);
            }
        }

        private static void StampDiskCell(
            HydrologyResult hydro,
            int cx,
            int cz,
            int width,
            int wStep,
            WaterBodyKind kind,
            bool preserveLakes,
            int[,] stepLookupOut,
            int seed,
            int pathIdx,
            int w,
            int d)
        {
            _ = seed;
            _ = pathIdx;

            int minDx, maxDx, minDz, maxDz;
            float maxDistSq;
            float centerOffset = 0f;

            if (width <= 1)
            {
                minDx = 0; maxDx = 0; minDz = 0; maxDz = 0;
                maxDistSq = 0.5f;
            }
            else if (width == 2)
            {
                minDx = 0; maxDx = 1; minDz = 0; maxDz = 1;
                maxDistSq = 2.5f;
            }
            else if (width == 3)
            {
                minDx = -1; maxDx = 1; minDz = -1; maxDz = 1;
                maxDistSq = 2.1f;
            }
            else if (width == 4)
            {
                // Symmetric rounded 4x4 footprint centered at (+0.5, +0.5): 12 cells (omits only the 4 outer corners)
                minDx = -1; maxDx = 2; minDz = -1; maxDz = 2;
                centerOffset = 0.5f;
                maxDistSq = 3.6f;
            }
            else
            {
                // Rounded 5x5 footprint centered at (0, 0): 21 cells (omits only the 4 outer corners at distSq=8)
                minDx = -2; maxDx = 2; minDz = -2; maxDz = 2;
                maxDistSq = 5.2f;
            }

            for (int dz = minDz; dz <= maxDz; dz++)
            {
                int nz = cz + dz;
                if ((uint)nz >= (uint)d) continue;
                float cdz = dz - centerOffset;
                for (int dx = minDx; dx <= maxDx; dx++)
                {
                    int nx = cx + dx;
                    if ((uint)nx >= (uint)w) continue;
                    float cdx = dx - centerOffset;
                    if (cdx * cdx + cdz * cdz > maxDistSq) continue;
                    if (hydro.ForcedDry[nx, nz]) continue;

                    if (preserveLakes && hydro.IsWater[nx, nz] &&
                        (hydro.WaterKind[nx, nz] == WaterBodyKind.Lake || hydro.WaterKind[nx, nz] == WaterBodyKind.Sea))
                        continue;

                    // Keep existing River kind if a tributary Stream touches it
                    if (hydro.IsWater[nx, nz] && hydro.WaterKind[nx, nz] == WaterBodyKind.River && kind == WaterBodyKind.Stream)
                        continue;

                    int resolvedStep = hydro.IsWater[nx, nz] && hydro.WaterKind[nx, nz] != WaterBodyKind.Natural
                        ? Math.Min((int)Math.Round(hydro.StepFloat[nx, nz]), wStep)
                        : wStep;

                    hydro.IsWater[nx, nz] = true;
                    hydro.WaterKind[nx, nz] = kind;
                    hydro.StepFloat[nx, nz] = resolvedStep;
                    if (resolvedStep > hydro.MaxWaterStep)
                        hydro.MaxWaterStep = resolvedStep;

                    if (stepLookupOut != null)
                        stepLookupOut[nx, nz] = resolvedStep;
                }
            }
        }

        private static void ApplyManualWaterOverlay(
            TerrainGenSettings settings,
            TerrainPaintOverlay overlay,
            HydrologyResult hydro,
            float[,] origStepFloat,
            float[,] macroStep,
            int w,
            int d)
        {
            byte[,] mask = overlay.ManualWaterMask;
            short[,] targetSteps = overlay.ManualWaterTargetStep;

            // 1. Handle WaterMaskErase first
            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (mask[gx, gz] != TerrainPaintOverlay.WaterMaskErase)
                        continue;

                    hydro.ForcedDry[gx, gz] = true;
                    hydro.IsWater[gx, gz] = false;
                    hydro.IsManualWater[gx, gz] = false;
                    hydro.WaterKind[gx, gz] = WaterBodyKind.None;
                    hydro.StepFloat[gx, gz] = origStepFloat[gx, gz];
                    if (settings.EnableWaterLevel && hydro.StepFloat[gx, gz] < settings.WaterLevelStep + 1f)
                        hydro.StepFloat[gx, gz] = settings.WaterLevelStep + 1f;
                }
            }

            // 2. Connected Manual Lakes: settle into low basin floor (20th percentile or adjacent water) — NEVER perched on hills!
            var visitedLake = new bool[w, d];
            var q = new Queue<GridPt>(128);
            var comp = new List<GridPt>(128);
            var heights = new List<float>(128);

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (mask[gx, gz] != TerrainPaintOverlay.WaterMaskLake || visitedLake[gx, gz])
                        continue;

                    comp.Clear();
                    heights.Clear();
                    visitedLake[gx, gz] = true;
                    q.Enqueue(new GridPt(gx, gz));

                    int explicitMinStep = int.MaxValue;
                    int contactWaterStep = int.MaxValue;

                    while (q.Count > 0)
                    {
                        var cur = q.Dequeue();
                        comp.Add(cur);
                        heights.Add(origStepFloat[cur.X, cur.Z]);

                        if (targetSteps[cur.X, cur.Z] != TerrainPaintOverlay.WaterTargetStepAuto)
                        {
                            int exp = Math.Clamp((int)targetSteps[cur.X, cur.Z], 0, 36);
                            if (exp < explicitMinStep) explicitMinStep = exp;
                        }

                        for (int dir = 0; dir < 4; dir++)
                        {
                            int nx = cur.X + OrthoDx[dir];
                            int nz = cur.Z + OrthoDz[dir];
                            if ((uint)nx >= (uint)w || (uint)nz >= (uint)d) continue;

                            if (hydro.IsWater[nx, nz] && mask[nx, nz] != TerrainPaintOverlay.WaterMaskLake)
                            {
                                int ws = Math.Max(0, (int)Math.Round(hydro.StepFloat[nx, nz]));
                                if (ws < contactWaterStep) contactWaterStep = ws;
                            }

                            if (!visitedLake[nx, nz] && mask[nx, nz] == TerrainPaintOverlay.WaterMaskLake)
                            {
                                visitedLake[nx, nz] = true;
                                q.Enqueue(new GridPt(nx, nz));
                            }
                        }
                    }

                    heights.Sort();
                    float lowP20 = heights[Math.Clamp((int)(heights.Count * 0.18f), 0, heights.Count - 1)];
                    int autoBasinStep = Math.Max(0, (int)Math.Round(lowP20 - 1.0f));
                    if (contactWaterStep < int.MaxValue)
                        autoBasinStep = Math.Min(autoBasinStep, contactWaterStep);

                    // Even if stroke started with an explicit step on a hill, clamp to autoBasinStep + 1 so lakes never tower over valleys
                    int flatStep = explicitMinStep < int.MaxValue
                        ? Math.Min(explicitMinStep, autoBasinStep + 1)
                        : autoBasinStep;

                    for (int i = 0; i < comp.Count; i++)
                    {
                        var p = comp[i];
                        hydro.IsWater[p.X, p.Z] = true;
                        hydro.IsManualWater[p.X, p.Z] = true;
                        hydro.WaterKind[p.X, p.Z] = WaterBodyKind.Lake;
                        hydro.StepFloat[p.X, p.Z] = flatStep;
                        if (flatStep > hydro.MaxWaterStep)
                            hydro.MaxWaterStep = flatStep;
                    }
                }
            }

            // 3. Connected Manual Streams & Rivers: Geodesic hydraulic grade carving so painted rivers NEVER climb hills!
            var visitedChan = new bool[w, d];
            var distA = new int[w, d];
            var distB = new int[w, d];

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    byte m = mask[gx, gz];
                    if ((m != TerrainPaintOverlay.WaterMaskStream && m != TerrainPaintOverlay.WaterMaskRiver) || visitedChan[gx, gz])
                        continue;

                    comp.Clear();
                    heights.Clear();
                    visitedChan[gx, gz] = true;
                    q.Enqueue(new GridPt(gx, gz));

                    bool hasRiverCell = false;
                    int minContactWater = int.MaxValue;
                    GridPt contactPt = new GridPt(gx, gz);
                    bool hasContact = false;

                    while (q.Count > 0)
                    {
                        var cur = q.Dequeue();
                        comp.Add(cur);
                        byte cm = mask[cur.X, cur.Z];
                        if (cm == TerrainPaintOverlay.WaterMaskRiver)
                            hasRiverCell = true;

                        float carve = cm == TerrainPaintOverlay.WaterMaskRiver ? 1.5f : 1.0f;
                        heights.Add(Math.Max(0f, origStepFloat[cur.X, cur.Z] - carve));

                        for (int dir = 0; dir < 4; dir++)
                        {
                            int nx = cur.X + OrthoDx[dir];
                            int nz = cur.Z + OrthoDz[dir];
                            if ((uint)nx >= (uint)w || (uint)nz >= (uint)d) continue;

                            byte nm = mask[nx, nz];
                            bool isChanNeighbor = nm == TerrainPaintOverlay.WaterMaskStream || nm == TerrainPaintOverlay.WaterMaskRiver;

                            if (!isChanNeighbor && hydro.IsWater[nx, nz])
                            {
                                int ws = Math.Max(0, (int)Math.Round(hydro.StepFloat[nx, nz]));
                                if (ws < minContactWater)
                                {
                                    minContactWater = ws;
                                    contactPt = cur;
                                    hasContact = true;
                                }
                            }

                            if (isChanNeighbor && !visitedChan[nx, nz])
                            {
                                visitedChan[nx, nz] = true;
                                q.Enqueue(new GridPt(nx, nz));
                            }
                        }
                    }

                    // 2-pass BFS inside component C to find diameter endpoints A and B
                    GridPt seedPt = hasContact ? contactPt : comp[0];
                    GridPt endB = RunComponentBfs(comp, seedPt, distB, w, d, out _);
                    GridPt endA = RunComponentBfs(comp, endB, distB, w, d, out int maxDistFromB);
                    _ = RunComponentBfs(comp, endA, distA, w, d, out int maxDistFromA);

                    // Orient so endA is upstream (higher) and endB is downstream (lower / water contact).
                    // If a painted T-branch touches an existing water body strictly in the interior of the component,
                    // grade ALL branches monotonically downhill into contactPt!
                    float rawEndA = Math.Max(0f, macroStep[endA.X, endA.Z] - (hasRiverCell ? 1.5f : 1.0f));
                    float rawEndB = Math.Max(0f, macroStep[endB.X, endB.Z] - (hasRiverCell ? 1.5f : 1.0f));
                    if (hasContact)
                    {
                        int dContactToB = distB[contactPt.X, contactPt.Z];
                        int dContactToA = distA[contactPt.X, contactPt.Z];
                        if (dContactToA > 1 && dContactToB > 1)
                        {
                            GridPt farthest = RunComponentBfs(comp, contactPt, distB, w, d, out int maxDistFromContact);
                            for (int i = 0; i < comp.Count; i++)
                            {
                                var p = comp[i];
                                distA[p.X, p.Z] = maxDistFromContact - distB[p.X, p.Z];
                            }
                            maxDistFromA = maxDistFromContact;
                            rawEndA = Math.Max(0f, macroStep[farthest.X, farthest.Z] - (hasRiverCell ? 1.5f : 1.0f));
                            rawEndB = Math.Min(Math.Max(0f, macroStep[contactPt.X, contactPt.Z] - (hasRiverCell ? 1.5f : 1.0f)), minContactWater);
                        }
                        else
                        {
                            if (dContactToA < dContactToB)
                            {
                                SwapChannelEnds(comp, ref endA, ref endB, ref rawEndA, ref rawEndB, distA, distB, ref maxDistFromA, ref maxDistFromB);
                            }
                            rawEndB = Math.Min(rawEndB, minContactWater);
                        }
                    }
                    else if (rawEndA < rawEndB)
                    {
                        SwapChannelEnds(comp, ref endA, ref endB, ref rawEndA, ref rawEndB, distA, distB, ref maxDistFromA, ref maxDistFromB);
                    }

                    heights.Sort();
                    float p15 = heights[Math.Clamp((int)(heights.Count * 0.15f), 0, heights.Count - 1)];
                    float downstreamStep = Math.Max(0f, Math.Min(rawEndB, p15));
                    if (hasContact)
                        downstreamStep = Math.Min(downstreamStep, minContactWater);

                    float maxDrop = Math.Max(hasRiverCell ? 2.0f : 4.0f, maxDistFromA * 0.20f);
                    float upstreamStep = Math.Max(downstreamStep, Math.Min(rawEndA, downstreamStep + maxDrop));

                    int bucketCount = Math.Max(1, maxDistFromA + 1);
                    var bucketMinRaw = new float[bucketCount];
                    for (int k = 0; k < bucketCount; k++)
                        bucketMinRaw[k] = float.MaxValue;

                    for (int i = 0; i < comp.Count; i++)
                    {
                        var p = comp[i];
                        int k = Math.Clamp(distA[p.X, p.Z], 0, bucketCount - 1);
                        float carve = mask[p.X, p.Z] == TerrainPaintOverlay.WaterMaskRiver ? 1.5f : 1.0f;
                        float r = Math.Max(0f, origStepFloat[p.X, p.Z] - carve);
                        if (r < bucketMinRaw[k])
                            bucketMinRaw[k] = r;
                    }

                    var bucketProf = new float[bucketCount];
                    for (int k = 0; k < bucketCount; k++)
                    {
                        float t = bucketCount > 1 ? k / (float)(bucketCount - 1) : 1f;
                        float grade = upstreamStep + (downstreamStep - upstreamStep) * t;
                        float raw = bucketMinRaw[k] < float.MaxValue ? bucketMinRaw[k] : grade;
                        float cur = Math.Max(downstreamStep, Math.Min(raw, grade));
                        bucketProf[k] = k == 0 ? cur : Math.Min(cur, bucketProf[k - 1]);
                    }
                    bucketProf[bucketCount - 1] = downstreamStep;

                    var bucketInt = new int[bucketCount];
                    for (int k = 0; k < bucketCount; k++)
                    {
                        int s = Math.Max(0, (int)Math.Round(bucketProf[k]));
                        if (k > 0 && s > bucketInt[k - 1])
                            s = bucketInt[k - 1];
                        bucketInt[k] = s;
                    }

                    for (int i = 0; i < comp.Count; i++)
                    {
                        var p = comp[i];
                        int k = Math.Clamp(distA[p.X, p.Z], 0, bucketCount - 1);
                        int wStep = bucketInt[k];
                        WaterBodyKind kind = mask[p.X, p.Z] == TerrainPaintOverlay.WaterMaskStream
                            ? WaterBodyKind.Stream
                            : WaterBodyKind.River;

                        hydro.IsWater[p.X, p.Z] = true;
                        hydro.IsManualWater[p.X, p.Z] = true;
                        hydro.WaterKind[p.X, p.Z] = kind;
                        hydro.StepFloat[p.X, p.Z] = wStep;
                        if (wStep > hydro.MaxWaterStep)
                            hydro.MaxWaterStep = wStep;
                    }
                }
            }
        }

        private static GridPt RunComponentBfs(
            List<GridPt> comp,
            GridPt start,
            int[,] distOut,
            int w,
            int d,
            out int maxDist)
        {
            const int InCompUnvisited = -2;
            for (int i = 0; i < comp.Count; i++)
                distOut[comp[i].X, comp[i].Z] = InCompUnvisited;

            var q = new Queue<GridPt>(comp.Count);
            distOut[start.X, start.Z] = 0;
            q.Enqueue(start);

            GridPt farthest = start;
            maxDist = 0;

            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                int curD = distOut[cur.X, cur.Z];
                if (curD > maxDist)
                {
                    maxDist = curD;
                    farthest = cur;
                }

                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = cur.X + OrthoDx[dir];
                    int nz = cur.Z + OrthoDz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d) continue;
                    if (distOut[nx, nz] != InCompUnvisited) continue;
                    distOut[nx, nz] = curD + 1;
                    q.Enqueue(new GridPt(nx, nz));
                }
            }

            for (int i = 0; i < comp.Count; i++)
            {
                if (distOut[comp[i].X, comp[i].Z] < 0)
                    distOut[comp[i].X, comp[i].Z] = 0;
            }

            return farthest;
        }

        private static void SwapChannelEnds(
            List<GridPt> comp,
            ref GridPt endA,
            ref GridPt endB,
            ref float rawEndA,
            ref float rawEndB,
            int[,] distA,
            int[,] distB,
            ref int maxDistA,
            ref int maxDistB)
        {
            GridPt tmpPt = endA; endA = endB; endB = tmpPt;
            float tmpRaw = rawEndA; rawEndA = rawEndB; rawEndB = tmpRaw;
            int tmpMax = maxDistA; maxDistA = maxDistB; maxDistB = tmpMax;

            for (int i = 0; i < comp.Count; i++)
            {
                var p = comp[i];
                int t = distA[p.X, p.Z];
                distA[p.X, p.Z] = distB[p.X, p.Z];
                distB[p.X, p.Z] = t;
            }
        }

        private static void GradeShorelineValleysAndComputeDistanceField(
            TerrainGenSettings settings,
            HydrologyResult hydro,
            int w,
            int d)
        {
            bool hasWideCoast = settings.WaterPreset == AutoWaterPreset.SeaCoast ||
                                settings.WaterPreset == AutoWaterPreset.GreatLake;
            float maxSearchDist = hasWideCoast
                ? Math.Max(settings.ShoreBlendCells * 1.85f + 6.5f, 18.5f)
                : Math.Max(settings.ShoreBlendCells + 4.5f, 12.0f);
            var heap = new MinHeap(Math.Min(4096, w * d));
            var refWaterStep = new float[w, d];
            bool anyWater = false;

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (!hydro.IsWater[gx, gz])
                        continue;

                    anyWater = true;
                    float ws = (float)Math.Round(hydro.StepFloat[gx, gz]);
                    hydro.StepFloat[gx, gz] = ws;
                    hydro.ShoreDistance[gx, gz] = 0f;
                    hydro.NearestWaterStep[gx, gz] = Math.Max(0, (int)ws);
                    hydro.NearestWaterKind[gx, gz] = hydro.WaterKind[gx, gz];
                    refWaterStep[gx, gz] = ws;
                    heap.Push(gz * w + gx, 0f);
                }
            }

            if (!anyWater)
                return;

            var orderedDryCells = new List<GridPt>(w * d / 2);

            while (heap.Count > 0)
            {
                int cur = heap.Pop(out float curDist);
                int cx = cur % w;
                int cz = cur / w;
                if (curDist > hydro.ShoreDistance[cx, cz] + 1e-4f)
                    continue;

                if (curDist > 0f)
                    orderedDryCells.Add(new GridPt(cx, cz));

                if (curDist >= maxSearchDist)
                    continue;

                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = cx + Dir8Dx[dir];
                    int nz = cz + Dir8Dz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                        continue;

                    float nextDist = curDist + Dir8StepLen[dir];
                    if (nextDist + 1e-4f < hydro.ShoreDistance[nx, nz] && nextDist <= maxSearchDist)
                    {
                        hydro.ShoreDistance[nx, nz] = nextDist;
                        hydro.NearestWaterKind[nx, nz] = hydro.NearestWaterKind[cx, cz];
                        refWaterStep[nx, nz] = refWaterStep[cx, cz];
                        heap.Push(nz * w + nx, nextDist);
                    }
                }
            }

            // Average refWaterStep from closer neighbors so shoreline elevation planes transition seamlessly at confluences
            for (int i = 0; i < orderedDryCells.Count; i++)
            {
                int gx = orderedDryCells[i].X;
                int gz = orderedDryCells[i].Z;
                float myDist = hydro.ShoreDistance[gx, gz];
                float sum = 0f;
                float wt = 0f;
                float maxOrthoWater = float.MinValue;
                WaterBodyKind domKind = hydro.NearestWaterKind[gx, gz];

                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = gx + Dir8Dx[dir];
                    int nz = gz + Dir8Dz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d) continue;
                    float nd = hydro.ShoreDistance[nx, nz];
                    if (dir < 4 && nd <= 0.01f && refWaterStep[nx, nz] > maxOrthoWater)
                        maxOrthoWater = refWaterStep[nx, nz];

                    if (nd < myDist - 0.15f)
                    {
                        float kw = dir < 4 ? 1.0f : 0.7f;
                        sum += refWaterStep[nx, nz] * kw;
                        wt += kw;
                        if ((int)hydro.NearestWaterKind[nx, nz] > (int)domKind)
                            domKind = hydro.NearestWaterKind[nx, nz];
                    }
                }

                if (maxOrthoWater > float.MinValue)
                {
                    // Align orthogonal shore flush with adjacent water (and hold the upper pool at 1-step rapids so water never spills over)
                    refWaterStep[gx, gz] = maxOrthoWater;
                    hydro.NearestWaterKind[gx, gz] = domKind;
                }
                else if (wt > 1e-5f)
                {
                    refWaterStep[gx, gz] = sum / wt;
                    hydro.NearestWaterKind[gx, gz] = domKind;
                }
                hydro.NearestWaterStep[gx, gz] = Math.Max(0, (int)Math.Round(refWaterStep[gx, gz]));
            }

            var bankNoise = new PerlinNoise2D(settings.Seed ^ 0x4E81B235);
            int shoreCells = Math.Clamp(settings.ShoreBlendCells, 1, 14);
            bool isGreatLakePreset = settings.WaterPreset == AutoWaterPreset.GreatLake;

            for (int i = 0; i < orderedDryCells.Count; i++)
            {
                int gx = orderedDryCells[i].X;
                int gz = orderedDryCells[i].Z;
                float dist = hydro.ShoreDistance[gx, gz];
                WaterBodyKind kind = hydro.NearestWaterKind[gx, gz];
                float wStep = refWaterStep[gx, gz];
                float orig = hydro.StepFloat[gx, gz];

                float baseRadius;
                switch (kind)
                {
                    case WaterBodyKind.Sea:
                        // Wide coastal plain & sandy beach/dune zone (significantly wider than inland lakes)
                        baseRadius = shoreCells * 1.65f + 4.0f;
                        break;
                    case WaterBodyKind.Lake:
                        baseRadius = isGreatLakePreset
                            ? shoreCells * 1.35f + 3.0f
                            : shoreCells + 2.0f;
                        break;
                    case WaterBodyKind.Natural:
                        baseRadius = shoreCells * 1.25f + 2.5f;
                        break;
                    case WaterBodyKind.River:
                        baseRadius = shoreCells + 1.0f;
                        break;
                    case WaterBodyKind.Stream:
                    default:
                        baseRadius = Math.Max(1.8f, shoreCells * 0.65f);
                        break;
                }

                float bNoise = bankNoise.SampleFbm01(gx, gz, 9.0f, 2, 0.5f, 2.0f);
                float effRadius = baseRadius * (0.86f + bNoise * 0.28f);

                // 1. Prevent water from protruding as a raised wall above lower adjacent dry land,
                //    and lift WaterErase (ForcedDry) patches inside seas/lakes so they never leave sunken dry pits.
                if (hydro.ForcedDry[gx, gz] && orig < wStep)
                {
                    orig = settings.EnableWaterLevel ? wStep + 0.6f : wStep;
                    hydro.StepFloat[gx, gz] = orig;
                }
                else if (dist <= 2.5f && orig < wStep)
                {
                    float liftT = PerlinNoise2D.Clamp01((2.5f - dist) / 1.5f);
                    orig = orig + (wStep - orig) * liftT;
                    hydro.StepFloat[gx, gz] = orig;
                }

                if (dist > effRadius || orig <= wStep)
                    continue;

                // 2. Immediate littoral/beach shelf:
                // Orthogonal shore cells (dist <= 1.08) stay strictly flush (wStep + 0) when ShoreBlendCells >= 2
                // so the step down to the shallow riverbed/seabed (wStep - 1) is ALWAYS 1 single slab (0.5u).
                // On SeaCoast, extend the flat wet/dry beach shelf outward (dist <= 2.6) for broad sandy beaches!
                float beachShelfWidth = kind == WaterBodyKind.Sea
                    ? Math.Min(3.2f, 1.4f + shoreCells * 0.22f)
                    : (kind == WaterBodyKind.Lake && isGreatLakePreset ? 1.85f : 1.15f);

                float beachOffset;
                if (shoreCells <= 1)
                {
                    beachOffset = 0.25f + bNoise * 0.55f;
                }
                else if (dist <= 1.08f)
                {
                    beachOffset = bNoise * 0.38f; // < 0.5 -> rounds strictly to wStep + 0
                }
                else if (kind == WaterBodyKind.Sea && dist <= beachShelfWidth)
                {
                    // Gentle swash-to-dry-berm rise (0 .. +0.42 -> flush sand beach, rising to +1 at back of beach)
                    float bermT = (dist - 1.08f) / Math.Max(0.4f, beachShelfWidth - 1.08f);
                    beachOffset = bermT * 0.44f + bNoise * 0.22f;
                }
                else if (kind == WaterBodyKind.Stream)
                {
                    beachOffset = 0.12f + bNoise * 0.52f;
                }
                else
                {
                    beachOffset = bNoise * 0.46f;
                }

                if (dist <= beachShelfWidth)
                {
                    hydro.StepFloat[gx, gz] = Math.Min(orig, wStep + beachOffset);
                    continue;
                }

                // 3. Wide concave valley / dune slope curving gently from beach shelf up to surrounding hills
                float u = PerlinNoise2D.Clamp01((dist - beachShelfWidth) / Math.Max(0.8f, effRadius - beachShelfWidth));
                float smooth = u * u * (3f - 2f * u);
                float concave = (float)Math.Pow(u, kind == WaterBodyKind.Sea ? 1.55f : 1.45f);
                float valleyT = 0.45f * smooth + 0.55f * concave;

                float shelf = wStep + beachOffset;
                float target = shelf + (orig - shelf) * valleyT;

                // Physical slope cap near the shore prevents steep cliffs 1 cell inland
                float maxRisePerCell = kind == WaterBodyKind.Sea
                    ? 0.58f
                    : (shoreCells >= 5 ? 0.78f : (shoreCells >= 3 ? 1.02f : 1.45f));
                float slopeCap = shelf + (dist - beachShelfWidth + 0.2f) * maxRisePerCell;
                if (u < 0.75f)
                {
                    float capWeight = 1f - PerlinNoise2D.SmoothStep(0.35f, 0.75f, u);
                    float capped = Math.Min(target, slopeCap);
                    target = target + (capped - target) * capWeight;
                }

                hydro.StepFloat[gx, gz] = Math.Min(orig, target);
            }

            // Gentle 1-pass smoothing on graded valley slopes (keeping water cells and outer hills untouched)
            var smoothed = (float[,])hydro.StepFloat.Clone();
            for (int i = 0; i < orderedDryCells.Count; i++)
            {
                int gx = orderedDryCells[i].X;
                int gz = orderedDryCells[i].Z;
                float dist = hydro.ShoreDistance[gx, gz];
                if (dist <= 1.15f || dist > shoreCells + 2.2f)
                    continue;

                float sum = hydro.StepFloat[gx, gz] * 2.5f;
                float wt = 2.5f;
                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = gx + Dir8Dx[dir];
                    int nz = gz + Dir8Dz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d) continue;
                    float kw = dir < 4 ? 1.0f : 0.6f;
                    sum += hydro.StepFloat[nx, nz] * kw;
                    wt += kw;
                }
                smoothed[gx, gz] = Math.Max(refWaterStep[gx, gz], sum / wt);
            }

            for (int i = 0; i < orderedDryCells.Count; i++)
            {
                int gx = orderedDryCells[i].X;
                int gz = orderedDryCells[i].Z;
                float dist = hydro.ShoreDistance[gx, gz];
                if (dist > 1.15f && dist <= shoreCells + 2.2f)
                    hydro.StepFloat[gx, gz] = smoothed[gx, gz];
            }
        }

        private static void ComputeUnderwaterBathymetry(
            TerrainGenSettings settings,
            HydrologyResult hydro,
            int w,
            int d)
        {
            const float MaxInwardSearch = 18.0f;
            const float Diag = 1.41421356f;
            bool hasWater = false;
            bool hasDry = false;
            float[,] inDistGrid = hydro.InwardWaterDistance;

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (hydro.IsWater[gx, gz])
                    {
                        hasWater = true;
                        inDistGrid[gx, gz] = MaxInwardSearch;
                    }
                    else
                    {
                        hasDry = true;
                        inDistGrid[gx, gz] = 0f;
                    }
                }
            }

            if (!hasWater)
                return;

            // Exact 2-pass (1, sqrt(2)) Chamfer distance transform from dry cells into water (zero heap allocations)
            if (hasDry)
            {
                for (int gz = 0; gz < d; gz++)
                {
                    for (int gx = 0; gx < w; gx++)
                    {
                        float v = inDistGrid[gx, gz];
                        if (v <= 0f) continue;
                        if (gx > 0)
                        {
                            float c = inDistGrid[gx - 1, gz] + 1f;
                            if (c < v) v = c;
                        }
                        if (gz > 0)
                        {
                            float c = inDistGrid[gx, gz - 1] + 1f;
                            if (c < v) v = c;
                            if (gx > 0)
                            {
                                float cd = inDistGrid[gx - 1, gz - 1] + Diag;
                                if (cd < v) v = cd;
                            }
                            if (gx + 1 < w)
                            {
                                float cd = inDistGrid[gx + 1, gz - 1] + Diag;
                                if (cd < v) v = cd;
                            }
                        }
                        if (v > MaxInwardSearch) v = MaxInwardSearch;
                        inDistGrid[gx, gz] = v;
                    }
                }

                for (int gz = d - 1; gz >= 0; gz--)
                {
                    for (int gx = w - 1; gx >= 0; gx--)
                    {
                        float v = inDistGrid[gx, gz];
                        if (v <= 0f) continue;
                        if (gx + 1 < w)
                        {
                            float c = inDistGrid[gx + 1, gz] + 1f;
                            if (c < v) v = c;
                        }
                        if (gz + 1 < d)
                        {
                            float c = inDistGrid[gx, gz + 1] + 1f;
                            if (c < v) v = c;
                            if (gx + 1 < w)
                            {
                                float cd = inDistGrid[gx + 1, gz + 1] + Diag;
                                if (cd < v) v = cd;
                            }
                            if (gx > 0)
                            {
                                float cd = inDistGrid[gx - 1, gz + 1] + Diag;
                                if (cd < v) v = cd;
                            }
                        }
                        if (v > MaxInwardSearch) v = MaxInwardSearch;
                        inDistGrid[gx, gz] = v;
                    }
                }
            }

            var bedNoise = new PerlinNoise2D(settings.Seed ^ 0x2B97C41D);
            var bedStep = new int[w, d];

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (!hydro.IsWater[gx, gz])
                        continue;

                    int wStep = (int)Math.Round(hydro.StepFloat[gx, gz]);
                    float inDist = hydro.InwardWaterDistance[gx, gz];
                    WaterBodyKind kind = hydro.WaterKind[gx, gz];
                    float bn = bedNoise.SampleFbm01(gx, gz, 7.5f, 2, 0.5f, 2.0f);

                    int depth;
                    if (kind == WaterBodyKind.Stream)
                    {
                        depth = 1;
                    }
                    else if (kind == WaterBodyKind.River)
                    {
                        // Orthogonal shore-touching water cells (inDist <= 1.15) are strictly 1 slab deep;
                        // inner channel cells step smoothly to 2 slabs deep.
                        if (inDist <= 1.15f)
                            depth = 1;
                        else if (inDist >= 1.85f)
                            depth = 2;
                        else
                            depth = bn > 0.34f ? 2 : 1;
                    }
                    else if (kind == WaterBodyKind.Sea)
                    {
                        // Wide gradual ocean surf shelf: 1-slab surf -> 2-slab sandbar -> 3-slab shelf -> 4-slab deep sea
                        if (inDist <= 1.65f)
                            depth = 1;
                        else if (inDist <= 3.80f + bn * 0.85f)
                            depth = 2;
                        else if (inDist <= 7.20f + bn * 1.10f)
                            depth = 3;
                        else
                            depth = 4;
                    }
                    else
                    {
                        // Lakes & Natural coastal water: 1-slab littoral shelf -> 2-slab mid shelf -> 3-slab deep basin
                        if (inDist <= 1.25f)
                            depth = 1;
                        else if (inDist <= 2.80f + bn * 0.70f)
                            depth = 2;
                        else
                            depth = 3;
                    }

                    bedStep[gx, gz] = wStep - depth;
                }
            }

            // Enforce smooth <= 1-slab underwater slope transitions relative to dry shores and neighboring bed cells
            for (int pass = 0; pass < 3; pass++)
            {
                for (int gz = 0; gz < d; gz++)
                {
                    for (int gx = 0; gx < w; gx++)
                    {
                        if (!hydro.IsWater[gx, gz])
                            continue;

                        int wStep = (int)Math.Round(hydro.StepFloat[gx, gz]);
                        int maxAllowedBed = wStep - 1;

                        for (int dir = 0; dir < 4; dir++)
                        {
                            int nx = gx + OrthoDx[dir];
                            int nz = gz + OrthoDz[dir];
                            if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                                continue;

                            if (!hydro.IsWater[nx, nz])
                            {
                                int dryStep = (int)Math.Round(hydro.StepFloat[nx, nz]);
                                // Ensure bed never drops by > 1 slab below an orthogonally adjacent dry bank
                                int minFromBank = Math.Min(maxAllowedBed, dryStep - 1);
                                if (bedStep[gx, gz] < minFromBank)
                                    bedStep[gx, gz] = minFromBank;
                            }
                            else
                            {
                                int minFromNeighborBed = Math.Min(maxAllowedBed, bedStep[nx, nz] - 1);
                                if (bedStep[gx, gz] < minFromNeighborBed)
                                    bedStep[gx, gz] = minFromNeighborBed;
                            }
                        }
                    }
                }
            }

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (!hydro.IsWater[gx, gz])
                        continue;

                    int wStep = (int)Math.Round(hydro.StepFloat[gx, gz]);
                    hydro.WaterDepthSteps[gx, gz] = Math.Clamp(wStep - bedStep[gx, gz], 1, 4);
                }
            }
        }

        private static List<GridPt> FindLowestValleyPath(
            GridPt start,
            GridPt goal,
            float[,] stepField,
            float[] cellCost,
            int w,
            int d,
            float[] gScore,
            int[] cameFrom,
            int[] visitStamp,
            int[] closedStamp,
            MinHeap heap,
            ref int stamp,
            out float totalCost)
        {
            stamp++;
            heap.Clear();
            totalCost = 0f;

            int startIdx = start.Z * w + start.X;
            int goalIdx = goal.Z * w + goal.X;

            if (startIdx == goalIdx)
                return new List<GridPt>(1) { start };

            visitStamp[startIdx] = stamp;
            gScore[startIdx] = 0f;
            cameFrom[startIdx] = -1;
            heap.Push(startIdx, Heuristic(start.X, start.Z, goal.X, goal.Z));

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
                    totalCost = gScore[current];
                    break;
                }

                int cx = current % w;
                int cz = current / w;
                float curStep = stepField[cx, cz];
                float curG = gScore[current];

                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = cx + Dir8Dx[dir];
                    int nz = cz + Dir8Dz[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                        continue;

                    int nIdx = nz * w + nx;
                    if (closedStamp[nIdx] == stamp)
                        continue;

                    float stepLen = Dir8StepLen[dir];
                    float nextStep = stepField[nx, nz];
                    float dh = nextStep - curStep;

                    // Asymmetric hydraulic penalty: climbing uphill is heavily penalized; flowing downhill is natural
                    float slopePenalty = dh > 0f
                        ? (dh * 22.0f + dh * dh * 42.0f)
                        : (Math.Abs(dh) * 0.35f);

                    float baseCellCost = dir < 4
                        ? cellCost[nIdx]
                        : 0.5f * (cellCost[nIdx] + Math.Min(cellCost[cz * w + nx], cellCost[nz * w + cx]));

                    // Edge cost is strictly >= 1.0 * stepLen so Euclidean heuristic stays 100% admissible
                    float edgeCost = baseCellCost * stepLen + slopePenalty;
                    float tentativeG = curG + edgeCost;

                    if (visitStamp[nIdx] != stamp || tentativeG < gScore[nIdx])
                    {
                        visitStamp[nIdx] = stamp;
                        gScore[nIdx] = tentativeG;
                        cameFrom[nIdx] = current;
                        heap.Push(nIdx, tentativeG + Heuristic(nx, nz, goal.X, goal.Z));
                    }
                }
            }

            if (!found)
                return RasterizeOrthogonalFallback(start, goal);

            var rawRev = new List<GridPt>(w + d);
            int curNode = goalIdx;
            int guard = w * d + 4;
            while (curNode >= 0 && guard-- > 0)
            {
                rawRev.Add(new GridPt(curNode % w, curNode / w));
                if (curNode == startIdx)
                    break;
                curNode = cameFrom[curNode];
            }
            rawRev.Reverse();

            // Convert 8-way path into a 100% 4-connected orthogonal path (inserting the lower corner bridge on diagonals)
            var path4 = new List<GridPt>(rawRev.Count * 2);
            for (int i = 0; i < rawRev.Count; i++)
            {
                if (i > 0)
                {
                    GridPt prev = rawRev[i - 1];
                    GridPt next = rawRev[i];
                    if (prev.X != next.X && prev.Z != next.Z)
                    {
                        float hA = stepField[next.X, prev.Z];
                        float hB = stepField[prev.X, next.Z];
                        path4.Add(hA <= hB ? new GridPt(next.X, prev.Z) : new GridPt(prev.X, next.Z));
                    }
                }
                path4.Add(rawRev[i]);
            }

            return path4;
        }

        private static float Heuristic(int x, int z, int gx, int gz)
        {
            float dx = gx - x;
            float dz = gz - z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        private static List<GridPt> RasterizeOrthogonalFallback(GridPt a, GridPt b)
        {
            var list = new List<GridPt>(Math.Abs(b.X - a.X) + Math.Abs(b.Z - a.Z) + 1);
            int x = a.X;
            int z = a.Z;
            list.Add(new GridPt(x, z));
            while (x != b.X || z != b.Z)
            {
                if (Math.Abs(b.X - x) >= Math.Abs(b.Z - z))
                    x += Math.Sign(b.X - x);
                else
                    z += Math.Sign(b.Z - z);
                list.Add(new GridPt(x, z));
            }
            return list;
        }

        private static GridPt PickLowestBorderSaddle(
            BorderSide side,
            float[,] macroStep,
            int seed,
            int salt,
            int w,
            int d)
        {
            bool verticalEdge = side == BorderSide.West || side == BorderSide.East;
            int span = verticalEdge ? d : w;
            int iMin = Math.Clamp((int)Math.Floor(span * 0.16f), 0, span - 1);
            int iMax = Math.Clamp((int)Math.Ceiling(span * 0.84f), iMin, span - 1);

            float bestScore = float.MaxValue;
            GridPt best = new GridPt(w / 2, d / 2);

            for (int i = iMin; i <= iMax; i++)
            {
                int gx = side == BorderSide.West ? 0 : (side == BorderSide.East ? w - 1 : i);
                int gz = side == BorderSide.South ? 0 : (side == BorderSide.North ? d - 1 : i);

                // Also peek 2 cells inward so we pick a genuine valley entry rather than a coastal cliff edge
                int inX = side == BorderSide.West ? Math.Min(w - 1, 2) : (side == BorderSide.East ? Math.Max(0, w - 3) : gx);
                int inZ = side == BorderSide.South ? Math.Min(d - 1, 2) : (side == BorderSide.North ? Math.Max(0, d - 3) : gz);

                float hAvg = 0.55f * macroStep[gx, gz] + 0.45f * macroStep[inX, inZ];
                float score = hAvg + PerlinNoise2D.Hash01(seed, gx, gz, salt) * 0.35f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = new GridPt(gx, gz);
                }
            }

            return best;
        }

        private static BorderSide PickLowestOverallBorderSaddle(
            TerrainGenSettings settings,
            float[,] macroStep,
            int refX,
            int refZ,
            int w,
            int d,
            out GridPt bestPoint)
        {
            BorderSide[] candidates;
            if (settings.RiverDirection == RiverFlowDirection.TopToBottom)
                candidates = new[] { BorderSide.South, BorderSide.North };
            else if (settings.RiverDirection == RiverFlowDirection.Horizontal)
                candidates = new[] { BorderSide.West, BorderSide.East };
            else
                candidates = new[] { BorderSide.South, BorderSide.North, BorderSide.West, BorderSide.East };

            BorderSide bestSide = candidates[0];
            bestPoint = PickLowestBorderSaddle(candidates[0], macroStep, settings.Seed, 501, w, d);
            float bestScore = float.MaxValue;

            for (int i = 0; i < candidates.Length; i++)
            {
                GridPt pt = PickLowestBorderSaddle(candidates[i], macroStep, settings.Seed, 501 + i * 29, w, d);
                float dist = Heuristic(refX, refZ, pt.X, pt.Z) / Math.Max(1f, Math.Min(w, d));
                float score = macroStep[pt.X, pt.Z] * 2.2f + dist * 0.65f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestSide = candidates[i];
                    bestPoint = pt;
                }
            }

            return bestSide;
        }

        private static void ClearMaskBox(bool[,] mask, int x0, int x1, int z0, int z1)
        {
            for (int gz = z0; gz <= z1; gz++)
                for (int gx = x0; gx <= x1; gx++)
                    mask[gx, gz] = false;
        }

        private static bool[,] ExtractConnectedLakeAndFillPinhole(
            bool[,] rawMask,
            int seedX,
            int seedZ,
            int x0,
            int x1,
            int z0,
            int z1,
            bool[,] forcedDry,
            int w,
            int d)
        {
            var connected = new bool[w, d];
            ExtractConnectedLakeAndFillPinholeInto(rawMask, connected, seedX, seedZ, x0, x1, z0, z1, forcedDry, w, d);
            return connected;
        }

        private static void ExtractConnectedLakeAndFillPinholeInto(
            bool[,] rawMask,
            bool[,] connected,
            int seedX,
            int seedZ,
            int x0,
            int x1,
            int z0,
            int z1,
            bool[,] forcedDry,
            int w,
            int d)
        {
            if (!rawMask[seedX, seedZ])
                return;

            var q = new Queue<GridPt>(64);
            connected[seedX, seedZ] = true;
            q.Enqueue(new GridPt(seedX, seedZ));

            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = cur.X + OrthoDx[dir];
                    int nz = cur.Z + OrthoDz[dir];
                    if (nx < x0 || nx > x1 || nz < z0 || nz > z1) continue;
                    if (connected[nx, nz] || !rawMask[nx, nz]) continue;
                    connected[nx, nz] = true;
                    q.Enqueue(new GridPt(nx, nz));
                }
            }

            // Fill isolated 1-cell dry pinholes surrounded by >= 3 orthogonal lake cells
            for (int gz = z0; gz <= z1; gz++)
            {
                for (int gx = x0; gx <= x1; gx++)
                {
                    if (connected[gx, gz] || forcedDry[gx, gz])
                        continue;

                    int adj = 0;
                    for (int dir = 0; dir < 4; dir++)
                    {
                        int nx = gx + OrthoDx[dir];
                        int nz = gz + OrthoDz[dir];
                        if ((uint)nx < (uint)w && (uint)nz < (uint)d && connected[nx, nz])
                            adj++;
                    }
                    if (adj >= 3)
                        connected[gx, gz] = true;
                }
            }
        }

        private static void PickClosestRimPair(LakeBasin a, LakeBasin b, out GridPt rimA, out GridPt rimB)
        {
            rimA = new GridPt(a.CenterX, a.CenterZ);
            rimB = new GridPt(b.CenterX, b.CenterZ);
            float bestSq = float.MaxValue;

            var listA = a.RimCells.Count > 0 ? a.RimCells : a.Cells;
            var listB = b.RimCells.Count > 0 ? b.RimCells : b.Cells;

            int stepA = Math.Max(1, listA.Count / 24);
            int stepB = Math.Max(1, listB.Count / 24);

            for (int i = 0; i < listA.Count; i += stepA)
            {
                for (int j = 0; j < listB.Count; j += stepB)
                {
                    float dx = listA[i].X - listB[j].X;
                    float dz = listA[i].Z - listB[j].Z;
                    float sq = dx * dx + dz * dz;
                    if (sq < bestSq)
                    {
                        bestSq = sq;
                        rimA = listA[i];
                        rimB = listB[j];
                    }
                }
            }
        }

        private static GridPt PickRimClosestTo(LakeBasin lake, GridPt target)
        {
            var list = lake.RimCells.Count > 0 ? lake.RimCells : lake.Cells;
            GridPt best = new GridPt(lake.CenterX, lake.CenterZ);
            float bestSq = float.MaxValue;

            for (int i = 0; i < list.Count; i++)
            {
                float dx = list[i].X - target.X;
                float dz = list[i].Z - target.Z;
                float sq = dx * dx + dz * dz;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    best = list[i];
                }
            }

            return best;
        }

        private static bool AreBordersMostlyFlooded(bool[,] isWater, int w, int d)
        {
            int borderTotal = 0;
            int borderWet = 0;

            for (int gx = 0; gx < w; gx++)
            {
                borderTotal += 2;
                if (isWater[gx, 0]) borderWet++;
                if (isWater[gx, d - 1]) borderWet++;
            }
            for (int gz = 1; gz < d - 1; gz++)
            {
                borderTotal += 2;
                if (isWater[0, gz]) borderWet++;
                if (isWater[w - 1, gz]) borderWet++;
            }

            return borderTotal > 0 && (borderWet / (float)borderTotal) >= 0.55f;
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
