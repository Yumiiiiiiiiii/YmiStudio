using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public sealed partial class VideoView
    {
        const float HeaderWidth = 230, RowHeight = 20;
        float zoom = 4, scrollX, scrollY;   // zoom = 1フレームあたりのピクセル
        public bool Snap = true;
        bool curves;
        Track selectedTrack;
        readonly HashSet<string> collapsed = new HashSet<string>();
        string copiedJson;

        sealed class Row
        {
            public string group, label;
            public Track track;
            public int actor = -1;
            public int kind;      // 0:見出し 1:カット 2:クリップ 3:接触 4:キー 5:音声
            public Color color;
        }

        static Color GroupColor(string target) =>
            target.StartsWith("camera") ? new Color(0.35f, 0.65f, 0.95f) : target == "actor0" ? new Color(0.95f, 0.55f, 0.65f)
            : target == "actor1" ? new Color(0.65f, 0.85f, 0.45f) : target == "audio" ? new Color(0.8f, 0.7f, 0.35f) : new Color(0.7f, 0.6f, 0.9f);

        static string GroupName(string target) =>
            target.StartsWith("camera") ? "Camera " + (char)('A' + int.Parse(target.Substring(6))) : target == "actor0" ? "Avatar A"
            : target == "actor1" ? "Avatar B" : target == "scene" ? "Lighting / Env / Effects" : target;

        List<Row> Rows()
        {
            var rows = new List<Row>();
            void Group(string target, string label, Action body)
            {
                rows.Add(new Row { group = target, label = label, kind = 0, color = GroupColor(target) });
                if (!collapsed.Contains(target)) body();
            }
            void Tracks(string target)
            {
                foreach (var t in Project.tracks.Where(t => t.target == target))
                    rows.Add(new Row { group = target, label = Channels.Get(target, t.channel)?.label ?? t.channel, track = t, kind = 4, color = GroupColor(target) });
            }
            Group("master", "Master(カット・マーカー)", () => rows.Add(new Row { group = "master", label = "カメラ切り替え", kind = 1, color = GroupColor("camera0") }));
            var cameras = Project.tracks.Where(t => t.target.StartsWith("camera")).Select(t => t.target).Concat(new[] { "camera0" }).Distinct().OrderBy(x => x);
            foreach (var c in cameras) Group(c, GroupName(c), () => Tracks(c));
            for (int i = 0; i < Mathf.Max(1, Window.VideoSources.Count); i++)
            {
                var actor = i;
                Group("actor" + i, GroupName("actor" + i), () =>
                {
                    rows.Add(new Row { group = "actor" + actor, label = "動き(モーション・ポーズ)", kind = 2, actor = actor, color = GroupColor("actor" + actor) });
                    Tracks("actor" + actor);
                });
            }
            if (Window.VideoSources.Count > 1) Group("pair", "Pair Constraints", () => rows.Add(new Row { group = "pair", label = "接触", kind = 3, color = GroupColor("actor1") }));
            Group("scene", GroupName("scene"), () => Tracks("scene"));
            Group("audio", "Audio", () => rows.Add(new Row { group = "audio", label = "音声", kind = 5, color = GroupColor("audio") }));
            return rows;
        }

        float X(Rect area, double frame) => area.x + HeaderWidth + (float)(frame * zoom) - scrollX;
        int FrameAt(Rect area, float x) => Mathf.RoundToInt((x - area.x - HeaderWidth + scrollX) / zoom);

        int Snapped(int frame)
        {
            if (!Snap) return Mathf.Max(0, frame);
            var candidates = new List<int> { Frame, 0, Project.frames };
            candidates.AddRange(Project.markers.Select(m => m.frame));
            candidates.AddRange(Project.clips.Where(c => !Selection.Contains(c)).SelectMany(c => new[] { c.start, c.End }));
            candidates.AddRange(Project.cuts.Where(c => !Selection.Contains(c)).Select(c => c.frame));
            var best = candidates.OrderBy(c => Mathf.Abs(c - frame)).First();
            return Mathf.Max(0, Mathf.Abs(best - frame) * zoom <= 7 ? best : frame);
        }

        int dragMode;              // 0:なし 1:再生ヘッド 2:移動 3:左端 4:右端 5:範囲選択 6:高さ変更
        int dragFrom;
        Vector2 boxFrom;
        readonly List<(object item, int frame, int length)> originals = new List<(object, int, int)>();

        static int StartOf(object o) => o is Key k ? k.frame : o is Clip c ? c.start : o is ContactSpan s ? s.start : o is Cut u ? u.frame : o is Marker m ? m.frame : 0;
        static int LengthOf(object o) => o is Clip c ? c.length : o is ContactSpan s ? s.end - s.start : 0;
        bool Locked(object item) => item is Key k && Project.tracks.Any(t => t.locked && t.keys.Contains(k));

        void Timeline(Rect area)
        {
            GUI.Box(area, GUIContent.none, EditorStyles.helpBox);
            var bar = new Rect(area.x, area.y, area.width, 22);
            var ruler = new Rect(area.x, bar.yMax, area.width, 20);
            var body = new Rect(area.x, ruler.yMax, area.width, area.height - 42 - 14);
            var e = Event.current;

            GUILayout.BeginArea(bar, EditorStyles.toolbar);
            GUILayout.BeginHorizontal();
            curves = !GUILayout.Toggle(!curves, "タイムライン", EditorStyles.toolbarButton, GUILayout.Width(90));
            curves = GUILayout.Toggle(curves, "カーブ", EditorStyles.toolbarButton, GUILayout.Width(60));
            Snap = GUILayout.Toggle(Snap, "スナップ", EditorStyles.toolbarButton, GUILayout.Width(60));
            if (GUILayout.Button("ループ範囲: 開始", EditorStyles.toolbarButton, GUILayout.Width(100))) Edit("loop", () => { Project.loopStart = Frame; if (Project.loopEnd <= Frame) Project.loopEnd = Project.frames; });
            if (GUILayout.Button("終了", EditorStyles.toolbarButton, GUILayout.Width(40))) Edit("loop", () => Project.loopEnd = Frame + 1);
            if (GUILayout.Button("解除", EditorStyles.toolbarButton, GUILayout.Width(40))) Edit("loop", () => Project.loopStart = Project.loopEnd = 0);
            if (GUILayout.Button("マーカー(M)", EditorStyles.toolbarButton, GUILayout.Width(80))) Edit("marker", () => Project.markers.Add(new Marker { frame = Frame, name = "M" + (Project.markers.Count + 1) }));
            GUILayout.Label("拡大", GUILayout.Width(30));
            zoom = GUILayout.HorizontalSlider(zoom, 0.4f, 20, GUILayout.Width(100));
            GUILayout.Label("I:キー追加  Ctrl+D:複製  Ctrl+C/X/V  Delete  Space:再生", EditorStyles.miniLabel);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            // 目盛り
            var visibleWidth = area.width - HeaderWidth;
            EditorGUI.DrawRect(ruler, new Color(0.16f, 0.16f, 0.17f));
            var fps = Project.Fps;
            var step = new[] { 1, 5, 10, 15, 30, 60, 150, 300, 600, 1800 }.First(s => s * zoom >= 40 || s == 1800);
            for (int f = (int)(scrollX / zoom) / step * step; X(area, f) < area.xMax && f <= Project.frames + step; f += step)
            {
                var x = X(area, f);
                if (x < area.x + HeaderWidth) continue;
                EditorGUI.DrawRect(new Rect(x, ruler.y + 12, 1, 8), Color.gray);
                GUI.Label(new Rect(x + 2, ruler.y, 70, 16), step * zoom > 60 ? $"{f} ({f / fps:0.0}s)" : f.ToString(), EditorStyles.miniLabel);
            }
            foreach (var m in Project.markers)
                if (X(area, m.frame) >= area.x + HeaderWidth) GUI.Label(new Rect(X(area, m.frame) - 3, ruler.y - 1, 40, 14), "▼" + m.name, EditorStyles.miniBoldLabel);
            if (Project.loopEnd > Project.loopStart)
            {
                var a = Mathf.Max(area.x + HeaderWidth, X(area, Project.loopStart));
                EditorGUI.DrawRect(new Rect(a, ruler.yMax - 3, Mathf.Max(0, X(area, Project.loopEnd) - a), 3), new Color(0.3f, 0.8f, 0.5f));
            }
            if (e.type == EventType.MouseDown && ruler.Contains(e.mousePosition) && e.mousePosition.x > area.x + HeaderWidth)
            { dragMode = 1; Seek(FrameAt(area, e.mousePosition.x)); GUIUtility.keyboardControl = 0; e.Use(); }

            // スクロールと拡大
            if (e.type == EventType.ScrollWheel && area.Contains(e.mousePosition))
            {
                if (e.control)
                {
                    var at = FrameAt(area, e.mousePosition.x);
                    zoom = Mathf.Clamp(zoom * (e.delta.y > 0 ? 0.85f : 1.18f), 0.4f, 20);
                    scrollX = Mathf.Max(0, at * zoom - (e.mousePosition.x - area.x - HeaderWidth));
                }
                else if (e.shift) scrollX = Mathf.Max(0, scrollX + (Mathf.Abs(e.delta.x) > Mathf.Abs(e.delta.y) ? e.delta.x : e.delta.y) * 20);
                else scrollY = Mathf.Max(0, scrollY + e.delta.y * 14);
                e.Use();
            }
            scrollX = GUI.HorizontalScrollbar(new Rect(area.x + HeaderWidth, area.yMax - 14, visibleWidth, 14), scrollX, visibleWidth, 0, Mathf.Max(visibleWidth, (Project.frames + 30) * zoom));

            GUI.BeginClip(body);
            var local = new Rect(0, 0, body.width, body.height);
            if (curves) CurveEditor(local); else Lanes(local);
            var head = X(local, Frame);
            if (head >= HeaderWidth) EditorGUI.DrawRect(new Rect(head, 0, 1.5f, local.height), new Color(1, 0.35f, 0.3f));
            GUI.EndClip();

            if (dragMode == 1 && e.type == EventType.MouseDrag) { Seek(FrameAt(area, e.mousePosition.x)); e.Use(); }
            if (e.rawType == EventType.MouseUp)
            {
                if (dragMode >= 2 && dragMode <= 4) SettleKeys(originals.Select(o => o.item).OfType<Key>().ToList());
                dragMode = 0;
            }
        }

        /// <summary>ドラッグが終わってから、重なったキーを片付ける(動かした方を残す)。</summary>
        void SettleKeys(List<Key> moved)
        {
            var tracks = Project.tracks.Where(t => t.keys.Any(moved.Contains) && t.keys.GroupBy(k => k.frame).Any(g => g.Count() > 1)).ToList();
            if (tracks.Count > 0) Edit("drag-items", () => { foreach (var t in tracks) Curves.Settle(t.keys, moved); });
        }

        void Lanes(Rect area)
        {
            var e = Event.current;
            var rows = Rows();
            scrollY = Mathf.Min(scrollY, Mathf.Max(0, rows.Count * RowHeight - area.height));
            var hits = new List<(Rect rect, object item)>();
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var r = new Rect(0, i * RowHeight - scrollY, area.width, RowHeight);
                if (r.yMax < 0 || r.y > area.height) continue;
                EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, RowHeight - 1), row.kind == 0 ? new Color(0.23f, 0.23f, 0.25f) : i % 2 == 0 ? new Color(0.19f, 0.19f, 0.2f) : new Color(0.205f, 0.205f, 0.215f));
                EditorGUI.DrawRect(new Rect(0, r.y, 3, RowHeight - 1), row.color);
                Header(new Rect(4, r.y, HeaderWidth - 6, RowHeight), row);

                void Block(object item, int start, int length, string label, Color color)
                {
                    var x = X(area, start);
                    var w = Mathf.Max(6, length * zoom);
                    if (x + w < HeaderWidth || x > area.width) return;
                    var clipped = new Rect(Mathf.Max(HeaderWidth, x), r.y + 2, Mathf.Max(0, x + w - Mathf.Max(HeaderWidth, x)), RowHeight - 5);
                    EditorGUI.DrawRect(clipped, Selection.Contains(item) ? Color.Lerp(color, Color.white, 0.55f) : color * 0.75f);
                    GUI.Label(clipped, label, EditorStyles.whiteMiniLabel);
                    hits.Add((clipped, item));
                }

                switch (row.kind)
                {
                    case 1:
                        foreach (var cut in Project.cuts)
                            Block(cut, cut.frame, cut.transition == Transition.Cut ? Mathf.Max(1, (int)(36 / zoom)) : cut.duration, "Cam " + (char)('A' + cut.camera) + (cut.transition == Transition.Cut ? "" : " " + cut.transition), row.color);
                        break;
                    case 2:
                        foreach (var c in Project.clips.Where(c => c.actor == row.actor).OrderBy(c => c.start))
                        {
                            var name = c.kind == "mmd" ? "MMD: " + Path.GetFileNameWithoutExtension(c.id) : c.kind == "motion" ? MotionLibrary.Get(c.id).name : c.kind == "anim" ? Path.GetFileNameWithoutExtension(c.id) : c.kind == "user" ? "取り込んだポーズ" : PoseLibrary.Get(c.id).name;
                            Block(c, c.start, c.length, name, row.color);
                            if (c.blend > 0) EditorGUI.DrawRect(new Rect(Mathf.Max(HeaderWidth, X(area, c.start)), r.yMax - 5, Mathf.Max(0, X(area, c.start + c.blend) - Mathf.Max(HeaderWidth, X(area, c.start))), 2), Color.white);
                        }
                        break;
                    case 3:
                        foreach (var s in Project.contacts) Block(s, s.start, s.end - s.start, $"{(char)('A' + s.contact.actor)} {s.contact.limb}→{s.contact.point}", row.color);
                        break;
                    case 4:
                        foreach (var k in row.track.keys)
                        {
                            var x = X(area, k.frame);
                            if (x < HeaderWidth - 4 || x > area.width) continue;
                            var mark = new Rect(x - 6, r.y + 2, 12, RowHeight - 4);
                            GUI.color = Selection.Contains(k) ? Color.yellow : row.track.muted ? Color.gray : Color.white;
                            GUI.Label(mark, k.interp == Interp.Constant ? "■" : "◆", EditorStyles.boldLabel);
                            GUI.color = Color.white;
                            hits.Add((mark, k));
                        }
                        break;
                    case 5:
                        foreach (var a in Project.audio)
                        {
                            var x = X(area, a.start * Project.Fps);
                            var w = (float)(VideoAudio.Duration(a) * Project.Fps) * zoom;
                            var box = new Rect(Mathf.Max(HeaderWidth, x), r.y + 1, Mathf.Max(0, x + w - Mathf.Max(HeaderWidth, x)), RowHeight - 3);
                            EditorGUI.DrawRect(box, row.color * 0.4f);
                            if (e.type == EventType.Repaint && w > 4)
                            {
                                var peaks = VideoAudio.Peaks(a, Mathf.Min(600, (int)w));
                                for (int p = 0; p < peaks.Length; p++)
                                {
                                    var px = x + p * w / peaks.Length;
                                    if (px >= HeaderWidth && px < area.width) EditorGUI.DrawRect(new Rect(px, box.center.y - peaks[p] * 8, 1, Mathf.Max(1, peaks[p] * 16)), row.color);
                                }
                            }
                        }
                        break;
                }
            }

            var mouse = e.mousePosition;
            if (e.type == EventType.MouseDown && e.button == 0 && mouse.x > HeaderWidth && area.Contains(mouse))
            {
                GUIUtility.keyboardControl = 0;
                var hit = hits.LastOrDefault(h => h.rect.Contains(mouse));
                if (hit.item == null)
                {
                    if (!e.control && !e.shift) Selection.Clear();
                    dragMode = 5; boxFrom = mouse;
                }
                else
                {
                    if (e.control && Selection.Contains(hit.item)) Selection.Remove(hit.item);
                    else
                    {
                        if (!e.control && !e.shift && !Selection.Contains(hit.item)) Selection.Clear();
                        if (!Selection.Contains(hit.item)) Selection.Add(hit.item);
                    }
                    var edge = hit.item is Clip || hit.item is ContactSpan;
                    dragMode = edge && mouse.x > hit.rect.xMax - 6 ? 4 : edge && mouse.x < hit.rect.x + 6 ? 3 : 2;
                    dragFrom = FrameAt(area, mouse.x);
                    originals.Clear();
                    originals.AddRange(Selection.Where(s => !Locked(s)).Select(s => (s, StartOf(s), LengthOf(s))));
                }
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && (dragMode >= 2 && dragMode <= 4)) { DragItems(FrameAt(area, mouse.x) - dragFrom); e.Use(); }
            else if (dragMode == 5)
            {
                var box = Rect.MinMaxRect(Mathf.Min(mouse.x, boxFrom.x), Mathf.Min(mouse.y, boxFrom.y), Mathf.Max(mouse.x, boxFrom.x), Mathf.Max(mouse.y, boxFrom.y));
                if (e.type == EventType.Repaint) EditorGUI.DrawRect(box, new Color(0.4f, 0.6f, 1, 0.18f));
                if (e.type == EventType.MouseDrag) { Window.Repaint(); e.Use(); }
                if (e.rawType == EventType.MouseUp)
                    foreach (var h in hits) if (h.rect.Overlaps(box) && !Selection.Contains(h.item)) Selection.Add(h.item);
            }
        }

        void DragItems(int delta)
        {
            if (originals.Count == 0 || originals.Any(o => o.item == null)) return;
            var (first, frame, length) = originals[0];
            var anchor = dragMode == 4 ? frame + length : frame;
            delta = Snapped(anchor + delta) - anchor;
            Edit("drag-items", () =>
            {
                foreach (var (item, start, size) in originals)
                {
                    var at = Mathf.Max(0, start + delta);
                    if (item is Key k) k.frame = at;
                    else if (item is Cut u) u.frame = at;
                    else if (item is Marker m) m.frame = at;
                    else if (item is Clip c)
                    {
                        if (dragMode == 4) c.length = Mathf.Max(1, size + delta);
                        else if (dragMode == 3) { var s = Mathf.Clamp(start + delta, 0, start + size - 1); c.length = start + size - s; c.start = s; }
                        else c.start = at;
                    }
                    else if (item is ContactSpan s)
                    {
                        if (dragMode == 4) s.end = Mathf.Max(s.start + 1, start + size + delta);
                        else if (dragMode == 3) s.start = Mathf.Clamp(start + delta, 0, s.end - 1);
                        else { s.start = at; s.end = at + size; }
                    }
                }
                foreach (var t in Project.tracks) Curves.Order(t.keys);
            });
        }

        void Header(Rect r, Row row)
        {
            if (row.kind == 0)
            {
                var open = !collapsed.Contains(row.group);
                if (GUI.Button(r, (open ? "▼ " : "▶ ") + row.label, EditorStyles.boldLabel)) { if (open) collapsed.Add(row.group); else collapsed.Remove(row.group); }
                return;
            }
            var t = row.track;
            var label = new Rect(r.x + 10, r.y, t != null ? r.width - 120 : r.width - 10, r.height);
            if (t == null) { GUI.Label(label, row.label, EditorStyles.miniLabel); return; }
            if (GUI.Button(label, row.label, selectedTrack == t ? EditorStyles.miniBoldLabel : EditorStyles.miniLabel)) { selectedTrack = t; Selection.Clear(); }
            var x = label.xMax;
            bool Toggle(string text, bool on)
            {
                var next = GUI.Toggle(new Rect(x, r.y + 2, 18, 16), on, text, EditorStyles.miniButton);
                x += 18;
                return next;
            }
            var muted = Toggle("M", t.muted); var solo = Toggle("S", t.solo); var locked = Toggle("L", t.locked);
            if (muted != t.muted || solo != t.solo || locked != t.locked) Edit("track-flags", () => { t.muted = muted; t.solo = solo; t.locked = locked; });
            if (GUI.Button(new Rect(x, r.y + 2, 18, 16), "◇", EditorStyles.miniButton)) AddKey(t.target, t.channel);
            x += 18;
            if (GUI.Button(new Rect(x, r.y + 2, 18, 16), "▲", EditorStyles.miniButton)) MoveTrack(t, -1);
            x += 18;
            if (GUI.Button(new Rect(x, r.y + 2, 18, 16), "複", EditorStyles.miniButton)) CopyTrack(t);
        }

        void MoveTrack(Track t, int delta) => Edit("track-order", () =>
        {
            var same = Project.tracks.Where(x => x.target == t.target).ToList();
            var i = same.IndexOf(t) + delta;
            if (i < 0 || i >= same.Count) return;
            var a = Project.tracks.IndexOf(t); var b = Project.tracks.IndexOf(same[i]);
            Project.tracks[a] = same[i]; Project.tracks[b] = t;
        });

        /// <summary>もう一方のアバター/次のカメラへトラックを複製する。</summary>
        void CopyTrack(Track t)
        {
            var target = t.target == "actor0" ? "actor1" : t.target == "actor1" ? "actor0" : t.target.StartsWith("camera") ? "camera" + (int.Parse(t.target.Substring(6)) + 1) % 4 : null;
            if (target == null) return;
            Edit("track-copy", () =>
            {
                var copy = Project.Get(target, t.channel);
                if (copy.locked) return;
                copy.keys =t.keys.Select(k => k.Clone()).ToList();
            });
        }

        // ---------------- 編集操作 ----------------

        public void KeySelectedTrack()
        {
            if (selectedTrack != null && Project.tracks.Contains(selectedTrack)) AddKey(selectedTrack.target, selectedTrack.channel);
            else KeyCamera();
        }

        public void DeleteSelection()
        {
            if (Selection.Count == 0) return;
            Edit("delete", () =>
            {
                foreach (var t in Project.tracks.Where(t => !t.locked)) t.keys.RemoveAll(Selection.Contains);
                Project.tracks.RemoveAll(t => t.keys.Count == 0);
                Project.clips.RemoveAll(Selection.Contains);
                Project.contacts.RemoveAll(Selection.Contains);
                Project.cuts.RemoveAll(Selection.Contains);
                Project.markers.RemoveAll(Selection.Contains);
                Selection.Clear();
            });
        }

        [Serializable]
        class Clipboard
        {
            public List<Track> tracks = new List<Track>();
            public List<Clip> clips = new List<Clip>();
            public List<ContactSpan> contacts = new List<ContactSpan>();
            public List<Cut> cuts = new List<Cut>();
        }

        public void Copy()
        {
            var c = new Clipboard();
            foreach (var t in Project.tracks)
            {
                var keys = t.keys.Where(Selection.Contains).Select(k => k.Clone()).ToList();
                if (keys.Count > 0) c.tracks.Add(new Track { target = t.target, channel = t.channel, keys = keys });
            }
            c.clips = Selection.OfType<Clip>().ToList();
            c.contacts = Selection.OfType<ContactSpan>().ToList();
            c.cuts = Selection.OfType<Cut>().ToList();
            copiedJson = JsonUtility.ToJson(c);
        }

        /// <summary>コピーした中で最も早いものが at に来るように貼る。</summary>
        public void Paste(int at)
        {
            if (string.IsNullOrEmpty(copiedJson)) return;
            var c = JsonUtility.FromJson<Clipboard>(copiedJson);
            var starts = c.tracks.SelectMany(t => t.keys.Select(k => k.frame)).Concat(c.clips.Select(x => x.start)).Concat(c.contacts.Select(x => x.start)).Concat(c.cuts.Select(x => x.frame)).ToList();
            if (starts.Count == 0) return;
            var shift = at - starts.Min();
            Edit("paste" + at, () =>
            {
                Selection.Clear();
                foreach (var t in c.tracks)
                {
                    var target = Project.Get(t.target, t.channel);
                    if (target.locked) continue;
                    foreach (var k in t.keys)
                    {
                        k.frame += shift;
                        target.keys.RemoveAll(x => x.frame == k.frame);
                        target.keys.Add(k);
                        Selection.Add(k);
                    }
                    Curves.Sort(target.keys);
                }
                foreach (var x in c.clips) { x.start += shift; Project.clips.Add(x); Selection.Add(x); }
                foreach (var x in c.contacts) { x.start += shift; x.end += shift; Project.contacts.Add(x); Selection.Add(x); }
                foreach (var x in c.cuts) { x.frame += shift; Project.cuts.Add(x); Selection.Add(x); }
            });
        }

        public void Duplicate()
        {
            if (Selection.Count == 0) return;
            var first = Selection.Min(StartOf);
            var end = Selection.Max(o => StartOf(o) + Mathf.Max(1, LengthOf(o)));
            var kept = copiedJson;
            Copy();
            Paste(first + Mathf.Max(end - first, Project.Frame(0.5)));
            copiedJson = kept;
        }

        /// <summary>選択したキーの時間を、選択範囲の中で拡大縮小する。</summary>
        public void ScaleSelection(float factor)
        {
            var keys = Selection.OfType<Key>().Where(k => !Locked(k)).ToList();
            if (keys.Count < 2) return;
            var first = keys.Min(k => k.frame);
            Edit("scale-keys", () =>
            {
                foreach (var k in keys) k.frame = first + Mathf.RoundToInt((k.frame - first) * factor);
                foreach (var t in Project.tracks) Curves.Sort(t.keys);
            });
        }

        // ---------------- インスペクター ----------------

        void Inspector()
        {
            var item = Selection.LastOrDefault();
            if (item is Clip clip) ClipInspector(clip);
            else if (item is Key key) KeyInspector(key);
            else if (item is Cut cut) CutInspector(cut);
            else if (item is ContactSpan span) ContactInspector(span);
            else
            {
                GUILayout.Label("カメラ " + (char)('A' + camera), EditorStyles.boldLabel);
                foreach (var c in Channels.All.Where(c => c.group == "camera")) ChannelField("camera" + camera, c);
                if (Button("この位置をまとめてキーにする (I)")) KeyCamera();
            }
            if (Selection.Count > 1)
            {
                GUILayout.Space(8);
                GUILayout.Label($"{Selection.Count} 個を選択中", EditorStyles.boldLabel);
                GUILayout.BeginHorizontal();
                if (Button("時間 ×0.5")) ScaleSelection(0.5f);
                if (Button("×2")) ScaleSelection(2);
                if (Button("時間反転")) ReverseSelection();
                GUILayout.EndHorizontal();
                if (Button("左右反転(値の符号)")) NegateSelection();
                if (Button("削除")) DeleteSelection();
            }
        }

        public void ReverseSelection()
        {
            var keys = Selection.OfType<Key>().Where(k => !Locked(k)).ToList();
            if (keys.Count < 2) return;
            var from = keys.Min(k => k.frame); var to = keys.Max(k => k.frame);
            Edit("reverse", () => { foreach (var t in Project.tracks.Where(t => t.keys.Any(keys.Contains))) Curves.Reverse(t.keys, from, to); });
        }

        public void NegateSelection() => Edit("negate", () =>
        {
            foreach (var t in Project.tracks.Where(t => !t.locked))
            {
                if (t.channel != "yaw" && t.channel != "headYaw" && t.channel != "eyeYaw" && t.channel != "headRoll" && t.channel != "roll" && t.channel != "position") continue;
                foreach (var k in t.keys.Where(Selection.Contains)) { k.v[0] = -k.v[0]; k.inTan = -k.inTan; k.outTan = -k.outTan; }
            }
            foreach (var c in Selection.OfType<Clip>()) c.mirror = !c.mirror;
        });

        void ClipInspector(Clip c)
        {
            GUILayout.Label("動きの区間", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var start = EditorGUILayout.IntField("開始", c.start);
            var length = EditorGUILayout.IntField("長さ", c.length);
            var blend = EditorGUILayout.IntField("前との混ぜ(フレーム)", c.blend);
            var speed = EditorGUILayout.Slider("速さ", c.speed, 0, 3);
            var strength = EditorGUILayout.Slider("強さ", c.strength, 0, 1);
            var offset = EditorGUILayout.FloatField("開始位置(秒)", c.offset);
            var mirror = EditorGUILayout.Toggle("左右反転", c.mirror);
            var loop = EditorGUILayout.Toggle("ループ", c.loop);
            var parts = new[] { "all", "upper", "arms", "head", "legs" };
            var part = parts[EditorGUILayout.Popup("適用部位", Mathf.Max(0, Array.IndexOf(parts, c.parts)), new[] { "全身", "上半身", "腕と手", "首と頭", "脚" })];
            var kinds = new[] { "pose", "motion", "anim" };
            var kind = c.kind;
            var id = c.id;
            if (c.kind == "pose")
            {
                var poses = PoseLibrary.All;
                var i = Mathf.Max(0, poses.FindIndex(p => p.id == c.id));
                var next = EditorGUILayout.Popup("ポーズ", i, poses.Select(p => p.category + "/" + p.name).ToArray());
                if (next != i) id = poses[next].id;
            }
            if (c.kind == "motion")
            {
                var m = MotionLibrary.Get(c.id);
                EditorGUILayout.LabelField("推奨表情", ExpressionLibrary.Get(m.expression).name);
            }
            var external = EditorGUILayout.ObjectField("AnimationClip に差し替え", null, typeof(AnimationClip), false) as AnimationClip;
            if (external != null) { kind = "anim"; id = AssetDatabase.GetAssetPath(external); }
            if (EditorGUI.EndChangeCheck())
                Edit("clip" + c.start, () =>
                {
                    c.start = Mathf.Max(0, start); c.length = Mathf.Max(1, length); c.blend = Mathf.Max(0, blend); c.speed = speed; c.strength = strength;
                    c.offset = offset; c.mirror = mirror; c.loop = loop; c.parts = part; c.kind = kind; c.id = id;
                });
            if (Button("削除")) DeleteSelection();
        }

        void KeyInspector(Key k)
        {
            var track = Project.tracks.FirstOrDefault(t => t.keys.Contains(k));
            if (track == null) return;
            var channel = Channels.Get(track.target, track.channel);
            GUILayout.Label($"キー: {GroupName(track.target)} / {channel?.label ?? track.channel}", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            // 入力の途中の値で他のキーを消さないように、確定してから反映する
            var frame = EditorGUILayout.DelayedIntField("フレーム", k.frame);
            var interp = (Interp)EditorGUILayout.Popup("次までの補間", (int)k.interp,
                new[] { "直線", "一定(切り替え)", "ゆっくり始まる", "ゆっくり終わる", "両方ゆっくり", "なめらか", "ベジェ" });
            var values = k.v == null ? null : (float[])k.v.Clone();
            var text = k.s;
            if (values != null) for (int i = 0; i < values.Length; i++) values[i] = EditorGUILayout.FloatField("値 " + "XYZW"[i], values[i]);
            else text = EditorGUILayout.DelayedTextField("値", text);
            var inTan = k.inTan; var outTan = k.outTan; var broken = k.broken;
            if (interp == Interp.Bezier)
            {
                broken = EditorGUILayout.Toggle("左右を別々に", broken);
                var i = EditorGUILayout.FloatField("入りの接線(値/秒)", inTan);
                var o = EditorGUILayout.FloatField("出の接線(値/秒)", outTan);
                if (!broken && i != inTan) o = i;
                if (!broken && o != outTan) i = o;
                inTan = i; outTan = o;
            }
            if (EditorGUI.EndChangeCheck() && !track.locked)
                Edit("key-edit", () =>
                {
                    k.frame = Mathf.Max(0, frame); k.interp = interp; k.v = values; k.s = text; k.inTan = inTan; k.outTan = outTan; k.broken = broken;
                    Curves.Settle(track.keys, new[] { k });
                });
            if (!track.locked && channel != null && !channel.discrete && Button("このトラックのキーを間引く"))
                Edit("reduce", () => track.keys = Curves.Reduce(track.keys, ReduceTolerance));
            ReduceTolerance = EditorGUILayout.FloatField("間引きの許容誤差", ReduceTolerance);
            if (!track.locked && Button("トラックをループ化(最後を最初の値に)"))
                Edit("loop-track", () => { var first = track.keys[0]; Curves.Set(track.keys, Project.frames - 1, first.v == null ? null : (float[])first.v.Clone(), first.s, first.interp); });
            if (Button("削除")) DeleteSelection();
        }

        void CutInspector(Cut c)
        {
            GUILayout.Label("カメラ切り替え", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var frame = EditorGUILayout.IntField("フレーム", c.frame);
            var cam = EditorGUILayout.IntPopup("カメラ", c.camera, new[] { "A", "B", "C", "D" }, new[] { 0, 1, 2, 3 });
            var transition = (Transition)EditorGUILayout.Popup("切り替え方", (int)c.transition, new[] { "カット", "クロスフェード", "黒フェード", "白フェード", "ワイプ", "ズーム", "ブラー" });
            var duration = EditorGUILayout.IntField("長さ", c.duration);
            if (EditorGUI.EndChangeCheck()) Edit("cut-edit", () => { c.frame = Mathf.Max(0, frame); c.camera = cam; c.transition = transition; c.duration = Mathf.Max(1, duration); });
            if (Button("削除")) DeleteSelection();
        }

        void ContactInspector(ContactSpan s)
        {
            GUILayout.Label("2人の接触", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var start = EditorGUILayout.IntField("接触開始", s.start);
            var end = EditorGUILayout.IntField("接触終了", s.end);
            var fade = EditorGUILayout.IntField("効き始め/終わり", s.fade);
            var weight = EditorGUILayout.Slider("追従の強さ", s.contact.weight, 0, 1);
            var point = (BodyPoint)EditorGUILayout.EnumPopup("接触先", s.contact.point);
            var limb = (Limb)EditorGUILayout.EnumPopup("動かす部位", s.contact.limb);
            var offset = EditorGUILayout.Vector3Field("位置のずらし", s.contact.offset);
            var locked = EditorGUILayout.Toggle("固定(追従しない)", s.contact.locked);
            if (EditorGUI.EndChangeCheck())
                Edit("contact-edit", () =>
                {
                    s.start = Mathf.Max(0, start); s.end = Mathf.Max(s.start + 1, end); s.fade = Mathf.Max(0, fade);
                    s.contact.weight = weight; s.contact.point = point; s.contact.limb = limb; s.contact.offset = offset; s.contact.locked = locked;
                });
            if (Button("解除(削除)")) DeleteSelection();
        }

        // ---------------- カーブ ----------------

        Key curveDrag;
        int curveComponent, curveHandle;
        float curveMin, curveMax;

        void CurveEditor(Rect area)
        {
            var e = Event.current;
            var rows = Project.tracks.Where(t => t.keys.Count > 0 && t.keys[0].v != null).ToList();
            var y = 0f - scrollY;
            foreach (var t in rows)
            {
                var name = GroupName(t.target) + " / " + (Channels.Get(t.target, t.channel)?.label ?? t.channel);
                if (GUI.Button(new Rect(4, y, HeaderWidth - 6, 18), name, selectedTrack == t ? EditorStyles.miniBoldLabel : EditorStyles.miniLabel)) selectedTrack = t;
                y += 18;
            }
            if (selectedTrack == null || !rows.Contains(selectedTrack)) selectedTrack = rows.FirstOrDefault();
            if (selectedTrack == null) { GUI.Label(new Rect(HeaderWidth + 10, 10, 300, 20), "数値のキーがあるトラックがありません。"); return; }
            var track = selectedTrack;
            var channels = track.keys[0].v.Length;
            if (curveDrag == null)
            {
                curveMin = track.keys.Min(k => k.v.Min()); curveMax = track.keys.Max(k => k.v.Max());
                var pad = Mathf.Max(0.1f, (curveMax - curveMin) * 0.2f);
                curveMin -= pad; curveMax += pad;
            }
            float Y(float v) => area.height - 6 - (v - curveMin) / (curveMax - curveMin) * (area.height - 12);
            var colors = new[] { new Color(1, 0.4f, 0.4f), new Color(0.5f, 0.9f, 0.4f), new Color(0.45f, 0.65f, 1), Color.white };
            for (int i = 0; i <= 4; i++)
            {
                var v = Mathf.Lerp(curveMin, curveMax, i / 4f);
                EditorGUI.DrawRect(new Rect(HeaderWidth, Y(v), area.width, 1), new Color(1, 1, 1, 0.07f));
                GUI.Label(new Rect(HeaderWidth + 2, Y(v) - 8, 60, 14), v.ToString("0.##"), EditorStyles.miniLabel);
            }
            for (int c = 0; c < channels; c++)
            {
                if (e.type == EventType.Repaint)
                {
                    var from = Mathf.Max(0, FrameAt(area, HeaderWidth));
                    var points = new List<Vector3>();
                    for (float x = HeaderWidth; x < area.width; x += 3)
                        points.Add(new Vector3(x, Y(Curves.Value(track.keys, Mathf.Max(0, (x - HeaderWidth + scrollX) / zoom), c, Project.Fps))));
                    Handles.color = colors[c];
                    Handles.DrawAAPolyLine(2, points.ToArray());
                }
                foreach (var k in track.keys)
                {
                    var at = new Vector2(X(area, k.frame), Y(k.v[c]));
                    if (at.x < HeaderWidth) continue;
                    EditorGUI.DrawRect(new Rect(at.x - 4, at.y - 4, 8, 8), Selection.Contains(k) ? Color.yellow : colors[c]);
                    var handle = at + new Vector2(30, -(k.outTan * (float)(30 / zoom / Project.Fps)) / (curveMax - curveMin) * (area.height - 12));
                    if (k.interp == Interp.Bezier && Selection.Contains(k) && c == 0)
                    {
                        Handles.color = Color.yellow;
                        Handles.DrawLine(at, handle);
                        EditorGUI.DrawRect(new Rect(handle.x - 3, handle.y - 3, 6, 6), Color.yellow);
                        if (e.type == EventType.MouseDown && Vector2.Distance(e.mousePosition, handle) < 7) { curveDrag = k; curveHandle = 1; e.Use(); }
                    }
                    if (e.type == EventType.MouseDown && Vector2.Distance(e.mousePosition, at) < 7)
                    {
                        curveDrag = k; curveComponent = c; curveHandle = 0;
                        if (!e.control) Selection.Clear();
                        Selection.Add(k);
                        GUIUtility.keyboardControl = 0;
                        e.Use();
                    }
                }
            }
            if (curveDrag != null && e.type == EventType.MouseDrag && !track.locked)
            {
                var k = curveDrag;
                var perPixel = (curveMax - curveMin) / (area.height - 12);
                if (curveHandle == 1)
                    Edit("tangent", () => { k.outTan -= e.delta.y * perPixel / (float)(30 / zoom / Project.Fps); if (!k.broken) k.inTan = k.outTan; });
                else
                    Edit("curve-drag", () =>
                    {
                        k.v[curveComponent] = curveMin + (area.height - 6 - e.mousePosition.y) * perPixel;
                        k.frame = Snapped(FrameAt(area, e.mousePosition.x));
                        Curves.Order(track.keys);
                    });
                e.Use();
            }
            if (e.rawType == EventType.MouseUp && curveDrag != null) { SettleKeys(new List<Key> { curveDrag }); curveDrag = null; }
        }
    }
}
