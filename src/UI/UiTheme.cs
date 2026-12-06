using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace TSTerrainGenerator.UI
{
    /// <summary>
    /// Shared TaleSpire-aligned dark fantasy color palette and Cyrillic-capable runtime TMP fonts.
    /// </summary>
    public static class UiTheme
    {
        public static readonly Color WindowBg = new Color(0.078f, 0.094f, 0.125f, 0.97f);
        public static readonly Color TitleBarBg = new Color(0.106f, 0.129f, 0.176f, 1f);
        public static readonly Color SidebarBg = new Color(0.094f, 0.114f, 0.153f, 1f);
        public static readonly Color CardBg = new Color(0.122f, 0.145f, 0.200f, 1f);
        public static readonly Color CardBgAlt = new Color(0.098f, 0.118f, 0.161f, 1f);
        public static readonly Color InputBg = new Color(0.063f, 0.078f, 0.110f, 1f);

        public static readonly Color BorderSubtle = new Color(0.196f, 0.227f, 0.302f, 1f);
        public static readonly Color BorderGold = new Color(0.847f, 0.651f, 0.282f, 0.85f);

        public static readonly Color TextPrimary = new Color(0.94f, 0.95f, 0.97f, 1f);
        public static readonly Color TextSecondary = new Color(0.73f, 0.77f, 0.85f, 1f);
        public static readonly Color TextMuted = new Color(0.51f, 0.56f, 0.65f, 1f);

        public static readonly Color Gold = new Color(0.886f, 0.698f, 0.329f, 1f);
        public static readonly Color GoldBg = new Color(0.25f, 0.20f, 0.09f, 1f);
        public static readonly Color BtnDefault = new Color(0.165f, 0.196f, 0.267f, 1f);
        public static readonly Color BtnSubtle = new Color(0.133f, 0.157f, 0.216f, 1f);
        public static readonly Color BtnActiveTab = new Color(0.25f, 0.20f, 0.10f, 1f);
        public static readonly Color BtnPrimaryGreen = new Color(0.18f, 0.48f, 0.30f, 1f);
        public static readonly Color BtnPrimaryTeal = new Color(0.15f, 0.42f, 0.48f, 1f);
        public static readonly Color BtnDanger = new Color(0.510f, 0.184f, 0.184f, 1f);

        public static readonly Color Emerald = new Color(0.32f, 0.78f, 0.48f, 1f);
        public static readonly Color Teal = new Color(0.36f, 0.80f, 0.73f, 1f);
        public static readonly Color Amber = new Color(0.92f, 0.68f, 0.26f, 1f);

        public static TMP_FontAsset RegularFont { get; private set; }
        public static TMP_FontAsset BoldFont { get; private set; }
        private static TMP_FontAsset _symbolFallbackFont;

        public static void EnsureFonts(ManualLogSource logger)
        {
            if (RegularFont != null && BoldFont != null)
                return;

            string segoeRegular = @"C:\Windows\Fonts\segoeui.ttf";
            string segoeBold = @"C:\Windows\Fonts\segoeuib.ttf";
            string segoeSymbol = @"C:\Windows\Fonts\seguisym.ttf";

            if (_symbolFallbackFont == null && File.Exists(segoeSymbol))
                _symbolFallbackFont = TryCreateFont(segoeSymbol, new[] { "Segoe UI Symbol" }, "SymbolFallback", logger);

            if (RegularFont == null)
                RegularFont = TryCreateFont(segoeRegular, new[] { "Segoe UI", "Arial", "Tahoma" }, "Regular", logger);

            if (BoldFont == null)
                BoldFont = TryCreateFont(segoeBold, new[] { "Segoe UI Bold", "Segoe UI", "Arial Bold", "Arial" }, "Bold", logger)
                           ?? RegularFont;

            AttachFallback(RegularFont, _symbolFallbackFont);
            AttachFallback(BoldFont, _symbolFallbackFont);
        }

        private static void AttachFallback(TMP_FontAsset target, TMP_FontAsset fallback)
        {
            if (target == null || fallback == null || target == fallback || target == TMP_Settings.defaultFontAsset)
                return;
            if (target.fallbackFontAssetTable == null)
                target.fallbackFontAssetTable = new List<TMP_FontAsset>();
            if (!target.fallbackFontAssetTable.Contains(fallback))
                target.fallbackFontAssetTable.Add(fallback);
        }

        private static TMP_FontAsset TryCreateFont(string ttfPath, string[] osFallbackNames, string label, ManualLogSource logger)
        {
            try
            {
                if (File.Exists(ttfPath))
                {
                    var asset = TMP_FontAsset.CreateFontAsset(
                        ttfPath,
                        0,
                        48,
                        5,
                        GlyphRenderMode.SDFAA,
                        1024,
                        1024);

                    if (asset != null)
                    {
                        asset.isMultiAtlasTexturesEnabled = true;
                        PinFontAsset(asset);
                        logger?.LogInfo($"Initialized Cyrillic TMP font ({label}) from '{ttfPath}'.");
                        return asset;
                    }
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning($"Failed to create TMP font from '{ttfPath}': {ex.Message}");
            }

            try
            {
                Font osFont = Font.CreateDynamicFontFromOSFont(osFallbackNames, 32);
                if (osFont != null)
                {
                    var asset = TMP_FontAsset.CreateFontAsset(osFont);
                    if (asset != null)
                    {
                        osFont.hideFlags = HideFlags.DontUnloadUnusedAsset;
                        PinFontAsset(asset);
                        logger?.LogInfo($"Initialized Cyrillic TMP font ({label}) via OS fallback.");
                        return asset;
                    }
                    UnityEngine.Object.Destroy(osFont);
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning($"Failed OS fallback TMP font ({label}): {ex.Message}");
            }

            return TMP_Settings.defaultFontAsset;
        }

        private static void PinFontAsset(TMP_FontAsset asset)
        {
            asset.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (asset.material != null)
                asset.material.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (asset.atlasTexture != null)
                asset.atlasTexture.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }

        public static Color Lighten(Color c, float amount)
        {
            return new Color(
                Mathf.Clamp01(c.r + amount),
                Mathf.Clamp01(c.g + amount),
                Mathf.Clamp01(c.b + amount),
                c.a);
        }

        public static Color Darken(Color c, float amount)
        {
            return new Color(
                Mathf.Clamp01(c.r - amount),
                Mathf.Clamp01(c.g - amount),
                Mathf.Clamp01(c.b - amount),
                c.a);
        }
    }
}
