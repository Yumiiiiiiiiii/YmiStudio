using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ymi.PhotoStudio
{
    /// <summary>2人撮影のパネル。</summary>
    public sealed partial class StudioWindow
    {
        bool duoSwap, duoMirror;

        float[] ActorHeights(ShotState s) => Enumerable.Range(0, 2).Select(i => session.Rigs[i].Height * Mathf.Max(0.2f, s.actors[i].scale)).ToArray();
        float[] ActorLegs(ShotState s) => Enumerable.Range(0, 2).Select(i => session.Rigs[i].LegLength * Mathf.Max(0.2f, s.actors[i].scale)).ToArray();

        public bool ApplyDuo(string id)
        {
            var def = PoseLibrary.Duos.FirstOrDefault(d => d.id == id);
            EnsureRig();
            if (def == null || session.Rigs.Count < 2) return false;
            Edit("duo-" + id, () => DuoApply.Apply(State, def, duoSwap, duoMirror, ActorHeights(State), ActorLegs(State)));
            RebuildDetail();
            return true;
        }

        IEnumerable<Item> DuoItems() => PoseLibrary.Duos.Select(d => new Item
        {
            key = "duo:" + d.id, name = d.name, category = d.category, tags = string.Join(" ", d.tags),
            tooltip = d.note + "\n" + string.Join(" ", d.tags),
            apply = () => { if (!ApplyDuo(d.id)) SetStatus("2人目のアバターを選んでください。"); },
            thumbnail = session != null && session.Rigs.Count > 1
                ? (System.Action<ShotState>)(s => { if (s.actors.Count > 1 && session.Rigs.Count > 1) { s.camera.locked = false; DuoApply.Apply(s, d, false, false, ActorHeights(s), ActorLegs(s)); } })
                : null,
        });

        void DuoPanel(VisualElement p)
        {
            EnsureRig();
            if (session.Rigs.Count < 2)
            {
                Controls.Header(p, "2人撮影");
                Controls.Note(p, "上の「2人目」にアバターを指定してください。同じアバターを2人置くこともできます。");
                if (ActorCount == 1) Controls.Button(p, "1人目と同じアバターをもう1人置く", () => { DuplicateFirstActor(); RebuildDetail(); RebuildStrip(); });
                return;
            }
            var current = PoseLibrary.Duos.FirstOrDefault(d => d.id == State.duoId);
            Controls.Header(p, current != null ? "2人ポーズ: " + current.name : "2人ポーズ(下の一覧から選びます)");
            if (current != null) Controls.Note(p, current.note);
            Controls.Toggle(p, "役割を入れ替える", duoSwap, v => { duoSwap = v; if (State.duoId.Length > 0) ApplyDuo(State.duoId); });
            Controls.Toggle(p, "左右反転", duoMirror, v => { duoMirror = v; if (State.duoId.Length > 0) ApplyDuo(State.duoId); });

            Controls.Header(p, "操作する人");
            var row = Controls.Row(p);
            Controls.Button(row, "Avatar A", () => SelectDuo(0));
            Controls.Button(row, "Avatar B", () => SelectDuo(1));
            Controls.Button(row, "2人とも", () => SelectDuo(-1), "編集ビューで2人をまとめて移動・回転できます");
            Controls.Note(p, $"ポーズ・表情・衣装・揺れ物の各タブは Avatar {(char)('A' + actorIndex)} を編集します。もう1人の設定は変わりません。");

            Controls.Header(p, "配置");
            row = Controls.Row(p);
            Controls.Button(row, "位置を交換", () => { Edit("duo-swap-pos", () => DuoApply.SwapPositions(State)); RebuildDetail(); });
            Controls.Button(row, "向かい合う", () => { Edit("duo-face", () => DuoApply.FaceEachOther(State, 1)); RebuildDetail(); });
            Controls.Button(row, "正面を向く", () => { Edit("duo-front", () => { State.actors[0].yaw = 0; State.actors[1].yaw = 0; }); RebuildDetail(); });
            var gap = Vector3.ProjectOnPlane(State.actors[1].position - State.actors[0].position, Vector3.up).magnitude;
            Controls.Slider(p, "2人の距離", 0.05f, 1.5f, gap, 0.45f, v => Edit("duo-distance", () => DuoApply.SetDistance(State, v)));
            Controls.Toggle(p, "届かないときは自動で寄せる", State.autoDistance, v => Edit("duo-auto", () => State.autoDistance = v));
            var heights = ActorHeights(State);
            Controls.Note(p, $"身長 A {heights[0]:0.00}m / B {heights[1]:0.00}m(差 {Mathf.Abs(heights[0] - heights[1]) * 100:0}cm)");
            for (int i = 0; i < 2; i++)
            {
                var index = i;
                Controls.Slider(p, $"{(char)('A' + i)} の大きさ", 0.5f, 1.5f, State.actors[i].scale, 1f, v => Edit("duo-scale" + index, () => State.actors[index].scale = v));
                Controls.Slider(p, $"{(char)('A' + i)} の腰を落とす", 0f, 0.45f, State.actors[i].crouch, 0f, v => Edit("duo-crouch" + index, () => State.actors[index].crouch = v));
            }

            Controls.Header(p, "視線");
            var ids = new[] { "Camera", "Partner", "Pose", "Point" };
            var names = new[] { "カメラ", "相手", "ポーズのまま", "指定点" };
            for (int i = 0; i < 2; i++)
            {
                var index = i;
                Controls.Dropdown(p, $"{(char)('A' + i)} の視線", ids, names, State.actors[i].gaze.ToString(),
                    v => { Edit("duo-gaze", () => State.actors[index].gaze = (GazeMode)System.Enum.Parse(typeof(GazeMode), v)); RebuildDetail(); });
            }
            row = Controls.Row(p);
            void Both(string text, GazeMode a, GazeMode b) =>
                Controls.Button(row, text, () => { Edit("duo-gaze", () => { State.actors[0].gaze = a; State.actors[1].gaze = b; }); RebuildDetail(); });
            Both("2人ともカメラ", GazeMode.Camera, GazeMode.Camera);
            Both("見つめ合う", GazeMode.Partner, GazeMode.Partner);
            Both("同じ方向", GazeMode.Point, GazeMode.Point);
            if (State.actors.Any(a => a.gaze == GazeMode.Point))
            {
                Controls.Slider(p, "指定点 左右", -2f, 2f, State.gazePoint.x, 0f, v => Edit("duo-point", () => State.gazePoint.x = v));
                Controls.Slider(p, "指定点 高さ", 0f, 2.5f, State.gazePoint.y, 1.1f, v => Edit("duo-point", () => State.gazePoint.y = v));
                Controls.Slider(p, "指定点 前後", -2f, 3f, State.gazePoint.z, 1f, v => Edit("duo-point", () => State.gazePoint.z = v));
            }
            row = Controls.Row(p);
            Controls.Button(row, "Aの目を閉じる", () => Edit("duo-eyes", () => State.actors[0].expressionId = "closed_smile"));
            Controls.Button(row, "Bの目を閉じる", () => Edit("duo-eyes", () => State.actors[1].expressionId = "closed_smile"));

            Controls.Header(p, "接触(手を相手に合わせる)");
            if (State.contacts.Count == 0) Controls.Note(p, "このポーズに接触の指定はありません。");
            for (int i = 0; i < State.contacts.Count; i++)
            {
                var c = State.contacts[i];
                var index = i;
                if (!c.Active(State)) continue;
                var error = DuoSolver.Errors.FirstOrDefault(e => e.contact == c);
                var state = error.contact == null ? "" : error.error <= c.tolerance ? "接触" : $"あと{error.error * 100:0}cm";
                Controls.Note(p, $"{(char)('A' + c.actor)} の{(c.limb == Limb.LeftHand ? "左手" : "右手")} → {PointName(c.point)}  {state}");
                row = Controls.Row(p);
                Controls.Toggle(row, "位置を固定", c.locked, v =>
                {
                    var target = DuoSolver.Target(session.Rigs, State, State.contacts[index]);
                    Edit("duo-lock", () => { State.contacts[index].locked = v; State.contacts[index].world = target; });
                    RebuildDetail();
                });
                Controls.Button(row, "解除", () => { Edit("duo-release" + index, () => State.contacts.RemoveAt(index)); RebuildDetail(); });
                Controls.Slider(p, "追従の強さ", 0f, 1f, c.weight, 1f, v => Edit("duo-weight" + index, () => State.contacts[index].weight = v));
                Controls.Slider(p, "左右の調整", -1.5f, 1.5f, c.offset.x, 0f, v => Edit("duo-off" + index, () => State.contacts[index].offset.x = v));
                Controls.Slider(p, "上下の調整", -1.5f, 1.5f, c.offset.y, 0f, v => Edit("duo-off" + index, () => State.contacts[index].offset.y = v));
                Controls.Slider(p, "前後の調整", -1.5f, 1.5f, c.offset.z, 0f, v => Edit("duo-off" + index, () => State.contacts[index].offset.z = v));
            }

            LockPanel(p);

            Controls.Header(p, "構図とピント");
            row = Controls.Row(p);
            void Shot(string text, string framing, float yaw, float pitch) => Controls.Button(row, text, () =>
            {
                Edit("duo-shot", () =>
                {
                    Framing.ApplyPreset(State.camera, framing);
                    State.camera.yaw = yaw;
                    State.camera.pitch += pitch;
                });
                RebuildDetail();
            });
            Shot("顔アップ", "face", 0, 0); Shot("バストアップ", "bust", 0, 0); Shot("上半身", "upper", 0, 0); Shot("全身", "full", 0, 0);
            row = Controls.Row(p);
            Shot("肩越し(A)", "bust", -140, 6); Shot("肩越し(B)", "bust", 140, 6); Shot("俯瞰", "upper", 0, 35); Shot("真横", "thigh", 90, 0);
            Controls.Dropdown(p, "ピント", new[] { "-1", "0", "1" }, new[] { "2人の中間", "Avatar A", "Avatar B" }, State.focusActor.ToString(),
                v => Edit("duo-focus", () => State.focusActor = int.Parse(v)));
        }

        void SelectDuo(int actor)
        {
            if (actor >= 0) actorIndex = actor;
            var view = PhotoSceneView.Open();
            view.Selected.Clear();
            if (actor < 0) { view.Selected.Add(new PhotoSceneView.Pick(0, -1)); view.Selected.Add(new PhotoSceneView.Pick(1, -1)); }
            else view.Selected.Add(new PhotoSceneView.Pick(actor, -1));
            RebuildDetail();
        }

        static string PointName(BodyPoint p)
        {
            switch (p)
            {
                case BodyPoint.LeftHand: return "相手の左手";
                case BodyPoint.RightHand: return "相手の右手";
                case BodyPoint.LeftShoulder: return "相手の左肩";
                case BodyPoint.RightShoulder: return "相手の右肩";
                case BodyPoint.LeftUpperArm: return "相手の左上腕";
                case BodyPoint.RightUpperArm: return "相手の右上腕";
                case BodyPoint.LeftForearm: return "相手の左前腕";
                case BodyPoint.RightForearm: return "相手の右前腕";
                case BodyPoint.HeadTop: return "相手の頭";
                case BodyPoint.LeftCheek: return "相手の左頬";
                case BodyPoint.RightCheek: return "相手の右頬";
                case BodyPoint.Forehead: return "相手の額";
                case BodyPoint.BackUpper: return "相手の背中";
                case BodyPoint.LeftWaist: return "相手の左腰";
                case BodyPoint.RightWaist: return "相手の右腰";
                case BodyPoint.Chest: return "相手の胸元";
                case BodyPoint.Knees: return "相手の膝";
                default: return "相手の手と中間";
            }
        }
    }
}
