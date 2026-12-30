using System;
using System.Collections.Generic;
using System.IO;
using Eldenheim.Fx;
using UnityEngine;
using UnityEngine.Rendering;
using Spells = Eldenheim.Sim.Spells;
using Vec3 = Eldenheim.Sim.Vec3;

namespace Eldenheim
{
    /// <summary>
    /// Draws Elden Ring's effects (Eldenheim.Fx plays them) with the EldenheimFx shader: one command buffer a camera,
    /// after everything see-through. Pictures and models come from the folder EffectFiles made. Also used, as it is, by
    /// the viewer (tools/fxview), so it knows Unity but not Valheim.
    /// </summary>
    internal sealed class FxDraw
    {
        public readonly List<EffectPlayer> Playing = new List<EffectPlayer>();
        /// <summary>How many things the last picture had.</summary>
        public int Count => _drawn.Count;
        public int Draws => _steps.Count;
        /// <summary>The effects' own brightness against the scene's.</summary>
        public float Gain = 0.5f, LightGain = 2.4f, HaloGain = 1.5f;
        /// <summary>How much glow what is bright gets: more where the game's own bloom is off.</summary>
        public float Bloom = 1f;

        private const int Flat = 0, Shape = 1, Solid = 2, Shrink = 3, Grow = 4, Hides = 5, Fades = 6;
        private static readonly int ScreenCopy = Shader.PropertyToID("_FxScreen"), Color = Shader.PropertyToID("_FxColor"), Plain = Shader.PropertyToID("_FxPlain"), Uv = Shader.PropertyToID("_FxUv"),
            HaloPicture = Shader.PropertyToID("_FxHaloPicture"), HaloMuch = Shader.PropertyToID("_FxHaloMuch"), Next = Shader.PropertyToID("_FxNext"), Much = Shader.PropertyToID("_FxMuch"),
            Bones = Shader.PropertyToID("_FxBones"), IsBent = Shader.PropertyToID("_FxBent");

        /// <summary>The camera's picture, and the one its halos are gathered in.</summary>
        private static readonly RenderTargetIdentifier[] Both = { BuiltinRenderTextureType.CameraTarget, HaloPicture };
        private static readonly int[] HaloSteps = Array.ConvertAll(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, i => Shader.PropertyToID("_FxHalo" + i));

        private readonly string _folder;
        private readonly Shader _shader;
        private readonly Material _spread;
        private readonly CommandBuffer _commands = new CommandBuffer { name = "Elden Ring effects" };
        private readonly Mesh _mesh = new Mesh { name = "Elden Ring effects", indexFormat = IndexFormat.UInt32 };
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private readonly Dictionary<Drawing, Material> _materials = new Dictionary<Drawing, Material>();
        private readonly Dictionary<string, Texture2D> _pictures = new Dictionary<string, Texture2D>();
        private readonly Dictionary<int, Shaped> _models = new Dictionary<int, Shaped>();
        private readonly Dictionary<int, Poses> _poses = new Dictionary<int, Poses>();
        /// <summary>A model's bones as they are now: how each has turned and moved (as many as the shader has room for; the most any spell's has is 420).</summary>
        private readonly Vector4[] _bones = new Vector4[3 * 256];
        private readonly Vec4[] _bent = new Vec4[3 * 450];
        private readonly Dictionary<(Drawing, int), Material> _surfaces = new Dictionary<(Drawing, int), Material>();
        private readonly List<Drawn> _drawn = new List<Drawn>();
        private readonly List<int> _order = new List<int>();
        private readonly Sorter _sorter = new Sorter();
        /// <summary>One copy of the screen serves all that shows it.</summary>
        private bool _first;

        /// <summary>One corner of what is drawn, as the shader's Corner has it.</summary>
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct Corner
        {
            public Vector3 At, Normal;
            public Vector4 Tangent, Color, Uv12, Uv3, Color1, Color2, Color3, Much, Soft;
        }

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal), new VertexAttributeDescriptor(VertexAttribute.Tangent, dimension: 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, dimension: 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, dimension: 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, dimension: 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord3, dimension: 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord4, dimension: 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord5, dimension: 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord6, dimension: 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord7, dimension: 4),
        };
        private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontResetBoneBounds | MeshUpdateFlags.DontNotifyMeshUsers;
        /// <summary>As long as the mesh's own buffers; the first so many are this frame's.</summary>
        private Corner[] _corners = new Corner[4096];
        private int[] _indices = new int[6144];
        private int _indexRoom = 6144;
        private readonly List<EffectPlayer.Batch> _batches = new List<EffectPlayer.Batch>();
        /// <summary>Each thing of the mesh: which it is of what is drawn, where its corners and indices start.</summary>
        private readonly List<(int Drawn, int Corner, int Index)> _places = new List<(int, int, int)>();
        private Vector3 _eye;
        /// <summary>The mesh's parts, one for each draw. Never fewer than before: a mesh told it has fewer throws its indices away.</summary>
        private SubMeshDescriptor[] _parts = new SubMeshDescriptor[0];
        /// <summary>What is to be drawn, in order: a part of the mesh in this look, or (Part -1) the model of this one of what is drawn.</summary>
        private readonly List<(int Part, int Drawn)> _steps = new List<(int Part, int Drawn)>();
        private readonly List<Light> _lights = new List<Light>();
        private readonly List<Drawn> _shine = new List<Drawn>();
        /// <summary>Its own lights for the solid models: the first few, where and how far, what colour.</summary>
        private readonly Vector4[] _lightAt = new Vector4[8], _lightColor = new Vector4[8];
        private readonly Transform _under;
        private UnityEngine.Camera _camera;

        public FxDraw(string folder, Shader shader, Transform under)
        {
            _folder = folder;
            _shader = shader;
            _spread = new Material(shader);
            _under = under;
            _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(_corners.Length, Layout);
            _mesh.SetIndexBufferParams(_indices.Length, IndexFormat.UInt32);
        }

        private sealed class Shaped
        {
            public Mesh Mesh;
            public Flver.Part[] Parts;
            public Flver Shape;
        }

        private static Vector3 V(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
        private static Vector4 V(Vec4 v) => new Vector4(v.X, v.Y, v.Z, v.W);

        /// <summary>Shows everything that plays, as it is now, to this camera.</summary>
        public void Show(UnityEngine.Camera camera)
        {
            if (_camera != camera)
            {
                // (Not `?.`: back from the main menu the last world's camera is destroyed, which only Unity's own != sees. It threw here every frame.)
                if (_camera != null)
                {
                    _camera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _commands);
                }
                _camera = camera;
                camera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _commands);
                camera.depthTextureMode |= DepthTextureMode.Depth;
            }
            Quaternion turn = camera.transform.rotation;
            Vector3 at = _eye = camera.transform.position;
            float high = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var eye = new Eldenheim.Fx.Camera { At = new Vec3(at.x, at.y, at.z), Turn = new Quat(turn.x, turn.y, turn.z, turn.w), High = high, Wide = high * camera.aspect };
            int batches = 0;
            foreach (EffectPlayer p in Playing)
            {
                p.Gather(_batches, ref batches);
            }
            Threads.Each(batches, i => _batches[i].Draw(eye));
            _drawn.Clear();
            for (int i = 0; i < batches; i++)
            {
                _drawn.AddRange(_batches[i].Drawn);
            }
            Lights();
            _first = _sorter.Order(_drawn, _order);
            Write();
        }

        private void Write()
        {
            _commands.Clear();
            Light sun = RenderSettings.sun;
            _commands.SetGlobalVector("_FxSun", sun == null || !sun.isActiveAndEnabled ? Color3(UnityEngine.Color.black) : Color3(sun.color.linear * sun.intensity));
            _commands.SetGlobalVector("_FxSunWay", sun == null ? Vector3.up : -sun.transform.forward);
            bool flat = RenderSettings.ambientMode == AmbientMode.Flat;
            _commands.SetGlobalVector("_FxSky", Color3((flat ? RenderSettings.ambientLight : RenderSettings.ambientSkyColor).linear * RenderSettings.ambientIntensity));
            _commands.SetGlobalVector("_FxGround", Color3((flat ? RenderSettings.ambientLight : RenderSettings.ambientGroundColor).linear * RenderSettings.ambientIntensity));

            _commands.SetGlobalFloat("_FxBloom", Bloom);
            _commands.SetGlobalVectorArray("_FxLightAt", _lightAt);
            _commands.SetGlobalVectorArray("_FxLightColor", _lightColor);

            Fill();
            bool copying = false;
            if (_order.Count > 0)
            {
                _commands.GetTemporaryRT(HaloPicture, -1, -1, 0, FilterMode.Bilinear, RenderTextureFormat.DefaultHDR);
                _commands.SetRenderTarget(HaloPicture);
                _commands.ClearRenderTarget(false, true, UnityEngine.Color.clear);
                _commands.SetRenderTarget(Both, BuiltinRenderTextureType.CameraTarget);
            }
            foreach ((int part, int n) in _steps)
            {
                Drawn d = _drawn[n];
                if (part < 0)
                {
                    Model(d);
                    continue;
                }
                if (Sorter.Sees(d.Look) && !(copying && _first))
                {
                    if (!copying)  // (asked for twice, the first to be drawn sees an empty one)
                    {
                        _commands.GetTemporaryRT(ScreenCopy, -1, -1, 0, FilterMode.Bilinear, RenderTextureFormat.DefaultHDR);
                        copying = true;
                    }
                    _commands.Blit(BuiltinRenderTextureType.CameraTarget, ScreenCopy);
                    _commands.SetRenderTarget(Both, BuiltinRenderTextureType.CameraTarget);
                }
                _commands.DrawMesh(_mesh, Matrix4x4.identity, For(d.Look.Same), part, Flat);
            }
            if (_order.Count > 0)
            {
                Halos();
            }
        }

        /// <summary>This frame's mesh, whole before any draw of it is asked for: DrawMesh takes only parts there already are.</summary>
        private void Fill()
        {
            _steps.Clear();
            _places.Clear();
            int parts = 0, corners = 0, indices = 0;
            Drawing last = null;  // (the one it can be one draw with)
            foreach (int n in _order)
            {
                Drawn d = _drawn[n];
                Drawing look = d.Look;
                bool seesScreen = Sorter.Sees(look);
                // What only darkens lies under what glows to set it off in the game's dim world: by Valheim's day it is a black streak.
                if (d.Dark <= 0f && (look.Blend == 5 || (look.Blend == 2 || look.Blend == 6) && d.Light * Gain < 0.02f))
                {
                    continue;
                }
                if (look.Kind == Kind.Model)
                {
                    _steps.Add((-1, n));
                    last = null;
                    continue;
                }
                (int corner, int index) = Takes(d);
                if (index == 0)
                {
                    continue;
                }
                _places.Add((n, corners, indices));
                corners += corner;
                indices += index;
                if (look.Same == last && (!seesScreen || _first))
                {
                    _parts[parts - 1].indexCount += index;
                    continue;
                }
                last = look.Same;
                if (parts == _parts.Length)
                {
                    Array.Resize(ref _parts, parts * 2 + 64);
                }
                _parts[parts] = new SubMeshDescriptor(indices - index, index);
                _steps.Add((parts++, n));
            }
            Array.Clear(_parts, parts, _parts.Length - parts);
            if (_corners.Length < corners)
            {
                _corners = new Corner[Math.Max(corners, _corners.Length * 2)];
            }
            if (_indices.Length < indices)
            {
                _indices = new int[Math.Max(indices, _indices.Length * 2)];
            }
            const int some = 128;
            Threads.Each((_places.Count + some - 1) / some, k =>
            {
                for (int i = k * some; i < Math.Min(_places.Count, (k + 1) * some); i++)
                {
                    (int n, int corner, int index) = _places[i];
                    Drawn d = _drawn[n];
                    d.Light *= Sorter.Sees(d.Look) ? 1f : Gain;  // (those show what is behind them)
                    Add(d, new Pen { Corners = _corners, Indices = _indices, Corner = corner, Index = index });
                }
            });
            if (_mesh.vertexCount < _corners.Length)
            {
                _mesh.SetVertexBufferParams(_corners.Length, Layout);
            }
            if (_indexRoom < _indices.Length)
            {
                _mesh.SetIndexBufferParams(_indexRoom = _indices.Length, IndexFormat.UInt32);
            }
            _mesh.SetVertexBufferData(_corners, 0, 0, corners, 0, Quiet);
            _mesh.SetIndexBufferData(_indices, 0, 0, indices, Quiet);
            _mesh.SetSubMeshes(_parts, 0, _parts.Length, Quiet);
        }

        /// <summary>Spreads the halos: ever smaller copies, added up again on the way back, then onto the camera's picture.</summary>
        private void Halos()
        {
            int width = _camera.pixelWidth, height = _camera.pixelHeight, steps = Mathf.Clamp((int)Mathf.Log(height / 16f, 2f), 1, HaloSteps.Length);
            for (int i = 0; i < steps; i++)
            {
                _commands.GetTemporaryRT(HaloSteps[i], Math.Max(1, width >> i + 1), Math.Max(1, height >> i + 1), 0, FilterMode.Bilinear, RenderTextureFormat.DefaultHDR);
                _commands.Blit(i == 0 ? HaloPicture : HaloSteps[i - 1], HaloSteps[i], _spread, Shrink);
            }
            _commands.SetGlobalFloat(HaloMuch, 1f);
            for (int i = steps - 1; i > 0; i--)
            {
                _commands.Blit(HaloSteps[i], HaloSteps[i - 1], _spread, Grow);
            }
            _commands.SetGlobalFloat(HaloMuch, HaloGain / steps);
            _commands.Blit(HaloSteps[0], BuiltinRenderTextureType.CameraTarget, _spread, Grow);
        }

        private static Vector4 Color3(Color c) => new Vector4(c.r, c.g, c.b, 0f);

        private const int Around = 16, Rings = 6;

        /// <summary>How many corners and indices it has.</summary>
        private static (int Corners, int Indices) Takes(in Drawn d)
        {
            if (d.Look.Kind == Kind.Trail)
            {
                return d.Trail.Count < 2 ? (0, 0) : (2 * d.Trail.Count, 6 * (d.Trail.Count - 1));
            }
            int rings = d.Look.Round == 2 ? 2 * Rings : Rings;
            return d.Look.Kind == Kind.Distortion && d.Look.Round > 0 ? ((rings + 1) * (Around + 1), 6 * rings * Around) : (4, 6);
        }

        /// <summary>Where the next corner and index go.</summary>
        private struct Pen
        {
            public Corner[] Corners;
            public int[] Indices;
            public int Corner, Index;

            public void Quad(int a, int b, int c, int d)
            {
                Indices[Index] = a;
                Indices[Index + 1] = Indices[Index + 4] = c;
                Indices[Index + 2] = Indices[Index + 3] = b;
                Indices[Index + 5] = d;
                Index += 6;
            }
        }

        private void Add(in Drawn d, Pen pen)
        {
            switch (d.Look.Kind)
            {
                case Kind.Trail:
                    Trail(d, pen);
                    return;
                case Kind.Distortion when d.Look.Round > 0:
                    Ball(d, pen);
                    return;
            }
            int first = pen.Corner;
            Corner c = Common(d, Math.Max(d.X.Length(), d.Y.Length()));
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 - 0.5f, y = i / 2 - 0.5f;
                Point(ref pen, ref c, d, d.Uv1, V(d.At) + V(d.X) * x + V(d.Y) * y, x + 0.5f, 0.5f - y, V(d.Look.Kind == Kind.Line && i < 2 ? d.Color2 : d.Color));
            }
            pen.Quad(first, first + 1, first + 2, first + 3);
        }

        /// <summary>What all corners of a thing have alike.</summary>
        private static Corner Common(in Drawn d, float size)
        {
            Vector3 x = V(d.X).normalized;
            bool screen = Sorter.Sees(d.Look);
            float half = size * 0.5f * d.Look.SoftSize;
            return new Corner
            {
                Normal = -V(d.Z).normalized, Tangent = new Vector4(x.x, x.y, x.z, 1f),
                Color1 = screen ? new Vector4(d.Strength, d.Radius) : V(d.Color1), Color2 = screen ? new Vector4(d.At.X, d.At.Y, d.At.Z) : V(d.Color2), Color3 = V(d.Color3),
                Much = new Vector4(d.Light, d.Alpha, d.Fade, d.Cut),
                Soft = d.Look.Soft ? new Vector4(d.Nearer + half + d.Look.SoftMetres, Math.Max(half + 2f * d.Look.SoftMetres, 0.0001f), d.Next.Z, d.Dark) : new Vector4(d.Nearer, 0f, d.Next.Z, d.Dark),
            };
        }

        private static void Point(ref Pen pen, ref Corner c, in Drawn d, in Vec4 uv, Vector3 at, float u, float v, Vector4 color)
        {
            c.At = at;
            c.Color = color;
            c.Uv12 = new Vector4(uv.X + uv.Z * u, uv.Y + uv.W * v, d.Uv2.X + d.Uv2.Z * u, d.Uv2.Y + d.Uv2.W * v);
            c.Uv3 = new Vector4(d.Uv3.X + d.Uv3.Z * u, d.Uv3.Y + d.Uv3.W * v, d.Next.X, d.Next.Y);
            pen.Corners[pen.Corner++] = c;
        }

        private void Trail(in Drawn d, Pen pen)
        {
            int count = d.Trail.Count, first = pen.Corner;
            Corner c = Common(d, d.Width / 2f);
            for (int i = 0; i < count; i++)
            {
                TrailPoint p = d.Trail[i];
                Vector3 at = V(p.At), side = V(p.Side);
                if (side == Vector3.zero)
                {
                    side = Vector3.Cross(V(d.Trail[Math.Min(i + 1, count - 1)].At) - V(d.Trail[Math.Max(i - 1, 0)].At), at - _eye).normalized;
                }
                // From its oldest end (0) to where it is now (1).
                float f = (p.Born - d.Trail[0].Born) / Math.Max(d.Trail[count - 1].Born - d.Trail[0].Born, 1e-5f), seen = Math.Min(d.FadeIn > 0f ? Math.Min(1f, f / d.FadeIn) : 1f, d.FadeOut > 0f ? Math.Min(1f, (1f - f) / d.FadeOut) : 1f);
                float u = d.Uv1.X + (d.Uv1.Z > 0f ? (1f - f) * d.Uv1.Z : p.U);
                Vector4 color = V(d.Color);
                color.w = Mathf.Clamp01(color.w) * seen;
                var uv = new Vec4(u, d.Uv1.Y, 0f, d.Uv1.W);
                Point(ref pen, ref c, d, uv, at - side * (d.Width / 2f), 0f, 0f, color);
                Point(ref pen, ref c, d, uv, at + side * (d.Width / 2f), 0f, 1f, color);
                if (i > 0)
                {
                    int now = first + 2 * i;
                    pen.Quad(now - 2, now - 1, now, now + 1);
                }
            }
        }

        /// <summary>A distortion in the shape of a ball, or of the half of one that faces its -Z.</summary>
        private static void Ball(in Drawn d, Pen pen)
        {
            const int around = Around, rings = Rings;
            Corner c = Common(d, d.X.Length());
            int first = pen.Corner, all = d.Look.Round == 2 ? rings * 2 : rings;
            for (int r = 0; r <= all; r++)
            {
                for (int a = 0; a <= around; a++)
                {
                    float up = r * Mathf.PI / 2f / rings, turn = a * 2f * Mathf.PI / around;
                    float x = Mathf.Sin(up) * Mathf.Cos(turn) / 2f, y = Mathf.Sin(up) * Mathf.Sin(turn) / 2f;
                    Point(ref pen, ref c, d, d.Uv1, V(d.At) + V(d.X) * x + V(d.Y) * y - V(d.Z) * (Mathf.Cos(up) / 2f), x + 0.5f, 0.5f - y, V(d.Color));
                    if (r > 0 && a > 0)
                    {
                        int now = first + r * (around + 1) + a;
                        pen.Quad(now - around - 2, now - around - 1, now - 1, now);
                    }
                }
            }
        }

        private void Model(in Drawn d)
        {
            // (89013 is a shell of light about Rellana's moons, all but unlit: solid, as its file has it, it was a black ball round them.)
            Shaped model = d.Look.Model == 89013 ? null : ModelOf(d.Look);
            if (model == null)
            {
                return;
            }
            _block.SetVector(Color, V(d.Color));
            _block.SetVector(Uv, V(d.Uv1));
            _block.SetVector(Next, new Vector4(d.Next.X, d.Next.Y, d.Next.Z, d.Dark));
            _block.SetVector(Much, new Vector4(d.Light * Gain, d.Alpha, d.Fade, d.Cut));
            var place = new Matrix4x4(V(d.X), V(d.Y), V(d.Z), new Vector4(d.At.X, d.At.Y, d.At.Z, 1f));
            _block.SetFloat(IsBent, Bent(d, model) ? 1f : 0f);
            bool solid = Sorter.Solid(d.Look), fades = solid && d.Color.W * d.Alpha < 0.995f;
            for (int i = 0; fades && i < model.Parts.Length; i++)
            {
                _commands.DrawMesh(model.Mesh, place, Surface(d.Look, i, model.Parts[i]), i, Hides, _block);
            }
            for (int i = 0; i < model.Parts.Length; i++)
            {
                Material m = Surface(d.Look, i, model.Parts[i]);
                _block.SetVector(Color, Vector4.Scale(V(d.Color), m.GetVector(Plain)));
                _commands.DrawMesh(model.Mesh, place, m, i, fades ? Fades : solid ? Solid : Shape, _block);
            }
        }

        /// <summary>Tells the shader where the bones are now (Bend); false: the model stands still.</summary>
        private bool Bent(in Drawn d, Shaped model)
        {
            if (d.Look.Pack <= 0)
            {
                return false;
            }
            if (!_poses.TryGetValue(d.Look.Pack, out Poses poses))
            {
                string file = Path.Combine(_folder, $"s{d.Look.Pack:D5}.poses");
                _poses[d.Look.Pack] = poses = File.Exists(file) ? new Poses(File.ReadAllBytes(file)) : null;
            }
            Flver f = model.Shape;
            if (poses == null || f.Weights.Length == 0 || f.Bones.Length * 3 > _bent.Length)
            {
                return false;
            }
            poses.Move(f.Bones, d.Look.Clip, d.Age, d.Look.Loops, _bent);
            for (int i = 0; i < Math.Min(3 * f.Bones.Length, _bones.Length); i++)  // (a corner's four are bytes: none is held by one past the 256th)
            {
                _bones[i] = V(_bent[i]);
            }
            _block.SetVectorArray(Bones, _bones);
            return true;
        }

        /// <summary>The full moon of Rennala's, Ranni's and Rellana's spells.</summary>
        private const int Moon = 89011;

        /// <summary>One part's material: the model's own pictures, else those of the game's material.</summary>
        private Material Surface(Drawing look, int part, Flver.Part of)
        {
            if (_surfaces.TryGetValue((look, part), out Material m))
            {
                return m;
            }
            _surfaces[(look, part)] = m = new Material(For(look));
            string file = Path.Combine(_folder, of.Material + ".matbin");
            Matbin made = File.Exists(file) ? new Matbin(File.ReadAllBytes(file)) : null;
            string picture = of.Picture ?? made?.Picture, bumps = of.Bumps ?? made?.Bumps, glow = of.Glow ?? made?.Glow;
            if (picture != null)
            {
                m.SetTexture("_Tex1", Picture(picture));
            }
            m.SetInt("_Bump", bumps == null ? 0 : 1);
            m.SetTexture("_Normal", bumps == null ? Texture2D.normalTexture : Picture(bumps, Texture2D.normalTexture));
            m.SetTexture("_Tex2", glow == null ? Texture2D.blackTexture : Picture(glow, Texture2D.blackTexture));
            Vec4 glows = made?.Fall > 0f ? made.Edge : made == null || glow == null ? Vec4.All(0f) : made.Glows;
            // (Light held inside is a gem's, of its own colour; a white one is a picture that glows by itself. Scarlet Aeonia's petals glow all over: burnt out as strong as the rest.)
            m.SetFloat("_FxInside", glows.X * glows.Y * glows.Z < 0.99f ? 1f : 0f);
            glows.W *= of.Material.Contains("petal") ? 0.12f : 1f;
            Vec4 halo = made?.Halo ?? new Vec4(0f, 0f, 0f, -1f);
            // (The Crucible's thorns: their picture is plain white, the colour a number of the material's.)
            // Maliketh's blade is the other way round: all but black, with a glow of its own; that is made up for what the black takes from it (Draw multiplies by it).
            glows.W *= made?.Plain is Vec3 dark ? made.Fall > 0f ? 0.13f / Math.Max(0.45f * dark.X, 1e-4f) : 0.02f : 1f;
            // (The fingers of Cherishing Fingers, twice as pale as the game's stones, burnt out to white in Valheim's sun. Rock Sling's and Gurranq's rocks, all but black beside Valheim's, mirrored its blue sky.)
            bool rock = look.Model >= 84005 && look.Model <= 84008;
            float power = look.Model == 88981 ? 0.6f : rock ? 1.7f : made?.Power ?? 1f;
            m.SetInt("_Bump", rock ? 0 : m.GetInt("_Bump"));  // (only how smooth it is, on a solid one)
            m.SetVector(Plain, made?.Plain is Vec3 plain ? new Vector4(plain.X * 0.45f, plain.Y * 0.45f, plain.Z * 0.45f, 1f) : new Vector4(power, power, power, 1f));
            m.SetVector("_FxGlow", V(glows));
            if (look.Model == Moon)
            {
                // It shines by itself: lit only by Valheim's sun, its dark side and all of it at night were black.
                m.SetTexture("_Tex2", m.GetTexture("_Tex1"));
                glows = new Vec4(1f, 1f, 1f, 0.5f);
                m.SetFloat("_FxInside", 0f);
            }
            m.SetFloat("_FxFall", made?.Fall ?? 0f);
            m.SetFloat("_FxCut", made?.Cut ?? 0f);
            m.SetVector("_FxHalo", new Vector4(halo.X * look.Halo.X, halo.Y * look.Halo.Y, halo.Z * look.Halo.Z, halo.W * look.Halo.W));
            return m;
        }

        private Material For(Drawing look)
        {
            if (_materials.TryGetValue(look, out Material m))
            {
                return m;
            }
            _materials[look] = m = new Material(_shader);
            int b = look.Blend;
            bool adds = b == 0 || b == 4 || b == 7;
            m.SetInt("_Src", (int)(b == 1 || adds ? BlendMode.One : b == 3 ? BlendMode.DstColor : BlendMode.SrcAlpha));
            m.SetInt("_Dst", (int)(b == 1 || b == 3 ? BlendMode.Zero : b == 5 ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetInt("_Adds", adds ? 1 : 0);
            m.SetInt("_Op", (int)(b == 5 ? BlendOp.ReverseSubtract : BlendOp.Add));
            m.SetInt("_Brighten", adds || b == 2 || b == 6 ? 1 : 0);
            m.SetInt("_Glows", (b == 2 || b == 6) && !look.Lit ? 1 : 0);
            m.SetInt("_Kind", look.Kind == Kind.Layers ? 2 : look.Kind == Kind.Line ? 3 : look.Kind == Kind.Distortion ? 6 : look.Kind == Kind.Blur ? 7 : 1);
            m.SetVector("_FxHalo", V(look.Halo));
            m.SetInt("_ColorMode", look.ColorMode);
            m.SetInt("_LayerMode", look.LayerMode);
            m.SetInt("_Layer2", look.Layer2);
            m.SetInt("_Layer3", look.Layer3);
            m.SetInt("_Premultiply", look.Premultiply ? 1 : 0);
            m.SetInt("_Lit", look.Lit ? 1 : 0);
            m.SetInt("_Bump", look.Normal > 0 && look.Kind == Kind.Sprite ? 1 : 0);
            m.SetTexture("_Tex1", Picture(look.Texture));
            m.SetTexture("_Tex2", Picture(look.Texture2));
            m.SetTexture("_Tex3", Picture(look.Texture3));
            m.SetTexture("_Normal", look.Normal > 0 ? Picture($"s{look.Normal:D5}_n", Texture2D.normalTexture) : Texture2D.normalTexture);
            return m;
        }

        /// <summary>Pictures of a handful of sparks: from as far as they are seen, their smaller copies were all but empty, and a blade of glintstone broke into nothing.</summary>
        private static readonly HashSet<string> Sparks = new HashSet<string> { "s31411_a", "s31421_a" };

        private Texture2D Picture(int number) => number <= 0 ? Texture2D.whiteTexture : Picture($"s{number:D5}_a");

        private Texture2D Picture(string name, Texture2D missing = null)
        {
            if (!_pictures.TryGetValue(name, out Texture2D t))
            {
                string file = Path.Combine(_folder, name + ".dds");
                t = File.Exists(file) ? Dds(File.ReadAllBytes(file), name) : null;
                if (t == null && missing == null)
                {
                    Debug.LogWarning("Eldenheim: the effects' picture " + name + " is missing");
                }
                if (t != null && Sparks.Contains(name))
                {
                    t.mipMapBias = -2f;
                }
                t = t ?? missing ?? Texture2D.whiteTexture;
                _pictures[name] = t;
            }
            return t;
        }

        /// <summary>A picture as the game has it (color: for a material of Unity's own). Not as sRGB even where the file says so, as the shader squares it itself; but it doesn't square a glow (_em).</summary>
        internal static Texture2D Dds(byte[] d, string name, bool color = false)
        {
            int height = BitConverter.ToInt32(d, 12), width = BitConverter.ToInt32(d, 16), mips = Math.Max(1, BitConverter.ToInt32(d, 28));
            uint kind = BitConverter.ToUInt32(d, 84);
            int data = kind == 0x30315844 ? 148 : 128;  // DX10: a longer header, which says the format
            int format = kind == 0x31545844 ? 71 : kind == 0x35545844 ? 77 : kind == 0x31495441 ? 80 : kind == 0x32495441 ? 83 : data == 148 ? BitConverter.ToInt32(d, 128) : 0;
            TextureFormat f;
            switch (format)
            {
                case 71: case 72: f = TextureFormat.DXT1; break;
                case 77: case 78: f = TextureFormat.DXT5; break;
                case 80: f = TextureFormat.BC4; break;
                case 83: f = TextureFormat.BC5; break;
                case 98: case 99: f = TextureFormat.BC7; break;
                default:
                    Debug.LogWarning($"Eldenheim: the effects' picture {name} has a format not known ({format})");
                    return null;
            }
            var t = new Texture2D(width, height, f, mips, !(color || name.EndsWith("_em") && (format == 72 || format == 78 || format == 99))) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var bytes = new byte[d.Length - data];
            Buffer.BlockCopy(d, data, bytes, 0, bytes.Length);
            t.LoadRawTextureData(bytes);
            t.Apply(false, true);
            return t;
        }

        /// <summary>
        /// A catalyst's model made as Valheim's items are: its grip at the origin, its head along Z. Its second part is its crystal.
        /// And what both are of, after `like` (Unity's Standard, with bumps and a glow), and the light at a glass ball's edge, drawn over it with `sheen` (or null). No mesh: it is no more than its effect.
        /// </summary>
        internal static (Mesh Mesh, Material[] Of) Held(string model, Material like, Shader sheen)
        {
            var f = new Flver(File.ReadAllBytes(model + ".flver"));
            if (f.At.Length == 0)
            {
                return (null, new[] { like });
            }
            // (Some are made elsewhere, larger or turned, and put in place by their bone. The game's weapons point along their -Y.)
            Flver.Bone root = f.Bones[0];
            Vector3 Ours(Vec3 v) => new Vector3(-v.X, -v.Z, -v.Y);
            Vector3 Way(Vec3 v) => Ours(root.Turn * v);
            var uv = new Vector2[f.At.Length];
            for (int i = 0; i < uv.Length; i++)
            {
                uv[i] = new Vector2(f.U[i], f.V[i]);
            }
            var mesh = new Mesh
            {
                name = Path.GetFileName(model), vertices = Array.ConvertAll(f.At, p => Ours(root.At + root.Turn * (p * root.Size))), normals = Array.ConvertAll(f.Normal, Way), uv = uv,
                tangents = Array.ConvertAll(f.Tangent, t => { Vector3 v = Way(t); return new Vector4(v.x, v.y, v.z, 1f); }), subMeshCount = 2,
            };
            var corners = new[] { new List<int>(), new List<int>() };
            Vec3 tint = new Vec3(1f, 1f, 1f);
            Matbin ball = null;
            foreach (Flver.Part p in f.Parts)
            {
                string of = Path.Combine(Path.GetDirectoryName(model), "..", "effects", p.Material + ".matbin");
                Matbin made = File.Exists(of) ? new Matbin(File.ReadAllBytes(of)) : null;
                Vec3? crystal = made?.Crystal;
                tint = crystal ?? tint;
                // A stone that names no picture of the staff's is a ball of glass: only the clouds all crystal shares are in it.
                ball = crystal != null && !made.Colours.Contains(mesh.name + "_a") ? made : ball;
                corners[crystal != null ? 1 : 0].AddRange(p.Triangles);
            }
            for (int part = 0; part < 2; part++)
            {
                corners[part].Reverse();  // (Unity's face the other way round)
                mesh.SetTriangles(corners[part], part);
            }
            mesh.RecalculateBounds();

            Texture2D Picture(string kind, bool color) => File.Exists(model + kind + ".dds") ? Dds(File.ReadAllBytes(model + kind + ".dds"), mesh.name + kind, color) : null;
            Texture2D looks = Picture("_a", true), bumps = Picture("_n", false), glows = Picture("_em", true);
            Material Of(Color color, Texture2D glow, Color shines)
            {
                var m = new Material(like) { color = color, mainTexture = looks, mainTextureScale = Vector2.one, mainTextureOffset = Vector2.zero };
                m.SetTexture("_BumpMap", bumps);
                m.SetTexture("_EmissionMap", glow);
                m.SetColor("_EmissionColor", shines);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_Glossiness", 0.25f);
                return m;
            }
            var hue = new Color(tint.X, tint.Y, tint.Z);
            // (The game's wood is dark, made for its own light; its metal's picture is what it reflects.)
            // (The Prince of Death's root is a pale one too, its grain lost in the light.)
            // (The Great Beyond's and the Maternal Staff's fingers are pale: as bright as the wood they burnt out to white in Valheim's sun.)
            float light = Array.Exists(f.Parts, p => p.Material.EndsWith("_finger") || p.Material.EndsWith("_leather")) ? 0.85f : f.Parts[0].Material.EndsWith("_metal") ? 0.9f : Path.GetFileName(model) == "wp_a_1327" ? 1f : 1.4f;
            // (Azur's and Lusat's are crystal nearly all over: as bright as a stone set in wood they were lamps.
            // The Meteorite Staff's and Gelmir's are dark stones in Elden Ring.)
            string which = Path.GetFileName(model);
            float shine = which == "wp_a_1340" || which == "wp_a_1341" ? 0.18f : which == "wp_a_1324" || which == "wp_a_1307" ? 0.2f : 1f;
            // (A seal glows a third more, as its effect does: Drawn.OfSeal.)
            float glow = Array.Exists(Spells.Catalysts, c => !c.Staff && c.Model == Path.GetFileName(model)) ? 1.33f : 1f;
            Material body = Of(new Color(light, light, light), glows, new Color(1f, 1f, 1f) * (glows != null ? glow : 0f)), stone = Of(hue * (shine < 1f ? 0.8f : 1.4f), looks, hue * (shine * glow));
            string clouds = Path.Combine(Path.GetDirectoryName(model), "aat100_crystal_g.dds");
            if (ball == null || !File.Exists(clouds))
            {
                return (mesh, new[] { body, stone });
            }
            // (The staff's own picture has something else there: black at the Maternal Staff's, the fingers' skin at the Great Beyond's.)
            looks = Dds(File.ReadAllBytes(clouds), "aat100_crystal_g", true);
            bumps = null;
            // The Astrologer's is dark, blue to violet; the Maternal Staff's nearly black, its edge olive; the Great Beyond's a grey mist, its edge golden.
            (Color lit, Color own, Vector4 edge) = which == "wp_a_1319" ? (new Color(0.35f, 0.35f, 0.9f), new Color(0.14f, 0.145f, 0.42f), Vector4.zero)
                : which == "wp_a_1338" ? (new Color(0.2f, 0.22f, 0.24f), new Color(0.16f, 0.17f, 0.175f), new Vector4(0.9f, 0.42f, 0.09f, 3f))
                : (new Color(0.2f, 0.2f, 0.06f), new Color(0.05f, 0.05f, 0.012f), new Vector4(0.16f, 0.16f, 0.04f, 3f));
            stone = Of(lit, which == "wp_a_1338" ? null : looks, own);  // (its mist is thin: light all through it)
            stone.mainTextureScale = new Vector2(ball.Across, ball.Down);
            stone.SetFloat("_Glossiness", 0.9f);
            if (edge.w == 0f || sheen == null)
            {
                return (mesh, new[] { body, stone });
            }
            var rim = new Material(sheen);
            rim.SetVector("_Edge", edge);
            return (mesh, new[] { body, stone, rim });  // (one more than the mesh has parts is drawn over the last)
        }

        /// <summary>
        /// Loads what an effect shows, a piece at a time (whoever asks says when to go on): else a spell's first cast stood
        /// still for a tenth of a second while its pictures were read.
        /// </summary>
        public IEnumerable<int> Prepare(Fxr effect, Func<int, Fxr> load)
        {
            foreach (Drawing look in EffectPlayer.Shows(effect, load))
            {
                if (look.Kind != Kind.Model)
                {
                    foreach (int picture in new[] { look.Texture, look.Texture2, look.Texture3 })
                    {
                        Picture(picture);
                        yield return 0;
                    }
                    For(look.Same);
                }
                else if (ModelOf(look) is Shaped model)
                {
                    for (int i = 0; i < model.Parts.Length; i++)
                    {
                        yield return 0;
                        Surface(look, i, model.Parts[i]);
                    }
                }
                yield return 0;
            }
        }

        private Shaped ModelOf(Drawing look) => _models.TryGetValue(look.Model, out Shaped model) ? model : _models[look.Model] = LoadModel(look.Model, look.InBone);

        private Shaped LoadModel(int number, bool inBone)
        {
            string file = Path.Combine(_folder, $"s{number:D5}.flver");
            if (!File.Exists(file))
            {
                Debug.LogWarning("Eldenheim: the effects' model " + number + " is missing");
                return null;
            }
            var f = new Flver(File.ReadAllBytes(file), inBone);
            if (number == 88674 || number == 88675)
            {
                f.Close(0.3f);
            }
            var mesh = new Mesh { name = "s" + number };
            mesh.vertices = Array.ConvertAll(f.At, V);
            mesh.normals = Array.ConvertAll(f.Normal, V);
            mesh.tangents = Array.ConvertAll(f.Tangent, t => new Vector4(t.X, t.Y, t.Z, 1f));
            mesh.colors = Array.ConvertAll(f.Color, c => new Color(c.X, c.Y, c.Z, c.W));
            var uv = new Vector2[f.U.Length];
            for (int i = 0; i < uv.Length; i++)
            {
                uv[i] = new Vector2(f.U[i], f.V[i]);
            }
            mesh.uv = uv;
            if (f.Weights.Length > 0)
            {
                var hold = new Vector4[f.At.Length];
                var weigh = new Vector4[hold.Length];
                for (int i = 0; i < hold.Length; i++)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        (hold[i][k], weigh[i][k]) = (f.Holds[4 * i + k], f.Weights[4 * i + k]);
                    }
                }
                mesh.SetUVs(1, hold);
                mesh.SetUVs(2, weigh);
            }
            mesh.subMeshCount = f.Parts.Length;
            for (int i = 0; i < f.Parts.Length; i++)
            {
                mesh.SetTriangles(f.Parts[i].Triangles, i);
            }
            return new Shaped { Mesh = mesh, Parts = f.Parts, Shape = f };
        }

        /// <summary>
        /// The effects' lights, the strongest few of them. Made for a dim world: by Valheim's they reach further, and the weak ones
        /// (Heal's, most in the hand) are nearer the strong ones.
        /// </summary>
        private void Lights()
        {
            const int most = 8;
            _shine.Clear();
            foreach (Drawn d in _drawn)
            {
                if (d.Look.Kind == Kind.Light)
                {
                    _shine.Add(d);
                }
            }
            _shine.Sort((a, b) => (b.Light * b.Radius).CompareTo(a.Light * a.Radius));
            int n = 0;
            for (int i = 0; i < _shine.Count && n < most; i++)
            {
                Drawn d = _shine[i];
                float strong = Math.Max(d.Color.X, Math.Max(d.Color.Y, d.Color.Z)), reach = Mathf.Clamp(d.Radius * 2f, 6f, 25f);
                if (strong * d.Light < 0.01f)
                {
                    continue;
                }
                if (n == _lights.Count)
                {
                    var made = new GameObject("Elden Ring effect's light");
                    made.transform.SetParent(_under, false);
                    _lights.Add(made.AddComponent<Light>());
                }
                Light light = _lights[n++];
                light.enabled = true;
                light.transform.position = V(d.At);
                light.range = reach;
                light.color = new Color(d.Color.X / strong, d.Color.Y / strong, d.Color.Z / strong).gamma;
                light.intensity = LightGain * (1f - Mathf.Exp(-0.06f * strong * d.Light));
                _lightAt[n - 1] = new Vector4(d.At.X, d.At.Y, d.At.Z, reach);
                _lightColor[n - 1] = Color3(light.color.linear * light.intensity);
            }
            for (int i = n; i < _lightAt.Length; i++)
            {
                _lightColor[i] = Vector4.zero;
            }
            for (; n < _lights.Count; n++)
            {
                _lights[n].enabled = false;
            }
        }
    }
}
