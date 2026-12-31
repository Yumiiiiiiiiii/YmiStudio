using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>2人ポーズを撮影設定へ書き込む。衣装・質感・揺れ物・EXメニューの値は変えない。</summary>
    public static class DuoApply
    {
        /// <param name="heights">2人の身長(m, 撮影上の大きさを含む)。</param>
        /// <param name="legs">2人の脚の長さ(m)。</param>
        public static void Apply(ShotState state, DuoDef def, bool swapRoles, bool mirror, float[] heights, float[] legs)
        {
            if (state.actors.Count < 2) return;
            var height = (heights[0] + heights[1]) * 0.5f;
            var center = (state.actors[0].position + state.actors[1].position) * 0.5f;
            center.y = 0;
            for (int i = 0; i < 2; i++)
            {
                var roleA = (i == 0) != swapRoles;
                var pose = roleA ? def.a : def.b;
                var place = roleA ? def.placeA : def.placeB;
                var actor = state.actors[i];
                actor.mirror = mirror;
                ShotPresets.SetPose(actor, pose.id);     // 手の調整・骨の調整を戻し、ポーズの小物を持たせる
                actor.position = center + new Vector3((mirror ? -place.x : place.x) * height, (roleA ? def.liftA : def.liftB) * height, place.y * height);
                actor.yaw = mirror ? -place.z : place.z;
                actor.gaze = roleA ? def.gazeA : def.gazeB;
                actor.expressionId = pose.expression;
                actor.expressionWeight = 1;
                actor.shapes.Clear();
                actor.headYaw = actor.headPitch = actor.headRoll = actor.eyeYaw = actor.eyePitch = 0;
                actor.headToCamera = 0.35f;
                actor.eyesToCamera = 1;
                // 身長差: しゃがむ役は、相手より高い分だけ腰を落とす
                var crouch = roleA ? def.crouchA : def.crouchB;
                if (crouch > 0) crouch = Mathf.Clamp(crouch + (heights[i] - heights[1 - i]) / Mathf.Max(0.2f, legs[i]), 0, 0.45f);
                actor.crouch = crouch;
            }

            state.contacts.Clear();
            foreach (var source in def.contacts)
            {
                var c = JsonUtility.FromJson<Contact>(JsonUtility.ToJson(source));
                c.actor = swapRoles ? 1 - source.actor : source.actor;
                if (mirror)
                {
                    c.limb = c.limb == Limb.LeftHand ? Limb.RightHand : c.limb == Limb.RightHand ? Limb.LeftHand : c.limb;
                    c.point = Mirrored(c.point);
                    c.offset.x = -c.offset.x;
                }
                c.pose = state.actors[c.actor].poseId;
                state.contacts.Add(c);
            }

            state.duoId = def.id;
            var camera = state.camera;
            if (!camera.locked)
            {
                Framing.ApplyPreset(camera, def.framing);
                camera.yaw = mirror ? -def.camYaw : def.camYaw;
                camera.pitch += def.camPitch;
            }
            state.focusActor = -1;
            if (!string.IsNullOrEmpty(def.background)) ShotPresets.SetBackground(state, def.background);
        }

        public static BodyPoint Mirrored(BodyPoint p)
        {
            switch (p)
            {
                case BodyPoint.LeftHand: return BodyPoint.RightHand;
                case BodyPoint.RightHand: return BodyPoint.LeftHand;
                case BodyPoint.LeftShoulder: return BodyPoint.RightShoulder;
                case BodyPoint.RightShoulder: return BodyPoint.LeftShoulder;
                case BodyPoint.LeftUpperArm: return BodyPoint.RightUpperArm;
                case BodyPoint.RightUpperArm: return BodyPoint.LeftUpperArm;
                case BodyPoint.LeftForearm: return BodyPoint.RightForearm;
                case BodyPoint.RightForearm: return BodyPoint.LeftForearm;
                case BodyPoint.LeftCheek: return BodyPoint.RightCheek;
                case BodyPoint.RightCheek: return BodyPoint.LeftCheek;
                case BodyPoint.LeftWaist: return BodyPoint.RightWaist;
                case BodyPoint.RightWaist: return BodyPoint.LeftWaist;
                case BodyPoint.MeetLeft: return BodyPoint.MeetRight;
                case BodyPoint.MeetRight: return BodyPoint.MeetLeft;
                default: return p;
            }
        }

        /// <summary>立ち位置と向きを入れ替える(ポーズや衣装は本人のまま)。</summary>
        public static void SwapPositions(ShotState state)
        {
            if (state.actors.Count < 2) return;
            var a = state.actors[0]; var b = state.actors[1];
            (a.position.x, b.position.x) = (b.position.x, a.position.x);
            (a.position.z, b.position.z) = (b.position.z, a.position.z);
            (a.yaw, b.yaw) = (b.yaw, a.yaw);
        }

        public static void FaceEachOther(ShotState state, float amount)
        {
            if (state.actors.Count < 2) return;
            for (int i = 0; i < 2; i++)
            {
                var to = state.actors[1 - i].position - state.actors[i].position;
                state.actors[i].yaw = Mathf.LerpAngle(0, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, amount);
            }
        }

        public static void SetDistance(ShotState state, float distance)
        {
            if (state.actors.Count < 2) return;
            var a = state.actors[0].position; var b = state.actors[1].position;
            var mid = (a + b) * 0.5f;
            var axis = new Vector3(b.x - a.x, 0, b.z - a.z);
            axis = axis.sqrMagnitude < 1e-4f ? Vector3.right : axis.normalized;
            state.actors[0].position = new Vector3(mid.x, a.y, mid.z) - axis * distance * 0.5f;
            state.actors[1].position = new Vector3(mid.x, b.y, mid.z) + axis * distance * 0.5f;
        }
    }
}
