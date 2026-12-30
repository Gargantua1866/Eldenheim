using System;
using System.Collections.Generic;
using System.Linq;
using Eldenheim.Sim;

namespace Eldenheim.Fx
{
    /// <summary>The world a spell is cast in: Valheim's, or the viewer's. Everything in Unity's axes.</summary>
    public interface IStage
    {
        /// <summary>Where a point of the caster's body or catalyst (from 10000 the right one's, from 20000 the left one's) is now. False: there is none.</summary>
        bool Point(int id, out Vec3 at, out Quat turn);
        Vec3 Feet { get; }
        /// <summary>The way the caster faces, level.</summary>
        Quat Facing { get; }
        /// <summary>What a straight shot from here goes for with no one locked on: what the caster looks at, or as high as that straight ahead.</summary>
        Vec3 Aim(Vec3 from);
        /// <summary>How far up the caster looks, in degrees: what a lobbed shot is tilted by.</summary>
        float Pitch { get; }
        /// <summary>Who is locked on, their middle: what homing shots go after; null: no one.</summary>
        Vec3? Locked { get; }
        /// <summary>The one whose middle is there: where it is from now on, null once it is dead or gone.</summary>
        Func<Vec3?> Keep(Vec3 at);
        /// <summary>The nearest enemy's middle within this far, or null; with a way: of those no more than so many degrees off it as seen from there.</summary>
        Vec3? Nearest(Vec3 to, float range, Vec3 from = default, Vec3 way = default, float off = 30f);
        /// <summary>The middle of the enemy least off this way from there, within this far and 45 degrees, or null.</summary>
        Vec3? Ahead(Vec3 from, Vec3 way, float range);
        /// <summary>The first thing solid between the two, and which way its face is.</summary>
        bool Wall(Vec3 from, Vec3 to, out Vec3 at, out Vec3 normal);
        /// <summary>How high the ground is there.</summary>
        float Ground(Vec3 at);
        /// <summary>A shot's way for a moment: true if it met someone new (one without an attack too: it only finds them).</summary>
        bool Strike(Flying shot, Vec3 from, Vec3 to);
        /// <summary>An attack of the hand's own (a row of AtkParam_Pc), over these points and this wide each, for a moment.</summary>
        void Swing(int attack, object swing, List<(Vec3 A, Vec3 B, float Radius)> where);
        /// <summary>An effect (SpEffectParam) on the caster.</summary>
        void Affect(int effect);
        /// <summary>Part of the spell went off: its price, or (more) the stronger one's. seconds: how much of the caster's time this shot takes that none before it did.</summary>
        void Pay(bool more, float seconds);
        /// <summary>A sound from there. One that goes on does so until `on` says null, and is heard from where it says; null: there is no such one.</summary>
        void Sound(int id, Vec3 at, Func<Vec3?> on = null);
        /// <summary>A jolt of the camera.</summary>
        void Shake(int id);
        /// <summary>A shot that stays where it is came to be, this wide: a blast, or a cloud. 0: a small shot struck, and nothing more comes of it.</summary>
        void Burst(Flying shot, float radius);
        /// <summary>A shot came to be: for what the host has to add to its look.</summary>
        void Born(Flying shot);
    }

    /// <summary>A bullet (Bullet.param) on its way.</summary>
    public sealed class Flying
    {
        public int Id;
        public Row Of;
        /// <summary>What the host had in Caster.By as it, or the first before it, was let go.</summary>
        public object By;
        /// <summary>The spell it is of.</summary>
        public int Spell;
        public Vec3 At;
        /// <summary>How it moves, metres a second.</summary>
        public Vec3 Goes;
        public Quat Turn;
        public float Radius, Age;
        /// <summary>The caster's clock.</summary>
        public float Now;
        /// <summary>Who it met and when (by that clock), for the host; the whole cast's, with all that comes of it, if the game says so.</summary>
        public Dictionary<object, float> Met;
        /// <summary>Where it stops, if it meets someone before the end of a step (for the host to say).</summary>
        public Vec3 MetAt;

        /// <summary>The whole cast's list.</summary>
        internal Dictionary<object, float> Shared;
        /// <summary>Where the first of these was let go, and the way that was aimed.</summary>
        internal Vec3 From, Way;
        /// <summary>The way what comes of it goes: its own, but for the rise or fall its table adds.</summary>
        internal Quat Base;
        /// <summary>Whom it goes for, all the way whoever else is locked on by then: the one locked on as the first of these was let go. Null: no one was.</summary>
        internal Func<Vec3?> Mark;
        /// <summary>What it was aimed at.</summary>
        internal Vec3 Goal;
        internal float Looks;
        /// <summary>How long it lasts, and the how manieth of how many it is.</summary>
        public float Life;
        public int Index, Count;
        internal float Far, Next, Random;
        /// <summary>It struck, or lies still where the one before it did.</summary>
        internal bool Struck;
        internal Vec3 Aside;
        internal EffectPlayer Look;
        internal bool Over;
        /// <summary>Bounced off a barrier: it goes for no one any more.</summary>
        internal bool Astray;

        public void Bounce(Vec3 off)
        {
            Goes -= off * (2f * Goes.Dot(off));
            Turn = Base = Quat.Look(Goes, Vec3.UnitY);
            Astray = true;
        }

        /// <summary>The attack it strikes with (AtkParam_Pc), 0 none.</summary>
        public int Attack => Of.I32(0);
        /// <summary>Whom it is for: 1 enemies, 2 allies, 4 the caster, added up (its attack says; one without: enemies).</summary>
        public int For => Spells.Attacks.TryGetValue(Attack, out Row a) ? a.Bits(0x81, 0, 3) : 1;
        /// <summary>How long till it may strike the same one again (0: never).</summary>
        public float Again => AsOne.TryGetValue(Attack, out float again) ? again : Of.F32(0x58);
        /// <summary>
        /// Attacks that strike one enemy no oftener than this, all their bullets together, though the game's rows don't say so: with them alone
        /// the spikes of Aspects of the Crucible: Thorns (one volley's together, each volley by itself), Vortex of Putrescence's and Light of Miquella's bolts did many times other
        /// spells' damage for their price (by the damage table of Eldenheim.Spells.Check).
        /// </summary>
        internal const int Thorns = 210665000;
        internal static readonly Dictionary<int, float> AsOne = new Dictionary<int, float> { { Thorns, 1f }, { 210620000, 1f }, { 210670001, 0.4f }, { 44200, 1f }, { 44205, 1f } };
        /// <summary>
        /// Pest Threads' and Pest-Thread Spears' (tapped, held): each ends on whom it meets, and strikes by itself. By the table a volley went on through whom it met and struck
        /// once all together: of 30 threads six or seven were felt, and one of two spears.
        /// </summary>
        internal static readonly HashSet<int> Pests = new HashSet<int> { 72000, 210721000, 210721050 };
        public bool ThroughBodies => Of.Bit(0x98, 0) && !Pests.Contains(Attack);
    }

    /// <summary>
    /// Casts spells as Elden Ring does: what the cast's animation says at each frame, the effects it starts, and the
    /// bullets, with all that comes of them. The bullets' fields are as Smithbox's definitions explain them; where that
    /// leaves something open, a comment says "a guess".
    /// </summary>
    public sealed class Caster
    {
        private const float Fps = Consts.ANIM_FPS, Longest = 1f / 30f;
        /// <summary>(BulletCreateLimitParam: at most so many of a group at once.)</summary>
        private static readonly Dictionary<int, int> Limits = new Dictionary<int, int> { { 13, 1 }, { 15, 17 }, { 42, 2 } };

        public readonly List<EffectPlayer> Playing = new List<EffectPlayer>();
        public readonly List<Flying> Shots = new List<Flying>();
        /// <summary>The host's own: goes with each shot.</summary>
        public object By;

        private const int RoilingMagma = 10482001, SwiftShard = 10401000, SurgeOFlame = 10622000, BirdFeathers = 2007740;
        /// <summary>How far out Discus of Light and Triple Rings of Light go before they turn (by the game's rows 30 and 16 m, both too far here).</summary>
        private static readonly Dictionary<int, float> Turns = new Dictionary<int, float> { { 10670000, 10f }, { 10670100, 10f } };
        /// <summary>Watchful Spirit: its shots find someone by themselves, though their row doesn't say so.</summary>
        private const int WatchfulSpirit = 2007600;
        /// <summary>Rock Sling: its rocks are the same ones from the ground to whom they strike, and turn to them by and by (three turned aside at once, then new ones in their place, they jumped as they were let go).</summary>
        private const int RockSling = 4710;
        /// <summary>Those that can be aimed all the way up and down (by the game's rows 10 to 45 degrees): Glintstone Arc, Cannon of Haima, Mass of Putrescence, Great Oracular Bubble.</summary>
        private static readonly HashSet<int> Free = new HashSet<int> { 10407000, 10408000, 10408050, 210621000, 210621050, 10511000, 10511050 };
        /// <summary>Rykard's Rancor: it turns to whom it is for at once, and straight at them (by the game's rows it goes on, and up, for 3.5 m first, then for up to 3 m beside them).</summary>
        private static readonly HashSet<int> Eager = new HashSet<int> { 10483000, 10483001, 10483002 };
        /// <summary>Founding Rain of Stars: its way on from over the caster, level (its table's fall is from its rise), and its cloud, over whom it is for.</summary>
        private static readonly HashSet<int> CloudGoes = new HashSet<int> { 10421008, 10421058 }, Cloud = new HashSet<int> { 10421001, 10421051 };
        /// <summary>Glintblade Trio: its three are let go one by one, and each strikes (as one volley, two of them did nothing).</summary>
        private const int Trio = 2004310;

        private readonly IStage _stage;
        private readonly Func<int, Fxr> _load;
        private readonly Random _random;
        private ActionId _act;
        private bool _casting;
        private float _frame;
        /// <summary>The frames of this cast's parts before this one, and up to which of all its frames its shots so far were for.</summary>
        private float _before, _worth;
        private Spell _spell;
        private CastInfo _cast;
        private uint _seed = 1;
        private Vec3 _feet;
        private float _clock;
        private Dictionary<object, float> _met = new Dictionary<object, float>();

        /// <summary>An event whose time is now: the effect it plays, or when it next fires.</summary>
        private sealed class Running
        {
            public CastEvent Event;
            public int Effect, Slot, Dummy;
            public EffectPlayer Look;
            public bool Follows, Ends;
            public float Next;
            public bool Again;
        }

        private List<Running> _running = new List<Running>();

        public Caster(IStage stage, Func<int, Fxr> load, int seed)
        {
            _stage = stage;
            _load = load;
            _random = new Random(seed);
        }

        /// <summary>A point's place and turn from its bone's (all in Unity's axes; the point's own are the game's).</summary>
        public static void Place(in FxPoint p, Vec3 bone, Quat turned, out Vec3 at, out Quat turn)
        {
            at = bone + turned * Ours(p.At);
            turn = turned * Quat.Look(Ours(p.Forward), Ours(p.Up));
        }

        private static Vec3 Ours(Vec3 v) => new Vec3(-v.X, v.Y, -v.Z);

        /// <summary>How a weapon's own axes stand in its hand's weapon bone: the game's models point along their -Y, the right hand's bone along Y, the left's along -Y.</summary>
        public static Quat InHand(bool left) => left ? Quat.Euler(0f, 180f, 0f) : Quat.Euler(0f, 0f, 180f);

        /// <summary>A bone only effects use, at a frame of a cast that moves it: from the feet, as the caster faces.</summary>
        public static bool Track(CastInfo cast, string bone, float frame, out Vec3 at, out Quat turn)
        {
            int i = cast == null ? -1 : Array.IndexOf(cast.Bones, bone);
            if (i < 0 || cast.Tracks.Length == 0)
            {
                (at, turn) = (Vec3.Zero, Quat.Identity);
                return false;
            }
            float[] row = cast.Tracks[Math.Max(0, Math.Min(cast.Tracks.Length - 1, (int)frame))];
            at = Ours(new Vec3(row[7 * i], row[7 * i + 1], row[7 * i + 2]));
            turn = new Quat(-row[7 * i + 3], row[7 * i + 4], -row[7 * i + 5], row[7 * i + 6]);
            return true;
        }

        /// <summary>The numbers of all effects a spell can start: its casts' own, its bullets' with all that comes of them, and those of what lasts.</summary>
        public static HashSet<int> Effects(Spell spell)
        {
            var all = new HashSet<int> { spell.CastEffect, spell.FireEffect, spell.HitEffect };
            var seen = new HashSet<int>();
            void Shot(int id)
            {
                if (seen.Add(id) && Spells.Bullets.TryGetValue(id, out Row b))
                {
                    all.UnionWith(new[] { b.I32(4), b.I32(8) });
                    Lasting(b.I32(0x60));
                    Shot(b.I32(0x68));
                    Shot(b.I32(0xAC));
                }
            }
            void Lasting(int id)
            {
                if (Spells.Lasting.TryGetValue(id, out Row e) && Spells.Looks.TryGetValue(e.I32(0x170), out Row look))
                {
                    all.UnionWith(new[] { look.I32(0), look.I32(8) });
                }
            }
            for (int i = 0; i < 10; i++)
            {
                (int kind, int row, int _) = spell.Part(i);
                (kind == Spell.Lasting ? Lasting : kind == Spell.Shot ? Shot : (Action<int>)(_ => { }))(row);
            }
            foreach (CastEvent e in Spells.CastsOf(spell.Motion).SelectMany(c => c.Events))
            {
                if (e.Type == 96 || e.Type == 112 || e.Type == 118 || e.Type == 119 || e.Type == 121 || (e.Type == 114 || e.Type == 115) && e.Params[13] != 0)
                {
                    all.Add(e.I32(0));
                }
            }
            all.RemoveWhere(id => id <= 0);
            return all;
        }

        /// <summary>Nothing plays or flies.</summary>
        public bool Idle => Playing.Count == 0 && Shots.Count == 0 && !_casting;

        /// <summary>A moment later: the cast now at this frame of this action (casting: false, it is over or was cut off).</summary>
        public void Update(float dt, bool casting, ActionId act, float frame, int spell)
        {
            Cast(dt, casting, act, frame, spell);
            // (1: it goes along with its caster. 2 and 3, at the feet and on the target, no spell's has.)
            Vec3 moved = _stage.Feet - _feet;
            _feet += moved;
            Shots.FindAll(s => s.Of.Bits(0x9A, 0, 3) == 1).ForEach(s => s.At += moved);
            for (float left = dt; left > 1e-5f; left -= Longest)
            {
                float step = Math.Min(left, Longest);
                _clock += step;
                // (What comes of them starts in the next: claws that run along the ground take one of their steps at a time.)
                for (int i = 0, had = Shots.Count; i < had; i++)
                {
                    if (!Shots[i].Over)
                    {
                        Fly(Shots[i], step);
                    }
                }
            }
            Shots.RemoveAll(s => s.Over);
            for (int i = Playing.Count - 1; i >= 0; i--)
            {
                EffectPlayer p = Playing[i];
                p.Update(dt);
                p.Sounds.ForEach(s => Say(s.Key, s.Value, p));
                p.Sounds.Clear();
                if (p.Over)
                {
                    Playing.RemoveAt(i);
                }
            }
        }

        private readonly Dictionary<int, (float When, Vec3 At)> _said = new Dictionary<int, (float, Vec3)>();
        /// <summary>Gelmir's Fury's fire and its lumps, five times a second: one roar as long as they come (each began with the fire's lighting).</summary>
        private static readonly HashSet<int> Roars = new HashSet<int> { 524512, 524513 };

        /// <summary>An effect's sound, once for all of a volley (a tenth of a second); one that goes on stops with the effect, or with the last of those that took its place.</summary>
        private void Say(int id, Vec3 at, EffectPlayer of)
        {
            bool roars = Roars.Contains(id), just = _said.TryGetValue(id, out (float When, Vec3 At) was) && _clock - was.When < (roars ? 1f : 0.1f) && was.At.Distance(at) < 8f;
            if (!just || roars)
            {
                _said[id] = (_clock, at);
            }
            if (!just && !of.Silent)
            {
                _stage.Sound(id, at, roars ? (Func<Vec3?>)(() => _clock - _said[id].When > 0.5f ? (Vec3?)null : _said[id].At) : () => of.Sings(id));
            }
        }

        /// <summary>All gone at once, or all but the glintblades that wait or are on their way.</summary>
        public void Clear(bool butBlades = false, IEnumerable<EffectPlayer> but = null)
        {
            Shots.RemoveAll(s => !(butBlades && (Overhead(s) || Blades.Contains(s.Id))));
            var stay = new HashSet<EffectPlayer>(but ?? new EffectPlayer[0]);
            Playing.FindAll(p => !stay.Contains(p) && !Shots.Exists(s => s.Look == p)).ForEach(p =>
            {
                p.Stop();  // (what sounds on and on listens for that)
                Playing.Remove(p);
            });
            _running.Clear();
            _casting = false;
        }

        // ---- the cast ----

        private void Cast(float dt, bool casting, ActionId act, float frame, int spell)
        {
            // (A quick cast landing before its shot goes on where it was in the air.)
            if (casting && _casting && frame >= _frame && act.C == Player.QuickLand && act.A == _act.A && act.B == _act.B && _act.C >= Player.QuickUp && _act.C < Player.QuickFall)
            {
                _act = act;
                _cast = _spell != null ? Spells.Cast(act) : null;
            }
            bool same = casting && _casting && act == _act && frame >= _frame;
            if (!same)
            {
                (_before, _worth) = casting && _casting ? (_before + _frame, _worth) : (0f, 0f);
                if (!(casting && act == _act && act.C == Player.Held))
                {
                    _met = new Dictionary<object, float>();
                }
                List<Running> before = _running;
                _running = new List<Running>();
                _casting = casting;
                _act = act;
                _spell = casting ? Spells.Get(spell) : null;
                _cast = casting && _spell != null ? Spells.Cast(act) : null;
                if (_cast != null)
                {
                    Begin(-1f, frame, before);
                }
                before.ForEach(End);
            }
            else if (_cast != null)
            {
                Begin(_frame, frame, null);
            }
            _frame = frame;
            KeepHeads(false);
            for (int i = _running.Count - 1; i >= 0; i--)
            {
                Running r = _running[i];
                Go(r, dt);
                if (frame >= r.Event.To)
                {
                    End(r);
                    _running.RemoveAt(i);
                }
            }
        }

        private void Begin(float after, float upTo, List<Running> before)
        {
            foreach (CastEvent e in _cast.Events)
            {
                if (e.From <= after || e.From > upTo)
                {
                    continue;
                }
                switch (e.Type)
                {
                    case 64:
                        _running.Add(new Running { Event = e, Dummy = e.I32(0) });
                        Price(e, e.From);
                        break;
                    case 66:
                    case 67:
                        _stage.Affect(e.I32(0));
                        break;
                    case 145:
                        _stage.Shake(e.I16(0));
                        break;
                    case 96:
                        Look(e, e.I32(0), e.I32(4), e.I32(8), e.Params[13] != 0, before);
                        break;
                    case 112:
                        Look(e, e.I32(0), e.I16(4), -1, false, before);
                        break;
                    case 114:
                    case 115:
                        _headOf = _spell.Id;
                        KeepHeads(e.Type == 114 && Heads.Contains(_headOf));
                        // The spell's own effect of that kind (or, of the few that say so, one by number).
                        int id = e.Params[13] == 0 ? e.Params[14] == 0 ? _spell.CastEffect : e.Params[14] == 1 ? _spell.FireEffect : _spell.HitEffect : e.I32(0);
                        int source = e.I16(4), dummy = e.I16(6);
                        Look(e, id, source == 2 && dummy < 10000 ? dummy + 10000 : source == 1 && dummy < 10000 ? dummy + 20000 : dummy, e.I32(8), e.Params[15] != 0, before);
                        break;
                    case 119:
                    case 121:
                        Look(e, e.I32(0), e.I16(4), -1, true, before);
                        break;
                    case 118:
                        // (Along a blade: from its middle, a guess.)
                        Look(e, e.I32(0), e.I16(6) + (e.I16(4) == 2 ? 10000 : e.I16(4) == 1 ? 20000 : 0), e.I16(10), true, before);
                        break;
                }
            }
        }

        /// <summary>Takes a part's price, each time it goes off (Comet Azur's is 10 FP for every fifth of a second).</summary>
        private void Price(CastEvent e, float at)
        {
            (int _, int id, int pay) = _spell.Part(e.Params[8]);
            if (pay < 2 && id >= 0 && e.Params[9] != 0)  // (byte 9: this one takes it)
            {
                // From the start of the cast, or the last shot's end, till another spell may be cast; a spell held on: till now. (Divine
                // Bird Feathers without its wind-up: the first feather would be worth twenty of the others.)
                bool on = _cast.Events.Any(Sprays) || _cast.Again >= Consts.NEVER && ErData.Action(Spells.CastId(_spell.Motion, _act.B, Player.Held)) != null;
                float end = on ? at : _cast.Again < Consts.NEVER ? _cast.Again : _cast.Next, till = _before + Math.Max(at, end);
                float since = _worth == 0f && _spell.Id == BirdFeathers ? till : _worth;
                _worth = Math.Max(_worth, till);
                // (Never more than has gone by since the last: tapped again and again, some spells come faster than their motion's own end.)
                _stage.Pay(pay == 1, Math.Min(Math.Max(0f, till - since) / Fps, _clock - _paid));
                _paid = _clock;
            }
        }

        private float _paid = float.MinValue;

        /// <summary>How much of what a second of Valheim's Staff of Embers earns (35 Eitr a shot) one of this spell's does: by what it costs, and never more. (Divine Bird Feathers' 3 are for each of ten feathers a second.)</summary>
        public static float Earns(Spell spell) => spell.Id == BirdFeathers ? 0.27f : Math.Min(1f, spell.Fp / 35f);

        /// <summary>The skill a payment is worth, once what it paid for reaches someone: Valheim's fireball's, and the same part's again its ice shard's. (Half for Divine Bird Feathers, the fastest of all.)</summary>
        public static float Teaches(Spell spell, bool again) => (again ? 0.2f : 1f) * (spell.Id == BirdFeathers ? 0.5f : 1f);

        /// <summary>A part that shoots, and is paid for, again and again: how long goes by how long it is held.</summary>
        private bool Sprays(CastEvent e)
        {
            if (e.Type != 64 || e.To - e.From <= 10f || e.Params[4] == 0 || e.Params[9] == 0)
            {
                return false;
            }
            (int kind, int row, int pay) = _spell.Part(e.Params[8]);
            return pay < 2 && kind == Spell.Shot && Spells.Bullets.TryGetValue(row, out Row b) && b.F32(0x18) > 0f;
        }

        private void Look(CastEvent e, int effect, int dummy, int slot, bool follows, List<Running> before)
        {
            if (effect <= 0)
            {
                return;
            }
            // The part before had it on already: it plays on.
            Running last = before?.Find(r => r.Look != null && r.Effect == effect && r.Dummy == dummy && r.Slot == slot && slot >= 0);
            if (last != null)
            {
                before.Remove(last);
                last.Event = e;
                _running.Add(last);
                return;
            }
            if (!Where(dummy, out Vec3 at, out Quat turn))
            {
                return;
            }
            bool level = (e.Type == 96 || e.Type == 114 || e.Type == 115) && e.Params[12] != 0;
            if (e.Type == 112)
            {
                at.Y = _stage.Ground(at);
                level = true;
            }
            // (One told to last no longer than a moment is not to be cut short by its event's end, unless it has no end of its own.)
            _running.Add(new Running
            {
                Event = e, Effect = effect, Dummy = dummy, Slot = slot, Follows = follows, Ends = e.To - e.From > 3f || Endless.Contains(effect), Look = Play(effect, at, level ? _stage.Facing : turn, _spell.Id),
            });
        }

        /// <summary>Effects that some cast starts for a moment and that never end by themselves: Carian Greatsword's and Adula's Moonblade's first light stayed where it was cast.</summary>
        public static readonly HashSet<int> Endless = new HashSet<int> { 523740, 523890, 523753, 523260, 528130, 528141 };

        private bool Where(int dummy, out Vec3 at, out Quat turn)
        {
            // (Some casts of the left hand's still name the right hand, or what it holds: half of Flame, Fall Upon Them's fireballs came out of it.)
            dummy = _act.B != 1 ? dummy : dummy == 1 ? 3 : dummy >= 10000 && dummy < 20000 ? dummy + 10000 : dummy;
            if (dummy >= 0 && _stage.Point(dummy, out at, out turn))
            {
                return true;
            }
            at = _stage.Feet;
            turn = _stage.Facing;
            return dummy <= 0 || dummy == 900;
        }

        /// <summary>Spells whose effects are dark by design. The others only glow.</summary>
        private static readonly HashSet<int> Darks = new HashSet<int> { 4650, 6530, 6500, 4610, 4620, 5000, 5001, 5020, 7210, 2007200, 6520, 4660, 4670, 4600 };
        /// <summary>Putrescence: dark as those, but purple where they are black (the shader knows it by this Dark).</summary>
        private static readonly HashSet<int> Putrid = new HashSet<int> { 2006210, 2006200 };
        private const float PutridDark = 0.9f;
        /// <summary>The black flame: dark, but seen through at its edges as fire is (the shader knows it by this Dark too).</summary>
        private static readonly HashSet<int> BlackFlames = new HashSet<int> { 6210, 6230, 6240, 6250, 6260, 6270, 7530 };
        private const float BlackDark = 0.98f;

        /// <summary>
        /// Spells of lightning, of madness, which looks much like it, and Golden Arcs and Spira: white-hot in the middle and brighter all round. By Valheim's day their bolts were thin lines of one colour, and what ran
        /// over the ground from them was hardly seen.
        /// </summary>
        private static readonly HashSet<int> Bolts = new HashSet<int> { 6900, 2006900, 6910, 6920, 6921, 6930, 6940, 6941, 6950, 2006910, 2006920, 2007010, 5040, 7310, 7311, 7320, 7330, 2007300, 2007700, 2007720 };
        /// <summary>Pest Threads' attack, and how wide each is (m): as thin as the game's (0.1), most went past a body no wider than Valheim's.</summary>
        private const int Threads = 72000;
        private const float ThreadsWide = 0.3f;
        /// <summary>Drawn so much thicker: Pest Threads and Pest-Thread Spears, that were hairs, and Golden Arcs.</summary>
        private static readonly Dictionary<int, float> Thicker = new Dictionary<int, float> { { 7200, 2.5f }, { 2007210, 3f }, { 2007700, 1.6f } };

        /// <summary>...but not Knight's Lightning Spear's further spears while they wait: they outshone the one thrown.</summary>
        private static readonly HashSet<int> Waiting = new HashSet<int> { 541111, 541112, 541116, 541117 };

        /// <summary>Starts an effect of a spell's there; whoever asked moves and stops it. Null: there is none of that number.</summary>
        public EffectPlayer Play(int effect, Vec3 at, Quat turn, int spell = 0)
        {
            Fxr f = effect > 0 ? _load(effect) : null;
            if (f == null)
            {
                return null;
            }
            var p = new EffectPlayer(f, _load, _seed++ * 7919u + (uint)effect) { At = at, Turn = turn, Dark = Darks.Contains(spell) ? 1f : BlackFlames.Contains(spell) ? BlackDark : Putrid.Contains(spell) ? PutridDark : Bolts.Contains(spell) && !Waiting.Contains(effect) ? 2f : 0f, Thick = Thicker.TryGetValue(spell, out float thick) ? thick : 1f };
            p.Update(0f);  // (it begins here, however far a shot goes in its first step: Placidusax's beam is what a shot leaves behind)
            Playing.Add(p);
            return p;
        }

        private void Go(Running r, float dt)
        {
            if (r.Look != null)
            {
                if (r.Follows && Where(r.Dummy, out Vec3 at, out Quat turn))
                {
                    r.Look.At = at;
                    r.Look.Turn = r.Event.Type != 112 && (r.Event.Type == 118 || r.Event.Type == 119 || r.Event.Type == 121 || r.Event.Params[12] == 0) ? turn : _stage.Facing;
                    // (Crucible Breath's fire goes as the back is bent, which against Valheim's flat ground was straight into it.)
                    r.Look.Turn = r.Effect == CrucibleFire ? Quat.Axis(_stage.Facing * new Vec3(1f, 0f, 0f), -6f) * r.Look.Turn : r.Look.Turn;
                }
                return;
            }
            if (r.Event.Type != 64)
            {
                return;
            }
            (int kind, int id, int _) = _spell.Part(r.Event.Params[8]);
            if (kind == Spell.Strike)
            {
                Swing(id, r);
                return;
            }
            r.Next -= dt;
            while (r.Next <= 0f)
            {
                float every = 0f;
                if (r.Again)
                {
                    Price(r.Event, _frame);
                }
                r.Again = true;
                if (kind == Spell.Lasting)
                {
                    if (id > 0)
                    {
                        _stage.Affect(id);
                    }
                }
                else if (id > 0 && Spells.Bullets.TryGetValue(id, out Row b))
                {
                    Where(r.Dummy, out Vec3 at, out Quat turn);
                    // (2: it goes the way the point points, as a dragon's mouth does.)
                    bool pointed = r.Event.Params[5] == 2;
                    Vec3 aim = _stage.Locked ?? (Lobbed(b) ? at + Tilted() * Vec3.UnitZ * 100f : _stage.Aim(at));
                    if (id == SwiftShard && _stage.Locked == null)
                    {
                        // (Too fast to turn to anyone on its way: it sets out at them.)
                        aim = _stage.Ahead(at, aim - at, 20f) ?? aim;
                    }
                    Quat way = Player.IsSpellBow(_spell.Id) ? OffBow(b, at, aim) : pointed ? Pointed(b, at, turn, aim) : Aimed(id, b, at, _stage.Facing, aim);
                    Fire(id, at, way, null, _spell.Id == Trio ? null : _met, pointed ? way * Vec3.UnitZ : (aim - at).NormalizeOrZero(), false, _stage.Locked is Vec3 locked ? _stage.Keep(locked) : null, aim, pointed);
                    every = r.Event.Params[4] != 0 ? b.F32(0x18) : 0f;
                }
                r.Next = every > 0f ? r.Next + every : float.MaxValue;
            }
        }

        private void Swing(int attack, Running r)
        {
            if (!Spells.Attacks.TryGetValue(attack, out Row row))
            {
                return;
            }
            var where = new List<(Vec3, Vec3, float)>();
            for (int i = 0; i < 4; i++)
            {
                int from = row.I16(0x2C + 2 * i), to = row.I16(0x34 + 2 * i);
                float radius = row.F32(4 * i);
                if (from > 0 && radius > 0f && _stage.Point(from, out Vec3 a, out _))
                {
                    where.Add((a, to > 0 && _stage.Point(to, out Vec3 b, out _) ? b : a, radius));
                }
            }
            if (where.Count > 0)
            {
                _stage.Swing(attack, r, where);
            }
        }

        private void End(Running r)
        {
            if (r.Ends && r.Look != null && r.Event.Type == 114 && Heads.Contains(_headOf) && !_running.Exists(o => o.Effect == r.Effect))
            {
                Quat faces = _stage.Facing.Inverse();
                _heads.Add((r.Look, faces * (r.Look.At - _stage.Feet), faces * r.Look.Turn, _clock + 1f));
            }
            else if (r.Ends)
            {
                r.Look?.Stop();
                // The Crucible's horn goes in a burst of gold, as it came: its own sparks were too few to be seen by day, and it was simply gone.
                if ((r.Effect == RightHorn || r.Effect == LeftHorn) && r.Look != null && Play(HornBurst, r.Look.At + r.Look.Turn * new Vec3(r.Effect == RightHorn ? 0.3f : -0.3f, 0.2f, -0.2f), r.Look.Turn) is EffectPlayer burst)
                {
                    Quat faces = _stage.Facing.Inverse();
                    _heads.Add((burst, faces * (burst.At - _stage.Feet), faces * burst.Turn, _clock + 0.1f));
                }
            }
        }

        private const int CrucibleFire = 530021, RightHorn = 530012, LeftHorn = 530017, HornBurst = 530011;

        /// <summary>The dragons' breaths, whose head stays a second longer than its motion says: gone with it, it left the last of the breath hanging in the air.</summary>
        private static readonly HashSet<int> Heads = new HashSet<int> { 7000, 7001, 7010, 7011, 7020, 7021, 7030, 7031, 7040, 7041, 2007020 };
        private readonly List<(EffectPlayer Look, Vec3 At, Quat Turn, float Till)> _heads = new List<(EffectPlayer, Vec3, Quat, float)>();
        private int _headOf;

        private void KeepHeads(bool another)
        {
            for (int i = _heads.Count - 1; i >= 0; i--)
            {
                (EffectPlayer look, Vec3 at, Quat turn, float till) = _heads[i];
                (look.At, look.Turn) = (_stage.Feet + _stage.Facing * at, _stage.Facing * turn);
                if (another || _clock > till)
                {
                    look.Stop();
                    _heads.RemoveAt(i);
                }
            }
        }

        // ---- the bullets ----

        private float Roll(float most) => ((float)_random.NextDouble() - 0.5f) * most;

        /// <summary>The way a shot starts: ahead, or at what it is for as far aside as its table allows.</summary>
        private static Quat Aimed(int id, Row b, Vec3 at, Quat ahead, Vec3 to) =>
            b.U8(0x91) > 0 ? Toward(ahead, to + Vec3.UnitY * b.F32(0xA0) - at, Free.Contains(id) ? 88f : b.U8(0x91)) : ahead;

        /// <summary>
        /// The way one of Loretta's bows shoots: as the body stands, up or down to what it is aimed at; from there at whom it is locked on as far as its table
        /// allows (Mastery's: not at all, but each of its four by 5 degrees), or at what is looked at, which the bow may still be on its way to.
        /// </summary>
        private Quat OffBow(Row b, Vec3 at, Vec3 to)
        {
            float up = (float)(Math.Asin(Math.Max(-1f, Math.Min(1f, (to - at).NormalizeOrZero().Y))) * 180.0 / Math.PI);
            Quat bow = _stage.Facing * Quat.Euler(-Math.Max(-Player.BowUp, Math.Min(Player.BowUp, up)), 0f, 0f);
            return Toward(bow, to - at, _stage.Locked == null ? 30f : b.U8(0x91));
        }

        /// <summary>A single shot thrown in an arc (no breath's and no cloud's). It doesn't turn to anyone on its way, whatever its row says: turned a little at each step, it lost its fall and went almost straight.</summary>
        private static bool Thrown(Row b) => b.U16(0x80) <= 1 && b.I16(0x84) == 0 && b.F32(0x1C) > 0f && b.F32(0x20) > 0f && b.F32(0x20) < 100f && b.F32(0x28) >= 10f && b.F32(0x10) > 1f;

        /// <summary>
        /// How far up it must be thrown to come down on them, in degrees, flown out as it will be: the flattest way that does, or the nearest to it. (By the
        /// table's, on top of the way straight at them, Cannon of Haima went far over whoever was locked on.)
        /// </summary>
        private float Throw(Row b, Vec3 at, Vec3 to)
        {
            Vec3 level = new Vec3(to.X - at.X, 0f, to.Z - at.Z);
            float far = level.Length(), best = 0f, least = float.MaxValue;
            for (float up = -88f; up <= 60f; up += 1f)
            {
                var s = new Flying { Of = b, At = at, Turn = Quat.Look(level, Vec3.UnitY) * Quat.Euler(-up, 0f, 0f), Mark = () => to };
                s.Goes = s.Turn * new Vec3(0f, 0f, b.F32(0x28));
                float off = to.Distance(at);
                while (s.Age < b.F32(0x10) && off < least + 60f)
                {
                    Vec3 was = s.At;
                    s.Age += Longest;
                    Move(s, Longest, 0);
                    Vec3 way = s.At - was;
                    off = Math.Min(off, to.Distance(was + way * Math.Max(0f, Math.Min(1f, (to - was).Dot(way) / Math.Max(way.LengthSquared(), 1e-6f)))));
                    if (new Vec3(s.At.X - at.X, 0f, s.At.Z - at.Z).Length() > far + 1f || s.At.Y < Math.Min(at.Y, to.Y) - 3f)
                    {
                        break;
                    }
                }
                if (off < least - 0.05f)
                {
                    (best, least) = (up, off);
                }
            }
            return best;
        }

        /// <summary>
        /// The way a dragon's mouth or a staff points, up or down to what is aimed at as far as its table allows: a breath sweeps from side to
        /// side with the head, but went over the head of who stood before it. (Comet Azur's says 0; so that it can be aimed at all, 60.)
        /// </summary>
        private static Quat Pointed(Row b, Vec3 at, Quat turn, Vec3 to)
        {
            Vec3 way = turn * Vec3.UnitZ;
            float Up(Vec3 v) => (float)(Math.Asin(Math.Max(-1f, Math.Min(1f, v.NormalizeOrZero().Y))) * 180.0 / Math.PI);
            float most = b.U8(0x91) > 0 ? b.U8(0x91) : 60f, is_ = Up(way), up = is_ + Math.Max(-most, Math.Min(most, Up(to - at) - is_));
            up = b.F32(0x1C) < 0f ? Math.Max(up, -10f) : up;  // (Crucible Breath's rises by itself on its way; as low as the bowed head points it went into the ground two steps ahead)
            return Math.Abs(way.Y) > 0.99f ? turn : Quat.Look(new Vec3(way.X, 0f, way.Z), Vec3.UnitY) * Quat.Euler(-up, 0f, 0f);
        }

        /// <summary>One that flies in an arc: how far is up to how high the caster looks, not to what is in view.</summary>
        private static bool Lobbed(Row b) => b.I8(0x90) != 0 || b.F32(0x1C) > 0f || b.F32(0x20) > 0f;

        private Quat Tilted() => _stage.Facing * Quat.Euler(-_stage.Pitch, 0f, 0f);

        /// <summary>Turned to a way, by so many degrees at most.</summary>
        private static Quat Toward(Quat from, Vec3 way, float most)
        {
            Vec3 now = from * Vec3.UnitZ, to = way.NormalizeOrZero();
            float apart = (float)(Math.Acos(Math.Max(-1f, Math.Min(1f, now.Dot(to)))) * 180.0 / Math.PI);
            if (to == Vec3.Zero || apart < 0.01f)
            {
                return from;
            }
            if (apart <= most)
            {
                return Quat.Look(to, Vec3.UnitY);
            }
            Vec3 axis = Quat.Cross(now, to).NormalizeOrZero();
            return Quat.Look(Quat.Axis(axis == Vec3.Zero ? Vec3.UnitY : axis, most) * now, Vec3.UnitY);
        }

        private static bool Has(int id) => id > 0 && Spells.Bullets.ContainsKey(id);

        /// <summary>A volley of a bullet's, from a place that way; from the one before it (parent) or the caster.</summary>
        public void Fire(int id, Vec3 at, Quat way, Flying parent = null, Dictionary<object, float> shared = null, Vec3 aimed = default, bool last = false, Func<Vec3?> mark = null, Vec3 goal = default, bool pointed = false)
        {
            if (!Spells.Bullets.TryGetValue(id, out Row b) || Shots.Count > 300)
            {
                return;
            }
            int count = Math.Max(1, b.U16(0x80)), group = b.U8(0xC1);
            if (group > 0 && Limits.TryGetValue(group, out int most))
            {
                // The oldest make room; a volley of more than that comes whole (Black Flame Ritual's nine, of a group of one).
                List<Flying> had = Shots.FindAll(s => !s.Over && s != parent && s.Of.U8(0xC1) == group);
                foreach (Flying old in had.Take(had.Count + count - Math.Max(most, count)))
                {
                    old.Over = true;
                    old.Look?.Stop();
                }
            }
            if (b.I32(0x60) > 0)
            {
                _stage.Affect(b.I32(0x60));
            }
            if (Overhead(b))
            {
                PutAway();
            }
            if (Returns(b))
            {
                way = Quat.Look(Home - at, Vec3.UnitY);
            }
            if (Rings.Contains(id) && parent != null)
            {
                way = Quat.Look(parent.Way, Vec3.UnitY) * Quat.Euler(0f, -b.I16(0x84), 0f);
            }
            if (id == VortexFire)
            {
                way = Level(Quat.Look(Home - at, Vec3.UnitY), way * Vec3.UnitZ) * Quat.Euler(0f, -b.I16(0x84), 0f);
            }
            // (Each volley of the Crucible's thorns strikes by itself, its own spikes as one.)
            shared = b.I32(0) == Flying.Thorns ? new Dictionary<object, float>() : parent?.Shared ?? shared ?? new Dictionary<object, float>();
            // (Watchful Spirit goes on for ten seconds: with the one it was cast at gone, for others.)
            mark = parent == null ? mark : parent.Spell == WatchfulSpirit && parent.Mark?.Invoke() == null ? null : parent.Mark;
            goal = parent != null ? parent.Goal : goal == Vec3.Zero ? at + way * Vec3.UnitZ * 30f : goal;
            float rises = Climb.TryGetValue(id, out float climbs) ? climbs : b.I8(0x90);
            if (Math.Abs(rises) > 85f)
            {
                // (Straight up or down it is, however steep the one before went: thrown at someone right before the caster, Honed Bolt came down behind them.)
                way = Level(way, parent != null ? parent.Way : _stage.Facing * Vec3.UnitZ);
            }
            if (CloudGoes.Contains(id) || mark != null && Eager.Contains(id))
            {
                rises = 0f;
            }
            else if (parent == null && !pointed && mark?.Invoke() is Vec3 whom && Thrown(b))
            {
                rises = Throw(b, at, whom);
                way = Level(Quat.Look(whom - at, Vec3.UnitY), _stage.Facing * Vec3.UnitZ);
            }
            else if (Free.Contains(id))
            {
                // (Looking down it is thrown less far up, and straight at the feet not at all.)
                rises *= Math.Max(0f, Math.Min(1f, 1f + (float)(Math.Asin(Math.Max(-1f, Math.Min(1f, (way * Vec3.UnitZ).Y))) * 2.0 / Math.PI) * 1.5f));
            }
            for (int i = 0; i < count; i++)
            {
                Vec3 place = at;
                if (Cloud.Contains(id) && mark?.Invoke() is Vec3 under)
                {
                    // (A little short of them: its stars come down in a ring, 1.5 to 5.4 m out, and no one in the very middle was ever struck.)
                    place = new Vec3(under.X, _stage.Ground(under) + at.Y - _stage.Feet.Y, under.Z) - parent.Way * 0.9f;
                }
                switch (b.Bits(0x9A, 3, 3))
                {
                    case 1:
                        // Somewhere on the ground round it (in a circle this wide across: a guess). Death Lightning's come from the raised hand, 2 m up.
                        double round = _random.NextDouble() * 2.0 * Math.PI, far = Math.Sqrt(_random.NextDouble()) * b.F32(0xC4) * 0.5;
                        place += new Vec3((float)(Math.Cos(round) * far), 0f, (float)(Math.Sin(round) * far));
                        place.Y = _stage.Ground(place + Vec3.UnitY * 3f);
                        break;
                    case 2:
                        // On from what was hit: a little above the ground, to come down on it again (how high is a guess, by how far claws and waves run).
                        place.Y = _stage.Ground(place + Vec3.UnitY * 2f) + 1f;
                        break;
                    case 3:
                    case 4:
                        place = _stage.Nearest(at, Math.Max(b.F32(0x14), 10f)) is Vec3 near ? new Vec3(near.X, _stage.Ground(near), near.Z) : at;
                        break;
                    case 0 when id == RoilingMagma || id == RoilingMagma + 50:
                        // (A lump of it that struck someone drops at their feet.)
                        place.Y = _stage.Ground(place) + 0.15f;
                        break;
                    case 0 when id == TibiasSkeletons:
                        // (Its skeletons stand 1.7 m under the middle of it: what the game's shot hits is that high.)
                        place.Y = _stage.Ground(place + Vec3.UnitY * 0.5f) + 1.7f;
                        break;
                    case 6:
                        // Over and behind what is aimed at (how far is a guess).
                        Vec3 aim = mark?.Invoke() ?? _stage.Aim(at);
                        place = aim.Distance(at) <= b.F32(0x14) + 2f ? aim : at + _stage.Facing * Vec3.UnitZ * Math.Min(b.F32(0x14), 10f);
                        break;
                }
                float up = rises + i * b.I16(0x88) + Roll(b.F32(0xA8));
                Quat aside = way * Quat.Euler(0f, b.I16(0x84) + i * b.I16(0x86) + Roll(b.F32(0xA4)), 0f), angles = Quat.Euler(-up, 0f, 0f);
                float life = b.F32(0x10) + b.F32(0xD0) * (float)_random.NextDouble() + (b.I32(0) == Threads ? 0.5f : 0f), wide = b.F32(0x54);
                var s = new Flying
                {
                    Id = id, Of = b, By = parent != null ? parent.By : By, Spell = parent?.Spell ?? _spell?.Id ?? 0, At = place, Turn = aside * angles, Base = aside, Index = i, Count = count, Life = b.F32(0x10) < 0f ? 60f : Returns(b) && !Has(b.I32(0x68)) ? 10f : id == VortexFire ? VortexBurns : Math.Max(life, 0.01f),
                    Radius = b.I32(0) == Threads ? ThreadsWide : b.F32(0x44), Next = b.F32(0xBC) + Every(b), Now = _clock, Shared = shared, Met = !Further.Contains(id) && !Flying.Pests.Contains(b.I32(0)) && (b.Bit(0x9B, 2) || Flying.AsOne.ContainsKey(b.I32(0))) && Hurts(b.I32(0)) ? shared : new Dictionary<object, float>(),
                    From = parent?.From ?? at, Way = parent?.Way ?? (aimed == Vec3.Zero ? way * Vec3.UnitZ : aimed), Aside = mark != null && Eager.Contains(id) ? Vec3.Zero : new Vec3(Roll(2f * wide), Roll(2f * wide), Roll(2f * wide)), Random = (float)_random.NextDouble(),
                    Mark = mark, Goal = goal,
                };
                if (s.Spell == WatchfulSpirit)
                {
                    (s.From, s.Way) = (place, _stage.Facing * Vec3.UnitZ);
                }
                // (As fast as the one before went, if that says so, but only as this one may.)
                s.Goes = s.Turn * new Vec3(0f, 0f, last && parent.Of.Bit(0xC3, 0) ? Math.Max(b.F32(0x38), Math.Min(b.F32(0x34), parent.Goes.Length())) : b.F32(0x28));
                // (Not up as well: unseen, it dropped its bolts from 18 m, onto any roof between.)
                s.Goes = Climbs(id) ? new Vec3(s.Goes.X, 0f, s.Goes.Z) : s.Goes;
                s.Struck = last && parent.Struck && s.Goes == Vec3.Zero;
                if (Blades.Contains(id))
                {
                    Vec3 prey = mark?.Invoke() ?? goal;
                    s.Turn = s.Base = Quat.Look(prey - place, Vec3.UnitY);
                    (s.From, s.Way) = (place, (prey - place).NormalizeOrZero());
                    s.Goes = s.Turn * new Vec3(0f, 0f, 28f);
                }
                Quat stands = Stands(b, s.Turn, way);
                if (parent?.Look != null && (b.Bit(0x9C, 7) || GoesOn(id) || s.Spell == RockSling && b.I32(4) == parent.Of.I32(4)))
                {
                    s.Look = parent.Look;
                    parent.Look = null;
                }
                else
                {
                    s.Look = Play(b.I32(4), place, stands, s.Spell);
                    if (last && s.Look != null && parent.Look != null && parent.Of.I32(4) == b.I32(4))
                    {
                        // (The same shot flying on, only faster or turning: a star was heard to be let go again as it began to seek.)
                        s.Look.Silent = true;
                        parent.Look.Heir = parent.Look.Heir ?? s.Look;
                    }
                }
                foreach (int sound in new[] { b.I32(0xD8), b.I32(0xDC) })
                {
                    if (sound > 0)
                    {
                        _stage.Sound(sound, place, () => s.Over ? (Vec3?)null : s.At);
                    }
                }
                Shots.Add(s);
                _stage.Born(s);
                float reach = Math.Max(s.Radius, b.F32(0x4C) > 0f ? b.F32(0x48) : 0f);
                if (reach >= 1f && s.Attack > 0 && s.Goes == Vec3.Zero)
                {
                    _stage.Burst(s, reach);
                }
            }
        }

        /// <summary>(One that does no harm, as a moon on its way, keeps no one from what comes of it.)</summary>
        public static bool Hurts(int attack) => Spells.Hurts(attack);

        /// <summary>Fire Serpent's first three turns, up out of the hand before it goes at them (by the table's own it hardly left the hand's height).</summary>
        private static readonly Dictionary<int, float> Climb = new Dictionary<int, float>
        {
            // (And Vortex of Putrescence's, up before they fall: 0.7 m higher than by the table, and down at the same moment.)
            { 210620001, 35f }, { 210620002, 5f }, { 210620003, -20f }, { 210620004, -45f },
            { 210780000, 10f }, { 210780001, 60f }, { 210780002, 45f }, { 210780050, 10f }, { 210780051, 60f }, { 210780052, 45f },
        };

        /// <summary>Knight's Lightning Spear's further spears: each strikes by itself, at what the first was thrown at.</summary>
        private static readonly HashSet<int> Further = new HashSet<int> { 210690005, 210690055 };

        /// <summary>How long till it lets go of the next of its own (the first too: Ancient Dragons' Lightning Strike's drop one each in their 0.3 seconds, after 0.15 to 0.25).</summary>
        private float Every(Row b) => Math.Max(0.02f, b.F32(0xB0) + (b.F32(0xB4) - b.F32(0xB0)) * (float)_random.NextDouble());

        /// <summary>How a bullet's effect stands: as it goes, or (1) upright.</summary>
        private static Quat Stands(Row b, Quat turn, Quat way)
        {
            if (b.U8(0xC0) != 1)
            {
                return turn;
            }
            Vec3 ahead = turn * Vec3.UnitZ;
            ahead.Y = 0f;
            if (ahead.LengthSquared() < 1e-4f)
            {
                ahead = way * Vec3.UnitZ;
                ahead.Y = 0f;
            }
            return Quat.Look(ahead, Vec3.UnitY);
        }

        /// <summary>The second half of Night Maiden's Mist's fifteen seconds: the same cloud, that was seen to begin anew.</summary>
        public static bool GoesOn(int id) => id == 10650002 || id == 10650052;

        /// <summary>How near Eternal Darkness draws magic in from (a guess, the game's table has no such number), and how wide its black is, where that ends.</summary>
        public const float Pulls = 5f, Black = 0.9f;

        /// <summary>The way of a shot that Eternal Darkness draws in, after a moment: round it, nearer and nearer (once about, from its edge to the black); the fast are only turned aside. Apart: from its middle.</summary>
        public static Vec3 Orbit(Vec3 apart, Vec3 goes, float dt)
        {
            float far = Math.Max(apart.Length(), 0.1f), speed = Math.Max(goes.Length(), 6f);
            Vec3 round = new Vec3(apart.Z, 0f, -apart.X).NormalizeOrZero();
            round = round.Dot(goes) < 0f ? -round : round;
            Vec3 want = (round - apart * (0.5f / far)).NormalizeOrZero(), way = goes.NormalizeOrZero();
            return (way + (want - way) * (1f - (float)Math.Exp(-6f * Math.Min(speed, 15f) / far * dt))).NormalizeOrZero() * speed;
        }

        private const int TibiasSkeletons = 10503011;

        /// <summary>
        /// Vortex of Putrescence's fires, from the ring it fell in to its caster: straight at them, and gaining as the table says of one beyond its reach
        /// (it has none), for long enough to get there. (Taken as within it, for the table's 0.25 seconds, they stopped after a metre and a half.)
        /// </summary>
        private const int VortexFire = 210620011;
        private const float VortexBurns = 0.36f;

        /// <summary>
        /// Rings of Spectral Light, once out at the caster's sides: from there they go the way of the cast. (By the table they turn the same way
        /// twice, which is backwards; the game's go forwards.)
        /// </summary>
        private static readonly HashSet<int> Rings = new HashSet<int> { 210500002, 210500003, 210500052, 210500053 };

        /// <summary>The glintblades that waited over the caster, on their way: as the skill Glintblade Phalanx's, fast and straight at whom they are for.</summary>
        private static readonly HashSet<int> Blades = new HashSet<int> { 10430001, 10430101, 10430201, 10439003, 10439053, 210431006, 210431056 };

        /// <summary>
        /// Discus of Light's and Triple Rings' way back: straight at the caster, and it ends there. (The game's lives of 0.1 and 0.5 seconds
        /// are no time for that; kept to them, and turning to the caster only by and by, it went on outwards.)
        /// </summary>
        private static bool Returns(Row b) => b.Bits(0x9A, 0, 3) == 5;

        private Vec3 Home => _stage.Feet + Vec3.UnitY;

        /// <summary>One that waits about its caster (Glintblade Phalanx's blades) for an enemy to come near.</summary>
        private static bool Waits(Flying s) => s.Of.I32(0x64) > 0;

        /// <summary>A glintblade of a phalanx, over its caster. (The other that waits, which only shoots others, is none.)</summary>
        public static bool Overhead(Flying s) => Overhead(s.Of);

        private static bool Overhead(Row b) => b.I32(0x64) > 0 && !Has(b.I32(0xAC));

        /// <summary>The glintblades that wait go: others take their place.</summary>
        public void PutAway()
        {
            foreach (Flying s in Shots.Where(s => !s.Over && Overhead(s)))
            {
                s.Over = true;
                s.Look?.Stop();
            }
        }

        private void Fly(Flying s, float dt)
        {
            Row b = s.Of;
            s.Age += dt;
            s.Now = _clock;
            Vec3 was = s.At;
            int follow = b.Bits(0x9A, 0, 3);
            if (Waits(s))
            {
                if (Wait(s))
                {
                    Finish(s, false, Vec3.Zero);
                    return;
                }
            }
            else
            {
                Move(s, dt, follow);
            }
            float grow = b.F32(0x48), over = b.F32(0x4C);
            if (grow > 0f && over > 0f)
            {
                s.Radius = s.Attack == Threads ? ThreadsWide : b.F32(0x44) + (grow - b.F32(0x44)) * Math.Min(1f, s.Age / over);
            }
            // What is solid stops it, unless it goes through; what slides along the ground stops at walls alone.
            bool wall = false;
            Vec3 normal = Vec3.UnitY;
            if (!b.Bit(0x9B, 0) && s.At != was)
            {
                Vec3 up = follow == 4 ? Vec3.UnitY * 0.5f : Vec3.Zero;
                if (_stage.Wall(was + up, s.At + up, out Vec3 hit, out normal) && !(follow == 4 && normal.Y > 0.5f))
                {
                    wall = true;
                    s.At = hit - up + normal * 0.05f;  // (clear of it, or what comes of it there would start inside)
                }
            }
            s.MetAt = s.At;
            bool met = !Waits(s) && (!s.ThroughBodies || s.Attack > 0) && _stage.Strike(s, was, s.At);
            if (met && !s.ThroughBodies)
            {
                s.At = s.MetAt;
            }
            if (met && !b.Bit(0xC3, 1))
            {
                Hit(s, normal);
            }
            Quat stands = Stands(b, s.Turn, s.Turn);
            if (s.Look != null)
            {
                s.Look.At = s.At;
                s.Look.Turn = s.Spell == RockSling ? Toward(s.Look.Turn, stands * Vec3.UnitZ, 150f * dt) : stands;
            }
            int often = b.I32(0xAC);
            // (Not as its own time is up as well: Stars of Ruin's twelve, each let go by one that lives for twice the time between two, were twenty-four.)
            if (Has(often) && s.Age >= s.Next && s.Age < s.Life - 1e-4f && b.F32(0xB4) > 0f)
            {
                s.Next = Math.Max(s.Next, s.Age - dt) + Every(b);
                Child(often, s, s.At, Vec3.Zero, false);
            }
            if (wall || met && !s.ThroughBodies)
            {
                if (wall)
                {
                    Hit(s, normal);
                }
                Finish(s, true, wall ? normal : Vec3.Zero);
            }
            else if (s.Age >= s.Life || Turns.TryGetValue(s.Id, out float far) && s.Far >= far)
            {
                Finish(s, false, Vec3.Zero);
            }
        }

        private void Hit(Flying s, Vec3 normal)
        {
            Play(s.Of.I32(8), s.At, s.Of.U8(0xC0) == 2 ? Quat.Look(normal, s.Turn * Vec3.UnitZ) : s.Turn, s.Spell);
            if (s.Of.I32(0xE0) > 0)
            {
                _stage.Sound(s.Of.I32(0xE0), s.At);
            }
            if (s.Attack > 0 && s.Radius < 1f && !Has(s.Of.I32(0x68)))
            {
                _stage.Burst(s, 0f);
            }
        }

        private void Move(Flying s, float dt, int follow)
        {
            Row b = s.Of;
            bool near = b.F32(0x14) <= 0f && s.Id != VortexFire || s.Far < b.F32(0x14), blade = Blades.Contains(s.Id);  // (one without a reach is always within it)
            float gravity = blade || s.Mark != null && Eager.Contains(s.Id) ? 0f : b.F32(near ? 0x1C : 0x20), gains = blade ? 0f : b.F32(near ? 0x2C : 0x30);
            if (s.Age >= b.F32(0x3C))
            {
                Vec3 way = s.Goes == Vec3.Zero ? s.Turn * Vec3.UnitZ : s.Goes.NormalizeOrZero();
                s.Goes = way * Math.Max(0f, s.Goes.Length() + gains * dt);
            }
            if (follow == 5)
            {
                Vec3 home = Home - s.At;
                s.Goes = home.NormalizeOrZero() * s.Goes.Length();
                s.Turn = Level(Quat.Look(home, Vec3.UnitY), s.Way);
                s.Life = home.Length() < 1f ? 0f : s.Life;
            }
            Vec3? to = follow != 5 && s.Of.I16(0x82) > 0 && !Thrown(b) && (s.Far >= b.F32(0x40) || Eager.Contains(s.Id)) && !s.Astray ? Homes(s) : null;
            if (to is Vec3 aim)
            {
                aim += s.Aside + Vec3.UnitY * b.F32(0xA0);
                if (aim.Distance(s.At) > Math.Max(b.F32(0x24), 0.05f))
                {
                    Quat turned = Toward(s.Turn, aim - s.At, (Eager.Contains(s.Id) ? 220f : Flying.Pests.Contains(s.Attack) ? b.I16(0x82) * (1f + 2f * s.Age) : b.I16(0x82)) * dt);  // (threads turn ever harder: at one speed they went round whoever stood close)
                    if (b.I16(0xD4) == 0)  // (it only ever turns level)
                    {
                        Vec3 level = turned * Vec3.UnitZ, had = s.Turn * Vec3.UnitZ;
                        turned = Quat.Look(new Vec3(level.X, had.Y, level.Z), Vec3.UnitY);
                    }
                    s.Turn = turned;
                    s.Goes = s.Turn * new Vec3(0f, 0f, s.Goes.Length());
                }
            }
            // It falls, but all in all never slower or faster than the table allows: a pull of 999 with the speeds 0, 400 and
            // 400 is one that drops at 400.
            s.Goes -= Vec3.UnitY * (gravity * dt);
            if (gravity > 900f && b.F32(0x34) > 900f)
            {
                s.Goes = -Vec3.UnitY * s.Goes.Length();  // (dropped out of the sky, on what is right below)
            }
            float speed = s.Goes.Length(), within = blade ? speed : Math.Max(b.F32(0x38), b.F32(0x34) > 0f ? Math.Min(b.F32(0x34), speed) : speed);
            if (speed > 0f && within != speed)
            {
                s.Goes = s.Goes * (within / speed);
            }
            s.At += s.Goes * dt;
            s.Far += within * dt;
            if (follow == 4 && speed > 0f)  // (one that stands does so where it is: Meteorite of Astel's rifts beside the caster are in the air)
            {
                // (Surge, O Flame!'s goes on from the hand as it was aimed: along the ground, all but its first step came from the feet.)
                float ground = _stage.Ground(s.At + Vec3.UnitY * 1.5f) + 0.05f;
                s.At.Y = s.Id == SurgeOFlame ? Math.Max(s.At.Y, ground) : ground;
            }
            else if (gravity != 0f && speed > 0.5f && (s.Of.I16(0x82) <= 0 || Thrown(b)))
            {
                s.Turn = Quat.Look(s.Goes, Vec3.UnitY);
            }
        }

        /// <summary>
        /// Who it turns to: the one locked on when it was cast, and no one else once that one is gone; with no one locked on, one whose row says so finds
        /// someone ahead of the caster, and true seekers (stars, rancor) that find no one go back to the line they were cast along, however they set out.
        /// </summary>
        private Vec3? Homes(Flying s)
        {
            if (s.Mark == null && (s.Of.Bit(0x9C, 4) || s.Spell == WatchfulSpirit) && s.Age >= s.Looks)
            {
                s.Looks = s.Age + 0.1f;
                s.Mark = _stage.Nearest(s.At, s.Of.F32(0x104) > 0f ? s.Of.F32(0x104) : 25f, s.From, s.Way, s.Spell == WatchfulSpirit ? 90f : 30f) is Vec3 found ? _stage.Keep(found) : null;
            }
            return s.Mark != null ? s.Mark() : s.Of.I16(0x82) >= 100 && !Blades.Contains(s.Id) ? Along(s) : (Vec3?)null;
        }

        /// <summary>A little further on the line it was cast along.</summary>
        private static Vec3 Along(Flying s) => s.From + s.Way * (Math.Max(0f, (s.At - s.From).Dot(s.Way)) + 8f);

        /// <summary>In an arch over the caster (its shape by eye from the game: the outer ones as high as the shoulders, an arm away), each turned to what it would go for; true: now it goes, one after another (as the bullet that comes of it).</summary>
        private bool Wait(Flying s)
        {
            Row b = s.Of;
            Quat facing = _stage.Facing;
            float across = s.Count > 1 ? (s.Index / (s.Count - 1f) - 0.5f) * 2f : 0f, turn = across * 80f * (float)Math.PI / 180f, wide = 1.05f + b.F32(0xFC);
            Vec3 place = _stage.Feet + facing * new Vec3((float)Math.Sin(turn) * wide, 1.22f + b.F32(0xC8) + (float)Math.Cos(turn) * wide, 0.1f);
            s.At = s.Age < 0.05f ? place : s.At + (place - s.At) * 0.35f;
            // As the skill Glintblade Phalanx's: each looks out for itself, for who comes this near it before the caster. (The one that only shoots others sees none.)
            const float sees = 7f;
            Vec3? enemy = Has(b.I32(0xAC)) ? null : _stage.Nearest(s.At, sees, _stage.Feet, facing * Vec3.UnitZ, 90f);
            s.Turn = enemy is Vec3 e ? Quat.Look(e - s.At, Vec3.UnitY) : facing;
            if (enemy == null || s.Age <= 0.5f + 0.12f * s.Index)
            {
                return false;
            }
            s.Mark = _stage.Keep(enemy.Value);
            return true;
        }

        /// <summary>It ends: struck, or its time is up. What comes of it, if that is when it does.</summary>
        private void Finish(Flying s, bool struck, Vec3 normal)
        {
            s.Over = true;
            s.Struck |= struck;
            int when = s.Of.U8(0x99), next = s.Of.I32(0x68);
            // 0 always, 3 but by a body, 4 and 254 its time up, 5 and 255 struck, or on the ground as its time is up (so what runs along it ends
            // at a ledge); 1, 2 (water) and 6 (a spell taken in) don't come up.
            bool goes = when == 0 || when == 3 || (when == 4 || when == 254) && !struck
                || (when == 5 || when == 255) && (s.Struck || Math.Abs(s.At.Y - _stage.Ground(s.At + Vec3.UnitY)) <= s.Radius + 0.6f);
            if (goes && Has(next))
            {
                Child(next, s, s.At, normal, true);
            }
            if (s.Look != null)
            {
                s.Look.Update(0.001f);  // (up to where it ended)
                if (s.Of.I8(struck ? 0x9E : 0x9F) == 1)
                {
                    Playing.Remove(s.Look);
                }
                else
                {
                    s.Look.Stop();
                }
            }
        }

        /// <summary>Frozen Lightning Spear's ice goes on the way of its first leap, up at 50 degrees, dropping bolts as it goes: level from there it ran 21 m out, further than the game's.</summary>
        private static bool Climbs(int id) => id >= 10692103 && id <= 10692107;

        /// <summary>What comes of one: as it ends (last: on from it, perhaps as fast), or on its way. Normal: of what it struck, or none.</summary>
        private void Child(int id, Flying s, Vec3 at, Vec3 normal, bool last)
        {
            Row b = Spells.Bullets[id];
            // (Rises and falls don't add up. One that starts from the ground goes level; one that turned to someone goes on that way.)
            Quat way = b.Bit(0x9C, 6) ? _stage.Facing : s.Of.U8(0xC0) == 1 ? Stands(s.Of, s.Turn, s.Turn) : s.Of.U8(0xC0) == 2 && normal != Vec3.Zero ? Quat.Look(normal, s.Turn * Vec3.UnitZ)
                : s.Of.I16(0x82) > 0 || Climbs(id) ? s.Turn : s.Base;
            if (b.Bits(0x9A, 3, 3) == 2)
            {
                way = Level(way, s.Way);
            }
            Fire(id, at, Aimed(id, b, at, way, s.Mark?.Invoke() ?? (Further.Contains(id) ? s.Goal : Along(s))), s, last: last);
        }

        private static Quat Level(Quat way, Vec3 other)
        {
            Vec3 ahead = way * Vec3.UnitZ;
            ahead = new Vec3(ahead.X, 0f, ahead.Z);
            return Quat.Look(ahead.LengthSquared() > 0.01f ? ahead : new Vec3(other.X, 0f, other.Z), Vec3.UnitY);
        }
    }
}
