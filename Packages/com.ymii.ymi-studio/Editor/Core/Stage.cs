using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ymi.PhotoStudio
{
    /// <summary>撮影専用のPreview Scene。生成した全リソースを所有し、破棄する。</summary>
    public sealed class Stage : IDisposable
    {
        static readonly List<Stage> Live = new List<Stage>();

        public Scene Scene { get; private set; }
        public bool Alive => Scene.IsValid();
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();

        static Stage()
        {
            AssemblyReloadEvents.beforeAssemblyReload += DisposeAll;
            EditorApplication.quitting += DisposeAll;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.ExitingEditMode) DisposeAll(); };
        }

        public Stage()
        {
            Scene = EditorSceneManager.NewPreviewScene();
            Live.Add(this);
        }

        public static int LiveCount => Live.Count;

        static void DisposeAll()
        {
            foreach (var s in Live.ToArray()) s.Dispose();
        }

        public T Own<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null)
            {
                if (!(obj is GameObject)) obj.hideFlags = HideFlags.HideAndDontSave;
                owned.Add(obj);
            }
            return obj;
        }

        public void Release(UnityEngine.Object obj)
        {
            if (obj == null) return;
            owned.Remove(obj);
            UnityEngine.Object.DestroyImmediate(obj);
        }

        public void Adopt(GameObject go)
        {
            SceneManager.MoveGameObjectToScene(go, Scene);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.HideAndDontSave;
        }

        public GameObject NewObject(string name, Transform parent = null)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(go, Scene);
            if (parent != null) go.transform.SetParent(parent, false);
            return go;
        }

        public void Dispose()
        {
            Live.Remove(this);
            if (Scene.IsValid())
            {
                foreach (var root in Scene.GetRootGameObjects()) UnityEngine.Object.DestroyImmediate(root);
                EditorSceneManager.ClosePreviewScene(Scene);
            }
            foreach (var o in owned)
                if (o != null)
                {
                    if (o is RenderTexture rt) rt.Release();
                    UnityEngine.Object.DestroyImmediate(o);
                }
            owned.Clear();
        }
    }
}
