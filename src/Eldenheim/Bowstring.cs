using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Eldenheim
{
    /// <summary>
    /// A held bow's string, pulled back by the hand that draws it. In Valheim it is part of the bow's one stiff model, its corners only at the
    /// limbs' tips: here each of its sides is cut across at the grip, and those new corners follow the hand.
    /// </summary>
    public class Bowstring : MonoBehaviour
    {
        private class Part
        {
            public MeshFilter Filter;
            public Mesh Mesh;
            public Vector3[] Rest, Now;
            /// <summary>The first of the corners that move (the rest of the model's come before).</summary>
            public int From;
            public Vector3 Middle;
        }

        private readonly List<Part> _parts = new List<Part>();
        private float _pull;
        private Vector3 _hand;
        private int _pulledAt = -10;

        /// <summary>The bow in hand drawn to there (world), this frame; on: the hand has the string.</summary>
        public static void Pull(GameObject bow, Transform grip, Vector3 down, bool on, Vector3 hand)
        {
            Bowstring s = bow.GetComponent<Bowstring>();
            if (s == null)
            {
                if (!on)
                {
                    return;
                }
                s = bow.AddComponent<Bowstring>();
                s.Find(grip, down);
            }
            if (on)
            {
                s._pulledAt = Time.frameCount;
                s._hand = hand;
            }
            s.Show(on);
        }

        /// <summary>How far the string is on its way to the hand (0..1), for the next frame's say whether the hand has it still.</summary>
        public static bool Pulled(GameObject bow) => bow.TryGetComponent(out Bowstring s) && s._pull > 0f && Time.frameCount - s._pulledAt <= 1;

        private void LateUpdate()
        {
            // (Nobody draws it any more: put away, or Eldenheim turned off.)
            if (_pull > 0f && Time.frameCount - _pulledAt > 2)
            {
                Show(false);
            }
        }

        private void Show(bool on)
        {
            float was = _pull;
            // (A paused replay's time stands still: at once.)
            _pull = Time.deltaTime <= 0f ? on ? 1f : 0f : Mathf.MoveTowards(_pull, on ? 1f : 0f, Time.deltaTime / (on ? 0.08f : 0.04f));
            if (_pull <= 0f && was <= 0f)
            {
                return;
            }
            foreach (Part p in _parts)
            {
                if (p.Filter == null)
                {
                    continue;
                }
                Vector3 by = (p.Filter.transform.InverseTransformPoint(_hand) - p.Middle) * _pull;
                for (int i = p.From; i < p.Now.Length; i++)
                {
                    p.Now[i] = p.Rest[i] + by;
                }
                p.Mesh.vertices = p.Now;
            }
        }

        private void Find(Transform grip, Vector3 down)
        {
            foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>())
            {
                Mesh from = mf.sharedMesh != null ? SkillFx.Readable(mf.sharedMesh) : null;
                if (from == null)
                {
                    continue;
                }
                Vector3[] v = from.vertices;
                float[] along = v.Select(x => Vector3.Dot(grip.InverseTransformPoint(mf.transform.TransformPoint(x)), down)).ToArray();
                Part part = Cut(from, v, along);
                if (from != mf.sharedMesh)
                {
                    Destroy(from);
                }
                if (part != null)
                {
                    part.Filter = mf;
                    mf.sharedMesh = part.Mesh;
                    _parts.Add(part);
                }
            }
            Plugin.Trace($"bow string: {_parts.Count} models with one, {_parts.Sum(p => p.Now.Length - p.From)} corners to pull");
        }

        /// <summary>The model with its string cut at the grip (along: how far down the string from there each corner is), or null with none. A string's sides are the only ones over half the bow long.</summary>
        private static Part Cut(Mesh from, Vector3[] v, float[] along)
        {
            if (v.Length == 0)
            {
                return null;
            }
            float half = (along.Max() - along.Min()) * 0.5f;
            var a = new List<int>();
            var b = new List<int>();
            var share = new List<float>();
            var subs = new List<List<int>>();
            int Between(int i, int j)
            {
                a.Add(i);
                b.Add(j);
                share.Add(along[i] / (along[i] - along[j]));
                return v.Length + a.Count - 1;
            }
            for (int sub = 0; sub < from.subMeshCount; sub++)
            {
                int[] t = from.GetTriangles(sub);
                var to = new List<int>(t.Length);
                subs.Add(to);
                for (int i = 0; i < t.Length; i += 3)
                {
                    int x = t[i], y = t[i + 1], z = t[i + 2];
                    float high = Mathf.Max(along[x], along[y], along[z]), low = Mathf.Min(along[x], along[y], along[z]);
                    if (high - low <= half || high <= 0f || low >= 0f)
                    {
                        to.AddRange(new[] { x, y, z });
                        continue;
                    }
                    // x: the corner alone on its side of the grip.
                    while (along[x] > 0f == along[y] > 0f || along[x] > 0f == along[z] > 0f)
                    {
                        (x, y, z) = (y, z, x);
                    }
                    int xy = Between(x, y), xz = Between(x, z);
                    to.AddRange(new[] { x, xy, xz, xy, y, z, xy, z, xz });
                }
            }
            if (a.Count == 0)
            {
                return null;
            }
            Vector3[] rest = v.Concat(share.Select((s, i) => Vector3.Lerp(v[a[i]], v[b[i]], s))).ToArray();
            var mesh = new Mesh { name = from.name + " (string)", indexFormat = rest.Length > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : from.indexFormat, vertices = rest };
            mesh.MarkDynamic();
            T[] More<T>(T[] of, System.Func<T, T, float, T> mix) => of.Length != v.Length ? null : of.Concat(share.Select((s, i) => mix(of[a[i]], of[b[i]], s))).ToArray();
            mesh.normals = More(from.normals, (p, q, s) => Vector3.Lerp(p, q, s).normalized);
            mesh.tangents = More(from.tangents, Vector4.Lerp);
            mesh.uv = More(from.uv, Vector2.Lerp);
            mesh.uv2 = More(from.uv2, Vector2.Lerp);
            mesh.colors = More(from.colors, Color.Lerp);
            mesh.subMeshCount = subs.Count;
            for (int sub = 0; sub < subs.Count; sub++)
            {
                mesh.SetTriangles(subs[sub], sub);
            }
            // (Room for the string drawn back.)
            mesh.RecalculateBounds();
            Bounds room = mesh.bounds;
            room.Expand(room.size.magnitude);
            mesh.bounds = room;
            Vector3 middle = Vector3.zero;
            for (int i = v.Length; i < rest.Length; i++)
            {
                middle += rest[i] / (rest.Length - v.Length);
            }
            return new Part { Mesh = mesh, Rest = rest, Now = (Vector3[])rest.Clone(), From = v.Length, Middle = middle };
        }

        private void OnDestroy()
        {
            foreach (Part p in _parts)
            {
                Destroy(p.Mesh);
            }
        }
    }
}
