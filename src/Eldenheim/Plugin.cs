using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using BepInEx;
using BepInEx.Logging;
using Eldenheim.Anim;

using HarmonyLib;
using UnityEngine;

namespace Eldenheim
{
    [BepInPlugin(Guid, "Eldenheim", "1.0.16")]
    // Loaded first when installed, so its dropdown style can be patched (InputDrawer.PatchDropdowns).
    [BepInDependency("_shudnal.ConfigurationManager", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.gargantua.eldenheim";

        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static string Dir, Version;
        /// <summary>Which data build this client has (0: none); sent with the pose state.</summary>
        internal static volatile int DataHash;
        private static string _results;

        private float _nextPoll;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Dir = Path.GetDirectoryName(Info.Location);
            Version = Info.Metadata.Version.ToString();
            _results = Path.Combine(Dir, "results.log");
            // (Saved once: BepInEx writes the whole file again for every setting bound.)
            Config.SaveOnConfigSet = false;
            Settings.Bind(Config);
            Config.SaveOnConfigSet = true;
            Config.Save();
            _configRead = File.GetLastWriteTimeUtc(Config.ConfigFilePath);
            Application.runInBackground = true;
            GameData.Start();
            var harmony = new Harmony(Guid);
            ManagerRules.Apply();
            Patches.Apply(harmony);
            Hands.Apply(harmony);
            SkillWheel.Apply(harmony);
            ButtonHints.Apply(harmony);
            Magic.Apply(harmony);
            BossEitr.Apply(harmony);
            Catalysts.Apply(harmony);
            Shards.Apply(harmony);
            WeaponTooltip.Apply(harmony);
            BalanceSync.Apply(harmony, Config);
            InputDrawer.PatchDropdowns(harmony);
            // The mod's own saves aren't edits to read back (all of it again was an 8 ms hitch after each pick in the wheel).
            Config.SettingChanged += (_, __) => _configRead = File.GetLastWriteTimeUtc(Config.ConfigFilePath);
            Report($"loaded {Info.Metadata.Version}");
        }

        /// <summary>Loads the data in a folder (GameData finds or makes it); false if it can't be.</summary>
        internal static bool LoadData(string dir)
        {
            string data = Path.Combine(dir, "eldenheim_data.bin"), anims = Path.Combine(dir, "eldenheim_anims_all.bin");
            try
            {
                Clips clips = Clips.Load(anims);
                byte[] bytes = File.ReadAllBytes(data);
                Eldenheim.Sim.ErData.Load(bytes);
                Eldenheim.Sim.Spells.Clear();
                string spells = Path.Combine(dir, "spells", "spells.bin");
                if (File.Exists(spells))
                {
                    byte[] more = File.ReadAllBytes(spells);
                    Eldenheim.Sim.Spells.Load(more);
                    clips.Read(Path.Combine(dir, "spells", "anims.bin"));
                    bytes = bytes.Concat(more).ToArray();
                }
                Combat.Tune33();
                // Other players' poses index this build's weapons and actions: only the same build can show them.
                // (Reckoned meanwhile: it's 0, not known yet, till then.)
                int length = (int)new FileInfo(anims).Length;
                DataHash = 0;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    uint h = 2166136261;
                    foreach (byte b in bytes)
                    {
                        h = (h ^ b) * 16777619;
                    }
                    DataHash = (int)h ^ length;
                });
                Controller.Clips = clips;
                Report($"data: {Eldenheim.Sim.ErData.Weapons.Length} weapons, {clips.Count} clips, {Eldenheim.Sim.Spells.Ordered.Length} spells");
                Catalysts.Dress(dir);
                return true;
            }
            catch (Exception e)
            {
                Report("data failed to load: " + e);
                return false;
            }
        }

        private static readonly Dictionary<string, Type> Named = new Dictionary<string, Type>();

        /// <summary>A type of another mod's (or the game's), or null. (AccessTools.TypeByName goes through every type of every mod each time: a hitch in the middle of a fight.)</summary>
        internal static Type TypeNamed(string name)
        {
            if (!Named.TryGetValue(name, out Type type))
            {
                Named[name] = type = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic).Select(a => a.GetType(name)).FirstOrDefault(t => t != null);
            }
            return type;
        }

        /// <summary>Measurements made on every equip and swing: only with F1 → Debug → EventLog.</summary>
        public static void Trace(string line)
        {
            if (Settings.EventLog.Value)
            {
                Report(line);
            }
        }

        public static void Report(string line)
        {
            Log?.LogInfo(line);
            try
            {
                File.AppendAllText(_results, $"[{DateTime.Now:HH:mm:ss.fff}] {line}{Environment.NewLine}");
            }
            catch
            {
            }
        }

        private bool _compiled;

        /// <summary>
        /// Has the mod's code compiled during the world's loading screen (some 0.3 s): Mono compiles each method at its first
        /// call, a hitch at the session's first attack. (No sooner: small methods other mods patch, as the Manager does, would
        /// be compiled in unpatched.)
        /// </summary>
        private static void Compile()
        {
            const BindingFlags own = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            foreach (Type type in new[] { typeof(Plugin), typeof(Eldenheim.Sim.Player), typeof(Eldenheim.Fx.Caster) }.SelectMany(t => t.Assembly.GetTypes()).Where(t => !t.ContainsGenericParameters))
            {
                foreach (MethodBase method in type.GetMethods(own).Concat<MethodBase>(type.GetConstructors(own & ~BindingFlags.Static)))
                {
                    if (method.IsAbstract || method.ContainsGenericParameters)
                    {
                        continue;
                    }
                    try
                    {
                        method.MethodHandle.GetFunctionPointer();
                    }
                    catch (Exception)
                    {
                        // (It says so itself if it is ever run.)
                    }
                }
            }
        }

        private void Update()
        {
            GameData.Update();
            if (GameData.Dir != null)
            {
                ErSounds.Preload();
            }
            if (!_compiled && ZNetScene.instance != null)
            {
                _compiled = true;
                Compile();
            }
            if (Settings.ToggleKey.Value.IsDown())
            {
                Settings.Enabled.Value = !Settings.Enabled.Value;
                MessageHud.instance?.ShowMessage(MessageHud.MessageType.TopLeft, "Eldenheim " + (Settings.Enabled.Value ? "on" : "off"));
            }
            if (Settings.BossRewardKey.Value.IsDown())
            {
                BossEitr.Try();
            }
            if (Time.unscaledTime >= _nextPoll)
            {
                _nextPoll = Time.unscaledTime + 0.25f;
                Commands.Poll(Path.Combine(Dir, "commands.txt"));
                ReadEditedConfig();
            }
            Commands.Tick();
            Bindings.TrackModifier();
        }

        private DateTime _configRead;

        /// <summary>The config file saved by something else (a mod manager's editor, Notepad) counts at once, without the Configuration Manager or a restart.</summary>
        private void ReadEditedConfig()
        {
            DateTime written = File.GetLastWriteTimeUtc(Config.ConfigFilePath);
            if (written == _configRead || BalanceSync.Synced || !File.Exists(Config.ConfigFilePath))
            {
                return;
            }
            bool save = Config.SaveOnConfigSet;
            // (Not saved meanwhile: each value read would write the file again.)
            Config.SaveOnConfigSet = false;
            try
            {
                Config.Reload();
                _configRead = written;
            }
            catch (IOException)
            {
                // Still being written: the next poll reads it.
            }
            finally
            {
                Config.SaveOnConfigSet = save;
            }
        }

        private void LateUpdate()
        {
            Commands.Late();
        }

        private GUIStyle _iframeStyle;

        private void OnGUI()
        {
            GameData.OnGUI();
            CombatLog.OnGUI();
            if (Settings.IframeDebug.Value && Controller.Local is Controller c && c.Active && c.IframeStatus() is string iframes && iframes.Length > 0)
            {
                _iframeStyle = _iframeStyle ?? new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
                GUI.Box(new Rect(Screen.width / 2f - 300f, 110f, 600f, 30f), iframes, _iframeStyle);
            }
        }
    }
}
