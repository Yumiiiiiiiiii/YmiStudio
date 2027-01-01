using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public class FramingDef
    {
        public string id, name, cut;    // cut: 画面下端の基準
        public float focal, yaw, pitch, roll, headroom, panY;
        public FramingDef(string id, string name, string cut, float focal, float headroom = 0.08f, float yaw = 0, float pitch = 0, float roll = 0, float panY = 0)
        { this.id = id; this.name = name; this.cut = cut; this.focal = focal; this.headroom = headroom; this.yaw = yaw; this.pitch = pitch; this.roll = roll; this.panY = panY; }
    }

    public static class Framing
    {
        public static readonly List<FramingDef> All = new List<FramingDef>
        {
            new FramingDef("face", "顔アップ", "face", 105, 0.02f),
            new FramingDef("bust", "バストアップ", "bust", 85, 0.08f),
            new FramingDef("upper", "上半身", "upper", 85),
            new FramingDef("waist", "腰上", "waist", 70),
            new FramingDef("thigh", "膝上", "thigh", 70),
            new FramingDef("full", "全身", "full", 85, 0.07f),
            new FramingDef("overhead", "俯瞰", "waist", 50, 0.1f, 8, 24),
            new FramingDef("low", "ローアングル", "full", 35, 0.08f, -12, -14),
            new FramingDef("dutch", "斜め構図", "upper", 70, 0.1f, 14, 3, 12),
            new FramingDef("selfie", "自撮り風", "bust", 28, 0.1f, 14, 14, -8),
            new FramingDef("profile", "横顔", "bust", 105, 0.08f, 68),
            new FramingDef("icon", "SNSアイコン", "icon", 85, 0.13f),
            new FramingDef("idphoto", "証明写真風", "bust", 135, 0.1f),
            new FramingDef("product", "商品紹介", "full", 70, 0.1f, 18, 6),
            new FramingDef("phone", "スマホ壁紙", "full", 70, 0.2f),
            new FramingDef("pc", "PC壁紙", "waist", 70, 0.1f),
        };

        public static FramingDef Get(string id) => All.FirstOrDefault(f => f.id == id) ?? All[1];

        public static void ApplyPreset(CameraState c, string id)
        {
            var f = Get(id);
            c.framing = f.id; c.focalLength = f.focal; c.yaw = f.yaw; c.pitch = f.pitch; c.roll = f.roll;
            c.zoom = 1; c.pan = new Vector2(0, f.panY);
            c.free = false;
        }

        /// <summary>被写体が切れない距離を求めてカメラを置く。戻り値は注視点。</summary>
        public static Vector3 Place(Camera cam, CameraState state, IList<AvatarRig> rigs, List<Vector3> points, float aspect)
        {
            if (state.free) return PlaceFree(cam, state, rigs, aspect);
            var def = Get(state.framing);
            float top = float.MinValue, bottom = float.MaxValue;
            var keep = new List<Vector3>();   // 横方向にも必ず収める点
            var hands = new List<Vector3>();  // 手は袖や指先のぶん余白を多めに取る

            foreach (var rig in rigs)
            {
                var head = rig.Bone(HumanBodyBones.Head).position;
                var chest = (rig.Bone(HumanBodyBones.Chest) ?? rig.Bone(HumanBodyBones.Spine)).position;
                var hips = rig.Bone(HumanBodyBones.Hips).position;
                var knee = rig.Bone(HumanBodyBones.RightLowerLeg).position;
                var u = rig.HeadUnit;
                // 耳や帽子を含めた頭頂
                var crown = head.y + u * 1.02f;
                foreach (var p in points)
                    if (p.y > crown && p.y < head.y + u * 1.6f && (new Vector2(p.x, p.z) - new Vector2(head.x, head.z)).sqrMagnitude < u * u * 1.3f)
                        crown = p.y;
                top = Mathf.Max(top, crown);

                float cut;
                switch (def.cut)
                {
                    case "face": cut = head.y - u * 0.28f; break;
                    case "icon": cut = head.y - u * 0.5f; break;
                    case "bust": cut = chest.y - u * 0.25f; break;
                    case "upper": cut = Mathf.Lerp(chest.y, hips.y, 0.75f); break;
                    case "waist": cut = hips.y - u * 0.35f; break;
                    case "thigh": cut = Mathf.Min(hips.y - rig.LegLength * 0.33f, knee.y + 0.06f); break;
                    default: cut = 0; break;
                }
                bottom = Mathf.Min(bottom, cut);

                keep.Add(head + Vector3.right * u * 0.62f); keep.Add(head - Vector3.right * u * 0.62f);
                foreach (var b in new[] { HumanBodyBones.LeftMiddleDistal, HumanBodyBones.RightMiddleDistal, HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
                {
                    var t = rig.Bone(b);
                    // 自撮りはカメラを持って伸ばした腕まで収めると顔が小さくなるので、顔の近くの手だけ残す
                    if (t != null && t.position.y >= cut && (def.id != "selfie" || (t.position - head).magnitude < u * 1.8f)) hands.Add(t.position);
                }
            }

            var full = def.cut == "full";
            if (full && points.Count > 0)
            {
                foreach (var p in points) { bottom = Mathf.Min(bottom, p.y); top = Mathf.Max(top, p.y); }
                bottom = Mathf.Max(bottom, -0.02f);
            }

            var span = Mathf.Max(0.1f, top - bottom);
            var headroom = span * def.headroom;
            var footroom = full ? span * 0.05f : 0;
            var viewTop = top + headroom;
            var viewBottom = bottom - footroom;

            // 左右の中心
            float cx = 0, cz = 0;
            foreach (var rig in rigs)
            {
                var a = rig.Bone(HumanBodyBones.Head).position;
                var b = rig.Bone(full ? HumanBodyBones.Hips : HumanBodyBones.Chest) ?? rig.Bone(HumanBodyBones.Spine);
                cx += (a.x + b.position.x) * 0.5f; cz += (a.z + b.position.z) * 0.5f;
            }
            cx /= rigs.Count; cz /= rigs.Count;
            var target = new Vector3(cx, (viewTop + viewBottom) * 0.5f, cz);

            var rotation = Quaternion.Euler(state.pitch, 180 + state.yaw, 0);
            var inverse = Quaternion.Inverse(rotation);

            var vfov = 2 * Mathf.Atan(12f / Mathf.Max(10, state.focalLength));    // センサー縦24mm基準
            if (aspect < 1) vfov = 2 * Mathf.Atan(18f / Mathf.Max(10, state.focalLength));
            var tanV = Mathf.Tan(vfov * 0.5f);
            var tanH = tanV * aspect;

            // 高さに合わせた距離。横は必須点が入るまで引く
            var distance = (viewTop - viewBottom) * 0.5f / tanV;
            foreach (var p in keep)
            {
                var v = inverse * (p - target);
                distance = Mathf.Max(distance, -v.z + Mathf.Abs(v.x) / (tanH * 0.94f));
            }
            foreach (var p in hands)
            {
                var v = inverse * (p - target);
                distance = Mathf.Max(distance, -v.z + Mathf.Abs(v.x) / (tanH * 0.86f));
            }
            if (full || rigs.Count > 1)
            {
                // 髪や衣装の端まで入れる。上下の端も遠近を考慮する
                foreach (var p in points)
                {
                    // 寄りの構図では下端より下の点(脚など)を無視する
                    if (!full && p.y < bottom) continue;
                    var v = inverse * (p - target);
                    distance = Mathf.Max(distance, -v.z + Mathf.Abs(v.x) / (tanH * 0.96f));
                    if (full) distance = Mathf.Max(distance, -v.z + Mathf.Abs(v.y) / (tanV * 0.97f));
                }
            }
            if (!full)
            {
                var crown = inverse * (new Vector3(cx, top, cz) - target);
                distance = Mathf.Max(distance, -crown.z + Mathf.Abs(crown.y) / (tanV * 0.97f) + 0.05f);
            }

            // 傾けた構図は角が切れやすいので少し引く
            distance *= 1 + Mathf.Abs(Mathf.Sin(state.roll * Mathf.Deg2Rad)) * 0.6f;
            var zoomed = distance / Mathf.Max(0.1f, state.zoom);
            // 横に広がって引いた場合は、下端を揃えるために注視点を上げない
            var viewHeight = 2 * distance * tanV;
            if (!full && viewHeight > (viewTop - viewBottom) * 1.02f)
                // 床より下まで写る場合は、全身が中央に来る位置で止める
                target.y = Mathf.Max(viewTop - viewHeight * 0.5f, viewTop * 0.475f);
            // 寄る場合は顔側を残す
            if (state.zoom > 1) target.y += (viewTop - target.y) * (1 - 1 / state.zoom);

            var frameHeight = 2 * zoomed * tanV;
            var look = target + rotation * new Vector3(-state.pan.x * frameHeight * aspect, -state.pan.y * frameHeight, 0);

            cam.transform.rotation = rotation * Quaternion.Euler(0, 0, state.roll);
            cam.transform.position = look - rotation * Vector3.forward * zoomed;
            cam.orthographic = state.orthographic;
            cam.orthographicSize = frameHeight * 0.5f;
            cam.fieldOfView = vfov * Mathf.Rad2Deg;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 80f;
            cam.aspect = aspect;
            return target;
        }

        public static float VerticalFov(float focalLength, float aspect) =>
            2 * Mathf.Atan((aspect < 1 ? 18f : 12f) / Mathf.Max(10, focalLength)) * Mathf.Rad2Deg;   // センサー縦24mm基準

        static Vector3 PlaceFree(Camera cam, CameraState state, IList<AvatarRig> rigs, float aspect)
        {
            var rotation = Quaternion.Euler(state.euler);
            cam.transform.SetPositionAndRotation(state.position, rotation);
            // 注視点はカメラの正面で、人物の頭までの距離
            var head = Vector3.zero;
            foreach (var rig in rigs) head += rig.Bone(HumanBodyBones.Head).position;
            head /= rigs.Count;
            var distance = Mathf.Max(0.2f, Vector3.Dot(head - state.position, rotation * Vector3.forward));
            cam.orthographic = state.orthographic;
            cam.fieldOfView = VerticalFov(state.focalLength, aspect);
            cam.orthographicSize = distance * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * 0.5f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 80f;
            cam.aspect = aspect;
            return state.position + rotation * Vector3.forward * distance;
        }
    }
}
