using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public struct ClipUse { public Clip clip; public double seconds; }

    /// <summary>ある時刻の状態。毎回プロジェクトだけから作るので、順序や前フレームに依存しない。</summary>
    public sealed class FrameInfo
    {
        public double frame, seconds;
        public ShotState state;
        public readonly Dictionary<string, float> effects = new Dictionary<string, float>();
        public int camera, previousCamera = -1;
        public Transition transition;
        public float transitionT = 1;
        public ShotState previousCameraState;
        public ClipUse[] current, previous;
        public float[] blend;
        public (string expression, float t)[] face;   // 直前の表情と、そこからの混ざり具合
        public float Fx(string id) => effects.TryGetValue(id, out var v) ? v : 0;
    }

    public static class Evaluator
    {
        public static bool Audible(VideoProject p, Track t) => !t.muted && (t.solo || !p.tracks.Any(x => x.solo && x.target == t.target));

        public static FrameInfo Evaluate(VideoProject p, double frame, string baseJson = null)
        {
            var info = new FrameInfo { frame = frame, seconds = p.Time(frame) };
            var state = info.state = JsonUtility.FromJson<ShotState>(baseJson ?? JsonUtility.ToJson(p.baseState));
            var actors = state.actors.Count;

            // カメラの切り替え
            Cut cut = null; var before = 0;
            foreach (var c in p.cuts.OrderBy(c => c.frame))
            {
                if (c.frame > frame) break;
                before = cut?.camera ?? 0;
                cut = c;
            }
            info.camera = cut?.camera ?? 0;
            if (cut != null && cut.transition != Transition.Cut && cut.duration > 0 && frame < cut.frame + cut.duration && cut.frame > 0)
            {
                info.previousCamera = before;
                info.transition = cut.transition;
                info.transitionT = (float)((frame - cut.frame) / cut.duration);
                var other = JsonUtility.FromJson<ShotState>(JsonUtility.ToJson(state));
                Apply(p, other, "camera" + before, frame, info);
                info.previousCameraState = other;
            }

            Apply(p, state, "camera" + info.camera, frame, info);
            Apply(p, state, "scene", frame, info);
            for (int i = 0; i < actors; i++) Apply(p, state, "actor" + i, frame, info);
            if (info.previousCameraState != null)
            {
                info.previousCameraState.actors = state.actors;
                var camera = info.previousCameraState.camera;
                var post = info.previousCameraState.post;
                var other = JsonUtility.FromJson<ShotState>(JsonUtility.ToJson(state));
                other.camera = camera; other.post.dof = post.dof; other.post.focusOffset = post.focusOffset;
                info.previousCameraState = other;
            }

            // 動きの区間
            info.current = new ClipUse[actors]; info.previous = new ClipUse[actors]; info.blend = new float[actors];
            info.face = new (string, float)[actors];
            var warped = WarpedSeconds(p, frame);
            for (int i = 0; i < actors; i++)
            {
                var clips = p.clips.Where(c => c.actor == i).OrderBy(c => c.start).ToList();
                var index = -1;
                for (int k = 0; k < clips.Count; k++) if (clips[k].start <= frame) index = k;
                if (index < 0 && clips.Count > 0) index = 0;
                info.blend[i] = 1;
                if (index >= 0)
                {
                    var clip = clips[index];
                    info.current[i] = new ClipUse { clip = clip, seconds = Local(p, clip, frame, warped) };
                    var since = frame - clip.start;
                    if (index > 0 && clip.blend > 0 && since >= 0 && since < clip.blend)
                    {
                        info.previous[i] = new ClipUse { clip = clips[index - 1], seconds = Local(p, clips[index - 1], frame, warped) };
                        info.blend[i] = Curves.Ease(Interp.EaseInOut, (float)(since / clip.blend));
                    }
                }

                // 表情の切り替えは0.2秒かけて混ぜる
                var track = p.Find("actor" + i, "expression");
                if (track != null && Audible(p, track) && track.keys.Count > 1)
                {
                    var k = Curves.IndexAt(track.keys, frame);
                    var length = p.Fps * 0.2;
                    if (k > 0 && frame - track.keys[k].frame < length)
                        info.face[i] = (track.keys[k - 1].s, (float)((frame - track.keys[k].frame) / length));
                }
            }

            foreach (var span in p.contacts)
            {
                if (actors < 2 || frame < span.start || frame > span.end) continue;
                var c = JsonUtility.FromJson<Contact>(JsonUtility.ToJson(span.contact));
                var fade = Mathf.Max(1, span.fade);
                c.weight *= Mathf.SmoothStep(0, 1, Mathf.Min(1, (float)Math.Min(frame - span.start, span.end - frame) / fade));
                c.pose = "";
                state.contacts.Add(c);
            }
            if (p.contacts.Count > 0) state.autoDistance = false;

            var mmd = p.mmdCamera;
            if (mmd != null && mmd.enabled && !string.IsNullOrEmpty(mmd.path))
            {
                var aspect = p.output.width / (float)Mathf.Max(1, p.output.height);
                var view = Mmd.MmdCamera.Evaluate(Mmd.MmdLibrary.TryLoad(mmd.path), mmd, info.seconds, 0, aspect);
                if (view.HasValue)
                {
                    state.camera.free = true;
                    state.camera.position = view.Value.position;
                    state.camera.euler = view.Value.euler;
                    state.camera.focalLength = Mmd.MmdCamera.FocalLength(view.Value.fov, aspect);
                    state.camera.orthographic = view.Value.orthographic;
                    info.previousCameraState = null;
                    info.transitionT = 1;
                }
            }

            if (!string.IsNullOrEmpty(p.mmdLight))
            {
                var motion = Mmd.MmdLibrary.TryLoad(p.mmdLight);
                var at = (float)(info.seconds * Mmd.VmdMotion.Fps);
                Mmd.MmdLight.Apply(motion, at, state.lighting.key);
                // カメラの切り替え中に描く直前の構図にも、同じ照明を当てる
                Mmd.MmdLight.Apply(motion, at, info.previousCameraState?.lighting.key);
            }

            var shake = info.Fx("shake");
            if (shake > 0)
            {
                var t = (float)info.seconds * 1.7f;
                float N(float y) => Mathf.PerlinNoise(t, y) - 0.5f;
                state.camera.euler += new Vector3(N(3.1f), N(17.3f), N(41.7f) * 0.5f) * (shake * 3f);
                state.camera.position += new Vector3(N(5.5f), N(9.9f), N(13.3f)) * (shake * 0.03f);
            }
            return info;
        }

        static void Apply(VideoProject p, ShotState state, string target, double frame, FrameInfo info)
        {
            var actor = target.StartsWith("actor") ? int.Parse(target.Substring(5)) : 0;
            foreach (var track in p.tracks)
            {
                if (track.target != target || track.keys.Count == 0 || !Audible(p, track)) continue;
                var channel = Channels.Get(target, track.channel);
                if (channel == null) continue;
                if (channel.text) { channel.setText(state, actor, Curves.Text(track.keys, frame)); continue; }
                var size = track.keys[0].v.Length;
                var v = new float[size];
                if (channel.discrete) Array.Copy(track.keys[Mathf.Max(0, Curves.IndexAt(track.keys, frame))].v, v, size);
                else for (int c = 0; c < size; c++) v[c] = Curves.Value(track.keys, frame, c, p.Fps);
                if (channel.group == "fx") info.effects[channel.name] = v[0];
                else channel.set(state, actor, v);
            }
        }

        /// <summary>「時間の速さ」を積み上げた、動きの進み具合(秒)。</summary>
        public static double WarpedSeconds(VideoProject p, double frame)
        {
            var track = p.Find("scene", "speed");
            if (track == null || track.keys.Count == 0 || !Audible(p, track)) return p.Time(frame);
            double total = 0;
            var whole = (int)Math.Floor(frame);
            for (int f = 0; f < whole; f++) total += Curves.Value(track.keys, f + 0.5, 0, p.Fps);
            if (frame > whole) total += Curves.Value(track.keys, whole + 0.5 * (frame - whole), 0, p.Fps) * (frame - whole);
            return total / p.Fps;
        }

        static double Local(VideoProject p, Clip clip, double frame, double warped)
        {
            var seconds = warped - WarpedSeconds(p, clip.start);
            return Math.Max(0, seconds) * clip.speed + clip.offset;
        }
    }
}
