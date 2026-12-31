using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Ymi.PhotoStudio
{
    public interface IAvatarRuntime : IDisposable
    {
        /// <summary>ビルド処理後・Animatorが動く前の状態。撮影用の複製はここから作る。</summary>
        GameObject Template { get; }
        /// <summary>エミュレーターがAnimatorを動かしている実体。</summary>
        GameObject Live { get; }
        Object Menu { get; }
        IReadOnlyList<ExParam> Parameters { get; }
        bool Ready { get; }
        bool Has(string name);
        float Get(string name);
        void Set(string name, float value);
    }

    /// <summary>
    /// Lyuma's Av3Emulator を使う実行環境(Play Mode専用)。型はリフレクションで参照する。
    /// プロジェクトに置いた複製だけをエミュレーターに接続し、シーンの既存アバターには触れない。
    /// </summary>
    public sealed class Av3Runtime : IAvatarRuntime
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public GameObject Template { get; private set; }
        public GameObject Live { get; private set; }
        public GameObject Source { get; private set; }
        public Object Menu { get; private set; }
        public IReadOnlyList<ExParam> Parameters { get; private set; }
        /// <summary>撮影側の複製と対応づけるための Template → Live。</summary>
        public readonly Dictionary<Transform, Transform> Map = new Dictionary<Transform, Transform>();

        Component runtime;
        static GameObject ownedEmulator;
        static int connected;
        static int serial;

        /// <summary>このツールがPlay中に作ったオブジェクトは DontSave のため自動では消えない。編集モードへ戻るときに必ず消す。</summary>
        [InitializeOnLoadMethod]
        static void SweepOnExit()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.EnteredEditMode) Sweep();
            };
        }

        public static void Sweep()
        {
            foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
                if (go != null && !EditorUtility.IsPersistent(go) && (go.hideFlags & HideFlags.DontSave) != 0
                    && (go.name == EmulatorName || go.name == HolderName || go.name.Contains(CopyTag)))
                    Object.DestroyImmediate(go);
            ownedEmulator = null;
            connected = 0;
        }

        const string EmulatorName = "YPS Av3 Emulator", HolderName = "YPS template holder", CopyTag = " (YPS EX ";

        static Type Find(string name) => AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name.StartsWith("lyuma") || a.GetName().Name.StartsWith("VRC"))
            .SelectMany(a => { try { return a.GetTypes(); } catch (ReflectionTypeLoadException e) { return e.Types.Where(t => t != null).ToArray(); } })
            .FirstOrDefault(t => t.Name == name);

        /// <summary>使えない理由。使えるなら null。</summary>
        public static string Unavailable()
        {
            var emulator = Find("LyumaAv3Emulator");
            if (emulator == null || Find("LyumaAv3Runtime") == null) return "Av3 Emulator (lyuma.av3emulator) が見つからないため、EXメニューは使えません。";
            if (emulator.GetMethod("ScanForAvatarsFromSet", Any) == null || emulator.GetField("scannedAvatars2", Any) == null)
                return "このバージョンの Av3 Emulator には対応していません。";
            if (!EditorApplication.isPlaying) return "EXメニューは Play Mode で使います。";
            return null;
        }

        public static Av3Runtime Connect(GameObject source, Vector3 position)
        {
            var error = Unavailable() ?? AvatarRig.Validate(source);
            if (error != null) throw new InvalidOperationException(error);
            var descriptorType = Find("VRCAvatarDescriptor");
            if (descriptorType == null || source.GetComponent(descriptorType) == null) throw new InvalidOperationException("VRCAvatarDescriptor がありません。");
            if (!EditorUtility.IsPersistent(source)) throw new InvalidOperationException("EXメニューには、Projectにある Prefab を指定してください(シーン上のアバターは加工済みのため使いません)。");

            var result = new Av3Runtime { Source = source };
            try
            {
                var emulator = Emulator(descriptorType);
                result.Live = Object.Instantiate(source, position, Quaternion.identity);
                // ビルド処理の生成アセットは名前で保存先が決まるため、複製ごとに違う名前にする(同じアバター2体でも混ざらない)
                result.Live.name = source.name + CopyTag + (++serial) + ")";
                result.Live.hideFlags = HideFlags.DontSave;
                result.Live.SetActive(true);
                // Modular Avatar などのビルド処理を、この複製にだけ適用する
                var callbacks = Find("VRCBuildPipelineCallbacks");
                var preprocess = callbacks?.GetMethod("OnPreprocessAvatar", Any, null, new[] { typeof(GameObject) }, null);
                if (preprocess != null && !(bool)preprocess.Invoke(null, new object[] { result.Live }))
                    throw new InvalidOperationException("アバターのビルド処理が失敗しました。Consoleを確認してください。");

                // Animatorやエミュレーターが手を加える前の状態を控える
                var holder = new GameObject(HolderName) { hideFlags = HideFlags.DontSave };
                holder.SetActive(false);
                result.Template = Object.Instantiate(result.Live, holder.transform);
                result.Template.name = source.name;
                var a = result.Template.GetComponentsInChildren<Transform>(true);
                var b = result.Live.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < a.Length && i < b.Length; i++) result.Map[a[i]] = b[i];

                var descriptor = result.Live.GetComponent(descriptorType);
                var so = new SerializedObject(descriptor);
                result.Menu = so.FindProperty("expressionsMenu")?.objectReferenceValue;
                result.Parameters = ExMenu.Parameters(so.FindProperty("expressionParameters")?.objectReferenceValue);

                var type = emulator.GetType();
                // この接続の間だけ設定を変える(ビルド処理は済み。影・鏡用の複製は撮影に不要)
                var changes = new[] { ("RunPreprocessAvatarHook", false), ("DisableShadowClone", true), ("DisableMirrorClone", true) };
                var previous = changes.Select(c => type.GetField(c.Item1, Any)?.GetValue(emulator)).ToArray();
                try
                {
                    foreach (var (field, value) in changes) type.GetField(field, Any)?.SetValue(emulator, value);
                    var set = Activator.CreateInstance(typeof(HashSet<>).MakeGenericType(descriptorType));
                    set.GetType().GetMethod("Add").Invoke(set, new object[] { descriptor });
                    type.GetMethod("ScanForAvatarsFromSet", Any).Invoke(emulator, new[] { set });
                    var enabled = type.GetField("enabledAvatars", Any).GetValue(emulator);
                    enabled.GetType().GetMethod("Add").Invoke(enabled, new object[] { descriptor });
                }
                finally
                {
                    for (int i = 0; i < changes.Length; i++)
                        if (previous[i] != null) type.GetField(changes[i].Item1, Any).SetValue(emulator, previous[i]);
                }

                result.runtime = result.Live.GetComponentInChildren(Find("LyumaAv3Runtime"), true);
                if (result.runtime == null) throw new InvalidOperationException("エミュレーターが複製に接続できませんでした。");
                connected++;
                return result;
            }
            catch
            {
                result.Destroy();
                if (connected <= 0 && ownedEmulator != null) { Object.DestroyImmediate(ownedEmulator); ownedEmulator = null; }
                throw;
            }
        }

        static Component Emulator(Type descriptorType)
        {
            var type = Find("LyumaAv3Emulator");
            // DontSaveのオブジェクトは FindObjectOfType に出ないので、自分で作ったものは控えを使う
            var existing = ownedEmulator != null ? ownedEmulator.GetComponent(type) : Object.FindObjectOfType(type) as Component;
            if (existing != null) return existing;
            var go = new GameObject(EmulatorName) { hideFlags = HideFlags.DontSave };
            go.SetActive(false);
            var emulator = go.AddComponent(type);
            type.GetField("SelectAvatarOnStartup", Any)?.SetValue(emulator, false);
            type.GetField("RunPreprocessAvatarHook", Any)?.SetValue(emulator, false);
            // シーンにある利用者のアバターは「接続済み」として登録し、走査の対象から外す
            var others = Resources.FindObjectsOfTypeAll(descriptorType).Cast<Component>().Where(c => c.gameObject.scene.IsValid()).ToList();
            foreach (var name in new[] { "scannedAvatars2", "enabledAvatars" })
            {
                var set = type.GetField(name, Any).GetValue(emulator);
                var add = set.GetType().GetMethod("Add");
                foreach (var c in others) add.Invoke(set, new object[] { c });
            }
            go.SetActive(true);
            ownedEmulator = go;
            return emulator;
        }

        public bool Ready => runtime != null && ((IList)Field("Floats").GetValue(runtime)).Count + ((IList)Field("Ints").GetValue(runtime)).Count + ((IList)Field("Bools").GetValue(runtime)).Count > 0;

        FieldInfo Field(string name) => runtime.GetType().GetField(name, Any);

        (object item, string list) Entry(string name)
        {
            if (runtime == null || string.IsNullOrEmpty(name)) return (null, null);
            foreach (var list in new[] { "Floats", "Ints", "Bools" })
                foreach (var item in (IList)Field(list).GetValue(runtime))
                    if ((string)item.GetType().GetField("name").GetValue(item) == name) return (item, list);
            return (null, null);
        }

        public bool Has(string name) => Entry(name).item != null;

        public float Get(string name)
        {
            var (item, list) = Entry(name);
            if (item == null) return 0;
            var value = item.GetType().GetField("value").GetValue(item);
            return list == "Bools" ? (bool)value ? 1 : 0 : Convert.ToSingle(value);
        }

        public void Set(string name, float value)
        {
            var (item, list) = Entry(name);
            if (item == null) return;
            var type = item.GetType();
            if (list == "Floats") type.GetProperty("exportedValue").SetValue(item, Mathf.Clamp(value, -1, 1));
            else if (list == "Ints") type.GetField("value").SetValue(item, Mathf.Clamp(Mathf.RoundToInt(value), 0, 255));
            else type.GetField("value").SetValue(item, value > 0.5f);
        }

        void Destroy()
        {
            if (Live != null) Object.DestroyImmediate(Live);
            if (Template != null) Object.DestroyImmediate(Template.transform.parent.gameObject);
            Live = Template = null;
            runtime = null;
            Map.Clear();
        }

        public void Dispose()
        {
            if (Live == null && Template == null) return;
            Destroy();
            if (--connected <= 0 && ownedEmulator != null) { Object.DestroyImmediate(ownedEmulator); ownedEmulator = null; connected = 0; }
        }
    }
}
