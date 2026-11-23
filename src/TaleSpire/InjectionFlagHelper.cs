using System;
using BepInEx;
using BepInEx.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TSTerrainGenerator.TaleSpire
{
    public static class LoginModListFormatter
    {
        public const string InstalledModsHeader = "Installed Mods:";

        public static string FormatEntryLine(string modName, string modVersion)
        {
            if (string.IsNullOrWhiteSpace(modName))
                return string.Empty;

            string normalizedName = modName.Trim();
            string normalizedVersion = string.IsNullOrWhiteSpace(modVersion)
                ? string.Empty
                : modVersion.Trim();

            return $"\n<indent=5%>{normalizedName} - {normalizedVersion}</indent>";
        }

        public static string AppendModEntry(
            string existingText,
            string modName,
            string modVersion,
            out bool addedHeader,
            out bool modified)
        {
            addedHeader = false;
            modified = false;

            string baseText = existingText ?? string.Empty;
            if (string.IsNullOrWhiteSpace(modName))
                return baseText;

            string normalizedName = modName.Trim();
            string entryLine = FormatEntryLine(normalizedName, modVersion);
            if (string.IsNullOrEmpty(entryLine))
                return baseText;

            string entryNoNewline = entryLine.Substring(1);
            string entryTagPrefix = $"<indent=5%>{normalizedName} - ";

            if (baseText.IndexOf(entryNoNewline, StringComparison.OrdinalIgnoreCase) >= 0 ||
                baseText.IndexOf(entryTagPrefix, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return baseText;
            }

            modified = true;

            if (baseText.IndexOf(InstalledModsHeader, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                addedHeader = false;
                return baseText + entryLine;
            }

            addedHeader = true;
            return baseText + $"\n\n{InstalledModsHeader}{entryLine}";
        }

        public static string RemoveModEntry(
            string existingText,
            string modName,
            string modVersion,
            bool removeEmptyHeader)
        {
            if (string.IsNullOrEmpty(existingText) || string.IsNullOrWhiteSpace(modName))
                return existingText ?? string.Empty;

            string entryWithLf = FormatEntryLine(modName, modVersion);
            if (string.IsNullOrEmpty(entryWithLf))
                return existingText;

            string entryNoNewline = entryWithLf.Substring(1);
            string entryWithCrLf = "\r\n" + entryNoNewline;

            string result = existingText;
            bool removed = false;

            if (TryRemoveFirst(ref result, entryWithCrLf) ||
                TryRemoveFirst(ref result, entryWithLf) ||
                TryRemoveFirst(ref result, entryNoNewline + "\r\n") ||
                TryRemoveFirst(ref result, entryNoNewline + "\n") ||
                TryRemoveFirst(ref result, entryNoNewline))
            {
                removed = true;
            }

            if (removed && removeEmptyHeader)
            {
                string crlfHeader = "\r\n\r\n" + InstalledModsHeader;
                string lfHeader = "\n\n" + InstalledModsHeader;
                if (result.EndsWith(crlfHeader, StringComparison.OrdinalIgnoreCase))
                    result = result.Substring(0, result.Length - crlfHeader.Length);
                else if (result.EndsWith(lfHeader, StringComparison.OrdinalIgnoreCase))
                    result = result.Substring(0, result.Length - lfHeader.Length);
                else if (string.Equals(result, InstalledModsHeader, StringComparison.OrdinalIgnoreCase))
                    result = string.Empty;
            }

            return result;
        }

        private static bool TryRemoveFirst(ref string text, string token)
        {
            int idx = text.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
                return false;

            text = text.Remove(idx, token.Length);
            return true;
        }
    }

    public static class InjectionFlagHelper
    {
        private const string LoginSceneName = "Login";
        private const string CopyrightTextObjectName = "Copyright Text";

        private static ManualLogSource _logger;
        private static string _modName;
        private static string _modVersion;
        private static TMP_Text _loginText;
        private static bool _addedHeader;

        public static bool IsInitialized { get; private set; }

        public static void Initialize(BaseUnityPlugin plugin, ManualLogSource logger)
        {
            if (IsInitialized)
                return;

            _logger = logger;
            IsInitialized = true;

            try
            {
                AppStateManager.UsingCodeInjection = true;
                _logger?.LogInfo("Set AppStateManager.UsingCodeInjection = true (built-in standalone injection flag).");
            }
            catch (Exception ex)
            {
                _logger?.LogWarning($"Failed to set AppStateManager.UsingCodeInjection: {ex.Message}");
            }

            BepInPlugin metadata = plugin?.Info?.Metadata;
            _modName = !string.IsNullOrWhiteSpace(metadata?.Name)
                ? metadata.Name.Trim()
                : Plugin.PluginName;
            _modVersion = metadata?.Version != null
                ? metadata.Version.ToString()
                : Plugin.PluginVersion;

            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;

            try
            {
                if (string.Equals(SceneManager.GetActiveScene().name, LoginSceneName, StringComparison.Ordinal))
                    TryApplyLoginBadge();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning($"Failed to inspect active scene for login badge: {ex.Message}");
            }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (string.Equals(scene.name, LoginSceneName, StringComparison.Ordinal))
                TryApplyLoginBadge();
        }

        private static void OnSceneUnloaded(Scene scene)
        {
            if (string.Equals(scene.name, LoginSceneName, StringComparison.Ordinal))
            {
                _loginText = null;
                _addedHeader = false;
            }
        }

        private static void TryApplyLoginBadge()
        {
            try
            {
                TMP_Text[] texts = UnityEngine.Object.FindObjectsOfType<TMP_Text>();
                if (texts == null)
                    return;

                TMP_Text target = null;
                for (int i = 0; i < texts.Length; i++)
                {
                    TMP_Text candidate = texts[i];
                    if (candidate != null && string.Equals(candidate.name, CopyrightTextObjectName, StringComparison.Ordinal))
                    {
                        target = candidate;
                        break;
                    }
                }

                if (target == null)
                    return;

                if (_loginText != target)
                {
                    _loginText = target;
                    _addedHeader = false;
                }

                string updated = LoginModListFormatter.AppendModEntry(
                    target.text,
                    _modName,
                    _modVersion,
                    out bool addedHeader,
                    out bool modified);

                if (modified)
                {
                    target.text = updated;
                    if (addedHeader)
                        _addedHeader = true;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning($"Failed to apply login screen mod badge: {ex.Message}");
            }
        }

        public static void Shutdown()
        {
            if (!IsInitialized)
                return;

            try
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
                SceneManager.sceneUnloaded -= OnSceneUnloaded;
            }
            catch
            {
            }

            try
            {
                if (_loginText != null)
                {
                    string cleaned = LoginModListFormatter.RemoveModEntry(
                        _loginText.text,
                        _modName,
                        _modVersion,
                        _addedHeader);

                    if (!string.Equals(_loginText.text, cleaned, StringComparison.Ordinal))
                        _loginText.text = cleaned;
                }
            }
            catch
            {
            }

            _loginText = null;
            _addedHeader = false;
            _modName = null;
            _modVersion = null;
            _logger = null;
            IsInitialized = false;
        }
    }
}
