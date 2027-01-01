using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio.Mcp
{
    public static partial class McpTools
    {
        static MotionDef MotionOf(Args a) =>
            MotionLibrary.All.FirstOrDefault(m => m.id == a.Str("id")) ?? throw new ToolError("not_found", "そのモーションはありません。motion_list を確認してください。");

        static List<Tool> MotionTools() => new List<Tool>
        {
            T("motion_list", Access.Read, "内蔵モーションの一覧。performed=true は、予備動作・時間差・指先まで作り込んだ演技。", a => ToolResult.Of(new
            {
                items = MotionLibrary.All.Select(m => new { m.id, m.name, m.category, seconds = m.length, m.expression, performed = m.perform != null }),
            })),
            T("motion_apply", Access.Capture, "内蔵モーションを動画に配置する(そのアバターの今の区間を置き換える。studio_undo video=true で戻せる)。関節を1つずつ指定せず、まずこれを使う。", a =>
            {
                var m = MotionOf(a);
                var v = Video();
                var p = v.Project.Clone();
                var actor = a.Int("actor");
                if (actor >= p.baseState.actors.Count) throw new ToolError("avatar_not_found", "そのアバターは動画にいません。");
                var speed = a.Num("speed", 1);
                var frames = Mathf.Max(2, p.Frame(a.Has("seconds") ? a.Num("seconds") : m.length / speed));
                p.frames = frames;
                foreach (var c in p.clips) c.length = frames;
                p.clips.RemoveAll(c => c.actor == actor);
                p.clips.Add(new Clip { actor = actor, kind = "motion", id = m.id, start = 0, length = frames, blend = 0, speed = speed, mirror = a.Flag("mirror"), loop = a.Flag("loop") });
                Curves.Set(p.Get("actor" + actor, "expression").keys, 0, null, m.expression, Interp.Constant);
                v.Replace(p);
                return Ok($"{m.name} を配置しました({frames / (double)p.Fps:0.0}秒)。video_frame の sheet で確認してください。");
            }, S("id", "motion_list の id", true), Actor, N("speed", "速さ", 0.25, 3), N("seconds", "動画の長さ(秒)", 0.1, 600), B("mirror", "左右反転"), B("loop", "繰り返す")).Destructive(),
            T("motion_sequence", Access.Capture, "モーションを順に並べた動画を作る(そのアバターの今の区間を置き換える)。items は \"id\" または \"id:秒\"。performed=true のモーションは立ち姿で始まり立ち姿で終わるので、続けて並べられる。", a =>
            {
                var v = Video();
                var p = v.Project.Clone();
                var actor = a.Int("actor");
                if (actor >= p.baseState.actors.Count) throw new ToolError("avatar_not_found", "そのアバターは動画にいません。");
                var blend = p.Frame(a.Num("blend", 0.25f));
                var clips = new List<Clip>();
                var start = 0;
                var expressions = p.Get("actor" + actor, "expression").keys;
                expressions.Clear();
                foreach (var item in ((JArray)a.json["items"]).Select(x => (string)x))
                {
                    var parts = item.Split(':');
                    var m = MotionLibrary.All.FirstOrDefault(x => x.id == parts[0]) ?? throw new ToolError("not_found", "そのモーションはありません: " + parts[0]);
                    var seconds = m.length;
                    if (parts.Length > 1 && (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) || seconds < 0.5f || seconds > 60))
                        throw new ToolError("invalid_argument", "秒は 0.5〜60 です: " + item);
                    var length = Mathf.Max(2, p.Frame(seconds));
                    clips.Add(new Clip { actor = actor, kind = "motion", id = m.id, start = start, length = length, blend = clips.Count == 0 ? 0 : blend });
                    Curves.Set(expressions, start, null, m.expression, Interp.Constant);
                    start += length;
                }
                // 失敗するときはタイムラインを変える前に止める
                if (a.Has("camera") && Content.Moves.All(x => x.id != a.Str("camera"))) throw new ToolError("not_found", "そのカメラワークはありません。");
                p.frames = Mathf.Max(2, start);
                foreach (var c in p.clips) c.length = p.frames;
                p.clips.RemoveAll(c => c.actor == actor);
                p.clips.AddRange(clips);
                v.Replace(p);
                if (a.Has("camera"))
                {
                    v.AddCameraMove(a.Str("camera"), p.frames / (float)p.Fps);
                }
                return Ok($"{clips.Count}個を並べました({p.frames / (double)p.Fps:0.0}秒)。video_frame の sheet で確認してください。");
            }, Strings("items", "順に並べるモーション(\"id\" または \"id:秒\")", true), Actor, N("blend", "つなぎの秒数", 0, 2),
                S("camera", "全体にかけるカメラワーク(gentle_push=そっと寄る, zoom_in, zoom_out など)")).Destructive(),
            T("motion_analyze", Access.Capture, "モーションを120Hzで調べる: 手首と頭の軌跡、角速度・角加速度、全身が同時に止まる回数、足の滑りと床への埋まり、骨の長さの変化、始めと終わりの差。数値は異常探しの目安で、良し悪しは映像で判断する。", a =>
            {
                var m = MotionOf(a);
                var rig = RigOf(a);
                var actor = JsonUtility.FromJson<ActorState>(JsonUtility.ToJson(ActorOf(a)));
                actor.mirror = a.Flag("mirror");
                var report = MotionAnalysis.Run(rig, actor, m);
                Window.ApiRefresh();
                return ToolResult.Of(report);
            }, S("id", "motion_list の id", true), Actor, B("mirror", "左右反転")),
        };
    }
}
