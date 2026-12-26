using System;
using System.Collections.Generic;
using System.IO;
using Eldenheim.Fx;
using UnityEngine;
using UnityEngine.Rendering;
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
        /// <summary>The effects' own brightness against the scene's.</summary>
        public float Gain = 0.5f, LightGain = 0.04f, HaloGain = 1.5f;
        /// <summary>How much glow what is bright gets: more where the game's own bloom is off.</summary>
        public float Bloom = 1f;

        private const int Flat = 0, Shape = 1, Solid = 2, Shrink = 3, Grow = 4;
        private static readonly int ScreenCopy = Shader.PropertyToID("_FxScreen"), Color = Shader.PropertyToID("_FxColor"), Uv = Shader.PropertyToID("_FxUv"),
            HaloPicture = Shader.PropertyToID("_FxHaloPicture"), HaloMuch = Shader.PropertyToID("_FxHaloMuch"), Next = Shader.PropertyToID("_FxNext"), Much = Shader.PropertyToID("_FxMuch");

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
        /// <summary>Models as their bones have them now: one mesh for each drawn, used again the next time.</summary>
        private readonly List<Mesh> _moved = new List<Mesh>();
        private int _moving;
        private readonly Dictionary<(Drawing, int), Material> _surfaces = new Dictionary<(Drawing, int), Material>();
        private readonly List<Drawn> _drawn = new List<Drawn>();
        private readonly List<int> _order = new List<int>(), _indices = new List<int>();
        private readonly List<Vector3> _at = new List<Vector3>(), _normal = new List<Vector3>();
        private readonly List<Vector4> _tangent = new List<Vector4>();
        private readonly List<Vector4>[] _data = new List<Vector4>[8];
        private readonly List<Vector2Int> _parts = new List<Vector2Int>();
        private readonly List<Light> _lights = new List<Light>();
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
            for (int i = 0; i < _data.Length; i++)
            {
                _data[i] = new List<Vector4>();
            }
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
                _camera?.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _commands);
                _camera = camera;
                camera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _commands);
                camera.depthTextureMode |= DepthTextureMode.Depth;
            }
            Quaternion turn = camera.transform.rotation;
            Vector3 at = camera.transform.position;
            var eye = new Eldenheim.Fx.Camera { At = new Vec3(at.x, at.y, at.z), Turn = new Quat(turn.x, turn.y, turn.z, turn.w) };
            _drawn.Clear();
            _moving = 0;
            Playing.ForEach(p => p.Draw(eye, _drawn));
            Lights();
            _order.Clear();
            for (int i = 0; i < _drawn.Count; i++)
            {
                if (_drawn[i].Look.Kind != Kind.Light)
                {
                    _order.Add(i);
                }
            }
            // Solid models first; then from the back to the front.
            _order.Sort((a, b) => Stone(_drawn[a]) != Stone(_drawn[b]) ? (Stone(_drawn[a]) ? -1 : 1) : _drawn[b].Order != _drawn[a].Order ? _drawn[b].Order.CompareTo(_drawn[a].Order) : b - a);
            Write();
        }

        private static bool Stone(in Drawn d) => d.Look.Action.Type == 10015;

        private void Write()
        {
            _commands.Clear();
            _at.Clear();
            _normal.Clear();
            _tangent.Clear();
            _indices.Clear();
            _parts.Clear();
            foreach (List<Vector4> list in _data)
            {
                list.Clear();
            }
            Light sun = RenderSettings.sun;
            _commands.SetGlobalVector("_FxSun", sun == null || !sun.isActiveAndEnabled ? Color3(UnityEngine.Color.black) : Color3(sun.color.linear * sun.intensity));
            _commands.SetGlobalVector("_FxSunWay", sun == null ? Vector3.up : -sun.transform.forward);
            bool flat = RenderSettings.ambientMode == AmbientMode.Flat;
            _commands.SetGlobalVector("_FxSky", Color3((flat ? RenderSettings.ambientLight : RenderSettings.ambientSkyColor).linear * RenderSettings.ambientIntensity));
            _commands.SetGlobalVector("_FxGround", Color3((flat ? RenderSettings.ambientLight : RenderSettings.ambientGroundColor).linear * RenderSettings.ambientIntensity));

            _commands.SetGlobalFloat("_FxBloom", Bloom);
            _commands.SetGlobalVectorArray("_FxLightAt", _lightAt);
            _commands.SetGlobalVectorArray("_FxLightColor", _lightColor);

            _mesh.Clear();
            _mesh.subMeshCount = _order.Count;  // (DrawMesh takes only parts there already are; at the end there are as many as needed)
            Drawing last = null;
            bool copying = false;
            if (_order.Count > 0)
            {
                _commands.GetTemporaryRT(HaloPicture, -1, -1, 0, FilterMode.Bilinear, RenderTextureFormat.DefaultHDR);
                _commands.SetRenderTarget(HaloPicture);
                _commands.ClearRenderTarget(false, true, UnityEngine.Color.clear);
                _commands.SetRenderTarget(Both, BuiltinRenderTextureType.CameraTarget);
            }
            for (int n = 0; n < _order.Count; n++)
            {
                Drawn d = _drawn[_order[n]];
                d.Light *= d.Look.Kind == Kind.Distortion || d.Look.Kind == Kind.Blur ? 1f : Gain;  // (those show what is behind them)
                Drawing look = d.Look;
                // What only darkens lies under what glows to set it off in the game's dim world: by Valheim's day it is a black streak.
                if (d.Dark <= 0f && (look.Blend == 5 || (look.Blend == 2 || look.Blend == 6) && d.Light < 0.02f))
                {
                    continue;
                }
                bool seesScreen = look.Kind == Kind.Distortion || look.Kind == Kind.Blur;
                if (look.Kind == Kind.Model)
                {
                    Model(d);
                    last = null;
                    continue;
                }
                int first = _indices.Count;
                Add(d);
                if (look == last && !seesScreen)
                {
                    Vector2Int part = _parts[_parts.Count - 1];
                    _parts[_parts.Count - 1] = new Vector2Int(part.x, _indices.Count - part.x);
                    continue;
                }
                last = look;
                if (seesScreen)
                {
                    if (!copying)  // (asked for twice, the first to be drawn sees an empty one)
                    {
                        _commands.GetTemporaryRT(ScreenCopy, -1, -1, 0, FilterMode.Bilinear, RenderTextureFormat.DefaultHDR);
                        copying = true;
                    }
                    _commands.Blit(BuiltinRenderTextureType.CameraTarget, ScreenCopy);
                    _commands.SetRenderTarget(Both, BuiltinRenderTextureType.CameraTarget);
                }
                _commands.DrawMesh(_mesh, Matrix4x4.identity, For(look), _parts.Count, Flat);
                _parts.Add(new Vector2Int(first, _indices.Count - first));
            }
            if (_order.Count > 0)
            {
                Halos();
            }
            _mesh.SetVertices(_at);
            _mesh.SetNormals(_normal);
            _mesh.SetTangents(_tangent);
            for (int i = 0; i < _data.Length; i++)
            {
                _mesh.SetUVs(i, _data[i]);
            }
            _mesh.subMeshCount = _parts.Count;
            for (int i = 0; i < _parts.Count; i++)
            {
                _mesh.SetIndices(_indices, _parts[i].x, _parts[i].y, MeshTopology.Triangles, i, false);
            }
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

        private void Add(in Drawn d)
        {
            switch (d.Look.Kind)
            {
                case Kind.Trail:
                    Trail(d);
                    return;
                case Kind.Distortion when d.Look.Round > 0:
                    Ball(d);
                    return;
            }
            int first = _at.Count;
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 - 0.5f, y = i / 2 - 0.5f;
                Point(d, V(d.At) + V(d.X) * x + V(d.Y) * y, x + 0.5f, 0.5f - y, V(d.Look.Kind == Kind.Line && i < 2 ? d.Color2 : d.Color), Math.Max(d.X.Length(), d.Y.Length()));
            }
            Quad(first, first + 1, first + 2, first + 3);
        }

        private void Quad(int a, int b, int c, int d)
        {
            _indices.Add(a);
            _indices.Add(c);
            _indices.Add(b);
            _indices.Add(b);
            _indices.Add(c);
            _indices.Add(d);
        }

        private void Point(in Drawn d, Vector3 at, float u, float v, Vector4 color, float size)
        {
            _at.Add(at);
            _normal.Add(-V(d.Z).normalized);
            Vector3 x = V(d.X).normalized;
            _tangent.Add(new Vector4(x.x, x.y, x.z, 1f));
            Vector2 In(Vec4 r) => new Vector2(r.X + r.Z * u, r.Y + r.W * v);
            Vector2 one = In(d.Uv1), two = In(d.Uv2), three = In(d.Uv3);
            _data[0].Add(color);
            _data[1].Add(new Vector4(one.x, one.y, two.x, two.y));
            _data[2].Add(new Vector4(three.x, three.y, d.Next.X, d.Next.Y));
            bool screen = d.Look.Kind == Kind.Distortion || d.Look.Kind == Kind.Blur;
            _data[3].Add(screen ? new Vector4(d.Strength, d.Radius) : V(d.Color1));
            _data[4].Add(screen ? new Vector4(d.At.X, d.At.Y, d.At.Z) : V(d.Color2));
            _data[5].Add(V(d.Color3));
            _data[6].Add(new Vector4(d.Light, d.Alpha, d.Fade, d.Cut));
            float half = size * 0.5f * d.Look.SoftSize;
            _data[7].Add(d.Look.Soft ? new Vector4(d.Nearer + half + d.Look.SoftMetres, Math.Max(half + 2f * d.Look.SoftMetres, 0.0001f), d.Next.Z, d.Dark) : new Vector4(d.Nearer, 0f, d.Next.Z, d.Dark));
        }

        private void Trail(in Drawn d)
        {
            int count = d.Trail.Count, first = _at.Count;
            if (count < 2)
            {
                return;
            }
            Vector3 eye = _camera.transform.position;
            for (int i = 0; i < count; i++)
            {
                TrailPoint p = d.Trail[i];
                Vector3 at = V(p.At), side = V(p.Side);
                if (side == Vector3.zero)
                {
                    side = Vector3.Cross(V(d.Trail[Math.Min(i + 1, count - 1)].At) - V(d.Trail[Math.Max(i - 1, 0)].At), at - eye).normalized;
                }
                // From its oldest end (0) to where it is now (1).
                float f = i / (count - 1f), seen = Math.Min(d.FadeIn > 0f ? Math.Min(1f, f / d.FadeIn) : 1f, d.FadeOut > 0f ? Math.Min(1f, (1f - f) / d.FadeOut) : 1f);
                float u = d.Uv1.X + (d.Uv1.Z > 0f ? (1f - f) * d.Uv1.Z : p.U);
                Vector4 color = V(d.Color);
                color.w = Mathf.Clamp01(color.w) * seen;
                Drawn flat = d;
                flat.Uv1 = new Vec4(u, d.Uv1.Y, 0f, d.Uv1.W);
                Point(flat, at - side * (d.Width / 2f), 0f, 0f, color, d.Width / 2f);
                Point(flat, at + side * (d.Width / 2f), 0f, 1f, color, d.Width / 2f);
                if (i > 0)
                {
                    int now = first + 2 * i;
                    Quad(now - 2, now - 1, now, now + 1);
                }
            }
        }

        /// <summary>A distortion in the shape of a ball, or of the half of one that faces its -Z.</summary>
        private void Ball(in Drawn d)
        {
            const int around = 16, rings = 6;
            int first = _at.Count, all = d.Look.Round == 2 ? rings * 2 : rings;
            for (int r = 0; r <= all; r++)
            {
                for (int a = 0; a <= around; a++)
                {
                    float up = r * Mathf.PI / 2f / rings, turn = a * 2f * Mathf.PI / around;
                    float x = Mathf.Sin(up) * Mathf.Cos(turn) / 2f, y = Mathf.Sin(up) * Mathf.Sin(turn) / 2f;
                    Point(d, V(d.At) + V(d.X) * x + V(d.Y) * y - V(d.Z) * (Mathf.Cos(up) / 2f), x + 0.5f, 0.5f - y, V(d.Color), d.X.Length());
                    if (r > 0 && a > 0)
                    {
                        int now = first + r * (around + 1) + a;
                        Quad(now - around - 2, now - around - 1, now - 1, now);
                    }
                }
            }
        }

        private void Model(in Drawn d)
        {
            if (!_models.TryGetValue(d.Look.Model, out Shaped model))
            {
                _models[d.Look.Model] = model = LoadModel(d.Look.Model);
            }
            if (model == null)
            {
                return;
            }
            _block.SetVector(Color, V(d.Color));
            _block.SetVector(Uv, V(d.Uv1));
            _block.SetVector(Next, new Vector4(d.Next.X, d.Next.Y, d.Next.Z, d.Dark));
            _block.SetVector(Much, new Vector4(d.Light, d.Alpha, d.Fade, d.Cut));
            var place = new Matrix4x4(V(d.X), V(d.Y), V(d.Z), new Vector4(d.At.X, d.At.Y, d.At.Z, 1f));
            Mesh mesh = d.Look.Pack > 0 ? Moved(d, model) : model.Mesh;
            for (int i = 0; i < model.Parts.Length; i++)
            {
                _commands.DrawMesh(mesh, place, Surface(d.Look, i, model.Parts[i]), i, Stone(d) ? Solid : Shape, _block);
            }
        }

        private Mesh Moved(in Drawn d, Shaped model)
        {
            if (!_poses.TryGetValue(d.Look.Pack, out Poses poses))
            {
                string file = Path.Combine(_folder, $"s{d.Look.Pack:D5}.poses");
                _poses[d.Look.Pack] = poses = File.Exists(file) ? new Poses(File.ReadAllBytes(file)) : null;
            }
            if (poses == null)
            {
                return model.Mesh;
            }
            Flver f = model.Shape;
            var bones = new (Vec3 By, Quat Turn)[f.Bones.Length];
            poses.Move(f.Bones, d.Look.Clip, d.Age, d.Look.Loops, bones);
            var at = new Vector3[f.At.Length];
            var normal = new Vector3[at.Length];
            var tangent = new Vector4[at.Length];
            for (int v = 0; v < at.Length; v++)
            {
                (Vec3 a, Vec3 n, Vec3 t) = (Vec3.Zero, Vec3.Zero, Vec3.Zero);
                for (int k = 4 * v; k < 4 * v + 4; k++)
                {
                    if (f.Weights[k] > 0f)
                    {
                        (Vec3 by, Quat turn) = bones[f.Holds[k]];
                        a += (by + turn * f.At[v]) * f.Weights[k];
                        n += turn * f.Normal[v] * f.Weights[k];
                        t += turn * f.Tangent[v] * f.Weights[k];
                    }
                }
                (at[v], normal[v], tangent[v]) = (V(a), V(n), new Vector4(t.X, t.Y, t.Z, 1f));
            }
            if (_moving == _moved.Count)
            {
                _moved.Add(new Mesh { name = "Elden Ring effect's model" });
            }
            Mesh mesh = _moved[_moving++];
            mesh.Clear();
            mesh.vertices = at;
            mesh.normals = normal;
            mesh.tangents = tangent;
            mesh.colors = model.Mesh.colors;
            mesh.uv = model.Mesh.uv;
            mesh.subMeshCount = model.Parts.Length;
            for (int i = 0; i < model.Parts.Length; i++)
            {
                mesh.SetTriangles(model.Parts[i].Triangles, i);
            }
            return mesh;
        }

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
            m.SetVector("_FxGlow", made == null || glow == null ? Vector4.zero : V(made.Glows));
            m.SetFloat("_FxCut", made?.Cut ?? 0f);
            Vec4 halo = made?.Halo ?? new Vec4(0f, 0f, 0f, -1f);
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
            m.SetInt("_Src", (int)(b == 1 ? BlendMode.One : b == 3 ? BlendMode.DstColor : BlendMode.SrcAlpha));
            m.SetInt("_Dst", (int)(b == 1 || b == 3 ? BlendMode.Zero : adds || b == 5 ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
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
        /// A catalyst's model made as Valheim's items are: its grip at the origin, its head along Z. The second part is its crystal.
        /// Null: it has none.
        /// </summary>
        internal static Mesh Held(string file)
        {
            var f = new Flver(File.ReadAllBytes(file));
            if (f.At.Length == 0)
            {
                return null;
            }
            // (The game's weapons point along their -Y.)
            Vector3 Ours(Vec3 v) => new Vector3(-v.X, -v.Z, -v.Y);
            Vector3[] at = Array.ConvertAll(f.At, Ours);
            var box = new Bounds(at[0], Vector3.zero);
            Array.ForEach(at, box.Encapsulate);
            // (The Crystal Staff's stands 0.7 m beside its own middle.)
            Vector3 aside = new Vector3(box.center.x, box.center.y, 0f);
            if (aside.magnitude > 0.3f)
            {
                at = Array.ConvertAll(at, p => p - aside);
            }
            var uv = new Vector2[at.Length];
            for (int i = 0; i < uv.Length; i++)
            {
                uv[i] = new Vector2(f.U[i], f.V[i]);
            }
            var mesh = new Mesh
            {
                name = Path.GetFileNameWithoutExtension(file), vertices = at, normals = Array.ConvertAll(f.Normal, Ours), uv = uv,
                tangents = Array.ConvertAll(f.Tangent, t => { Vector3 v = Ours(t); return new Vector4(v.x, v.y, v.z, 1f); }), subMeshCount = 2,
            };
            for (int part = 0; part < 2; part++)
            {
                var corners = new List<int>();
                foreach (Flver.Part p in f.Parts)
                {
                    if (p.Material.EndsWith("_crystal") == (part == 1))
                    {
                        corners.AddRange(p.Triangles);
                    }
                }
                corners.Reverse();  // (Unity's face the other way round)
                mesh.SetTriangles(corners, part);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        private Shaped LoadModel(int number)
        {
            string file = Path.Combine(_folder, $"s{number:D5}.flver");
            if (!File.Exists(file))
            {
                Debug.LogWarning("Eldenheim: the effects' model " + number + " is missing");
                return null;
            }
            var f = new Flver(File.ReadAllBytes(file));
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
            mesh.subMeshCount = f.Parts.Length;
            for (int i = 0; i < f.Parts.Length; i++)
            {
                mesh.SetTriangles(f.Parts[i].Triangles, i);
            }
            return new Shaped { Mesh = mesh, Parts = f.Parts, Shape = f };
        }

        private void Lights()
        {
            int n = 0;
            foreach (Drawn d in _drawn)
            {
                if (d.Look.Kind != Kind.Light)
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
                light.range = d.Radius;
                light.color = new Color(d.Color.X, d.Color.Y, d.Color.Z).gamma;
                light.intensity = d.Light * LightGain;
                if (n <= _lightAt.Length)
                {
                    _lightAt[n - 1] = new Vector4(d.At.X, d.At.Y, d.At.Z, Mathf.Max(d.Radius, 0.01f));
                    _lightColor[n - 1] = Color3(light.color.linear * light.intensity);
                }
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
