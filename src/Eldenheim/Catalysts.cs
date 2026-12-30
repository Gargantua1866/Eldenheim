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
    /// Elden Ring's staffs (sorceries) and seals (incantations) as Valheim items: three or four for each biome, made of what is
    /// found there, as strong as that biome's weapons, most of them stronger still with one school of spells. The items are there with or without Elden Ring's data (a dedicated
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
            /// <summary>What it blocks: a staff more by its tier, a seal next to nothing.</summary>
            public float Blocks => Staff ? StaffBlocks : 1f;
            private float StaffBlocks => 4f + 4f * Tier;
            /// <summary>How much of Valheim's wear for a block it takes: that is the damage over the block power, all of it for a seal, so a seal wears as a staff of its tier does.</summary>
            public float BlockWear => Blocks / StaffBlocks;
            /// <summary>What Valheim's Forge of Potential takes for a level of it: a battle idol, one of its biome's, as for Valheim's own weapons (the Meadows' wooden one is the first).</summary>
            public string Idol => $"Upgrader{Tier - 1}Weapon";
            /// <summary>The Staff of the Great Beyond, for sorceries and incantations.</summary>
            public bool Both => Id == GreatBeyond;
            public bool Casts(Spell s) => Both || Staff == s.Sorcery;
            public GameObject Made;
            /// <summary>How large it is drawn, against Elden Ring's.</summary>
            public float Size = 1f;

            /// <summary>What it does for a spell while it is in either hand, whichever casts: for the spells of its school (as the game numbers them, a Magic row's 0x62 and 0x63) this much % more damage; for every spell this much % quicker, for every sorcery this much % dearer.</summary>
            public int School, More, Quicker, Dearer;
            private string _of;

            public Kind With(int school = 0, string of = null, int more = 0, int quicker = 0, int dearer = 0)
            {
                (School, _of, More, Quicker, Dearer) = (school, of, more, quicker, dearer);
                return this;
            }

            public bool Boosts(Spell s) => School > 0 && (s.U8(0x62) == School || s.U8(0x63) == School);

            /// <summary>Its own words, and a line for each thing it does for spells.</summary>
            public string Says => About + string.Concat(new[] { (More, $"Enhances {_of}"), (Quicker, "Speeds up casting"), (Dearer, "Raises the Eitr cost of sorceries") }
                .Where(d => d.Item1 > 0).Select(d => $"\n{d.Item2} by <color=orange>{d.Item1}%</color>"));
        }

        private const int GreatBeyond = 33510000, Lusat = 33240000;

        private static Kind New(int tier, int id, string prefab, string name, string station, string about, params (string, int, int)[] of) => new Kind
        {
            Tier = tier, Id = id, Prefab = "Eldenheim" + prefab, Name = name, Station = station, About = about, Of = of,
            // (The Great Beyond's is 13% under its tier's: a third less, as was asked first, would put it under the Plains' 92. Lusat's is 15% over.)
            Power = id == GreatBeyond ? 97f : id == Lusat ? 175f : new[] { 16f, 32f, 52f, 72f, 92f, 112f, 132f, 152f }[tier - 1], PowerMore = id == GreatBeyond ? 5.5f : id == Lusat ? 6.9f : tier == 1 ? 4f : 6f,
        };

        private const string Bench = "piece_workbench", Forge = "forge", Galdr = "piece_magetable";

        public static readonly Kind[] All =
        {
            New(1, 33130000, "StaffAstrologer", "Astrologer's Staff", Bench, "Casts sorceries. A plain staff, the first of those who read the stars.",
                ("Wood", 10, 5), ("Flint", 4, 2), ("Resin", 8, 4), ("LeatherScraps", 2, 1)),
            New(2, 33120000, "StaffDigger", "Digger's Staff", Forge, "Casts sorceries. A miner's staff, its stone dug from the deep.",
                ("FineWood", 10, 5), ("Bronze", 4, 2), ("Thistle", 5, 2), ("BoneFragments", 8, 4)).With(4, "Stonedigger Sorceries", 20),
            New(2, 33260000, "StaffGuilty", "Staff of the Guilty", Forge, "Casts sorceries. A bough of thorns, with blood still on it.",
                ("RoundLog", 10, 5), ("Bronze", 4, 2), ("SurtlingCore", 2, 1), ("GreydwarfEye", 10, 5)).With(9, "Thorn Sorceries", 20),
            New(3, 33180000, "StaffPrinceOfDeath", "Prince of Death's Staff", Forge, "Casts sorceries. Roots grown round an eye that does not close.",
                ("ElderBark", 10, 5), ("Iron", 5, 2), ("WitheredBone", 3, 1), ("Guck", 4, 2)).With(10, "Death Sorceries", 10),
            New(3, 33280000, "StaffLoss", "Staff of Loss", Forge, "Casts sorceries. Its owner wished to be neither seen nor heard.",
                ("ElderBark", 10, 5), ("Iron", 5, 2), ("Chain", 2, 1), ("Ooze", 4, 2)).With(12, "Night Sorceries", 30),
            New(4, 33040000, "StaffCrystal", "Crystal Staff", Forge, "Casts sorceries. Grown from one clear crystal.",
                ("FineWood", 10, 5), ("Silver", 5, 2), ("Crystal", 4, 2), ("FreezeGland", 4, 2)).With(5, "Crystalian Sorceries", 10),
            New(4, 33210000, "StaffCarian", "Carian Glintstone Staff", Forge, "Casts sorceries. Carried by a royal house's knights beside the sword.",
                ("FineWood", 10, 5), ("Silver", 5, 2), ("Crystal", 2, 1), ("Obsidian", 6, 3)).With(2, "Carian Sword Sorceries", 15),
            New(5, 33520000, "StaffMaternal", "Maternal Staff", Forge, "Casts sorceries. Small fingers hold up something dark.",
                ("FineWood", 10, 5), ("BlackMetal", 5, 2), ("LinenThread", 4, 2), ("Tar", 4, 2)).With(16, "Finger Sorceries", 15),
            New(5, 33170000, "StaffGlintblade", "Carian Glintblade Staff", Forge, "Casts sorceries. Given to knights whose blades hang in the air.",
                ("FineWood", 10, 5), ("BlackMetal", 5, 2), ("LinenThread", 4, 2), ("Needle", 4, 2)).With(3, "Glintblade Sorceries", 15),
            New(6, 33090000, "StaffRegal", "Carian Regal Scepter", Galdr, "Casts sorceries. A royal house's scepter.",
                ("YggdrasilWood", 15, 5), ("Eitr", 12, 6), ("Softtissue", 8, 4), ("BlackCore", 1, 0)).With(1, "Full Moon Sorceries", 10),
            New(6, GreatBeyond, "StaffGreatBeyond", "Staff of the Great Beyond", Galdr, "Casts both sorceries and incantations, each a little weaker than a staff or a seal of the Mistlands would. Something far away listens.",
                ("YggdrasilWood", 15, 5), ("Eitr", 16, 8), ("GiantBloodSack", 4, 2), ("BlackCore", 2, 0)),
            New(7, 33250000, "StaffMeteorite", "Meteorite Staff", Galdr, "Casts sorceries. Set with a stone that fell from the sky.",
                ("Blackwood", 15, 5), ("FlametalNew", 5, 2), ("Eitr", 8, 4), ("GemstoneBlue", 1, 0)).With(11, "Gravity Sorceries", 30),
            New(7, 33050000, "StaffGelmir", "Gelmir Glintstone Staff", Galdr, "Casts sorceries. The staff of a serpent's sorcerers.",
                ("Blackwood", 15, 5), ("FlametalNew", 5, 2), ("SulfurStone", 12, 4), ("GemstoneRed", 1, 0)).With(8, "Magma Sorceries", 15),
            New(8, Lusat, "StaffLusat", "Lusat's Glintstone Staff", Galdr, "Casts sorceries. A great master's, heavy with raw glintstone.",
                ("Frostwood", 15, 5), ("Gold", 10, 5), ("NornThread", 5, 2), ("OrbFrostFire", 1, 0)).With(dearer: 50),
            New(8, 33230000, "StaffAzur", "Azur's Glintstone Staff", Galdr, "Casts sorceries. A great master's, who looked too long at the stars.",
                ("Frostwood", 15, 5), ("Gold", 8, 4), ("NornThread", 5, 2), ("OrbThunderBlood", 1, 0)).With(quicker: 20, dearer: 20),

            New(1, 34000000, "SealFinger", "Finger Seal", Bench, "Casts incantations. A plain seal, given to those with little but faith.",
                ("Resin", 6, 3), ("LeatherScraps", 2, 1), ("Flint", 2, 1), ("Dandelion", 2, 1)),
            New(2, 34040000, "SealClawmark", "Clawmark Seal", Forge, "Casts incantations. Marked by a beast's claw.",
                ("BjornPaw", 1, 0), ("Bronze", 4, 2), ("Blueberries", 5, 2), ("SurtlingCore", 2, 1)).With(23, "Bestial Incantations", 10),
            New(2, 34500000, "SealDryleaf", "Dryleaf Seal", Forge, "Casts incantations. A leaf for those who follow the kind one.",
                ("Bronze", 4, 2), ("AncientSeed", 2, 1), ("TrollHide", 2, 1), ("Dandelion", 5, 2)).With(34, "Ring of Light Incantations", 15),
            New(3, 34520000, "SealSpiraltree", "Spiraltree Seal", Forge, "Casts incantations. Cut in the shape of a winding tree.",
                ("ElderBark", 8, 4), ("Iron", 5, 2), ("WitheredBone", 3, 1), ("Bloodbag", 4, 2)).With(36, "Spiral Incantations", 20),
            New(4, 34030000, "SealGravelStone", "Gravel Stone Seal", Forge, "Casts incantations. A stone the ancient dragons shed.",
                ("Silver", 5, 2), ("WolfFang", 4, 2), ("Obsidian", 6, 3), ("FreezeGland", 4, 2)).With(22, "Dragon Cult Incantations", 15),
            New(4, 34080000, "SealDragonCommunion", "Dragon Communion Seal", Forge, "Casts incantations. For those who ate a dragon's heart.",
                ("Silver", 5, 2), ("TrophyHatchling", 1, 0), ("WolfHairBundle", 4, 2), ("FreezeGland", 4, 2)).With(25, "Dragon Communion Incantations", 15),
            New(5, 34010000, "SealGodslayer", "Godslayer's Seal", Forge, "Casts incantations. It holds down a black flame.",
                ("BlackMetal", 5, 2), ("LoxPelt", 2, 1), ("Tar", 4, 2), ("Needle", 4, 2)).With(20, "Godslayer Incantations", 10),
            New(6, 34090000, "SealFrenziedFlame", "Frenzied Flame Seal", Galdr, "Casts incantations. It looks back.",
                ("Eitr", 12, 6), ("Softtissue", 8, 4), ("BlackMarble", 10, 5), ("BlackCore", 1, 0)).With(26, "Frenzied Flame Incantations", 20),
            New(7, 34510000, "SealFireKnight", "Fire Knight's Seal", Galdr, "Casts incantations. A knight's, sworn to a flame.",
                ("FlametalNew", 5, 2), ("CharredBone", 10, 5), ("SulfurStone", 5, 2), ("GemstoneRed", 1, 0)).With(33, "Messmer's Flame Incantations", 15),
            New(8, 34020000, "SealGiant", "Giant's Seal", Galdr, "Casts incantations. It belonged to the giants of a snowbound peak, who served a flame.",
                ("Gold", 8, 4), ("MooseHide", 4, 2), ("NornThread", 5, 2), ("OrbThunderBlood", 1, 0)).With(21, "Giants' Flame Incantations", 20),
            New(8, 34060000, "SealGoldenOrder", "Golden Order Seal", Galdr, "Casts incantations. A law, drawn in light.",
                ("Gold", 12, 6), ("MooseSinew", 4, 2), ("NornThread", 5, 2), ("OrbFrostFire", 1, 0)).With(24, "Golden Order Incantations", 10),
        };

        private static readonly Dictionary<string, Kind> ByName = All.ToDictionary(k => k.Name);

        /// <summary>What kind of catalyst an item is, or null.</summary>
        public static Kind Of(ItemDrop.ItemData item) => item != null && ByName.TryGetValue(item.m_shared.m_name, out Kind k) ? k : null;

        // ---- schools of spells locked till their catalyst is had (Settings.LockSpellSchools) ----

        /// <summary>How many of the catalysts this character has ever had in the inventory, by the list of things it knows that Valheim saves with it; -1: nothing is locked.</summary>
        public static int Known(Player p) => Settings.LockSpellSchools.Value ? All.Count(k => p.IsKnownMaterial(k.Name)) : -1;

        /// <summary>Whether its school's catalyst (one of them, of a spell of two schools) has yet to be had. Never what Elden Ring's classes begin with, nor what no catalyst makes stronger.</summary>
        public static bool Locked(Spell s, Player p)
        {
            if (!Settings.LockSpellSchools.Value || Array.IndexOf(Spells.OfClasses, s.Id) >= 0)
            {
                return false;
            }
            Kind[] of = Opens(s);
            return of.Length > 0 && !of.Any(k => p.IsKnownMaterial(k.Name));
        }

        /// <summary>The catalysts that make it stronger.</summary>
        public static Kind[] Opens(Spell s) => All.Where(k => k.Boosts(s)).ToArray();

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
            try
            {
                h.Patch(AccessTools.Method(typeof(VisEquipment), "AttachBackItem"), postfix: new HarmonyMethod(typeof(Catalysts), nameof(Sheathe)));
            }
            catch (Exception e)
            {
                Plugin.Report($"patch: catalysts (VisEquipment.AttachBackItem) failed: {e.Message}");
            }
        }

        // ---- sheathed ----

        /// <summary>What a sheathed staff or seal is called: it already hangs on its own hand's side (Controller.CrossSheathed).</summary>
        public const string Sheathed = "Eldenheim sheathed catalyst";

        /// <summary>
        /// How a staff hangs from Valheim's belt (BackTool_attach). As Elden Ring's do (its sheath 41, the body's points 50 and 49): at the hip across from its hand,
        /// its head ahead and a little up; 8 cm further out, Valheim's body and armour being wider, 25 cm higher and its head 5 degrees up.
        /// </summary>
        private static void Hang(Transform model, bool right)
        {
            model.localPosition = right ? new Vector3(0.0259f, -0.4944f, -0.1088f) : new Vector3(0.0347f, 0.0514f, 0.0038f);
            model.localRotation = right ? Quaternion.LookRotation(new Vector3(-0.8768f, 0.1875f, -0.4428f), new Vector3(-0.3036f, 0.4984f, 0.8121f))
                : Quaternion.LookRotation(new Vector3(-0.8793f, 0.0305f, -0.4752f), new Vector3(-0.3241f, -0.7695f, 0.5503f));
        }

        private static void Sheathe(int hash, bool rightHand, GameObject __result)
        {
            if (__result == null || !Array.Exists(All, k => k.Prefab.GetStableHashCode() == hash))
            {
                return;
            }
            __result.name = Sheathed;
            Transform model = __result.transform.Find("model");
            if (model != null)
            {
                Hang(model, rightHand);
            }
        }

        private static Transform _shelf;
        /// <summary>What Valheim's own staffs are of: Unity's Standard, with bumps and a glow (the club's has no glow).</summary>
        private static Material _glows;
        private const float SealSize = 1.5f;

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
            _glows = items.TryGetValue("StaffFireball", out GameObject staff) ? staff.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
                .FirstOrDefault(m => m != null && m.shader.name == "Standard" && m.IsKeywordEnabled("_EMISSION") && m.IsKeywordEnabled("_NORMALMAP")) : null;
            if (_glows == null)
            {
                Plugin.Report("catalysts: Valheim's Staff of Embers has no material to make theirs from: no glow, and their colours wrong");
            }
            foreach (Kind k in All)
            {
                k.Made = k.Made != null ? k.Made : Make(k, like);
                __instance.m_items.Add(k.Made);
                items[k.Prefab] = k.Made;
            }
            if (Shards.Make(items, _shelf) is GameObject shards)
            {
                __instance.m_items.Add(shards);
            }
            else
            {
                Plugin.Report("Starlight Shards: Valheim has no Crystal to make them from: there are none");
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
                if (items.TryGetValue(k.Idol, out GameObject idol))
                {
                    // (Only the Forge of Potential counts or shows it, and there it is all that is asked.)
                    recipe.m_resources = recipe.m_resources.Append(new Piece.Requirement
                    {
                        m_resItem = idol.GetComponent<ItemDrop>(), m_amount = 1, m_amountPerLevel = 0, m_upgraderResource = true, m_recover = false,
                    }).ToArray();
                }
                else
                {
                    Plugin.Report($"catalysts: the Forge of Potential doesn't take {k.Name}: Valheim has no {k.Idol}");
                }
                __instance.m_recipes.Add(recipe);
            }
        }

        private static void AddPrefabs(ZNetScene __instance)
        {
            if (All[0].Made == null)
            {
                AddItems(ObjectDB.instance);
            }
            __instance.m_prefabs.AddRange(All.Select(k => k.Made).Append(Shards.Made).Where(m => m != null && !__instance.m_prefabs.Contains(m)));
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
            Material material = _glows != null ? _glows : look != null ? look.sharedMaterial : null;
            Mesh mesh = look != null ? look.GetComponent<MeshFilter>()?.sharedMesh : null;
            foreach (Transform child in made.transform.Cast<Transform>().ToList())
            {
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            }
            foreach (Collider c in made.GetComponents<Collider>())
            {
                UnityEngine.Object.DestroyImmediate(c);
            }
            // Sheathed: a staff its model again, a seal nothing at all. (Valheim takes the first of the two there is, so before the other; off, else it shows on the ground.)
            var back = new GameObject("attach_back") { layer = made.layer };
            back.SetActive(false);
            back.transform.SetParent(made.transform, false);
            var attach = new GameObject("attach") { layer = made.layer };
            attach.transform.SetParent(made.transform, false);
            var model = new GameObject("model", typeof(MeshFilter), typeof(MeshRenderer)) { layer = made.layer };
            model.transform.SetParent(attach.transform, false);
            model.GetComponent<MeshFilter>().sharedMesh = mesh;
            model.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (k.Staff)
            {
                GameObject hangs = UnityEngine.Object.Instantiate(model, back.transform);
                hangs.name = "model";
                Hang(hangs.transform, true);
            }
            made.AddComponent<BoxCollider>().size = k.Staff ? new Vector3(0.12f, 0.12f, 1.4f) : new Vector3(0.15f, 0.15f, 0.15f);

            ItemDrop.ItemData.SharedData s = made.GetComponent<ItemDrop>().m_itemData.m_shared;
            s.m_name = k.Name;
            s.m_description = k.Says;
            s.m_itemType = ItemDrop.ItemData.ItemType.OneHandedWeapon;
            // Sheathed at the belt, not on the back.
            s.m_attachOverride = ItemDrop.ItemData.ItemType.Tool;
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
            s.m_blockPower = k.Blocks;
            s.m_blockPowerPerLevel = 0f;
            // (The rest is the club's: a blow or a weapon skill that hits takes 1, a block the damage over the block power (a seal's less: BlockWear), a cast 1 (Controller.WearCatalyst); at 0 it is put away, not lost, and its station mends it.)
            s.m_useDurability = true;
            s.m_maxDurability = 300f;
            s.m_durabilityPerLevel = 50f;
            made.GetComponent<ItemDrop>().m_itemData.m_durability = s.m_maxDurability;
            s.m_movementModifier = 0f;
            made.GetComponent<ItemDrop>().m_itemData.m_dropPrefab = made;
            k.Made = made;  // (now: it is dressed only once it is there)
            Dress(k);
            return made;
        }

        // ---- their looks ----

        private static string _dir;
        private static readonly Dictionary<int, (Mesh Mesh, Material[] Of, Sprite Icon)> Looks = new Dictionary<int, (Mesh, Material[], Sprite)>();

        /// <summary>The data is there: the items get the game's pictures and models.</summary>
        public static void Dress(string dir)
        {
            _dir = Path.Combine(dir, "spells");
            Looks.Clear();
            foreach (Kind k in All)
            {
                Dress(k);
            }
            Shards.Dress(_dir);
            Magic.Icons(Icon(33130000), Icon(34000000), Icon(34510000));
        }

        /// <summary>An item's picture; of a staff (a thin line from corner to corner) the part with its head, larger.</summary>
        private static Sprite Icon(int id)
        {
            Sprite all = SkillWheel.Load(Path.Combine(_dir, "icons", id + ".png"));
            if (all == null || id >= 34000000)
            {
                return all;
            }
            const float shown = 0.56f;
            Texture2D t = all.texture;
            Sprite head = Sprite.Create(t, new Rect(t.width * (1f - shown), t.height * (1f - shown), t.width * shown, t.height * shown), new Vector2(0.5f, 0.5f));
            head.name = all.name;
            return head;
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
                Transform at = k.Made.transform.Find("attach/model");
                MeshRenderer shown = at.GetComponent<MeshRenderer>();
                if (!Looks.TryGetValue(k.Id, out var look))
                {
                    (Mesh mesh, Material[] of) = FxDraw.Held(Path.Combine(_dir, "catalysts", c.Model), shown.sharedMaterial, Controller.SheenShader);
                    Looks[k.Id] = look = (mesh, of, Icon(k.Id));
                }
                // (Three of the seals are no more than the effect that is always on them.)
                at.GetComponent<MeshFilter>().sharedMesh = look.Mesh;
                shown.sharedMaterials = look.Of;
                k.Size = k.Staff || look.Mesh == null ? 1f : SealSize;
                at.localScale = Vector3.one * k.Size;
                if (k.Made.transform.Find("attach_back/model") is Transform hangs && hangs != null)
                {
                    hangs.GetComponent<MeshFilter>().sharedMesh = look.Mesh;
                    hangs.GetComponent<MeshRenderer>().sharedMaterials = look.Of;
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
