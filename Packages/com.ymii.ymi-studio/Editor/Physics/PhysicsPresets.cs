using System.Collections.Generic;
using System.Linq;

namespace Ymi.PhotoStudio
{
    /// <summary>元のPhysBone値を基準にした相対調整。</summary>
    public static class PhysicsPresets
    {
        public static readonly (string name, int[] categories, float pull, float spring, float stiffness, float gravity, float wind)[] All =
        {
            ("自然な髪", null, 1, 1, 1, 0.05f, 1),
            ("さらさらした髪", null, 0.7f, 1.2f, 0.5f, 0.1f, 1.3f),
            ("柔らかい髪", null, 0.6f, 1.1f, 0.3f, 0.1f, 1.2f),
            ("重たい髪", null, 0.8f, 0.6f, 1, 0.45f, 0.5f),
            ("ふわふわした髪", null, 0.8f, 1.5f, 0.6f, -0.05f, 1.4f),
            ("毛先だけ揺れる", null, 1, 1, 1, 0.05f, 1),
            ("根元を固定", null, 1, 1, 1, 0.05f, 1),
            ("風になびく髪", null, 0.5f, 1.2f, 0.2f, 0.02f, 1.8f),
            ("浮遊する髪", null, 0.4f, 1.3f, 0.2f, -0.35f, 1.4f),
            ("片側に流れる髪", null, 0.5f, 1, 0.3f, 0.05f, 1.6f),
            ("後ろに流れる髪", null, 0.5f, 1, 0.3f, 0.05f, 1.6f),
            ("広がるツインテール", new[] { 4 }, 0.8f, 1.2f, 1, -0.2f, 1.2f),
            ("自然な尻尾", new[] { 8 }, 1, 1, 1, 0.05f, 0.5f),
            ("元気な尻尾", new[] { 8 }, 1.2f, 1.3f, 1, -0.3f, 0.7f),
            ("垂れた尻尾", new[] { 8 }, 0.6f, 0.6f, 0.3f, 0.6f, 0.4f),
            ("立ったケモ耳", new[] { 7 }, 1.5f, 0.6f, 1.5f, -0.3f, 0.2f),
            ("垂れたケモ耳", new[] { 7 }, 0.6f, 0.6f, 0.3f, 0.6f, 0.2f),
            ("柔らかいリボン", new[] { 11 }, 0.6f, 1.3f, 0.4f, 0.1f, 1.5f),
            ("揺れを抑えたアクセサリー", new[] { 12, 13, 14 }, 1.6f, 0.3f, 1.8f, 0.05f, 0.2f),
        };

        static readonly int[] Hair = { 0, 1, 2, 3, 4, 5, 6 };

        /// <summary>対象の部位の値を書き換える。戻り値は変更したチェーン数。</summary>
        public static int Apply(int index, AvatarRig rig, PhysicsState state)
        {
            var preset = All[index];
            var targets = preset.categories ?? Hair;
            var count = 0;
            foreach (var data in rig.Physics)
            {
                var set = PhysSim.SetOf(state, data.id);
                var category = set != null && set.category >= 0 ? set.category : data.category;
                if (!targets.Contains(category)) continue;
                if (set == null) state.chains.Add(set = new ChainSet { id = data.id });
                set.values.Clear();
                set.curves.Clear();
                set.mode = 0;
                set.pose.Clear();
                void Value(string name, float v, float min, float max) =>
                    set.values.Add(new FloatOverride { name = name, value = UnityEngine.Mathf.Clamp(v, min, max) });
                float Original(string name) => data.values.TryGetValue(name, out var v) ? v : 0;
                Value("pull", UnityEngine.Mathf.Max(0.02f, Original("pull")) * preset.pull, 0, 1);
                Value("spring", Original("spring") * preset.spring, 0, 1);
                Value("stiffness", Original("stiffness") * preset.stiffness, 0, 1);
                Value("gravity", Original("gravity") + preset.gravity, -1, 1);
                set.wind = preset.wind;
                if (index == 5 || index == 6)
                {
                    // 根元を硬く、毛先を柔らかく
                    var curve = UnityEngine.AnimationCurve.Linear(0, index == 5 ? 3 : 4, 1, index == 5 ? 0.4f : 1);
                    set.curves.Add(new CurveOverride { name = "pullCurve", curve = curve });
                }
                count++;
            }
            return count;
        }
    }
}
