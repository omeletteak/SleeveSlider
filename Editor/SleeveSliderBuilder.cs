using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace SleeveSlider.Editor
{
    /// <summary>
    /// 袖すべりリグの生成と解除。
    ///
    /// 仕組み(片腕ぶん):
    ///   UpperArm
    ///    └ SS_Pivot_L      … 腕から「上」へ leverLength 離れた振り子の支点。PhysBone の root(Hinge 制限)
    ///       └ SS_Tip_L      … 振り子の先端。腕の上(基準点)にある。重力で腕に沿って前後に振れる
    ///          └ SS_Frame_L  … VRCRotationConstraint で上腕と同じ向きに保つ(振り子の傾きを打ち消す)
    ///             └ SS_Slide_L … 元の上腕と同じ姿勢で作る。メッシュの上腕ウェイトをこの骨へ付け替える
    ///
    /// 振り子は腕と平行な面の中だけで振れる(Hinge)ので、先端は腕に沿ってほぼ直線に動く。
    /// その先にぶら下がる SS_Slide は向きを上腕に固定されたまま平行移動するので、
    /// 上腕ウェイトの頂点(=袖)だけが腕に沿ってすべる。腕を上げると肩側へ、下げると手首側へ落ちる。
    /// </summary>
    public static class SleeveSliderBuilder
    {
        const string Prefix = "SS_";

        public static void Apply(SleeveSlider s)
        {
            if (s.IsApplied) Remove(s);

            var renderers = TargetRenderers(s);
            if (renderers.Count == 0)
            {
                EditorUtility.DisplayDialog("SleeveSlider", "対象の SkinnedMeshRenderer がありません。", "OK");
                return;
            }

            Undo.RegisterCompleteObjectUndo(s, "SleeveSlider Setup");
            s.appliedSwaps.Clear();
            s.createdRigs.Clear();

            int done = 0;
            done += BuildSide(s, "L", s.leftUpperArm, s.leftLowerArm, renderers) ? 1 : 0;
            done += BuildSide(s, "R", s.rightUpperArm, s.rightLowerArm, renderers) ? 1 : 0;

            EditorUtility.SetDirty(s);
            if (done == 0)
            {
                EditorUtility.DisplayDialog("SleeveSlider",
                    "上腕の骨にウェイトが乗った頂点が見つかりませんでした。上腕の骨の指定と対象メッシュを確認してください。", "OK");
            }
        }

        public static void Remove(SleeveSlider s)
        {
            Undo.RegisterCompleteObjectUndo(s, "SleeveSlider Remove");
            foreach (var swap in s.appliedSwaps)
            {
                if (swap.renderer == null) continue;
                var bones = swap.renderer.bones;
                if (swap.boneIndex < 0 || swap.boneIndex >= bones.Length) continue;
                if (bones[swap.boneIndex] != swap.replacement && bones[swap.boneIndex] != null) continue;
                Undo.RecordObject(swap.renderer, "SleeveSlider Remove");
                bones[swap.boneIndex] = swap.original;
                swap.renderer.bones = bones;
                if (swap.renderer.rootBone == swap.replacement) swap.renderer.rootBone = swap.original;
                PrefabUtility.RecordPrefabInstancePropertyModifications(swap.renderer);
            }
            foreach (var go in s.createdRigs)
            {
                if (go != null) Undo.DestroyObjectImmediate(go);
            }
            s.appliedSwaps.Clear();
            s.createdRigs.Clear();
            EditorUtility.SetDirty(s);
        }

        public static List<SkinnedMeshRenderer> TargetRenderers(SleeveSlider s)
        {
            var list = (s.renderers ?? new List<SkinnedMeshRenderer>()).Where(r => r != null).Distinct().ToList();
            if (list.Count == 0) list = s.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToList();
            return list;
        }

        static bool BuildSide(SleeveSlider s, string side, Transform upper, Transform lower,
            List<SkinnedMeshRenderer> renderers)
        {
            if (upper == null) return false;
            if (lower == null) lower = BoneFinder.GuessLowerArm(upper);
            if (lower == null)
            {
                Debug.LogWarning($"[SleeveSlider] {upper.name}: 前腕が見つからないため {side} 側をスキップしました");
                return false;
            }

            // 上腕の骨を参照しているメッシュの骨スロットを集める
            var slots = new List<(SkinnedMeshRenderer r, int index)>();
            foreach (var r in renderers)
            {
                var bones = r.bones;
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] == upper) slots.Add((r, i));
            }
            if (slots.Count == 0)
            {
                Debug.LogWarning($"[SleeveSlider] {upper.name} を参照する対象メッシュがありません({side} 側)");
                return false;
            }

            // ---- 幾何 ----
            Vector3 shoulder = upper.position;
            Vector3 elbow = lower.position;
            Vector3 armDir = (elbow - shoulder).normalized;
            float armLen = Vector3.Distance(shoulder, elbow);
            Vector3 anchor = shoulder + armDir * (armLen * s.anchorRatio);

            // 振り子は「腕の真上」から吊るす(T ポーズで静止=すべらない)。
            // 腕が真上/真下を向いているモデルでは代わりに後ろ方向を使う。
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, armDir);
            if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(-Vector3.forward, armDir);
            up.Normalize();

            float lever = Mathf.Max(0.05f, s.leverLength);
            Vector3 pivotPos = anchor + up * lever;
            Vector3 boneDir = -up;                                   // 支点 → 先端
            Vector3 hingeAxis = Vector3.Cross(boneDir, armDir).normalized; // この軸まわりにだけ振れる
            // PhysBone の Hinge は「骨ベクトルを +Y にしたときの +X 軸」まわり(limitRotation = 0 のとき)。
            // 支点のローカル Y を骨方向、ローカル X を蝶番軸にそろえておく。
            Quaternion pivotRot = Quaternion.LookRotation(Vector3.Cross(hingeAxis, boneDir), boneDir);

            // ---- 階層 ----
            var pivot = NewChild(upper, $"{Prefix}Pivot_{side}");
            pivot.SetPositionAndRotation(pivotPos, pivotRot);
            pivot.localScale = Vector3.one;

            var tip = NewChild(pivot, $"{Prefix}Tip_{side}");
            tip.position = anchor;
            tip.localRotation = Quaternion.identity;

            var frame = NewChild(tip, $"{Prefix}Frame_{side}");
            frame.localPosition = Vector3.zero;
            frame.rotation = upper.rotation;

            var slide = NewChild(frame, $"{Prefix}Slide_{side}");
            slide.SetPositionAndRotation(upper.position, upper.rotation);
            // スケールも元の骨とそろえる(bindpose をそのまま使うため、ワールド行列を一致させる)
            slide.localScale = Vector3.one;
            FixWorldScale(slide, upper.lossyScale);

            // ---- PhysBone(振り子) ----
            var pb = Undo.AddComponent<VRCPhysBone>(pivot.gameObject);
            pb.rootTransform = pivot;
            pb.ignoreTransforms = new List<Transform> { frame };
            pb.integrationType = VRCPhysBoneBase.IntegrationType.Simplified;
            pb.pull = s.pull;
            pb.spring = s.spring;
            pb.stiffness = 0f;
            pb.gravity = s.gravity;
            pb.gravityFalloff = 0f;
            pb.immobileType = VRCPhysBoneBase.ImmobileType.AllMotion;
            pb.immobile = s.immobile;
            pb.limitType = VRCPhysBoneBase.LimitType.Hinge;
            pb.maxAngleX = Mathf.Clamp(Mathf.Rad2Deg * Mathf.Asin(Mathf.Clamp01(s.slideRange / lever)), 0.5f, 90f);
            pb.limitRotation = Vector3.zero;
            pb.radius = 0f;
            pb.allowCollision = VRCPhysBoneBase.AdvancedBool.False;
            pb.allowGrabbing = VRCPhysBoneBase.AdvancedBool.False;
            pb.allowPosing = VRCPhysBoneBase.AdvancedBool.False;

            // ---- RotationConstraint(向きを上腕に固定) ----
            var rc = Undo.AddComponent<VRCRotationConstraint>(frame.gameObject);
            rc.AddSource(new VRCConstraintSource(upper, 1f));
            rc.ZeroConstraint(); // オフセット 0 = 上腕と同じ向き(Frame は上腕と同じ向きで作ってある)
            rc.ApplyConfigurationChanges();

            // ---- メッシュの上腕スロットを付け替え ----
            foreach (var (r, index) in slots)
            {
                Undo.RecordObject(r, "SleeveSlider Setup");
                var bones = r.bones;
                bones[index] = slide;
                r.bones = bones;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                s.appliedSwaps.Add(new SleeveSlider.BoneSwap
                {
                    renderer = r, boneIndex = index, original = upper, replacement = slide
                });
            }

            s.createdRigs.Add(pivot.gameObject);
            return true;
        }

        static Transform NewChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "SleeveSlider Setup");
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static void FixWorldScale(Transform t, Vector3 targetLossy)
        {
            var cur = t.lossyScale;
            t.localScale = new Vector3(
                Safe(targetLossy.x, cur.x), Safe(targetLossy.y, cur.y), Safe(targetLossy.z, cur.z));

            static float Safe(float target, float current) =>
                Mathf.Abs(current) < 1e-6f ? 1f : target / current;
        }
    }
}
