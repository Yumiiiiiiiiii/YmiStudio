using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>
    /// 元モデルの骨格。標準的なMMDモデルの比率の仮想骨格か、利用者のPMXの骨を使う。
    /// 座標はMMDのまま(左手系、正面は -Z、左は +X)。
    /// </summary>
    public sealed class MmdSkeleton
    {
        public struct Bone
        {
            public string name;
            public int parent;
            public Vector3 rest;                 // ワールドの初期位置
            public int append;                   // 付与親。-1 はなし
            public float appendRatio;
            public bool appendRotate, appendMove;
            public string vmdName;               // VMDでの名前(15バイトで切れたもの)
            public int layer;                    // 変形階層
            public bool afterPhysics, localAppend;
            public Ik ik;
        }

        public sealed class Ik
        {
            public int target, iterations;
            public float limit;                  // 1回の回転の上限(ラジアン)
            public Link[] links;
        }

        public struct Link { public int bone; public bool limited; public Vector3 min, max; }

        /// <summary>PMX の IK を持つ骨格は、PMX の設定どおりに評価する。</summary>
        public bool HasIk;

        public readonly List<Bone> bones = new List<Bone>();
        readonly Dictionary<string, int> index = new Dictionary<string, int>();
        public float armAngle = 37f;             // 腕の水平からの下がり(度)

        public int Find(string name) => index.TryGetValue(name, out var i) ? i : -1;

        public void Add(string name, string parent, Vector3 rest, string append = null, float ratio = 0, bool rotate = false, bool move = false)
            => Add(name, parent == null ? -1 : Find(parent), rest, append == null ? -1 : Find(append), ratio, rotate, move);

        public void Add(string name, int parent, Vector3 rest, int append, float ratio, bool rotate, bool move)
        {
            if (!index.ContainsKey(name)) index[name] = bones.Count;
            bones.Add(new Bone { name = name, parent = parent, rest = rest, append = append, appendRatio = ratio, appendRotate = rotate, appendMove = move });
        }

        public Vector3 Rest(string name) => Find(name) >= 0 ? bones[Find(name)].rest : Vector3.zero;

        /// <summary>脚の長さ(MMD単位)。アバターとの大きさの比に使う。</summary>
        public float LegLength => Vector3.Distance(Rest("左足"), Rest("左ひざ")) + Vector3.Distance(Rest("左ひざ"), Rest("左足首"));

        static MmdSkeleton standard;
        public static MmdSkeleton Standard => standard ?? (standard = Build(37f));

        public static MmdSkeleton Build(float armAngle)
        {
            var s = new MmdSkeleton { armAngle = armAngle };
            var a = armAngle * Mathf.Deg2Rad;
            s.Add("全ての親", null, Vector3.zero);
            s.Add("センター", "全ての親", new Vector3(0, 8, 0));
            s.Add("グルーブ", "センター", new Vector3(0, 8.2f, 0));
            s.Add("腰", "グルーブ", new Vector3(0, 12, 0));
            s.Add("下半身", "腰", new Vector3(0, 12.5f, 0));
            s.Add("上半身", "腰", new Vector3(0, 12.5f, 0));
            s.Add("上半身2", "上半身", new Vector3(0, 14, 0));
            s.Add("上半身3", "上半身2", new Vector3(0, 15.2f, 0));
            s.Add("首", "上半身3", new Vector3(0, 16.8f, 0));
            s.Add("頭", "首", new Vector3(0, 17.8f, 0));
            s.Add("両目", "頭", new Vector3(0, 21, 0));
            foreach (var (side, sign) in new[] { ("左", 1f), ("右", -1f) })
            {
                Vector3 M(float x, float y, float z) => new Vector3(sign * x, y, z);
                var down = M(Mathf.Cos(a), -Mathf.Sin(a), 0);
                s.Add(side + "目", "頭", M(0.6f, 18.8f, -0.8f));
                s.Add(side + "肩P", "上半身3", M(0.25f, 16.3f, 0));
                s.Add(side + "肩", side + "肩P", M(0.25f, 16.3f, 0));
                var shoulder = M(1.2f, 16.2f, 0);
                var elbow = shoulder + down * 3f;
                var wrist = elbow + down * 2.8f;
                s.Add(side + "肩C", side + "肩", shoulder, side + "肩P", -1, true);
                s.Add(side + "腕", side + "肩C", shoulder);
                s.Add(side + "腕捩", side + "腕", shoulder + down * 1.8f);
                s.Add(side + "ひじ", side + "腕捩", elbow);
                s.Add(side + "手捩", side + "ひじ", elbow + down * 1.7f);
                s.Add(side + "手首", side + "手捩", wrist);
                var fingers = new[] { "人指", "中指", "薬指", "小指" };
                for (int f = 0; f < 4; f++)
                {
                    var z = -0.3f + f * 0.2f;
                    var parent = side + "手首";
                    for (int j = 1; j <= 3; j++)
                    {
                        s.Add(side + fingers[f] + j, parent, wrist + down * (0.6f + j * 0.3f) + new Vector3(0, 0, z));
                        parent = side + fingers[f] + j;
                    }
                }
                var thumb = side + "手首";
                for (int j = 0; j <= 2; j++)
                {
                    s.Add(side + "親指" + j, thumb, wrist + down * (0.25f + j * 0.3f) + new Vector3(0, 0, -0.4f - j * 0.1f));
                    thumb = side + "親指" + j;
                }
                s.Add(side + "足", "下半身", M(0.9f, 11, 0));
                s.Add(side + "ひざ", side + "足", M(0.9f, 6, -0.1f));
                s.Add(side + "足首", side + "ひざ", M(0.9f, 1, 0.2f));
                s.Add(side + "つま先", side + "足首", M(0.9f, 0, -1f));
                s.Add(side + "足IK親", "全ての親", M(0.9f, 0, 0.2f));
                s.Add(side + "足IK", side + "足IK親", M(0.9f, 1, 0.2f));
                s.Add(side + "つま先IK", side + "足IK", M(0.9f, 0, -1f));
            }
            return s;
        }
    }

    /// <summary>ある時刻の元骨格の姿勢。回転はワールド(初期姿勢からの回転量)。</summary>
    public sealed partial class MmdPose
    {
        public MmdSkeleton skeleton;
        public Vector3[] position;
        public Quaternion[] rotation;
        public readonly bool[] footIk = new bool[2], toeIk = new bool[2];   // 0=左 1=右

        public Quaternion Rotation(string name)
        {
            var i = skeleton.Find(name);
            return i < 0 ? Quaternion.identity : rotation[i];
        }

        public Vector3 Position(string name)
        {
            var i = skeleton.Find(name);
            return i < 0 ? Vector3.zero : position[i];
        }

        /// <summary>
        /// frame は30fps基準の小数フレーム。前のフレームに依存しないので、どの順で呼んでも同じになる。
        /// </summary>
        public static MmdPose Evaluate(MmdSkeleton skeleton, VmdMotion motion, float frame, bool mirror, int ikMode,
            (Vector3 move, Quaternion turn)[] offsets = null, IBoneDriver driver = null)
        {
            var n = skeleton.bones.Count;
            var pose = new MmdPose { skeleton = skeleton, position = new Vector3[n], rotation = new Quaternion[n] };
            var localPosition = new Vector3[n];
            var localRotation = new Quaternion[n];
            var done = new bool[n];
            var visiting = new bool[n];          // 付与や親が循環する壊れたモデルで再帰し続けないように
            for (int i = 0; i < n; i++) pose.rotation[i] = Quaternion.identity;

            for (int i = 0; i < n; i++)
            {
                var name = skeleton.bones[i].name;
                var source = mirror ? Swap(name) : name;
                localRotation[i] = Quaternion.identity;
                var cut = skeleton.bones[i].vmdName;
                if (cut != null && !motion.bones.ContainsKey(source)) source = mirror ? Swap(cut) : cut;
                if (motion.bones.TryGetValue(source, out var keys) && keys.Count > 0)
                {
                    var (p, q) = MmdCurve.Bone(keys, frame);
                    if (mirror) { p.x = -p.x; q = new Quaternion(q.x, -q.y, -q.z, q.w); }
                    localPosition[i] = p;
                    localRotation[i] = q;
                }
                // ボーンモーフはキーの姿勢に重ねる
                if (offsets != null) { localPosition[i] += offsets[i].move; localRotation[i] = localRotation[i] * offsets[i].turn; }
            }

            // 親と付与親が先に決まるように解く
            void World(int i, int depth)
            {
                if (done[i] || visiting[i] || depth > n) return;
                visiting[i] = true;
                var b = skeleton.bones[i];
                if (b.append >= 0 && b.append < n && (b.appendRotate || b.appendMove))
                {
                    World(b.append, depth + 1);
                    if (b.appendRotate)
                        localRotation[i] = localRotation[i] * Quaternion.SlerpUnclamped(Quaternion.identity, localRotation[b.append], b.appendRatio);
                    if (b.appendMove) localPosition[i] += localPosition[b.append] * b.appendRatio;
                }
                if (b.parent >= 0 && b.parent < n)
                {
                    World(b.parent, depth + 1);
                    var parent = skeleton.bones[b.parent];
                    pose.rotation[i] = pose.rotation[b.parent] * localRotation[i];
                    pose.position[i] = pose.position[b.parent] + pose.rotation[b.parent] * (b.rest - parent.rest + localPosition[i]);
                }
                else
                {
                    pose.rotation[i] = localRotation[i];
                    pose.position[i] = b.rest + localPosition[i];
                }
                done[i] = true;
            }
            // ikMode 3 は MMD の決まり(表示・IKのキーで切らない限り IK は有効)。PMXの表示に使う
            var modelRules = ikMode == 3 || skeleton.HasIk;
            if (!modelRules)
                for (int i = 0; i < n; i++) World(i, 0);

            PropertyKey property = null;
            if (motion.properties.Count > 0)
                property = motion.properties[MmdCurve.Index(motion.properties, frame, k => k.frame)];
            for (int side = 0; side < 2; side++)
            {
                var prefix = side == 0 ? "左" : "右";
                var other = mirror ? (side == 0 ? "右" : "左") : prefix;
                // ikMode: 0=自動 1=常にIK 2=常にFK
                var on = ikMode == 1 || ikMode == 0 && UsesIk(motion, other);
                var toe = on;
                if (ikMode == 0 && property != null)
                {
                    if (property.ik.TryGetValue(other + "足IK", out var v)) on = v;
                    if (property.ik.TryGetValue(other + "つま先IK", out var t)) toe = t;
                }
                if (ikMode == 3)
                {
                    on = property == null || !property.ik.TryGetValue(prefix + "足IK", out var enabledFoot) || enabledFoot;
                    toe = property == null || !property.ik.TryGetValue(prefix + "つま先IK", out var enabledToe) || enabledToe;
                }
                pose.footIk[side] = on && skeleton.Find(prefix + "足IK") >= 0;
                pose.toeIk[side] = toe && skeleton.Find(prefix + "つま先IK") >= 0;
                if (pose.footIk[side] && !modelRules) pose.SolveLeg(prefix, pose.toeIk[side]);
            }
            if (modelRules)
                pose.EvaluateModel(localPosition, localRotation, i =>
                {
                    var name = skeleton.bones[i].name;
                    if (ikMode == 3)
                    {
                        // 表示・IKのキーの名前は20バイトで切れる
                        if (property == null) return true;
                        return property.ik.TryGetValue(name, out var v) || property.ik.TryGetValue(MmdText.Truncated(name, 20), out v) ? v : true;
                    }
                    for (int side = 0; side < 2; side++)
                    {
                        var prefix = side == 0 ? "左" : "右";
                        if (name == prefix + "足IK") return pose.footIk[side];
                        if (name == prefix + "つま先IK") return pose.toeIk[side];
                    }
                    return property == null || !property.ik.TryGetValue(mirror ? Swap(name) : name, out var enabled) || enabled;
                }, driver);
            return pose;
        }

        /// <summary>足IKのキーがあるか、脚のFKキーがないモーションはIKで解く。FKだけのモーションはFK。</summary>
        static bool UsesIk(VmdMotion m, string side)
        {
            if (m.bones.ContainsKey(side + "足IK") || m.bones.ContainsKey(side + "足IK親")) return true;
            return !m.bones.ContainsKey(side + "足") && !m.bones.ContainsKey(side + "ひざ");
        }

        /// <summary>2ボーンの解析IK。膝の向きはFKの脚の回転から決める(前に曲がり、反転しない)。</summary>
        void SolveLeg(string side, bool toe)
        {
            int hip = skeleton.Find(side + "足"), knee = skeleton.Find(side + "ひざ"), ankle = skeleton.Find(side + "足首");
            int goal = skeleton.Find(side + "足IK"), tip = skeleton.Find(side + "つま先");
            if (hip < 0 || knee < 0 || ankle < 0) return;
            var b = skeleton.bones;
            var upper = b[knee].rest - b[hip].rest;
            var lower = b[ankle].rest - b[knee].rest;
            var target = position[goal] - position[hip];
            var length = Mathf.Clamp(target.magnitude, Mathf.Abs(upper.magnitude - lower.magnitude) + 1e-3f, upper.magnitude + lower.magnitude - 1e-4f);
            var direction = target.sqrMagnitude < 1e-8f ? Vector3.down : target.normalized;

            var forward = rotation[hip] * new Vector3(0, 0, -1);
            var pole = Vector3.ProjectOnPlane(forward, direction);
            if (pole.sqrMagnitude < 1e-6f) pole = Vector3.ProjectOnPlane(rotation[hip] * Vector3.up, direction);
            pole.Normalize();

            var cos = (upper.sqrMagnitude + length * length - lower.sqrMagnitude) / (2 * upper.magnitude * length);
            var angle = Mathf.Acos(Mathf.Clamp(cos, -1, 1));
            var kneeOffset = (direction * Mathf.Cos(angle) + pole * Mathf.Sin(angle)) * upper.magnitude;
            var ankleOffset = direction * length;

            rotation[hip] = Frame(kneeOffset, pole) * Quaternion.Inverse(Frame(upper, new Vector3(0, 0, -1)));
            position[knee] = position[hip] + kneeOffset;
            rotation[knee] = Frame(ankleOffset - kneeOffset, pole) * Quaternion.Inverse(Frame(lower, new Vector3(0, 0, -1)));
            position[ankle] = position[hip] + ankleOffset;

            // 足首の向きは足IKの回転に合わせ、つま先IKがあれば爪先を向ける
            var foot = rotation[goal];
            var toeGoal = skeleton.Find(side + "つま先IK");
            if (toe && toeGoal >= 0 && tip >= 0)
            {
                var from = foot * (b[tip].rest - b[ankle].rest);
                var to = position[toeGoal] - position[ankle];
                if (to.sqrMagnitude > 1e-6f && from.sqrMagnitude > 1e-6f) foot = Quaternion.FromToRotation(from, to) * foot;
            }
            rotation[ankle] = foot;
            if (tip >= 0)
            {
                position[tip] = position[ankle] + foot * (b[tip].rest - b[ankle].rest);
                rotation[tip] = foot;
            }
        }

        static Quaternion Frame(Vector3 along, Vector3 pole)
        {
            var z = Vector3.ProjectOnPlane(pole, along);
            if (z.sqrMagnitude < 1e-8f) z = Vector3.ProjectOnPlane(Vector3.up, along);
            return Quaternion.LookRotation(z.normalized, along.normalized);
        }

        public static string Swap(string name) =>
            name.StartsWith("左") ? "右" + name.Substring(1) : name.StartsWith("右") ? "左" + name.Substring(1) : name;
    }
}
