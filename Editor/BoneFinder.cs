using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SleeveSlider.Editor
{
    /// <summary>衣装側の上腕・前腕の骨を推定する。</summary>
    public static class BoneFinder
    {
        public static void AutoDetect(SleeveSlider s, out string report)
        {
            var renderers = SleeveSliderBuilder.TargetRenderers(s);
            var candidates = new HashSet<Transform>(
                renderers.SelectMany(r => r.bones).Where(b => b != null));

            var animator = FindHumanoid(s.transform);
            s.leftUpperArm = Find(candidates, animator, HumanBodyBones.LeftUpperArm, true);
            s.rightUpperArm = Find(candidates, animator, HumanBodyBones.RightUpperArm, false);
            s.leftLowerArm = s.leftUpperArm != null ? GuessLowerArm(s.leftUpperArm) : null;
            s.rightLowerArm = s.rightUpperArm != null ? GuessLowerArm(s.rightUpperArm) : null;

            report = $"左上腕: {Name(s.leftUpperArm)} / 左前腕: {Name(s.leftLowerArm)}\n" +
                     $"右上腕: {Name(s.rightUpperArm)} / 右前腕: {Name(s.rightLowerArm)}";
        }

        static string Name(Transform t) => t != null ? t.name : "(見つからず)";

        static Animator FindHumanoid(Transform from)
        {
            for (var t = from; t != null; t = t.parent)
            {
                var a = t.GetComponent<Animator>();
                if (a != null && a.isHuman && a.avatar != null) return a;
            }
            return null;
        }

        static Transform Find(HashSet<Transform> candidates, Animator animator, HumanBodyBones hb, bool left)
        {
            // 1) アバター本体の骨をメッシュが直接参照している(衣装が既に統合済み)
            // 2) 衣装側に同名の骨がある(Modular Avatar の Merge Armature 前の状態)
            if (animator != null)
            {
                var avatarBone = animator.GetBoneTransform(hb);
                if (avatarBone != null)
                {
                    if (candidates.Contains(avatarBone)) return avatarBone;
                    var key = Normalize(avatarBone.name);
                    var same = candidates.FirstOrDefault(c => Normalize(c.name) == key);
                    if (same != null) return same;
                    // 接頭辞・接尾辞つき(例: Jacket_UpperArm_L, UpperArm_L.001)
                    var partial = candidates.Where(c => Normalize(c.name).Contains(key))
                        .OrderBy(c => c.name.Length).FirstOrDefault();
                    if (partial != null) return partial;
                }
            }

            // 3) 名前のパターンから推定
            return candidates
                .Select(c => (c, score: UpperArmScore(c.name, left)))
                .Where(x => x.score > 0)
                .OrderByDescending(x => x.score)
                .ThenBy(x => Depth(x.c))
                .Select(x => x.c)
                .FirstOrDefault();
        }

        /// <summary>前腕 = 上腕の子のうち、名前が前腕らしいもの → 子孫が最も多いもの。</summary>
        public static Transform GuessLowerArm(Transform upper)
        {
            var children = Enumerable.Range(0, upper.childCount).Select(upper.GetChild)
                .Where(c => !c.name.StartsWith("SS_")).ToList();
            if (children.Count == 0) return null;
            var named = children.FirstOrDefault(c =>
            {
                var n = Normalize(c.name);
                return n.Contains("lowerarm") || n.Contains("forearm") || n.Contains("elbow") || n.Contains("lowarm");
            });
            if (named != null) return named;
            return children.OrderByDescending(c => c.GetComponentsInChildren<Transform>(true).Length).First();
        }

        static readonly Regex Split = new Regex(@"[^A-Za-z0-9]+|(?<=[a-z])(?=[A-Z])", RegexOptions.Compiled);

        static int UpperArmScore(string name, bool left)
        {
            var n = Normalize(name);
            if (n.Contains("lower") || n.Contains("fore") || n.Contains("elbow") || n.Contains("hand") ||
                n.Contains("twist") || n.Contains("sleeve") || n.Contains("end")) return 0;

            var tokens = Split.Split(name).Where(t => t.Length > 0).Select(t => t.ToLowerInvariant()).ToList();
            bool isLeft = tokens.Contains("l") || tokens.Contains("left") || n.StartsWith("left") || n.EndsWith("left");
            bool isRight = tokens.Contains("r") || tokens.Contains("right") || n.StartsWith("right") || n.EndsWith("right");
            if (left ? !isLeft || isRight : !isRight || isLeft) return 0;

            if (n.Contains("upperarm") || n.Contains("uparm")) return 3;
            if (tokens.Contains("arm")) return 1;
            return 0;
        }

        static int Depth(Transform t)
        {
            int d = 0;
            for (; t != null; t = t.parent) d++;
            return d;
        }

        static string Normalize(string s) => Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]", "");
    }
}
