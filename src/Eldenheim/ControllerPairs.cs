using System.Collections.Generic;
using System.Linq;
using Eldenheim.Anim;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;

namespace Eldenheim
{
    /// <summary>
    /// Weapons worn as meshes skinned to the hands (twin weapons, claws). A twin weapon is moved over to the hands' attach points,
    /// where Eldenheim turns what is held as Elden Ring's hands do: on the hand bones it stayed as Valheim's clips need it, tilted in Elden Ring's.
    /// </summary>
    public partial class Controller
    {
        private readonly List<(SkinnedMeshRenderer Skin, Transform[] Bones)> _onHands = new List<(SkinnedMeshRenderer, Transform[])>();
        /// <summary>Each hand bone and what stands in for it under its attach point.</summary>
        private readonly Dictionary<Transform, Transform> _standIns = new Dictionary<Transform, Transform>();

        private void HoldPair(GameObject instance)
        {
            LetPairGo();
            foreach (SkinnedMeshRenderer s in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh mesh = s.sharedMesh;
                Transform[] bones = s.bones;
                if (mesh == null || bones == null || bones.Length == 0)
                {
                    continue;
                }
                Matrix4x4[] bind = mesh.bindposes;
                HashSet<int> used = mesh.isReadable ? new HashSet<int>(mesh.boneWeights.SelectMany(Weighs)) : null;
                var held = (Transform[])bones.Clone();
                foreach (string side in new[] { "Right", "Left" })
                {
                    int hand = System.Array.FindIndex(bones, b => b != null && b.name == side + "Hand");
                    if (hand < 0 || hand >= bind.Length)
                    {
                        continue;
                    }
                    Transform grip = StandIn(bones[hand], side == "Left");
                    held[hand] = grip;
                    for (int i = 0; i < bones.Length && i < bind.Length; i++)
                    {
                        // (The fingers go with the hand as the mesh was made on it: a weapon doesn't bend.)
                        if (i != hand && bones[i] != null && bones[i].name.StartsWith(side + "Hand") && (used == null || used.Contains(i)))
                        {
                            held[i] = Under(grip, bones[i].name, bind[hand] * bind[i].inverse);
                        }
                    }
                }
                _onHands.Add((s, bones));
                s.bones = held;
            }
            // Warfare's glows and gems follow the hand bone.
            Follow(_standIns);
        }

        /// <summary>Where a javelin's blades are followed: the attach points at rest, on the hand bones.</summary>
        private Transform _javelinRight, _javelinLeft;

        private static bool IsJavelin(ItemDrop.ItemData item) =>
            (int)item.m_shared.m_skillType == ThrowingSkill && item.m_dropPrefab?.name.StartsWith("Javelin") == true;

        /// <summary>Javelins stay on the hand bones, head first in a throw as Valheim's hands have them: turned as Elden Ring's axes are, they flew butt first.</summary>
        private void HoldJavelins()
        {
            LetPairGo();
            Transform Grip(bool left) => _retarget.Bones.Find(b => b != null && b.name == (left ? "LeftHand" : "RightHand")) is Transform hand
                ? Under(hand, "EldenheimJavelin", _retarget.AttachInHand(left)) : null;
            _javelinRight = Grip(false);
            _javelinLeft = Grip(true);
        }

        private void LetPairGo()
        {
            foreach (Transform t in new[] { _javelinRight, _javelinLeft }.Where(t => t != null))
            {
                Destroy(t.gameObject);
            }
            _javelinRight = _javelinLeft = null;
            if (_onHands.Count == 0)
            {
                return;
            }
            foreach ((SkinnedMeshRenderer skin, Transform[] bones) in _onHands)
            {
                if (skin != null)
                {
                    skin.bones = bones;
                }
            }
            _onHands.Clear();
            Follow(_standIns.Where(k => k.Key != null).ToDictionary(k => k.Value, k => k.Key));
            foreach (Transform t in _standIns.Values.Where(t => t != null))
            {
                t.SetParent(null, false);
                Destroy(t.gameObject);
            }
            _standIns.Clear();
        }

        private static IEnumerable<int> Weighs(BoneWeight w)
        {
            if (w.weight0 > 0f) yield return w.boneIndex0;
            if (w.weight1 > 0f) yield return w.boneIndex1;
            if (w.weight2 > 0f) yield return w.boneIndex2;
            if (w.weight3 > 0f) yield return w.boneIndex3;
        }

        /// <summary>A hand's stand-in: where the hand is, seen from its attach point at rest. Named as the hand, which is how Warfare looks for it.</summary>
        private Transform StandIn(Transform hand, bool left)
        {
            if (!_standIns.TryGetValue(hand, out Transform grip))
            {
                _standIns[hand] = grip = Under(left ? _retarget.LeftAttach : _retarget.RightAttach, hand.name, _retarget.AttachInHand(left).inverse);
            }
            return grip;
        }

        private static Transform Under(Transform parent, string name, Matrix4x4 local)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local.GetColumn(3);
            t.localRotation = local.rotation;
            t.localScale = local.lossyScale;
            return t;
        }

        /// <summary>TherzieLibrary.BoneFollow (what Warfare fastens effects to a hand with) from one bone to another.</summary>
        private void Follow(Dictionary<Transform, Transform> to)
        {
            foreach (MonoBehaviour m in GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null && m.GetType().Name == "BoneFollow"))
            {
                Traverse target = Traverse.Create(m).Field("Target");
                if (target.GetValue() is Transform now && now != null && to.TryGetValue(now, out Transform next))
                {
                    target.SetValue(next);
                }
            }
        }

        /// <summary>A mesh's points that move with a hand, in that hand's space (none when it can't be read).</summary>
        private static List<Vector3> HandPoints(SkinnedMeshRenderer s, string hand)
        {
            Mesh mesh = s.sharedMesh;
            int at = mesh != null && mesh.isReadable ? System.Array.FindIndex(s.bones, b => b != null && b.name == hand) : -1;
            if (at < 0 || at >= mesh.bindposes.Length)
            {
                return new List<Vector3>();
            }
            Matrix4x4 bind = mesh.bindposes[at];
            BoneWeight[] weights = mesh.boneWeights;
            return mesh.vertices.Where((v, i) => weights[i].boneIndex0 == at).Select(v => bind.MultiplyPoint3x4(v)).ToList();
        }

        /// <summary>What a pair's mesh strikes with (not Warfare's arm guards and feathers).</summary>
        private static bool Strikes(SkinnedMeshRenderer s) => !s.name.EndsWith("_ArmorGuard") && !s.name.StartsWith("Feather");

        /// <summary>
        /// A pair with a mesh for each hand (all of Warfare's, but not Skoll and Hati): each hand's blade is its own mesh, no need to wait for the hands to move apart.
        /// </summary>
        private bool NamedPair(GameObject instance, out SkinnedPair pair)
        {
            pair = default;
            SkinnedMeshRenderer[] skins = instance != null ? instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(Strikes).ToArray() : new SkinnedMeshRenderer[0];
            List<Vector3> Points(int side, bool left) => skins.Where(s => HandOf(s) == side).SelectMany(s => HandPoints(s, left ? "LeftHand" : "RightHand"))
                .Select(_retarget.AttachInHand(left).inverse.MultiplyPoint3x4).ToList();
            pair.AxisRight = FitBlade(Points(1, false), out pair.OffsetRight, out pair.RangeRight, out pair.RadiusRight);
            pair.AxisLeft = FitBlade(Points(2, true), out pair.OffsetLeft, out pair.RangeLeft, out pair.RadiusLeft);
            Plugin.Trace($"blade: {_pairKey} a mesh for each hand: right {pair.AxisRight:F2} reach {pair.RangeRight.y:0.00} m, radius {pair.RadiusRight:0.000} m; " +
                         $"left {pair.AxisLeft:F2} reach {pair.RangeLeft.y:0.00} m, radius {pair.RadiusLeft:0.000} m");
            return pair.AxisRight != Vector3.zero && pair.AxisLeft != Vector3.zero;
        }

        private static readonly Dictionary<Mesh, int> HandCache = new Dictionary<Mesh, int>();

        /// <summary>Which hand a paired weapon's skinned mesh is for, by its name or the one hand it is skinned to: 1 right, 2 left, 0 neither (or both).</summary>
        internal static int HandOf(Renderer r)
        {
            Mesh mesh = (r as SkinnedMeshRenderer)?.sharedMesh;
            if (mesh != null && HandCache.TryGetValue(mesh, out int side))
            {
                return side;
            }
            string n = r.name.ToLowerInvariant();
            bool right = n.Contains("right"), left = n.Contains("left");
            if (right == left && mesh != null && mesh.isReadable)
            {
                Transform[] bones = ((SkinnedMeshRenderer)r).bones;
                var names = new HashSet<string>(mesh.boneWeights.SelectMany(Weighs).Distinct().Where(i => i < bones.Length && bones[i] != null).Select(i => bones[i].name));
                right = names.Any(b => b.StartsWith("Right"));
                left = names.Any(b => b.StartsWith("Left"));
            }
            side = right == left ? 0 : right ? 1 : 2;
            if (mesh != null)
            {
                HandCache[mesh] = side;
            }
            return side;
        }

        // --- Scythes ---------------------------------------------------------------------

        /// <summary>Warfare's scythes are gripped this much further from the blade (m) than where their tip would reach as far as Elden Ring's.</summary>
        private const float ScytheUp = 0.5f;

        internal static bool IsScythe(ItemDrop.ItemData item) => item != null && (int)item.m_shared.m_skillType == ScytheSkill;

        /// <summary>
        /// A scythe has a right way round: its blade out where Elden Ring's reapers have theirs (their weapon bone's -X), so it is swung edge first.
        /// Null for anything else.
        /// </summary>
        private Quaternion? ScytheRotation(SimPlayer p)
        {
            ItemDrop.ItemData held = p.Grip == Grip.TwoHandLeft ? Left : Right;
            if (!IsScythe(held) || _bladeRight == Vector3.zero || Hands.IsPair(held))
            {
                return null;
            }
            // In the attach point's space the blade leaves the shaft along +X +Y (measured over all of Warfare's).
            Vector3 blade = Vector3.ProjectOnPlane(new Vector3(1f, 1f, 0f), _bladeRight);
            return _retarget.HeldRotation(_chooser.Shown, false, _bladeRight, blade, Vector3.up, Vector3.left);
        }

        // --- Claws and knuckles ----------------------------------------------------------

        /// <summary>What each hand's claw strikes with, in the hand's space: its far end and its radius (0: a bare fist).</summary>
        private (Vector3 End, float Radius) _clawRight, _clawLeft;
        /// <summary>By weapon: measuring every point of its meshes took 10 ms at each equip.</summary>
        private static readonly Dictionary<string, ((Vector3 End, float Radius) Right, (Vector3 End, float Radius) Left)> ClawCache =
            new Dictionary<string, ((Vector3 End, float Radius), (Vector3 End, float Radius))>();

        private void MeasureClaws(GameObject instance)
        {
            _clawRight = _clawLeft = default;
            if (instance == null || !Hands.IsPair(Right) || Right.m_shared.m_skillType != Skills.SkillType.Unarmed)
            {
                return;
            }
            string key = Right.m_dropPrefab != null ? Right.m_dropPrefab.name : Right.m_shared.m_name;
            if (ClawCache.TryGetValue(key, out var known))
            {
                (_clawRight, _clawLeft) = known;
                return;
            }
            SkinnedMeshRenderer[] skins = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(Strikes).ToArray();
            _clawRight = Claw(skins, "RightHand");
            _clawLeft = Claw(skins, "LeftHand");
            if (_clawRight.Radius > 0f && _clawLeft.Radius > 0f)
            {
                ClawCache[key] = (_clawRight, _clawLeft);
            }
            Plugin.Trace($"claws: right to {_clawRight.End:F2} radius {_clawRight.Radius:0.00}, left to {_clawLeft.End:F2} radius {_clawLeft.Radius:0.00}");
        }

        private (Vector3 End, float Radius) Claw(SkinnedMeshRenderer[] skins, string hand)
        {
            Transform wrist = Bone(hand), knuckle = Bone(hand + "Middle1");
            List<Vector3> points = skins.SelectMany(s => HandPoints(s, hand)).ToList();
            if (wrist == null || knuckle == null || points.Count == 0)
            {
                return default;
            }
            Vector3 ahead = wrist.InverseTransformPoint(knuckle.position).normalized;
            Vector3 middle = Vector3.zero;
            foreach (Vector3 v in points)
            {
                middle += v / points.Count;
            }
            middle -= ahead * Vector3.Dot(middle, ahead);
            // (All but the last few points: one long spike doesn't make the whole claw wide.)
            float[] wide = points.Select(v => Vector3.ProjectOnPlane(v - middle, ahead).magnitude).OrderBy(d => d).ToArray();
            float radius = wide[(int)(wide.Length * 0.95f)];
            return (middle + ahead * Mathf.Max(points.Max(v => Vector3.Dot(v, ahead)) - radius, 0f), radius * wrist.lossyScale.x);
        }
    }
}
