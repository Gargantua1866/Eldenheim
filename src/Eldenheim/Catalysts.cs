using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Eldenheim.Fx;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;

namespace Eldenheim
{
    /// <summary>
    /// Elden Ring's staffs (sorceries) and seals (incantations) as Valheim items: one of each for each biome, made of what is
    /// found there, as strong as that biome's weapons. The items are there with or without Elden Ring's data (a dedicated
    /// server has none); their pictures and models are the game's own, put on them once the data is loaded (Dress).
    /// </summary>
    internal static class Catalysts
    {
        internal sealed class Kind
        {
            /// <summary>Its row in Elden Ring's weapons (Spells.Catalysts).</summary>
            public int Id;
            public string Prefab, Name, About, Station;
            /// <summary>What a Glintstone Pebble does with it, new and more for each level (every spell's own strength is against that one's).</summary>
            public float Power, PowerMore;
            public int Tier;
            public (string Item, int Amount, int More)[] Of;
            public bool Staff => Id < 34000000;
            /// <summary>The Staff of the Great Beyond, for sorceries and incantations.</summary>
            public bool Both => Id == GreatBeyond;
            public bool Casts(Spell s) => Both || Staff == s.Sorcery;
            public GameObject Made;
        }

        private const int GreatBeyond = 33510000;

        private static Kind New(int tier, int id, string prefab, string name, string station, string about, params (string, int, int)[] of) => new Kind
        {
            Tier = tier, Id = id, Prefab = "Eldenheim" + prefab, Name = name, Station = station, About = about, Of = of,
            // (The Great Beyond's is 13% under its tier's: a third less, as was asked first, would put it under the Plains' 92.)
            Power = id == GreatBeyond ? 97f : new[] { 16f, 32f, 52f, 72f, 92f, 112f, 132f, 152f }[tier - 1], PowerMore = id == GreatBeyond ? 5.5f : tier == 1 ? 4f : 6f,
        };

        private const string Bench = "piece_workbench", Forge = "forge", Galdr = "piece_magetable";

        public static readonly Kind[] All =
        {
            New(1, 33130000, "StaffAstrologer", "Astrologer's Staff", Bench, "Casts sorceries. A plain staff, the first of those who read the stars.",
                ("Wood", 10, 5), ("Flint", 4, 2), ("Resin", 8, 4), ("LeatherScraps", 2, 1)),
            New(2, 33120000, "StaffDigger", "Digger's Staff", Forge, "Casts sorceries. A miner's staff, its stone dug from the deep.",
                ("RoundLog", 10, 5), ("Bronze", 4, 2), ("SurtlingCore", 2, 1), ("GreydwarfEye", 10, 5)),
            New(3, 33050000, "StaffGelmir", "Gelmir Glintstone Staff", Forge, "Casts sorceries. The staff of a serpent's sorcerers.",
                ("ElderBark", 10, 5), ("Iron", 10, 5), ("Guck", 4, 2), ("WitheredBone", 3, 1)),
            New(4, 33040000, "StaffCrystal", "Crystal Staff", Forge, "Casts sorceries. Grown from one clear crystal.",
                ("FineWood", 10, 5), ("Silver", 15, 8), ("Crystal", 4, 2), ("FreezeGland", 5, 2)),
            New(5, 33060000, "StaffDemiHuman", "Demi-Human Queen's Staff", Forge, "Casts sorceries. A queen's, who learned them from a stranger.",
                ("FineWood", 10, 5), ("BlackMetal", 15, 8), ("LinenThread", 8, 4), ("Needle", 5, 2)),
            New(6, 33090000, "StaffRegal", "Carian Regal Scepter", Galdr, "Casts sorceries. A royal house's scepter.",
                ("YggdrasilWood", 15, 5), ("Eitr", 12, 6), ("Softtissue", 8, 4), ("BlackCore", 1, 0)),
            New(7, 33250000, "StaffMeteorite", "Meteorite Staff", Galdr, "Casts sorceries. Set with a stone that fell from the sky.",
                ("Blackwood", 15, 5), ("FlametalNew", 10, 5), ("Eitr", 12, 6), ("GemstoneBlue", 1, 0)),
            New(8, 33240000, "StaffLusat", "Lusat's Glintstone Staff", Galdr, "Casts sorceries. A great master's, heavy with raw glintstone.",
                ("Frostwood", 15, 5), ("Gold", 10, 5), ("NornThread", 5, 2), ("OrbFrostFire", 1, 0)),
            New(6, GreatBeyond, "StaffGreatBeyond", "Staff of the Great Beyond", Galdr, "Casts both sorceries and incantations, each a little weaker than a staff or a seal of the Mistlands would. Something far away listens.",
                ("YggdrasilWood", 15, 5), ("Eitr", 16, 8), ("GiantBloodSack", 4, 2), ("BlackCore", 2, 0)),

            New(1, 34000000, "SealFinger", "Finger Seal", Bench, "Casts incantations. A plain seal, given to those with little but faith.",
                ("Resin", 8, 4), ("LeatherScraps", 4, 2), ("Flint", 2, 1), ("Dandelion", 5, 2)),
            New(2, 34040000, "SealClawmark", "Clawmark Seal", Forge, "Casts incantations. Marked by a beast's claw.",
                ("BoneFragments", 8, 4), ("Bronze", 4, 2), ("Thistle", 5, 2), ("SurtlingCore", 2, 1)),
            New(3, 34520000, "SealSpiraltree", "Spiraltree Seal", Forge, "Casts incantations. Cut in the shape of a winding tree.",
                ("ElderBark", 8, 4), ("Iron", 8, 4), ("WitheredBone", 4, 2), ("Bloodbag", 4, 2)),
            New(4, 34030000, "SealGravelStone", "Gravel Stone Seal", Forge, "Casts incantations. A stone the ancient dragons shed.",
                ("Silver", 12, 6), ("WolfFang", 4, 2), ("Obsidian", 10, 5), ("FreezeGland", 4, 2)),
            New(5, 34070000, "SealErdtree", "Erdtree Seal", Forge, "Casts incantations. The sign of a golden tree, and nothing to hold it.",
                ("BlackMetal", 12, 6), ("LinenThread", 8, 4), ("Tar", 5, 2), ("Needle", 4, 2)),
            New(6, 34090000, "SealFrenziedFlame", "Frenzied Flame Seal", Galdr, "Casts incantations. It looks back.",
                ("Eitr", 12, 6), ("Softtissue", 8, 4), ("BlackMarble", 10, 5), ("BlackCore", 1, 0)),
            New(7, 34510000, "SealFireKnight", "Fire Knight's Seal", Galdr, "Casts incantations. A knight's, sworn to a flame.",
                ("FlametalNew", 8, 4), ("CharredBone", 10, 5), ("SulfurStone", 5, 2), ("GemstoneRed", 1, 0)),
            New(8, 34020000, "SealGiant", "Giant's Seal", Galdr, "Casts incantations. It belonged to the giants of a snowbound peak, who served a flame.",
                ("Gold", 8, 4), ("MooseHide", 4, 2), ("NornThread", 5, 2), ("OrbThunderBlood", 1, 0)),
        };

        private static readonly Dictionary<string, Kind> ByName = All.ToDictionary(k => k.Name);

        /// <summary>What kind of catalyst an item is, or null.</summary>
        public static Kind Of(ItemDrop.ItemData item) => item != null && ByName.TryGetValue(item.m_shared.m_name, out Kind k) ? k : null;

        /// <summary>Its points, effect and model as Elden Ring has them, or null without its data.</summary>
        public static Catalyst Points(Kind k) => Array.Find(Spells.Catalysts, c => c.Id == k.Id);

        // ---- the items ----

        public static void Apply(Harmony h)
        {
            void Before(Type type, string method, string mine)
            {
                try
                {
                    h.Patch(AccessTools.Method(type, method), prefix: new HarmonyMethod(typeof(Catalysts), mine) { priority = Priority.First });
                }
                catch (Exception e)
                {
                    Plugin.Report($"patch: catalysts ({type.Name}.{method}) failed: {e.Message}");
                }
            }
            Before(typeof(ObjectDB), "UpdateRegisters", nameof(AddItems));
            Before(typeof(ZNetScene), "Awake", nameof(AddPrefabs));
        }

        private static Transform _shelf;

        /// <summary>Before Valheim lists its items (in the main menu, and again as a world loads).</summary>
        private static void AddItems(ObjectDB __instance)
        {
            var items = new Dictionary<string, GameObject>();
            foreach (GameObject item in __instance.m_items.Where(i => i != null))
            {
                items[item.name] = item;
            }
            // (The first one there is, before the game's items are: none yet.)
            if (!items.TryGetValue("Club", out GameObject like) || items.ContainsKey(All[0].Prefab))
            {
                return;
            }
            foreach (Kind k in All)
            {
                k.Made = k.Made != null ? k.Made : Make(k, like);
                __instance.m_items.Add(k.Made);
                items[k.Prefab] = k.Made;
            }
            foreach (Kind k in All)
            {
                string[] missing = k.Of.Where(o => !items.ContainsKey(o.Item)).Select(o => o.Item).ToArray();
                CraftingStation station = __instance.m_recipes.Where(r => r != null).Select(r => r.m_craftingStation).FirstOrDefault(s => s != null && s.name == k.Station);
                if (missing.Length > 0 || station == null)
                {
                    Plugin.Report($"catalysts: no recipe for {k.Name}: Valheim has no {string.Join(", ", missing.DefaultIfEmpty(k.Station))}");
                    continue;
                }
                Recipe recipe = ScriptableObject.CreateInstance<Recipe>();
                recipe.name = "Recipe_" + k.Prefab;
                recipe.m_item = k.Made.GetComponent<ItemDrop>();
                recipe.m_craftingStation = station;
                recipe.m_resources = k.Of.Select(o => new Piece.Requirement
                {
                    m_resItem = items[o.Item].GetComponent<ItemDrop>(), m_amount = o.Amount, m_amountPerLevel = o.More,
                }).ToArray();
                __instance.m_recipes.Add(recipe);
            }
        }

        private static void AddPrefabs(ZNetScene __instance)
        {
            if (All[0].Made == null)
            {
                AddItems(ObjectDB.instance);
            }
            __instance.m_prefabs.AddRange(All.Select(k => k.Made).Where(m => m != null && !__instance.m_prefabs.Contains(m)));
        }

        /// <summary>A copy of the club, without its looks and with a staff's or a seal's own values.</summary>
        private static GameObject Make(Kind k, GameObject like)
        {
            if (_shelf == null)
            {
                var shelf = new GameObject("Eldenheim items");
                shelf.SetActive(false);  // (what is on it never wakes: no network object of its own)
                UnityEngine.Object.DontDestroyOnLoad(shelf);
                _shelf = shelf.transform;
            }
            GameObject made = UnityEngine.Object.Instantiate(like, _shelf);
            made.name = k.Prefab;
            Renderer look = made.GetComponentInChildren<MeshRenderer>(true);
            Material material = look != null ? new Material(look.sharedMaterial) : null;
            Mesh mesh = look != null ? look.GetComponent<MeshFilter>()?.sharedMesh : null;
            foreach (Transform child in made.transform.Cast<Transform>().ToList())
            {
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            }
            foreach (Collider c in made.GetComponents<Collider>())
            {
                UnityEngine.Object.DestroyImmediate(c);
            }
            var attach = new GameObject("attach") { layer = made.layer };
            attach.transform.SetParent(made.transform, false);
            var model = new GameObject("model", typeof(MeshFilter), typeof(MeshRenderer)) { layer = made.layer };
            model.transform.SetParent(attach.transform, false);
            model.GetComponent<MeshFilter>().sharedMesh = mesh;
            model.GetComponent<MeshRenderer>().sharedMaterial = material;
            made.AddComponent<BoxCollider>().size = k.Staff ? new Vector3(0.12f, 0.12f, 1.4f) : new Vector3(0.15f, 0.15f, 0.15f);

            ItemDrop.ItemData.SharedData s = made.GetComponent<ItemDrop>().m_itemData.m_shared;
            s.m_name = k.Name;
            s.m_description = k.About;
            s.m_itemType = ItemDrop.ItemData.ItemType.OneHandedWeapon;
            // On the back a staff goes where Valheim's staffs go, a seal hangs at the belt.
            s.m_attachOverride = k.Staff ? ItemDrop.ItemData.ItemType.Bow : ItemDrop.ItemData.ItemType.Tool;
            s.m_skillType = k.Staff ? Magic.Intelligence : Magic.Faith;
            s.m_maxQuality = 4;
            s.m_weight = k.Staff ? 2f : 0.5f;
            s.m_value = 0;
            s.m_toolTier = k.Tier - 1;
            s.m_damages = new HitData.DamageTypes { m_damage = k.Power };
            s.m_attack.m_attackStamina = s.m_secondaryAttack.m_attackStamina = 0f;
            s.m_damagesPerLevel = new HitData.DamageTypes { m_damage = k.PowerMore };
            s.m_attackForce = 10f;
            s.m_backstabBonus = 1f;
            s.m_blockPower = k.Staff ? 4f + 4f * k.Tier : 1f;
            s.m_blockPowerPerLevel = 0f;
            s.m_useDurability = false;
            s.m_movementModifier = 0f;
            made.GetComponent<ItemDrop>().m_itemData.m_dropPrefab = made;
            k.Made = made;  // (now: it is dressed only once it is there)
            Dress(k);
            return made;
        }

        // ---- their looks ----

        private static string _dir;
        private static readonly Dictionary<int, (Mesh Mesh, Texture2D Color, Texture2D Bumps, Sprite Icon)> Looks = new Dictionary<int, (Mesh, Texture2D, Texture2D, Sprite)>();

        /// <summary>The data is there: the items get the game's pictures and models.</summary>
        public static void Dress(string dir)
        {
            _dir = Path.Combine(dir, "spells");
            Looks.Clear();
            foreach (Kind k in All)
            {
                Dress(k);
            }
            Sprite Icon(int id) => SkillWheel.Load(Path.Combine(_dir, "icons", id + ".png"));
            Magic.Icons(Icon(33130000), Icon(34000000), Icon(34510000));
        }

        private static void Dress(Kind k)
        {
            Catalyst c = Points(k);
            if (k.Made == null || c == null || _dir == null)
            {
                return;
            }
            try
            {
                if (!Looks.TryGetValue(k.Id, out var look))
                {
                    string model = Path.Combine(_dir, "catalysts", c.Model);
                    Texture2D Picture(string kind, bool color) =>
                        File.Exists(model + kind + ".dds") ? FxDraw.Dds(File.ReadAllBytes(model + kind + ".dds"), c.Model + kind, color) : null;
                    Looks[k.Id] = look = (FxDraw.Held(model + ".flver"), Picture("_a", true), Picture("_n", false), SkillWheel.Load(Path.Combine(_dir, "icons", k.Id + ".png")));
                }
                Transform at = k.Made.transform.Find("attach/model");
                // (Two of the seals are no more than the effect that is always on them.)
                at.GetComponent<MeshFilter>().sharedMesh = look.Mesh;
                MeshRenderer shown = at.GetComponent<MeshRenderer>();
                Material m = shown.sharedMaterial;
                if (m != null)
                {
                    m.SetTexture("_MainTex", look.Color);
                    m.SetTexture("_BumpMap", look.Bumps);
                    // (The game's wood and metal are dark, made for its own light.)
                    m.SetColor("_Color", new Color(1.4f, 1.4f, 1.4f));
                    if (k.Staff && shown.sharedMaterials.Length == 1)
                    {
                        // Its crystal glows, faintly, as there.
                        var crystal = new Material(m);
                        crystal.EnableKeyword("_EMISSION");
                        crystal.SetTexture("_EmissionMap", look.Color);
                        crystal.SetColor("_EmissionColor", new Color(0.2f, 0.45f, 0.8f));
                        shown.sharedMaterials = new[] { m, crystal };
                    }
                }
                if (look.Icon != null)
                {
                    k.Made.GetComponent<ItemDrop>().m_itemData.m_shared.m_icons = new[] { look.Icon };
                }
            }
            catch (Exception e)
            {
                Plugin.Report($"catalysts: {k.Name} has no looks: {e.Message}");
            }
        }
    }
}
