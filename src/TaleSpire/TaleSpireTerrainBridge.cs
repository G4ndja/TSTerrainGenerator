using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using DataModel;
using Runtime.Scripts;
using TSTerrainGenerator.Core;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace TSTerrainGenerator.TaleSpire
{
    /// <summary>
    /// Isolates interactions with TaleSpire's BoardSessionManager, DataModel.Board, BoardBuilder,
    /// SectorDownloadManager, BoardNavigationManager (Compass), SlabBuilderBoardTool, and CameraController
    /// for 2x2 procedural terrain + prop placement (up to 512x512 units).
    /// - Hard-locks world orientation to TaleSpire's board Compass (North/South/East/West), never camera yaw.
    /// - Reads real-time GPU ShaderStateManager slot headroom (out of 1,048,576 slots) to allow full 512x512 maps
    ///   while preventing Burst "Out of shader state slots :(" crashes.
    /// - Registers temporary SectorDownloadManager focus points and verifies zone load state before deleting/pasting
    ///   so far sectors (>256u) are never silently dropped during cleanup or placement.
    /// </summary>
    public static class TaleSpireTerrainBridge
    {
        public const int MaxEngineShaderSlots = ShaderStateManager.MAX_ELEMENT_COUNT - 1; // 1,048,575 usable slots
        public const int ShaderSlotSafetyMargin = 16384;
        public const int ChunkRuntimeShaderGuard = 2048;

        public const int SoftLiveAssetWarningThreshold = 420000;
        public const int HardLiveAssetSafetyLimit = 850000;
        public const int WaveObjectBudget = 32000; // Stabilize & flush ECS/GPU every ~32k objects (< 50k TaleSpire burst wall)

        private const int PostDeleteCooldownFrames = 6;
        private const int InterDeleteBatchCooldownFrames = 1;
        private const int DeleteSectorsPerTick = 3;
        private const int InterChunkCooldownSmallFrames = 2;
        private const int InterChunkCooldownLargeFrames = 3;
        private const int InterWaveCooldownFrames = 16;
        private const int MaxAreaLoadWaitFrames = 240;

        private struct PendingSlabChunk
        {
            public BuiltSlabV2Payload Payload;
            public float3 WorldMapPivot;
            public float3 LocalChunkOffset;
            public Bounds WorldChunkBounds;
            public byte CompassAngleI;
            public int ChunkIndex;
            public int TotalChunks;
            public int WaveIndex;
            public int TotalWaves;
        }

        private static readonly Queue<Bounds> PendingDeleteSectors = new Queue<Bounds>();
        private static readonly Queue<PendingSlabChunk> PendingChunks = new Queue<PendingSlabChunk>();
        private static readonly List<Bounds> _placedRegions = new List<Bounds>();
        private static readonly Stack<int> _placedAssetCountHistory = new Stack<int>();

        private static Bounds? _lastGeneratedWorldBounds;
        private static int _lastChunkCount = 1;
        private static int _cooldownFrames;
        private static int _areaLoadWaitFrames;
        private static int _estimatedLiveAssets;
        private static int _totalDeleteSectors;
        private static int _completedDeleteSectors;
        private static int _currentJobTotalAssets;
        private static int _currentJobPastedAssets;
        private static int _currentWavePastedAssets;

        private static Board _trackedBoardRef;
        private static string _trackedBoardId = string.Empty;
        private static FieldInfo _currentBoardInfoField;
        private static FieldInfo _boardInfoIdField;
        private static bool _boardInfoReflectionResolved;

        // Cached reflection for ShaderStateManager internal counters (_stateHead.Value & _holes count)
        private static bool _shaderSlotReflectionResolved;
        private static FieldInfo _ssmStateHeadField;
        private static FieldInfo _ssmHolesField;
        private static PropertyInfo _sharedIntValProp;
        private static FieldInfo _sharedIntValField;
        private static PropertyInfo _holesCountProp;

        // Cached reflection for SlabBuilderBoardTool cursor slab compass rotation lock
        private static bool _slabToolReflectionResolved;
        private static FieldInfo _slabToolInstanceField;
        private static FieldInfo _slabToolSlabField;

        // Active SectorDownloadManager focus point keeping far sectors (>256u) loaded during 384x384 / 512x512 ops
        private static readonly object FocusOwnerToken = new object();
        private static bool _hasActiveFocusHandle;
        private static SectorDownloadManager.FocusHandle _activeFocusHandle;

        public static Bounds? LastGeneratedWorldBounds => _lastGeneratedWorldBounds;
        public static bool HasPendingChunks => PendingDeleteSectors.Count > 0 || PendingChunks.Count > 0;
        public static int EstimatedLiveAssets => _estimatedLiveAssets;
        public static int TrackedRegionCount => _placedRegions.Count;
        public static Action<string> OnChunkProgressMessage;

        /// <summary>
        /// Queries TaleSpire's BoardNavigationManager for the current board's Compass North direction (in degrees)
        /// and snaps it to the nearest 90-degree cardinal step (0, 6, 12, 18 in TaleSpire's 15-degree encoding).
        /// Preview Top (+Z / North) is ALWAYS mapped to Compass North on the board, completely independent of camera yaw.
        /// </summary>
        public static byte GetCompassNorthAngleCode(out float snappedDegrees)
        {
            float rawNorthDeg = 0f;
            try
            {
                rawNorthDeg = BoardNavigationManager.CurrentNorthDirection;
                if (float.IsNaN(rawNorthDeg) || float.IsInfinity(rawNorthDeg))
                    rawNorthDeg = 0f;
            }
            catch
            {
                rawNorthDeg = 0f;
            }

            int quarterTurns = ((Mathf.RoundToInt(rawNorthDeg / 90f) % 4) + 4) % 4;
            snappedDegrees = quarterTurns * 90f;
            return (byte)(quarterTurns * 6);
        }

        /// <summary>
        /// Reads real-time used and free shader state slots from TaleSpire's DataModel.ShaderStateManager (1,048,575 max).
        /// </summary>
        public static bool TryQueryBoardShaderSlots(out int usedSlots, out int freeSlots, out int maxSlots)
        {
            usedSlots = _estimatedLiveAssets;
            maxSlots = MaxEngineShaderSlots;
            freeSlots = Math.Max(0, maxSlots - usedSlots);

            try
            {
                Board board = BoardSessionManager.HasInstance && BoardSessionManager.InBoard
                    ? BoardSessionManager.Board
                    : null;
                ShaderStateManager ssm = board?.BoardPresentation?.ShaderStateManager;
                if (ssm == null)
                    return false;

                if (!_shaderSlotReflectionResolved)
                {
                    _shaderSlotReflectionResolved = true;
                    Type ssmType = typeof(ShaderStateManager);
                    _ssmStateHeadField = ssmType.GetField("_stateHead", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    _ssmHolesField = ssmType.GetField("_holes", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

                    if (_ssmStateHeadField != null)
                    {
                        Type headType = _ssmStateHeadField.FieldType;
                        _sharedIntValProp = headType.GetProperty("Value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        _sharedIntValField = headType.GetField("_value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    }

                    if (_ssmHolesField != null)
                    {
                        Type holesType = _ssmHolesField.FieldType;
                        _holesCountProp = holesType.GetProperty("Count", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                                       ?? holesType.GetProperty("Length", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    }
                }

                if (_ssmStateHeadField == null)
                    return false;

                object headBox = _ssmStateHeadField.GetValue(ssm);
                if (headBox == null)
                    return false;

                int headVal = 1;
                if (_sharedIntValProp != null)
                    headVal = Convert.ToInt32(_sharedIntValProp.GetValue(headBox));
                else if (_sharedIntValField != null)
                    headVal = Convert.ToInt32(_sharedIntValField.GetValue(headBox));
                else
                    return false;

                int holeCount = 0;
                if (_ssmHolesField != null && _holesCountProp != null)
                {
                    object holesBox = _ssmHolesField.GetValue(ssm);
                    if (holesBox != null)
                        holeCount = Math.Max(0, Convert.ToInt32(_holesCountProp.GetValue(holesBox)));
                }

                headVal = Math.Clamp(headVal, 1, ShaderStateManager.MAX_ELEMENT_COUNT);
                int unallocatedTail = Math.Max(0, ShaderStateManager.MAX_ELEMENT_COUNT - headVal);
                freeSlots = Math.Clamp(unallocatedTail + holeCount, 0, MaxEngineShaderSlots);
                usedSlots = Math.Max(0, MaxEngineShaderSlots - freeSlots);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void EnsureStreamingFocusPoint(Bounds totalBounds)
        {
            try
            {
                ReleaseStreamingFocusPoint();
                Vector3 c = totalBounds.center;
                Vector3 ext = totalBounds.extents;
                float range = Mathf.Clamp(Mathf.Max(ext.x, ext.z) + 128f, 256f, 640f);
                _activeFocusHandle = SectorDownloadManager.RegisterFocusPoint(FocusOwnerToken, new float3(c.x, c.y, c.z), range);
                _hasActiveFocusHandle = true;
            }
            catch
            {
                _hasActiveFocusHandle = false;
            }
        }

        private static void ReleaseStreamingFocusPoint()
        {
            if (!_hasActiveFocusHandle)
                return;

            try
            {
                SectorDownloadManager.UnregisterFocusPoint(_activeFocusHandle);
            }
            catch
            {
            }
            finally
            {
                _hasActiveFocusHandle = false;
                _activeFocusHandle = default;
            }
        }

        private static bool IsAreaLoadedOrRequestLoad(Board board, Bounds worldBounds)
        {
            try
            {
                var tracker = board?.ModificationTracker;
                if (tracker == null)
                    return true;

                var minZone = BoardMath.ClampBaseBoardZoneCoord(new Bounce.Mathematics.short3(
                    (short)Mathf.FloorToInt(worldBounds.min.x / 16f),
                    (short)Mathf.FloorToInt(worldBounds.min.y / 16f),
                    (short)Mathf.FloorToInt(worldBounds.min.z / 16f)));

                var maxZone = BoardMath.ClampBaseBoardZoneCoord(new Bounce.Mathematics.short3(
                    (short)Mathf.CeilToInt(worldBounds.max.x / 16f),
                    (short)Mathf.CeilToInt(worldBounds.max.y / 16f),
                    (short)Mathf.CeilToInt(worldBounds.max.z / 16f)));

                return tracker.CheckIfIsAreaLoadedEnqueuingIfNot(minZone, maxZone);
            }
            catch
            {
                return true;
            }
        }

        private static string TryReadCurrentBoardId()
        {
            try
            {
                if (!BoardSessionManager.HasInstance || !BoardSessionManager.InBoard)
                    return string.Empty;

                if (!_boardInfoReflectionResolved)
                {
                    _boardInfoReflectionResolved = true;
                    _currentBoardInfoField = typeof(BoardSessionManager).GetField("CurrentBoardInfo");
                    if (_currentBoardInfoField != null)
                        _boardInfoIdField = _currentBoardInfoField.FieldType.GetField("Id");
                }

                if (_currentBoardInfoField != null && _boardInfoIdField != null)
                {
                    object infoObj = _currentBoardInfoField.GetValue(null);
                    if (infoObj != null)
                    {
                        object idObj = _boardInfoIdField.GetValue(infoObj);
                        return idObj != null ? idObj.ToString() : string.Empty;
                    }
                }
            }
            catch
            {
            }

            return string.Empty;
        }

        private static void SyncTrackedBoardSession()
        {
            try
            {
                Board currentBoard = BoardSessionManager.HasInstance && BoardSessionManager.InBoard
                    ? BoardSessionManager.Board
                    : null;

                string currentId = currentBoard != null ? TryReadCurrentBoardId() : string.Empty;

                if (!ReferenceEquals(currentBoard, _trackedBoardRef) ||
                    !string.Equals(currentId, _trackedBoardId, StringComparison.Ordinal))
                {
                    ReleaseStreamingFocusPoint();
                    _trackedBoardRef = currentBoard;
                    _trackedBoardId = currentId;
                    PendingDeleteSectors.Clear();
                    PendingChunks.Clear();
                    _placedRegions.Clear();
                    _placedAssetCountHistory.Clear();
                    _lastGeneratedWorldBounds = null;
                    _lastChunkCount = 1;
                    _estimatedLiveAssets = 0;
                    _cooldownFrames = 0;
                    _areaLoadWaitFrames = 0;
                    _totalDeleteSectors = 0;
                    _completedDeleteSectors = 0;
                    _currentJobTotalAssets = 0;
                    _currentJobPastedAssets = 0;
                    _currentWavePastedAssets = 0;
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// Cancels ONLY unpasted PendingChunks while preserving any queued PendingDeleteSectors so in-flight
        /// board cleanup is NEVER aborted mid-way when the user clicks Generate or Reset again.
        /// </summary>
        private static void CancelPendingPastedChunksOnly()
        {
            int unpastedAssets = 0;
            while (PendingChunks.Count > 0)
            {
                var c = PendingChunks.Dequeue();
                if (c.Payload != null)
                    unpastedAssets += c.Payload.AssetCount;
            }
            if (unpastedAssets > 0)
                _estimatedLiveAssets = Math.Max(0, _estimatedLiveAssets - unpastedAssets);

            _currentJobTotalAssets = 0;
            _currentJobPastedAssets = 0;
            _currentWavePastedAssets = 0;
            _areaLoadWaitFrames = 0;
        }

        private static void ClearAllQueuesOnBoardLoss()
        {
            ReleaseStreamingFocusPoint();
            PendingDeleteSectors.Clear();
            _totalDeleteSectors = 0;
            _completedDeleteSectors = 0;
            CancelPendingPastedChunksOnly();
        }

        public static bool IsInBoardAndGm(out string statusMessage)
        {
            try
            {
                if (!BoardSessionManager.HasInstance || !BoardSessionManager.InBoard || BoardSessionManager.Board == null)
                {
                    statusMessage = Loc.Tr("Open a Board in TaleSpire first.", "Откройте доску (Board) в TaleSpire.");
                    return false;
                }

                if (!LocalClient.HasInstance || !LocalClient.IsInGmMode)
                {
                    statusMessage = Loc.Tr("Switch to GM Mode (Tab) to generate terrain.", "Включите режим Мастера (GM Mode / Tab).");
                    return false;
                }

                statusMessage = Loc.Tr("Ready to generate on board.", "Готово к генерации на доске.");
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = Loc.Tr($"Waiting for board ({ex.Message}).", $"Ожидание доски ({ex.Message}).");
                return false;
            }
        }

        public static Vector3 GetCameraFocusGridAligned()
        {
            try
            {
                if (CameraController.HasInstance)
                {
                    Vector3 camPivot = CameraController.ControllerPosition;
                    float y = CameraController.CameraPlaneHeight;
                    return new Vector3(
                        SnapToGridStep(camPivot.x, 2f),
                        SnapToGridStep(y, 0.5f),
                        SnapToGridStep(camPivot.z, 2f));
                }
            }
            catch
            {
            }

            return Vector3.zero;
        }

        public static float SnapToGridStep(float value, float step)
        {
            if (step <= 1e-4f)
                return value;
            return Mathf.Round(value / step) * step;
        }

        /// <summary>
        /// Computes the world-space pivot (where local terrain (0, 0, 0) = South-West corner of preview maps to)
        /// and exact world AABB Bounds for the compass-locked orientation q.
        /// Completely independent of camera look direction!
        /// </summary>
        public static void ResolveCompassLockedPlacement(
            TerrainGenSettings settings,
            float worldWidthUnits,
            float worldDepthUnits,
            float maxWorldHeightUnits,
            out byte compassAngleI,
            out quaternion compassRot,
            out float3 worldMapPivot,
            out Bounds worldBounds)
        {
            compassAngleI = GetCompassNorthAngleCode(out _);
            compassRot = AssetMath.DecodeAngleToQuaternion(compassAngleI);

            float3 localHalf = new float3(worldWidthUnits * 0.5f, 0f, worldDepthUnits * 0.5f);
            float3 rotatedHalf = math.mul(compassRot, localHalf);

            if (settings.PlaceAtCameraCenter)
            {
                Vector3 center = GetCameraFocusGridAligned();
                worldMapPivot = new float3(
                    SnapToGridStep(center.x - rotatedHalf.x, 2f),
                    SnapToGridStep(center.y, 0.5f),
                    SnapToGridStep(center.z - rotatedHalf.z, 2f));
            }
            else
            {
                // Custom origin specifies the South-West (0,0) corner when North=0, or rotated corner around center
                worldMapPivot = new float3(
                    SnapToGridStep(settings.CustomOriginX, 2f),
                    SnapToGridStep(settings.CustomOriginY, 0.5f),
                    SnapToGridStep(settings.CustomOriginZ, 2f));
            }

            float topY = Mathf.Max(8f, maxWorldHeightUnits + 8f);
            float3 c00 = worldMapPivot;
            float3 c10 = worldMapPivot + math.mul(compassRot, new float3(worldWidthUnits, 0f, 0f));
            float3 c01 = worldMapPivot + math.mul(compassRot, new float3(0f, 0f, worldDepthUnits));
            float3 c11 = worldMapPivot + math.mul(compassRot, new float3(worldWidthUnits, topY, worldDepthUnits));
            float3 minPt = math.min(math.min(c00, c10), math.min(c01, c11)) - new float3(2.5f, 2.5f, 2.5f);
            float3 maxPt = math.max(math.max(c00, c10), math.max(c01, c11)) + new float3(2.5f, topY + 12.0f, 2.5f);

            worldBounds = new Bounds();
            worldBounds.SetMinMax(new Vector3(minPt.x, minPt.y, minPt.z), new Vector3(maxPt.x, maxPt.y, maxPt.z));
        }

        public static bool TryPlaceTerrainOnBoard(
            TerrainGenerationResult terrain,
            TerrainGenSettings settings,
            ManualLogSource logger,
            out string statusMessage)
        {
            SyncTrackedBoardSession();

            if (!IsInBoardAndGm(out statusMessage))
                return false;

            if (terrain == null || terrain.TotalPlaceableCount == 0)
            {
                statusMessage = Loc.Tr("No tiles to place.", "Нет тайлов для размещения.");
                return false;
            }

            try
            {
                int incomingAssets = terrain.TotalPlaceableCount;

                // Cancel only unpasted chunks from any interrupted build; NEVER cancel queued delete sectors!
                CancelPendingPastedChunksOnly();

                if (TryQueryBoardShaderSlots(out int usedSlots, out int freeSlots, out int maxSlots))
                {
                    if (incomingAssets + ShaderSlotSafetyMargin > maxSlots)
                    {
                        statusMessage = Loc.Tr(
                            $"Map ({incomingAssets:N0} obj.) exceeds TaleSpire's render buffer ({maxSlots:N0}). Lower height or pick \"Eco (≤2)\".",
                            $"Карта ({incomingAssets:N0} об.) превышает буфер рендера TaleSpire ({maxSlots:N0}). Снизьте высоту или выберите «Эко (≤2)».");
                        logger?.LogWarning(statusMessage);
                        return false;
                    }

                    // Note: When >50 chunks are pasted, TaleSpire's 50-op ClientHistory automatically evicts older deleted regions;
                    // for smaller builds or heavily accumulated history, check immediate slot availability.
                    int estChunkCount = Math.Max(1, incomingAssets / 1400);
                    bool willEvictDeletedHistory = settings.ClearTargetAreaBeforePlace && estChunkCount > 52;
                    if (!willEvictDeletedHistory && incomingAssets + ShaderSlotSafetyMargin > freeSlots)
                    {
                        statusMessage = (!settings.ClearTargetAreaBeforePlace && _placedRegions.Count > 0)
                            ? Loc.Tr(
                                $"{freeSlots:N0} render slots free, need {incomingAssets:N0}. Click \"🗑 Clear\" or enable auto-clear in \"Layers\".",
                                $"Свободно {freeSlots:N0} слотов рендера, нужно {incomingAssets:N0}. Нажмите «🗑 Сброс» или включите авто-очистку в «Слои».")
                            : Loc.Tr(
                                $"TaleSpire history buffer is full ({freeSlots:N0} / {maxSlots:N0} free, need {incomingAssets:N0}). Re-enter the board or lower detail density.",
                                $"Буфер истории TaleSpire заполнен (свободно {freeSlots:N0} из {maxSlots:N0}, нужно {incomingAssets:N0}). Перезайдите на доску или снизьте плотность деталей.");
                        logger?.LogWarning(statusMessage);
                        return false;
                    }
                }
                else
                {
                    int projectedAssets = settings.ClearTargetAreaBeforePlace
                        ? incomingAssets
                        : (_estimatedLiveAssets + incomingAssets);

                    if (projectedAssets > HardLiveAssetSafetyLimit)
                    {
                        statusMessage = incomingAssets > HardLiveAssetSafetyLimit
                            ? Loc.Tr(
                                $"Map ({incomingAssets:N0} obj.) exceeds safety limit ({HardLiveAssetSafetyLimit:N0}). Lower detail density (\"Eco ≤2\").",
                                $"Карта ({incomingAssets:N0} об.) превышает безопасный предел ({HardLiveAssetSafetyLimit:N0}). Снизьте плотность деталей («Эко ≤2»).")
                            : Loc.Tr(
                                $"Board already has ~{_estimatedLiveAssets:N0} obj. (+{incomingAssets:N0}). Click \"🗑 Clear\" before generating.",
                                $"На доске уже ~{_estimatedLiveAssets:N0} об. (+{incomingAssets:N0}). Нажмите «🗑 Сброс» перед генерацией.");
                        logger?.LogWarning(statusMessage);
                        return false;
                    }
                }

                if (!BoardBuilder.InBuilderMode)
                    BoardBuilder.SetMode(true);

                ResolveCompassLockedPlacement(
                    settings,
                    terrain.WorldWidthUnits,
                    terrain.WorldDepthUnits,
                    terrain.MaxWorldHeightUnits,
                    out byte compassAngleI,
                    out quaternion compassRot,
                    out float3 worldMapPivot,
                    out Bounds worldBounds);

                Bounds combinedFocusBounds = worldBounds;

                if (settings.ClearTargetAreaBeforePlace)
                {
                    for (int i = 0; i < _placedRegions.Count; i++)
                    {
                        combinedFocusBounds.Encapsulate(_placedRegions[i]);
                        EnqueueSectorSubBounds(_placedRegions[i]);
                    }

                    _placedRegions.Clear();
                    _placedAssetCountHistory.Clear();
                    _estimatedLiveAssets = 0;

                    EnqueueSectorSubBounds(worldBounds);
                }

                List<BuiltSlabV2Payload> chunks = SlabV2Builder.BuildChunkedSlabs(terrain.PlacedTiles, terrain.Props);
                if (chunks.Count == 0)
                {
                    statusMessage = Loc.Tr("Failed to build V2 Slab payload.", "Не удалось собрать V2 Slab буфер.");
                    return false;
                }

                // Order chunks radially from the center of the terrain outward so the area around the camera
                // appears first and expands smoothly toward the horizon!
                float halfLocalX = terrain.WorldWidthUnits * 0.5f;
                float halfLocalZ = terrain.WorldDepthUnits * 0.5f;
                chunks.Sort((a, b) =>
                {
                    float dax = a.CenterX - halfLocalX, daz = a.CenterZ - halfLocalZ;
                    float dbx = b.CenterX - halfLocalX, dbz = b.CenterZ - halfLocalZ;
                    float da = dax * dax + daz * daz;
                    float db = dbx * dbx + dbz * dbz;
                    return da.CompareTo(db);
                });

                int totalWaves = Math.Max(1, (incomingAssets + WaveObjectBudget - 1) / WaveObjectBudget);
                int runningAssets = 0;

                for (int i = 0; i < chunks.Count; i++)
                {
                    var chunk = chunks[i];
                    int waveIdx = Math.Clamp((runningAssets / WaveObjectBudget) + 1, 1, totalWaves);
                    runningAssets += chunk.AssetCount;

                    float3 localOffset = new float3(chunk.OffsetX, chunk.OffsetY, chunk.OffsetZ);
                    float3 localCenter = new float3(chunk.CenterX, chunk.OffsetY + 4f, chunk.CenterZ);
                    float3 worldChunkCenter = worldMapPivot + math.mul(compassRot, localCenter);
                    var chunkBounds = new Bounds(
                        new Vector3(worldChunkCenter.x, worldChunkCenter.y, worldChunkCenter.z),
                        new Vector3(64f, 32f, 64f));

                    PendingChunks.Enqueue(new PendingSlabChunk
                    {
                        Payload = chunk,
                        WorldMapPivot = worldMapPivot,
                        LocalChunkOffset = localOffset,
                        WorldChunkBounds = chunkBounds,
                        CompassAngleI = compassAngleI,
                        ChunkIndex = i + 1,
                        TotalChunks = chunks.Count,
                        WaveIndex = waveIdx,
                        TotalWaves = totalWaves
                    });
                }

                EnsureStreamingFocusPoint(combinedFocusBounds);

                _totalDeleteSectors = PendingDeleteSectors.Count;
                _completedDeleteSectors = 0;
                _currentJobTotalAssets = incomingAssets;
                _currentJobPastedAssets = 0;
                _currentWavePastedAssets = 0;
                _areaLoadWaitFrames = 0;

                _placedRegions.Add(worldBounds);
                _placedAssetCountHistory.Push(incomingAssets);
                _lastGeneratedWorldBounds = worldBounds;
                _lastChunkCount = chunks.Count;
                _estimatedLiveAssets += incomingAssets;

                _cooldownFrames = _totalDeleteSectors > 0 ? 1 : 2;

                string propInfo = terrain.TotalPropCount > 0
                    ? Loc.Tr($" + {terrain.TotalPropCount:N0} props", $" + {terrain.TotalPropCount:N0} дет.")
                    : string.Empty;

                statusMessage = totalWaves > 1
                    ? Loc.Tr(
                        $"Streaming {terrain.WorldWidthUnits:0}×{terrain.WorldDepthUnits:0} ({totalWaves} waves, {chunks.Count} chunks, {incomingAssets:N0} obj.)...",
                        $"Поэтапная постройка {terrain.WorldWidthUnits:0}×{terrain.WorldDepthUnits:0} ({totalWaves} волн, {chunks.Count} секц., {incomingAssets:N0} об.)...")
                    : Loc.Tr(
                        $"Placing {terrain.WorldWidthUnits:0}×{terrain.WorldDepthUnits:0} ({chunks.Count} chunks, {terrain.TotalPlacedTileCount:N0} tiles{propInfo})...",
                        $"Размещение {terrain.WorldWidthUnits:0}×{terrain.WorldDepthUnits:0} ({chunks.Count} секц., {terrain.TotalPlacedTileCount:N0} тайл.{propInfo})...");

                logger?.LogInfo(statusMessage + $" [CompassAngleI={compassAngleI}, DeleteSectors={_totalDeleteSectors}]");
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogError($"Failed to place generated terrain on board: {ex}");
                statusMessage = Loc.Tr($"Placement error: {ex.Message}", $"Ошибка размещения: {ex.Message}");
                return false;
            }
        }

        private static void EnqueueSectorSubBounds(Bounds worldBounds)
        {
            Vector3 min = worldBounds.min;
            Vector3 max = worldBounds.max;
            const float maxStepXZ = 64f;

            Bounds[] existing = PendingDeleteSectors.Count > 0 ? PendingDeleteSectors.ToArray() : Array.Empty<Bounds>();

            for (float x0 = min.x; x0 < max.x - 0.05f; x0 += maxStepXZ)
            {
                float x1 = Mathf.Min(max.x, x0 + maxStepXZ);
                for (float z0 = min.z; z0 < max.z - 0.05f; z0 += maxStepXZ)
                {
                    float z1 = Mathf.Min(max.z, z0 + maxStepXZ);
                    var subBounds = new Bounds();
                    subBounds.SetMinMax(new Vector3(x0, min.y, z0), new Vector3(x1, max.y, z1));

                    bool duplicate = false;
                    for (int i = 0; i < existing.Length; i++)
                    {
                        if ((existing[i].center - subBounds.center).sqrMagnitude < 4f &&
                            (existing[i].size - subBounds.size).sqrMagnitude < 4f)
                        {
                            duplicate = true;
                            break;
                        }
                    }

                    if (!duplicate)
                        PendingDeleteSectors.Enqueue(subBounds);
                }
            }
        }

        private static void TryLockHandSlabToCompass()
        {
            try
            {
                if (!_slabToolReflectionResolved)
                {
                    _slabToolReflectionResolved = true;
                    Type toolType = typeof(SlabBuilderBoardTool);
                    _slabToolInstanceField = toolType.GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    _slabToolSlabField = toolType.GetField("_slab", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                }

                object inst = _slabToolInstanceField?.GetValue(null);
                if (inst != null && _slabToolSlabField?.GetValue(inst) is Slab slab)
                {
                    GetCompassNorthAngleCode(out float snappedNorthDeg);
                    slab.SetRotation(Quaternion.Euler(0f, snappedNorthDeg, 0f));
                }
            }
            catch
            {
            }
        }

        public static bool TrySpawnTerrainToHand(
            TerrainGenerationResult terrain,
            ManualLogSource logger,
            out string statusMessage)
        {
            SyncTrackedBoardSession();

            if (!IsInBoardAndGm(out statusMessage))
                return false;

            if (terrain == null || terrain.TotalPlaceableCount == 0)
            {
                statusMessage = Loc.Tr("No tiles to spawn as Slab.", "Нет тайлов для создания Slab.");
                return false;
            }

            try
            {
                if (terrain.TotalPlaceableCount > 45000)
                {
                    statusMessage = Loc.Tr(
                        "Terrain (>45k obj.) is too large for cursor hand. Click \"⚡ Generate on Board\".",
                        "Ландшафт (>45k об.) велик для курсора. Нажмите «⚡ Сгенерировать на стол».");
                    return false;
                }

                var payload = SlabV2Builder.BuildSingleSlab(terrain.PlacedTiles, terrain.Props);
                if (payload.CompressedGZipBytes.Length > SlabV2Builder.MaxCompressedSlabBytes)
                {
                    statusMessage = Loc.Tr(
                        $"Slab ({payload.CompressedGZipBytes.Length / 1024f:0.1} KB > 30 KB) is too large for cursor. Click \"⚡ Generate on Board\".",
                        $"Слэб ({payload.CompressedGZipBytes.Length / 1024f:0.1} КБ > 30 КБ) велик для курсора. Нажмите «⚡ Сгенерировать на стол».");
                    return false;
                }

                if (!BoardBuilder.InBuilderMode)
                    BoardBuilder.SetMode(true);

                var nativeBytes = new NativeArray<byte>(payload.CompressedGZipBytes, Allocator.Temp);
                try
                {
                    SlabBuilderBoardTool.SpawnSlab(nativeBytes);
                }
                finally
                {
                    if (nativeBytes.IsCreated)
                        nativeBytes.Dispose();
                }

                TryLockHandSlabToCompass();

                string propInfo = terrain.TotalPropCount > 0
                    ? Loc.Tr($" + {terrain.TotalPropCount} props", $" + {terrain.TotalPropCount} дет.")
                    : string.Empty;
                statusMessage = Loc.Tr(
                    $"Compass-locked Slab in hand ({terrain.TotalPlacedTileCount} tiles{propInfo}). Left-click on board to place.",
                    $"Slab на курсоре по компасу ({terrain.TotalPlacedTileCount} тайл.{propInfo}). Кликните ЛКМ на столе.");
                logger?.LogInfo(statusMessage);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogError($"Failed to spawn terrain slab to hand: {ex}");
                statusMessage = Loc.Tr($"Hand Slab error: {ex.Message}", $"Ошибка Slab на курсор: {ex.Message}");
                return false;
            }
        }

        public static bool TryCopySlabCodeToClipboard(
            TerrainGenerationResult terrain,
            ManualLogSource logger,
            out string statusMessage)
        {
            if (terrain == null || terrain.TotalPlaceableCount == 0)
            {
                statusMessage = Loc.Tr("No tiles to export as Slab code.", "Нет тайлов для экспорта в код Slab.");
                return false;
            }

            try
            {
                if (terrain.TotalPlaceableCount > 45000)
                {
                    statusMessage = Loc.Tr(
                        "Map (>45k obj.) is too large for a single text Slab. Click \"⚡ Generate on Board\".",
                        "Карта (>45k об.) велика для одиночного текстового Slab. Нажмите «⚡ Сгенерировать на стол».");
                    return false;
                }

                var payload = SlabV2Builder.BuildSingleSlab(terrain.PlacedTiles, terrain.Props);
                string code = payload.ToMarkdownSlabCode();
                GUIUtility.systemCopyBuffer = code;

                if (payload.CompressedGZipBytes.Length > SlabV2Builder.MaxCompressedSlabBytes)
                {
                    statusMessage = Loc.Tr(
                        $"Slab code copied ({payload.CompressedGZipBytes.Length / 1024f:0.1} KB > 30 KB TaleSpire clipboard limit).",
                        $"Код скопирован ({payload.CompressedGZipBytes.Length / 1024f:0.1} КБ > 30 КБ лимита буфера TaleSpire).");
                }
                else
                {
                    string propInfo = terrain.TotalPropCount > 0
                        ? Loc.Tr($" + {terrain.TotalPropCount} props", $" + {terrain.TotalPropCount} дет.")
                        : string.Empty;
                    statusMessage = Loc.Tr(
                        $"Slab code copied ({terrain.TotalPlacedTileCount} tiles{propInfo}, {payload.CompressedGZipBytes.Length / 1024f:0.1} KB). Paste with Ctrl+V.",
                        $"Код Slab скопирован ({terrain.TotalPlacedTileCount} тайл.{propInfo}, {payload.CompressedGZipBytes.Length / 1024f:0.1} КБ). Вставьте через Ctrl+V.");
                }

                logger?.LogInfo(statusMessage);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogError($"Failed to copy slab code to clipboard: {ex}");
                statusMessage = Loc.Tr($"Copy Slab error: {ex.Message}", $"Ошибка копирования Slab: {ex.Message}");
                return false;
            }
        }

        public static bool TryUndo(ManualLogSource logger, out string statusMessage)
        {
            SyncTrackedBoardSession();

            if (!IsInBoardAndGm(out statusMessage))
                return false;

            try
            {
                CancelPendingPastedChunksOnly();

                int steps = Math.Clamp(_lastChunkCount, 1, 256);
                for (int i = 0; i < steps; i++)
                    BoardBuilder.Undo();

                _lastChunkCount = 1;
                if (_placedAssetCountHistory.Count > 0)
                {
                    int popped = _placedAssetCountHistory.Pop();
                    _estimatedLiveAssets = Math.Max(0, _estimatedLiveAssets - popped);
                }
                if (_placedRegions.Count > 0)
                    _placedRegions.RemoveAt(_placedRegions.Count - 1);
                _lastGeneratedWorldBounds = _placedRegions.Count > 0
                    ? _placedRegions[_placedRegions.Count - 1]
                    : (Bounds?)null;

                statusMessage = steps > 1
                    ? Loc.Tr($"Reverted last terrain ({steps} Undo chunks).", $"Выполнен откат последнего ландшафта ({steps} секций Undo).")
                    : Loc.Tr("Reverted last action (Undo).", "Выполнен откат последнего действия (Undo).");
                logger?.LogInfo(statusMessage);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogWarning($"Undo failed: {ex.Message}");
                statusMessage = Loc.Tr($"Undo error: {ex.Message}", $"Ошибка Undo: {ex.Message}");
                return false;
            }
        }

        public static bool TryClearLastGeneratedArea(ManualLogSource logger, out string statusMessage)
        {
            SyncTrackedBoardSession();

            if (!IsInBoardAndGm(out statusMessage))
                return false;

            // Cancel any in-flight chunk placement first, but KEEP any already-queued PendingDeleteSectors!
            CancelPendingPastedChunksOnly();

            if (_placedRegions.Count == 0 && !_lastGeneratedWorldBounds.HasValue && PendingDeleteSectors.Count == 0)
            {
                statusMessage = Loc.Tr("No generated terrain region recorded.", "Нет сохранённой области генерации.");
                return false;
            }

            if (!BoardBuilder.InBuilderMode)
                BoardBuilder.SetMode(true);

            Bounds? focusBounds = null;

            if (_placedRegions.Count > 0)
            {
                for (int i = 0; i < _placedRegions.Count; i++)
                {
                    Bounds b = _placedRegions[i];
                    focusBounds = focusBounds.HasValue ? EncapsulateCopy(focusBounds.Value, b) : b;
                    EnqueueSectorSubBounds(b);
                }
            }
            else if (_lastGeneratedWorldBounds.HasValue)
            {
                focusBounds = _lastGeneratedWorldBounds.Value;
                EnqueueSectorSubBounds(_lastGeneratedWorldBounds.Value);
            }

            if (!focusBounds.HasValue && PendingDeleteSectors.Count > 0)
            {
                foreach (var b in PendingDeleteSectors)
                    focusBounds = focusBounds.HasValue ? EncapsulateCopy(focusBounds.Value, b) : b;
            }

            if (focusBounds.HasValue)
                EnsureStreamingFocusPoint(focusBounds.Value);

            _placedRegions.Clear();
            _placedAssetCountHistory.Clear();
            _lastGeneratedWorldBounds = null;
            _estimatedLiveAssets = 0;

            _totalDeleteSectors = _completedDeleteSectors + PendingDeleteSectors.Count;
            _cooldownFrames = 1;
            _areaLoadWaitFrames = 0;

            statusMessage = PendingDeleteSectors.Count > 4
                ? Loc.Tr(
                    $"Clearing terrain sectors ({PendingDeleteSectors.Count} sectors remaining)...",
                    $"Поэтапная очистка области ландшафта (осталось {PendingDeleteSectors.Count} секторов)...")
                : Loc.Tr(
                    "Clearing generated terrain area...",
                    "Очистка области сгенерированного ландшафта...");
            logger?.LogInfo(statusMessage);
            return true;
        }

        private static Bounds EncapsulateCopy(Bounds a, Bounds b)
        {
            a.Encapsulate(b);
            return a;
        }

        public static bool TryDeleteAssetsInBounds(Bounds worldBounds, ManualLogSource logger)
        {
            try
            {
                var board = BoardSessionManager.Board;
                if (board == null)
                    return false;

                LinkedSelection sel = BoardBuilder.MakeSelectionAtPointInTime(worldBounds);
                BoardBuilder.DeleteAssetsInSelection(sel);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogWarning($"Failed to delete assets in bounds: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Called every Unity Update() to stream staged sector deletions and multi-wave V2 Slab chunks smoothly
        /// while ensuring far sectors (>256u) are loaded in memory before issuing Board ops.
        /// </summary>
        public static void Tick(ManualLogSource logger)
        {
            SyncTrackedBoardSession();

            if (PendingDeleteSectors.Count == 0 && PendingChunks.Count == 0)
            {
                if (_hasActiveFocusHandle)
                    ReleaseStreamingFocusPoint();
                return;
            }

            var board = BoardSessionManager.Board;
            if (board == null)
            {
                ClearAllQueuesOnBoardLoss();
                return;
            }

            // Wait until Board.LocalOps has completely drained before issuing the next staged operation
            if (board.LocalOps != null && board.LocalOps.Count > 0)
                return;

            if (_cooldownFrames > 0)
            {
                _cooldownFrames--;
                return;
            }

            // Phase 1: Staged Sector Cleanup (verifying each sector is loaded so DumbLocalMessageQueue never drops it!)
            if (PendingDeleteSectors.Count > 0)
            {
                int batch = 0;
                while (PendingDeleteSectors.Count > 0 && batch < DeleteSectorsPerTick)
                {
                    Bounds nextSub = PendingDeleteSectors.Peek();
                    if (!IsAreaLoadedOrRequestLoad(board, nextSub) && _areaLoadWaitFrames < MaxAreaLoadWaitFrames)
                    {
                        _areaLoadWaitFrames++;
                        if (_areaLoadWaitFrames % 15 == 1)
                            OnChunkProgressMessage?.Invoke(Loc.Tr(
                                $"Loading far sectors for cleanup ({_completedDeleteSectors}/{_totalDeleteSectors})...",
                                $"Подгрузка дальних секторов для очистки ({_completedDeleteSectors}/{_totalDeleteSectors})..."));
                        return;
                    }

                    _areaLoadWaitFrames = 0;
                    PendingDeleteSectors.Dequeue();
                    TryDeleteAssetsInBounds(nextSub, logger);
                    _completedDeleteSectors++;
                    batch++;
                }

                if (PendingDeleteSectors.Count > 0)
                {
                    _cooldownFrames = InterDeleteBatchCooldownFrames;
                    if (_totalDeleteSectors >= 4)
                        OnChunkProgressMessage?.Invoke(Loc.Tr(
                            $"Clearing previous terrain: sector {_completedDeleteSectors}/{_totalDeleteSectors}...",
                            $"Очистка старого ландшафта: сектор {_completedDeleteSectors}/{_totalDeleteSectors}..."));
                }
                else
                {
                    _cooldownFrames = PostDeleteCooldownFrames;
                    if (PendingChunks.Count == 0)
                    {
                        ReleaseStreamingFocusPoint();
                        OnChunkProgressMessage?.Invoke(Loc.Tr(
                            "Terrain area completely cleared.",
                            "Область ландшафта полностью очищена."));
                    }
                }
                return;
            }

            // Phase 2: Smooth Multi-Wave Compass-Locked V2 Slab Streaming
            PendingSlabChunk peekChunk = PendingChunks.Peek();
            if (!IsAreaLoadedOrRequestLoad(board, peekChunk.WorldChunkBounds) && _areaLoadWaitFrames < MaxAreaLoadWaitFrames)
            {
                _areaLoadWaitFrames++;
                if (_areaLoadWaitFrames % 15 == 1)
                    OnChunkProgressMessage?.Invoke(Loc.Tr(
                        $"Loading board sector before placement ({peekChunk.ChunkIndex}/{peekChunk.TotalChunks})...",
                        $"Подгрузка сектора карты перед постройкой ({peekChunk.ChunkIndex}/{peekChunk.TotalChunks})..."));
                return;
            }
            _areaLoadWaitFrames = 0;

            if (ProcessNextPendingChunk(logger, out string err))
            {
                if (PendingChunks.Count == 0)
                {
                    ReleaseStreamingFocusPoint();
                    OnChunkProgressMessage?.Invoke(Loc.Tr(
                        $"Generation complete: placed {_currentJobTotalAssets:N0} objects (compass-aligned).",
                        $"Генерация завершена: размещено {_currentJobTotalAssets:N0} об. (строго по компасу)."));
                }
            }
            else
            {
                CancelPendingPastedChunksOnly();
                ReleaseStreamingFocusPoint();
                OnChunkProgressMessage?.Invoke(err);
            }
        }

        private static bool ProcessNextPendingChunk(ManualLogSource logger, out string error)
        {
            error = string.Empty;
            if (PendingChunks.Count == 0)
                return true;

            var board = BoardSessionManager.Board;
            if (board == null)
            {
                CancelPendingPastedChunksOnly();
                error = Loc.Tr("Board is not active.", "Доска не активна.");
                return false;
            }

            PendingSlabChunk chunk = PendingChunks.Peek();
            int chunkAssets = chunk.Payload != null ? chunk.Payload.AssetCount : 0;

            // Real-time Burst crash guard: stop gracefully BEFORE ShaderStateManager hits 1,048,576!
            if (TryQueryBoardShaderSlots(out _, out int freeSlots, out int maxSlots) &&
                freeSlots < chunkAssets + ChunkRuntimeShaderGuard)
            {
                error = Loc.Tr(
                    $"Stopped at chunk {chunk.ChunkIndex}/{chunk.TotalChunks}: TaleSpire slot buffer full ({maxSlots:N0}). Re-enter the board to free cache.",
                    $"Остановлено на секции {chunk.ChunkIndex}/{chunk.TotalChunks}: буфер слотов TaleSpire заполнен ({maxSlots:N0}). Перезайдите на доску для очистки кэша.");
                logger?.LogWarning(error);
                return false;
            }

            PendingChunks.Dequeue();

            var nativeBytes = new NativeArray<byte>(chunk.Payload.CompressedGZipBytes, Allocator.Temp);
            try
            {
                PushToTsClipboardResult pushRes = board.PushDataToTsClipboard(nativeBytes, out Copied copied);
                if (pushRes != PushToTsClipboardResult.Success || copied == null)
                {
                    _estimatedLiveAssets = Math.Max(0, _estimatedLiveAssets - chunkAssets);
                    error = Loc.Tr(
                        $"TaleSpire rejected Slab buffer (chunk {chunk.ChunkIndex}/{chunk.TotalChunks}): {pushRes}",
                        $"TaleSpire отклонил буфер Slab (секция {chunk.ChunkIndex}/{chunk.TotalChunks}): {pushRes}");
                    logger?.LogError(error);
                    return false;
                }

                quaternion compassRot = AssetMath.DecodeAngleToQuaternion(chunk.CompassAngleI);
                float3 localOrigin = chunk.LocalChunkOffset + copied.RoughBoundsInfo.Origin;
                float3 pastePos = chunk.WorldMapPivot + math.mul(compassRot, localOrigin);

                board.PasteCopied(pastePos, chunk.CompassAngleI, 0UL);

                _currentJobPastedAssets += chunkAssets;
                _currentWavePastedAssets += chunkAssets;

                // Insert a wave stabilization pause every ~32,000 objects so TaleSpire flushes ECS/GPU batches cleanly
                if (_currentWavePastedAssets >= WaveObjectBudget && PendingChunks.Count > 0)
                {
                    _currentWavePastedAssets = 0;
                    _cooldownFrames = InterWaveCooldownFrames;
                }
                else
                {
                    _cooldownFrames = _currentJobTotalAssets > 40000
                        ? InterChunkCooldownLargeFrames
                        : InterChunkCooldownSmallFrames;
                }

                if (chunk.TotalChunks > 1 && PendingChunks.Count > 0)
                {
                    int pct = _currentJobTotalAssets > 0
                        ? Mathf.Clamp(Mathf.RoundToInt(_currentJobPastedAssets * 100f / _currentJobTotalAssets), 1, 99)
                        : Mathf.RoundToInt(chunk.ChunkIndex * 100f / chunk.TotalChunks);

                    string waveText = chunk.TotalWaves > 1
                        ? Loc.Tr($"Wave {chunk.WaveIndex}/{chunk.TotalWaves} • ", $"Этап {chunk.WaveIndex}/{chunk.TotalWaves} • ")
                        : string.Empty;

                    OnChunkProgressMessage?.Invoke(Loc.Tr(
                        $"{waveText}Chunk {chunk.ChunkIndex}/{chunk.TotalChunks} ({pct}% — {_currentJobPastedAssets:N0} / {_currentJobTotalAssets:N0} obj.)...",
                        $"{waveText}Секция {chunk.ChunkIndex}/{chunk.TotalChunks} ({pct}% — {_currentJobPastedAssets:N0} / {_currentJobTotalAssets:N0} об.)..."));
                }

                return true;
            }
            finally
            {
                if (nativeBytes.IsCreated)
                    nativeBytes.Dispose();
            }
        }
    }
}
