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

        public string ToMarkdownSlabCode()
        {
            if (CompressedGZipBytes == null || CompressedGZipBytes.Length == 0)
                return string.Empty;
            return "```" + Convert.ToBase64String(CompressedGZipBytes) + "```";
        }
    }

    /// <summary>
    /// Pure C# serializer for TaleSpire's binary V2 Slab format (DataModel.Copied / Pos54Bits10 + GZip).
    /// Supports 2D spatial sector-aligned chunking (up to 32x32 2x2 cells = 64x64 units per chunk)
    /// so massive 256x256 maps place cleanly across TaleSpire sectors without hitting the 30 KB limit.
    /// </summary>
    public static class SlabV2Builder
    {
        public const int MagicNumber = -774964530; // 0xD1CEBEEF
        public const ushort SlabVersionV2 = 2;
        public const int MaxCompressedSlabBytes = 30720; // TaleSpire's ClientClipboard 30 KB limit
        public const int SpatialBlockCells2x2 = 32;      // 32x32 2x2 cells = 64x64 world units (half a TaleSpire sector)
        public const int LayoutStructSize = 20;          // 16B ContentGuid + 2B AssetCount + 2B padding
        public const int AssetStructSize = 8;            // 8B Pos54Bits10

        public static ulong EncodePos54Bits10(float x, float y, float z, ushort tenBitsRotation)
        {
            uint ix = (uint)((int)Math.Round(x * 100f) & 0x3FFFF);
            uint iy = (uint)((int)Math.Round(y * 100f) & 0x3FFFF);
            uint iz = (uint)((int)Math.Round(z * 100f) & 0x3FFFF);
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

            if ((ix & 0x20000) != 0) ix |= ~0x3FFFF;
            if ((iy & 0x20000) != 0) iy |= ~0x3FFFF;
            if ((iz & 0x20000) != 0) iz |= ~0x3FFFF;

            x = ix / 100f;
            y = iy / 100f;
            z = iz / 100f;
            rotationCode = (byte)((encoded >> 54) & 0xFFu);
        }

        /// <summary>
        /// Builds a single V2 Slab payload from a list of placed 2x2 tiles (up to 65,535 per layout).
        /// </summary>
        public static BuiltSlabV2Payload BuildSingleSlab(IReadOnlyList<PlacedTile2x2> tiles)
        {
            if (tiles == null || tiles.Count == 0)
                throw new ArgumentException("Tile list cannot be empty.", nameof(tiles));

            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float minZ = float.MaxValue;

            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                if (t.RelX < minX) minX = t.RelX;
                if (t.RelY < minY) minY = t.RelY;
                if (t.RelZ < minZ) minZ = t.RelZ;
            }

            var groups = new Dictionary<string, List<PlacedTile2x2>>(StringComparer.OrdinalIgnoreCase);
            var orderedGuids = new List<string>();

            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                if (!groups.TryGetValue(t.TileGuid, out var list))
                {
                    list = new List<PlacedTile2x2>();
                    groups[t.TileGuid] = list;
                    orderedGuids.Add(t.TileGuid);
                }
                list.Add(t);
            }

            int layoutCount = orderedGuids.Count;
            int totalAssets = tiles.Count;
            int expectedBytes = 10 + layoutCount * LayoutStructSize + totalAssets * AssetStructSize;

            byte[] uncompressed;
            using (var ms = new MemoryStream(expectedBytes))
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(MagicNumber);
                bw.Write(SlabVersionV2);

                bw.Write((ushort)layoutCount);
                bw.Write((ushort)0);

                for (int i = 0; i < layoutCount; i++)
                {
                    string guidStr = orderedGuids[i];
                    byte[] guidBytes = Guid.Parse(guidStr).ToByteArray();
                    bw.Write(guidBytes);
                    bw.Write((ushort)groups[guidStr].Count);
                    bw.Write((ushort)0);
                }

                for (int i = 0; i < layoutCount; i++)
                {
                    var groupTiles = groups[orderedGuids[i]];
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

                bw.Flush();
                uncompressed = ms.ToArray();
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
                OffsetZ = minZ
            };
        }

        /// <summary>
        /// Builds one or more V2 Slab payloads.
        /// For compact maps that fit within a single 32x32 2x2 block and <= 26 KB compressed, returns 1 slab.
        /// For large maps (up to 128x128 2x2 = 256x256 1x1), partitions tiles into 2D spatial 32x32 blocks (64x64 world units each)
        /// so each block stays well under 30 KB and fits cleanly inside TaleSpire's 128x128 sector boundaries.
        /// </summary>
        public static List<BuiltSlabV2Payload> BuildChunkedSlabs(IReadOnlyList<PlacedTile2x2> tiles)
        {
            var result = new List<BuiltSlabV2Payload>();
            if (tiles == null || tiles.Count == 0)
                return result;

            int maxGridX = 0;
            int maxGridZ = 0;
            for (int i = 0; i < tiles.Count; i++)
            {
                if (tiles[i].GridX > maxGridX) maxGridX = tiles[i].GridX;
                if (tiles[i].GridZ > maxGridZ) maxGridZ = tiles[i].GridZ;
            }

            // Fast path: if the footprint is at most 40x40 2x2 cells (80x80 units) and total tiles <= 3500, try a single slab first
            if (maxGridX < 40 && maxGridZ < 40 && tiles.Count <= 3500)
            {
                var single = BuildSingleSlab(tiles);
                if (single.CompressedGZipBytes.Length <= 26000)
                {
                    result.Add(single);
                    return result;
                }
            }

            // Spatial 2D partitioning into 32x32 (2x2 cell) blocks (= 64x64 world units per block)
            int blocksX = (maxGridX / SpatialBlockCells2x2) + 1;
            int blocksZ = (maxGridZ / SpatialBlockCells2x2) + 1;
            var buckets = new List<PlacedTile2x2>[blocksX * blocksZ];

            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                int bx = Math.Clamp(t.GridX / SpatialBlockCells2x2, 0, blocksX - 1);
                int bz = Math.Clamp(t.GridZ / SpatialBlockCells2x2, 0, blocksZ - 1);
                int bIdx = bz * blocksX + bx;
                if (buckets[bIdx] == null)
                    buckets[bIdx] = new List<PlacedTile2x2>(1024);
                buckets[bIdx].Add(t);
            }

            for (int bIdx = 0; bIdx < buckets.Length; bIdx++)
            {
                var bucket = buckets[bIdx];
                if (bucket == null || bucket.Count == 0)
                    continue;

                SplitAndBuildRecursive(bucket, 0, bucket.Count, result);
            }

            return result;
        }

        private static void SplitAndBuildRecursive(
            IReadOnlyList<PlacedTile2x2> allTiles,
            int start,
            int count,
            List<BuiltSlabV2Payload> output)
        {
            var slice = new List<PlacedTile2x2>(count);
            for (int i = 0; i < count; i++)
                slice.Add(allTiles[start + i]);

            if (count <= 60000)
            {
                var built = BuildSingleSlab(slice);
                if (built.CompressedGZipBytes.Length <= MaxCompressedSlabBytes || count <= 64)
                {
                    output.Add(built);
                    return;
                }
            }

            int half = count / 2;
            SplitAndBuildRecursive(allTiles, start, half, output);
            SplitAndBuildRecursive(allTiles, start + half, count - half, output);
        }
    }
}
