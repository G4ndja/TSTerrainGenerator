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
    /// SlabBuilderBoardTool, and CameraController for 2x2 procedural terrain placement.
    /// </summary>
    public static class TaleSpireTerrainBridge
    {
        private struct PendingSlabChunk
        {
            public BuiltSlabV2Payload Payload;
            public float3 TargetCornerWorldOrigin;
        }

        private static readonly Queue<PendingSlabChunk> PendingChunks = new Queue<PendingSlabChunk>();
        private static Bounds? _lastGeneratedWorldBounds;
        private static int _framesUntilNextChunk;

        public static Bounds? LastGeneratedWorldBounds => _lastGeneratedWorldBounds;
        public static bool HasPendingChunks => PendingChunks.Count > 0;

        public static bool IsInBoardAndGm(out string statusMessage)
        {
            try
            {
                if (!BoardSessionManager.HasInstance || !BoardSessionManager.InBoard || BoardSessionManager.Board == null)
                {
                    statusMessage = "Откройте доску (Board) в TaleSpire для генерации ландшафта.";
                    return false;
                }

                if (!LocalClient.HasInstance || !LocalClient.IsInGmMode)
                {
                    statusMessage = "Переключитесь в режим Мастера (GM Mode / клавиша Tab) для строительства.";
                    return false;
                }

                statusMessage = "Готово к генерации на доске.";
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = $"Ожидание инициализации доски ({ex.Message}).";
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

        /// <summary>
        /// Places the generated 2x2 terrain directly onto the active TaleSpire board at the target origin
        /// using TaleSpire's native V2 Slab paste pipeline (1 atomic Undo operation per slab chunk).
        /// </summary>
        public static bool TryPlaceTerrainOnBoard(
            TerrainGenerationResult terrain,
            TerrainGenSettings settings,
            ManualLogSource logger,
            out string statusMessage)
        {
            if (!IsInBoardAndGm(out statusMessage))
                return false;

            if (terrain == null || terrain.PlacedTiles.Count == 0)
            {
                statusMessage = "Нет тайлов для размещения.";
                return false;
            }

            try
            {
                // Ensure Builder Mode is active so ClientHistory and BoardBuilder hooks work seamlessly
                if (!BoardBuilder.InBuilderMode)
                    BoardBuilder.SetMode(true);

                Vector3 minCorner = ResolveMinCornerOrigin(settings);
                Vector3 maxCorner = new Vector3(
                    minCorner.x + terrain.WorldWidthUnits,
                    minCorner.y + Mathf.Max(2f, terrain.MaxWorldHeightUnits + 2f),
                    minCorner.z + terrain.WorldDepthUnits);

                var worldBounds = new Bounds();
                worldBounds.SetMinMax(minCorner - new Vector3(0.1f, 0.25f, 0.1f), maxCorner + new Vector3(0.1f, 0.5f, 0.1f));

                if (settings.ClearTargetAreaBeforePlace)
                {
                    TryDeleteAssetsInBounds(worldBounds, logger);
                }

                List<BuiltSlabV2Payload> chunks = SlabV2Builder.BuildChunkedSlabs(terrain.PlacedTiles);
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
                        TargetCornerWorldOrigin = targetOrigin
                    });
                }

                _lastGeneratedWorldBounds = worldBounds;
                _framesUntilNextChunk = 0;

                // Execute the first chunk immediately
                if (!ProcessNextPendingChunk(logger, out string chunkErr))
                {
                    PendingChunks.Clear();
                    statusMessage = chunkErr;
                    return false;
                }

                int totalKb = 0;
                for (int i = 0; i < chunks.Count; i++)
                    totalKb += chunks[i].CompressedGZipBytes.Length;

                statusMessage = chunks.Count == 1
                    ? $"Ландшафт размещён: {terrain.TotalPlacedTileCount} тайлов (2x2) в ({minCorner.x:0}, {minCorner.y:0.#}, {minCorner.z:0}) [{totalKb / 1024f:0.1} КБ]."
                    : $"Размещение ландшафта ({chunks.Count} секций, {terrain.TotalPlacedTileCount} тайлов 2x2)...";

                logger?.LogInfo(statusMessage);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogError($"Failed to place generated terrain on board: {ex}");
                statusMessage = $"Ошибка размещения на доске: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Spawns the generated terrain as an interactive Slab in the GM's hand (cursor) using SlabBuilderBoardTool.
        /// </summary>
        public static bool TrySpawnTerrainToHand(
            TerrainGenerationResult terrain,
            ManualLogSource logger,
            out string statusMessage)
        {
            if (!IsInBoardAndGm(out statusMessage))
                return false;

            if (terrain == null || terrain.PlacedTiles.Count == 0)
            {
                statusMessage = "Нет тайлов для создания Slab.";
                return false;
            }

            try
            {
                var payload = SlabV2Builder.BuildSingleSlab(terrain.PlacedTiles);
                if (payload.CompressedGZipBytes.Length > SlabV2Builder.MaxCompressedSlabBytes)
                {
                    statusMessage = $"Слэб слишком велик для курсора ({payload.CompressedGZipBytes.Length / 1024f:0.1} КБ > 30 КБ). Используйте «Сгенерировать на стол» (авто-чанкинг).";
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

                statusMessage = $"Ландшафт взят на курсор ({terrain.TotalPlacedTileCount} тайлов 2x2, {payload.CompressedGZipBytes.Length / 1024f:0.1} КБ). Кликните ЛКМ на доске для постройки.";
                logger?.LogInfo(statusMessage);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogError($"Failed to spawn terrain slab to hand: {ex}");
                statusMessage = $"Ошибка передачи Slab на курсор: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Copies the generated terrain as a ```slab...``` Base64 string to the Windows clipboard.
        /// </summary>
        public static bool TryCopySlabCodeToClipboard(
            TerrainGenerationResult terrain,
            ManualLogSource logger,
            out string statusMessage)
        {
            if (terrain == null || terrain.PlacedTiles.Count == 0)
            {
                statusMessage = "Нет тайлов для экспорта в код Slab.";
                return false;
            }

            try
            {
                var payload = SlabV2Builder.BuildSingleSlab(terrain.PlacedTiles);
                string code = payload.ToMarkdownSlabCode();
                GUIUtility.systemCopyBuffer = code;

                if (payload.CompressedGZipBytes.Length > SlabV2Builder.MaxCompressedSlabBytes)
                {
                    statusMessage = $"Код Slab скопирован ({payload.CompressedGZipBytes.Length / 1024f:0.1} КБ — внимание: превышает лимит 30 КБ буфера TaleSpire).";
                }
                else
                {
                    statusMessage = $"Код Slab скопирован в буфер обмена ({terrain.TotalPlacedTileCount} тайлов 2x2, {payload.CompressedGZipBytes.Length / 1024f:0.1} КБ). Вставьте в игре через Ctrl+V.";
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
                BoardBuilder.Undo();
                statusMessage = "Выполнен откат последнего действия (Undo).";
                logger?.LogInfo(statusMessage);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogWarning($"Undo failed: {ex.Message}");
                statusMessage = $"Не удалось выполнить Undo: {ex.Message}";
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

                LinkedSelection sel = BoardBuilder.MakeSelectionAtPointInTime(worldBounds);
                BoardBuilder.DeleteAssetsInSelection(sel);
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
        /// Called every Unity Update() to feed multi-chunk slabs (if any) frame-by-frame into Board.
        /// </summary>
        public static void Tick(ManualLogSource logger)
        {
            if (PendingChunks.Count == 0)
                return;

            if (_framesUntilNextChunk > 0)
            {
                _framesUntilNextChunk--;
                return;
            }

            ProcessNextPendingChunk(logger, out _);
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
                    error = $"TaleSpire отклонил буфер Slab: {pushRes}";
                    logger?.LogError(error);
                    return false;
                }

                // In Board.ApplyOp(PasteCopiedOp):
                // offset = op.Origin - math.mul(rot, copied.RoughBoundsInfo.Origin)
                // For angleI = 0 (identity rotation), passing TargetCornerWorldOrigin + copied.RoughBoundsInfo.Origin
                // places every tile at TargetCornerWorldOrigin + tile.LocalPos.
                float3 roughOrigin = copied.RoughBoundsInfo.Origin;
                float3 pastePos = chunk.TargetCornerWorldOrigin + roughOrigin;

                board.PasteCopied(pastePos, 0, 0UL);
                _framesUntilNextChunk = 2;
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
