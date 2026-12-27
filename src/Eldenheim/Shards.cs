using System;
using System.Collections.Generic;
using System.IO;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = global::Player;

namespace Eldenheim
{
    /// <summary>
    /// Elden Ring's Starlight Shards as a Valheim item: used up, they bring Eitr back little by little (2 a second for a minute, by the game's own row).
    /// Found in the world's chests and dropped by bosses, not made. Their use, its sounds and lights are the game's (Sim's Spells.Uses).
    /// </summary>
    internal static class Shards
    {
        private const string Prefab = "EldenheimStarlightShards";
        internal const string Name = "Starlight Shards";
        /// <summary>How many of the world's chests have some, and at most how many.</summary>
        private const float InChests = 0.3f;
        private const int Most = 3;
        /// <summary>As far as a boss's health bar is seen (as BossEitr's).</summary>
        private const float Near = 100f;
        /// <summary>Pressed in the middle of something else, it is begun if that ends within so long (s).</summary>
        private const float Waits = 0.5f;

        public static GameObject Made { get; private set; }
        private static ItemDrop.ItemData _using;
        private static float _until;
        private static bool _begun;

        public static void Apply(Harmony h)
        {
            void Patch(Type type, string method, string before, string after)
            {
                try
                {
                    h.Patch(AccessTools.Method(type, method), before == null ? null : new HarmonyMethod(typeof(Shards), before), after == null ? null : new HarmonyMethod(typeof(Shards), after));
                }
                catch (Exception e)
                {
                    Plugin.Report($"patch: Starlight Shards ({type.Name}.{method}) failed: {e.Message}");
                }
            }
            Patch(typeof(VPlayer), "ConsumeItem", nameof(Use), null);
            Patch(typeof(Container), "AddDefaultItems", nameof(NotTwiceIn), nameof(Fill));
            Patch(typeof(CharacterDrop), "GenerateDropList", nameof(NotTwiceOf), nameof(Drop));
            Patch(typeof(ZNetScene), "Awake", null, nameof(List));
        }

        // ---- the item ----

        /// <summary>With the catalysts, before Valheim lists its items: its Crystal, with values of its own.</summary>
        public static GameObject Make(Dictionary<string, GameObject> items, Transform shelf)
        {
            if (Made != null || !items.TryGetValue("Crystal", out GameObject like))
            {
                return Made;
            }
            Made = UnityEngine.Object.Instantiate(like, shelf);
            Made.name = Prefab;
            ItemDrop.ItemData item = Made.GetComponent<ItemDrop>().m_itemData;
            item.m_dropPrefab = Made;
            ItemDrop.ItemData.SharedData s = item.m_shared;
            s.m_name = Name;
            s.m_description = "An ephemeral sliver that gives off a pale blue glow.\nWhat remains of a passing flash of starlight.\nUse to gradually recover Eitr.";
            s.m_itemType = ItemDrop.ItemData.ItemType.Consumable;
            s.m_maxStackSize = 20;
            s.m_weight = 0.1f;
            s.m_value = 0;
            Dress(_dir);
            return Made;
        }

        private static string _dir;

        /// <summary>The data is there (before the item is, or after): the game's own picture.</summary>
        public static void Dress(string dir)
        {
            _dir = dir;
            if (Made != null && dir != null && SkillWheel.Load(Path.Combine(dir, "icons", Spells.Shards + ".png")) is Sprite icon && icon != null)
            {
                // (Closer than the game's, whose sliver fills three quarters of it.)
                Rect all = icon.rect;
                float cut = all.width * 0.11f;
                Made.GetComponent<ItemDrop>().m_itemData.m_shared.m_icons = new[] { Sprite.Create(icon.texture, new Rect(cut, cut, all.width - 2f * cut, all.height - 2f * cut), new Vector2(0.5f, 0.5f)) };
            }
        }

        // ---- used ----

        private static bool Use(VPlayer __instance, Inventory inventory, ItemDrop.ItemData item, bool checkWorldLevel, ref bool __result)
        {
            if (item.m_shared.m_name != Name)
            {
                return true;
            }
            __result = false;
            if (!__instance.CanConsumeItem(item, checkWorldLevel))
            {
                return false;
            }
            if (!Spells.Lasting.ContainsKey(Spells.ShardsStatus))
            {
                __instance.Message(MessageHud.MessageType.Center, "Starlight Shards need Eldenheim's Elden Ring data");
            }
            else if (Controller.For(__instance) is Controller c && c.Active)
            {
                if (!_begun)
                {
                    (_using, _until) = (item, Time.time + Waits);
                }
            }
            else
            {
                // Valheim's own body (Eldenheim off, swimming, a hammer in hand): at once, with its way of eating.
                Spend(__instance, inventory, item);
                __result = true;
            }
            return false;
        }

        /// <summary>After each step of the local player: begins what was asked, and at the motion's own moment the shards are spent. Cut off before it, they are kept.</summary>
        public static void Tick(VPlayer p, SimPlayer sim)
        {
            if (_using == null)
            {
                return;
            }
            if (!_begun)
            {
                _begun = sim.UseShards();
                _using = _begun || Time.time < _until ? _using : null;
                return;
            }
            bool on = sim.State == StateKind.Act && SimPlayer.IsUse(sim.Act.Id);
            if (on && sim.Act.F < Array.Find(Spells.Cast(sim.Act.Id).Events, e => e.Type == Spells.UsedUp).From)
            {
                return;
            }
            if (on)
            {
                // (Moved to another slot meanwhile, or put with others: any of them.)
                Inventory inventory = p.GetInventory();
                ItemDrop.ItemData item = inventory.ContainsItem(_using) ? _using : inventory.GetItem(Name);
                if (item != null)
                {
                    Spend(p, inventory, item);
                }
            }
            (_using, _begun) = (null, false);
        }

        private static void Spend(VPlayer p, Inventory inventory, ItemDrop.ItemData item)
        {
            inventory.RemoveOneItem(item);
            p.GetSEMan().AddStatusEffect(SpellStatus.Hash(Spells.ShardsStatus), true, Spells.Shards, 1f);
        }

        // ---- found ----

        /// <summary>
        /// Puts them in the loot tables of the chests and bosses that have them, for what reads those (VNEI). They are not drawn from there: Fill and Drop keep to
        /// 1 to 3 a chest and one a player nearby, take nothing from a chest's other loot, and reach the chests that a location brings with a table of its own.
        /// </summary>
        [HarmonyPriority(Priority.Last)]  // (after the mods that add creatures and chests)
        private static void List(Dictionary<int, GameObject> ___m_namedPrefabs)
        {
            if (Made == null || !Settings.Enabled.Value)
            {
                return;
            }
            int chests = 0, bosses = 0;
            foreach (GameObject prefab in ___m_namedPrefabs.Values)
            {
                if (prefab == null)
                {
                    continue;
                }
                if (prefab.TryGetComponent(out Container chest) && chest.m_defaultItems.m_drops.Count > 0)
                {
                    DropTable table = chest.m_defaultItems;
                    NotTwiceIn(chest);
                    float all = 0f;
                    table.m_drops.ForEach(d => all += d.m_weight);
                    // (A table says how likely each of its draws is: such that InChests of the chests come to have some.)
                    float draws = Mathf.Max(1f, (table.m_dropMin + table.m_dropMax) / 2f), each = 1f - Mathf.Pow(1f - Mathf.Min(0.9f, InChests / Mathf.Max(0.01f, table.m_dropChance)), 1f / draws);
                    table.m_drops.Add(new DropTable.DropData { m_item = Made, m_stackMin = 1, m_stackMax = Most, m_weight = Mathf.Max(all, 0.01f) * each / (1f - each), m_dontScale = true });
                    chests++;
                }
                if (prefab.TryGetComponent(out CharacterDrop drops) && Gives(prefab.GetComponent<Character>()))
                {
                    NotTwiceOf(drops);
                    drops.m_drops.Add(new CharacterDrop.Drop { m_prefab = Made, m_onePerPlayer = true, m_levelMultiplier = false, m_dontScale = true });
                    bosses++;
                }
            }
            Plugin.Report($"Starlight Shards: in the loot tables of {chests} chests and {bosses} bosses");
        }

        private static void NotTwiceIn(Container __instance) => __instance.m_defaultItems.m_drops.RemoveAll(d => Made != null && d.m_item == Made);

        private static void NotTwiceOf(CharacterDrop __instance) => __instance.m_drops.RemoveAll(d => Made != null && d.m_prefab == Made);

        /// <summary>A chest of the world's (one that is built has nothing of its own) as it gets what is in it.</summary>
        private static void Fill(Container __instance, Inventory ___m_inventory)
        {
            if (Settings.Enabled.Value && Made != null && __instance.m_defaultItems.m_drops.Count > 0 && UnityEngine.Random.value < InChests)
            {
                ___m_inventory.AddItem(Made, UnityEngine.Random.Range(1, Most + 1));
            }
        }

        /// <summary>A boss, or one of Hildir's. (Zil and Thungr as one leave Zil behind to be fought: he has them. The Frozen King drops only as his last self falls.)</summary>
        private static bool Gives(Character c) => c != null && !c.name.StartsWith("GoblinBruteBros") && (c.IsBoss() || c.name.Contains("_Hildir"));

        /// <summary>One for each player near as it dies.</summary>
        private static void Drop(Character ___m_character, List<KeyValuePair<GameObject, int>> __result)
        {
            if (!Settings.Enabled.Value || Made == null || !Gives(___m_character))
            {
                return;
            }
            int near = VPlayer.GetAllPlayers().FindAll(p => Vector3.Distance(p.transform.position, ___m_character.transform.position) < Near).Count;
            if (near > 0)
            {
                __result.Add(new KeyValuePair<GameObject, int>(Made, near));
            }
        }
    }
}
