using System.Collections.Generic;
using System.Linq;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = Player;

namespace Eldenheim
{
    /// <summary>The bows' and crossbows' weapon skills: what each shoots instead of one plain arrow.</summary>
    public partial class Combat
    {
        /// <summary>How a skill's shot differs from a plain one (damage, stagger and the rest are times the plain shot's).</summary>
        private class ShotSkill
        {
            public float Damage = 1f, Stagger = 1f, Push = 1f, Speed = 1f, Gravity = 1f, Spread, Recoil = 1f;
            public int Ammo = 1, Style;
        }

        private static readonly ShotSkill Plain = new ShotSkill();

        // Damage from the skills' own descriptions and the wiki's measurements; the rest ESTIMATED by eye.
        private static readonly Dictionary<string, ShotSkill> ShotSkills = new Dictionary<string, ShotSkill>
        {
            { "Barrage", new ShotSkill { Damage = 0.67f, Stagger = 0.6f, Spread = 1.2f } },
            // Eight arrows, each this much: at arm's length all strike.
            { "Fan Shot", new ShotSkill { Damage = 0.45f, Stagger = 0.5f, Ammo = 8, Style = ArrowFan } },
            { "Mighty Shot", new ShotSkill { Damage = 1.45f, Stagger = 1.75f, Push = 2f, Speed = 1.4f, Gravity = 0.4f, Style = ArrowMighty } },
            { "Sky Shot", new ShotSkill { Damage = 1.33f, Stagger = 1.4f, Style = ArrowSky } },
            { "Enchanted Shot", new ShotSkill { Damage = 1.5f, Stagger = 1.5f, Speed = 1.25f, Gravity = 0f, Style = ArrowEnchanted } },
            { "Through and Through", new ShotSkill { Damage = 1.6f, Stagger = 2f, Push = 2f, Speed = 1.5f, Gravity = 0.3f, Style = ArrowThrough } },
            // The rains: this much an arrow that falls (RainCount), for this many arrows shot up.
            { "Rain of Arrows", new ShotSkill { Damage = 0.5f, Stagger = 0.5f, Ammo = 5, Style = ArrowRain } },
            { "Radahn's Rain", new ShotSkill { Damage = 0.7f, Stagger = 0.8f, Ammo = 8, Style = ArrowRadahn } },
            { "Rancor Shot", new ShotSkill { Damage = 0.8f, Stagger = 0.7f, Speed = 0.7f, Gravity = 0.3f, Style = ArrowRancor } },
            { "Igon's Drake Hunt", new ShotSkill { Damage = 1.9f, Stagger = 2.5f, Push = 2.5f, Speed = 1.5f, Gravity = 0.3f, Style = ArrowIgon } },
            // Twelve bolts; the push back of one Valheim shot is shared between them.
            { "Repeating Fire", new ShotSkill { Damage = 0.33f, Stagger = 0.35f, Spread = 1.5f, Recoil = 0.25f, Style = ArrowRepeat } },
        };

        /// <summary>Through and Through's and Igon's Drake Hunt's shot without the adrenaline, of a plain one's damage and stagger. ESTIMATED.</summary>
        private const float UnpaidStance = 0.8f;

        /// <summary>Sky Shot and the rains without the adrenaline: one arrow of this much of a plain one's damage and stagger, down from above (Elden Ring's is one too). ESTIMATED.</summary>
        private const float UnpaidSky = 0.8f, UnpaidRain = 0.5f;

        private static bool IsRain(string skill) => skill == "Rain of Arrows" || skill == "Radahn's Rain";

        /// <summary>The arrows or bolts one use of a bow's or crossbow's skill takes.</summary>
        public static int AmmoUsed(int skill)
        {
            int weapon = System.Array.FindIndex(ErData.Weapons, w => w.Name == (ErData.Skills[skill].Name == "Repeating Fire" ? "Arbalest" : "Bow"));
            return SkillShot(ErData.Skills[skill].Name).Ammo * Mathf.Max(ActionId.SkillAction((byte)weapon, skill, AttackKind.SkillLight).Def()?.Hits.Length ?? 1, 1);
        }

        private static ShotSkill SkillShot(string skill) => skill != null && ShotSkills.TryGetValue(skill, out ShotSkill s) ? s : Plain;

        /// <summary>Rain of Arrows' and Radahn's Rain's arrows, the ground their cone covers (radius, m) and how long it goes on (s).</summary>
        public static (int Arrows, float Radius, float Seconds) RainOf(string skill) => skill == "Radahn's Rain" ? (24, 3f, 0.7f) : (14, 2.3f, 0.45f);

        /// <summary>The one arrow comes down from this high, after this long, this fast, and splits this far over what it comes down on (m, s).</summary>
        private const float RainHeight = 32f, RainDelay = 0.8f, RainFall = 50f, RainSplit = 11f, RainReach = 45f;

        /// <summary>The skills that shoot otherwise than one arrow the way it aims; true if it did.</summary>
        private bool SkillShoots(VPlayer vp, SimPlayer p, string skill, Arrow shot, Vector3 from, Vector3 dir, int arrows, List<string> log)
        {
            Character target = Controller.Local?.LockTarget;
            switch (skill)
            {
                case "Fan Shot":
                    for (int i = 0; i < arrows; i++)
                    {
                        // The first straight, the others to either side of it in turn, 40 degrees in all.
                        float off = (i + 1) / 2 * (i % 2 == 0 ? 1f : -1f) * (40f / 7f);
                        Fire(vp, shot, from, Quaternion.AngleAxis(off, Vector3.up) * dir);
                    }
                    log.Add($"shot: {skill}, {arrows} arrows x{shot.Damage:0.00}");
                    return true;
                case "Sky Shot":
                    Vector3 aim = ShotAim(vp);
                    Lob(Fire(vp, shot, from, dir), from, aim);
                    log.Add($"shot: {skill} x{shot.Damage:0.00} over {Vector3.Distance(from, aim):0} m");
                    return true;
                case "Enchanted Shot":
                    Guide(Fire(vp, shot, from, dir), target, 260f, 0.12f);
                    log.Add($"shot: {skill} x{shot.Damage:0.00}{(target != null ? " homing" : "")}");
                    return true;
                case "Through and Through":
                    Pierce(Fire(vp, shot, from, dir));
                    log.Add($"shot: {skill} x{shot.Damage:0.00}");
                    return true;
                case "Rancor Shot":
                    // One arrow, turning after what it was shot at (the nearest enemy that way).
                    Guide(Fire(vp, shot, from, dir), target ?? NearestAhead(vp, dir), 360f, 0.1f);
                    log.Add($"shot: {skill} x{shot.Damage:0.00}");
                    return true;
                case "Igon's Drake Hunt":
                    Projectile igon = Fire(vp, shot, from, dir);
                    if (igon != null)
                    {
                        PendingSlams[igon] = (collider, at) =>
                        {
                            Controller.Show(Controller.Look.IgonLands, null, at);
                            Blast(vp, shot, collider, at, 3f, 0.5f);
                        };
                    }
                    log.Add($"shot: {skill} x{shot.Damage:0.00}");
                    return true;
                case "Rain of Arrows":
                case "Radahn's Rain":
                    Vector3 onto = ShotAim(vp);
                    Vector3 flat = onto - vp.transform.position;
                    flat.y = 0f;
                    if (flat.magnitude > RainReach)
                    {
                        onto = vp.transform.position + flat.normalized * RainReach;
                    }
                    (int count, float radius, float seconds) = RainOf(skill);
                    // The one shot up: to see, it strikes nothing.
                    Projectile rising = Fire(vp, Shown(shot, shot.Style), from, (Vector3.up * 3f + vp.transform.forward).normalized);
                    if (rising != null)
                    {
                        rising.m_ttl = 1f;
                    }
                    shot.Speed = 0.8f;
                    shot.Gravity = 1f;
                    _rains.Add(new RainUnderWay
                    {
                        Shot = shot, At = GroundAt(onto + Vector3.up * 2f), Over = AimAt.HasValue ? target : null, Left = count, Radius = radius, Every = seconds / count,
                        Next = Time.time + RainDelay,
                    });
                    log.Add($"shot: {skill}, {count} x{shot.Damage:0.00} onto {Vector3.Distance(onto, from):0} m");
                    return true;
                default:
                    return false;
            }
        }

        private class RainUnderWay
        {
            public Arrow Shot;
            public Vector3 At;
            /// <summary>The locked-on enemy it was shot at, if any: it comes down over where that is by then.</summary>
            public Character Over;
            public bool Falling;
            public float Split;
            public int Left;
            public float Radius, Every, Next;
        }

        private readonly List<RainUnderWay> _rains = new List<RainUnderWay>();

        /// <summary>A rain's one arrow, up and down again.</summary>
        private static Arrow Shown(Arrow shot, int style) => new Arrow { Weapon = shot.Weapon, Ammo = shot.Ammo, Damage = 0f, Gravity = 0.2f, Style = style, Skill = true, Great = shot.Great, Stock = new int[1] };

        /// <summary>The arrows of the rains under way that are due: the one that comes down, then the cone it splits into.</summary>
        private void Rains(VPlayer vp)
        {
            for (int r = _rains.Count - 1; r >= 0; r--)
            {
                RainUnderWay rain = _rains[r];
                if (!rain.Falling && Time.time >= rain.Next)
                {
                    rain.Falling = true;
                    rain.Split = RainSplit;
                    if (rain.Over != null && !rain.Over.IsDead() && Utils.DistanceXZ(rain.Over.transform.position, vp.transform.position) < RainReach)
                    {
                        rain.At = GroundAt(rain.Over.transform.position + Vector3.up);
                        rain.Split += Mathf.Max(rain.Over.GetTopPoint().y - rain.At.y - 2f, 0f);
                    }
                    float falls = (RainHeight - RainSplit) / RainFall;
                    Projectile one = Fire(vp, Shown(rain.Shot, rain.Shot.Style == ArrowRadahn ? ArrowRadahnSplits : ArrowRainSplits), rain.At + Vector3.up * (rain.Split + falls * RainFall), Vector3.down);
                    if (one != null)
                    {
                        Velocity(one) = Vector3.down * RainFall;
                        one.m_gravity = 0f;
                        one.m_drag = 0f;
                        one.m_ttl = falls;
                    }
                    rain.Next = Time.time + falls;
                }
                while (rain.Left > 0 && rain.Falling && Time.time >= rain.Next)
                {
                    rain.Left--;
                    rain.Next += rain.Every;
                    Vector2 off = Random.insideUnitCircle * rain.Radius;
                    Vector3 to = rain.At + new Vector3(off.x, 0f, off.y);
                    // Every third or fourth onto an enemy there: by chance alone hardly one struck (none of 38, seen in play).
                    if (rain.Left % (rain.Shot.Style == ArrowRadahn ? 4 : 3) == 0)
                    {
                        List<Character> under = Character.GetAllCharacters().Where(c => c != vp && !c.IsDead() && BaseAI.IsEnemy(vp, c)
                            && Utils.DistanceXZ(c.transform.position, rain.At) < rain.Radius).ToList();
                        to = under.Count > 0 ? under[Random.Range(0, under.Count)].transform.position : to;
                    }
                    Vector3 from = rain.At + Vector3.up * rain.Split;
                    Fire(vp, rain.Shot, from, (to - from).normalized);
                }
                if (rain.Left <= 0)
                {
                    _rains.RemoveAt(r);
                }
            }
        }

        private static readonly AccessTools.FieldRef<Projectile, Vector3> VelocityField = AccessTools.FieldRefAccess<Projectile, Vector3>("m_vel");
        private static ref Vector3 Velocity(Projectile p) => ref VelocityField(p);

        /// <summary>The throw that leaves at this angle up and comes down on to.</summary>
        public static Vector3 Arc(Vector3 from, Vector3 to, float gravity, float degrees)
        {
            Vector3 flat = to - from;
            float rise = flat.y;
            flat.y = 0f;
            float far = Mathf.Max(flat.magnitude, 1f), a = degrees * Mathf.Deg2Rad, cos = Mathf.Cos(a);
            // Steeper for what is too high for the angle.
            while (far * Mathf.Tan(a) - rise < far * 0.2f && a < 1.5f)
            {
                a += 0.05f;
                cos = Mathf.Cos(a);
            }
            float v2 = gravity * far * far / (2f * cos * cos * (far * Mathf.Tan(a) - rise));
            return (flat.normalized * cos + Vector3.up * Mathf.Sin(a)) * Mathf.Sqrt(v2);
        }

        /// <summary>Sends an arrow up over whatever is between and down onto the aim: 55 degrees, at the speed that takes it there.</summary>
        private static void Lob(Projectile arrow, Vector3 from, Vector3 aim)
        {
            if (arrow == null)
            {
                return;
            }
            Velocity(arrow) = Arc(from, aim, arrow.m_gravity = 20f, 55f);
            arrow.m_drag = 0f;
            arrow.m_ttl = Mathf.Max(arrow.m_ttl, 8f);
            arrow.transform.rotation = Quaternion.LookRotation(Velocity(arrow));
        }

        private static Character NearestAhead(VPlayer vp, Vector3 dir)
        {
            Character best = null;
            float least = 25f;
            foreach (Character c in Character.GetAllCharacters())
            {
                Vector3 to = c.GetCenterPoint() - vp.GetEyePoint();
                float off = Vector3.Angle(dir, to);
                if (c != vp && !c.IsDead() && to.magnitude < 50f && off < least && BaseAI.IsEnemy(vp, c))
                {
                    least = off;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>The blast where an arrow strikes: what is round it (but what it struck itself) takes part of the arrow's damage.</summary>
        private static void Blast(VPlayer vp, Arrow shot, Collider struck, Vector3 at, float radius, float share, Element element = Element.None)
        {
            GameObject direct = struck != null ? Projectile.FindHitObject(struck) : null;
            var done = new HashSet<GameObject> { vp.gameObject };
            if (direct != null)
            {
                done.Add(direct);
            }
            foreach (Collider c in Physics.OverlapSphere(at, radius, AttackMask, QueryTriggerInteraction.Ignore))
            {
                GameObject go = Projectile.FindHitObject(c);
                if (go == null || !done.Add(go) || !(go.GetComponent<IDestructible>() is Character enemy) || !BaseAI.IsEnemy(vp, enemy))
                {
                    continue;
                }
                var hit = new HitData
                {
                    m_damage = shot.Weapon.GetDamage(), m_point = c.ClosestPoint(at), m_dir = (enemy.GetCenterPoint() - at).normalized, m_pushForce = 40f,
                    m_staggerMultiplier = 2f, m_skill = shot.Weapon.m_shared.m_skillType, m_hitType = HitData.HitType.PlayerHit, m_ranged = true, m_dodgeable = true, m_blockable = true,
                };
                hit.m_damage.Add(shot.Ammo.GetDamage());
                hit.m_damage.Modify(vp.GetRandomSkillFactor(hit.m_skill) * shot.Damage * shot.Scale * share * Settings.DamageScale.Value);
                if (element == Element.Fire)
                {
                    Split(ref hit, element, hit.m_damage.m_blunt + hit.m_damage.m_slash + hit.m_damage.m_pierce, FireKeep, FireAdd);
                }
                hit.SetAttacker(vp);
                LastSkillBlow = Time.time;
                enemy.Damage(hit);
            }
        }

        // --- What flies on the shooter's side: steering and piercing ------------------

        private static void Guide(Projectile arrow, Character target, float turn, float after)
        {
            if (arrow != null && target != null)
            {
                ArrowGuide g = arrow.gameObject.AddComponent<ArrowGuide>();
                g.Target = target;
                g.Turn = turn;
                g.From = Time.time + after;
            }
        }

        private static void Pierce(Projectile arrow)
        {
            if (arrow != null)
            {
                Piercing.Add(arrow, new PiercingArrow { Attach = arrow.m_attachToRigidBody, Bone = arrow.m_attachToClosestBone, Stays = arrow.m_stayAfterHitDynamic });
                arrow.m_onlyStopOnTerrain = true;
                arrow.m_attachToRigidBody = arrow.m_attachToClosestBone = false;
                arrow.m_stayAfterHitDynamic = true;
            }
        }

        private class PiercingArrow
        {
            public readonly HashSet<GameObject> Struck = new HashSet<GameObject>();
            public bool Attach, Bone, Stays;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, PiercingArrow> Piercing =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, PiercingArrow>();

        // --- The crossbows that shoot several bolts ------------------------------------

        // Each bolt's damage and stagger against the one of Valheim's shot. ESTIMATED: Elden Ring's do all of it each, which here would be three times Valheim's damage.
        private const float PulleyBolt = 0.45f, SpreadBolt = 0.5f;
        /// <summary>A Spread Crossbow's shot: its bolts, how many one target can take (both Elden Ring's), and how many it uses up.</summary>
        private const int SpreadBolts = 10, SpreadHits = 3, SpreadAmmo = 6;

        /// <summary>The cone its bolts fly in, at random: this far up or down and to either side (degrees; about Elden Ring's, Bullet 20007040 to 20007042).</summary>
        private const float SpreadUp = 6f, SpreadSide = 11f;

        /// <summary>Whom a Spread Crossbow's shot has struck, and how often: shared by its bolts.</summary>
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, Dictionary<GameObject, int>> Spread =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, Dictionary<GameObject, int>>();

        /// <summary>The share of a plain shot each bolt of this crossbow does.</summary>
        private static float BoltShare(int weapon) =>
            ErData.Weapons[weapon].Name == "Pulley Crossbow" ? PulleyBolt : ErData.Weapons[weapon].Name == "Spread Crossbow" ? SpreadBolt : 1f;

        private static void FireSpread(VPlayer vp, Arrow shot, Vector3 from, Vector3 dir, int bolts)
        {
            var struck = new Dictionary<GameObject, int>();
            Quaternion way = Quaternion.LookRotation(dir);
            for (int i = 0; i < bolts; i++)
            {
                Vector2 off = Random.insideUnitCircle;
                Projectile bolt = Fire(vp, shot, from, way * Quaternion.Euler(off.y * SpreadUp, off.x * SpreadSide, 0f) * Vector3.forward);
                // (One shot to other mods: the rest as the first left it.)
                shot.Attack = null;
                if (bolt != null)
                {
                    Spread.Add(bolt, struck);
                }
            }
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, int[]> Stocks =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, int[]>();

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, object> SkillArrows =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, object>();

        /// <summary>
        /// An arrow striking something (Projectile.OnHit, before): a piercing one goes on through creatures, each struck once,
        /// and stops in anything else as any arrow. False: it passes this one by.
        /// </summary>
        public static bool ArrowStrikes(Projectile arrow, Character owner, Collider collider, Vector3 at)
        {
            if (Settings.EventLog.Value && owner != null && owner == VPlayer.m_localPlayer)
            {
                GameObject what = collider != null ? Projectile.FindHitObject(collider) : null;
                Plugin.Trace($"  arrow: {(what != null ? what.name : "nothing")} at {Vector3.Distance(at, VPlayer.m_localPlayer.transform.position):0.0} m, {at.y - VPlayer.m_localPlayer.transform.position.y:+0.00;-0.00} m");
            }
            if (collider != null && Stocks.TryGetValue(arrow, out int[] stock) && collider.GetComponent<ArcheryTarget>() != null && stock[0]-- <= 0)
            {
                // It gives back every arrow that sticks in it: no more than were used up.
                ZNetScene.instance.Destroy(arrow.gameObject);
                return false;
            }
            GameObject hit = collider != null ? Projectile.FindHitObject(collider) : null;
            bool creature = hit != null && hit.GetComponent<Character>() != null;
            if (creature && SkillArrows.TryGetValue(arrow, out _))
            {
                // A skill spends adrenaline and earns none, for a stagger either.
                LastSkillBlow = Time.time;
            }
            if (creature && Spread.TryGetValue(arrow, out Dictionary<GameObject, int> struck))
            {
                struck.TryGetValue(hit, out int times);
                struck[hit] = times + 1;
                return times < SpreadHits;
            }
            if (collider == null || !Piercing.TryGetValue(arrow, out PiercingArrow pierce))
            {
                return true;
            }
            if (creature)
            {
                if (!pierce.Struck.Add(hit))
                {
                    return false;
                }
                // On level through those behind: shot at a near one's middle, it went on down into the ground at their feet.
                ref Vector3 v = ref Velocity(arrow);
                v = new Vector3(v.x, Mathf.Max(v.y, 0f), v.z).normalized * v.magnitude;
                arrow.m_gravity = 0f;
                return true;
            }
            arrow.m_onlyStopOnTerrain = false;
            arrow.m_attachToRigidBody = pierce.Attach;
            arrow.m_attachToClosestBone = pierce.Bone;
            arrow.m_stayAfterHitDynamic = pierce.Stays;
            return true;
        }

        /// <summary>Turns an arrow toward its target as it flies (its shooter's side only, as all its flight).</summary>
        public class ArrowGuide : MonoBehaviour
        {
            public Character Target;
            public float Turn, From;
            private Projectile _arrow;

            private void FixedUpdate()
            {
                _arrow = _arrow != null ? _arrow : GetComponent<Projectile>();
                if (Target == null || Target.IsDead() || _arrow == null || _arrow.GetVelocity() == Vector3.zero)
                {
                    Destroy(this);
                    return;
                }
                if (Time.time >= From)
                {
                    ref Vector3 v = ref Velocity(_arrow);
                    v = Vector3.RotateTowards(v, (Target.GetCenterPoint() - transform.position).normalized * v.magnitude, Turn * Mathf.Deg2Rad * Time.fixedDeltaTime, 0f);
                }
            }
        }

        // --- How an arrow looks in flight, on every client -----------------------------

        /// <summary>The projectile ZDO's look.</summary>
        public const string ArrowKey = "eldenheim.arrow", GreatArrowKey = "eldenheim.greatarrow";
        /// <summary>A greatbow's arrow, of any other bow's: on the string and in flight.</summary>
        public const float GreatArrow = 1.33f;
        public const int ArrowLight = 1, ArrowHeavy = 2, ArrowFan = 3, ArrowMighty = 4, ArrowSky = 5, ArrowEnchanted = 6, ArrowThrough = 7, ArrowRain = 8, ArrowRadahn = 9,
            ArrowRancor = 10, ArrowIgon = 11, ArrowRepeat = 12, ArrowRainSplits = 13, ArrowRadahnSplits = 14, ArrowFlare = 15;

        /// <summary>Each projectile's first frames (Projectile.UpdateVisual): a bow's arrow takes the trail its kind of shot leaves.</summary>
        public static void ShowArrow(Projectile projectile)
        {
            if (projectile == null || Dressed.TryGetValue(projectile, out _))
            {
                return;
            }
            ZNetView nview = projectile.GetComponent<ZNetView>();
            if (nview == null || !nview.IsValid())
            {
                return;
            }
            int style = nview.GetZDO().GetInt(ArrowKey);
            // Only once it is known: the shooter sets the look just after the projectile wakes.
            if (style == 0)
            {
                return;
            }
            Dressed.Add(projectile, projectile);
            if (nview.GetZDO().GetBool(GreatArrowKey))
            {
                projectile.transform.localScale *= GreatArrow;
            }
            SkillFx.DressArrow(projectile.transform, style);
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, object> Dressed =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, object>();
    }
}
