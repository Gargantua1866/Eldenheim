using System.Collections.Generic;
using System.IO;
using Eldenheim.Sim;

namespace Eldenheim.Fx
{
    /// <summary>
    /// How the bones of an effect's models move (dragon heads, claws, wings): what EffectFiles made of the game's
    /// .anibnd, every bone in the model's space and its size, 30 times a second.
    /// </summary>
    public sealed class Poses
    {
        private const int Each = 10;
        private readonly Dictionary<string, int> _bones = new Dictionary<string, int>();
        private readonly Dictionary<int, float[]> _clips = new Dictionary<int, float[]>();

        public Poses(byte[] file)
        {
            using (var r = new BinaryReader(new MemoryStream(file)))
            {
                int bones = r.ReadInt32();
                for (int i = 0; i < bones; i++)
                {
                    _bones[r.ReadString()] = i;
                }
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    int clip = r.ReadInt32();
                    var v = new float[r.ReadInt32() * bones * Each];
                    for (int i = 0; i < v.Length; i++)
                    {
                        v[i] = r.ReadSingle();
                    }
                    _clips[clip] = v;
                }
            }
        }

        /// <summary>
        /// Moves a model's bones as they are this far into a clip: what each makes of a place in the still model, as three rows (the place it goes to: each row with (x, y, z, 1)).
        /// </summary>
        public void Move(Flver.Bone[] bones, int clip, float seconds, bool loops, Vec4[] into)
        {
            _clips.TryGetValue(clip, out float[] v);
            int size = _bones.Count * Each, last = v == null ? 0 : v.Length / size - 1;
            float frame = last <= 0 ? 0f : loops ? seconds * 30f % last : F.Min(seconds * 30f, last);
            int a = (int)frame, b = a < last ? a + 1 : a;
            for (int i = 0; i < bones.Length; i++)
            {
                if (v == null || !_bones.TryGetValue(bones[i].Name, out int k))
                {
                    int of = bones[i].Parent;
                    for (int row = 0; row < 3; row++)
                    {
                        into[3 * i + row] = of >= 0 && of < i ? into[3 * of + row] : new Vec4(row == 0 ? 1f : 0f, row == 1 ? 1f : 0f, row == 2 ? 1f : 0f, 0f);
                    }
                    continue;
                }
                int p = a * size + k * Each, q = b * size + k * Each;
                Vec3 Between(int o) => new Vec3(v[p + o], v[p + o + 1], v[p + o + 2]) * (1f - (frame - a)) + new Vec3(v[q + o], v[q + o + 1], v[q + o + 2]) * (frame - a);
                Quat turn = Quat.Lerp(new Quat(v[p + 3], v[p + 4], v[p + 5], v[p + 6]), new Quat(v[q + 3], v[q + 4], v[q + 5], v[q + 6]), frame - a), still = bones[i].Turn.Inverse();
                Vec3 at = Between(0), large = Between(7), x = Vec3.Zero, y = Vec3.Zero, z = Vec3.Zero;
                Vec3 To(Vec3 way)
                {
                    Vec3 own = still * way;
                    return turn * new Vec3(own.X * large.X, own.Y * large.Y, own.Z * large.Z);
                }
                (x, y, z) = (To(new Vec3(1f, 0f, 0f)), To(Vec3.UnitY), To(Vec3.UnitZ));
                at -= To(bones[i].At);
                into[3 * i] = new Vec4(x.X, y.X, z.X, at.X);
                into[3 * i + 1] = new Vec4(x.Y, y.Y, z.Y, at.Y);
                into[3 * i + 2] = new Vec4(x.Z, y.Z, z.Z, at.Z);
            }
        }
    }
}
