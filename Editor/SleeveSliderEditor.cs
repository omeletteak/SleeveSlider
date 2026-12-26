using UnityEditor;
using UnityEngine;

namespace SleeveSlider.Editor
{
    [CustomEditor(typeof(SleeveSlider))]
    public class SleeveSliderEditor : UnityEditor.Editor
    {
        string _report;

        public override void OnInspectorGUI()
        {
            var s = (SleeveSlider)target;

            EditorGUILayout.HelpBox(
                "オフショルダーの上着などで、腕を上げ下げしたときに袖が腕に沿ってすべるようにします。\n" +
                "1. 「骨を自動検出」  2. 「セットアップ」  3. 再生 or Gesture Manager で確認\n" +
                "値を変えたら「セットアップ」を押し直してください。",
                MessageType.Info);

            using (new EditorGUI.DisabledScope(s.IsApplied))
            {
                DrawDefaultInspector();
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(s.IsApplied))
                {
                    if (GUILayout.Button("骨を自動検出"))
                    {
                        Undo.RecordObject(s, "SleeveSlider AutoDetect");
                        BoneFinder.AutoDetect(s, out _report);
                        EditorUtility.SetDirty(s);
                    }
                }

                if (GUILayout.Button(s.IsApplied ? "セットアップし直す" : "セットアップ"))
                {
                    SleeveSliderBuilder.Apply(s);
                }

                using (new EditorGUI.DisabledScope(!s.IsApplied))
                {
                    if (GUILayout.Button("解除"))
                    {
                        SleeveSliderBuilder.Remove(s);
                    }
                }
            }

            if (s.IsApplied)
            {
                EditorGUILayout.HelpBox(
                    "セットアップ済みです。値を変えるには「解除」してから編集し、もう一度「セットアップ」してください。\n" +
                    "生成物: 上腕の下の SS_Pivot_L / SS_Pivot_R(PhysBone と Rotation Constraint を含む)",
                    MessageType.None);
            }

            if (!string.IsNullOrEmpty(_report))
            {
                EditorGUILayout.HelpBox(_report, MessageType.None);
            }
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.Active)]
        static void DrawRange(SleeveSlider s, GizmoType type)
        {
            DrawSide(s, s.leftUpperArm, s.leftLowerArm);
            DrawSide(s, s.rightUpperArm, s.rightLowerArm);
        }

        static void DrawSide(SleeveSlider s, Transform upper, Transform lower)
        {
            if (upper == null) return;
            if (lower == null) lower = BoneFinder.GuessLowerArm(upper);
            if (lower == null) return;
            var dir = (lower.position - upper.position).normalized;
            var anchor = Vector3.Lerp(upper.position, lower.position, s.anchorRatio);
            Gizmos.color = new Color(1f, 0.6f, 0.1f);
            Gizmos.DrawLine(anchor - dir * s.slideRange, anchor + dir * s.slideRange);
            Gizmos.DrawWireSphere(anchor, 0.01f);
        }
    }
}
