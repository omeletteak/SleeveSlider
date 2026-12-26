using System;
using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;

namespace SleeveSlider
{
    /// <summary>
    /// 袖すべりの設定を持つコンポーネント。上着(ジャケット)のオブジェクトに付け、
    /// インスペクタの「セットアップ」で PhysBone + Constraint のリグを生成する。
    /// このコンポーネント自体は IEditorOnly なのでアップロード時に取り除かれる。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("SleeveSlider/Sleeve Slider")]
    public class SleeveSlider : MonoBehaviour, IEditorOnly
    {
        [Tooltip("袖を動かしたい SkinnedMeshRenderer。空なら、このオブジェクト以下の全 SkinnedMeshRenderer が対象")]
        public List<SkinnedMeshRenderer> renderers = new List<SkinnedMeshRenderer>();

        [Header("上腕(袖がすべる骨)")]
        public Transform leftUpperArm;
        public Transform rightUpperArm;

        [Header("前腕(すべる向きを決めるだけ。空なら上腕の子から推定)")]
        public Transform leftLowerArm;
        public Transform rightLowerArm;

        [Header("動き")]
        [Tooltip("袖がすべる最大距離(片側、メートル)。肩側・手首側それぞれにこの距離まで動く")]
        [Range(0.005f, 0.25f)] public float slideRange = 0.07f;

        [Tooltip("すべりの基準点(上腕の付け根=0、ひじ=1)")]
        [Range(0f, 1f)] public float anchorRatio = 0.6f;

        [Tooltip("重力でどれだけ袖が落ちるか")]
        [Range(0f, 1f)] public float gravity = 0.7f;

        [Tooltip("元の位置へ戻ろうとする強さ")]
        [Range(0f, 1f)] public float pull = 0.1f;

        [Tooltip("揺れの大きさ")]
        [Range(0f, 1f)] public float spring = 0.25f;

        [Tooltip("腕を振ったときの慣性の効きにくさ(0=よく動く)")]
        [Range(0f, 1f)] public float immobile = 0.3f;

        [Header("詳細")]
        [Tooltip("内部の振り子の長さ(メートル)。長いほど袖が腕に沿ってまっすぐすべる")]
        [Range(0.2f, 2f)] public float leverLength = 0.8f;

        // ---- セットアップ結果(エディタが書き込む。手で触らない) ----
        [HideInInspector] public List<BoneSwap> appliedSwaps = new List<BoneSwap>();
        [HideInInspector] public List<GameObject> createdRigs = new List<GameObject>();

        public bool IsApplied => createdRigs != null && createdRigs.Exists(g => g != null);

        [Serializable]
        public class BoneSwap
        {
            public SkinnedMeshRenderer renderer;
            public int boneIndex;
            public Transform original;
            public Transform replacement;
        }
    }
}
