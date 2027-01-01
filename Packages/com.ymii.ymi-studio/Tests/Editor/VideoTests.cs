using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Ymi.PhotoStudio.Tests
{
    public class VideoTests
    {
        static List<Key> Keys(params (int f, float v, Interp i)[] items) =>
            items.Select(x => new Key { frame = x.f, v = new[] { x.v }, interp = x.i }).ToList();

        [Test]
        public void CurvesHitKeysAndDoNotOvershoot()
        {
            var keys = Keys((0, 0, Interp.Smooth), (30, 10, Interp.Smooth), (60, 10, Interp.Constant), (90, 0, Interp.Linear));
            Assert.AreEqual(0, Curves.Value(keys, 0, 0, 30), 1e-4);
            Assert.AreEqual(10, Curves.Value(keys, 30, 0, 30), 1e-4);
            Assert.AreEqual(10, Curves.Value(keys, 75, 0, 30), 1e-4, "一定の区間は次のキーまで保つ");
            for (int f = 0; f <= 90; f++) Assert.That(Curves.Value(keys, f, 0, 30), Is.InRange(-0.001f, 10.001f));
        }

        [Test]
        public void AnglesTakeShortWayButKeepExplicitTurns()
        {
            Assert.AreEqual(370, Curves.Unwrap(350, 10), 1e-4);
            var spin = Keys((0, 0, Interp.Linear), (60, 720, Interp.Linear));
            Assert.AreEqual(360, Curves.Value(spin, 30, 0, 30), 1e-3);
        }

        [Test]
        public void ReduceKeepsShapeWithinTolerance()
        {
            var keys = Enumerable.Range(0, 101).Select(i => new Key { frame = i, v = new[] { i < 50 ? i * 0.1f : 5f }, interp = Interp.Linear }).ToList();
            var reduced = Curves.Reduce(keys, 0.001f);
            Assert.That(reduced.Count, Is.LessThanOrEqualTo(4));
            foreach (var k in keys) Assert.AreEqual(k.v[0], Curves.Value(reduced, k.frame, 0, 30), 0.002);
        }

        static VideoProject Sample()
        {
            var p = new VideoProject { frames = 120 };
            Curves.Set(p.Get("actor0", "yaw").keys, 0, new[] { 0f }, "", Interp.Linear);
            Curves.Set(p.Get("actor0", "yaw").keys, 60, new[] { 90f }, "", Interp.Linear);
            Curves.Set(p.Get("actor0", "expression").keys, 0, null, "smile", Interp.Constant);
            Curves.Set(p.Get("actor0", "expression").keys, 30, null, "wink_l", Interp.Constant);
            p.cuts.Add(new Cut { frame = 40, camera = 1, transition = Transition.Crossfade, duration = 10 });
            return p;
        }

        [Test]
        public void EvaluationDependsOnlyOnTheFrame()
        {
            var p = Sample();
            var a = Evaluator.Evaluate(p, 45);
            Evaluator.Evaluate(p, 110);
            Evaluator.Evaluate(p, 3);
            var b = Evaluator.Evaluate(p, 45);
            Assert.AreEqual(JsonUtility.ToJson(a.state), JsonUtility.ToJson(b.state));
            Assert.AreEqual(67.5f, a.state.actors[0].yaw, 1e-3);
            Assert.AreEqual("wink_l", a.state.actors[0].expressionId);
            Assert.AreEqual(1, a.camera);
            Assert.AreEqual(0, a.previousCamera);
            Assert.AreEqual(0.5f, a.transitionT, 1e-4);
        }

        [Test]
        public void MuteSoloAndFpsChange()
        {
            var p = Sample();
            p.Find("actor0", "yaw").muted = true;
            Assert.AreEqual(0, Evaluator.Evaluate(p, 45).state.actors[0].yaw, 1e-4);
            p.Find("actor0", "yaw").muted = false;
            p.SetFps(60, 1);
            Assert.AreEqual(240, p.frames);
            Assert.AreEqual(67.5f, Evaluator.Evaluate(p, 90).state.actors[0].yaw, 1e-3, "秒で見た時刻は同じ値");
        }

        [Test]
        public void SpeedChangesMotionTimeOnly()
        {
            var p = new VideoProject { frames = 90 };
            p.clips.Add(new Clip { actor = 0, kind = "motion", id = "wave_hand", start = 0, length = 90 });
            Curves.Set(p.Get("scene", "speed").keys, 0, new[] { 0.5f }, "", Interp.Constant);
            Assert.AreEqual(1.0, Evaluator.Evaluate(p, 60).current[0].seconds, 1e-3);
        }

        [Test]
        public void BuiltInContentIsComplete()
        {
            Assert.That(MotionLibrary.All.Count, Is.GreaterThanOrEqualTo(40));
            Assert.That(DuoMotions.All.Count, Is.GreaterThanOrEqualTo(20));
            Assert.That(Content.Templates.Count, Is.GreaterThanOrEqualTo(20));
            Assert.That(Content.Moves.Count, Is.GreaterThanOrEqualTo(20));
            CollectionAssert.AllItemsAreUnique(MotionLibrary.All.Select(m => m.id));
            var poses = new HashSet<string>(PoseLibrary.All.Select(x => x.id)) { PoseLibrary.MotionBase };
            foreach (var m in MotionLibrary.All) foreach (var k in m.keys) Assert.IsTrue(poses.Contains(k.pose), m.id + ": " + k.pose);
            var duos = new HashSet<string>(PoseLibrary.Duos.Select(d => d.id));
            foreach (var d in DuoMotions.All) foreach (var s in d.steps) Assert.IsTrue(duos.Contains(s.pose), d.id + ": " + s.pose);
            foreach (var t in Content.Templates)
            {
                foreach (var part in t.motions.Split(' '))
                {
                    var id = part.Split('@')[0];
                    Assert.IsTrue(t.pair ? DuoMotions.All.Any(d => d.id == id) : MotionLibrary.All.Any(m => m.id == id), t.id + ": " + id);
                }
                foreach (var part in t.cameras.Split(' ')) Assert.IsTrue(Content.Moves.Any(m => m.id == part.Split('@')[0]), t.id + ": " + part);
                Assert.AreEqual(t.lighting, LightingLibrary.Get(t.lighting).id, t.id);
                Assert.AreEqual(t.filter, FilterLibrary.Get(t.filter).id, t.id);
                Assert.AreEqual(t.background, BackgroundLibrary.Get(t.background).id, t.id);
            }
        }

        [Test]
        public void OrbitKeysNeverJumpByAFullTurn()
        {
            var p = new VideoProject();
            Content.AddMove(p, 0, Content.Move("full_orbit"), 0, 120, new Subject { height = 1.4f, facing = 0 });
            var yaw = p.Find("camera0", "yaw").keys;
            for (int i = 1; i < yaw.Count; i++) Assert.That(Mathf.Abs(yaw[i].v[0] - yaw[i - 1].v[0]), Is.LessThan(90));
            Assert.AreEqual(360, Mathf.Abs(yaw[yaw.Count - 1].v[0] - yaw[0].v[0]), 0.5f);
        }

        [Test]
        public void EncoderArgumentsAndSafePaths()
        {
            var o = new OutputSettings { fpsNum = 30000, fpsDen = 1001 };
            var args = FFmpeg.EncodeArgs(o, 1920, 1080, "out file.mp4");
            StringAssert.Contains("-framerate 30000/1001", args);
            StringAssert.Contains("vflip", args);
            StringAssert.Contains("yuv420p", args);
            Assert.IsNotNull(FFmpeg.Validate(new OutputSettings { format = "webm", codec = "h264" }));
            var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "yps-video-test-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(folder);
            try
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "a.mp4"), "x");
                Assert.AreEqual("a_2.mp4", System.IO.Path.GetFileName(RenderJob.FreePath(folder, "a", ".mp4")));
            }
            finally { System.IO.Directory.Delete(folder, true); }
        }

        [Test]
        public void WaitingJobsNeverShareAnOutput()
        {
            var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "yps-video-test-" + System.Guid.NewGuid().ToString("N"));
            var job = new RenderJob { output = System.IO.Path.Combine(folder, "a.mp4"), State = JobState.Done };
            RenderQueue.Jobs.Add(job);
            try { Assert.AreEqual("a_2.mp4", System.IO.Path.GetFileName(RenderJob.FreePath(folder, "a", ".mp4"))); }
            finally { RenderQueue.Jobs.Remove(job); }
        }

        [Test]
        public void DraggedKeyPassesOthersWithoutDeletingThem()
        {
            var keys = Keys((0, 0, Interp.Linear), (60, 1, Interp.Linear), (90, 2, Interp.Linear));
            var moved = keys[1];
            moved.frame = 90;
            Curves.Order(keys);
            Assert.AreEqual(3, keys.Count, "ドラッグの途中では消さない");
            moved.frame = 120;
            Curves.Order(keys);
            Assert.AreSame(moved, keys[2]);
            Assert.AreEqual(2, Curves.Value(keys, 90, 0, 30), 1e-4);
            moved.frame = 90;
            Curves.Settle(keys, new[] { moved });
            Assert.AreEqual(2, keys.Count);
            Assert.Contains(moved, keys);
        }

        [Test]
        public void TextKeysStayTextAfterReload()
        {
            var p = Sample().Clone();
            Assert.IsNull(p.Find("actor0", "expression").keys[0].v);
            Assert.IsNotNull(p.Find("actor0", "yaw").keys[0].v);
        }

        [Test]
        public void ProjectRoundTripsThroughJson()
        {
            var p = Sample();
            p.audio.Add(new AudioItem { path = "a.wav", lipActor = 0 });
            var copy = p.Clone();
            Assert.AreEqual(JsonUtility.ToJson(p), JsonUtility.ToJson(copy));
        }
    }
}
