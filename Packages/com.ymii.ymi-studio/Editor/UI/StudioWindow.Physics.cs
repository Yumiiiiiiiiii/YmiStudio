using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ymi.PhotoStudio
{
    /// <summary>PhysBone / Collider / Wind / Physics Timeline タブと、プレビュー上の操作。</summary>
    public sealed partial class StudioWindow
    {
        readonly List<string> selectedChains = new List<string>();
        string chainSearch = "", curveClipboard = "";
        int chainCategory = -1, colliderIndex;
        bool multiSelect, playing;
        float playSpeed = 1f;
        int loopStart, loopEnd = 300;
        double playAt, playFrame;

        [Serializable] class CurveBox { public AnimationCurve curve; }

        AvatarRig PhysRig { get { EnsureRig(); return Rig; } }

        ChainSet SetFor(string id)
        {
            var set = PhysSim.SetOf(Actor.physics, id);
            if (set == null) Actor.physics.chains.Add(set = new ChainSet { id = id });
            return set;
        }

        /// <summary>アバターや対象を切り替えた後に、存在しない選択を残さない。</summary>
        void PruneSelection()
        {
            var rig = PhysRig;
            selectedChains.RemoveAll(id => rig == null || !rig.Physics.Any(c => c.id == id));
        }

        void EachSelected(string key, Action<ChainSet> change)
        {
            PruneSelection();
            Edit(key, () => { foreach (var id in selectedChains) change(SetFor(id)); });
        }

        /// <summary>今の形を固定する。曲げは形に含まれるので0に戻す。</summary>
        void Freeze(IEnumerable<string> ids)
        {
            var rig = PhysRig;
            if (rig == null) return;
            var wanted = new HashSet<string>(ids);
            var poses = rig.Physics.Where(c => wanted.Contains(c.id) && c.root != null).ToDictionary(c => c.id, PhysSim.Snapshot);
            Edit("freeze", () =>
            {
                foreach (var pair in poses)
                {
                    var set = SetFor(pair.Key);
                    set.pose = pair.Value; set.mode = 2; set.bend = Vector3.zero;
                }
            });
        }

        void PhysicsToggle(VisualElement p) =>
            Controls.Toggle(p, "撮影用の揺れ物シミュレーションを使う", Actor.physics.enabled, v => { Edit("phys-on", () => Actor.physics.enabled = v); });

        void PhysBonePanel(VisualElement p)
        {
            var rig = PhysRig;
            if (rig == null) { Controls.Note(p, "アバターを読み込んでください。"); return; }
            if (rig.Physics.Count == 0) { Controls.Note(p, "このアバターにはVRCPhysBoneがありません。"); return; }
            Controls.Note(p, "VRChatのPhysBoneとは別の、撮影専用の近似シミュレーションです。VRChat上の動きと同じにはなりません。元のPhysBoneは変更しません。\nプレビューの丸をドラッグすると、その毛束を手で動かして固定できます。");
            PruneSelection();
            PhysicsToggle(p);
            var top = Controls.Row(p);
            top.style.flexWrap = Wrap.Wrap;
            Controls.Button(top, "安定するまで", () => { Edit("settle", () => { Actor.physics.enabled = true; Actor.physics.frame = 300; }); });
            Controls.Button(top, "全部固定", () => { Freeze(rig.Physics.Select(c => c.id)); RebuildDetail(); });
            Controls.Button(top, "選択を固定", () => { Freeze(selectedChains); RebuildDetail(); });
            Controls.Button(top, "固定を解除", () => { Edit("unfreeze", () => { foreach (var c in Actor.physics.chains) { c.mode = 0; c.pose.Clear(); } }); RebuildDetail(); });
            Controls.Button(top, "初期状態へ", () => { Edit("phys-reset", () => Actor.physics = new PhysicsState()); RebuildDetail(); });
            Controls.Button(top, "Play Modeの形を取り込む", ImportPlayPose, "Play Mode中にHierarchyで選んだ同じアバターの、実際のPhysBoneの形を固定ポーズとして取り込みます。");

            Controls.Header(p, "撮影向けプリセット(元の値からの相対調整)");
            var presets = Controls.Row(p);
            presets.style.flexWrap = Wrap.Wrap;
            for (int i = 0; i < PhysicsPresets.All.Length; i++)
            {
                var index = i;
                Controls.Button(presets, PhysicsPresets.All[i].name, () =>
                {
                    var count = 0;
                    Edit("phys-preset", () => { Actor.physics.enabled = true; count = PhysicsPresets.Apply(index, rig, Actor.physics); });
                    SetStatus(count > 0 ? $"{count}本に適用しました。" : "対象になる揺れ物が見つかりません。分類を確認してください。");
                    RebuildDetail();
                });
            }

            Controls.Header(p, "揺れ物の一覧");
            var search = new TextField("検索") { value = chainSearch, isDelayed = true };
            search.RegisterValueChangedCallback(e => { chainSearch = e.newValue; RebuildDetail(); });
            p.Add(search);
            var categoryIds = Enumerable.Range(-1, PhysData.Categories.Length + 1).Select(i => i.ToString()).ToArray();
            Controls.Dropdown(p, "カテゴリ", categoryIds, new[] { "すべて" }.Concat(PhysData.Categories).ToArray(), chainCategory.ToString(), v => { chainCategory = int.Parse(v); RebuildDetail(); });
            Controls.Toggle(p, "複数選択", multiSelect, v => multiSelect = v);
            int CategoryOf(PhysChainData c) { var s = PhysSim.SetOf(Actor.physics, c.id); return s != null && s.category >= 0 ? s.category : c.category; }
            foreach (var chain in rig.Physics)
            {
                if (chain.root == null) continue;
                if (chainCategory >= 0 && CategoryOf(chain) != chainCategory) continue;
                if (chainSearch.Length > 0 && chain.id.IndexOf(chainSearch, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var set = PhysSim.SetOf(Actor.physics, chain.id);
                var mark = set?.mode == 2 ? " 【固定】" : set?.mode == 1 ? " 【物理なし】" : "";
                var id = chain.id;
                var button = Controls.Button(p, $"{(selectedChains.Contains(id) ? "● " : "")}{chain.root.name}  [{PhysData.Categories[CategoryOf(chain)]}]{mark}", () =>
                {
                    if (!multiSelect) selectedChains.Clear();
                    if (selectedChains.Contains(id)) selectedChains.Remove(id); else selectedChains.Add(id);
                    RebuildDetail(); overlay.MarkDirtyRepaint();
                });
                button.style.unityTextAlign = TextAnchor.MiddleLeft;
            }

            var primary = rig.Physics.FirstOrDefault(c => selectedChains.Contains(c.id));
            if (primary == null) { Controls.Note(p, "一覧かプレビューの丸で揺れ物を選ぶと、詳細が出ます。"); return; }
            var current = PhysSim.SetOf(Actor.physics, primary.id);
            Controls.Header(p, $"{primary.root.name} の設定" + (selectedChains.Count > 1 ? $" ほか{selectedChains.Count - 1}本へ一括" : ""));
            Controls.Dropdown(p, "分類(手動修正)", categoryIds.Skip(1).ToArray(), PhysData.Categories, CategoryOf(primary).ToString(),
                v => { EachSelected("chain-category", s => s.category = int.Parse(v)); RebuildDetail(); });
            Controls.Dropdown(p, "動き方", new[] { "0", "1", "2" }, new[] { "シミュレーション", "物理なし(ポーズのまま)", "固定" }, (current?.mode ?? 0).ToString(), v =>
            {
                if (v == "2") Freeze(selectedChains);
                else EachSelected("chain-mode", s => { s.mode = int.Parse(v); s.soft = s.mode == 0; s.pose.Clear(); });
                RebuildDetail();
            });
            if (PhysData.IsSoftBody(primary))
                Controls.Toggle(p, "この部位(胸・頬など)も揺らす", current != null && current.soft, v => EachSelected("chain-soft", s => s.soft = v));
            var bend = current?.bend ?? Vector3.zero;
            Controls.Slider(p, "曲げる: 前後", -150, 150, bend.x, 0, v => EachSelected("bend-x", s => s.bend.x = v), "毛束全体をなめらかな弧に曲げます。");
            Controls.Slider(p, "曲げる: 左右", -150, 150, bend.y, 0, v => EachSelected("bend-y", s => s.bend.y = v));
            Controls.Slider(p, "ねじる", -150, 150, bend.z, 0, v => EachSelected("bend-z", s => s.bend.z = v));
            Controls.Button(p, "左右の相手へ反転コピー", () => { Mirror(rig, primary); RebuildDetail(); }, "名前が _L/_R や .L/.R で対になる揺れ物へ、設定と曲げを反転して写します。");
            Controls.Slider(p, "風の受けやすさ", 0, 3, current?.wind ?? 1, 1, v => EachSelected("chain-wind", s => s.wind = v));

            Controls.Header(p, "パラメータ(撮影シミュレーションに反映されるもの)");
            foreach (var parameter in PhysData.Parameters)
            {
                var original = primary.values.TryGetValue(parameter.name, out var o) ? o : parameter.fallback;
                var value = current?.values.FirstOrDefault(v => v.name == parameter.name)?.value ?? original;
                var name = parameter.name;
                Controls.Slider(p, parameter.label, parameter.min, parameter.max, value, original, v => EachSelected("value-" + name, s =>
                {
                    s.soft = true;
                    s.values.RemoveAll(x => x.name == name);
                    s.values.Add(new FloatOverride { name = name, value = v });
                }), parameter.help + " (元の値 " + original.ToString("0.###") + ")");
                Controls.Note(p, parameter.help);
                CurveRow(p, primary, current, parameter.curve);
            }

            Controls.Header(p, "参照のみ(撮影には影響しません)");
            Controls.Note(p, string.Join("\n", primary.readOnly.Select(kv => kv.Key + ": " + kv.Value)) +
                $"\nendpointPosition: {primary.endpoint}\ncolliders: {primary.colliders.Count}\nボーン数: {primary.bones.Count}");
            if (primary.limitType > 1) Controls.Note(p, "Hinge / Polar の制限は、撮影では円錐(Max Angle X)で近似します。");
        }

        void CurveRow(VisualElement p, PhysChainData data, ChainSet set, string name)
        {
            var curve = PhysSim.Curve(data, set, name) ?? AnimationCurve.Constant(0, 1, 1);
            var field = new CurveField("根元→毛先の倍率") { value = new AnimationCurve(curve.keys) };
            void Store(AnimationCurve c) => EachSelected("curve-" + name, s =>
            {
                s.soft = true;
                s.curves.RemoveAll(x => x.name == name);
                s.curves.Add(new CurveOverride { name = name, curve = new AnimationCurve(c.keys) });
            });
            field.RegisterValueChangedCallback(e => Store(e.newValue));
            p.Add(field);
            var row = Controls.Row(p);
            row.style.flexWrap = Wrap.Wrap;
            void Do(string label, Func<AnimationCurve, AnimationCurve> change) =>
                Controls.Button(row, label, () => { var next = change(field.value); if (next == null) return; Store(next); field.SetValueWithoutNotify(next); });
            Do("反転", c => new AnimationCurve(c.keys.Select(k => new Keyframe(1 - k.time, k.value, -k.outTangent, -k.inTangent)).ToArray()));
            Do("正規化", c =>
            {
                var max = c.keys.Length > 0 ? c.keys.Max(k => Mathf.Abs(k.value)) : 0;
                return max < 1e-4f ? null : new AnimationCurve(c.keys.Select(k => new Keyframe(k.time, k.value / max, k.inTangent / max, k.outTangent / max)).ToArray());
            });
            Do("根元硬く", c => AnimationCurve.EaseInOut(0, 1, 1, 0.2f));
            Do("毛先強く", c => AnimationCurve.EaseInOut(0, 0.2f, 1, 1));
            Do("中央弱く", c => new AnimationCurve(new Keyframe(0, 1), new Keyframe(0.5f, 0.2f), new Keyframe(1, 1)));
            Do("コピー", c => { curveClipboard = JsonUtility.ToJson(new CurveBox { curve = c }); return null; });
            Do("貼り付け", c => curveClipboard.Length == 0 ? null : JsonUtility.FromJson<CurveBox>(curveClipboard).curve);
            Controls.Button(row, "元に戻す", () => { EachSelected("curve-reset", s => s.curves.RemoveAll(x => x.name == name)); RebuildDetail(); });
        }

        void Mirror(AvatarRig rig, PhysChainData source)
        {
            string Swap(string s)
            {
                foreach (var (a, b) in new[] { ("_L", "_R"), (".L", ".R") })
                {
                    if (s.EndsWith(a)) return s.Substring(0, s.Length - 2) + b;
                    if (s.EndsWith(b)) return s.Substring(0, s.Length - 2) + a;
                }
                return null;
            }
            var other = Swap(source.root.name);
            var target = other == null ? null : rig.Physics.FirstOrDefault(c => c.root != null && c.root.name == other);
            if (target == null) { SetStatus("左右で対になる揺れ物が見つかりません。"); return; }
            Edit("mirror-chain", () =>
            {
                var from = SetFor(source.id);
                var to = SetFor(target.id);
                var copy = JsonUtility.FromJson<ChainSet>(JsonUtility.ToJson(from));
                to.values = copy.values; to.curves = copy.curves; to.soft = copy.soft; to.wind = copy.wind; to.category = copy.category;
                to.bend = new Vector3(from.bend.x, -from.bend.y, -from.bend.z);
                to.mode = from.mode == 2 ? 0 : from.mode; to.pose.Clear();
            });
            SetStatus(other + " へコピーしました(固定した形そのものはコピーしません)。");
        }

        void ImportPlayPose()
        {
            if (!EditorApplication.isPlaying) { SetStatus("Play Modeで使います。Play中にHierarchyのアバターを選んでから押してください。"); return; }
            var selected = Selection.activeGameObject;
            var rig = PhysRig;
            if (selected == null || rig == null) { SetStatus("Hierarchyで同じアバターを選んでください。"); return; }
            var poses = new Dictionary<string, List<BonePose>>();
            var missing = 0;
            foreach (var chain in rig.Physics.Where(c => c.root != null))
            {
                var path = System.Text.RegularExpressions.Regex.Replace(chain.id, @"\[\d+\]|@\d+$", "");
                var root = selected.transform.Find(path);
                if (root == null)
                {
                    var same = selected.GetComponentsInChildren<Transform>(true).Where(t => t.name == chain.root.name).ToList();
                    root = same.Count == 1 ? same[0] : null;
                }
                if (root == null) { missing++; continue; }
                var list = new List<BonePose>();
                foreach (var bone in chain.bones.Where(b => b != null))
                {
                    var relative = PartNames.Path(bone, chain.root);
                    var t = relative.Length == 0 ? root : root.Find(relative);
                    if (t != null) list.Add(new BonePose { bone = relative, rotation = t.localRotation });
                }
                poses[chain.id] = list;
            }
            Edit("import-play", () => { foreach (var kv in poses) { var s = SetFor(kv.Key); s.pose = kv.Value; s.mode = 2; s.bend = Vector3.zero; } });
            SetStatus($"{poses.Count}本の形を取り込みました。見つからない揺れ物: {missing}本");
            RebuildDetail();
        }

        void ColliderPanel(VisualElement p)
        {
            var rig = PhysRig;
            if (rig == null) { Controls.Note(p, "アバターを読み込んでください。"); return; }
            var phys = Actor.physics;
            PhysicsToggle(p);
            Controls.Note(p, "撮影用コライダーは元アバターのコライダーとは別に保存し、すべての揺れ物に当たります。固定した揺れ物は動きません。");
            var row = Controls.Row(p);
            row.style.flexWrap = Wrap.Wrap;
            Controls.Button(row, "体から自動生成", () => { Edit("col-auto", () => Actor.physics.colliders = PhotoColliders.Generate(rig)); colliderIndex = 0; RebuildDetail(); });
            Controls.Button(row, "追加", () => { Edit("col-add", () => Actor.physics.colliders.Add(new PhotoCollider { bone = (int)HumanBodyBones.Head })); colliderIndex = Actor.physics.colliders.Count - 1; RebuildDetail(); });
            Controls.Button(row, "貫通チェック", () =>
            {
                session.MarkDirty(); EnsureRig();
                var found = PhotoColliders.Penetrations(rig);
                EditorUtility.DisplayDialog("貫通チェック(目安)", found.Count == 0 ? "体に埋まっている揺れ物は見つかりませんでした。" :
                    string.Join("\n", found.Take(15).Select(x => $"{x.chain}: {x.bones}本のボーン / 最大{x.depth * 100:0.0}cm")), "OK");
            }, "体の簡易形状と揺れ物のボーンを比べます。メッシュ同士の貫通は判定しません。");
            Controls.Button(row, "自動で押し出す", () =>
            {
                Edit("col-fix", () => { if (Actor.physics.colliders.Count == 0) Actor.physics.colliders = PhotoColliders.Generate(rig); Actor.physics.enabled = true; });
                RebuildDetail();
            });

            var list = phys.colliders;
            if (list.Count > 0)
            {
                colliderIndex = Mathf.Clamp(colliderIndex, 0, list.Count - 1);
                var ids = Enumerable.Range(0, list.Count).Select(i => i.ToString()).ToArray();
                Controls.Dropdown(p, "編集するコライダー", ids, list.Select((c, i) => $"{i}: {(c.bone < 0 ? "ワールド" : ((HumanBodyBones)c.bone).ToString())}").ToArray(),
                    colliderIndex.ToString(), v => { colliderIndex = int.Parse(v); RebuildDetail(); overlay.MarkDirtyRepaint(); });
                var c0 = list[colliderIndex];
                PhotoCollider C() => Actor.physics.colliders[colliderIndex];
                Controls.Toggle(p, "有効", c0.enabled, v => Edit("col-on", () => C().enabled = v));
                var bones = Enumerable.Range(-1, (int)HumanBodyBones.LastBone + 1).ToArray();
                Controls.Dropdown(p, "付け先", bones.Select(b => b.ToString()).ToArray(), bones.Select(b => b < 0 ? "ワールド" : ((HumanBodyBones)b).ToString()).ToArray(),
                    c0.bone.ToString(), v => Edit("col-bone", () => C().bone = int.Parse(v)));
                Controls.Dropdown(p, "形", new[] { "0", "1", "2" }, new[] { "球", "カプセル", "平面" }, c0.shape.ToString(), v => Edit("col-shape", () => C().shape = int.Parse(v)));
                Controls.Slider(p, "半径", 0.005f, 0.5f, c0.radius, 0.08f, v => Edit("col-r", () => C().radius = v));
                Controls.Slider(p, "高さ(カプセル)", 0, 1.5f, c0.height, 0, v => Edit("col-h", () => C().height = v));
                Controls.Toggle(p, "内側に閉じ込める (Inside Bounds)", c0.inside, v => Edit("col-in", () => C().inside = v));
                Controls.Slider(p, "位置 左右", -1, 1, c0.position.x, c0.position.x, v => Edit("col-x", () => C().position.x = v));
                Controls.Slider(p, "位置 上下", -1, 2, c0.position.y, c0.position.y, v => Edit("col-y", () => C().position.y = v));
                Controls.Slider(p, "位置 前後", -1, 1, c0.position.z, c0.position.z, v => Edit("col-z", () => C().position.z = v));
                Controls.Slider(p, "回転 X", -180, 360, c0.euler.x, c0.euler.x, v => Edit("col-rx", () => C().euler.x = v));
                Controls.Slider(p, "回転 Z", -180, 360, c0.euler.z, c0.euler.z, v => Edit("col-rz", () => C().euler.z = v));
                var actions = Controls.Row(p);
                void Copy(bool mirror)
                {
                    Edit("col-copy", () =>
                    {
                        var n = JsonUtility.FromJson<PhotoCollider>(JsonUtility.ToJson(C()));
                        if (mirror)
                        {
                            n.position.x = -n.position.x; n.euler.y = -n.euler.y; n.euler.z = -n.euler.z;
                            if (n.bone >= 0)
                            {
                                var name = ((HumanBodyBones)n.bone).ToString();
                                var other = name.StartsWith("Left") ? "Right" + name.Substring(4) : name.StartsWith("Right") ? "Left" + name.Substring(5) : name;
                                n.bone = (int)Enum.Parse(typeof(HumanBodyBones), other);
                            }
                        }
                        Actor.physics.colliders.Add(n);
                    });
                    colliderIndex = Actor.physics.colliders.Count - 1;
                    RebuildDetail();
                }
                Controls.Button(actions, "複製", () => Copy(false));
                Controls.Button(actions, "左右ミラー", () => Copy(true));
                Controls.Button(actions, "削除", () => { Edit("col-del", () => Actor.physics.colliders.RemoveAt(colliderIndex)); RebuildDetail(); });
                Controls.Button(actions, "全削除", () => { Edit("col-clear", () => Actor.physics.colliders.Clear()); RebuildDetail(); });
            }

            Controls.Header(p, "元アバターのコライダー(撮影で使うかだけ切り替え)");
            Controls.Toggle(p, "元のコライダーを使う", phys.avatarColliders, v => Edit("col-avatar", () => Actor.physics.avatarColliders = v));
            foreach (var id in rig.Physics.SelectMany(c => c.colliders).Select(c => c.id).Distinct())
            {
                var key = id;
                Controls.Toggle(p, key.Substring(key.LastIndexOf('/') + 1), !phys.disabledColliders.Contains(key),
                    v => Edit("col-disable", () => { Actor.physics.disabledColliders.Remove(key); if (!v) Actor.physics.disabledColliders.Add(key); }));
            }
        }

        void WindPanel(VisualElement p)
        {
            var w = State.wind;
            Controls.Note(p, "撮影専用の風です。UnityのWind ZoneやVRChatには影響しません。向きはアバターの正面が0度です。");
            PhysicsToggle(p);
            var presets = Controls.Row(p);
            presets.style.flexWrap = Wrap.Wrap;
            for (int i = 0; i < Wind.PresetNames.Length; i++)
            {
                var index = i;
                Controls.Button(presets, Wind.PresetNames[i], () =>
                {
                    Edit("wind-preset", () =>
                    {
                        Wind.Preset(index, State.wind, out var gravity, out var damping);
                        foreach (var a in State.actors) { a.physics.enabled = true; a.physics.gravityScale = gravity; a.physics.damping = damping; }
                    });
                    RebuildDetail();
                });
            }
            void S(string label, float value, float min, float max, float reset, Action<float> set) =>
                Controls.Slider(p, label, min, max, value, reset, v => Edit("wind-" + label, () => set(v)));
            S("突風", w.gust, 0, 2, 0.3f, v => State.wind.gust = v);
            S("乱流", w.turbulence, 0, 1, 0.2f, v => State.wind.turbulence = v);
            S("周期(秒)", w.period, 0.3f, 8, 2, v => State.wind.period = v);
            S("シード", w.seed, 0, 100, 1, v => State.wind.seed = Mathf.RoundToInt(v));
            S("重力の倍率", Actor.physics.gravityScale, -1, 2, 1, v => Actor.physics.gravityScale = v);
            S("減衰", Actor.physics.damping, 0.2f, 1.8f, 1, v => Actor.physics.damping = v);
            Controls.Button(p, "風源を追加", () => { Edit("wind-add", () => State.wind.sources.Add(new WindSource())); RebuildDetail(); });
            for (int i = 0; i < w.sources.Count; i++)
            {
                var index = i;
                var source = w.sources[i];
                WindSource W() => State.wind.sources[index];
                Controls.Header(p, "風源 " + (i + 1));
                Controls.Toggle(p, "有効", source.enabled, v => Edit("ws-on", () => W().enabled = v));
                Controls.Dropdown(p, "種類", new[] { "0", "1", "2", "3" }, Wind.Types, source.type.ToString(), v => { Edit("ws-type", () => W().type = int.Parse(v)); RebuildDetail(); });
                S("強さ " + (i + 1), source.strength, 0, 3, 0.3f, v => W().strength = v);
                if (source.type == 0)
                {
                    S("向き " + (i + 1), source.yaw, -180, 180, 0, v => W().yaw = v);
                    S("高さ(角度) " + (i + 1), source.pitch, -90, 90, 0, v => W().pitch = v);
                }
                else
                {
                    S("位置 左右 " + (i + 1), source.position.x, -3, 3, 0, v => W().position.x = v);
                    S("位置 高さ " + (i + 1), source.position.y, 0, 3, 1, v => W().position.y = v);
                    S("位置 前後 " + (i + 1), source.position.z, -3, 3, 1, v => W().position.z = v);
                    S("影響範囲 " + (i + 1), source.radius, 0.1f, 5, 2, v => W().radius = v);
                }
                Controls.Button(p, "この風源を削除", () => { Edit("ws-del", () => State.wind.sources.RemoveAt(index)); RebuildDetail(); });
            }
            var rig = PhysRig;
            if (rig == null) return;
            Controls.Header(p, "部位ごとの影響");
            foreach (var group in rig.Physics.GroupBy(c => PhysSim.SetOf(Actor.physics, c.id) is ChainSet s && s.category >= 0 ? s.category : c.category).OrderBy(g => g.Key))
            {
                var ids = group.Select(c => c.id).ToList();
                var value = PhysSim.SetOf(Actor.physics, ids[0])?.wind ?? 1;
                S(PhysData.Categories[group.Key], value, 0, 3, 1, v => { foreach (var id in ids) SetFor(id).wind = v; });
            }
        }

        void SetFrame(int frame)
        {
            frame = Mathf.Clamp(frame, 0, PhysSim.MaxFrame);
            Edit("frame", () => { foreach (var a in State.actors) a.physics.frame = frame; });
        }

        void TimelinePanel(VisualElement p)
        {
            var phys = Actor.physics;
            Controls.Note(p, "1秒=60フレーム。同じ設定と同じフレームなら、何度戻っても同じ形になります。固定した揺れ物は変化しません。");
            PhysicsToggle(p);
            Controls.Slider(p, "フレーム", 0, PhysSim.MaxFrame, phys.frame, 120, v => SetFrame(Mathf.RoundToInt(v)));
            var row = Controls.Row(p);
            row.style.flexWrap = Wrap.Wrap;
            Controls.Button(row, playing ? "一時停止" : "再生", () =>
            {
                playing = !playing;
                playAt = EditorApplication.timeSinceStartup; playFrame = Actor.physics.frame;
                // 再生前の状態を1件だけ履歴に積み、Undoで再生前のフレームへ戻れるようにする
                lastEditKey = "";
                if (playing) Edit("play", () => Actor.physics.enabled = true);
                lastEditKey = "";
                RebuildDetail();
            });
            Controls.Button(row, "停止して最初へ", () => { playing = false; SetFrame(loopStart); RebuildDetail(); });
            Controls.Button(row, "◀ 1フレーム", () => { SetFrame(Actor.physics.frame - 1); RebuildDetail(); });
            Controls.Button(row, "1フレーム ▶", () => { SetFrame(Actor.physics.frame + 1); RebuildDetail(); });
            Controls.Button(row, "この瞬間を固定", () => { playing = false; var rig = PhysRig; if (rig != null) Freeze(rig.Physics.Select(c => c.id)); RebuildDetail(); });
            Controls.Slider(p, "再生速度(0.1でスロー)", 0.1f, 2, playSpeed, 1, v => playSpeed = v);
            Controls.Slider(p, "ループ開始", 0, PhysSim.MaxFrame, loopStart, 0, v => loopStart = Mathf.RoundToInt(v));
            Controls.Slider(p, "ループ終了", 0, PhysSim.MaxFrame, loopEnd, 300, v => loopEnd = Mathf.RoundToInt(v));

            Controls.Header(p, "お気に入りフレーム");
            Controls.Button(p, "現在のフレームを登録", () => { Edit("fav", () => { if (!Actor.physics.favorites.Contains(Actor.physics.frame)) Actor.physics.favorites.Add(Actor.physics.frame); }); RebuildDetail(); });
            foreach (var frame in phys.favorites.ToList())
            {
                var line = Controls.Row(p);
                Controls.Button(line, $"{frame} フレーム ({frame / 60f:0.00}秒)", () => { playing = false; SetFrame(frame); RebuildDetail(); }).AddToClassList("grow");
                Controls.Button(line, "削除", () => { Edit("fav-del", () => Actor.physics.favorites.Remove(frame)); RebuildDetail(); });
            }
            Controls.Header(p, "書き出し");
            Controls.Button(p, "揺れ物の動きをAnimationClipに保存", ExportPhysicsClip, "0フレームから現在のフレームまでを、新しいファイルとして保存します。");
            Controls.Note(p, "形の保存は「この瞬間を固定」の後、上の「保存」で撮影セットに含まれます。");
        }

        void ExportPhysicsClip()
        {
            var rig = PhysRig;
            if (rig == null || rig.Physics.Count == 0) { SetStatus("揺れ物がありません。"); return; }
            const string folder = "Assets/YmiPhotoStudioClips";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "YmiPhotoStudioClips");
            var path = AssetDatabase.GenerateUniqueAssetPath(folder + "/physics.anim");
            SavePhysicsClip(path);
            SetStatus("保存しました: " + path);
        }

        /// <summary>撮影状態を変えずに、フレームを順に計算してClipにする。</summary>
        public void SavePhysicsClip(string path)
        {
            var rig = PhysRig;
            var phys = Actor.physics;
            var last = Mathf.Max(1, phys.frame);
            var curves = new Dictionary<Transform, AnimationCurve[]>();
            var paths = new Dictionary<Transform, string>();
            foreach (var chain in rig.Physics)
                foreach (var bone in chain.bones.Where(b => b != null))
                {
                    var relative = PartNames.Path(bone, chain.root);
                    var full = relative.Length == 0 ? chain.id : chain.id + "/" + relative;
                    paths[bone] = System.Text.RegularExpressions.Regex.Replace(full, @"\[\d+\]|@\d+", "");
                    curves[bone] = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
                }
            var aspect = export.width / (float)export.height;
            var saved = phys.frame;
            try
            {
                for (int frame = 0; ; frame = Mathf.Min(last, frame + 4))
                {
                    phys.frame = frame;
                    session.MarkDirty(); session.Apply(aspect);   // 失敗は握りつぶさず、壊れたClipを作らない
                    foreach (var kv in curves)
                        for (int i = 0; i < 4; i++) kv.Value[i].AddKey(frame / 60f, kv.Key.localRotation[i]);
                    if (frame >= last) break;
                }
            }
            finally { phys.frame = saved; RequestRender(); }
            var clip = new AnimationClip { frameRate = 60 };
            foreach (var kv in curves)
                for (int i = 0; i < 4; i++) clip.SetCurve(paths[kv.Key], typeof(Transform), "localRotation." + "xyzw"[i], kv.Value[i]);
            clip.EnsureQuaternionContinuity();
            AssetDatabase.CreateAsset(clip, path);
        }

        void TickTimeline()
        {
            if (!playing) return;
            if (tab != "timeline" || session == null || State.actors.Count == 0) { playing = false; return; }
            var now = EditorApplication.timeSinceStartup;
            if (now - playAt < 0.08) return;
            playFrame += (now - playAt) * 60 * playSpeed;
            playAt = now;
            var end = Mathf.Max(loopStart + 1, loopEnd);
            if (playFrame > end) playFrame = loopStart;
            foreach (var a in State.actors) a.physics.frame = (int)playFrame;
            committed = stateJson = JsonUtility.ToJson(State);
            RequestRender();
        }

        // ---------------- プレビュー上の表示と操作 ----------------

        Vector2? ProjectPoint(Vector3 world)
        {
            if (session.Camera == null) return null;
            var v = session.Camera.WorldToViewportPoint(world);
            return v.z <= 0 ? (Vector2?)null : new Vector2(v.x * overlay.contentRect.width, (1 - v.y) * overlay.contentRect.height);
        }

        void DrawPhysicsOverlay(Painter2D p)
        {
            if (Rig == null || (tab != "physbone" && tab != "collider")) return;
            float Pixels(Vector3 at, float radius)
            {
                var a = ProjectPoint(at);
                var b = ProjectPoint(at + session.Camera.transform.right * radius);
                return a != null && b != null ? Vector2.Distance(a.Value, b.Value) : 0;
            }
            void Circle(Vector3 at, float radius)
            {
                var c = ProjectPoint(at);
                if (c == null || radius < 0.5f) return;
                p.BeginPath(); p.Arc(c.Value, radius, 0, 360); p.Stroke();
            }
            void Line(Vector3 a, Vector3 b)
            {
                var x = ProjectPoint(a); var y = ProjectPoint(b);
                if (x == null || y == null) return;
                p.BeginPath(); p.MoveTo(x.Value); p.LineTo(y.Value); p.Stroke();
            }
            if (tab == "physbone")
                foreach (var chain in Rig.Physics)
                {
                    var on = selectedChains.Contains(chain.id);
                    var set = PhysSim.SetOf(Actor.physics, chain.id);
                    p.lineWidth = on ? 2 : 1;
                    p.strokeColor = on ? new Color(1, 0.8f, 0.2f) : set?.mode == 2 ? new Color(0.4f, 1, 0.6f, 0.6f) : new Color(1, 1, 1, 0.25f);
                    for (int i = 0; i < chain.bones.Count; i++)
                    {
                        var bone = chain.bones[i];
                        if (bone == null) continue;
                        if (chain.parents[i] >= 0 && chain.bones[chain.parents[i]] != null) Line(chain.bones[chain.parents[i]].position, bone.position);
                        Circle(bone.position, on ? 5 : 2.5f);
                        if (on) Circle(bone.position, Pixels(bone.position, PhysSim.Value(chain, set, "radius", chain.ratios[i]) * Mathf.Abs(bone.lossyScale.x)));
                    }
                }
            else
            {
                var shapes = PhotoColliders.Shapes(Rig, Actor.physics);
                foreach (var s in shapes)
                {
                    p.lineWidth = s.id == "photo" + colliderIndex ? 2.5f : 1;
                    p.strokeColor = s.id == "photo" + colliderIndex ? new Color(1, 0.8f, 0.2f) : new Color(0.3f, 0.8f, 1, 0.7f);
                    if (s.type == 2) { Line(s.a + Vector3.left, s.a + Vector3.right); Line(s.a + Vector3.back, s.a + Vector3.forward); continue; }
                    Circle(s.a, Pixels(s.a, s.radius));
                    if (s.type == 1) { Circle(s.b, Pixels(s.b, s.radius)); Line(s.a, s.b); }
                }
            }
        }

        PhysChainData dragChain;
        int dragBone = -1;

        /// <summary>丸を掴んだら true。カメラ操作の代わりに揺れ物やコライダーを動かす。</summary>
        bool PickPhysics(Vector2 local)
        {
            dragChain = null; dragBone = -1;
            if (Rig == null) return false;
            if (tab == "collider")
            {
                var shapes = PhotoColliders.Shapes(Rig, Actor.physics);
                foreach (var s in shapes.Where(x => x.type != 2))
                {
                    var c = ProjectPoint((s.a + s.b) * 0.5f);
                    if (c == null || Vector2.Distance(c.Value, local) > 14) continue;
                    colliderIndex = int.Parse(s.id.Substring(5)); dragBone = 0; RebuildDetail(); return true;
                }
                return false;
            }
            if (tab != "physbone") return false;
            float best = 10;
            foreach (var chain in Rig.Physics)
                for (int i = 1; i < chain.bones.Count; i++)
                {
                    if (chain.bones[i] == null) continue;
                    var at = ProjectPoint(chain.bones[i].position);
                    if (at == null) continue;
                    var d = Vector2.Distance(at.Value, local) - (selectedChains.Contains(chain.id) ? 4 : 0);
                    if (d < best) { best = d; dragChain = chain; dragBone = i; }
                }
            if (dragChain == null) return false;
            if (!multiSelect) selectedChains.Clear();
            if (!selectedChains.Contains(dragChain.id)) selectedChains.Add(dragChain.id);
            RebuildDetail();
            return true;
        }

        void DragPhysics(Vector2 delta)
        {
            var cam = session.Camera;
            if (cam == null || Rig == null || dragBone < 0) return;
            Vector3 World(Vector3 at)
            {
                var distance = Vector3.Dot(at - cam.transform.position, cam.transform.forward);
                var unit = cam.orthographic ? cam.orthographicSize * 2 : 2 * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                return (cam.transform.right * delta.x - cam.transform.up * delta.y) * unit;
            }
            if (tab == "collider")
            {
                if (colliderIndex >= Actor.physics.colliders.Count) return;
                var c = Actor.physics.colliders[colliderIndex];
                var bone = c.bone >= 0 ? Rig.Bone((HumanBodyBones)c.bone) : null;
                var move = Quaternion.Inverse(Rig.Root.transform.rotation) * World((bone != null ? bone.position : Vector3.zero) + c.position);
                Edit("col-drag", () => Actor.physics.colliders[colliderIndex].position += move);
                return;
            }
            DragBone(dragChain, dragBone, dragChain.bones[dragBone].position + World(dragChain.bones[dragBone].position));
        }

        /// <summary>根元から掴んだボーンまでを回して目標へ近づける(CCD)。長さは変わらない。</summary>
        public void DragBone(PhysChainData chain, int index, Vector3 target)
        {
            var bone = chain.bones[index];
            var path = new List<Transform>();
            for (var i = chain.parents[index]; i >= 0; i = chain.parents[i]) path.Add(chain.bones[i]);
            for (int pass = 0; pass < 3; pass++)
                foreach (var joint in path)
                {
                    var from = bone.position - joint.position;
                    var to = target - joint.position;
                    if (from.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-8f) continue;
                    // 近い関節ほど大きく曲げ、全体が自然な曲線になるようにする
                    joint.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(from, to), 0.5f) * joint.rotation;
                }
            var pose = PhysSim.Snapshot(chain);
            Edit("bone-drag", () => { var s = SetFor(chain.id); s.pose = pose; s.mode = 2; s.bend = Vector3.zero; });
        }
    }
}
