using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Ymi.PhotoStudio.Mmd;

namespace Ymi.PhotoStudio.Tests
{
    /// <summary>独自の物理演算と評価。形とモーションは全てここで作る。</summary>
    public class MmdPhysicsTests
    {
        const float Dt = 1f / 60;

        static MmdModel.RigidBody Ball(Vector3 position, bool dynamic = true, float radius = 0.5f, int group = 0, int mask = 0xffff) => new MmdModel.RigidBody
        {
            position = position, size = new Vector3(radius, 0, 0), shape = MmdModel.ShapeType.Sphere, mass = 1, group = group, mask = mask, friction = 0.5f,
            mode = dynamic ? MmdModel.BodyMode.Physics : MmdModel.BodyMode.FollowBone,
        };

        static MmdSimWorld Floorless()
        {
            var world = new MmdSimWorld();
            world.Settings.ground = false;
            return world;
        }

        static void Run(MmdSimWorld world, float seconds)
        {
            var x = world.bodies.Select(b => b.x).ToArray();
            var q = world.bodies.Select(b => b.q).ToArray();
            for (int i = 0, n = Mathf.RoundToInt(seconds / Dt); i < n; i++) world.Step(Dt, x, q);
        }

        [Test]
        public void FreeFallMatchesGravity()
        {
            var world = Floorless();
            var body = world.Add(Ball(new Vector3(0, 100, 0)));
            Run(world, 1);
            Assert.AreEqual(100 - world.Settings.gravity / 2, body.x.y, 0.2f);
        }

        [Test]
        public void BodiesRestOnTheGroundAndOnEachShape()
        {
            foreach (var shape in new[] { MmdModel.ShapeType.Sphere, MmdModel.ShapeType.Box, MmdModel.ShapeType.Capsule })
            {
                var world = Floorless();
                var floor = Ball(Vector3.zero, false);
                floor.shape = MmdModel.ShapeType.Box;
                floor.size = new Vector3(5, 1, 5);
                world.Add(floor);
                var source = Ball(new Vector3(0, 4, 0));
                source.shape = shape;
                source.size = new Vector3(0.5f, shape == MmdModel.ShapeType.Capsule ? 1 : 0.5f, 0.5f);
                var body = world.Add(source);
                Run(world, 3);
                Assert.AreEqual(shape == MmdModel.ShapeType.Capsule ? 2f : 1.5f, body.x.y, 0.1f, shape.ToString());
                Assert.Less(body.v.magnitude, 0.5f, shape.ToString());
            }
        }

        [Test]
        public void CollisionNeedsBothMasks()
        {
            var world = new MmdSimWorld();
            var a = world.Add(Ball(Vector3.zero, group: 0, mask: 1 << 1));
            var b = world.Add(Ball(Vector3.zero, group: 1, mask: 1 << 0));
            var c = world.Add(Ball(Vector3.zero, group: 2, mask: 0xffff));
            Assert.IsTrue(MmdSimWorld.Collides(a, b));
            Assert.IsFalse(MmdSimWorld.Collides(a, c));
            Assert.IsFalse(MmdSimWorld.Collides(c, a));
        }

        static MmdModel.Joint Hinge(Vector3 at) => new MmdModel.Joint { position = at, turnLower = Vector3.one, turnUpper = -Vector3.one };

        [Test]
        public void JointsKeepLengthAndAngleLimitsAndSprings()
        {
            // 下限 > 上限は制限なし: 横に伸ばした振り子は長さを保って下がる
            var world = Floorless();
            var root = world.Add(Ball(new Vector3(0, 10, 0), false));
            var tip = world.Add(Ball(new Vector3(3, 10, 0)));
            world.Join(Hinge(new Vector3(0, 10, 0)), root, tip);
            var lowest = 10f;
            for (int i = 0; i < 60; i++) { Run(world, Dt); lowest = Mathf.Min(lowest, tip.x.y); Assert.AreEqual(3, Vector3.Distance(root.x, tip.x), 0.1f); }
            Assert.Less(lowest, 8);

            // 角度制限 0 は動かない。ばね付きで制限なしなら少し下がって戻ろうとする
            foreach (var spring in new[] { -1f, 2000f })
            {
                world = Floorless();
                root = world.Add(Ball(new Vector3(0, 10, 0), false));
                tip = world.Add(Ball(new Vector3(3, 10, 0)));
                var joint = spring < 0 ? new MmdModel.Joint { position = new Vector3(0, 10, 0) } : Hinge(new Vector3(0, 10, 0));
                if (spring > 0) joint.turnSpring = Vector3.one * spring;
                world.Join(joint, root, tip);
                Run(world, 3);
                if (spring < 0) Assert.AreEqual(10, tip.x.y, 0.2f);
                else { Assert.Less(tip.x.y, 9.9f); Assert.Greater(tip.x.y, 8f); }
            }
        }

        [Test]
        public void SpringStiffnessDoesNotDependOnIterations()
        {
            var sag = new[] { 1, 4 }.Select(iterations =>
            {
                var world = Floorless();
                world.Settings.iterations = iterations;
                var root = world.Add(Ball(new Vector3(0, 10, 0), false));
                var source = Ball(new Vector3(3, 10, 0));
                source.linearDamping = source.angularDamping = 0.99f;
                var tip = world.Add(source);
                var joint = Hinge(new Vector3(0, 10, 0));
                joint.turnSpring = Vector3.one * 2000;
                world.Join(joint, root, tip);
                Run(world, 6);
                return 10 - tip.x.y;
            }).ToArray();
            // 静止時は 角度 ≒ 質量×重力×腕 / ばね定数
            Assert.AreEqual(3 * Mathf.Sin(98f * 3 / 2000), sag[0], 0.08f);
            Assert.AreEqual(sag[0], sag[1], 0.04f);
        }

        [Test]
        public void OneFreeAxisTurnsPastNinetyDegrees()
        {
            var world = Floorless();
            var root = world.Add(Ball(new Vector3(0, 10, 0), false));
            var tip = world.Add(Ball(new Vector3(0, 10, 3)));
            var joint = new MmdModel.Joint { position = new Vector3(0, 10, 0), turnLower = new Vector3(1, 0, 0), turnUpper = new Vector3(-1, 0, 0) };
            world.Join(joint, root, tip);
            var furthest = 0f;
            for (int i = 0; i < 60; i++) { Run(world, Dt); furthest = Mathf.Min(furthest, tip.x.z); Assert.AreEqual(0, tip.x.x, 0.05f); }
            Assert.Less(furthest, -2, "真下を通り過ぎて反対側へ振れる");
        }

        [Test]
        public void HeavyTipOnALongChainStaysBounded()
        {
            var world = new MmdSimWorld();
            var previous = world.Add(Ball(new Vector3(0, 20, 0), false, 0.2f, 0, 0));
            for (int i = 1; i <= 10; i++)
            {
                var source = Ball(new Vector3(i, 20, 0), true, 0.2f, 0, 0);
                source.mass = i == 10 ? 10 : 1;
                var next = world.Add(source);
                world.Join(Hinge(new Vector3(i - 0.5f, 20, 0)), previous, next);
                previous = next;
            }
            Run(world, 20);
            foreach (var b in world.bodies)
            {
                Assert.IsTrue(float.IsFinite(b.x.sqrMagnitude));
                Assert.Less(Vector3.Distance(b.x, new Vector3(0, 20, 0)), 13);
            }
        }

        [Test]
        public void ThreeHundredBodiesRunFasterThanAMinutePerMinute()
        {
            var world = new MmdSimWorld();
            for (int chain = 0; chain < 20; chain++)
            {
                var previous = world.Add(Ball(new Vector3(chain * 0.6f, 20, 0), false, 0.25f, 0));
                for (int i = 1; i < 15; i++)
                {
                    var next = world.Add(Ball(new Vector3(chain * 0.6f, 20 - i * 0.6f, 0.1f * i), true, 0.25f, 1, 0xffff));
                    world.Join(Hinge(new Vector3(chain * 0.6f, 20.3f - i * 0.6f, 0.1f * i)), previous, next);
                    previous = next;
                }
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Run(world, 2);
            var perTick = watch.Elapsed.TotalMilliseconds / 120;
            Debug.Log($"[MmdPhysics] 剛体300: {perTick:0.00} ms/tick(8サブステップ)");
            Assert.Less(perTick, 16.6);
        }

        static MmdModel Tail(MmdModel.BodyMode mode)
        {
            var model = new MmdModel();
            model.bones.Add(new MmdModel.Bone { name = "根", vmdName = "根", position = new Vector3(0, 10, 0) });
            model.bones.Add(new MmdModel.Bone { name = "尾", vmdName = "尾", parent = 0, position = new Vector3(2, 10, 0) });
            var root = Ball(new Vector3(0, 10, 0), false); root.bone = 0;
            var tip = Ball(new Vector3(2, 10, 0)); tip.bone = 1; tip.mode = mode;
            model.rigidBodies.Add(root);
            model.rigidBodies.Add(tip);
            var joint = Hinge(new Vector3(0, 10, 0));
            joint.bodyA = 0; joint.bodyB = 1;
            model.joints.Add(joint);
            return model;
        }

        static Vector3 TailAt(MmdPhysics physics, MmdSkeleton skeleton, VmdMotion motion, float frame)
        {
            Assert.IsTrue(physics.Prepare(Mathf.CeilToInt(frame * 2), (t, d) => MmdPose.Evaluate(skeleton, motion, t / 2f, false, 3, null, d)));
            return MmdPose.Evaluate(skeleton, motion, frame, false, 3, null, physics.At(frame)).position[1];
        }

        [Test]
        public void SameFrameGivesTheSamePoseInAnyOrder()
        {
            var model = Tail(MmdModel.BodyMode.Physics);
            var skeleton = model.BuildSkeleton();
            var motion = new VmdMotion();
            motion.bones["根"] = new List<BoneKey>
            {
                new BoneKey { rotation = Quaternion.identity },
                new BoneKey { frame = 30, position = new Vector3(0, 0, 3), rotation = Quaternion.identity },
            };
            var direct = TailAt(new MmdPhysics(model, skeleton), skeleton, motion, 20.25f);
            var physics = new MmdPhysics(model, skeleton);
            TailAt(physics, skeleton, motion, 40);
            TailAt(physics, skeleton, motion, 5);
            Assert.AreEqual(direct, TailAt(physics, skeleton, motion, 20.25f));
            Assert.Less(direct.y, 9.5f, "重力で垂れる");
        }

        [Test]
        public void AlignedBodiesKeepTheBonePosition()
        {
            var model = Tail(MmdModel.BodyMode.PhysicsAligned);
            var skeleton = model.BuildSkeleton();
            var at = TailAt(new MmdPhysics(model, skeleton), skeleton, new VmdMotion(), 10);
            Assert.AreEqual(2, Vector3.Distance(at, new Vector3(0, 10, 0)), 1e-3f);
        }

        [Test]
        public void ModelsThatWouldStallTheEditorAreRejected()
        {
            var deep = new MmdModel();
            for (int i = 0; i <= MmdModel.MaxBoneDepth + 1; i++) deep.bones.Add(new MmdModel.Bone { name = "b" + i, parent = i - 1 });
            var check = typeof(MmdModel).GetMethod("Shallow", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var error = Assert.Throws<System.Reflection.TargetInvocationException>(() => check.Invoke(null, new object[] { deep }));
            Assert.IsInstanceOf<System.IO.InvalidDataException>(error.InnerException);
        }

        [Test]
        public void CancellingDuringWarmupLeavesNothingBehind()
        {
            var model = Tail(MmdModel.BodyMode.Physics);
            var skeleton = model.BuildSkeleton();
            var motion = new VmdMotion();
            var physics = new MmdPhysics(model, skeleton);
            var calls = 0;
            Assert.IsFalse(physics.Prepare(0, (t, d) => MmdPose.Evaluate(skeleton, motion, t / 2f, false, 3, null, d), null, () => ++calls > 5));
            Assert.Less(calls, 10);
            Assert.AreEqual(TailAt(new MmdPhysics(model, skeleton), skeleton, motion, 5), TailAt(physics, skeleton, motion, 5));
        }

        static MmdModel Leg(bool hinge)
        {
            var model = new MmdModel();
            void Bone(string name, int parent, float y, float z = 0) =>
                model.bones.Add(new MmdModel.Bone { name = name, vmdName = name, parent = parent, position = new Vector3(0, y, z) });
            Bone("根", -1, 0); Bone("a", 0, 10); Bone("b", 1, 5, -0.15f); Bone("c", 2, 0); Bone("IK", 0, 0);
            var knee = new MmdSkeleton.Link { bone = 2 };
            if (hinge) { knee.limited = true; knee.min = new Vector3(-180 * Mathf.Deg2Rad, 0, 0); knee.max = new Vector3(-0.5f * Mathf.Deg2Rad, 0, 0); }
            model.bones[4].ik = new MmdSkeleton.Ik { target = 3, iterations = 40, limit = 2, links = new[] { knee, new MmdSkeleton.Link { bone = 1 } } };
            return model;
        }

        [Test]
        public void IkReachesTargetsAndBendsTheKneeWithinItsLimit()
        {
            foreach (var hinge in new[] { true, false })
                foreach (var target in new[] { new Vector3(0, 3, 0), new Vector3(2, 2, -3), new Vector3(-3, 5, 2), new Vector3(0, 0.05f, 0) })
                {
                    var skeleton = Leg(hinge).BuildSkeleton();
                    var motion = new VmdMotion();
                    motion.bones["IK"] = new List<BoneKey> { new BoneKey { position = target, rotation = Quaternion.identity } };
                    var pose = MmdPose.Evaluate(skeleton, motion, 0, false, 3);
                    Assert.Less(Vector3.Distance(pose.position[3], target), 0.15f, $"{hinge} {target}");
                    if (!hinge) continue;
                    var bend = Mathf.DeltaAngle(0, (Quaternion.Inverse(pose.rotation[1]) * pose.rotation[2]).eulerAngles.x);
                    Assert.LessOrEqual(bend, 0.1f, $"ひざが逆に曲がった {target}");
                }
        }
    }
}
