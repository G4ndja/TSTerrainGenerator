using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace TSTerrainGenerator.Core
{
    public sealed class BuiltSlabV2Payload
    {
        public byte[] UncompressedBytes { get; set; }
        public byte[] CompressedGZipBytes { get; set; }
        public int LayoutCount { get; set; }
        public int AssetCount { get; set; }
        public float OffsetX { get; set; }
        public float OffsetY { get; set; }
        public float OffsetZ { get; set; }
        public float CenterX { get; set; }
        public float CenterZ { get; set; }

        public string ToMarkdownSlabCode()
        {
            if (CompressedGZipBytes == null || CompressedGZipBytes.Length == 0)
                return string.Empty;
            return "```" + Convert.ToBase64String(CompressedGZipBytes) + "```";
        }
    }

    /// <summary>
    /// Pure C# serializer for TaleSpire's binary V2 Slab format (DataModel.Copied / Pos54Bits10 + GZip).
    /// Serializes BOTH 2x2 Tiles and Props natively into V2 Slabs:
    /// - Tile Layouts are always emitted BEFORE Prop Layouts so RoughBoundsInfo.Origin & TileStep=(2,2) stay tile-anchored.
    /// - Pos54Bits10 stores UNSIGNED 18-bit fixed-point (0.01u); (minX, minY, minZ) is computed across ALL tiles & props per slab.
    /// - Spatial 24x24 sector-aligned chunking with adaptive byte-budget splitting (<= 27,500 B target, strictly <= 30,720 B)
    ///   guarantees massive 256x256 maps with dense biome props never exceed TaleSpire's 30 KB clipboard limit.
    /// </summary>
    public static class SlabV2Builder
    {
        public const int MagicNumber = -774964530;       // 0xD1CEBEEF
        public const ushort SlabVersionV2 = 2;
        public const int MaxCompressedSlabBytes = 30720; // TaleSpire's ClientClipboard 30 KB hard limit
        public const int AdaptiveSplitTargetBytes = 27500;
        public const int MaxAssetsPerChunk = 1800;       // Smooth frame-friendly staged chunk cap (never spikes >50k limit)
        public const int SpatialBlockCells2x2 = 24;      // 24x24 2x2 cells = 48x48 world units per spatial block
        public const int LayoutStructSize = 20;          // 16B ContentGuid + 2B AssetCount + 2B padding
        public const int AssetStructSize = 8;            // 8B Pos54Bits10

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> TileGuidBytesCache =
            new System.Collections.Concurrent.ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, byte[]> PropGuidBytesCache =
            new System.Collections.Concurrent.ConcurrentDictionary<Guid, byte[]>();

        private static byte[] GetTileGuidBytes(string guidStr)
        {
            return TileGuidBytesCache.GetOrAdd(guidStr, s => Guid.Parse(s).ToByteArray());
        }

        private static byte[] GetPropGuidBytes(Guid guid)
        {
            return PropGuidBytesCache.GetOrAdd(guid, g => g.ToByteArray());
        }

        public static ulong EncodePos54Bits10(float x, float y, float z, ushort tenBitsRotation)
        {
            float sx = float.IsNaN(x) || float.IsInfinity(x) ? 0f : x;
            float sy = float.IsNaN(y) || float.IsInfinity(y) ? 0f : y;
            float sz = float.IsNaN(z) || float.IsInfinity(z) ? 0f : z;

            uint ix = (uint)Math.Clamp((long)Math.Round(Math.Max(0.0, sx * 100.0)), 0L, 0x3FFFFL);
            uint iy = (uint)Math.Clamp((long)Math.Round(Math.Max(0.0, sy * 100.0)), 0L, 0x3FFFFL);
            uint iz = (uint)Math.Clamp((long)Math.Round(Math.Max(0.0, sz * 100.0)), 0L, 0x3FFFFL);
            ulong rot = (ulong)(tenBitsRotation & 0x3FFu);

            return (ulong)ix
                   | ((ulong)iy << 18)
                   | ((ulong)iz << 36)
                   | (rot << 54);
        }

        public static void DecodePos54Bits10(ulong encoded, out float x, out float y, out float z, out byte rotationCode)
        {
            int ix = (int)(encoded & 0x3FFFFu);
            int iy = (int)((encoded >> 18) & 0x3FFFFu);
            int iz = (int)((encoded >> 36) & 0x3FFFFu);

            x = ix / 100f;
            y = iy / 100f;
            z = iz / 100f;
            rotationCode = (byte)((encoded >> 54) & 0xFFu);
        }

        /// <summary>
        /// Builds a single V2 Slab payload from placed 2x2 tiles and optional props.
        /// Tile layouts are always emitted before Prop layouts.
        /// </summary>
        public static BuiltSlabV2Payload BuildSingleSlab(
            IReadOnlyList<PlacedTile2x2> tiles,
            IReadOnlyList<PropPlacement> props = null)
        {
            int tileCount = tiles?.Count ?? 0;
            int propCount = props?.Count ?? 0;
            int totalAssets = tileCount + propCount;

            if (totalAssets == 0)
                throw new ArgumentException("Tile and prop lists cannot both be empty.", nameof(tiles));

            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float minZ = float.MaxValue;
            float maxX = float.MinValue;
            float maxZ = float.MinValue;

            for (int i = 0; i < tileCount; i++)
            {
                var t = tiles[i];
                if (t.RelX < minX) minX = t.RelX;
                if (t.RelY < minY) minY = t.RelY;
                if (t.RelZ < minZ) minZ = t.RelZ;
                if (t.RelX > maxX) maxX = t.RelX;
                if (t.RelZ > maxZ) maxZ = t.RelZ;
            }

            for (int i = 0; i < propCount; i++)
            {
                var p = props[i];
                if (p.RelX < minX) minX = p.RelX;
                if (p.RelY < minY) minY = p.RelY;
                if (p.RelZ < minZ) minZ = p.RelZ;
                if (p.RelX > maxX) maxX = p.RelX;
                if (p.RelZ > maxZ) maxZ = p.RelZ;
            }

            // Group tiles first (keeping exact insertion order; catalog GUIDs are canonical lowercase)
            var tileGroups = new Dictionary<string, List<PlacedTile2x2>>(StringComparer.Ordinal);
            var orderedTileGuids = new List<string>(16);
            for (int i = 0; i < tileCount; i++)
            {
                var t = tiles[i];
                if (!tileGroups.TryGetValue(t.TileGuid, out var list))
                {
                    list = new List<PlacedTile2x2>(64);
                    tileGroups[t.TileGuid] = list;
                    orderedTileGuids.Add(t.TileGuid);
                }
                list.Add(t);
            }

            // Group props second (so Tile layouts always precede Prop layouts in the V2 Slab header)
            var propGroups = new Dictionary<Guid, List<PropPlacement>>();
            var orderedPropGuids = new List<Guid>(32);
            for (int i = 0; i < propCount; i++)
            {
                var p = props[i];
                if (!propGroups.TryGetValue(p.AssetId, out var list))
                {
                    list = new List<PropPlacement>(32);
                    propGroups[p.AssetId] = list;
                    orderedPropGuids.Add(p.AssetId);
                }
                list.Add(p);
            }

            int layoutCount = orderedTileGuids.Count + orderedPropGuids.Count;
            if (layoutCount > ushort.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(tiles), $"Single V2 Slab cannot exceed {ushort.MaxValue} layouts (got {layoutCount}). Use BuildChunkedSlabs.");

            for (int i = 0; i < orderedTileGuids.Count; i++)
            {
                int cnt = tileGroups[orderedTileGuids[i]].Count;
                if (cnt > ushort.MaxValue)
                    throw new ArgumentOutOfRangeException(nameof(tiles), $"Single V2 Slab layout cannot exceed {ushort.MaxValue} instances (got {cnt}). Use BuildChunkedSlabs.");
            }
            for (int i = 0; i < orderedPropGuids.Count; i++)
            {
                int cnt = propGroups[orderedPropGuids[i]].Count;
                if (cnt > ushort.MaxValue)
                    throw new ArgumentOutOfRangeException(nameof(props), $"Single V2 Slab prop layout cannot exceed {ushort.MaxValue} instances (got {cnt}). Use BuildChunkedSlabs.");
            }

            int expectedBytes = 10 + layoutCount * LayoutStructSize + totalAssets * AssetStructSize;
            byte[] uncompressed = new byte[expectedBytes];

            using (var ms = new MemoryStream(uncompressed, writable: true))
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(MagicNumber);
                bw.Write(SlabVersionV2);

                bw.Write((ushort)layoutCount);
                bw.Write((ushort)0);

                // 1. Tile Layout entries (first)
                for (int i = 0; i < orderedTileGuids.Count; i++)
                {
                    string guidStr = orderedTileGuids[i];
                    bw.Write(GetTileGuidBytes(guidStr));
                    bw.Write((ushort)tileGroups[guidStr].Count);
                    bw.Write((ushort)0);
                }

                // 2. Prop Layout entries (second)
                for (int i = 0; i < orderedPropGuids.Count; i++)
                {
                    Guid guid = orderedPropGuids[i];
                    bw.Write(GetPropGuidBytes(guid));
                    bw.Write((ushort)propGroups[guid].Count);
                    bw.Write((ushort)0);
                }

                // 3. Tile Pos54Bits10 records
                for (int i = 0; i < orderedTileGuids.Count; i++)
                {
                    var groupTiles = tileGroups[orderedTileGuids[i]];
                    for (int j = 0; j < groupTiles.Count; j++)
                    {
                        var t = groupTiles[j];
                        float localX = Math.Max(0f, t.RelX - minX);
                        float localY = Math.Max(0f, t.RelY - minY);
                        float localZ = Math.Max(0f, t.RelZ - minZ);
                        ulong encoded = EncodePos54Bits10(localX, localY, localZ, t.RotationCode);
                        bw.Write(encoded);
                    }
                }

                // 4. Prop Pos54Bits10 records
                for (int i = 0; i < orderedPropGuids.Count; i++)
                {
                    var groupProps = propGroups[orderedPropGuids[i]];
                    for (int j = 0; j < groupProps.Count; j++)
                    {
                        var p = groupProps[j];
                        float localX = Math.Max(0f, p.RelX - minX);
                        float localY = Math.Max(0f, p.RelY - minY);
                        float localZ = Math.Max(0f, p.RelZ - minZ);
                        ulong encoded = EncodePos54Bits10(localX, localY, localZ, p.RotationCode);
                        bw.Write(encoded);
                    }
                }

                bw.Flush();
            }

            byte[] compressed;
            using (var cms = new MemoryStream())
            {
                using (var gzip = new GZipStream(cms, CompressionLevel.Optimal, leaveOpen: true))
                {
                    gzip.Write(uncompressed, 0, uncompressed.Length);
                }
                compressed = cms.ToArray();
            }

            return new BuiltSlabV2Payload
            {
                UncompressedBytes = uncompressed,
                CompressedGZipBytes = compressed,
                LayoutCount = layoutCount,
                AssetCount = totalAssets,
                OffsetX = minX,
                OffsetY = minY,
                OffsetZ = minZ,
                CenterX = 0.5f * (minX + maxX),
                CenterZ = 0.5f * (minZ + maxZ)
            };
        }

        /// <summary>
        /// Builds one or more V2 Slab payloads from tiles and optional props.
        /// Keeps tiles and props together in 24x24 spatial blocks (48x48 units), and adaptively splits any block
        /// whose compressed GZip payload exceeds 27,500 bytes so every chunk stays strictly <= 30,720 bytes.
        /// </summary>
        public static List<BuiltSlabV2Payload> BuildChunkedSlabs(
            IReadOnlyList<PlacedTile2x2> tiles,
            IReadOnlyList<PropPlacement> props = null)
        {
            var result = new List<BuiltSlabV2Payload>();
            int tileCount = tiles?.Count ?? 0;
            int propCount = props?.Count ?? 0;
            int totalCount = tileCount + propCount;

            if (totalCount == 0)
                return result;

            int maxGridX = 0;
            int maxGridZ = 0;
            for (int i = 0; i < tileCount; i++)
            {
                if (tiles[i].GridX > maxGridX) maxGridX = tiles[i].GridX;
                if (tiles[i].GridZ > maxGridZ) maxGridZ = tiles[i].GridZ;
            }
            for (int i = 0; i < propCount; i++)
            {
                if (props[i].GridX > maxGridX) maxGridX = props[i].GridX;
                if (props[i].GridZ > maxGridZ) maxGridZ = props[i].GridZ;
            }

            // Fast path: compact maps fitting within a single 32x32 footprint and <= MaxAssetsPerChunk
            if (maxGridX < 32 && maxGridZ < 32 && totalCount <= MaxAssetsPerChunk)
            {
                var single = BuildSingleSlab(tiles, props);
                if (single.CompressedGZipBytes.Length <= 25000)
                {
                    result.Add(single);
                    return result;
                }
            }

            // Spatial 2D partitioning into 32x32 (2x2 cell) blocks (= 64x64 world units per block)
            int blocksX = (maxGridX / SpatialBlockCells2x2) + 1;
            int blocksZ = (maxGridZ / SpatialBlockCells2x2) + 1;
            int bucketCount = blocksX * blocksZ;

            var tileBuckets = new List<PlacedTile2x2>[bucketCount];
            var propBuckets = new List<PropPlacement>[bucketCount];

            for (int i = 0; i < tileCount; i++)
            {
                var t = tiles[i];
                int bx = Math.Clamp(t.GridX / SpatialBlockCells2x2, 0, blocksX - 1);
                int bz = Math.Clamp(t.GridZ / SpatialBlockCells2x2, 0, blocksZ - 1);
                int bIdx = bz * blocksX + bx;
                if (tileBuckets[bIdx] == null)
                    tileBuckets[bIdx] = new List<PlacedTile2x2>(1024);
                tileBuckets[bIdx].Add(t);
            }

            for (int i = 0; i < propCount; i++)
            {
                var p = props[i];
                int bx = Math.Clamp(p.GridX / SpatialBlockCells2x2, 0, blocksX - 1);
                int bz = Math.Clamp(p.GridZ / SpatialBlockCells2x2, 0, blocksZ - 1);
                int bIdx = bz * blocksX + bx;
                if (propBuckets[bIdx] == null)
                    propBuckets[bIdx] = new List<PropPlacement>(512);
                propBuckets[bIdx].Add(p);
            }

            for (int bIdx = 0; bIdx < bucketCount; bIdx++)
            {
                var bTiles = tileBuckets[bIdx];
                var bProps = propBuckets[bIdx];
                if ((bTiles == null || bTiles.Count == 0) && (bProps == null || bProps.Count == 0))
                    continue;

                SplitAndBuildBucketRecursive(
                    bTiles ?? (IReadOnlyList<PlacedTile2x2>)Array.Empty<PlacedTile2x2>(),
                    bProps ?? (IReadOnlyList<PropPlacement>)Array.Empty<PropPlacement>(),
                    result);
            }

            return result;
        }

        private static void SplitAndBuildBucketRecursive(
            IReadOnlyList<PlacedTile2x2> tiles,
            IReadOnlyList<PropPlacement> props,
            List<BuiltSlabV2Payload> output)
        {
            int tileCount = tiles.Count;
            int propCount = props.Count;
            int totalCount = tileCount + propCount;
            if (totalCount == 0)
                return;

            if (totalCount <= MaxAssetsPerChunk)
            {
                var built = BuildSingleSlab(tiles, props);
                if (built.CompressedGZipBytes.Length <= AdaptiveSplitTargetBytes ||
                    (totalCount <= 32 && built.CompressedGZipBytes.Length <= MaxCompressedSlabBytes))
                {
                    output.Add(built);
                    return;
                }
            }

            // Try spatial bisection along the longer (GridX or GridZ) span first so both halves stay localized
            // and keep tiles paired with their host props.
            int minGx = int.MaxValue, maxGx = int.MinValue;
            int minGz = int.MaxValue, maxGz = int.MinValue;

            for (int i = 0; i < tileCount; i++)
            {
                int gx = tiles[i].GridX;
                int gz = tiles[i].GridZ;
                if (gx < minGx) minGx = gx;
                if (gx > maxGx) maxGx = gx;
                if (gz < minGz) minGz = gz;
                if (gz > maxGz) maxGz = gz;
            }
            for (int i = 0; i < propCount; i++)
            {
                int gx = props[i].GridX;
                int gz = props[i].GridZ;
                if (gx < minGx) minGx = gx;
                if (gx > maxGx) maxGx = gx;
                if (gz < minGz) minGz = gz;
                if (gz > maxGz) maxGz = gz;
            }

            int spanX = maxGx - minGx;
            int spanZ = maxGz - minGz;

            if (spanX > 0 || spanZ > 0)
            {
                bool splitX = spanX >= spanZ;
                int mid = splitX ? (minGx + maxGx) / 2 : (minGz + maxGz) / 2;

                var leftTiles = new List<PlacedTile2x2>(tileCount / 2 + 1);
                var rightTiles = new List<PlacedTile2x2>(tileCount / 2 + 1);
                var leftProps = new List<PropPlacement>(propCount / 2 + 1);
                var rightProps = new List<PropPlacement>(propCount / 2 + 1);

                for (int i = 0; i < tileCount; i++)
                {
                    int coord = splitX ? tiles[i].GridX : tiles[i].GridZ;
                    if (coord <= mid) leftTiles.Add(tiles[i]);
                    else rightTiles.Add(tiles[i]);
                }

                for (int i = 0; i < propCount; i++)
                {
                    int coord = splitX ? props[i].GridX : props[i].GridZ;
                    if (coord <= mid) leftProps.Add(props[i]);
                    else rightProps.Add(props[i]);
                }

                int leftTotal = leftTiles.Count + leftProps.Count;
                int rightTotal = rightTiles.Count + rightProps.Count;

                if (leftTotal > 0 && rightTotal > 0)
                {
                    SplitAndBuildBucketRecursive(leftTiles, leftProps, output);
                    SplitAndBuildBucketRecursive(rightTiles, rightProps, output);
                    return;
                }
            }

            // Fallback index-based halving (when all items share a single GridX/GridZ)
            var tA = new List<PlacedTile2x2>();
            var tB = new List<PlacedTile2x2>();
            var pA = new List<PropPlacement>();
            var pB = new List<PropPlacement>();

            int tHalf = tileCount / 2;
            for (int i = 0; i < tileCount; i++)
                (i < tHalf ? tA : tB).Add(tiles[i]);

            int pHalf = propCount / 2;
            for (int i = 0; i < propCount; i++)
                (i < pHalf ? pA : pB).Add(props[i]);

            if (tA.Count + pA.Count == 0 || tB.Count + pB.Count == 0)
            {
                // Single irreducible item fallback
                output.Add(BuildSingleSlab(tiles, props));
                return;
            }

            SplitAndBuildBucketRecursive(tA, pA, output);
            SplitAndBuildBucketRecursive(tB, pB, output);
        }
    }
}
