// The viewer's Unity side: plays the shots of a list in a bare scene and writes them out picture by picture.
// view.py makes the project, runs this and puts the pictures together.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Eldenheim;
using Eldenheim.Fx;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Vec3 = Eldenheim.Sim.Vec3;

public static class FxView
{
    private const int Width = 960, Height = 540;
    private const float Step = 1f / 30f;

    private sealed class Cue
    {
        public float From, Until, Speed, Gravity;
        public int Effect;
        public Vector3 At;
        public Quaternion Turn;
        public EffectPlayer Player;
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
        post.SetTexture("_Bloom", steps[1]);
        Graphics.Blit(from, to, post, 3);
        steps.ForEach(RenderTexture.ReleaseTemporary);
    }

    private static string Arg(string name)
    {
        string[] all = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(all, name);
        return i < 0 ? null : all[i + 1];
    }

    public static void Run()
    {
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
        sun.color = new Color(1f, 0.93f, 0.82f);
        sun.intensity = 1.1f;
        sun.shadows = LightShadows.Soft;
        RenderSettings.sun = sun;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.60f, 0.68f);
        RenderSettings.ambientEquatorColor = new Color(0.48f, 0.48f, 0.48f);
        RenderSettings.ambientGroundColor = new Color(0.32f, 0.30f, 0.27f);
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
        Thing(PrimitiveType.Cube, new Vector3(0f, -0.5f, 10f), new Vector3(60f, 1f, 60f), 0.42f);
        Thing(PrimitiveType.Capsule, new Vector3(0f, 0.9f, 0f), new Vector3(0.5f, 0.9f, 0.5f), 0.45f);  // the caster
        GameObject target = Thing(PrimitiveType.Capsule, Vector3.zero, new Vector3(0.6f, 1f, 0.6f), 0.45f);
        for (int i = -6; i <= 14; i++)
        {
            Thing(PrimitiveType.Cube, new Vector3(0f, 0.001f, i * 2f), new Vector3(60f, 0.004f, 0.03f), 0.2f);
            Thing(PrimitiveType.Cube, new Vector3((i - 4) * 2f, 0.001f, 10f), new Vector3(0.03f, 0.004f, 60f), 0.2f);
        }

        var camera = new GameObject("Camera").AddComponent<UnityEngine.Camera>();
        camera.enabled = false;
        camera.allowHDR = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.35f, 0.42f, 0.50f);
        camera.fieldOfView = 43f;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 200f;
        var hdr = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGBHalf);
        var ldr = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        camera.targetTexture = hdr;
        var post = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/FxViewPost.shader"));
        var draw = new FxDraw(folder, AssetDatabase.LoadAssetAtPath<Shader>("Assets/EldenheimFx.shader"), null);
        var picture = new Texture2D(Width, Height, TextureFormat.RGB24, false);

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
            // time effect x y z until [speed gravity yaw pitch]
            List<Cue> cues = lines.Skip(1).Select(l => new Cue
            {
                From = N(l, 0), Effect = (int)N(l, 1), At = new Vector3(N(l, 2), N(l, 3), N(l, 4)), Until = N(l, 5, 1000f),
                Speed = N(l, 6), Gravity = N(l, 7), Turn = Quaternion.Euler(N(l, 9), N(l, 8), 0f),
            }).ToList();
            draw.Playing.Clear();
            string frames = Path.Combine(into, name);
            Directory.CreateDirectory(few > 0 ? into : frames);
            int count = Mathf.RoundToInt(N(head, 1) / Step), most = 0;
            for (int i = 0; i < count; i++)
            {
                float t = i * Step;
                foreach (Cue c in cues.Where(c => t >= c.From - 0.001f))
                {
                    if (c.Player == null)
                    {
                        Fxr f = Load(c.Effect) ?? throw new Exception("no effect " + c.Effect);
                        draw.Playing.Add(c.Player = new EffectPlayer(f, Load, (uint)(c.Effect + 7)));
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
                if (few > 0 && (i + 1) * few / count == i * few / count)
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
            Debug.Log($"FXVIEW {name}: {count} pictures, at most {most} things drawn");
        }
    }
}
