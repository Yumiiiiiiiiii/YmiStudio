using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ymi.PhotoStudio
{
    /// <summary>下部のプリセット一覧、サムネイル、ユーザープリセット、ギャラリー。</summary>
    public sealed partial class StudioWindow
    {
        const string ThumbVersion = "1";
        const int ThumbW = 144, ThumbH = 180;
        const string All = "すべて", Favorites = "★お気に入り", Recent = "最近", Mine = "マイプリセット";

        sealed class Item
        {
            public string key, name, category = "", tags = "", tooltip = "";
            public Action apply;
            public Action<ShotState> thumbnail;   // null ならテキストのみ
            public UserPreset user;
            public string file;                   // ギャラリーの画像
        }

        [Serializable] class Marks { public List<string> favorites = new List<string>(); public List<string> recent = new List<string>(); }

        ScrollView strip;
        VisualElement grid;
        DropdownField categoryField;
        TextField searchField;
        Marks marks;
        List<ShotState> candidates = new List<ShotState>();
        readonly Queue<(Item item, Image image)> thumbQueue = new Queue<(Item, Image)>();
        readonly Dictionary<string, Texture2D> thumbs = new Dictionary<string, Texture2D>();
        string selectedKey = "";

        static string MarksPath => Path.Combine(UserStore.Root, "marks.json");

        VisualElement BuildStrip()
        {
            var root = new VisualElement();
            root.AddToClassList("strip");
            var bar = new VisualElement();
            bar.AddToClassList("strip-bar");
            categoryField = new DropdownField("分類", new List<string> { All }, 0);
            categoryField.AddToClassList("category-field");
            categoryField.RegisterValueChangedCallback(_ => FillGrid());
            bar.Add(categoryField);
            searchField = new TextField("検索");
            searchField.AddToClassList("search-field");
            searchField.RegisterValueChangedCallback(_ => FillGrid());
            bar.Add(searchField);
            var help = new Label("右クリックでお気に入り・編集");
            help.AddToClassList("note");
            bar.Add(help);
            root.Add(bar);
            strip = new ScrollView();
            strip.AddToClassList("grow");
            grid = new VisualElement();
            grid.AddToClassList("grid");
            strip.Add(grid);
            root.Add(strip);
            return root;
        }

        Marks GetMarks()
        {
            if (marks != null) return marks;
            try { if (File.Exists(MarksPath)) marks = JsonUtility.FromJson<Marks>(File.ReadAllText(MarksPath)); }
            catch (Exception e) { Debug.LogWarning("[Ymi Photo Studio] " + e.Message); }
            return marks ?? (marks = new Marks());
        }

        void SaveMarks()
        {
            Directory.CreateDirectory(UserStore.Root);
            File.WriteAllText(MarksPath, JsonUtility.ToJson(GetMarks()));
        }

        PresetKind? KindOfTab()
        {
            switch (tab)
            {
                case "studio": return PresetKind.Set;
                case "pose": return PresetKind.Pose;
                case "expression": return PresetKind.Expression;
                case "hand": return PresetKind.Hand;
                case "camera": return PresetKind.Camera;
                case "lighting": return PresetKind.Lighting;
                case "background": return PresetKind.Background;
                case "props": return PresetKind.Props;
                case "effects": return PresetKind.Filter;
                default: return null;
            }
        }

        void Use(Item item)
        {
            selectedKey = item.key;
            var recent = GetMarks().recent;
            recent.Remove(item.key);
            recent.Insert(0, item.key);
            if (recent.Count > 40) recent.RemoveRange(40, recent.Count - 40);
            SaveMarks();
            item.apply();
            foreach (var card in grid.Children()) card.EnableInClassList("selected", (string)card.userData == item.key);
        }

        void Apply(string key, Action change)
        {
            Edit(key, change);
            RebuildDetail();
        }

        List<Item> Items()
        {
            var list = new List<Item>();
            switch (tab)
            {
                case "duo":
                    list.AddRange(DuoItems());
                    break;
                case "studio":
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        var c = candidates[i];
                        list.Add(new Item
                        {
                            key = "candidate:" + i + ":" + c.GetHashCode(), name = "おまかせ候補 " + (i + 1), category = "おまかせ",
                            apply = () => Apply("candidate", () => { session.State = c.Clone(); lastPreset = "auto"; }),
                            thumbnail = s => JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(c), s),
                        });
                    }
                    foreach (var p in ShotPresets.All)
                        list.Add(new Item
                        {
                            key = "set:" + p.id, name = p.name, category = p.tags.FirstOrDefault() ?? "", tags = string.Join(" ", p.tags),
                            tooltip = string.Join(" / ", p.tags),
                            apply = () => Apply("set:" + p.id, () => { p.Apply(State, actorIndex); lastPreset = p.id; }),
                            thumbnail = s => p.Apply(s),
                        });
                    break;
                case "pose":
                    foreach (var p in PoseLibrary.All)
                        list.Add(new Item
                        {
                            key = "pose:" + p.id, name = p.name, category = p.category, tags = string.Join(" ", p.tags),
                            tooltip = $"おすすめ表情: {ExpressionLibrary.Get(p.expression).name} / 構図: {Framing.Get(p.framing).name}",
                            apply = () => Apply("pose:" + p.id, () => ShotPresets.SetPose(Actor, p.id)),
                            thumbnail = s =>
                            {
                                ShotPresets.SetPose(s.actors[0], p.id);
                                s.actors[0].expressionId = p.expression;
                                Framing.ApplyPreset(s.camera, p.seatHeight >= 0 || p.framing == "full" ? "full" : p.framing);
                            },
                        });
                    break;
                case "expression":
                    foreach (var e in ExpressionLibrary.All)
                        list.Add(new Item
                        {
                            key = "expr:" + e.id, name = e.name, category = e.tags.FirstOrDefault() ?? "", tags = string.Join(" ", e.tags),
                            apply = () => Apply("expr:" + e.id, () => { Actor.expressionId = e.id; Actor.shapes.Clear(); }),
                            thumbnail = s => { s.actors[0].expressionId = e.id; Framing.ApplyPreset(s.camera, "face"); },
                        });
                    if (Rig != null)
                        foreach (var clip in FaceController.AvatarExpressions(Rig))
                        {
                            var path = AssetDatabase.GetAssetPath(clip);
                            list.Add(new Item
                            {
                                key = "clip:" + path, name = clip.name, category = "アバターの表情", tooltip = path,
                                apply = () => Apply("clip:" + path, () => { Actor.expressionId = "clip:" + path; Actor.shapes.Clear(); }),
                                thumbnail = s => { s.actors[0].expressionId = "clip:" + path; Framing.ApplyPreset(s.camera, "face"); },
                            });
                        }
                    break;
                case "hand":
                    foreach (var side in new[] { ("両手", true, true), ("左手", true, false), ("右手", false, true) })
                        foreach (var h in HandPresets.All)
                            list.Add(new Item
                            {
                                key = "hand:" + side.Item1 + h.id, name = $"{h.name}\n({side.Item1})", category = side.Item1,
                                apply = () => Apply("hand", () =>
                                {
                                    if (side.Item2) Actor.handLeft = h.id;
                                    if (side.Item3) Actor.handRight = h.id;
                                }),
                            });
                    break;
                case "camera":
                    foreach (var f in Framing.All)
                        list.Add(new Item
                        {
                            key = "cam:" + f.id, name = f.name, category = "構図",
                            apply = () => Apply("cam:" + f.id, () => Framing.ApplyPreset(State.camera, f.id)),
                            thumbnail = s => Framing.ApplyPreset(s.camera, f.id),
                        });
                    break;
                case "lighting":
                    foreach (var l in LightingLibrary.All)
                        list.Add(new Item
                        {
                            key = "light:" + l.id, name = l.name, category = l.tags.FirstOrDefault() ?? "", tags = string.Join(" ", l.tags),
                            apply = () => Apply("light:" + l.id, () => State.lighting = l.make()),
                            thumbnail = s => { s.lighting = l.make(); Framing.ApplyPreset(s.camera, "bust"); },
                        });
                    break;
                case "background":
                    foreach (var b in BackgroundLibrary.All)
                        list.Add(new Item
                        {
                            key = "bg:" + b.id, name = b.name, category = b.category, tags = string.Join(" ", b.tags),
                            apply = () => Apply("bg:" + b.id, () => ShotPresets.SetBackground(State, b.id)),
                            thumbnail = s => { ShotPresets.SetBackground(s, b.id); Framing.ApplyPreset(s.camera, "thigh"); },
                        });
                    break;
                case "props":
                    foreach (var p in PropLibrary.All)
                        list.Add(new Item
                        {
                            key = "prop:" + p.id, name = "＋ " + p.name, category = p.furniture ? "家具" : "小物",
                            apply = () => Apply("prop-add", () => AddProp(p)),
                        });
                    break;
                case "effects":
                    foreach (var f in FilterLibrary.All)
                        list.Add(new Item
                        {
                            key = "filter:" + f.id, name = f.name, category = "フィルター",
                            apply = () => Apply("filter:" + f.id, () => State.post = f.make()),
                            thumbnail = s => { s.post = f.make(); Framing.ApplyPreset(s.camera, "bust"); },
                        });
                    break;
                case "gallery":
                    foreach (var file in PhotoExport.History(export))
                        list.Add(new Item
                        {
                            key = "photo:" + file, name = Path.GetFileName(file), category = "写真", tooltip = file, file = file,
                            apply = () => RebuildDetail(),
                        });
                    break;
            }

            var kind = KindOfTab();
            if (kind != null)
                foreach (var u in UserStore.All().Where(u => u.kind == kind.Value))
                    list.Add(new Item
                    {
                        key = "user:" + u.path, name = (u.favorite ? "★ " : "") + u.name, category = Mine, tags = u.tags, user = u,
                        tooltip = string.IsNullOrEmpty(u.avatar) ? u.tags : $"{u.tags}\nアバター固有: {u.avatar}",
                        apply = () => Apply("user", () => { u.ApplyTo(State, actorIndex); lastPreset = u.name; }),
                        thumbnail = kind == PresetKind.Hand || kind == PresetKind.Props ? (Action<ShotState>)null : s => u.ApplyTo(s),
                    });
            return list;
        }

        void AddProp(PropDef def)
        {
            var attach = def.furniture || def.id == "cube" ? PropAttach.World
                : def.id == "glasses" ? (int)HumanBodyBones.Head : (int)HumanBodyBones.RightHand;
            var prop = new PropState { id = def.id, attach = attach };
            if (def.furniture) prop.position = new Vector3(0, 0, -0.25f);
            if (def.id == "glasses") prop.position = new Vector3(0, 0.034f, 0.085f);
            Actor.props.Add(prop);
        }

        void RebuildStrip()
        {
            if (grid == null) return;
            if (tab == "expression" || tab == "duo") EnsureRig();
            var categories = new List<string> { All, Favorites, Recent };
            categories.AddRange(Items().Select(i => i.category).Where(c => c.Length > 0).Distinct());
            if (KindOfTab() != null && !categories.Contains(Mine)) categories.Add(Mine);
            categoryField.choices = categories;
            if (!categories.Contains(categoryField.value)) categoryField.SetValueWithoutNotify(All);
            FillGrid();
        }

        void FillGrid()
        {
            var offset = strip.scrollOffset;
            grid.Clear();
            thumbQueue.Clear();
            var items = Items();
            var category = categoryField.value;
            var search = (searchField.value ?? "").Trim();
            var m = GetMarks();
            if (category == Favorites) items = items.Where(i => m.favorites.Contains(i.key) || (i.user?.favorite ?? false)).ToList();
            else if (category == Recent) items = m.recent.Select(k => items.FirstOrDefault(i => i.key == k)).Where(i => i != null).ToList();
            else if (category != All) items = items.Where(i => i.category == category).ToList();
            if (search.Length > 0)
                items = items.Where(i => (i.name + " " + i.tags + " " + i.category).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            foreach (var item in items)
            {
                var card = new VisualElement { tooltip = item.tooltip, userData = item.key };
                card.AddToClassList("card");
                card.EnableInClassList("selected", item.key == selectedKey);
                var image = new Image { scaleMode = ScaleMode.ScaleToFit };
                image.AddToClassList("thumb");
                card.Add(image);
                var label = new Label((m.favorites.Contains(item.key) ? "★ " : "") + item.name);
                label.AddToClassList("card-label");
                card.Add(label);
                if (item.thumbnail == null && item.file == null) card.AddToClassList("text-only");
                var captured = item;
                card.RegisterCallback<ClickEvent>(_ => Use(captured));
                card.AddManipulator(new ContextualMenuManipulator(e => BuildMenu(e, captured)));
                grid.Add(card);
                if (item.file != null) image.image = LoadPhoto(item.file);
                else if (item.thumbnail != null)
                {
                    var cached = CachedThumb(item);
                    if (cached != null) image.image = cached;
                    else if (avatars.Any(a => a != null)) thumbQueue.Enqueue((item, image));
                }
            }
            strip.schedule.Execute(() => strip.scrollOffset = offset);
        }

        void BuildMenu(ContextualMenuPopulateEvent e, Item item)
        {
            var m = GetMarks();
            if (item.file != null)
            {
                e.menu.AppendAction("フォルダで表示", _ => EditorUtility.RevealInFinder(item.file));
                e.menu.AppendAction("クリップボードにコピー", _ => SetStatus(PhotoExport.CopyToClipboard(item.file) ? "コピーしました。" : "コピーできませんでした。"));
                return;
            }
            e.menu.AppendAction(m.favorites.Contains(item.key) ? "お気に入りから外す" : "お気に入りに追加", _ =>
            {
                if (!m.favorites.Remove(item.key)) m.favorites.Add(item.key);
                SaveMarks();
                FillGrid();
            });
            if (item.thumbnail != null)
                e.menu.AppendAction("サムネイルを作り直す", _ => { DropThumb(item); FillGrid(); });
            var u = item.user;
            if (u == null) return;
            e.menu.AppendAction("複製", _ => { UserStore.Duplicate(u); RebuildStrip(); });
            e.menu.AppendAction("名前を右の入力欄の名前に変更", _ =>
            {
                if (string.IsNullOrWhiteSpace(presetName)) { SetStatus("右パネルの「名前」に新しい名前を入力してください。"); return; }
                DropThumb(item);
                UserStore.Rename(u, presetName.Trim());
                RebuildStrip();
            });
            e.menu.AppendAction("現在の設定で上書き", _ =>
            {
                if (!EditorUtility.DisplayDialog("上書き", $"「{u.name}」を現在の設定で上書きしますか?", "上書き", "キャンセル")) return;
                DropThumb(item);
                u.state = State.Clone();
                if (actorIndex > 0 && u.kind != PresetKind.Set && u.state.actors.Count > actorIndex) u.state.actors[0] = u.state.actors[actorIndex];
                UserStore.Write(u);
                RebuildStrip();
            });
            e.menu.AppendAction("書き出し...", _ =>
            {
                var path = EditorUtility.SaveFilePanel("プリセットを書き出し", "", u.name, "json");
                if (!string.IsNullOrEmpty(path)) File.Copy(u.path, path, true);
            });
            e.menu.AppendAction("削除", _ =>
            {
                if (!EditorUtility.DisplayDialog("削除", $"「{u.name}」を削除しますか? 元に戻せません。", "削除", "キャンセル")) return;
                DropThumb(item);
                UserStore.Delete(u);
                RebuildStrip();
            });
        }

        // ---------------- サムネイル ----------------

        string ThumbPath(Item item)
        {
            var avatar = avatars.FirstOrDefault(a => a != null);
            if (avatar == null) return null;
            // 名前をパスに使わない(記号を含む名前や同名オブジェクトに対応)
            var owner = Hash128.Compute(GlobalObjectId.GetGlobalObjectIdSlow(avatar).ToString()).ToString();
            var stamp = item.user != null && File.Exists(item.user.path) ? File.GetLastWriteTimeUtc(item.user.path).Ticks.ToString() : "";
            var name = Hash128.Compute(item.key + stamp + ThumbVersion).ToString();
            return Path.Combine(UserStore.ProjectRoot, "Library", "YmiPhotoStudio", "thumbs", owner, name + ".jpg");
        }

        Texture2D CachedThumb(Item item)
        {
            var path = ThumbPath(item);
            if (path == null) return null;
            if (thumbs.TryGetValue(path, out var t) && t != null) return t;
            if (item.key.StartsWith("candidate:") || !File.Exists(path)) return null;
            return thumbs[path] = LoadTexture(path);
        }

        static Texture2D LoadTexture(string path)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.LoadImage(File.ReadAllBytes(path));
            return t;
        }

        Texture2D LoadPhoto(string file)
        {
            if (thumbs.TryGetValue(file, out var t) && t != null) return t;
            if (file.EndsWith(".exr")) return null;
            var full = LoadTexture(file);
            var h = ThumbH;
            var w = Mathf.Max(1, Mathf.RoundToInt(h * full.width / (float)full.height));
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            Graphics.Blit(full, rt);
            RenderTexture.active = rt;
            var small = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            small.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            small.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            DestroyImmediate(full);
            return thumbs[file] = small;
        }

        void DropThumb(Item item)
        {
            var path = ThumbPath(item);
            if (path == null) return;
            if (thumbs.TryGetValue(path, out var t)) { if (t != null) DestroyImmediate(t); thumbs.Remove(path); }
            if (File.Exists(path)) File.Delete(path);
        }

        /// <summary>プレビューが落ち着いている間に、1フレーム1枚ずつ作る。</summary>
        void ProcessThumbnail()
        {
            if (thumbQueue.Count == 0 || dragButton >= 0 || !avatars.Any(a => a != null)) return;
            var (item, image) = thumbQueue.Dequeue();
            var path = ThumbPath(item);
            if (path == null) return;
            var original = session.State;
            var rendered = false;
            try
            {
                SyncSources();
                original = session.State;
                var state = original.Clone();
                if (item.user == null && !item.key.StartsWith("candidate:"))
                {
                    // 現在の調整に左右されない基準の状態から作る
                    state = new ShotState { actors = original.actors.Select(a => new ActorState { position = a.position, hiddenRenderers = a.hiddenRenderers, shownRenderers = a.shownRenderers }).ToList() };
                }
                item.thumbnail(state);
                session.State = state;
                session.MarkDirty();
                var tex = session.Capture(ThumbW, ThumbH);
                rendered = true;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToJPG(88));
                if (thumbs.TryGetValue(path, out var old) && old != null && old != tex) DestroyImmediate(old);
                thumbs[path] = tex;
                image.image = tex;
            }
            catch (Exception e) { Debug.LogException(e); thumbQueue.Clear(); }
            finally
            {
                session.State = original;
                session.MarkDirty();
                session.Reapply();       // 編集ビューにサムネイル用の姿勢を見せない
                // プレビューのハンドル位置を現在の姿勢へ戻す
                if (rendered && thumbQueue.Count == 0) RequestRender();
            }
        }

        void InvalidateThumbnails()
        {
            thumbQueue.Clear();
            candidates.Clear();
        }

        void DisposeThumbnails()
        {
            thumbQueue.Clear();
            foreach (var t in thumbs.Values) if (t != null) DestroyImmediate(t);
            thumbs.Clear();
        }
    }
}
