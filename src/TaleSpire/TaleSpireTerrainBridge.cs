using System;
using System.Collections.Generic;
using BepInEx.Logging;
using DataModel;
using TSTerrainGenerator.Core;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace TSTerrainGenerator.TaleSpire
{
    /// <summary>
    /// Isolates interactions with TaleSpire's BoardSessionManager, DataModel.Board, BoardBuilder,
    /// SlabBuilderBoardTool, and CameraController for 2x2 procedural terrain + prop placement (up to 512x512 units).
    /// Implements staged sector cleanup and smooth multi-wave center-outward V2 Slab streaming so maps far exceeding
    /// TaleSpire's 50,000 single-batch object ceiling (100k-200k+ objects) place smoothly without frame freezes or Burst aborts.
    /// </summary>
    public static class TaleSpireTerrainBridge
    {
        public const int SoftLiveAssetWarningThreshold = 135000;
        public const int HardLiveAssetSafetyLimit = 225000;
        public const int WaveObjectBudget = 32000;       // Stabilize & flush ECS/GPU every ~32k objects (< 50k TaleSpire burst wall)

        private const int PostDeleteCooldownFrames = 6;
        private const int InterDeleteBatchCooldownFrames = 1;
        private const int DeleteSectorsPerTick = 3;
        private const int InterChunkCooldownSmallFrames = 2;
        private const int InterChunkCooldownLargeFrames = 3;
        private const int InterWaveCooldownFrames = 18;

        private struct PendingSlabChunk
        {
            public BuiltSlabV2Payload Payload;
            public float3 TargetCornerWorldOrigin;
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
        private static int _estimatedLiveAssets;
        private static int _totalDeleteSectors;
        private static int _completedDeleteSectors;
        private static int _currentJobTotalAssets;
        private static int _currentJobPastedAssets;
        private static int _currentWavePastedAssets;
        private static Board _trackedBoardRef;
        private static string _trackedBoardId = string.Empty;
        private static System.Reflection.FieldInfo _currentBoardInfoField;
        private static System.Reflection.FieldInfo _boardInfoIdField;
        private static bool _boardInfoReflectionResolved;

        public static Bounds? LastGeneratedWorldBounds => _lastGeneratedWorldBounds;
        public static bool HasPendingChunks => PendingDeleteSectors.Count > 0 || PendingChunks.Count > 0;
        public static int EstimatedLiveAssets => _estimatedLiveAssets;
        public static int TrackedRegionCount => _placedRegions.Count;
        public static Action<string> OnChunkProgressMessage;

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

        private static void CancelPendingQueuesAndReconcileBudget()
        {
            PendingDeleteSectors.Clear();
            _totalDeleteSectors = 0;
            _completedDeleteSectors = 0;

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
        }

        public static bool IsInBoardAndGm(out string statusMessage)
        {
            try
            {
                if (!BoardSessionManager.HasInstance || !BoardSessionManager.InBoard || BoardSessionManager.Board == null)
                {
                    statusMessage = "Откройте доску (Board) в TaleSpire.";
                    return false;
                }

                if (!LocalClient.HasInstance || !LocalClient.IsInGmMode)
                {
                    statusMessage = "Включите режим Мастера (GM Mode / Tab).";
                    return false;
                }

                statusMessage = "Готово к генерации на доске.";
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = $"Ожидание доски ({ex.Message}).";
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

        public static Vector3 ResolveMinCornerOrigin(TerrainGenSettings settings)
        {
            if (settings.PlaceAtCameraCenter)
            {
                Vector3 center = GetCameraFocusGridAligned();
                float halfW = (settings.GridWidth2x2 * TerrainGenerationResult.TileFootprintUnits) * 0.5f;
                float halfD = (settings.GridDepth2x2 * TerrainGenerationResult.TileFootprintUnits) * 0.5f;
                return new Vector3(
                    SnapToGridStep(center.x - halfW, 2f),
                    SnapToGridStep(center.y, 0.5f),
                    SnapToGridStep(center.z - halfD, 2f));
            }

            return new Vector3(
                SnapToGridStep(settings.CustomOriginX, 2f),
                SnapToGridStep(settings.CustomOriginY, 0.5f),
                SnapToGridStep(settings.CustomOriginZ, 2f));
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
                statusMessage = "Нет тайлов для размещения.";
                return false;
            }

            try
            {
                int incomingAssets = terrain.TotalPlaceableCount;

                int projectedAssets = settings.ClearTargetAreaBeforePlace
                    ? incomingAssets
                    : (_estimatedLiveAssets + incomingAssets);

                if (projectedAssets > HardLiveAssetSafetyLimit)
                {
                    statusMessage = settings.ClearTargetAreaBeforePlace
                        ? $"Карта ({incomingAssets:N0} об.) превышает потолок рендера TaleSpire ({HardLiveAssetSafetyLimit:N0}). Уменьшите плотность деталей (напр. Эко ≤2)."
                        : $"Лимит сцены TaleSpire ({HardLiveAssetSafetyLimit:N0} об.; на доске ~{_estimatedLiveAssets:N0} + {incomingAssets:N0}). Включите «Очищать старый ландшафт» или нажмите «🗑 Сброс».";
                    logger?.LogWarning(statusMessage);
                    return false;
                }

                if (!BoardBuilder.InBuilderMode)
                    BoardBuilder.SetMode(true);

                CancelPendingQueuesAndReconcileBudget();

                Vector3 minCorner = ResolveMinCornerOrigin(settings);
                Vector3 maxCorner = new Vector3(
                    minCorner.x + terrain.WorldWidthUnits,
                    minCorner.y + Mathf.Max(8f, terrain.MaxWorldHeightUnits + 8f),
                    minCorner.z + terrain.WorldDepthUnits);

                var worldBounds = new Bounds();
                worldBounds.SetMinMax(
                    minCorner - new Vector3(0.25f, 2.0f, 0.25f),
                    maxCorner + new Vector3(0.25f, 12.0f, 0.25f));

                if (settings.ClearTargetAreaBeforePlace)
                {
                    for (int i = 0; i < _placedRegions.Count; i++)
                        EnqueueSectorSubBounds(_placedRegions[i]);

                    _placedRegions.Clear();
                    _placedAssetCountHistory.Clear();
                    _estimatedLiveAssets = 0;

                    EnqueueSectorSubBounds(worldBounds);
                }

                List<BuiltSlabV2Payload> chunks = SlabV2Builder.BuildChunkedSlabs(terrain.PlacedTiles, terrain.Props);
                if (chunks.Count == 0)
                {
                    statusMessage = "Не удалось собрать V2 Slab буфер.";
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

                    float3 targetOrigin = new float3(
                        minCorner.x + chunk.OffsetX,
                        minCorner.y + chunk.OffsetY,
                        minCorner.z + chunk.OffsetZ);

                    PendingChunks.Enqueue(new PendingSlabChunk
                    {
                        Payload = chunk,
                        TargetCornerWorldOrigin = targetOrigin,
                        ChunkIndex = i + 1,
                        TotalChunks = chunks.Count,
                        WaveIndex = waveIdx,
                        TotalWaves = totalWaves
                    });
                }

                _totalDeleteSectors = PendingDeleteSectors.Count;
                _completedDeleteSectors = 0;
                _currentJobTotalAssets = incomingAssets;
                _currentJobPastedAssets = 0;
                _currentWavePastedAssets = 0;

                _placedRegions.Add(worldBounds);
                _placedAssetCountHistory.Push(incomingAssets);
                _lastGeneratedWorldBounds = worldBounds;
                _lastChunkCount = chunks.Count;
                _estimatedLiveAssets += incomingAssets;

                _cooldownFrames = _totalDeleteSectors > 0 ? 1 : 2;

                string propInfo = terrain.TotalPropCount > 0
                    ? $" + {terrain.TotalPropCount:N0} пропов"
                    : string.Empty;

                statusMessage = totalWaves > 1
                    ? $"Поэтапная постройка {terrain.WorldWidthUnits:0}×{terrain.WorldDepthUnits:0} ед. ({totalWaves} волн, {chunks.Count} секц., {incomingAssets:N0} об.)..."
                    : $"Размещение {terrain.WorldWidthUnits:0}×{terrain.WorldDepthUnits:0} ед. ({chunks.Count} секц., {terrain.TotalPlacedTileCount:N0} тайлов{propInfo})...";

                logger?.LogInfo(statusMessage + $" [LiveAssets~={_estimatedLiveAssets}, DeleteSectors={_totalDeleteSectors}]");
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogError($"Failed to place generated terrain on board: {ex}");
                statusMessage = $"Ошибка размещения: {ex.Message}";
                return false;
            }
        }

        private static void EnqueueSectorSubBounds(Bounds worldBounds)
        {
            Vector3 min = worldBounds.min;
            Vector3 max = worldBounds.max;
            const float maxStepXZ = 64f;

            for (float x0 = min.x; x0 < max.x - 0.05f; x0 += maxStepXZ)
            {
                float x1 = Mathf.Min(max.x, x0 + maxStepXZ);
                for (float z0 = min.z; z0 < max.z - 0.05f; z0 += maxStepXZ)
                {
                    float z1 = Mathf.Min(max.z, z0 + maxStepXZ);
                    var subBounds = new Bounds();
                    subBounds.SetMinMax(new Vector3(x0, min.y, z0), new Vector3(x1, max.y, z1));
                    PendingDeleteSectors.Enqueue(subBounds);
                }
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
                statusMessage = "Нет тайлов для создания Slab.";
                return false;
            }

            try
            {
                if (terrain.TotalPlaceableCount > 45000)
                {
                    statusMessage = "Ландшафт (>45k об.) слишком велик для курсора. Нажмите «⚡ Сгенерировать на стол» (плавная поэтапная постройка).";
                    return false;
                }

                var payload = SlabV2Builder.BuildSingleSlab(terrain.PlacedTiles, terrain.Props);
                if (payload.CompressedGZipBytes.Length > SlabV2Builder.MaxCompressedSlabBytes)
                {
                    statusMessage = $"Слэб ({payload.CompressedGZipBytes.Length / 1024f:0.1} КБ) > лимита 30 КБ для курсора. Нажмите «⚡ Сгенерировать на стол».";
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

                string propInfo = terrain.TotalPropCount > 0 ? $" + {terrain.TotalPropCount} пропов" : string.Empty;
                statusMessage = $"Slab на курсоре ({terrain.TotalPlacedTileCount} тайлов 2×2{propInfo}, {payload.CompressedGZipBytes.Length / 1024f:0.1} КБ). Кликните ЛКМ на столе.";
                logger?.LogInfo(statusMessage);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogError($"Failed to spawn terrain slab to hand: {ex}");
                statusMessage = $"Ошибка Slab на курсор: {ex.Message}";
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
                statusMessage = "Нет тайлов для экспорта в код Slab.";
                return false;
            }

            try
            {
                if (terrain.TotalPlaceableCount > 45000)
                {
                    statusMessage = "Карта (>45k об.) слишком велика для одного текстового Slab. Используйте «⚡ Сгенерировать на стол».";
                    return false;
                }

                var payload = SlabV2Builder.BuildSingleSlab(terrain.PlacedTiles, terrain.Props);
                string code = payload.ToMarkdownSlabCode();
                GUIUtility.systemCopyBuffer = code;

                if (payload.CompressedGZipBytes.Length > SlabV2Builder.MaxCompressedSlabBytes)
                {
                    statusMessage = $"Код скопирован ({payload.CompressedGZipBytes.Length / 1024f:0.1} КБ > 30 КБ лимита буфера TaleSpire).";
                }
                else
                {
                    string propInfo = terrain.TotalPropCount > 0 ? $" + {terrain.TotalPropCount} пропов" : string.Empty;
                    statusMessage = $"Код Slab скопирован ({terrain.TotalPlacedTileCount} тайлов 2×2{propInfo}, {payload.CompressedGZipBytes.Length / 1024f:0.1} КБ). Вставьте через Ctrl+V.";
                }

                logger?.LogInfo(statusMessage);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogError($"Failed to copy slab code to clipboard: {ex}");
                statusMessage = $"Ошибка копирования Slab: {ex.Message}";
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
                CancelPendingQueuesAndReconcileBudget();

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
                    ? $"Выполнен откат последнего ландшафта ({steps} секций Undo)."
                    : "Выполнен откат последнего действия (Undo).";
                logger?.LogInfo(statusMessage);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogWarning($"Undo failed: {ex.Message}");
                statusMessage = $"Ошибка Undo: {ex.Message}";
                return false;
            }
        }

        public static bool TryClearLastGeneratedArea(ManualLogSource logger, out string statusMessage)
        {
            SyncTrackedBoardSession();

            if (!IsInBoardAndGm(out statusMessage))
                return false;

            if (_placedRegions.Count == 0 && !_lastGeneratedWorldBounds.HasValue && !HasPendingChunks)
            {
                statusMessage = "Нет сохранённой области генерации.";
                return false;
            }

            CancelPendingQueuesAndReconcileBudget();

            if (_placedRegions.Count > 0)
            {
                for (int i = 0; i < _placedRegions.Count; i++)
                    EnqueueSectorSubBounds(_placedRegions[i]);
            }
            else if (_lastGeneratedWorldBounds.HasValue)
            {
                EnqueueSectorSubBounds(_lastGeneratedWorldBounds.Value);
            }

            _placedRegions.Clear();
            _placedAssetCountHistory.Clear();
            _lastGeneratedWorldBounds = null;
            _estimatedLiveAssets = 0;
            _totalDeleteSectors = PendingDeleteSectors.Count;
            _completedDeleteSectors = 0;
            _cooldownFrames = 1;

            statusMessage = _totalDeleteSectors > 4
                ? $"Поэтапная очистка области ландшафта ({_totalDeleteSectors} секторов)..."
                : "Очистка области сгенерированного ландшафта...";
            logger?.LogInfo(statusMessage);
            return true;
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
        /// without exceeding TaleSpire's 50,000-object single-batch limit or stalling frame rendering.
        /// </summary>
        public static void Tick(ManualLogSource logger)
        {
            SyncTrackedBoardSession();

            if (PendingDeleteSectors.Count == 0 && PendingChunks.Count == 0)
                return;

            var board = BoardSessionManager.Board;
            if (board == null)
            {
                CancelPendingQueuesAndReconcileBudget();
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

            // Phase 1: Staged Sector Cleanup (never deletes 64 sectors in 1 single frame on 512x512 maps!)
            if (PendingDeleteSectors.Count > 0)
            {
                int batch = 0;
                while (PendingDeleteSectors.Count > 0 && batch < DeleteSectorsPerTick)
                {
                    Bounds sub = PendingDeleteSectors.Dequeue();
                    TryDeleteAssetsInBounds(sub, logger);
                    _completedDeleteSectors++;
                    batch++;
                }

                if (PendingDeleteSectors.Count > 0)
                {
                    _cooldownFrames = InterDeleteBatchCooldownFrames;
                    if (_totalDeleteSectors >= 6)
                        OnChunkProgressMessage?.Invoke($"Очистка старого ландшафта: сектор {_completedDeleteSectors}/{_totalDeleteSectors}...");
                }
                else
                {
                    _cooldownFrames = PostDeleteCooldownFrames;
                    if (PendingChunks.Count == 0)
                        OnChunkProgressMessage?.Invoke("Область ландшафта полностью очищена (слоты памяти освобождены).");
                }
                return;
            }

            // Phase 2: Smooth Multi-Wave V2 Slab Streaming
            if (ProcessNextPendingChunk(logger, out string err))
            {
                if (PendingChunks.Count == 0)
                {
                    string suffix = _estimatedLiveAssets >= SoftLiveAssetWarningThreshold
                        ? $" (на доске ~{_estimatedLiveAssets:N0} об.)"
                        : $" ({_currentJobTotalAssets:N0} об.)";
                    OnChunkProgressMessage?.Invoke($"Генерация завершена: все секции плавно размещены на доске{suffix}.");
                }
            }
            else
            {
                CancelPendingQueuesAndReconcileBudget();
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
                CancelPendingQueuesAndReconcileBudget();
                error = "Доска не активна.";
                return false;
            }

            PendingSlabChunk chunk = PendingChunks.Dequeue();
            var nativeBytes = new NativeArray<byte>(chunk.Payload.CompressedGZipBytes, Allocator.Temp);
            try
            {
                PushToTsClipboardResult pushRes = board.PushDataToTsClipboard(nativeBytes, out Copied copied);
                if (pushRes != PushToTsClipboardResult.Success || copied == null)
                {
                    if (chunk.Payload != null)
                        _estimatedLiveAssets = Math.Max(0, _estimatedLiveAssets - chunk.Payload.AssetCount);
                    error = $"TaleSpire отклонил буфер Slab (секция {chunk.ChunkIndex}/{chunk.TotalChunks}): {pushRes}";
                    logger?.LogError(error);
                    return false;
                }

                float3 roughOrigin = copied.RoughBoundsInfo.Origin;
                float3 pastePos = chunk.TargetCornerWorldOrigin + roughOrigin;

                board.PasteCopied(pastePos, 0, 0UL);

                int chunkAssets = chunk.Payload.AssetCount;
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
                        ? $"Этап {chunk.WaveIndex}/{chunk.TotalWaves} • "
                        : string.Empty;

                    OnChunkProgressMessage?.Invoke(
                        $"{waveText}Секция {chunk.ChunkIndex}/{chunk.TotalChunks} ({pct}% — {_currentJobPastedAssets:N0} / {_currentJobTotalAssets:N0} об.)...");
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
