using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Quaternion = System.Numerics.Quaternion;
using Vector3 = System.Numerics.Vector3;
using System.Text;
using Eldenheim.Sim;

/// <summary>
/// How high Valheim's body is in the spells' clips, as Eldenheim.Anim's Clips and Retarget draw it: the game's own turns on
/// Valheim's bones (their lengths and places standing measured in its player prefab, in metres).
/// </summary>
internal sealed class Bodies
{
    private readonly string[] _bones;
    private readonly Vector3[] _rest;
    private readonly Quaternion[] _still;
    private readonly int[] _placed;
    private readonly Dictionary<string, (int Frames, short[] Turns, float[] Places)> _clips = new();

    public Bodies(string file, float twoHandLift)
    {
        using var r = new BinaryReader(File.OpenRead(file));
        string Name(int n) => Encoding.ASCII.GetString(r.ReadBytes(n));
        Vector3 Place() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        r.ReadBytes(8);
        (_bones, int clips) = (new string[r.ReadInt32()], r.ReadInt32());
        for (int i = 0; i < _bones.Length; i++)
        {
            _bones[i] = Name(r.ReadByte());
        }
        (_rest, _still) = (new Vector3[_bones.Length], new Quaternion[_bones.Length]);
        for (int i = 0; i < _bones.Length; i++)
        {
            (_rest[i], _still[i]) = (Place(), new Quaternion(Place(), r.ReadSingle()));
        }
        _placed = Enumerable.Range(0, r.ReadInt32()).Select(_ => (int)r.ReadUInt16()).ToArray();
        for (; clips > 0; clips--)
        {
            string name = Name(r.ReadByte());
            r.ReadSingle();
            int frames = r.ReadInt32(), turns = 4 * _bones.Length, places = 3 * _placed.Length;
            var clip = (frames, new short[frames * turns], new float[frames * places]);
            for (int f = 0; f < frames; f++)
            {
                Buffer.BlockCopy(r.ReadBytes(2 * turns), 0, clip.Item2, 2 * f * turns, 2 * turns);
                Buffer.BlockCopy(r.ReadBytes(4 * places), 0, clip.Item3, 4 * f * places, 4 * places);
            }
            for (int y = 1; name.Length > 8 && name.Substring(4, 3) == "_14" && y < clip.Item3.Length; y += 3)
            {
                clip.Item3[y] += twoHandLift;
            }
            _clips[name] = clip;
        }
    }

    public int Frames(string clip) => clip != null && _clips.TryGetValue(clip, out var c) ? c.Frames : 0;

    /// <summary>How low and how high the body reaches, and its hips, over the ground (m), without what lifts the whole of it.</summary>
    public (float Low, float High, float Hips) At(string clip, float frame)
    {
        (int frames, short[] turns, float[] places) = _clips[clip];
        int at = Math.Clamp((int)frame, 0, frames - 1), pelvis = Array.IndexOf(_bones, "Pelvis");
        // How a direction of the still body's goes with this bone.
        Vector3 With(string bone, Vector3 way)
        {
            int b = Array.IndexOf(_bones, bone), k = 4 * (at * _bones.Length + b);
            return Vector3.Transform(way, Quaternion.Normalize(new Quaternion(turns[k], turns[k + 1], turns[k + 2], turns[k + 3])) * Quaternion.Inverse(_still[b]));
        }
        float Rise(string from, string to, float length) => With(from, Vector3.Normalize(_rest[Array.IndexOf(_bones, to)] - _rest[Array.IndexOf(_bones, from)])).Y * length;
        float hips = places[3 * (at * _placed.Length + Array.IndexOf(_placed, pelvis)) + 1] * HipsStand / _rest[pelvis].Y;
        float neck = hips + Rise("Pelvis", "Spine", 0.114f) + Rise("Spine", "Spine1", 0.285f) + Rise("Spine1", "Spine2", 0.143f) + Rise("Spine2", "Neck", 0.152f);
        float head = neck + Rise("Neck", "Head", 0.076f) + With("Head", Vector3.UnitY).Y * CastBody.HeadMiddle;
        var parts = new List<(float At, float Thick)> { (head, CastBody.Head), (neck, CastBody.Neck), (hips, CastBody.Hips) };
        foreach (string s in new[] { "L_", "R_" })
        {
            // (Valheim's thighs start 0.105 m over its hips' bone and 0.095 m beside it.)
            float knee = hips + With("Pelvis", new Vector3(MathF.Sign(_rest[Array.IndexOf(_bones, s + "Thigh")].X) * 0.095f, 0.105f, 0f)).Y + Rise(s + "Thigh", s + "Calf", 0.447f);
            float ankle = knee + Rise(s + "Calf", s + "Foot", 0.447f);
            parts.AddRange(new[] { (knee, CastBody.Knee), (ankle, CastBody.Ankle), (ankle + Rise(s + "Foot", s + "Toe0", 0.209f), CastBody.Toe) });
        }
        return (parts.Min(p => p.At - p.Thick), parts.Max(p => p.At + p.Thick), hips);
    }

    private const float HipsStand = 0.912f;
}
