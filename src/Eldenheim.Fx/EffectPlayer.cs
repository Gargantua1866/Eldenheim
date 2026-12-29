using System;
using System.Collections.Generic;
using System.Linq;
using Eldenheim.Sim;

namespace Eldenheim.Fx
{
    /// <summary>
    /// Plays one effect: its nodes start, move, emit particles and end as Elden Ring's do. Draw (Drawn.cs) then says
    /// what is to be seen from a camera. The actions' meanings are the fxr library's reference's (EvenTorset/fxr,
    /// Unlicense); where that leaves something open, a comment says "a guess".
    /// </summary>
    public sealed partial class EffectPlayer
    {
        /// <summary>Effects run at 30 steps a second: an interval of 0 emits this often (0.1 s nodes with 3 emissions).</summary>
        private const float Tick = 1f / 30f;

        /// <summary>Where the effect is: its owner moves it.</summary>
        public Vec3 At;
        public Quat Turn = Quat.Identity;
        /// <summary>How much of what is dark in it is to be seen (Drawn.Dark).</summary>
        public float Dark;
        /// <summary>Above 0 its gold is blue, and so many times as bright.</summary>
        public float Blue;
        /// <summary>A blue one's: how much thicker its trails and sparks are.</summary>
        public float Thick = 1f;
        /// <summary>Sounds started, until the caller clears them: the sound's id and where.</summary>
        public readonly List<KeyValuePair<int, Vec3>> Sounds = new List<KeyValuePair<int, Vec3>>();

        private readonly Fxr _effect;
        private readonly Func<int, Fxr> _load;
        private readonly Live _root;
        private readonly Func<int, float> _external;
        private float _time, _ending, _since;
        private int _state;
        private uint _random;
        private bool _begun;
        /// <summary>An effect with more particles than this emits ever fewer of the smallest kinds (Light of Miquella had five thousand).</summary>
        private const int Crowd = 2000;
        private int _alive, _counted;
        /// <summary>What is left of it once ended, 1 to 0: some effects play on and fade, some are gone at once.</summary>
        private float _left = 1f;

        /// <param name="load">Gives the effects this one plays by id; null for one that isn't there.</param>
        public EffectPlayer(Fxr effect, Func<int, Fxr> load, uint seed)
        {
            _effect = effect;
            _load = load;
            _random = seed * 0x9E3779B1u | 1u;
            _external = id => id == 0 ? _ending : 0f;
            _root = new Live { Of = effect.Root, Id = NextId() };
            _move = MoveDue;
        }

        /// <summary>All an effect can show, with the effects it plays.</summary>
        public static IEnumerable<Drawing> Shows(Fxr effect, Func<int, Fxr> load)
        {
            var seen = new HashSet<Fxr>();
            var left = new Stack<Fxr.Node>();
            void Take(Fxr f)
            {
                if (f != null && seen.Add(f))
                {
                    left.Push(f.Root);
                }
            }
            Take(effect);
            while (left.Count > 0)
            {
                Fxr.Node n = left.Pop();
                foreach (Fxr.Action[] config in n.Type == Fxr.Node.Basic ? n.Configs : new Fxr.Action[0][])
                {
                    Drawing look = config.Length > Appearance ? Drawing.Of(config[Appearance]) : null;
                    foreach (Drawing d in look?.Layers ?? new[] { look })
                    {
                        if (d != null && d.Kind != Kind.None && d.Kind != Kind.Light)
                        {
                            yield return d;
                        }
                    }
                }
                if (n.Type == Fxr.Node.Proxy)
                {
                    Take(load(Array.Find(n.Actions, x => x.Type == 132)?.A[0] ?? 0));
                }
                Array.ForEach(n.Nodes, left.Push);
            }
        }

        /// <summary>Ends the effect: it emits no more, and what it has emitted lives its time out.</summary>
        public void Stop() => _ending = 1f;
        /// <summary>Ends it with all it has emitted, at once.</summary>
        public void Cut() => (_ending, _left) = (1f, 0f);
        /// <summary>Stopped, or on its way out by itself.</summary>
        public bool Ends => _ending > 0f || _state < 0 || Over;
        /// <summary>Makes no sound of its own: it goes on from another of the same, whose Heir it is.</summary>
        public bool Silent;
        public EffectPlayer Heir;
        /// <summary>The one that has taken its place, or its place's, or itself.</summary>
        public EffectPlayer Last => Heir == null ? this : Heir.Last;

        private readonly Dictionary<int, Live> _sings = new Dictionary<int, Live>();

        /// <summary>
        /// Where the part of it is that this sound is of, or of what has taken its place; null: that part is over. (The game stops a sound with its part: kept till the
        /// last spark was gone, the Two Fingers' chimes rang on for eight seconds.)
        /// </summary>
        public Vec3? Sings(int sound)
        {
            EffectPlayer p = Last;
            return p.Ends || p._begun && !(p._sings.TryGetValue(sound, out Live n) && !n.Ended) ? (Vec3?)null : p._sings.TryGetValue(sound, out Live on) ? on.At : p.At;
        }

        /// <summary>Nothing is left to see, nor to come.</summary>
        public bool Over => _begun && (_left <= 0f || Idle(_root));

        public void Update(float dt)
        {
            Fxr.Action top = Array.Find(_effect.Root.Actions, a => a.Type == 10500);
            if (!_begun)
            {
                _begun = true;
                Advance(0f);
                for (int i = top == null || top.A.Length < 8 ? 0 : top.A[7]; i > 0; i--)  // (starts as if it had already played this long)
                {
                    Advance(Tick);
                }
            }
            dt *= top == null || top.P.Length == 0 ? 1f : top.P[0].At(_time, _root.Id, _external);
            (Vec3 to, Quat turned) = (At, Turn);
            Quat by = turned * _wasTurn.Inverse();
            float bent = 2f * (float)Math.Acos(Math.Min(1f, Math.Abs(by.W))) * 180f / (float)Math.PI;
            bool swings = _moved && bent > Bend;
            int steps = Math.Max((int)Math.Ceiling(dt / Tick - 0.001f), swings && dt > 0f ? (int)(bent / Bend) + 1 : 0);
            for (int i = 1; i <= steps; i++)
            {
                if (swings)
                {
                    (At, Turn) = Swung(_wasAt, _wasTurn, to, by, bent, i / (float)steps);
                }
                Advance(dt / steps);
            }
            (At, Turn, _wasAt, _wasTurn, _moved) = (to, turned, to, turned, true);
        }

        /// <summary>Turned further than this (degrees) from one picture to the next, a sword's point and what it leaves behind go round with it, not straight on: a swing of four pictures had three corners.</summary>
        private const float Bend = 12f;
        private Vec3 _wasAt;
        private Quat _wasTurn = Quat.Identity;
        private bool _moved;

        /// <summary>Where a stiff thing is part of the way from one place to another that it turned `by` between: round the point that stays where it is, and along its axis.</summary>
        public static (Vec3 At, Quat Turn) Swung(Vec3 from, Quat was, Vec3 to, Quat by, float degrees, float part)
        {
            Vec3 axis = new Vec3(by.X, by.Y, by.Z).NormalizeOrZero() * (by.W < 0f ? -1f : 1f), way = to - from, along = axis * way.Dot(axis), across = way - along;
            Vec3 still = from + across * 0.5f + Quat.Axis(axis, 90f) * across * (0.5f / (float)Math.Tan(degrees * Math.PI / 360f));
            Quat turn = Quat.Axis(axis, degrees * part);
            return (still + turn * (from - still) + along * part, turn * was);
        }

        private void Advance(float dt)
        {
            (_alive, _counted) = (_counted, 0);
            _time += dt;
            foreach (Fxr.Condition c in _state < 0 || _state >= _effect.States.Length ? new Fxr.Condition[0] : _effect.States[_state].Conditions)
            {
                // (By the time in this state: a glintstone sword breaks up in its second, 0.2 s long, however long it was held.)
                if (c.True(_time - _since, _external))
                {
                    if (c.Target != _state)
                    {
                        (_state, _since) = (c.Target, _time);
                        if (_state >= 0)
                        {
                            Restate(_root, null);
                        }
                    }
                    break;
                }
            }
            if (_state < 0)
            {
                Fxr.Action how = Array.Find(_effect.Root.Actions, a => a.Type == 701 || a.Type == 702);
                if (how == null)
                {
                    End(_root);
                }
                else
                {
                    _left -= how.Type == 702 ? 1f : dt / Math.Max(how.P[0].At(0f, _root.Id), 0.001f);
                }
            }
            _due.Clear();
            Step(_root, dt, At, Turn);
            Threads.Each(_due.Count, _move);
            foreach (Due d in _due)
            {
                if (d.From == 0)
                {
                    d.Node.Particles.RemoveAll(Gone);
                }
            }
        }

        /// <summary>Some of a node's particles, to be moved on any thread once all nodes are where they are to be.</summary>
        private struct Due
        {
            public Live Node;
            public int From, To;
            public float Dt;
            public Vec3 WasAt;
            public Quat WasTurn;
        }

        private readonly List<Due> _due = new List<Due>();
        private readonly Action<int> _move;
        private static readonly Predicate<Particle> Gone = p => p.Gone;

        private void MoveDue(int k)
        {
            Due d = _due[k];
            for (int i = d.From; i < d.To; i++)
            {
                Particle p = d.Node.Particles[i];
                p.Gone = !Step(d.Node, p, d.Dt, d.WasAt, d.WasTurn);
            }
        }

        /// <summary>One node of the effect, running.</summary>
        internal sealed class Live
        {
            public Fxr.Node Of;
            public uint Id;
            public Fxr.Action[] Config;  // of the effect's current state; null: none, so the node does nothing
            public bool Begun, On, Ended;
            public float Wait, Age, Life;
            /// <summary>Where it is in the parent (or the effect, or the world: its attachment says).</summary>
            public Vec3 EmitAt, BaseAt, Offset, Moved, Speed, Spun;
            public Quat EmitTurn = Quat.Identity, BaseTurn = Quat.Identity, LocalTurn = Quat.Identity;
            /// <summary>Its way in itself, once random turns have changed it; and the way it goes, if it is to face it.</summary>
            public Quat Heading = Quat.Identity;
            public Quat? Facing;
            public float NextTurn, Rise;
            /// <summary>How far it has risen in the world by itself.</summary>
            public Vec3 Risen;
            /// <summary>Where its parent was, to follow it in part.</summary>
            public Vec3 ParentAt;
            public Quat ParentTurn = Quat.Identity;
            /// <summary>Where it is in the world.</summary>
            public Vec3 At;
            public Quat Turn = Quat.Identity;
            public float Next;
            public int Emissions;
            public Vec3 LastEmit;
            public List<Live> Nodes = new List<Live>();
            public List<Particle> Particles = new List<Particle>();

            /// <summary>What it has emitted so far, by itself, to live its time out as it was.</summary>
            public Live Leave()
            {
                var old = (Live)MemberwiseClone();
                old.Nodes = new List<Live>();
                Particles = new List<Particle>();
                return old;
            }

            /// <summary>A setting of the config's: by its place among the actions, null where there is none.</summary>
            public Fxr.Action this[int slot] => Config != null && slot < Config.Length && Config[slot].Type != 0 ? Config[slot] : null;
        }

        // The places of a config's actions. Emitter nodes (2202) have the first seven, then what they emit.
        private const int Attributes = 0, Transform = 1, Movement = 2, Sound = 3, Emitter = 4, Shape = 5, Spread = 6,
            Modifier = 7, OfParticles = 8, Appearance = 9, ParticleMovement = 10;

        internal sealed class Particle
        {
            public uint Id;
            public float Age, Life, Fading = -1f;
            /// <summary>In the node, if attached to it; in the world otherwise.</summary>
            public Vec3 At, Way;
            public Quat Turn;
            public float Speed, NextTurn, Faller;
            public Vec3 Angles;
            public Vec3 Scale;
            public Vec4 EmitColor;
            public float EmitWidth, EmitLength;
            public Quat NodeTurn;
            public float[] Scroll;
            public List<TrailPoint> Trail, Smoothed;
            public List<Grain> Grains;
            public int Emissions;
            public uint Random;
            public bool Gone;
        }

        /// <summary>Emitters are done and particles gone, here and below.</summary>
        private static bool Idle(Live n)
        {
            if (n.Particles.Count > 0 || !n.Ended && (!n.On ? n.Config != null || !n.Begun : n[Emitter] != null && !Spent(n)))
            {
                return false;
            }
            return n.Nodes.TrueForAll(Idle);
        }

        /// <summary>Its emitter will emit no more.</summary>
        private static bool Spent(Live n)
        {
            Fxr.Action a = n[Emitter];
            int total = a.Type == 399 ? 1 : (int)a.P[a.Type == 300 ? 2 : 1].At(n.Age, n.Id);
            return total >= 0 && n.Emissions >= total || n.Of.Type == Fxr.Node.Basic && n[Appearance] == null;
        }

        private static void End(Live n)
        {
            if (n.Ended)
            {
                return;
            }
            n.Ended = true;
            // What would last for ever goes with its node; the rest lives its time out.
            n.Particles.ForEach(p => p.Life = p.Life < 0f ? p.Age : p.Life);
            n.Nodes.ForEach(End);
        }

        /// <summary>The effect's state has changed: nodes with another config in it start anew by that, where they are; those with none end.</summary>
        private void Restate(Live n, Live parent)
        {
            Fxr.Action[] now = n.Of.Configs.Length > 0 ? n.Of.Config(_state) : null;
            if (n.Begun && !n.Ended && now != n.Config)
            {
                if (now == null)
                {
                    End(n);
                    return;
                }
                if (n.Particles.Count > 0 && parent != null)
                {
                    Live old = n.Leave();
                    parent.Nodes.Add(old);
                    End(old);
                }
                n.Begun = n.On = false;
                n.Age = n.Next = 0f;
                n.Emissions = 0;
            }
            foreach (Live child in n.Nodes.ToArray())
            {
                Restate(child, n);
            }
        }

        private void Step(Live n, float dt, Vec3 parentAt, Quat parentTurn)
        {
            if (!n.Begun)
            {
                Begin(n);
            }
            if (!n.On)
            {
                n.Wait -= dt;
                if (n.Ended)
                {
                    // (What was emitted in the state before lives on below one that ended before it was on again.)
                    n.Nodes.ForEach(c => Step(c, dt, n.At, n.Turn));
                }
                if (n.Ended || n.Config == null && n.Of.Configs.Length > 0 || n.Wait > 0f)
                {
                    return;
                }
                TurnOn(n, parentAt, parentTurn);
                dt = Math.Min(dt, -n.Wait);
            }
            n.Age += dt;
            Vec3 wasAt = n.At;
            Quat wasTurn = n.Turn;
            Move(n, dt, parentAt, parentTurn);
            if (!n.Ended && n.Life >= 0f && n.Age >= n.Life)
            {
                End(n);
            }
            _counted += n.Particles.Count;
            const int many = 128;
            for (int from = 0, all = n.Particles.Count, to; from < all; from = to)
            {
                to = Math.Min(all, from + many);
                _due.Add(new Due { Node = n, From = from, To = to, Dt = dt, WasAt = wasAt, WasTurn = wasTurn });
                if (n[Appearance]?.Type == 10000)
                {
                    MoveDue(_due.Count - 1);  // (a cloud emits as it moves, with the effect's own random numbers)
                    _due[_due.Count - 1] = new Due { Node = n };
                }
            }
            if (!n.Ended && n[Emitter] != null && (n.Of.Type == Fxr.Node.Emitter || n[Appearance] != null))
            {
                Emit(n, dt);
            }
            for (int i = n.Nodes.Count - 1; i >= 0; i--)
            {
                Step(n.Nodes[i], dt, n.At, n.Turn);
                if (n.Of.Type == Fxr.Node.Emitter && Idle(n.Nodes[i]))
                {
                    n.Nodes.RemoveAt(i);
                }
            }
        }

        private void Begin(Live n)
        {
            n.Begun = true;
            n.Config = n.Of.Configs.Length > 0 ? n.Of.Config(Math.Max(_state, 0)) : null;
            n.Life = n[Attributes] == null ? -1f : n[Attributes].P[0].At(0f, n.Id, _external);
            n.Wait = n[Attributes]?.Type == 128 ? Fxr.Action.Float(n[Attributes].A, 0) : 0f;
        }

        private void TurnOn(Live n, Vec3 parentAt, Quat parentTurn)
        {
            n.On = true;
            Fxr.Action a = n[Transform];
            if (a != null && (a.Type == 35 || a.Type == 36))
            {
                float Get(int i) => Fxr.Action.Float(a.A, i) + (a.Type == 36 ? Fxr.Action.Float(a.A, i + 6) * (2f * Random() - 1f) : 0f);
                n.Offset = new Vec3(-Get(0), Get(1), Get(2));
                // (36's pitch goes the other way: the four lightning strikes' bolts, 15 m off at -90, come from the sky and not from under the ground,
                // and the heals' strands rise. 35's is sure as well: the light and the splinters of the glintstone swords are where the blade is.)
                n.LocalTurn = Turned(a.Type == 36 ? -Get(3) : Get(3), Get(4), Get(5));
            }
            n.BaseAt = parentAt + parentTurn * n.EmitAt;
            n.BaseTurn = parentTurn * n.EmitTurn;
            (n.ParentAt, n.ParentTurn) = (parentAt, parentTurn);
            if (n[Movement]?.Type == 1 || n[Movement]?.Type == 83 || n[Movement]?.Type == 106)
            {
                n.Speed.Z = n[Movement].P[0].At(0f, n.Id, _external);
            }
            Move(n, 0f, parentAt, parentTurn);
            n.LastEmit = n.At;
            if (n[Sound]?.Type == 75)
            {
                Sounds.Add(new KeyValuePair<int, Vec3>(n[Sound].A[0], n.At));
                _sings[n[Sound].A[0]] = n;
            }
            if (n.Of.Type == Fxr.Node.Emitter || n.Nodes.Count > 0)  // (on again, in another state)
            {
                return;
            }
            Fxr.Node[] nodes = n.Of.Nodes;
            if (n.Of.Type == Fxr.Node.Proxy)
            {
                nodes = _load(Array.Find(n.Of.Actions, x => x.Type == 132)?.A[0] ?? 0)?.Root.Nodes ?? nodes;
            }
            for (int i = 0; i < nodes.Length; i++)
            {
                // shortcut: always the nearest of the levels of detail (it is good up to 133's second number, in metres);
                // choose by distance if many effects at once cost too much
                if (n.Of.Type != Fxr.Node.Distance || i == 0)
                {
                    n.Nodes.Add(new Live { Of = nodes[i], Id = NextId() });
                }
            }
        }

        private void Move(Live n, float dt, Vec3 parentAt, Quat parentTurn)
        {
            Fxr.Action a = n[Movement];
            float P(int i) => a.P[i].At(n.Age, n.Id, _external);
            void Spin(int i) => n.Spun += new Vec3(P(i) * P(i + 1), P(i + 2) * P(i + 3), P(i + 4) * P(i + 5)) * dt;
            Vec3 moved = n.Moved, rose = n.Risen;
            int kind = a?.Type ?? 0;
            // 1, 83 and 106 speed up from a first speed; 120 to 123 have one that changes with time (a guess: the reference has it constant).
            bool gains = kind == 1 || kind == 83 || kind == 106, given = kind >= 120 && kind <= 123;
            if (gains || given)
            {
                int turns = kind == 83 || kind == 106 ? 4 : kind == 121 || kind == 122 ? 3 : -1;
                n.Speed.Z = gains ? n.Speed.Z + P(1) * P(2) * dt : P(0) * P(1);
                float up = P(gains ? 3 : 2) * dt;
                if (kind == 106 || kind == 122)  // (these two rise in the world, the others in themselves)
                {
                    n.Rise += up;
                    n.Risen += Vec3.UnitY * (n.Rise * dt);
                }
                else
                {
                    n.Speed.Y += up;
                }
                n.NextTurn -= dt;
                if (turns >= 0 && a.A.Length > 2 && a.A[2] > 0 && n.NextTurn <= 0f && P(turns) != 0f)
                {
                    n.NextTurn += a.A[2] * 0.02f;
                    n.Heading *= Aside(P(turns) * Random());
                }
                n.Moved += n.LocalTurn * (n.Heading * n.Speed) * dt;
                if (kind == 123)
                {
                    Spin(3);
                }
            }
            else if (kind == 15)
            {
                Vec4 to = a.P[0].At4(n.Age, n.Id, _external);
                n.Moved = n.LocalTurn * new Vec3(-to.X, to.Y, to.Z);
            }
            else if (kind == 34)
            {
                Spin(0);
            }
            switch (n[Attributes]?.Type == 128 ? n[Attributes].A[2] : 1)
            {
                case 1:
                    n.BaseAt = parentAt + parentTurn * n.EmitAt;
                    n.BaseTurn = parentTurn * n.EmitTurn;
                    break;
                case 2:
                    n.BaseAt = At;
                    n.BaseTurn = Turn;
                    break;
                case 3:
                    n.BaseAt = parentAt + parentTurn * n.EmitAt;
                    n.BaseTurn = _effect.Id == FireRain ? parentTurn * n.EmitTurn : Quat.Identity;
                    break;
                case 4:
                    n.BaseAt = At;
                    n.BaseTurn = Quat.Identity;
                    break;
                default:
                    float follow = kind == 106 ? P(5) : kind == 122 ? P(4) : 0f;
                    if (follow != 0f)
                    {
                        // (1: not in its parent's turns. All the trails of swings have 0, and go along with the blade; taken the other way they hung in the air beside it.)
                        bool turned = a.A.Length < 4 || a.A[3] == 0;
                        Quat by = turned ? parentTurn * n.ParentTurn.Inverse() : Quat.Identity;
                        Vec3 way = n.BaseTurn * (n.Offset + n.Moved) + n.Risen, now = n.BaseAt + way;
                        n.BaseTurn = Quat.Lerp(Quat.Identity, by, follow) * n.BaseTurn;
                        n.BaseAt = now + (parentAt + by * (now - n.ParentAt) - now) * follow - (n.BaseTurn * (n.Offset + n.Moved) + n.Risen);
                    }
                    break;
            }
            (n.ParentAt, n.ParentTurn) = (parentAt, parentTurn);
            n.At = n.BaseAt + n.BaseTurn * (n.Offset + n.Moved) + n.Risen;
            n.Turn = n.BaseTurn * n.LocalTurn * Turned(n.Spun.X, n.Spun.Y, n.Spun.Z);
            int faces = gains || kind == 15 || kind == 121 || kind == 122 ? 0 : kind == 120 ? 1 : 2;
            if (kind != 34 && a != null && a.A.Length > faces && a.A[faces] == 1)
            {
                Vec3 path = n.BaseTurn * (n.Moved - moved) + n.Risen - rose;
                n.Facing = path.LengthSquared() > 1e-10f ? Quat.Look(path, Vec3.UnitY) : n.Facing;
                n.Turn = n.Facing ?? n.Turn;
            }
        }

        /// <summary>
        /// An effect's angles as a turn of ours. Its X is the other way from ours, as the whole game's is (Caster.Ours), and it turns the other way round
        /// about every axis, so of the three only the pitch changes sign. (What bursts out of the ground went into it, and Catch Flame's tongues went down;
        /// Adula's Moonblade's waves lean as its swings do. With X left as it was the yaw had to change too, for Catch Flame's tongues to go apart, and that
        /// held every lightning spear and glaive the wrong way round.)
        /// </summary>
        private static Quat Turned(float x, float y, float z) => Quat.Euler(-x, y, z);

        /// <summary>A turn by this much from Z, to a random side.</summary>
        private Quat Aside(float degrees) => Aside(degrees, ref _random);

        private static Quat Aside(float degrees, ref uint random)
        {
            float a = 2f * (float)Math.PI * Random(ref random);
            return Quat.Axis(new Vec3((float)Math.Cos(a), (float)Math.Sin(a), 0f), degrees);
        }

        private void Emit(Live n, float dt)
        {
            Fxr.Action a = n[Emitter];
            float P(int i) => a.P[i].At(n.Age, n.Id, _external);
            int alive = n.Of.Type == Fxr.Node.Emitter ? n.Nodes.Count / Math.Max(1, n[Modifier]?.Type == 201 ? 1 : n.Of.Nodes.Length) : n.Particles.Count;
            if (a.Type == 399)
            {
                if (n.Emissions == 0)
                {
                    n.Emissions = 1;
                    One(n, n.At, 0f);
                }
                return;
            }
            bool far = a.Type == 301;  // (300 emits by time, 301 by the distance moved)
            int total = (int)P(far ? 1 : 2), most = (int)P(far ? 2 : 3);
            float each = Math.Max(P(0), far ? 0.001f : Tick);
            Vec3 from = n.LastEmit, path = n.At - from;
            float length = path.Length(), done = 0f;
            n.Next -= far ? 0f : dt;
            while (far ? length - done >= each : n.Next <= 0.0001f)
            {
                Vec3 at = n.At;
                float late = -n.Next;
                if (far)
                {
                    done += each;
                    late = 0f;
                    n.LastEmit = at = from + path * (done / length);
                }
                else
                {
                    n.Next += each;
                }
                if (total >= 0 && n.Emissions >= total)
                {
                    return;
                }
                bool any = false;
                float kept = _alive > Crowd && n.Of.Type == Fxr.Node.Basic && n.Particles.Count > 100 ? Crowd / (float)_alive * (Crowd / (float)_alive) : 1f;
                for (int i = far ? 1 : (int)Math.Round(P(1)); i > 0 && (most < 0 || alive < most); i--, alive++)
                {
                    if (kept == 1f || Random() < kept)
                    {
                        One(n, at, Math.Max(late, 0f));
                    }
                    any = true;
                }
                n.Emissions += any ? 1 : 0;
            }
        }

        /// <summary>One particle, or one set of an emitter node's children. `late`: how long ago in this step.</summary>
        private void One(Live n, Vec3 origin, float late)
        {
            Place(n, out Vec3 at, out Quat turn);
            if (n.Of.Type == Fxr.Node.Emitter)
            {
                at += n.Turn.Inverse() * (origin - n.At);
                int only = n[Modifier]?.Type == 201 ? Pick(n[Modifier].Lists.SelectMany(l => l).Take(n.Of.Nodes.Length).ToArray()) : -1;
                for (int i = 0; i < n.Of.Nodes.Length; i++)
                {
                    if (only < 0 || i == only)
                    {
                        n.Nodes.Add(new Live { Of = n.Of.Nodes[i], Id = NextId(), EmitAt = at, EmitTurn = turn });
                    }
                }
                return;
            }
            uint id = NextId();
            Fxr.Action mod = n[Modifier], of = n[OfParticles];
            var p = new Particle
            {
                Id = id, Random = id | 1u, At = at, Way = turn * Vec3.UnitZ, Turn = turn, NodeTurn = n.Turn, Scale = new Vec3(1f, 1f, 1f), EmitColor = Vec4.All(1f),
                Life = of == null ? -1f : of.P[0].At(0f, id, _external), Scroll = new float[6],
            };
            if (!Attached(n))
            {
                p.At = origin + n.Turn * at;
                p.Way = n.Turn * p.Way;
                p.Turn = n.Turn * turn;
            }
            if (mod != null)
            {
                float x = mod.P[1].At(n.Age, id, _external);
                bool same = mod.A[0] != 0;
                p.Scale = new Vec3(x, same ? x : mod.P[2].At(n.Age, id, _external), same ? x : mod.P[3].At(n.Age, id, _external));
                p.Speed = mod.P[0].At(n.Age, id, _external);
            }
            Dress(n, p, Drawing.Of(n[Appearance]));
            Step(n, p, late, n.At, n.Turn);
            n.Particles.Add(p);
        }

        /// <summary>One of these at random, by their weights.</summary>
        private int Pick(int[] weights)
        {
            float at = Random() * weights.Sum();
            int i = 0;
            for (; i < weights.Length - 1 && at >= weights[i]; i++)
            {
                at -= weights[i];
            }
            return i;
        }

        private static bool Attached(Live n) => n[OfParticles] == null || n[OfParticles].A[0] != 0;

        /// <summary>Where in the node something is emitted, and its way (Z).</summary>
        private void Place(Live n, out Vec3 at, out Quat turn)
        {
            Fxr.Action s = n[Shape], d = n[Spread];
            float P(Fxr.Action a, int i) => a.P[i].At(n.Age, n.Id, _external);
            float Side() => 2f * Random() - 1f;
            bool Set(Fxr.Action a, int i) => a.A.Length <= i || a.A[i] != 0;  // (older ones have fewer fields)
            at = Vec3.Zero;
            Vec3 way = Vec3.UnitZ;
            Vec3 Any()
            {
                float z = Side(), a = 2f * (float)Math.PI * Random(), r = (float)Math.Sqrt(1f - z * z);
                return new Vec3(r * (float)Math.Cos(a), r * (float)Math.Sin(a), z);
            }
            switch (s?.Type)
            {
                case 401:
                {
                    float r = P(s, 0) * Spare(P(s, 1)), a = 2f * (float)Math.PI * Random();
                    at = new Vec3(r * (float)Math.Cos(a), r * (float)Math.Sin(a), 0f);
                    break;
                }
                case 402:
                {
                    // shortcut: the distribution moves both sides alike (a guess); none of the spells' differs from even
                    float x = Side(), y = Side(), k = P(s, 2), m = Math.Max(Math.Max(Math.Abs(x), Math.Abs(y)), 1e-6f);
                    float far = k >= 0f ? 1f - k : 1f + (1f / m - 1f) * -k;
                    at = new Vec3(P(s, 0) / 2f * x * far, P(s, 1) / 2f * y * far, 0f);
                    break;
                }
                case 405:
                {
                    float a = 2f * (float)Math.PI * Random(), r = P(s, 0) * (Set(s, 1) ? (float)Math.Sqrt(Random()) : 1f), h = P(s, 1) / 2f * Side();
                    bool stands = Set(s, 2);
                    way = stands ? new Vec3((float)Math.Cos(a), 0f, (float)Math.Sin(a)) : new Vec3((float)Math.Cos(a), (float)Math.Sin(a), 0f);
                    at = way * r + (stands ? Vec3.UnitY : Vec3.UnitZ) * h;
                    break;
                }
                case 403:
                    way = Any();
                    at = way * P(s, 0) * (s.A[0] != 0 ? (float)Math.Pow(Random(), 1.0 / 3.0) : 1f);
                    break;
                case 404:
                {
                    var half = new Vec3(P(s, 0) / 2f, P(s, 1) / 2f, P(s, 2) / 2f);
                    at = new Vec3(half.X * Side(), half.Y * Side(), half.Z * Side());
                    float xs = half.Y * half.Z, ys = half.X * half.Z, zs = half.X * half.Y;
                    bool inside = s.A[1] != 0;
                    float pick = Random() * (inside ? 3f : xs + ys + zs), sign = Random() < 0.5f ? -1f : 1f;
                    way = pick < (inside ? 1f : xs) ? new Vec3(sign, 0f, 0f) : pick < (inside ? 2f : xs + ys) ? Vec3.UnitY * sign : Vec3.UnitZ * sign;
                    if (!inside)
                    {
                        at = way.X != 0f ? new Vec3(way.X * half.X, at.Y, at.Z) : way.Y != 0f ? new Vec3(at.X, way.Y * half.Y, at.Z) : new Vec3(at.X, at.Y, way.Z * half.Z);
                    }
                    break;
                }
            }
            if (s != null && s.Type != 403)
            {
                switch (s.A[0])
                {
                    case 1: way = n.Turn.Inverse() * Vec3.UnitY; break;
                    case 2: way = n.Turn.Inverse() * -Vec3.UnitY; break;
                    case 3: way = n.Turn.Inverse() * Vec3.UnitZ; break;
                    case 4: way = Vec3.UnitY; break;
                    case 5: way = -Vec3.UnitY; break;
                    case 6: way = Vec3.UnitZ; break;
                }
            }
            turn = way == Vec3.UnitZ ? Quat.Identity : Quat.Look(way, Vec3.UnitY);
            if (d?.Type == 501)
            {
                turn *= Aside(P(d, 0) * Spare(P(d, 1)));
            }
            else if (d?.Type == 502)
            {
                float a = 2f * (float)Math.PI * Random(), far = Spare(P(d, 2));
                float x = P(d, 0) * (float)Math.Cos(a) * far, y = P(d, 1) * (float)Math.Sin(a) * far, all = (float)Math.Sqrt(x * x + y * y);
                y = d.A.Length > 0 && d.A[0] != 0 ? Math.Abs(y) : y;  // (which half it keeps is a guess)
                turn *= all < 1e-4f ? Quat.Identity : Quat.Axis(new Vec3(x / all, y / all, 0f), all);
            }
            else if (d?.Type == 503)
            {
                float Off() => Spare(P(d, 2)) * (Random() < 0.5f ? -1f : 1f);
                turn *= Quat.Euler(P(d, 0) * Off(), P(d, 1) * Off(), 0f);
            }
        }

        /// <summary>How far from the middle of a disk or cone: evenly spread over it at 0, the middle at 1, the edge at -1.</summary>
        private float Spare(float distribution)
        {
            float even = (float)Math.Sqrt(Random()), d = Math.Max(-1f, Math.Min(1f, distribution));
            return d >= 0f ? even * (1f - d) : even + (1f - even) * -d;
        }

        /// <summary>Moves and ages a particle; false when it is gone.</summary>
        private bool Step(Live n, Particle p, float dt, Vec3 nodeWasAt, Quat nodeWasTurn)
        {
            Drawing look = Drawing.Of(n[Appearance]);
            bool done = p.Life >= 0f && p.Age + dt >= p.Life - 0.0001f;
            if (look.Kind == Kind.Swarm)
            {
                p.Age += dt;
                return Swarm(n, p, dt, !done);
            }
            if (p.Fading < 0f && done)
            {
                if (p.Trail == null)
                {
                    return false;
                }
                p.Fading = 0f;
            }
            p.Age += dt;
            if (p.Fading >= 0f)
            {
                p.Fading += dt;
                p.Trail.RemoveAll(t => p.Age - t.Born > look.TrailLife);
                return p.Fading < look.TrailFade;
            }
            Fxr.Action a = n[ParticleMovement];
            bool attached = Attached(n);
            if (a != null)
            {
                float P(int i) => i < a.P.Length ? a.P[i].At(p.Age, p.Id, _external) : 0f;
                if ((a.Type == 65 || a.Type == 105) && !attached)
                {
                    float follow = P(4);
                    if (follow != 0f)
                    {
                        Quat by = n.Turn * nodeWasTurn.Inverse();
                        bool turns = a.A.Length < 3 || a.A[2] != 0;
                        Vec3 to = n.At + (turns ? by * (p.At - nodeWasAt) : p.At - nodeWasAt);
                        p.At += (to - p.At) * follow;
                        p.Way = turns ? (p.Way + (by * p.Way - p.Way) * follow).NormalizeOrZero() : p.Way;
                    }
                }
                if (a.Type == 64 || a.Type == 65 || a.Type == 84 || a.Type == 105)
                {
                    float angle = P(3), each = a.A.Length < 2 ? 0f : a.A[1] * 0.02f;
                    p.NextTurn -= dt;
                    if (angle != 0f && each > 0f && p.NextTurn <= 0f)
                    {
                        p.NextTurn += each;
                        p.Way = Quat.Look(p.Way, Vec3.UnitY) * (Aside(angle * Random(ref p.Random), ref p.Random) * Vec3.UnitZ);
                    }
                }
                p.Speed = a.Type == 60 || a.Type == 64 || a.Type == 65 ? P(1) * P(2) : p.Speed + P(1) * P(2) * dt;
                p.Faller += P(0) * dt;
                Vec3 down = attached ? n.Turn.Inverse() * -Vec3.UnitY : -Vec3.UnitY;
                p.At += (p.Way * p.Speed + down * p.Faller) * dt;
            }
            if (look.Spin >= 0)
            {
                float By(int i) => look.Action.P[look.Spin + i].At(p.Age, p.Id, _external) * look.Action.P[look.Spin + i + 1].At(p.Age, p.Id, _external) * dt;
                p.Angles += new Vec3(By(0), By(2), By(4));
            }
            for (int i = 0; i < look.Scroll.Length; i++)
            {
                p.Scroll[i] += look.Action.P[look.Scroll[i]].At(p.Age, p.Id, _external) * (look.ScrollTimes ? look.Action.P[look.Scroll[i] + 1].At(p.Age, p.Id, _external) : 1f) * dt;
            }
            if (p.Trail != null)
            {
                Extend(n, p, look, dt);
            }
            return true;
        }

        private uint NextId() => (uint)(Random() * 16777216f) ^ _random;

        /// <summary>0 to 1, 1 excluded.</summary>
        private float Random() => Random(ref _random);

        private static float Random(ref uint random)
        {
            random ^= random << 13;
            random ^= random >> 17;
            random ^= random << 5;
            return (random >> 8) / 16777216f;
        }
    }
}
