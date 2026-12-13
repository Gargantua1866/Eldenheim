using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using BepInEx;
using Eldenheim.Maker;
using Microsoft.Win32;
using UnityEngine;

namespace Eldenheim
{
    /// <summary>
    /// The mod's data, made from the player's own Elden Ring (Eldenheim.Maker) the first time the game starts with
    /// the mod, and again when a new version makes other data or a patch changes Elden Ring. It is kept in
    /// BepInEx/cache, which mod managers leave alone when they update a mod and don't share with a profile.
    /// Eldenheim stays off until it's there; a panel shows the progress, or asks for Elden Ring's folder.
    /// </summary>
    internal static class GameData
    {
        /// <summary>The loaded data's folder; null until it's there.</summary>
        public static string Dir { get; private set; }

        private enum Stage { Done, Making, Made, NoGame, Failed }

        private static Stage _stage;
        private static string _message = "", _typed = "";
        private static bool _closed;

        // Written by the maker's threads.
        private static volatile string _doing = "";
        private static volatile float _share;
        private static volatile bool _finished;
        private static Exception _error;
        private static List<string> _problems;

        private static string Cache => Path.Combine(Paths.CachePath, "Eldenheim");

        public static void Start()
        {
            // EldenheimSetup puts the data beside the DLL, with a record of the version it's for.
            string record = Path.Combine(Plugin.Dir, "eldenheim_install.json");
            if (File.Exists(record) && File.ReadAllText(record).Contains("\"version\": \"" + Plugin.Version + "\"") && Load(Plugin.Dir))
            {
                return;
            }
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return;  // a dedicated server has no player to play it
            }
            Settings.EldenRingFolder.SettingChanged += (_, __) =>
            {
                if (_stage == Stage.NoGame || _stage == Stage.Failed)
                {
                    Begin();
                }
            };
            Begin();
        }

        private static void Begin()
        {
            _closed = false;
            string pasted = Settings.EldenRingFolder.Value, game = pasted.Trim().Length > 0 ? DataMaker.Folder(pasted) : Find();
            string problem = game != null ? DataMaker.Problem(game) : null;
            bool usable = game != null && problem == null;
            if ((usable ? DataMaker.UpToDate(Cache, game) : DataMaker.Made(Cache)) && Load(Cache))
            {
                _stage = Stage.Done;
                return;
            }
            if (!usable)
            {
                _stage = Stage.NoGame;
                _message = problem != null ? $"Elden Ring's folder is {game}, but {problem}."
                    : pasted.Trim().Length > 0 ? $"There's no Elden Ring in {pasted.Trim()}."
                    : "Elden Ring wasn't found in Steam's usual folders.";
                _typed = pasted;
                Plugin.Report("data: " + _message + " Eldenheim stays off: set EldenRingFolder (1 - General) to Elden Ring's folder");
                return;
            }
            Plugin.Report("data: making it from " + game);
            _stage = Stage.Making;
            _finished = false;
            _error = null;
            _share = 0f;
            new Thread(() =>
            {
                try
                {
                    _problems = DataMaker.Make(game, Cache, (what, share) =>
                    {
                        _doing = what;
                        _share = (float)share;
                    });
                }
                catch (Exception e)
                {
                    _error = e is AggregateException a ? a.Flatten().InnerException : e;
                }
                _finished = true;
            }) { IsBackground = true, Name = "Eldenheim data", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
        }

        public static void Update()
        {
            if (_stage != Stage.Making || !_finished)
            {
                return;
            }
            _problems?.ForEach(p => Plugin.Report("data: made without " + p));
            _problems = null;
            // What it was made with is garbage now. (Valheim can use that memory again, but Mono never returns it to
            // Windows, however often it collects: hence the panel's advice to restart.)
            GC.Collect();
            if (_error == null && Load(Cache))
            {
                _stage = Stage.Made;
                Plugin.Report("data: made");
                return;
            }
            _stage = Stage.Failed;
            _message = _error is FileNotFoundException || _error is InvalidDataException || _error is DllNotFoundException ? _error.Message
                : _error is UnauthorizedAccessException || _error is IOException ? "Couldn't read or write a file: " + _error.Message
                : _error != null ? _error.Message : "The data that was made can't be loaded.";
            Plugin.Report("data: failed: " + (_error?.ToString() ?? _message));
            // An older game patch's still plays.
            if (DataMaker.Made(Cache) && Load(Cache))
            {
                _message += " Playing with the data made before.";
            }
        }

        private static bool Load(string dir)
        {
            if (!Plugin.LoadData(dir))
            {
                return false;
            }
            Dir = dir;
            return true;
        }

        // ---- finding Elden Ring ----

        /// <summary>Elden Ring's Game folder in one of Steam's libraries or the usual folders, or null.</summary>
        private static string Find()
        {
            foreach (string folder in Libraries())
            {
                if (DataMaker.Folder(folder) is string game)
                {
                    return game;
                }
            }
            return null;
        }

        /// <summary>Where games may be: the library Valheim is in, Steam's others, then usual folders on each drive.</summary>
        private static IEnumerable<string> Libraries()
        {
            yield return Path.GetDirectoryName(Paths.GameRootPath);
            string[] steams =
            {
                Steam(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
                Steam(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                @"C:\Program Files (x86)\Steam",
            };
            foreach (string steam in steams.Where(s => !string.IsNullOrEmpty(s)))
            {
                yield return Path.Combine(steam, "steamapps", "common");
                string list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                foreach (Match m in Regex.Matches(File.Exists(list) ? File.ReadAllText(list) : "", "\"path\"\\s+\"([^\"]+)\""))
                {
                    yield return Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), "steamapps", "common");
                }
            }
            foreach (string drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.Name))
            {
                foreach (string folder in new[] { "SteamLibrary", "Steam", @"Program Files (x86)\Steam", @"Program Files\Steam" })
                {
                    yield return Path.Combine(drive, folder, "steamapps", "common");
                }
                yield return Path.Combine(drive, "Games");
            }
        }

        private static string Steam(RegistryKey root, string key, string value)
        {
            try
            {
                using (RegistryKey k = root.OpenSubKey(key))
                {
                    return k?.GetValue(value) as string;
                }
            }
            catch (Exception e) when (e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException)
            {
                return null;
            }
        }

        // ---- the panel ----

        // Its words, to edit. (In "quotes", a \ is written \\.)
        private const string
            MAKING_TITLE = "Eldenheim is reading your copy of Elden Ring",
            MAKING_TEXT = "Once only: it makes the mod's data from your own game files, changing nothing in them. Eldenheim turns on when it's done.",

            MADE_TITLE = "Eldenheim is ready",
            MADE_TEXT = "Restart Valheim before you play: making the data used about 1 GB of memory, which is only freed when the game closes. You won't need to do this again until an update.",
            MADE_QUIT = "Quit Valheim",
            MADE_CLOSE = "Play without restarting",

            NO_GAME_TITLE = "Eldenheim needs your copy of Elden Ring",
            NO_GAME_BUTTON = "Use this folder",
            FAILED_TITLE = "Eldenheim couldn't make its data",
            FAILED_BUTTON = "Try again",
            FOLDER_TEXT = "Eldenheim's animations and data are made from your own installed Elden Ring. Paste the folder it's installed in "
                + "(such as D:\\SteamLibrary\\steamapps\\common\\ELDEN RING; in Steam: right-click ELDEN RING > Manage > Browse local files), or leave it empty to look again:",
            FOLDER_CLOSE = "Close (Eldenheim stays off)";

        private static GUIStyle _title, _text, _back;
        private static Texture2D _icon;

        public static void OnGUI()
        {
            // Questions only in the main menu: in a world the keys typed would play.
            if (_stage == Stage.Done || _stage != Stage.Making && (_closed || FejdStartup.instance == null))
            {
                return;
            }
            if (_title == null)
            {
                _title = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, wordWrap = true, alignment = TextAnchor.MiddleLeft, margin = new RectOffset() };
                _text = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };
                // (Kept through scene changes, which unload it otherwise.)
                var dark = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                dark.SetPixel(0, 0, new Color(0.05f, 0.05f, 0.05f, 0.92f));
                dark.Apply();
                _icon = SkillWheel.PluginIcon("icon.png")?.texture;
                if (_icon != null)
                {
                    _icon.hideFlags = HideFlags.HideAndDontSave;
                }
                _back = new GUIStyle(GUI.skin.box) { padding = new RectOffset(16, 16, 12, 12), normal = { background = dark } };
            }
            Matrix4x4 was = GUI.matrix;
            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            GUILayout.BeginArea(new Rect((Screen.width / scale - 760f) / 2f, 24f, 760f, 400f));
            GUILayout.BeginVertical(_back);
            if (_stage == Stage.Making)
            {
                Title(MAKING_TITLE);
                GUILayout.Label(MAKING_TEXT, _text);
                Rect bar = GUILayoutUtility.GetRect(720f, 22f);
                GUI.Box(bar, GUIContent.none);
                GUI.DrawTexture(new Rect(bar.x + 2f, bar.y + 2f, (bar.width - 4f) * Mathf.Clamp01(_share), bar.height - 4f), Texture2D.whiteTexture);
                GUILayout.Label($"{_doing}: {_share:0%}", _text);
            }
            else if (_stage == Stage.Made)
            {
                Title(MADE_TITLE);
                GUILayout.Label(MADE_TEXT, _text);
                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(MADE_QUIT, GUILayout.Height(28f)))
                {
                    Application.Quit();
                }
                if (GUILayout.Button(MADE_CLOSE, GUILayout.Height(28f)))
                {
                    _stage = Stage.Done;
                }
                GUILayout.EndHorizontal();
            }
            else
            {
                Title(_stage == Stage.NoGame ? NO_GAME_TITLE : FAILED_TITLE);
                GUILayout.Label(_message, _text);
                GUILayout.Label(FOLDER_TEXT, _text);
                _typed = GUILayout.TextField(_typed);
                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(_stage == Stage.NoGame ? NO_GAME_BUTTON : FAILED_BUTTON, GUILayout.Height(28f)))
                {
                    if (_typed == Settings.EldenRingFolder.Value)
                    {
                        Begin();
                    }
                    else
                    {
                        Settings.EldenRingFolder.Value = _typed;  // begins by itself
                    }
                }
                if (GUILayout.Button(FOLDER_CLOSE, GUILayout.Height(28f)))
                {
                    _closed = true;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
            GUILayout.EndArea();
            GUI.matrix = was;
        }

        private static void Title(string words)
        {
            GUILayout.BeginHorizontal();
            if (_icon != null)
            {
                GUILayout.Label(_icon, GUIStyle.none, GUILayout.Width(48f), GUILayout.Height(48f));
                GUILayout.Space(10f);
            }
            GUILayout.Label(words, _title, GUILayout.Height(48f));
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
        }
    }
}
