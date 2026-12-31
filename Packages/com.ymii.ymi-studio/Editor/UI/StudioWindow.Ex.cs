using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>EXメニューの実行環境(Play Mode)との接続。</summary>
    public sealed partial class StudioWindow
    {
        sealed class Link
        {
            public Av3Runtime runtime;
            public AppearanceMirror mirror;
            public bool restored;
            public int signature;
            public double settleUntil;
        }

        readonly Dictionary<int, Link> links = new Dictionary<int, Link>();
        readonly List<(double time, int actor, string name, float value)> releases = new List<(double, int, string, float)>();
        public readonly List<string> ExHistory = new List<string>();
        double nextRuntimePoll;
        /// <summary>接続や値が変わるたびに増える。EXメニュー画面の更新に使う。</summary>
        public int ExVersion { get; private set; }

        public int ActorCount => avatars.Count(a => a != null);
        public string ActorName(int actor) => actor < avatars.Count && avatars[actor] != null ? avatars[actor].name : "-";
        public ShotState Shot => State;
        public Av3Runtime RuntimeOf(int actor) => links.TryGetValue(actor, out var l) && l.runtime.Live != null ? l.runtime : null;

        /// <summary>EXメニューへ接続する。失敗した理由を返す(成功は null)。撮影機能はそのまま使える。</summary>
        public string ConnectEx(int actor)
        {
            if (RuntimeOf(actor) != null) return null;
            if (actor >= avatars.Count || avatars[actor] == null) return "アバターを選んでください。";
            // 止まってしまった前の接続が残っていれば片付ける
            if (links.TryGetValue(actor, out var stale) && stale?.runtime != null)
            {
                if (stale.runtime.Template != null) session.Mirrors.Remove(stale.runtime.Template);
                stale.runtime.Dispose();
                links.Remove(actor);
            }
            try
            {
                var runtime = Av3Runtime.Connect(avatars[actor], new Vector3(200 + actor * 5, 0, 0));
                links[actor] = new Link { runtime = runtime, mirror = new AppearanceMirror(runtime), settleUntil = EditorApplication.timeSinceStartup + 3 };
                session.Mirrors[runtime.Template] = links[actor].mirror;
                SyncSources();
                ExVersion++;
                RequestRender();
                return null;
            }
            catch (Exception e)
            {
                var inner = e is System.Reflection.TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                Debug.LogException(inner);
                return "EXメニューに接続できませんでした: " + inner.Message;
            }
        }

        public void DisconnectAll()
        {
            if (links.Count == 0) return;
            foreach (var link in links.Values)
            {
                if (session != null && link.runtime.Template != null) session.Mirrors.Remove(link.runtime.Template);
                link.runtime.Dispose();
            }
            links.Clear();
            releases.Clear();
            if (session != null) { session.Mirrors.Clear(); SyncSources(); }
            ExVersion++;
            RequestRender();
        }

        void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingPlayMode) return;
            if (links.Count > 0) BakeVisibility();
            DisconnectAll();
        }

        /// <summary>Play Mode を抜けても衣装の表示/非表示が残るように、撮影設定へ書き写す(名前が一意のものだけ)。</summary>
        void BakeVisibility()
        {
            EnsureRig();
            Edit("ex-bake", () =>
            {
                for (int i = 0; i < session.Rigs.Count && i < State.actors.Count; i++)
                {
                    if (RuntimeOf(i) == null) continue;
                    var actor = State.actors[i];
                    foreach (var group in session.Rigs[i].Root.GetComponentsInChildren<Renderer>(true).GroupBy(r => r.name).Where(g => g.Count() == 1))
                    {
                        actor.exHidden.Remove(group.Key);
                        actor.exShown.Remove(group.Key);
                        (group.First().enabled ? actor.exShown : actor.exHidden).Add(group.Key);
                    }
                }
            });
        }

        /// <summary>EXメニューの操作。値は撮影設定にも記録する。</summary>
        public void SetExParameter(int actor, string name, float value, string by = null)
        {
            var runtime = RuntimeOf(actor);
            if (runtime == null || actor >= State.actors.Count || !runtime.Has(name)) return;
            var before = runtime.Get(name);
            runtime.Set(name, value);
            // 動画の収録中・Auto Key中の操作はタイムラインへ記録する
            if (videoMode && video != null && (video.Recording || video.AutoKey))
                video.RecordEx(actor, name, before, value, runtime.Parameters.Any(x => x.name == name && x.type == "Float"));
            Edit("ex-" + actor + "-" + name, () =>
            {
                var list = State.actors[actor].exParams;
                list.RemoveAll(p => p.name == name);
                list.Add(new FloatOverride { name = name, value = value });
            });
            ExHistory.Insert(0, $"{DateTime.Now:HH:mm:ss} [{(char)('A' + actor)}] {name}: {before:0.###} → {value:0.###}  ({by ?? "一覧"})");
            if (ExHistory.Count > 100) ExHistory.RemoveAt(100);
            links[actor].settleUntil = EditorApplication.timeSinceStartup + 2;
            ExVersion++;
        }

        /// <summary>Button型: 押した分は、離してから少なくとも0.2秒後に戻す。</summary>
        public void ReleaseExParameter(int actor, string name, float value) =>
            releases.Add((EditorApplication.timeSinceStartup + 0.2, actor, name, value));

        /// <summary>Undoや読み込みの後に、記録された値を実行環境へ戻す。</summary>
        void PushExParameters()
        {
            foreach (var pair in links)
            {
                var runtime = RuntimeOf(pair.Key);
                if (runtime == null || pair.Key >= State.actors.Count) continue;
                var saved = State.actors[pair.Key].exParams;
                foreach (var p in runtime.Parameters)
                {
                    var o = saved.FirstOrDefault(x => x.name == p.name);
                    runtime.Set(p.name, o != null ? o.value : p.defaultValue);
                }
                pair.Value.settleUntil = EditorApplication.timeSinceStartup + 2;
            }
            ExVersion++;
        }

        void TickRuntime()
        {
            if (links.Count == 0) return;
            if (!EditorApplication.isPlaying) { DisconnectAll(); return; }
            var now = EditorApplication.timeSinceStartup;
            for (int i = releases.Count - 1; i >= 0; i--)
                if (now >= releases[i].time) { var r = releases[i]; releases.RemoveAt(i); SetExParameter(r.actor, r.name, r.value, "Button解放"); }
            if (now < nextRuntimePoll) return;
            nextRuntimePoll = now + 0.1;
            var changed = false;
            foreach (var pair in links)
            {
                var link = pair.Value;
                if (link.runtime.Live == null) continue;
                if (!link.restored && link.runtime.Ready)
                {
                    link.restored = true;
                    if (pair.Key < State.actors.Count)
                        foreach (var p in State.actors[pair.Key].exParams.ToList()) link.runtime.Set(p.name, p.value);
                    ExVersion++;
                }
                var signature = link.mirror.Signature();
                if (signature != link.signature || now < link.settleUntil) changed |= signature != link.signature;
                link.signature = signature;
            }
            if (!changed) return;
            session.MarkDirty();
            RequestRender();
        }
    }
}
