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
        /// <summary>What is aimed at (locked on, or in view), from here; null: nothing, so straight ahead.</summary>
        Vec3? Aim(Vec3 from);
        /// <summary>Who is locked on, their middle: what homing shots go after; null: no one.</summary>
        Vec3? Locked { get; }
        /// <summary>The nearest enemy's middle within this far, or null.</summary>
        Vec3? Nearest(Vec3 to, float range);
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
        /// <summary>Part of the spell went off: its price, or (more) the stronger one's.</summary>
        void Pay(bool more);
        void Sound(int id, Vec3 at);
        /// <summary>A jolt of the camera.</summary>
        void Shake(int id);
        /// <summary>A shot that stays where it is came to be, this wide: a blast, or a cloud. 0: a small shot struck, and nothing more comes of it.</summary>
        void Burst(Flying shot, float radius);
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
        /// <summary>Who it met and when (in its own time), for the host; shared by those of one volley if the game says so.</summary>
        public Dictionary<object, float> Met = new Dictionary<object, float>();

        internal float Life, Far, Next, Random;
        internal int Index, Count;
        internal Vec3 Aside;
        internal EffectPlayer Look;
        internal bool Over;

        /// <summary>The attack it strikes with (AtkParam_Pc), 0 none.</summary>
        public int Attack => Of.I32(0);
        /// <summary>Whom it is for: 1 enemies, 2 allies, 4 the caster, added up (its attack says; one without: enemies).</summary>
        public int For => Spells.Attacks.TryGetValue(Attack, out Row a) ? a.Bits(0x81, 0, 3) : 1;
        /// <summary>How long till it may strike the same one again (0: never).</summary>
        public float Again => Of.F32(0x58);
        public bool ThroughBodies => Of.Bit(0x98, 0);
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

        private readonly IStage _stage;
        private readonly Func<int, Fxr> _load;
        private readonly Random _random;
        private ActionId _act;
        private bool _casting;
        private float _frame;
        private Spell _spell;
        private CastInfo _cast;
        private uint _seed = 1;
        private Vec3 _feet;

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
                for (int i = 0; i < Shots.Count; i++)  // (they make others as they go)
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
                p.Sounds.ForEach(s => _stage.Sound(s.Key, s.Value));
                p.Sounds.Clear();
                if (p.Over)
                {
                    Playing.RemoveAt(i);
                }
            }
        }

        /// <summary>All gone at once.</summary>
        public void Clear()
        {
            Playing.Clear();
            Shots.Clear();
            _running.Clear();
            _casting = false;
        }

        // ---- the cast ----

        private void Cast(float dt, bool casting, ActionId act, float frame, int spell)
        {
            bool same = casting && _casting && act == _act && frame >= _frame;
            if (!same)
            {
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
                        Price(e);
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
        private void Price(CastEvent e)
        {
            (int _, int id, int pay) = _spell.Part(e.Params[8]);
            if (pay < 2 && id >= 0 && e.Params[9] != 0)  // (byte 9: this one takes it)
            {
                _stage.Pay(pay == 1);
            }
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
            // (One told to last no longer than a moment is not to be cut short by its event's end.)
            _running.Add(new Running
            {
                Event = e, Effect = effect, Dummy = dummy, Slot = slot, Follows = follows, Ends = e.To - e.From > 3f, Look = Play(effect, at, level ? _stage.Facing : turn, _spell.Id),
            });
        }

        private bool Where(int dummy, out Vec3 at, out Quat turn)
        {
            if (dummy >= 0 && _stage.Point(dummy, out at, out turn))
            {
                return true;
            }
            at = _stage.Feet;
            turn = _stage.Facing;
            return dummy <= 0 || dummy == 900;
        }

        /// <summary>Spells whose effects are dark by design. The others only glow.</summary>
        private static readonly HashSet<int> Darks = new HashSet<int> { 6210, 6230, 6240, 6250, 6260, 6270, 4650, 6530, 6500, 4610, 4620, 5000, 5001, 5020, 7530, 7210, 2007200, 6520, 4660, 4670, 4600 };

        /// <summary>Starts an effect of a spell's there; whoever asked moves and stops it. Null: there is none of that number.</summary>
        public EffectPlayer Play(int effect, Vec3 at, Quat turn, int spell = 0)
        {
            Fxr f = effect > 0 ? _load(effect) : null;
            if (f == null)
            {
                return null;
            }
            var p = new EffectPlayer(f, _load, _seed++ * 7919u + (uint)effect) { At = at, Turn = turn, Dark = Darks.Contains(spell) ? 1f : 0f };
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
                    Price(r.Event);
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
                    Fire(id, at, pointed ? turn : Aimed(b, at), null);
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

        private static void End(Running r)
        {
            if (r.Ends)
            {
                r.Look?.Stop();
            }
        }

        // ---- the bullets ----

        private float Roll(float most) => ((float)_random.NextDouble() - 0.5f) * most;

        /// <summary>The way a shot starts: ahead of the caster, or at what is aimed at as far aside as its table allows.</summary>
        private Quat Aimed(Row b, Vec3 at)
        {
            Quat ahead = _stage.Facing;
            float most = b.U8(0x91);
            return most > 0f && _stage.Aim(at) is Vec3 to ? Toward(ahead, to + Vec3.UnitY * b.F32(0xA0) - at, most) : ahead;
        }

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
        public void Fire(int id, Vec3 at, Quat way, Flying parent = null)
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
            var met = b.Bit(0x9B, 2) ? new Dictionary<object, float>() : null;
            for (int i = 0; i < count; i++)
            {
                Vec3 place = at;
                switch (b.Bits(0x9A, 3, 3))
                {
                    case 1:
                        // Somewhere round it.
                        double round = _random.NextDouble() * 2.0 * Math.PI, far = Math.Sqrt(_random.NextDouble()) * b.F32(0xC4);
                        place += new Vec3((float)(Math.Cos(round) * far), 0f, (float)(Math.Sin(round) * far));
                        place.Y = Math.Max(place.Y, _stage.Ground(place + Vec3.UnitY * 3f));
                        break;
                    case 2:
                        // A little higher, to come down on what is there (how high is a guess).
                        place.Y = Math.Max(place.Y, _stage.Ground(place + Vec3.UnitY * 2f) + 0.5f);
                        break;
                    case 3:
                    case 4:
                        place = _stage.Nearest(at, Math.Max(b.F32(0x14), 10f)) is Vec3 near ? new Vec3(near.X, _stage.Ground(near), near.Z) : at;
                        break;
                    case 6:
                        // Over and behind what is aimed at (how far is a guess).
                        Vec3 toward = _stage.Facing * Vec3.UnitZ, aim = _stage.Aim(at) ?? at + toward * Math.Min(b.F32(0x14), 10f);
                        place = aim.Distance(at) <= b.F32(0x14) + 2f ? aim : at + (aim - at).NormalizeOrZero() * b.F32(0x14);
                        break;
                }
                var angles = Quat.Euler(-(b.I8(0x90) + i * b.I16(0x88) + Roll(b.F32(0xA8))), b.I16(0x84) + i * b.I16(0x86) + Roll(b.F32(0xA4)), 0f);
                float life = b.F32(0x10) + Roll(2f * b.F32(0xD0)), wide = b.F32(0x54);
                var s = new Flying
                {
                    Id = id, Of = b, By = parent != null ? parent.By : By, Spell = parent?.Spell ?? _spell?.Id ?? 0, At = place, Turn = way * angles, Index = i, Count = count, Life = b.F32(0x10) < 0f ? 60f : Math.Max(life, 0.01f),
                    Radius = b.F32(0x44), Next = b.F32(0xBC), Aside = new Vec3(Roll(2f * wide), Roll(2f * wide), Roll(2f * wide)), Random = (float)_random.NextDouble(),
                };
                // (As fast as the one before went, if that says so.)
                s.Goes = s.Turn * new Vec3(0f, 0f, parent != null && parent.Of.Bit(0xC3, 0) ? parent.Goes.Length() : b.F32(0x28));
                s.Met = met ?? s.Met;
                Quat stands = Stands(b, s.Turn, way);
                if (parent?.Look != null && b.Bit(0x9C, 7))
                {
                    s.Look = parent.Look;
                    parent.Look = null;
                }
                else
                {
                    s.Look = Play(b.I32(4), place, stands, s.Spell);
                }
                foreach (int sound in new[] { b.I32(0xD8), b.I32(0xDC) })
                {
                    if (sound > 0)
                    {
                        _stage.Sound(sound, place);
                    }
                }
                Shots.Add(s);
                float reach = Math.Max(s.Radius, b.F32(0x4C) > 0f ? b.F32(0x48) : 0f);
                if (reach >= 1f && s.Attack > 0 && s.Goes == Vec3.Zero)
                {
                    _stage.Burst(s, reach);
                }
            }
        }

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

        /// <summary>One that waits about its caster (Glintblade Phalanx's blades) for an enemy to come near.</summary>
        private static bool Waits(Flying s) => s.Of.I32(0x64) > 0;

        private void Fly(Flying s, float dt)
        {
            Row b = s.Of;
            s.Age += dt;
            Vec3 was = s.At;
            int follow = b.Bits(0x9A, 0, 3);
            if (Waits(s))
            {
                if (Wait(s))
                {
                    Finish(s, false, Vec3.UnitY);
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
                s.Radius = b.F32(0x44) + (grow - b.F32(0x44)) * Math.Min(1f, s.Age / over);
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
            bool met = !Waits(s) && (!s.ThroughBodies || s.Attack > 0) && _stage.Strike(s, was, s.At);
            if (met && !b.Bit(0xC3, 1))
            {
                Hit(s, normal);
            }
            Quat stands = Stands(b, s.Turn, s.Turn);
            if (s.Look != null)
            {
                s.Look.At = s.At;
                s.Look.Turn = stands;
            }
            int often = b.I32(0xAC);
            if (Has(often) && s.Age >= s.Next && b.F32(0xB4) > 0f)
            {
                s.Next = Math.Max(s.Next, s.Age - dt) + Math.Max(0.02f, b.F32(0xB0) + (b.F32(0xB4) - b.F32(0xB0)) * (float)_random.NextDouble());
                Child(often, s, s.At, Vec3.UnitY);
            }
            if (wall || met && !s.ThroughBodies)
            {
                if (wall)
                {
                    Hit(s, normal);
                }
                Finish(s, true, normal);
            }
            else if (s.Age >= s.Life)
            {
                Finish(s, false, Vec3.UnitY);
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
            bool near = s.Far < b.F32(0x14);
            float gravity = b.F32(near ? 0x1C : 0x20), gains = b.F32(near ? 0x2C : 0x30);
            if (s.Age >= b.F32(0x3C))
            {
                Vec3 way = s.Goes == Vec3.Zero ? s.Turn * Vec3.UnitZ : s.Goes.NormalizeOrZero();
                s.Goes = way * Math.Max(0f, s.Goes.Length() + gains * dt);
            }
            Vec3? to = follow == 5 && !near ? _stage.Feet + Vec3.UnitY : s.Of.I16(0x82) > 0 && s.Far >= b.F32(0x40) ? Homes(s) : null;
            if (to is Vec3 aim)
            {
                aim += s.Aside + Vec3.UnitY * b.F32(0xA0);
                if (aim.Distance(s.At) > Math.Max(b.F32(0x24), 0.05f) || follow == 5)
                {
                    Quat turned = Toward(s.Turn, aim - s.At, (follow == 5 ? 720f : b.I16(0x82)) * dt);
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
            float speed = s.Goes.Length(), within = Math.Max(b.F32(0x38), b.F32(0x34) > 0f ? Math.Min(b.F32(0x34), speed) : speed);
            if (speed > 0f && within != speed)
            {
                s.Goes = s.Goes * (within / speed);
            }
            s.At += s.Goes * dt;
            s.Far += within * dt;
            if (follow == 4)
            {
                s.At.Y = _stage.Ground(s.At + Vec3.UnitY * 1.5f) + 0.05f;
            }
            else if (gravity != 0f && speed > 0.5f && s.Of.I16(0x82) <= 0)
            {
                s.Turn = Quat.Look(s.Goes, Vec3.UnitY);
            }
        }

        /// <summary>
        /// Who it turns to: the one locked on, else for true seekers (stars, rancor, flies) the nearest. The other shots' turn of up to
        /// 90 degrees a second to whoever is near only bent aimed ones off their way.
        /// </summary>
        private Vec3? Homes(Flying s) => _stage.Locked ?? (s.Of.Bit(0x9C, 4) && s.Of.I16(0x82) >= 100 ? _stage.Nearest(s.At, s.Of.F32(0x104) > 0f ? s.Of.F32(0x104) : 25f) : null);

        /// <summary>In an arc over the caster's shoulders (its shape a guess), each turned to what it would go for; true: now it goes, one after another (as the bullet that comes of it).</summary>
        private bool Wait(Flying s)
        {
            Row b = s.Of;
            Quat facing = _stage.Facing;
            float across = s.Count > 1 ? (s.Index / (s.Count - 1f) - 0.5f) * 2f : 0f, turn = across * 75f * (float)Math.PI / 180f, wide = 0.9f + b.F32(0xFC);
            Vec3 place = _stage.Feet + facing * new Vec3((float)Math.Sin(turn) * wide, 1.35f + b.F32(0xC8) + (float)Math.Cos(turn) * wide, -0.35f);
            s.At = s.Age < 0.05f ? place : s.At + (place - s.At) * 0.35f;
            // How far its think (NpcThinkParam) sees: 13 m; the one that only shoots others sees none.
            const float sees = 13f;
            Vec3? enemy = Has(b.I32(0xAC)) ? null : _stage.Nearest(_stage.Feet, sees);
            s.Turn = enemy is Vec3 e ? Quat.Look(e - s.At, Vec3.UnitY) : facing;
            return enemy != null && s.Age > 0.8f + 0.12f * s.Index;
        }

        /// <summary>It ends: struck, or its time is up. What comes of it, if that is when it does.</summary>
        private void Finish(Flying s, bool struck, Vec3 normal)
        {
            s.Over = true;
            int when = s.Of.U8(0x99), next = s.Of.I32(0x68);
            // 0 always, 3 but by a body, 4 and 254 its time up, 5 and 255 struck; 1, 2 (water) and 6 (a spell taken in) don't come up.
            bool goes = when == 0 || when == 3 || (when == 4 || when == 254) && !struck || (when == 5 || when == 255) && struck;
            if (goes && Has(next))
            {
                Child(next, s, s.At, normal);
            }
            if (s.Look != null)
            {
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

        private void Child(int id, Flying s, Vec3 at, Vec3 normal)
        {
            Row b = Spells.Bullets[id];
            Quat way = b.Bit(0x9C, 6) ? _stage.Facing : s.Of.U8(0xC0) == 1 ? Stands(s.Of, s.Turn, s.Turn) : s.Of.U8(0xC0) == 2 ? Quat.Look(normal, s.Turn * Vec3.UnitZ) : s.Turn;
            if (b.U8(0x91) > 0 && _stage.Aim(at) is Vec3 to)
            {
                way = Toward(way, to + Vec3.UnitY * b.F32(0xA0) - at, b.U8(0x91));
            }
            Fire(id, at, way, s);
        }
    }
}
