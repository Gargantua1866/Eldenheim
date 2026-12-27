using System;
using System.Collections.Generic;
using System.Linq;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using VPlayer = global::Player;

namespace Eldenheim
{
    /// <summary>
    /// One of Elden Ring's effects (SpEffectParam) as a status effect of Valheim's: healing, harm over time, buffs, coats on the
    /// weapon, auras. Made from its row when Valheim asks for one by its name's hash, so nothing is added to Valheim's lists, and
    /// it goes to whichever game owns the character as Valheim's own do.
    /// </summary>
    internal sealed class SpellStatus : StatusEffect
    {
        public int Id;
        /// <summary>Whether it does or shows anything here.</summary>
        public bool Matters;

        /// <summary>Its row, and those it keeps bringing on while it lasts.</summary>
        private Row[] _rows;
        // Physical, magic, fire, lightning, holy: what the character deals, takes, and takes while blocking.
        private float[] _deals, _takes, _guards;
        /// <summary>What Valheim calls resistant: its own levels, of its own kinds of damage.</summary>
        private List<HitData.DamageModPair> _resists;
        private float[] _next;
        private float _clock, _level = 1f, _due, _dueAt, _stamina;
        private bool _once, _sick;
        private float _rolledAt = -1f;
        private HashSet<Character> _pricked;
        private int _blows;
        private ItemDrop.ItemData _weapon;
        private int _spell;

        /// <summary>
        /// Its kind, of which one lasts at a time, the newest: a body's (151), an aura (160), a slow healing (161), an armament's (162),
        /// a shield's (163), quiet steps (154), what weakens (157), a poison, a rot, a frostbite. Lower ones go with anything.
        /// </summary>
        private int Kind => _rows[0].U16(0x13E);

        private const int Bait = 481, Causality = 1676000, Thorns = 21490000, Immutable = 1674000, Unheard = 1651000, UnheardToo = 1651002;
        /// <summary>Law of Causality struck back: a second of gathering, then the blast. Law of Regression: on its caster, on the others near.</summary>
        private const int Gathers = 1676010, Regresses = 1673000, RegressesToo = 1673020;
        internal const int Blast = 1676007;

        internal const int Unseen = 1467000, Dark = 1653001;
        /// <summary>Fia's Mist's death blight, which kills only players in the game: here Valheim's spirit damage over time. Freezing Mist's frostbite, and all spells': Valheim's frost.</summary>
        internal const int Blight = 1502000, Chill = 1442000;
        private const int FiasMist = 5020;
        private const float MistLasts = 10f, CloudLasts = 4f, BlightEach = 30f;
        /// <summary>Fire's Deadly Sin, and held longer.</summary>
        private static readonly int[] Sins = { 1790000, 1790010 };
        /// <summary>How many hits Law of Causality waits for.</summary>
        private const int Blows = 5;
        /// <summary>Frozen Armament: a moment of Valheim's frost with each blow, as Frostner's, not Elden Ring's build-up.</summary>
        private const int FrozenArmament = 1449000, BlackFlameBlade = 1626000;
        private const float FrozenFor = 2f;

        /// <summary>Immutable Shield: all but physical damage by half, not none of it as in the game.</summary>
        private const float ImmutableTakes = 0.5f;

        // ---- made from the row ----

        private static readonly Dictionary<int, SpellStatus> Made = new Dictionary<int, SpellStatus>();
        private static readonly Dictionary<int, int> Ids = new Dictionary<int, int>();
        private static int _of;

        public static int Hash(int id) => ("EldenheimSpell" + id).GetStableHashCode();

        /// <summary>By its name's hash; null: not one of these.</summary>
        public static SpellStatus ByHash(int hash)
        {
            if (_of != Spells.Lasting.Count)
            {
                _of = Spells.Lasting.Count;
                Ids.Clear();
                Made.Clear();
                foreach (int id in Spells.Lasting.Keys)
                {
                    Ids[Hash(id)] = id;
                }
            }
            return Ids.TryGetValue(hash, out int found) ? Of(found) : null;
        }

        public static SpellStatus Of(int id)
        {
            if (Made.TryGetValue(id, out SpellStatus s) && s != null || !Spells.Lasting.TryGetValue(id, out Row row))
            {
                return s;
            }
            s = CreateInstance<SpellStatus>();
            s.name = "EldenheimSpell" + id;
            s.m_name = "";
            s.Read(id, row);
            Made[id] = s;
            return s;
        }

        private void Read(int id, Row row)
        {
            Id = id;
            m_ttl = Mathf.Max(row.F32(8), id == Bait ? 4f : 1f) / (Sickens(row) ? Sooner : 1f);  // (one of a moment stays a second, for the others to see what it looks like)
            var rows = new List<Row> { row };
            for (Row r = row; rows.Count < 4 && Spells.Lasting.TryGetValue(r.I32(0x128), out Row next) && !rows.Contains(next) && r.F32(0xC) > 0f && r.F32(0xC) <= 1f; r = next)
            {
                rows.Add(next);
            }
            _rows = rows.ToArray();
            _deals = Rates(false, 0x2A0, 0x2A4, 0x2A8, 0x2AC, 0x2B0);
            float[] takes = Rates(false, 0x274, 0x278, 0x27C, 0x280, 0x284), cuts = Rates(false, 0x28, 0x2C, 0x30, 0x34, 0x1D0);
            _takes = takes.Select((t, i) => t * cuts[i]).ToArray();
            _takes[4] = Mathf.Max(1f, _takes[4]);  // (no buff against holy damage: nothing in Valheim deals it)
            Resist();
            _guards = Rates(true, 0x28, 0x2C, 0x30, 0x34, 0x1D0).Select(g => id == Immutable ? Mathf.Max(g, ImmutableTakes) : g).ToArray();
            _stamina = rows.Sum(r => r.I32(0xB8)) / 45f;  // (against the 45 a second everyone has)
            bool shows = Spells.Looks.TryGetValue(row.I32(0x170), out Row look) && (look.I32(0) > 0 || look.I32(8) > 0);
            Matters = shows || _resists.Count > 0 || _deals.Concat(_takes).Concat(_guards).Any(r => r != 1f) || rows.Any(r => Changes(r) || Judge(r) > 0) || row.U8(0x158) == 1
                || new[] { Bait, Causality, Thorns, Unseen, Unheard, UnheardToo, Dark }.Contains(id) || Magic.BuildUps.Any(at => row.I32(at) < 0);
        }

        /// <summary>Poison and rot: in the game 90 seconds of little harm, against health far beyond Valheim's. Here a fifth as long, each second twice as bad.</summary>
        private static bool Sickens(Row r) => r.I32(0xCC) > 0 || r.I32(0xD0) > 0;

        private const float Sooner = 5f, Worse = 2f;

        /// <summary>
        /// A body's guard against one kind of damage in Valheim's terms, as armour has it: the game's 35% less is slightly resistant, its 60%
        /// less resistant. Magic isn't one of Valheim's kinds: those two by hand, and against its frost.
        /// </summary>
        private void Resist()
        {
            _resists = new List<HitData.DamageModPair>();
            for (int i = 0; i < 4; i++)
            {
                if (_takes[i] > 0.85f)
                {
                    continue;
                }
                bool more = _takes[i] < 0.5f;
                _takes[i] = i != 1 ? 1f : more ? 0.5f : 0.75f;
                foreach (HitData.DamageType kind in i == 0 ? new[] { HitData.DamageType.Blunt, HitData.DamageType.Slash, HitData.DamageType.Pierce }
                    : new[] { i == 1 ? HitData.DamageType.Frost : i == 2 ? HitData.DamageType.Fire : HitData.DamageType.Lightning })
                {
                    _resists.Add(new HitData.DamageModPair { m_type = kind, m_modifier = more ? HitData.DamageModifier.Resistant : HitData.DamageModifier.SlightlyResistant });
                }
            }
        }

        public override void ModifyDamageMods(ref HitData.DamageModifiers modifiers) => modifiers.Apply(_resists);

        /// <summary>Those of the rows for a raised shield (guard), or the others, together.</summary>
        private float[] Rates(bool guard, params int[] at) =>
            at.Select(a => _rows.Where(r => r.U8(0x158) == 2 == guard).Aggregate(1f, (all, r) => all * r.F32(a))).ToArray();

        private static bool Changes(Row r) => r.F32(0x9C) != 0f || r.I32(0xA0) != 0 || r.F32(0xA4) != 0f || r.I32(0xA8) != 0;

        /// <summary>Strikes or shoots by itself (3010 is Carian Retaliation's, done as it catches a shot; the 2100s are only looks; Electrocharge's 3100 is a shot without damage, its 3105 nothing in the game's files: Controller.Charge).</summary>
        private static int Judge(Row r) => r.I32(0x98) == 3000 || r.I32(0x98) == 3005 ? 3000 : 0;

        /// <summary>Once each time it comes, not again and again while it lasts.</summary>
        private bool Once(Row r) => r.F32(0xC) <= 0f || r.F32(0xC) >= m_ttl;

        // ---- on someone ----

        private bool Foe => _level > 1.5f;

        /// <summary>The look of its own that stays, or that of what it keeps bringing on (Dragonbolt of Florissax's).</summary>
        internal Row Stays => _rows.Select(r => Spells.Looks.TryGetValue(r.I32(0x170), out Row look) && look.I32(0) > 0 ? look : null).FirstOrDefault(look => look != null);

        /// <summary>On the right hand's weapon; on the left hand's shield.</summary>
        private bool Coat => _rows[0].U8(0x158) == 1;
        private bool Shields => _rows[0].U8(0x158) == 2;

        public override void Setup(Character character)
        {
            _next = _rows.Select(r => r.F32(0xC)).ToArray();
            bool frost = _rows[0].I32(0x1A8) > 0 || Id == Blight;
            base.Setup(character);
            if (!character.IsPlayer() && !frost && !Magic.BuildUps.Take(3).Any(at => _rows[0].I32(at) > 0))
            {
                Controller.WearOn(character, this);
            }
        }

        /// <summary>The spell it is of, and how strong (Magic.Strength). Also as it comes again.</summary>
        public override void SetLevel(int itemLevel, float skillLevel)
        {
            _level = skillLevel;
            _once = true;
            _paid = _clock;
            _blasted = false;
            _blows = 0;
            _spell = itemLevel;
            m_ttl = Of(Id).m_ttl;  // (come again as it was about to end)
            if (Id == Blight || Id == Chill)
            {
                _sick = true;
                m_ttl = 0.01f;
                Mist();
                return;
            }
            _sick = Foe && Sickens(_rows[0]);
            if (_sick)
            {
                Poison(m_hitVariant >= 0 ? m_hitVariant / Whole : 1f);
                m_ttl = 0.01f;
                return;
            }
            foreach (StatusEffect se in m_character.GetSEMan().GetStatusEffects())
            {
                if (Kind >= 100 && se is SpellStatus old && old != this && old.Kind == Kind && old._spell != _spell)
                {
                    old.m_ttl = 0.01f;
                }
            }
            _weapon = Coat ? Mine?.Right : Shields ? Mine?.Left : null;
            if (_weapon != null && Coat)
            {
                Mine.EndSkillBuffs(_weapon);
            }
            // (One picture a spell, however many effects it is of.)
            bool told = m_character.GetSEMan().GetStatusEffects().Any(se => se is SpellStatus other && other != this && other._spell == _spell && other.m_icon != null);
            if (Spells.Get(itemLevel) is Spell spell && m_character.IsPlayer() && m_ttl >= 5f && !told)
            {
                m_name = spell.Name;
                m_tooltip = spell.Line + SE_Stats.GetDamageModifiersTooltipString(_resists) + (_takes[1] == 0.75f ? "\nSlightly resistant VS Magic" : _takes[1] == 0.5f ? "\nResistant VS Magic" : "");
                m_icon = Controller.Picture(spell.Id);
            }
        }

        /// <summary>How much of a poison or a rot this brings, in these, goes along as the variant.</summary>
        internal const float Whole = 1000f;

        private static readonly AccessTools.FieldRef<SE_Poison, float> Left = AccessTools.FieldRefAccess<SE_Poison, float>("m_damageLeft");
        private static readonly AccessTools.FieldRef<SE_Poison, float> Each = AccessTools.FieldRefAccess<SE_Poison, float>("m_damagePerHit");

        /// <summary>
        /// An enemy's poison or rot is Valheim's own poison: the same status effect, the same tick each second, its resistances. This much of the
        /// whole time of it is added to what they have; it does each second what the worst of them does, no longer than one whole one lasts.
        /// </summary>
        private void Poison(float share)
        {
            Row r = _rows[0];
            float each = (r.F32(0x9C) / 100f * m_character.GetMaxHealth() * (Combat.Boss(m_character) ? 0.1f : 1f) + r.I32(0xA0) / 152f * _level) * Worse * Settings.SpellDamageScale.Value / Mathf.Max(r.F32(0xC), 0.1f);
            var hit = new HitData();
            hit.m_damage.m_poison = each;
            hit.ApplyResistance(m_character.GetDamageModifiers(), out _);
            each = hit.m_damage.m_poison;
            SEMan seman = m_character.GetSEMan();
            if (each <= 0f || !((seman.GetStatusEffect(SEMan.s_statusEffectPoison) ?? seman.AddStatusEffect(SEMan.s_statusEffectPoison)) is SE_Poison poison))
            {
                return;
            }
            float left = Mathf.Max(0f, Left(poison)), most = Mathf.Max(left, each * m_ttl);
            Each(poison) = each = left > 0f ? Mathf.Max(each, Each(poison)) : each;
            Left(poison) = left = Mathf.Min(left + each * m_ttl * share, most);
            poison.m_ttl = Mathf.Max(1f, left / each);
            poison.ResetTime();
        }

        private static readonly AccessTools.FieldRef<SE_Burning, float> SpiritLeft = AccessTools.FieldRefAccess<SE_Burning, float>("m_spiritDamageLeft");
        private static readonly AccessTools.FieldRef<SE_Burning, float> SpiritEach = AccessTools.FieldRefAccess<SE_Burning, float>("m_spiritDamagePerHit");

        /// <summary>How much of this someone's own resistances let through; 0: immune.</summary>
        internal static float Through(Character who, HitData.DamageTypes damage)
        {
            var hit = new HitData { m_damage = damage };
            hit.ApplyResistance(who.GetDamageModifiers(), out _);
            return hit.m_damage.GetTotalDamage();
        }

        /// <summary>
        /// Valheim's own spirit or frost status, so many seconds of it from now (a frost that lasts longer goes on), on those Valheim's spirit or frost damage hurts (few that live take the
        /// first). The spirit damage is put there directly, each second as much.
        /// </summary>
        private void Mist()
        {
            float through = Through(m_character, Id == Blight ? new HitData.DamageTypes { m_spirit = 1f } : new HitData.DamageTypes { m_frost = 1f });
            if (through <= 0f)
            {
                return;
            }
            SEMan seman = m_character.GetSEMan();
            int kind = Id == Blight ? SEMan.s_statusEffectSpirit : SEMan.s_statusEffectFrost;
            StatusEffect se = seman.GetStatusEffect(kind) ?? seman.AddStatusEffect(kind);
            if (se == null)
            {
                return;
            }
            float lasts = Id == Chill && Spells.Get(_spell) is Spell cold ? cold.Frost : _spell == Magic.DeathLightning ? CloudLasts : MistLasts;
            if (se.GetRemaningTime() < lasts)
            {
                se.m_ttl = lasts;
                se.ResetTime();
            }
            if (se is SE_Burning spirit && spirit != null)
            {
                float each = Mathf.Max(SpiritEach(spirit), BlightEach * spirit.m_damageInterval / 152f * _level * Settings.SpellDamageScale.Value * through * (Combat.Boss(m_character) ? 0.5f : 1f));
                (SpiritEach(spirit), SpiritLeft(spirit)) = (each, each * se.GetRemaningTime() / spirit.m_damageInterval);
            }
        }

        private Controller Mine => m_character is VPlayer p ? Controller.For(p) : null;

        public override void UpdateStatusEffect(float dt)
        {
            base.UpdateStatusEffect(dt);
            if (_sick)
            {
                return;
            }
            _clock += dt;
            if (_once)
            {
                _once = false;
                foreach (Row r in _rows.Where(Once))
                {
                    Tick(r);
                }
                Cure();
                if (Id == Regresses || Id == RegressesToo)
                {
                    Regress();
                }
                if (Sins.Contains(Id))
                {
                    m_character.GetSEMan().GetStatusEffects().Where(IsCold).ToList().ForEach(se => se.m_ttl = 0.01f);
                }
            }
            for (int i = 0; i < _rows.Length; i++)
            {
                Row r = _rows[i];
                while (!Once(r) && _clock >= _next[i])
                {
                    _next[i] += r.F32(0xC);
                    Tick(r);
                    if (Judge(r) is int judge && judge > 0 && m_character is VPlayer)
                    {
                        Magic.Soon.Enqueue(() => Mine?.Judge(judge, Magic.Auras.TryGetValue(Id, out Magic.Cast c) ? c : null));
                    }
                }
            }
            // (Harm of a tenth of a second at a time shows as one number each half.)
            if (_due > 0f && (_clock >= _dueAt || IsDone()))
            {
                _dueAt = _clock + 0.5f;
                var hit = new HitData { m_point = m_character.GetCenterPoint(), m_hitType = HitData.HitType.PlayerHit };
                hit.m_damage.m_damage = _due;
                _due = 0f;
                m_character.ApplyDamage(hit, true, false);
            }
            if (Id == Gathers && IsDone() && !_blasted && m_character is VPlayer struck)
            {
                _blasted = true;
                Magic.Soon.Enqueue(() =>
                {
                    struck.GetSEMan().AddStatusEffect(Hash(Blast), true, 0, 1f);
                    Mine?.Judge(3020, Magic.Auras.TryGetValue(Causality, out Magic.Cast of) ? of : null);
                });
            }
            if (_weapon != null && Mine is Controller c && ((Shields ? c.Left : c.Right) != _weapon && !c.Sheathed(_weapon) || Coat && c.SkillBuffed(_weapon)))
            {
                m_ttl = 0.01f;  // put away for another (not only on the back), or a skill's buff on it since: the coat is gone
            }
            if (Id == Thorns && m_character is VPlayer)
            {
                float roll = Mine.RollFrame;
                if (roll >= 0f && Magic.Auras.TryGetValue(Id, out Magic.Cast cast))
                {
                    // (One roll straight out of another starts at its first frame again.)
                    HashSet<Character> pricked = _pricked = _rolledAt < 0f || roll < _rolledAt ? new HashSet<Character>() : _pricked;
                    Magic.Soon.Enqueue(() => Mine?.Prick(cast, pricked));
                }
                _rolledAt = roll;
            }
            if (Id == Bait && m_character.GetBaseAI() is MonsterAI ai)
            {
                // (With no one to go for, as it was, they only wandered off from it.)
                StaticTarget bait = Baits.Where(b => b != null).OrderBy(b => Vector3.Distance(b.transform.position, ai.transform.position)).FirstOrDefault();
                if (bait != null && !(ai.IsAggravatable() && !ai.IsAggravated()))
                {
                    (Target(ai), Static(ai), Looks(ai)) = (null, bait, 1f);
                }
            }
        }

        /// <summary>Shadow Bait's, each game's own (every one plays every caster's spells): what Valheim's creatures go to and strike, as at a wall.</summary>
        private static readonly List<StaticTarget> Baits = new List<StaticTarget>();

        internal static void Lay(Vector3 at, float lasts)
        {
            Baits.RemoveAll(b => b == null);
            StaticTarget bait = new GameObject("eldenheim-bait").AddComponent<StaticTarget>();
            bait.transform.position = at;
            // (Nothing to bump into: its middle is told, not found from its colliders.)
            (BaitBody(bait), BaitMiddle(bait), BaitKnown(bait)) = (new List<Collider>(), Vector3.up * 0.5f, true);
            Destroy(bait.gameObject, lasts);
            Baits.Add(bait);
        }

        private static readonly AccessTools.FieldRef<StaticTarget, List<Collider>> BaitBody = AccessTools.FieldRefAccess<StaticTarget, List<Collider>>("m_colliders");
        private static readonly AccessTools.FieldRef<StaticTarget, Vector3> BaitMiddle = AccessTools.FieldRefAccess<StaticTarget, Vector3>("m_localCenter");
        private static readonly AccessTools.FieldRef<StaticTarget, bool> BaitKnown = AccessTools.FieldRefAccess<StaticTarget, bool>("m_haveCenter");
        private static readonly AccessTools.FieldRef<MonsterAI, StaticTarget> Static = AccessTools.FieldRefAccess<MonsterAI, StaticTarget>("m_targetStatic");

        private static readonly int[] Colds = { SEMan.s_statusEffectCold, SEMan.s_statusEffectFreezing, SEMan.s_statusEffectFrost, SEMan.s_statusEffectWet };

        internal static bool IsCold(StatusEffect se) => se != null && Array.IndexOf(Colds, se.NameHash()) >= 0;

        /// <summary>Whether Fire's Deadly Sin burns on them.</summary>
        internal static bool Burns(Character who) => who != null && who.IsPlayer() && Sins.Any(id => who.GetSEMan().HaveStatusEffect(Hash(id)));

        /// <summary>Of Valheim's, by how their names begin: what trinkets give, and what harms. (The cold and the freezing are the weather's.)</summary>
        private static readonly string[] Regressed = { "Trinket", "AdrenalineRush", "Burning", "Poison", "Spirit", "Frost", "Lightning", "Tared", "Wet", "Smoked", "Slimed", "Puke", "Harpooned", "Immobilized", "Potion_" };
        /// <summary>...and on anyone, enemies too: the Staff of Protection's and the fuling shaman's barriers, and Northern Vengeance's sphere.</summary>
        private static readonly string[] Barriers = { "Staff_shield", "GoblinShaman_shield", "Staff_FrostOrbs" };

        /// <summary>Law of Regression: all that Eldenheim's spells and skills have put on a player goes, what trinkets have, and what harms; meads, and magic barriers; of an enemy what helps it, barriers too. Not food or rest.</summary>
        private void Regress()
        {
            foreach (StatusEffect se in m_character.GetSEMan().GetStatusEffects())
            {
                if (se is SpellStatus s ? s != this && (m_character.IsPlayer() || !s.Foe && !s._sick) : Array.Exists(Barriers, n => se.name.StartsWith(n)) || m_character.IsPlayer() && Array.Exists(Regressed, n => se.name.StartsWith(n)))
                {
                    se.m_ttl = 0.01f;
                }
            }
            if (m_character is VPlayer p)
            {
                p.GetInventory().GetAllItems().ForEach(i => Mine?.EndSkillBuffs(i));
            }
        }

        private bool _blasted;
        private float _paid;

        private static readonly AccessTools.FieldRef<MonsterAI, Character> Target = AccessTools.FieldRefAccess<MonsterAI, Character>("m_targetCreature");
        private static readonly AccessTools.FieldRef<MonsterAI, float> Looks = AccessTools.FieldRefAccess<MonsterAI, float>("m_updateTargetTimer");

        private const float PaysFor = 5f;

        /// <summary>The thorn sorceries' price in blood: Briars of Sin's, of Punishment's, Mantle of Thorns's and Impenetrable Thorns's.</summary>
        private static readonly int[] Briars = { 1490000, 1491000, 21490002, 21491000 };

        private void Tick(Row r)
        {
            float share = r.F32(0x9C) / 100f, points = r.I32(0xA0), max = m_character.GetMaxHealth();
            if (Heals(r) > 0f)
            {
                m_character.Heal(Heals(r) * max * Mathf.Min(_level, 1f), r.F32(0xC) <= 0f);
            }
            else if (Foe)
            {
                float harm = (share * max * (Combat.Boss(m_character) ? 0.1f : 1f) + points / 152f * _level) * (Sickens(r) ? Worse : 1f) * Settings.SpellDamageScale.Value;
                // A heal on the undead spirit, and a share of the health that no bar brings is the black flame's burn: as resisted as Valheim's.
                _due += Id == 474 || Id == 475 ? Through(m_character, new HitData.DamageTypes { m_spirit = harm })
                    : share > 0f && !Magic.BuildUps.Any(at => r.I32(at) > 0) ? Through(m_character, new HitData.DamageTypes { m_fire = harm }) : harm;
            }
            else if (share > 0f || points > 0f)
            {
                // The caster's own price in blood never kills. Paid for up to five seconds at once: each time the screen flashes red.
                if (_clock < _paid)
                {
                    return;
                }
                // (One of less than a second is kept for a whole one, for its look: Flame, Cleanse Me's fifth of a second hurt all that time, and twice.)
                bool brief = _rows[0].F32(8) < 1f;
                float each = Once(r) ? 0f : r.F32(0xC), ahead = brief ? _rows[0].F32(8) : Mathf.Min(PaysFor, m_ttl - _clock);
                float price = Mathf.Min((share + points / (Briars.Contains(Id) ? 1000f : 1450f)) * max * (each > 0f ? Mathf.Max(1f, Mathf.Round(ahead / each)) : 1f), m_character.GetHealth() - 1f);
                _paid = each <= 0f ? 0f : brief ? float.MaxValue : _clock + ahead - each / 2f;
                m_character.UseHealth(price);
                if (price > 0.05f)
                {
                    DamageText.instance?.ShowText(HitData.DamageModifier.Normal, m_character.GetTopPoint(), price, true);
                }
            }
            if (r.I32(0xA8) < 0 && m_character is VPlayer gains)
            {
                gains.AddEitr(-r.I32(0xA8));  // (the Starlight Shards')
            }
            if (r.F32(0xA4) + r.I32(0xA8) > 0f && m_character is VPlayer p)
            {
                p.UseEitr(Mathf.Min(p.GetEitr(), p.GetMaxEitr() * r.F32(0xA4) / 100f + r.I32(0xA8)));
            }
        }

        /// <summary>
        /// How much of someone's health it gives each time, by the strongest caster. (Points of health as a share of a middling caster's in Elden Ring;
        /// Valheim's health is a tenth to a quarter of that.)
        /// </summary>
        private static float Heals(Row r) => r.F32(0x9C) < 0f || r.I32(0xA0) < 0 ? -(r.F32(0x9C) / 100f + r.I32(0xA0) / 660f) : 0f;

        private void Cure()
        {
            bool any = false;
            foreach (int kind in Magic.BuildUps.Where(at => _rows[0].I32(at) < 0))
            {
                any = true;
                foreach (StatusEffect se in m_character.GetSEMan().GetStatusEffects())
                {
                    if (se is SpellStatus s && s._rows[0].I32(kind) > 0 || kind == 0xCC && se.NameHash() == SEMan.s_statusEffectPoison || kind == 0x1A8 && se.NameHash() == SEMan.s_statusEffectFrost)
                    {
                        se.m_ttl = 0.01f;
                    }
                }
            }
            if (any)
            {
                Magic.Forget(m_character);
            }
        }

        // ---- what it changes ----

        /// <summary>A hit's damage by these rates. (Valheim's frost goes with magic, its spirit with holy, as what is nearest to them.)</summary>
        private static void Scale(HitData hit, float[] by)
        {
            HitData.DamageTypes d = hit.m_damage;
            d.m_blunt *= by[0];
            d.m_slash *= by[0];
            d.m_pierce *= by[0];
            d.m_poison *= by[0];
            d.m_damage *= hit.m_skill == Magic.Intelligence ? by[1] : hit.m_skill == Magic.Faith ? by[4] : by[0];
            d.m_frost *= by[1];
            d.m_fire *= by[2];
            d.m_lightning *= by[3];
            d.m_spirit *= by[4];
            hit.m_damage = d;
        }

        /// <summary>What strikes, while a blow's damage is reckoned.</summary>
        private static ItemDrop.ItemData _strikes;

        /// <summary>Valheim's status effects on a blow of this weapon's: a coat only counts on the one it is on, not on another of its kind.</summary>
        internal static void Strengthen(VPlayer by, ItemDrop.ItemData with, Skills.SkillType skill, ref HitData hit)
        {
            _strikes = with;
            by.GetSEMan().ModifyAttack(skill, ref hit);
            _strikes = null;
        }

        public override void ModifyAttack(Skills.SkillType skill, ref HitData hitData)
        {
            Scale(hitData, _deals);
            if (!Coat || _weapon == null || skill != _weapon.m_shared.m_skillType || _strikes != null && _strikes != _weapon || !(m_character is VPlayer by) || !Magic.Auras.TryGetValue(Id, out Magic.Cast cast))
            {
                return;
            }
            // As strong as the catalyst it was cast with, and as this blow is against the weapon's plain one.
            float plain = _weapon.GetDamage().GetTotalPhysicalDamage() * Mathf.Lerp(0.4f, 1f, by.GetSkillFactor(skill));
            float share = Magic.Coats(cast) * (plain > 0f ? Mathf.Clamp(hitData.m_damage.GetTotalPhysicalDamage() / plain, 0f, 4f) : 1f);
            float[] adds = Spells.Adds(_rows[0]);
            Character who = hitData.m_hitCollider != null ? Projectile.FindHitObject(hitData.m_hitCollider)?.GetComponent<Character>() : null;
            hitData.m_damage.m_damage += share * adds[1] * (Magic.Resists(who) ? 0.5f : 1f);
            hitData.m_damage.m_fire += share * adds[2];
            hitData.m_damage.m_lightning += share * adds[3];
            hitData.m_damage.m_spirit += share * adds[4];
            if (who != null && Id == FrozenArmament)
            {
                Controller.Effect(who, SEMan.s_statusEffectFrost, FrozenFor);
            }
            else if (who != null && Id == BlackFlameBlade)
            {
                Controller.Show(Controller.Look.BlackBurn, who, who.GetCenterPoint());
                Magic.Affect(by, who, _rows[0].I32(0x12C), cast);
            }
            else if (who != null)
            {
                Magic.Affect(by, who, _rows[0].I32(0x12C), cast);
            }
        }

        public override void OnDamaged(HitData hit, Character attacker)
        {
            float frost = hit.m_damage.m_frost;
            Scale(hit, _takes);
            if (_resists.Count > 0)
            {
                hit.m_damage.m_frost = frost;  // (Valheim's own resistance sees to it)
            }
            // (Also what no shield stops in Valheim: a blob's cloud, a cultist's flames.)
            if ((Mine is Controller c && c.Active ? c.Guarded : m_character.IsBlocking()) && (!Shields || Mine?.Blocker == _weapon))
            {
                Scale(hit, _guards);
                hit.m_damage.m_poison *= Id == Immutable ? ImmutableTakes : 1f;  // (and ailments)
            }
            if (Id == Causality && attacker != null && hit.GetTotalDamage() > 0f && ++_blows == Blows && m_character is VPlayer p)
            {
                // (How many it takes is a guess: the game's count isn't in the tables.)
                m_ttl = 0.01f;
                Magic.Soon.Enqueue(() => p.GetSEMan().AddStatusEffect(Hash(Gathers), true, 0, 1f));
            }
        }

        public override void ModifyStaminaRegen(ref float staminaRegen) => staminaRegen += _stamina;

        /// <summary>How far one who sneaks is seen from, of how far they are without it. (Upright: Magic.Stealthy.)</summary>
        private float Seen => (_rows[0].I16(0x156) == 8 ? 0.3f : 1f) * (Id == Unseen ? 0.35f : Quiet ? 0.5f : 1f);

        public override void ModifyStealth(float baseStealth, ref float stealth) => stealth *= Seen;

        private bool Quiet => Quiets(Id);

        /// <summary>Assassin's Approach. (What was heard before it, and footsteps: Magic.Unheard, Magic.Treads.)</summary>
        internal static bool Quiets(int id) => id == Unheard || id == UnheardToo;

        public override void ModifyNoise(float baseNoise, ref float noise) => noise = Quiet ? 0f : noise;

        // ---- what it says of itself ----

        private static readonly string[] Kinds = { "physical", "magic", "fire", "lightning", "holy", "frost" };

        /// <summary>
        /// A spell's healing, buffs and debuffs in numbers, a line each, as strong as this caster's are (Magic.Strength). A coat's by what 1 of it adds (Magic.Coats). "" for one that only strikes.
        /// </summary>
        public static string Numbers(Spell spell, float level, float adds)
        {
            // What it says, and whom of (as Spells.Brings has it): the same for the caster and for allies is one line.
            var lines = new Dictionary<string, int>();
            void Add(string line, int on) => lines[line] = on | (lines.TryGetValue(line, out int had) ? had : 0);
            var brings = Spells.Brings(spell).Where(b => b.Key != 474 && b.Key != 475).Select(b => (Of: Of(b.Key), On: b.Value)).ToList();
            if (spell.Id == Magic.Litany || spell.Id == FiasMist)
            {
                lines["<color=orange>Damage:</color> purely spirit: it harms the undead and the few others Valheim's spirit damage does, and no one else."] = 1;
            }
            foreach (int on in new[] { 4, 2 })
            {
                // At once, all that reaches someone together.
                float heals = brings.Where(b => (b.On & on) != 0).Sum(b => b.Of._rows.Where(b.Of.Once).Sum(Heals)), now = Mathf.Min(1f, heals * level);
                if (heals > 0f)
                {
                    Add($"<color=orange>Heal:</color> {{0}} recover {Percent(now)} of maximum health.", on);
                }
            }
            if (brings.Exists(b => b.Of.Id == Dark))
            {
                Add($"<color=orange>Buff:</color> for {Controller.CloudLasts:0} seconds, no enemy but a boss sees or hears {{0}} inside the cloud, sneaking or not.", 6);
            }
            foreach ((SpellStatus s, int on) in brings)
            {
                bool foe = on == 1, brief = s.m_ttl < 5f;
                // (What a bar filled does is the bar's, not the spell's. The caster's brief ones only go with the cast.)
                if (!s.Matters || Magic.BuildUps.Any(at => s._rows[0].I32(at) > 0) || brief && (on & 2) == 0)
                {
                    continue;
                }
                bool coat = s.Coat;
                string what = And(coat ? s.Coats(adds) : s.Does(level, foe));
                if (what.Length > 0)
                {
                    Add($"<color=orange>{(foe ? "Debuff" : "Buff")}:</color> {(brief ? "within its reach" : $"for {s.m_ttl:0} seconds")}, {(coat ? "the armament" : "{0}")} {what}.", on);
                }
                else if (!foe && !brief)
                {
                    Add($"<color=orange>Buff:</color> lasts {s.m_ttl:0} seconds.", on);
                }
            }
            return string.Join("\n", lines.Select(l => string.Format(l.Key, l.Value == 1 ? "enemies hit" : (l.Value & 6) == 6 ? "you and allies" : (l.Value & 4) != 0 ? "you" : "allies")));
        }

        private static string Percent(float share) => $"{share * 100f:0.#}%";

        private static string And(IEnumerable<string> all)
        {
            string[] a = all.ToArray();
            return a.Length < 2 ? string.Concat(a) : string.Join(", ", a.Take(a.Length - 1)) + " and " + a[a.Length - 1];
        }

        /// <summary>"10% less damage", "20% more physical and fire damage": rates by Kinds, those of the same together.</summary>
        private static string Rates(string verb, Func<int, float> rate, string when = "", params int[] kinds)
        {
            string said = And(kinds.GroupBy(k => Mathf.RoundToInt(rate(k) * 1000f)).Where(g => g.Key != 1000).Select(g =>
                $"{Percent(Mathf.Abs(g.Key - 1000) / 1000f)} {(g.Key > 1000 ? "more" : "less")} {(g.Count() == kinds.Length ? "" : And(g.Select(k => Kinds[k])) + " ")}damage"));
            return said.Length > 0 ? $"{verb} {said}{when}" : "";
        }

        /// <summary>How much of a kind of damage gets through, by Valheim's own resistances too (what Resist made of it).</summary>
        private float Takes(int kind)
        {
            if (kind == 1 || kind == 5 && _resists.Count == 0)
            {
                return _takes[1];
            }
            HitData.DamageType type = kind == 0 ? HitData.DamageType.Slash : kind == 2 ? HitData.DamageType.Fire : kind == 3 ? HitData.DamageType.Lightning : HitData.DamageType.Frost;
            float resists = _resists.Where(r => r.m_type == type).Select(r => r.m_modifier == HitData.DamageModifier.Resistant ? 0.5f : 0.75f).DefaultIfEmpty(1f).First();
            return resists * (kind == 5 ? 1f : _takes[kind]);
        }

        private IEnumerable<string> Does(float level, bool foe)
        {
            float heals = _rows.Where(r => !Once(r)).Sum(r => Heals(r) / r.F32(0xC));
            string takes = Rates("take", Takes, "", 0, 1, 2, 3, 5);
            return new[]
            {
                Rates("deal", k => _deals[k == 5 ? 1 : k], "", 0, 1, 2, 3, 4, 5),
                takes,
                Rates(takes.Length > 0 ? "take a further" : "take", k => _guards[k == 5 ? 1 : k], " while blocking", 0, 1, 2, 3, 5),
                _stamina > 0f ? $"recover stamina {Percent(_stamina)} faster" : "",
                heals > 0f ? $"recover {Percent(heals * level)} of maximum health a second" : "",
                Id == Unseen ? $"are seen from {Percent(1f - Magic.UnseenUpright)} less far ({Percent(1f - Seen)} while sneaking)" : Seen < 1f && !foe ? $"are seen from {Percent(1f - Seen)} less far while sneaking" : "",
                Id == Immutable ? $"take {Percent(1f - ImmutableTakes)} less poison while blocking" : "",
                Quiet ? "make no noise enemies can hear (they still see you)" : "",
                Id == Dark ? "neither see nor hear you (bosses still do)" : "",
                Controller.Charges.ContainsKey(Id) ? $"strike everyone within {Controller.ChargeReach:0} metres of you with lightning every {Controller.ChargeEvery:0} seconds" : "",
                _rows.Any(r => Judge(r) > 0) ? $"set enemies within {Controller.KindleReach:0} metres of you on fire, at the price of your own health" : "",
                Id == Causality ? $"strike back at those around you after {Blows} hits taken" : "",
            }.Where(s => s.Length > 0);
        }

        /// <summary>What a coat does for its armament: what it adds (ModifyAttack), and what each of its hits brings.</summary>
        private IEnumerable<string> Coats(float each)
        {
            float[] adds = Spells.Adds(_rows[0]);
            for (int i = 1; i < adds.Length; i++)
            {
                if (adds[i] > 0f)
                {
                    yield return $"deals about {adds[i] * each:0.#} additional {(i == 4 ? "spirit" : Kinds[i])} damage scaled by the catalyst that casts it";
                }
            }
            if (Id == FrozenArmament)
            {
                yield return $"slows with frost for {FrozenFor:0.#} seconds with each hit";
                yield break;
            }
            if (!Spells.Lasting.TryGetValue(_rows[0].I32(0x12C), out Row hit))
            {
                yield break;
            }
            float builds = Magic.BuildsUp(_rows[0].I32(0x12C), out int kind, out int full);
            if (builds > 0f)
            {
                yield return kind < Magic.Bleeding
                    ? $"adds {builds / Magic.Bar * Of(full).m_ttl:0.#} seconds of {Magic.BuildUpNames[kind]} with each hit (at most {Of(full).m_ttl:0.#})"
                    : $"fills {Percent(builds / Magic.Bar)} of an enemy's {Magic.BuildUpNames[kind]} meter with each hit ({Percent(builds / Magic.BossBar)} of a boss's)";
            }
            else if (hit.F32(0x9C) > 0f && hit.F32(0xC) > 0f)
            {
                float burns = hit.F32(0x9C) / 100f * hit.F32(8) / hit.F32(0xC);
                yield return $"burns away {Percent(burns)} of an enemy's maximum health with each hit, over {hit.F32(8):0.#} seconds ({Percent(burns * 0.1f)} of a boss's)";
            }
        }
    }
}
