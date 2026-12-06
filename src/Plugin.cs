using System;
using System.Collections.Concurrent;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Newtonsoft.Json;
using TaleSpire.Ui;
using TSTerrainGenerator.Core;
using TSTerrainGenerator.TaleSpire;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TSTerrainGenerator
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.g4ndja.talespire.terraingenerator";
        public const string PluginName = "TSTerrainGenerator";
        public const string PluginVersion = "1.0.2";
        public const string StorageFolderName = "TSTerrainGenerator";

        private static readonly ConcurrentQueue<Action> MainThreadQueue = new ConcurrentQueue<Action>();

        public static Plugin Instance { get; private set; }
        internal static ManualLogSource LogSource { get; private set; }

        private ConfigEntry<UiLanguage> _uiLanguage;
        private ConfigEntry<KeyCode> _toggleHotkey;
        private ConfigEntry<DockSide> _dockSide;

        private string _settingsFilePath;
        private TerrainGenSettings _settings;
        private TerrainPaintOverlay _paintOverlay;
        private Sprite _tabIcon;
        private FloatingWindowHost _windowHost;
        private float _nextMountCheckTime;
        private EventHandler _dockSideChangedHandler;
        private EventHandler _uiLanguageChangedHandler;

        public static void EnqueueMainThread(Action action)
        {
            if (action != null)
                MainThreadQueue.Enqueue(action);
        }

        private void Awake()
        {
            Instance = this;
            LogSource = Logger;
            InjectionFlagHelper.Initialize(this, Logger);

            _uiLanguage = Config.Bind(
                "General",
                "Language",
                UiLanguage.English,
                "In-game UI language (English by default, or Russian). Can also be switched anytime in the mod header.");

            _toggleHotkey = Config.Bind(
                "General",
                "ToggleHotkey",
                KeyCode.Insert,
                "Hotkey to open or close the procedural terrain generator window.");

            _dockSide = Config.Bind(
                "Interface",
                "DockSide",
                DockSide.Right,
                "Side of TaleSpire's built-in border dock (Right or Left) for the generator icon.");

            Loc.Current = _uiLanguage.Value;

            string storageDir = Path.Combine(Paths.ConfigPath, StorageFolderName);
            Directory.CreateDirectory(storageDir);
            _settingsFilePath = Path.Combine(storageDir, "terrain_settings.json");
            _settings = LoadOrCreateSettings();
            _settings.Language = _uiLanguage.Value;
            _paintOverlay = new TerrainPaintOverlay(_settings.GridWidth2x2, _settings.GridDepth2x2);

            _tabIcon = FloatingWindowHost.CreateTerrainDockIconSprite();
            _windowHost = new FloatingWindowHost(
                _settings,
                _paintOverlay,
                _tabIcon,
                Logger,
                () => _dockSide.Value,
                SaveSettings,
                ToggleUiLanguage);

            _dockSideChangedHandler = (_, __) => EnqueueMainThread(() => _windowHost?.EnsureMounted());
            _uiLanguageChangedHandler = (_, __) => EnqueueMainThread(() =>
            {
                Loc.Current = _uiLanguage.Value;
                if (_settings != null)
                    _settings.Language = _uiLanguage.Value;
                _windowHost?.RefreshLanguage();
            });
            _dockSide.SettingChanged += _dockSideChangedHandler;
            _uiLanguage.SettingChanged += _uiLanguageChangedHandler;

            GUIManager.OnGUIManagerInitalized += OnGuiManagerInitialized;
            SceneManager.sceneLoaded += OnSceneLoaded;

            if (GUIManager.HasInstance && GUIManager.Instance.HasInitalized)
                _windowHost.EnsureMounted();

            Logger.LogInfo($"{PluginName} v{PluginVersion} loaded. Language={_uiLanguage.Value}, Hotkey={_toggleHotkey.Value}, Dock={_dockSide.Value}.");
        }

        private void OnDestroy()
        {
            if (_dockSide != null && _dockSideChangedHandler != null)
                _dockSide.SettingChanged -= _dockSideChangedHandler;
            if (_uiLanguage != null && _uiLanguageChangedHandler != null)
                _uiLanguage.SettingChanged -= _uiLanguageChangedHandler;

            GUIManager.OnGUIManagerInitalized -= OnGuiManagerInitialized;
            SceneManager.sceneLoaded -= OnSceneLoaded;

            _windowHost?.Shutdown();
            TaleSpireTerrainBridge.Shutdown();
            InjectionFlagHelper.Shutdown();

            if (_tabIcon != null)
            {
                if (_tabIcon.texture != null)
                    Destroy(_tabIcon.texture);
                Destroy(_tabIcon);
                _tabIcon = null;
            }

            while (MainThreadQueue.TryDequeue(out _))
            {
            }

            if (Instance == this)
                Instance = null;
            LogSource = null;
        }

        private void OnGuiManagerInitialized()
        {
            EnqueueMainThread(() => _windowHost.EnsureMounted());
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _nextMountCheckTime = Time.unscaledTime + 0.25f;
        }

        private void Update()
        {
            while (MainThreadQueue.TryDequeue(out var action))
            {
                try
                {
                    action?.Invoke();
                }
                catch (Exception ex)
                {
                    Logger.LogError($"Main-thread callback failed: {ex}");
                }
            }

            TaleSpireTerrainBridge.Tick(Logger);

            if (Time.unscaledTime >= _nextMountCheckTime)
            {
                _nextMountCheckTime = Time.unscaledTime + 1.0f;
                if (!_windowHost.IsMounted && GUIManager.HasInstance && GUIManager.Instance.HasInitalized)
                    _windowHost.EnsureMounted();
            }

            bool inputFocused = IsAnyInputFieldFocused();
            bool modifierHeld = IsModifierHeld();

            if (!inputFocused && !modifierHeld)
            {
                if (_toggleHotkey.Value != KeyCode.None && Input.GetKeyDown(_toggleHotkey.Value))
                    _windowHost.Toggle();
            }

            if (Input.GetKeyDown(KeyCode.Escape) && _windowHost != null && !inputFocused)
            {
                _windowHost.HandleEscape();
            }
        }

        private TerrainGenSettings LoadOrCreateSettings()
        {
            try
            {
                if (File.Exists(_settingsFilePath))
                {
                    string json = File.ReadAllText(_settingsFilePath);
                    var loaded = JsonConvert.DeserializeObject<TerrainGenSettings>(json);
                    if (loaded != null)
                    {
                        loaded.ClampAndValidate();
                        return loaded;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Failed to load terrain settings from '{_settingsFilePath}': {ex.Message}");
            }

            var fresh = new TerrainGenSettings();
            fresh.ClampAndValidate();
            return fresh;
        }

        private void ToggleUiLanguage()
        {
            UiLanguage next = Loc.Current == UiLanguage.English ? UiLanguage.Russian : UiLanguage.English;
            Loc.Current = next;
            if (_settings != null)
                _settings.Language = next;

            if (_uiLanguage != null && _uiLanguage.Value != next)
                _uiLanguage.Value = next;
            else
                _windowHost?.RefreshLanguage();

            SaveSettings();
        }

        private void SaveSettings()
        {
            try
            {
                _settings.ClampAndValidate();
                string json = JsonConvert.SerializeObject(_settings, Formatting.Indented);
                File.WriteAllText(_settingsFilePath, json);
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Failed to save terrain settings: {ex.Message}");
            }
        }

        private static bool IsModifierHeld()
        {
            return Input.GetKey(KeyCode.LeftControl) ||
                   Input.GetKey(KeyCode.RightControl) ||
                   Input.GetKey(KeyCode.LeftAlt) ||
                   Input.GetKey(KeyCode.RightAlt) ||
                   Input.GetKey(KeyCode.LeftCommand) ||
                   Input.GetKey(KeyCode.RightCommand);
        }

        private static bool IsAnyInputFieldFocused()
        {
            if (InputFieldManager.IsInputFieldActive())
                return true;

            try
            {
                var current = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
                if (current != null)
                {
                    var tmpInput = current.GetComponent<TMPro.TMP_InputField>();
                    if (tmpInput != null && tmpInput.isFocused)
                        return true;

                    var legacyInput = current.GetComponent<UnityEngine.UI.InputField>();
                    if (legacyInput != null && legacyInput.isFocused)
                        return true;
                }
            }
            catch
            {
            }

            return false;
        }
    }
}
