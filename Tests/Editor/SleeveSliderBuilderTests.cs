using NUnit.Framework;
using SleeveSlider.Editor;
using UnityEngine;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace SleeveSlider.Tests
{
    public class SleeveSliderBuilderTests
    {
        GameObject _root;
        Transform _upperL, _lowerL, _upperR, _lowerR;
        SkinnedMeshRenderer _smr;

        [SetUp]
        public void SetUp()
        {
            // T ポーズの腕 2 本 + 上腕に 100% ウェイトの小さな箱(袖のつもり)
            _root = new GameObject("Jacket");
            var armature = new GameObject("Armature").transform;
            armature.SetParent(_root.transform, false);
            var chest = Child(armature, "Chest", new Vector3(0, 1.2f, 0));
            _upperL = Child(chest, "UpperArm_L", new Vector3(0.15f, 0.2f, 0));
            _lowerL = Child(_upperL, "LowerArm_L", new Vector3(0.25f, 0, 0));
            _upperR = Child(chest, "UpperArm_R", new Vector3(-0.15f, 0.2f, 0));
            _lowerR = Child(_upperR, "LowerArm_R", new Vector3(-0.25f, 0, 0));
            _upperL.localRotation = Quaternion.Euler(10, 20, 30); // 骨の向きが任意でも動くこと

            var mesh = new Mesh
            {
                vertices = new[]
                {
                    new Vector3(0.25f, 1.42f, 0), new Vector3(0.3f, 1.38f, 0.03f), // 左袖
                    new Vector3(-0.25f, 1.42f, 0), new Vector3(-0.3f, 1.38f, 0.03f), // 右袖
                    new Vector3(0, 1.2f, 0.1f), // 胴
                },
                triangles = new[] { 0, 1, 4, 2, 3, 4 },
            };
            var bones = new[] { chest, _upperL, _upperR, _lowerL, _lowerR };
            mesh.boneWeights = new[]
            {
                W(1), W(1), W(2), W(2), W(0),
            };
            var binds = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++) binds[i] = bones[i].worldToLocalMatrix * _root.transform.localToWorldMatrix;
            mesh.bindposes = binds;

            var body = new GameObject("JacketMesh");
            body.transform.SetParent(_root.transform, false);
            _smr = body.AddComponent<SkinnedMeshRenderer>();
            _smr.sharedMesh = mesh;
            _smr.bones = bones;
            _smr.rootBone = chest;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        static BoneWeight W(int i) => new BoneWeight { boneIndex0 = i, weight0 = 1 };

        static Transform Child(Transform p, string name, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(p, false);
            t.localPosition = local;
            return t;
        }

        [Test]
        public void AutoDetect_FindsArmsByName()
        {
            var s = _root.AddComponent<SleeveSlider>();
            BoneFinder.AutoDetect(s, out _);
            Assert.AreEqual(_upperL, s.leftUpperArm);
            Assert.AreEqual(_upperR, s.rightUpperArm);
            Assert.AreEqual(_lowerL, s.leftLowerArm);
            Assert.AreEqual(_lowerR, s.rightLowerArm);
        }

        [Test]
        public void Apply_KeepsRestShape_AndSwapsUpperArmSlots()
        {
            var before = Bake();
            var s = _root.AddComponent<SleeveSlider>();
            BoneFinder.AutoDetect(s, out _);
            SleeveSliderBuilder.Apply(s);

            Assert.AreEqual(2, s.createdRigs.Count);
            Assert.AreEqual(2, s.appliedSwaps.Count);
            Assert.AreEqual("SS_Slide_L", _smr.bones[1].name);
            Assert.AreEqual("SS_Slide_R", _smr.bones[2].name);

            // 生成直後(静止時)はメッシュ形状が変わらない
            var after = Bake();
            for (int i = 0; i < before.Length; i++)
                Assert.That(Vector3.Distance(before[i], after[i]), Is.LessThan(1e-4f), $"vertex {i}");

            // 振り子: 支点の +Y が先端方向、+X(蝶番軸)は腕と直交、先端は腕の上
            var pivot = _upperL.Find("SS_Pivot_L");
            var tip = pivot.Find("SS_Tip_L");
            var armDir = (_lowerL.position - _upperL.position).normalized;
            Assert.That(Vector3.Dot(pivot.up, (tip.position - pivot.position).normalized), Is.GreaterThan(0.999f));
            Assert.That(Mathf.Abs(Vector3.Dot(pivot.right, armDir)), Is.LessThan(1e-3f));
            Assert.That(Vector3.Cross(tip.position - _upperL.position, armDir).magnitude, Is.LessThan(1e-4f));

            var pb = pivot.GetComponent<VRCPhysBone>();
            Assert.IsNotNull(pb);
            Assert.AreEqual(VRC.Dynamics.VRCPhysBoneBase.LimitType.Hinge, pb.limitType);
            Assert.IsNotNull(tip.Find("SS_Frame_L").GetComponent<VRCRotationConstraint>());
        }

        [Test]
        public void SlidingTheTip_TranslatesSleeveAlongArm()
        {
            var s = _root.AddComponent<SleeveSlider>();
            BoneFinder.AutoDetect(s, out _);
            SleeveSliderBuilder.Apply(s);
            var before = Bake();

            // PhysBone が振り子を傾けた状態を手で再現(Constraint の代わりに Frame の向きを戻す)
            var pivot = _upperL.Find("SS_Pivot_L");
            var frame = pivot.Find("SS_Tip_L/SS_Frame_L");
            pivot.localRotation *= Quaternion.AngleAxis(3f, Vector3.right);
            frame.rotation = _upperL.rotation;

            var after = Bake();
            var armDir = (_lowerL.position - _upperL.position).normalized;
            var d0 = after[0] - before[0];
            Assert.That(d0.magnitude, Is.GreaterThan(0.01f), "左袖が動いていない");
            Assert.That(Mathf.Abs(Vector3.Dot(d0.normalized, armDir)), Is.GreaterThan(0.99f), "腕に沿って動いていない");
            Assert.That(Vector3.Distance(before[2], after[2]), Is.LessThan(1e-4f), "右袖は動かない");
            Assert.That(Vector3.Distance(before[4], after[4]), Is.LessThan(1e-4f), "胴は動かない");
        }

        [Test]
        public void Remove_RestoresBonesAndDeletesRig()
        {
            var s = _root.AddComponent<SleeveSlider>();
            BoneFinder.AutoDetect(s, out _);
            SleeveSliderBuilder.Apply(s);
            SleeveSliderBuilder.Remove(s);

            Assert.AreEqual(_upperL, _smr.bones[1]);
            Assert.AreEqual(_upperR, _smr.bones[2]);
            Assert.IsNull(_upperL.Find("SS_Pivot_L"));
            Assert.IsFalse(s.IsApplied);
        }

        Vector3[] Bake()
        {
            var m = new Mesh();
            _smr.BakeMesh(m, true);
            var v = m.vertices;
            var l2w = _smr.transform.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++) v[i] = l2w.MultiplyPoint3x4(v[i]);
            Object.DestroyImmediate(m);
            return v;
        }
    }
}
