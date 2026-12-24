using System.Collections.Generic;
using System.Reflection;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = Player;

namespace Eldenheim
{
    // Warfare's runeforge (infusions, resonances, gems, essences) where its patches alone don't reach Eldenheim: attack speed,
    // what its scythes and bastard swords do with a charge, a roll, a perfect shot, what a heavy costs.
    internal static partial class Echo
    {
        private const string Affixes = "Warfare.WarfareAffixes.", Bastards = "Warfare.BastardCharge.", Reaping = "Warfare.Scythes.ScytheEnchants.";

        private static readonly Dictionary<string, FieldInfo> Fields = new Dictionary<string, FieldInfo>();

        /// <summary>One of Warfare's own static fields, by "Type.field"; null (reported once) if it isn't there.</summary>
        private static FieldInfo Field(string field)
        {
            if (!On)
            {
                return null;
            }
            if (!Fields.TryGetValue(field, out FieldInfo f))
            {
                int dot = field.LastIndexOf('.');
                System.Type type = AccessTools.TypeByName(field.Substring(0, dot));
                Fields[field] = f = type != null ? AccessTools.Field(type, field.Substring(dot + 1)) : null;
                if (f == null)
                {
                    Plugin.Report($"Warfare: {field} not found");
                }
            }
            return f;
        }

        private static void Set(string field, object value) => Field(field)?.SetValue(null, value);

        /// <summary>How much faster its infusions make the player's current attack (Onslaught, Flurry, Quick Hands, Eitr Edge...).</summary>
        public static float Pace(VPlayer vp) => Call(Affixes + "AttackSpeedScale", vp) is float f ? Mathf.Clamp(f, 0.5f, 3f) : 1f;

        /// <summary>How much faster a throw charges (the belt's Swift Hurl).</summary>
        public static float ThrowPace(VPlayer vp, ItemDrop.ItemData weapon) =>
            On && Field("TherzieLibrary.ChargeThrow.ChargeSpeed")?.GetValue(null) is System.Func<VPlayer, ItemDrop.ItemData, float> speed ? Mathf.Clamp(speed(vp, weapon), 0.5f, 3f) : 1f;

        /// <summary>How much faster a bow is drawn after standing still (Focus).</summary>
        public static float DrawPace(VPlayer vp) => Call(Affixes + "FocusBonus", vp) is float f ? 1f + f : 1f;

        /// <summary>A roll, for what it sets off (Flurry).</summary>
        public static void Dodged(VPlayer vp) => Run(vp, "Dodge", null, vp.transform.forward);

        /// <summary>Does it with a secondary attack about to start, as Counterweight looks for one when it is paid.</summary>
        public static T Starting<T>(bool secondary, System.Func<T> cost)
        {
            if (!secondary || !On)
            {
                return cost();
            }
            Set(Affixes + "_startSecondary", true);
            try
            {
                return cost();
            }
            finally
            {
                Set(Affixes + "_startSecondary", false);
            }
        }

        /// <summary>What a charged step through the shadows costs (Pounce, Eitr Shroud).</summary>
        public static float StabStamina(VPlayer vp, float cost) => Call("Warfare.DualKnifeEnchants.ReleaseStamina", vp, cost) is float f ? f : cost;

        /// <summary>What this draw costs: a perfect shot gives half of it back (Steady Breath).</summary>
        public static void Drawn(float stamina) => Set(Affixes + "_drawSpent", stamina);

        /// <summary>The heavy button calls a thrown weapon back (Recall), or just has.</summary>
        public static bool Recalls => Call(Affixes + "RecallBlocksKick") is true;

        // --- Charges ----------------------------------------------------------------------

        /// <summary>The charge Warfare would hold: its weapon (null: none), how full, when it was last so, and what a blow taken adds.</summary>
        private static Attack _holds;
        private static float _holdsAt, _holdsFull, _gained;

        /// <summary>The player is charging a scythe's or bastard sword's heavy, this full. Returns what blows taken have added since (Iron Brace).</summary>
        public static float Holds(Attack attack, float full)
        {
            float gained = _gained;
            (_holds, _holdsFull, _holdsAt, _gained) = (attack, full, Time.time, 0f);
            return gained;
        }

        public static bool IsBastard(ItemDrop.ItemData weapon) =>
            On && weapon?.m_dropPrefab != null && weapon.m_dropPrefab.name.StartsWith("Bastard") && weapon.m_dropPrefab.name.EndsWith("_TW");

        public static bool IsScythe(ItemDrop.ItemData weapon) => On && weapon != null && (int)weapon.m_shared.m_skillType == Controller.ScytheSkill && !Hands.IsPair(weapon);

        /// <summary>Before Character.RPC_Damage's patches: struck while charging, Warfare finds the charge as its own (only here: it moves and sways the body with one).</summary>
        private static void Struck(Character __instance, out bool __state)
        {
            __state = _holds != null && __instance == VPlayer.m_localPlayer && Time.time < _holdsAt + 0.1f;
            if (__state)
            {
                Hold(_holds, Mathf.Max(_holdsFull, 0.01f));
            }
        }

        private static void StruckDone(bool __state)
        {
            if (__state)
            {
                if (Field(Bastards + "Charge")?.GetValue(null) is float now)
                {
                    _gained += Mathf.Max(0f, now - Mathf.Max(_holdsFull, 0.01f));
                }
                Hold(null, 0f);
            }
        }

        private static void Hold(Attack attack, float charge)
        {
            foreach (string type in new[] { Bastards, "TherzieLibrary.Scythes.SpinCharge." })
            {
                Set(type + "_attack", attack);
                Set(type + "_released", false);
                Set(type + "Charge", charge);
            }
        }

        /// <summary>A scythe begins its charge this full (Whirlwind).</summary>
        public static float SpinFrom(VPlayer vp) => Call(Reaping + "StartCharge", vp) is float f ? Mathf.Clamp(f, 0f, 0.9f) : 0f;

        public static void Spinning(VPlayer vp, float dt) => Call(Reaping + "Charging", vp, dt);

        /// <summary>A heavy of such a weapon let go: what it adds to its attack. Returns its damage bonus.</summary>
        public static float LetGo(VPlayer vp, ItemDrop.ItemData weapon, Attack attack, float charge, float sinceFull)
        {
            if (IsBastard(weapon))
            {
                float damage = attack.m_damageMultiplier;
                Call("Warfare.BastardEnchants.Released", vp, attack, charge, sinceFull);
                return damage > 0f ? attack.m_damageMultiplier / damage : 1f;
            }
            Set("TherzieLibrary.Scythes.SpinCharge.Charge", charge);
            float reach = attack.m_attackRayWidth + attack.m_attackRayWidthCharExtra;
            if (Call(Reaping + "Release", vp, reach, charge) is float now)
            {
                attack.m_attackRayWidthCharExtra += now - reach;
            }
            return 1f;
        }

        /// <summary>The heavy has struck: what comes of it (Crimson Arc, Gale Wave; a scythe's Honed Edge, if its spin's own patches haven't).</summary>
        public static void Landed(VPlayer vp, ItemDrop.ItemData weapon, Attack attack, float charge, int enemies, bool spun)
        {
            if (IsBastard(weapon))
            {
                Call("Warfare.BastardEnchants.Landed", vp, attack, enemies, vp.transform.position + vp.transform.forward * attack.m_attackRange, charge);
            }
            else if (!spun)
            {
                Call(Reaping + "SpinStruck", vp, charge);
            }
            Set("TherzieLibrary.Scythes.SpinCharge.Charge", 0f);
        }

        /// <summary>Warfare gives a scythe's heavy up to double damage by its charge; Elden Ring's charged heavy is already that much stronger.</summary>
        public static float SpinShare(ItemDrop.ItemData weapon, float charge) =>
            charge > 0f && IsScythe(weapon) && Field("Warfare.Scythes.ScytheMod.PullForce")?.GetValue(null) is BepInEx.Configuration.ConfigEntry<float> pull && pull.Value > 0f
                ? 1f / (1f + charge) : 1f;
    }

    public partial class Combat
    {
        // The held heavy of a scythe or bastard sword, by the act it belongs to (carried from the charge into its release).
        private int _heldSerial = -1, _letGoSerial = -1, _landedSerial = -1;
        private float _heldFrom, _held, _fullAt, _heldTill;
        private bool _spun;
        private readonly HashSet<Character> _heldHits = new HashSet<Character>();

        private float Held => _heldSerial == _actSerial ? _held : 0f;

        private static bool Charges(ItemDrop.ItemData weapon) => Echo.IsBastard(weapon) || Echo.IsScythe(weapon);

        /// <summary>A charge let go early: the same attack of Valheim's, not another.</summary>
        private static bool LetsGo(ActionId was, ActionId now)
        {
            if (!was.IsAttack || !now.IsAttack)
            {
                return false;
            }
            AttackKind from = SimPlayer.Unroared(was.Kind), to = SimPlayer.Unroared(now.Kind);
            return from == AttackKind.Heavy1Charge && to == AttackKind.Heavy1 || from == AttackKind.Heavy2Charge && to == AttackKind.Heavy2;
        }

        /// <summary>Each tick: the swing under way starts for other mods, at the speed they give it, and Warfare's charges fill with it.</summary>
        private void Enchants(VPlayer vp, SimPlayer p, Blade blade)
        {
            p.AttackPace = 1f;
            bool swing = Echo.On && !_kicking && !p.AirAttackState.HasValue && p.State == StateKind.Act && p.Act.Id.IsAttack && !SimPlayer.IsSkill(p.Act.Id) && !SimPlayer.IsRangedAct(p.Act.Id);
            ItemDrop.ItemData weapon = swing ? Item(vp, blade) : null;
            if (weapon?.m_dropPrefab == null)
            {
                return;
            }
            ActionDef def = p.Act.Id.Def();
            bool charging = Charged(p) && def.HasCharge && p.Act.F < def.ChargeTo;
            if (Throws(p))
            {
                // (Its attack starts as it leaves: Throw.)
                p.AttackPace = charging ? Echo.ThrowPace(vp, weapon) : 1f;
                return;
            }
            Attack attack = EchoOf(vp, p, weapon).Attack;
            bool heavy = Heavy(p);
            float pace = 1f;
            AsCurrent(vp, attack, heavy, () => pace = Echo.Pace(vp));
            if (heavy && Charges(weapon))
            {
                if (charging)
                {
                    if (_heldSerial != _actSerial)
                    {
                        (_heldSerial, _held, _fullAt) = (_actSerial, 0f, -1f);
                        _heldFrom = Echo.IsScythe(weapon) ? Echo.SpinFrom(vp) : 0f;
                    }
                    float share = Mathf.Clamp01((p.Act.F - def.ChargeFrom) / (def.ChargeTo - def.ChargeFrom));
                    if (share > 0f)
                    {
                        _held = _heldFrom + (1f - _heldFrom) * share;
                        // (Begun part full: the rest of the hold is as much shorter.)
                        pace /= 1f - _heldFrom;
                        p.Act.F = Mathf.Min(p.Act.F + Echo.Holds(attack, _held) * (def.ChargeTo - def.ChargeFrom), def.ChargeTo - 0.01f);
                        if (Echo.IsScythe(weapon))
                        {
                            Echo.Spinning(vp, Consts.DT);
                        }
                    }
                }
                else if (Charged(p) && _heldSerial == _actSerial)
                {
                    if (_fullAt < 0f)
                    {
                        (_held, _fullAt) = (1f, Time.time);
                    }
                    if (Controller.Local != null && Controller.Local.HeavyHeld)
                    {
                        _heldTill = Time.time;
                    }
                }
                if (_letGoSerial == _actSerial && _landedSerial != _actSerial && def.Hits.Length > 0 && p.Act.F > def.Hits[def.Hits.Length - 1].To)
                {
                    _landedSerial = _actSerial;
                    AsCurrent(vp, attack, true, () => Echo.Landed(vp, weapon, attack, Held, _heldHits.Count, _spun));
                }
            }
            p.AttackPace = pace;
        }

        /// <summary>A scythe's or bastard sword's heavy about to strike.</summary>
        private void LetGo(VPlayer vp, SimPlayer p, ItemDrop.ItemData weapon)
        {
            if (p.AirAttackState.HasValue || !Heavy(p) || Throws(p) || !Charges(weapon) || _letGoSerial == _actSerial)
            {
                return;
            }
            _letGoSerial = _actSerial;
            _spun = false;
            _heldHits.Clear();
            (Attack attack, float bonus) = EchoOf(vp, p, weapon);
            // (Tempered Release wants the button let go just as the charge is full: held on through the blow is too late.)
            float late = Held < 1f || Controller.Local == null || Controller.Local.HeavyHeld ? 99f : Mathf.Max(0f, _heldTill - _fullAt);
            _echoes[weapon] = (attack, bonus * Echo.LetGo(vp, weapon, attack, Held, late));
            Plugin.Trace($"runeforge: {weapon.m_dropPrefab.name} let go at {Held:0.00}, {late:0.00} s after full, x{_echoes[weapon].Bonus:0.00}");
        }
    }
}
