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
    /// SlabBuilderBoardTool, and CameraController for 2x2 procedural terrain placement (up to 256x256 units).
    /// </summary>
    public static class TaleSpireTerrainBridge
    {
        private struct PendingSlabChunk
        {
            public BuiltSlabV2Payload Payload;
            public float3 TargetCornerWorldOrigin;
            public int ChunkIndex;
            public int TotalChunks;
        }

        private static readonly Queue<PendingSlabChunk> PendingChunks = new Queue<PendingSlabChunk>();
        private static Bounds? _lastGeneratedWorldBounds;
        private static int _lastChunkCount = 1;
        private static int _cooldownFrames;

        public static Bounds? LastGeneratedWorldBounds => _lastGeneratedWorldBounds;
        public static bool HasPendingChunks => PendingChunks.Count > 0;
        public static Action<string> OnChunkProgressMessage;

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
            if (!IsInBoardAndGm(out statusMessage))
                return false;

            if (terrain == null || terrain.TotalPlaceableCount == 0)
            {
                statusMessage = "Нет тайлов для размещения.";
                return false;
            }

            try
            {
                if (!BoardBuilder.InBuilderMode)
                    BoardBuilder.SetMode(true);

                Vector3 minCorner = ResolveMinCornerOrigin(settings);
                Vector3 maxCorner = new Vector3(
                    minCorner.x + terrain.WorldWidthUnits,
                    minCorner.y + Mathf.Max(8f, terrain.MaxWorldHeightUnits + 8f),
                    minCorner.z + terrain.WorldDepthUnits);

                var worldBounds = new Bounds();
                worldBounds.SetMinMax(minCorner - new Vector3(0.1f, 0.25f, 0.1f), maxCorner + new Vector3(0.1f, 0.5f, 0.1f));

                if (settings.ClearTargetAreaBeforePlace)
                {
                    TryDeleteAssetsInBounds(worldBounds, logger);
                }

                List<BuiltSlabV2Payload> chunks = SlabV2Builder.BuildChunkedSlabs(terrain.PlacedTiles, terrain.Props);
                if (chunks.Count == 0)
                {
                    statusMessage = "Не удалось собрать V2 Slab буфер.";
                    return false;
                }

                PendingChunks.Clear();
                for (int i = 0; i < chunks.Count; i++)
                {
                    var chunk = chunks[i];
                    float3 targetOrigin = new float3(
                        minCorner.x + chunk.OffsetX,
                        minCorner.y + chunk.OffsetY,
                        minCorner.z + chunk.OffsetZ);

                    PendingChunks.Enqueue(new PendingSlabChunk
                    {
                        Payload = chunk,
                        TargetCornerWorldOrigin = targetOrigin,
                        ChunkIndex = i + 1,
                        TotalChunks = chunks.Count
                    });
                }

                _lastGeneratedWorldBounds = worldBounds;
                _lastChunkCount = chunks.Count;
                _cooldownFrames = 0;

                if (!ProcessNextPendingChunk(logger, out string chunkErr))
                {
                    PendingChunks.Clear();
                    statusMessage = chunkErr;
                    return false;
                }

                int totalBytes = 0;
                for (int i = 0; i < chunks.Count; i++)
                    totalBytes += chunks[i].CompressedGZipBytes.Length;

                string propInfo = terrain.TotalPropCount > 0
                    ? $" + {terrain.TotalPropCount} пропов"
                    : string.Empty;

                statusMessage = chunks.Count == 1
                    ? $"Размещено {terrain.TotalPlacedTileCount} тайлов 2×2{propInfo} ({terrain.WorldWidthUnits:0}×{terrain.WorldDepthUnits:0} ед., {totalBytes / 1024f:0.1} КБ)."
                    : $"Размещение {terrain.WorldWidthUnits:0}×{terrain.WorldDepthUnits:0} ед. (секция 1/{chunks.Count}, {terrain.TotalPlacedTileCount} тайлов{propInfo})...";

                logger?.LogInfo(statusMessage);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogError($"Failed to place generated terrain on board: {ex}");
                statusMessage = $"Ошибка размещения: {ex.Message}";
                return false;
            }
        }

        public static bool TrySpawnTerrainToHand(
            TerrainGenerationResult terrain,
            ManualLogSource logger,
            out string statusMessage)
        {
            if (!IsInBoardAndGm(out statusMessage))
                return false;

            if (terrain == null || terrain.TotalPlaceableCount == 0)
            {
                statusMessage = "Нет тайлов для создания Slab.";
                return false;
            }

            try
            {
                if (terrain.TotalPlaceableCount > 60000)
                {
                    statusMessage = "Ландшафт слишком велик для одного Slab на курсоре. Используйте «Сгенерировать на стол» (авто-чанкинг).";
                    return false;
                }

                var payload = SlabV2Builder.BuildSingleSlab(terrain.PlacedTiles, terrain.Props);
                if (payload.CompressedGZipBytes.Length > SlabV2Builder.MaxCompressedSlabBytes)
                {
                    statusMessage = $"Слэб ({payload.CompressedGZipBytes.Length / 1024f:0.1} КБ) > лимита 30 КБ для курсора. Нажмите «Сгенерировать на стол».";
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
                if (terrain.TotalPlaceableCount > 60000)
                {
                    statusMessage = "Карта слишком велика для одного текстового Slab. Используйте «Сгенерировать на стол».";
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
            if (!IsInBoardAndGm(out statusMessage))
                return false;

            try
            {
                int steps = Math.Clamp(_lastChunkCount, 1, 64);
                for (int i = 0; i < steps; i++)
                    BoardBuilder.Undo();
                _lastChunkCount = 1;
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
            if (!IsInBoardAndGm(out statusMessage))
                return false;

            if (!_lastGeneratedWorldBounds.HasValue)
            {
                statusMessage = "Нет сохранённой области последней генерации.";
                return false;
            }

            if (TryDeleteAssetsInBounds(_lastGeneratedWorldBounds.Value, logger))
            {
                var b = _lastGeneratedWorldBounds.Value;
                statusMessage = $"Очищена область ({b.min.x:0}, {b.min.y:0.#}, {b.min.z:0}) .. ({b.max.x:0}, {b.max.y:0.#}, {b.max.z:0}).";
                return true;
            }

            statusMessage = "Не удалось очистить область.";
            return false;
        }

        public static bool TryDeleteAssetsInBounds(Bounds worldBounds, ManualLogSource logger)
        {
            try
            {
                var board = BoardSessionManager.Board;
                if (board == null)
                    return false;

                // Split deletion across 64x64-unit sector-friendly sub-bounds if the area is huge (e.g. 256x256)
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
                        LinkedSelection sel = BoardBuilder.MakeSelectionAtPointInTime(subBounds);
                        BoardBuilder.DeleteAssetsInSelection(sel);
                    }
                }

                logger?.LogInfo($"Deleted assets in bounds min={worldBounds.min} max={worldBounds.max}.");
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogWarning($"Failed to delete assets in bounds: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Called every Unity Update() to feed multi-chunk slabs into Board only after previous local ops have drained.
        /// </summary>
        public static void Tick(ManualLogSource logger)
        {
            if (PendingChunks.Count == 0)
                return;

            var board = BoardSessionManager.Board;
            if (board == null)
            {
                PendingChunks.Clear();
                return;
            }

            // Wait until Board._localOps has drained (including any sector load retries) before overwriting ClientClipboard.Current
            if (board.LocalOps != null && board.LocalOps.Count > 0)
                return;

            if (_cooldownFrames > 0)
            {
                _cooldownFrames--;
                return;
            }

            if (ProcessNextPendingChunk(logger, out string err))
            {
                if (PendingChunks.Count == 0)
                {
                    OnChunkProgressMessage?.Invoke("Генерация завершена: все секции ландшафта размещены на доске.");
                }
            }
            else
            {
                PendingChunks.Clear();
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
                PendingChunks.Clear();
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
                    error = $"TaleSpire отклонил буфер Slab (секция {chunk.ChunkIndex}/{chunk.TotalChunks}): {pushRes}";
                    logger?.LogError(error);
                    return false;
                }

                float3 roughOrigin = copied.RoughBoundsInfo.Origin;
                float3 pastePos = chunk.TargetCornerWorldOrigin + roughOrigin;

                board.PasteCopied(pastePos, 0, 0UL);
                _cooldownFrames = 1;

                if (chunk.TotalChunks > 1 && PendingChunks.Count > 0)
                {
                    OnChunkProgressMessage?.Invoke($"Размещение ландшафта: секция {chunk.ChunkIndex} из {chunk.TotalChunks}...");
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
