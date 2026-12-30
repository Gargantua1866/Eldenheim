// The viewer's Unity side: plays the shots of a list in a bare scene and writes them out picture by picture.
// view.py makes the project, runs this and puts the pictures together.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Eldenheim;
using Eldenheim.Anim;
using Eldenheim.Fx;
using Eldenheim.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using Vec3 = Eldenheim.Sim.Vec3;

public static class FxView
{
    private const int Width = 960, Height = 540;
    private const float Step = 1f / 30f;
    private static readonly int[] After = { 1, 5, 11, 20, 36 };

    private sealed class Cue
    {
        public float From, Until, Speed, Gravity, Blue, Thick, Dark;
        public int Effect;
        public Vector3 At;
        public Quaternion Turn;
        public EffectPlayer Player;
    }

    /// <summary>A bare field with someone ahead (as far as the shot says), for spells to be cast on.</summary>
    private sealed class Field : IStage
    {
        public Clips Clips;
        public SimPlayer Caster;
        public Vector3 Target;
        public readonly ErPose Pose;
        public readonly List<string> Told = new List<string>();
        public int Struck, Paid;
        private float Lift;

        public Field(Clips clips)
        {
            Clips = clips;
            Pose = new ErPose(clips.Bones.Length);
        }

        private static Vec3 V(Vector3 v) => new Vec3(v.x, v.y, v.z);
        private static Vec3 Ours(Vec3 v) => new Vec3(-v.X, v.Y, v.Z);  // (the simulation's axes, as Eldenheim's Space has them)
        public Vec3 Feet => Ours(Caster.Pos);
        public Quat Facing => Quat.Look(Ours(Caster.Facing()), Vec3.UnitY);
        public Vec3 Aim(Vec3 from) => V(Target);
        public float Pitch => 0f;
        public Vec3? Locked => V(Target);
        public System.Func<Vec3?> Keep(Vec3 at) => () => V(Target);
        public Vec3? Nearest(Vec3 to, float range, Vec3 from = default, Vec3 way = default, float off = 30f) => V(Target).Distance(to) <= range ? V(Target) : (Vec3?)null;
        public Vec3? Ahead(Vec3 from, Vec3 way, float range) => Nearest(from, range);
        public float Ground(Vec3 at) => 0f;

        public void Sample()
        {
            Clip clip = Caster.State == StateKind.Act ? Clips.Get(Caster.Act.Id.Def().Source) : null;
            if (clip != null)
            {
                Clips.Sample(clip, Caster.Act.F, false, Pose);
            }
            else
            {
                Pose.CopyFrom(Clips.Rest);
            }
            Vector3 root = Pose.Pos[Clips.Bone("RootPos")];
            Lift = clip != null ? Caster.Act.Id.Def().Lifted(Caster.Act.F) : 0f;
            for (int i = 0; i < Pose.Pos.Length; i++)
            {
                Pose.Pos[i] -= new Vector3(root.x, -Lift, root.z);
            }
        }

        /// <summary>(The clips hold only some bones' places: those between are laid on the way from the hips to the head.)</summary>
        private bool Bone(string name, out Vec3 at, out Quat turn)
        {
            bool there = Still(name, out at, out turn);
            (at, turn) = (Feet + Facing * at, Facing * turn);
            return there;
        }

        private bool Still(string name, out Vec3 at, out Quat turn)
        {
            int i = Clips.Bone(name);
            if (i < 0)
            {
                bool tracked = Eldenheim.Fx.Caster.Track(Spells.Cast(Caster.Act.Id), name, Caster.Act.F, out at, out turn);
                at += Vec3.UnitY * Lift;
                return tracked;
            }
            Quaternion q = Pose.Rot[i];
            turn = new Quat(q.x, q.y, q.z, q.w);
            int up = Array.IndexOf(new[] { "Pelvis", "Spine", "Spine1", "Spine2", "Neck" }, name);
            at = V(up >= 0 ? Vector3.Lerp(Pose.Pos[Clips.Bone("Pelvis")], Pose.Pos[Clips.Bone("Head")], up / 5f)
                : name.EndsWith("_Forearm") ? Pose.Pos[Clips.Bone(name.Substring(0, 2) + "Hand")] : Pose.Pos[i]);
            return true;
        }

        public bool Point(int id, out Vec3 at, out Quat turn)
        {
            (at, turn) = (Vec3.Zero, Quat.Identity);
            FxPoint p;
            if (id >= 10000)
            {
                Catalyst c = Held(Spells.Get(Caster.Casting).Sorcery);
                Bone(id >= 20000 ? "L_Weapon" : "R_Weapon", out Vec3 hand, out Quat held);
                if (!c.Points.TryGetValue(id % 10000, out p))
                {
                    p = new FxPoint { Forward = Vec3.UnitZ, Up = Vec3.UnitY };
                }
                Eldenheim.Fx.Caster.Place(p, hand, held * Eldenheim.Fx.Caster.InHand(id >= 20000), out at, out turn);
                return true;
            }
            if (!Spells.Body.TryGetValue(id, out List<FxPoint> points))
            {
                Told.Add("no point " + id);
                return false;
            }
            p = points[0];
            Vec3 bone = Feet;
            Quat turned = Facing;
            if (p.Bone != null && !Bone(p.Bone, out bone, out turned))
            {
                Told.Add("no bone " + p.Bone + " (point " + id + ")");
                return false;
            }
            Eldenheim.Fx.Caster.Place(p, bone, turned, out at, out turn);
            return true;
        }

        public bool Wall(Vec3 from, Vec3 to, out Vec3 at, out Vec3 normal)
        {
            (at, normal) = (to, Vec3.UnitY);
            if (from.Y <= 0f || to.Y > 0f)
            {
                return false;
            }
            at = from + (to - from) * (from.Y / (from.Y - to.Y));
            return true;
        }

        public bool Strike(Flying shot, Vec3 from, Vec3 to)
        {
            Vec3 way = to - from, body = V(Target);
            float t = way.LengthSquared() < 1e-8f ? 0f : Mathf.Clamp01((body - from).Dot(way) / way.LengthSquared());
            Vec3 apart = body - (from + way * t);
            apart.Y = Mathf.Max(0f, Mathf.Abs(apart.Y) - 0.6f);
            bool again = !shot.Met.TryGetValue(this, out float when) || shot.Again > 0f && shot.Now - when >= shot.Again;
            if (apart.Length() > shot.Radius + 0.35f || !again)
            {
                return false;
            }
            shot.Met[this] = shot.Now;
            shot.MetAt = from + way * t;
            Struck += Spells.Attacks.ContainsKey(shot.Attack) ? 1 : 0;
            return true;
        }

        public void Swing(int attack, object swing, List<(Vec3 A, Vec3 B, float Radius)> where) => Told.Add($"swings {attack} ({where.Count})");
        public void Affect(int effect) => Told.Add("effect " + effect);
        public void Pay(bool more, float seconds) => Paid++;
        public void Sound(int id, Vec3 at, Func<Vec3?> on = null)
        {
        }

        public void Shake(int id)
        {
        }

        public void Born(Flying shot)
        {
        }

        public void Burst(Flying shot, float radius)
        {
        }
    }

    private static string Data => Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(Arg("-fx"))));

    /// <summary>The Astrologer's Staff or the Finger Seal.</summary>
    private static Catalyst Held(bool staff) => Array.Find(Spells.Catalysts, c => c.Id == (staff ? 33130000 : 34000000));

    private static void LoadSpells()
    {
        ErData.Load(Path.Combine(Data, "eldenheim_data.bin"));
        Spells.Load(File.ReadAllBytes(Path.Combine(Data, "spells", "spells.bin")));
    }

    /// <summary>The shots of whole spells: from the side, someone 8 m ahead.</summary>
    public static void List()
    {
        LoadSpells();
        string only = Arg("-only");
        File.WriteAllLines(Arg("-out"), Spells.Ordered.Where(s => only == "all" || only.Split(',').Contains(s.Id.ToString()))
            .Select(s => $"shot {s.Id} 5 7.5 3.2 -3.5 0 1.3 4 8\ncast {s.Id}"));
    }

    /// <summary>The effects' shader as the mod loads it, for each way of drawing Valheim can be started with.</summary>
    public static void Bundle()
    {
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[]
        {
            UnityEngine.Rendering.GraphicsDeviceType.Direct3D11, UnityEngine.Rendering.GraphicsDeviceType.Direct3D12, UnityEngine.Rendering.GraphicsDeviceType.Vulkan,
        });
        Directory.CreateDirectory(Arg("-out"));
        BuildPipeline.BuildAssetBundles(Arg("-out"), new[] { new AssetBundleBuild { assetBundleName = "eldenheimfx", assetNames = new[] { "Assets/EldenheimFx.shader", "Assets/EldenheimUnseen.shader", "Assets/EldenheimSheen.shader" } } },
            BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64);
    }

    public static void Setup()
    {
        PlayerSettings.colorSpace = ColorSpace.Linear;
        AssetDatabase.SaveAssets();
    }

    /// <summary>Valheim's bloom (as many steps as its radius of 5 gives), then the rest of FxViewPost.</summary>
    private static void Finish(RenderTexture from, RenderTexture to, Material post)
    {
        var steps = new List<RenderTexture> { RenderTexture.GetTemporary(from.width / 2, from.height / 2, 0, from.format) };
        Graphics.Blit(from, steps[0], post, 0);
        for (int n = (int)(Mathf.Log(steps[0].height, 2f) + 5f - 8f); n > 0; n--)
        {
            RenderTexture last = steps[steps.Count - 1];
            steps.Add(RenderTexture.GetTemporary(last.width / 2, last.height / 2, 0, from.format));
            Graphics.Blit(last, steps[steps.Count - 1], post, 1);
        }
        for (int i = steps.Count - 1; i > 1; i--)
        {
            Graphics.Blit(steps[i], steps[i - 1], post, 2);
        }
        post.SetTexture("_Bloom", Arg("-bloom") != null ? steps[1] : Texture2D.blackTexture);
        Graphics.Blit(from, to, post, 3);
        steps.ForEach(RenderTexture.ReleaseTemporary);
    }

    private static void Measure(Func<int, Fxr> load, string name, Field field, Caster caster, FxDraw draw, UnityEngine.Camera camera, BlockLevel level)
    {
        const int second = 60;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var costs = new List<(double Play, double Draw, double Show, int Things, int Draws)>();
        var one = new Texture2D(1, 1, TextureFormat.RGBAHalf, false);
        double Took()
        {
            double ms = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            return ms;
        }
        int pieces = Caster.Effects(Spells.Get(field.Caster.Spell)).Select(load).Where(f => f != null).Sum(f => draw.Prepare(f, load).Count());
        double prepared = watch.Elapsed.TotalMilliseconds;
        for (int i = 0; i < 9 * second; i++)
        {
            SimPlayer p = field.Caster;
            var b = new Button { Pressed = i == 0, Held = i < 1.5f * second };
            p.Stamina = 100f;
            p.Step(p.CastsLeft ? new Eldenheim.Sim.Input { Guard = b } : new Eldenheim.Sim.Input { Light = b }, level, null, false);
            field.Sample();
            watch.Restart();
            caster.Update(1f / second, p.State == StateKind.Act && SimPlayer.IsCast(p.Act.Id), p.Act.Id, p.Act.F, p.Casting);
            draw.Playing.Clear();
            draw.Playing.AddRange(caster.Playing);
            double play = Took();
            draw.Show(camera);
            double show = Took();
            camera.Render();
            RenderTexture.active = camera.targetTexture;
            one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);  // (waits for the graphics card)
            costs.Add((play, show, Took(), draw.Count, draw.Draws));
        }
        double Busiest(Func<(double Play, double Draw, double Show, int Things, int Draws), double> of) =>
            Enumerable.Range(0, costs.Count / 15 - 3).Max(n => costs.Skip(n * 15).Take(second).Average(of));
        Debug.Log(string.Format(CultureInfo.InvariantCulture, "FXVIEW TIME {0} | {1} | all {2:F1} | play {3:F1} | mesh {4:F1} | gpu {5:F1} | worst {6:F1} | things {7} | draws {8} | prepared in {9:F0} ({10})", name, Spells.Get(field.Caster.Casting)?.Name,
            Busiest(c => c.Play + c.Draw + c.Show), Busiest(c => c.Play), Busiest(c => c.Draw), Busiest(c => c.Show), costs.Skip(5).Max(c => c.Play + c.Draw + c.Show), costs.Max(c => c.Things), costs.Max(c => c.Draws), prepared, pieces));
    }

    private static string Arg(string name)
    {
        string[] all = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(all, name);
        return i < 0 ? null : all[i + 1];
    }

    /// <summary>What each whole spell costs a frame, at the game's own size and pace: the worst and the mean of its busiest second.</summary>
    public static void Time() => Run();

    public static void Run()
    {
        bool timing = Arg("-executeMethod").EndsWith(".Time");
        // (Unity says what is wrong with a mesh only as a warning, and thousands of them went by unread once.)
        var wrong = new HashSet<string>();
        Application.logMessageReceived += (told, trace, type) =>
        {
            if (type != LogType.Log && wrong.Add(told.Substring(0, Math.Min(told.Length, 24))))
            {
                Debug.Log("FXVIEW WRONG: " + told);
            }
        };
        string folder = Arg("-fx"), into = Arg("-out");
        ShaderUtil.allowAsyncCompilation = false;  // (else the first pictures are of stand-ins)
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var effects = new Dictionary<int, Fxr>();
        Fxr Load(int id)
        {
            string file = Path.Combine(folder, $"f{id:D9}.fxr");
            return effects.TryGetValue(id, out Fxr f) ? f : effects[id] = File.Exists(file) ? new Fxr(File.ReadAllBytes(file)) : null;
        }

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.transform.rotation = Quaternion.Euler(40f, 140f, 0f);
        // Valheim's Meadows on a clear day, or at night.
        bool night = Arg("-night") != null;
        sun.color = night ? new Color(0.36f, 0.38f, 0.49f) : new Color(1f, 0.77f, 0.48f);
        sun.intensity = night ? 1f : 1.7f;
        sun.shadows = LightShadows.Soft;
        RenderSettings.sun = sun;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = night ? new Color(0.36f, 0.37f, 0.49f) : new Color(0.46f, 0.57f, 0.71f);
        GameObject Thing(PrimitiveType type, Vector3 at, Vector3 size, float grey)
        {
            GameObject g = GameObject.CreatePrimitive(type);
            g.transform.position = at;
            g.transform.localScale = size;
            var m = new Material(Shader.Find("Standard")) { color = new Color(grey, grey, grey * 0.95f) };
            m.SetFloat("_Glossiness", 0.1f);
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }
        // The first staff or seal, in Unity's plain material as Valheim's staffs are.
        void Hold(GameObject hand, bool staff) => Wield(hand, Held(staff));
        void Wield(GameObject hand, Catalyst c)
        {
            var like = new Material(Shader.Find("Standard"));
            like.EnableKeyword("_EMISSION");
            like.EnableKeyword("_NORMALMAP");
            (hand.GetComponent<MeshFilter>().sharedMesh, hand.GetComponent<Renderer>().sharedMaterials) = FxDraw.Held(Path.Combine(Data, "spells", "catalysts", c.Model), like, Shader.Find("Eldenheim/Sheen"));
        }
        Thing(PrimitiveType.Cube, new Vector3(0f, -0.5f, 10f), new Vector3(60f, 1f, 60f), 0.3f);
        GameObject self = Thing(PrimitiveType.Capsule, new Vector3(0f, 0.9f, 0f), new Vector3(0.5f, 0.9f, 0.5f), 0.45f);  // the caster
        GameObject target = Thing(PrimitiveType.Capsule, Vector3.zero, new Vector3(0.6f, 1f, 0.6f), 0.45f);
        for (int i = -6; i <= 14; i++)
        {
            Thing(PrimitiveType.Cube, new Vector3(0f, 0.001f, i * 2f), new Vector3(60f, 0.004f, 0.03f), 0.2f);
            Thing(PrimitiveType.Cube, new Vector3((i - 4) * 2f, 0.001f, 10f), new Vector3(0.03f, 0.004f, 60f), 0.2f);
        }

        var camera = new GameObject("Camera").AddComponent<UnityEngine.Camera>();
        camera.enabled = false;
        camera.allowHDR = true;
        camera.renderingPath = RenderingPath.DeferredShading;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = night ? new Color(0.03f, 0.04f, 0.07f) : new Color(0.35f, 0.42f, 0.50f);
        camera.fieldOfView = 43f;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 200f;
        var hdr = new RenderTexture(timing ? 1920 : Width, timing ? 1080 : Height, 24, RenderTextureFormat.ARGBHalf);
        var ldr = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        camera.targetTexture = hdr;
        var post = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/FxViewPost.shader"));
        var draw = new FxDraw(folder, AssetDatabase.LoadAssetAtPath<Shader>("Assets/EldenheimFx.shader"), null);
        var picture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        if (Arg("-catalysts") != null)
        {
            // Each staff upright, a seal three times as large, in rows as Spells.Catalysts has them.
            LoadSpells();
            for (int i = 0; i < Spells.Catalysts.Length; i++)
            {
                GameObject one = Thing(PrimitiveType.Cube, new Vector3(i % 14 * 0.42f - 2.75f, i < 14 ? 3.3f : 1.5f, 4f), Vector3.one * (Spells.Catalysts[i].Staff ? 1f : 4f), 1f);
                one.transform.rotation = Quaternion.LookRotation(Vector3.up, Vector3.back);
                Wield(one, Spells.Catalysts[i]);
            }
            sun.transform.rotation = Quaternion.Euler(35f, 25f, 0f);
            camera.transform.SetPositionAndRotation(new Vector3(0f, 2.4f, -1.2f), Quaternion.identity);
            camera.Render();
            Finish(hdr, ldr, post);
            RenderTexture.active = ldr;
            picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            File.WriteAllBytes(Path.Combine(into, "catalysts.png"), picture.EncodeToPNG());
            // And the heads of those asked for, from near by.
            foreach (Catalyst c in Spells.Catalysts.Where(c => (Arg("-only") ?? "").Split(',').Contains(c.Id.ToString())))
            {
                GameObject one = Thing(PrimitiveType.Cube, new Vector3(100f, 3f, 0f), Vector3.one * (c.Staff ? 1f : 1.5f), 1f);
                one.transform.rotation = Quaternion.LookRotation(Vector3.up, Vector3.back);
                Wield(one, c);
                Bounds held = one.GetComponent<Renderer>().bounds;
                camera.transform.position = new Vector3(held.center.x, held.max.y - 0.13f, held.center.z - 0.55f);
                camera.Render();
                Finish(hdr, ldr, post);
                RenderTexture.active = ldr;
                picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                File.WriteAllBytes(Path.Combine(into, c.Id + ".png"), picture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(one);
            }
            return;
        }
        Clips clips = null;
        var body = new Dictionary<string, GameObject>();
        var level = BlockLevel.Arena();

        int few = int.Parse(Arg("-few")), all = 0;  // so many pictures of each shot, all in one row of numbers, in place of every one
        foreach (string shot in string.Concat(File.ReadAllLines(Arg("-shots")).Select(l => "\n" + l.Split('#')[0])).Split(new[] { "\nshot " }, StringSplitOptions.None).Skip(1))
        {
            List<string[]> lines = shot.Split('\n').Select(l => l.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)).Where(l => l.Length > 0).ToList();
            float N(string[] l, int i, float missing = 0f) => i < l.Length ? float.Parse(l[i], CultureInfo.InvariantCulture) : missing;
            string[] head = lines[0];
            string name = head[0];
            camera.transform.position = new Vector3(N(head, 2), N(head, 3), N(head, 4));
            camera.transform.LookAt(new Vector3(N(head, 5), N(head, 6), N(head, 7)));
            target.transform.position = new Vector3(0f, 1f, N(head, 8, -100f));
            // time effect x y z until [speed gravity yaw pitch blue thick dark]
            Field field = null;
            float hold = 1.5f;
            Caster caster = null;
            if (lines.Count > 1 && lines[1][0] == "cast")
            {
                if (clips == null)
                {
                    LoadSpells();
                    clips = Clips.Load(Path.Combine(Data, "spells", "anims.bin"));
                    foreach (string b in new[] { "Head", "Pelvis", "R_Hand", "L_Hand", "R_Foot", "L_Foot", "R_Weapon" })
                    {
                        body[b] = Thing(PrimitiveType.Cube, Vector3.zero, b == "R_Weapon" ? Vector3.one : Vector3.one * (b == "Pelvis" ? 0.3f : b == "Head" ? 0.2f : 0.12f), 0.3f);
                    }
                    self.SetActive(false);
                }
                int spell = (int)N(lines[1], 1);
                hold = lines[1].Length > 2 ? N(lines[1], 2) : hold;
                bool left = ErData.Action(Spells.CastId(Spells.Get(spell).Motion, 0, SimPlayer.Launch)) == null;
                field = new Field(clips) { Target = target.transform.position, Caster = new SimPlayer(Vec3.Zero) { Spell = spell, CastsRight = !left, CastsLeft = left, Grip = lines[1].Length > 3 ? Grip.TwoHandRight : Grip.OneHand } };  // (a fourth word: in both hands)
                caster = new Caster(field, Load, 1);
                Hold(body["R_Weapon"], !left);
                lines.RemoveAt(1);
            }
            List<Cue> cues = lines.Skip(1).Select(l => new Cue
            {
                From = N(l, 0), Effect = (int)N(l, 1), At = new Vector3(N(l, 2), N(l, 3), N(l, 4)), Until = N(l, 5, 1000f),
                Speed = N(l, 6), Gravity = N(l, 7), Turn = Quaternion.Euler(N(l, 9), N(l, 8), 0f), Blue = N(l, 10), Thick = N(l, 11, 1f), Dark = N(l, 12),
            }).ToList();
            draw.Playing.Clear();
            string frames = Path.Combine(into, name);
            Directory.CreateDirectory(few > 0 ? into : frames);
            if (timing)
            {
                Measure(Load, name, field, caster, draw, camera, level);
                continue;
            }
            int count = Mathf.RoundToInt(N(head, 1) / Step), most = 0, paidAt = -1, had = all;
            for (int i = 0; i < count; i++)
            {
                float t = i * Step;
                if (caster != null)
                {
                    SimPlayer p = field.Caster;
                    for (int tick = 0; tick < 2; tick++)
                    {
                        // Its button is down for the first second and a half (or as long as the shot says), so what can be charged is.
                        var b = new Button { Pressed = i == 0 && tick == 0, Held = t < hold };
                        p.Stamina = 100f;
                        p.Step(p.CastsLeft ? new Eldenheim.Sim.Input { Guard = b } : new Eldenheim.Sim.Input { Light = b }, level, null, false);
                    }
                    field.Sample();
                    caster.Update(Step, p.State == StateKind.Act && SimPlayer.IsCast(p.Act.Id), p.Act.Id, p.Act.F, p.Casting);
                    draw.Playing.Clear();
                    draw.Playing.AddRange(caster.Playing);
                    foreach (KeyValuePair<string, GameObject> b in body)
                    {
                        int bone = clips.Bone(b.Key);
                        var facing = new Quaternion(field.Facing.X, field.Facing.Y, field.Facing.Z, field.Facing.W);
                        // (The staff's model lies along its Z: as Controller.CatalystRotation.)
                        Quaternion held = b.Key == "R_Weapon" ? Quaternion.LookRotation(Vector3.up, Vector3.forward) : Quaternion.identity;
                        b.Value.transform.SetPositionAndRotation(new Vector3(field.Feet.X, field.Feet.Y, field.Feet.Z) + facing * field.Pose.Pos[bone], facing * field.Pose.Rot[bone] * held);
                    }
                }
                foreach (Cue c in cues.Where(c => t >= c.From - 0.001f))
                {
                    if (c.Player == null)
                    {
                        Fxr f = Load(c.Effect) ?? throw new Exception("no effect " + c.Effect);
                        draw.Playing.Add(c.Player = new EffectPlayer(f, Load, (uint)(c.Effect + 7)) { Blue = c.Blue, Thick = c.Thick, Dark = c.Dark });
                    }
                    if (t >= c.Until - 0.001f)
                    {
                        c.Player.Stop();
                    }
                    float s = Math.Min(t, c.Until) - c.From;
                    Vector3 at = c.At + c.Turn * Vector3.forward * (c.Speed * s) + Vector3.down * (c.Gravity * s * s / 2f);
                    c.Player.At = new Vec3(at.x, at.y, at.z);
                    c.Player.Turn = new Quat(c.Turn.x, c.Turn.y, c.Turn.z, c.Turn.w);
                    c.Player.Update(i == 0 ? 0f : Step);
                }
                // Those after it goes off (-fired), or so many over the whole.
                paidAt = paidAt < 0 && field != null && field.Paid > 0 ? i : paidAt;
                if (Arg("-fired") != null ? !After.Any(a => i == Math.Min(count - 1, (paidAt < 0 ? 10000 : paidAt) + a)) && !(i == count - 1 && paidAt < 0) : few > 0 && (i + 1) * few / count == i * few / count)
                {
                    continue;
                }
                draw.Show(camera);
                most = Math.Max(most, draw.Count);
                camera.Render();
                Finish(hdr, ldr, post);
                RenderTexture.active = ldr;
                picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                File.WriteAllBytes(few > 0 ? Path.Combine(into, $"{all++:D5}.png") : Path.Combine(frames, $"{i:D4}.png"), picture.EncodeToPNG());
            }
            for (; Arg("-fired") != null && all < had + After.Length; all++)
            {
                File.WriteAllBytes(Path.Combine(into, $"{all:D5}.png"), picture.EncodeToPNG());
            }
            Debug.Log($"FXVIEW {name}: {count} pictures, at most {most} things drawn" + (field == null ? ""
                : $"; {Spells.Get(field.Caster.Casting)?.Name}: paid {field.Paid}, struck {field.Struck}, {string.Join(", ", field.Told.Distinct().Take(8))}"));
        }
    }
}
