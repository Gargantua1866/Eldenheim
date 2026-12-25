using System.Collections.Generic;
using System.IO;
using Eldenheim.Sim;

namespace Eldenheim.Fx
{
    /// <summary>
    /// How the bones of an effect's models move (dragon heads, claws, wings): what EffectFiles made of the game's
    /// .anibnd, every bone in the model's space, 30 times a second.
    /// </summary>
    public sealed class Poses
    {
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
                    var v = new float[r.ReadInt32() * bones * 7];
                    for (int i = 0; i < v.Length; i++)
                    {
                        v[i] = r.ReadSingle();
                    }
                    _clips[clip] = v;
                }
            }
        }

        /// <summary>Moves a model's bones as they are this far into a clip: each one's way from its place in the still model.</summary>
        public void Move(Flver.Bone[] bones, int clip, float seconds, bool loops, (Vec3 By, Quat Turn)[] into)
        {
            _clips.TryGetValue(clip, out float[] v);
            int size = _bones.Count * 7, last = v == null ? 0 : v.Length / size - 1;
            float frame = last <= 0 ? 0f : loops ? seconds * 30f % last : F.Min(seconds * 30f, last);
            int a = (int)frame, b = a < last ? a + 1 : a;
            for (int i = 0; i < bones.Length; i++)
            {
                if (v == null || !_bones.TryGetValue(bones[i].Name, out int k))
                {
                    into[i] = bones[i].Parent >= 0 && bones[i].Parent < i ? into[bones[i].Parent] : (Vec3.Zero, Quat.Identity);
                    continue;
                }
                int p = a * size + k * 7, q = b * size + k * 7;
                Vec3 at = new Vec3(v[p], v[p + 1], v[p + 2]) * (1f - (frame - a)) + new Vec3(v[q], v[q + 1], v[q + 2]) * (frame - a);
                Quat turn = Quat.Lerp(new Quat(v[p + 3], v[p + 4], v[p + 5], v[p + 6]), new Quat(v[q + 3], v[q + 4], v[q + 5], v[q + 6]), frame - a) * bones[i].Turn.Inverse();
                into[i] = (at - turn * bones[i].At, turn);
            }
        }
    }
}
