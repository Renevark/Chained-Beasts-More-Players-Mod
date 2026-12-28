using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CbDev
{
    // Per-frame driver: keeps the game muted, parks the window without activating it, and runs commands
    // dropped into BepInEx\cbdev as cmd-<id>.txt, answering in reply-<id>.txt (first line ok|err).
    public class DevDriver : MonoBehaviour
    {
        public DevDriver(IntPtr p) : base(p) { }

        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        const uint SWP_NOSIZE = 1, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
        const int SW_SHOWNOACTIVATE = 4;

        string _dir;
        float _nextPoll, _nextPlace;

        void Awake()
        {
            _dir = Path.Combine(BepInEx.Paths.BepInExRootPath, "cbdev");
            Directory.CreateDirectory(_dir);
            foreach (var f in Directory.GetFiles(_dir, "cmd-*.txt")) File.Delete(f);
        }

        void Update()
        {
            try
            {
                if (AudioListener.volume != 0f) AudioListener.volume = 0f;
                float now = Time.realtimeSinceStartup;
                if (now >= _nextPlace) { _nextPlace = now + (now < 90f ? 0.5f : 5f); PlaceWindow(); }
                if (now >= _nextPoll) { _nextPoll = now + 0.1f; Poll(); }
            }
            catch (Exception e) { Plugin.L.LogError("dev driver: " + e); }
        }

        static void PlaceWindow()
        {
            IntPtr h;
            using (var p = Process.GetCurrentProcess()) h = p.MainWindowHandle;
            if (h == IntPtr.Zero) return;
            if (IsIconic(h)) ShowWindow(h, SW_SHOWNOACTIVATE);
            if (Plugin.HasWindowRect)
                SetWindowPos(h, IntPtr.Zero, Plugin.WinX, Plugin.WinY, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }

        void Poll()
        {
            foreach (var f in Directory.GetFiles(_dir, "cmd-*.txt").OrderBy(x => x, StringComparer.Ordinal))
            {
                string id = Path.GetFileNameWithoutExtension(f).Substring(4);
                string line;
                try { line = File.ReadAllText(f).Trim(); File.Delete(f); }
                catch (IOException) { continue; }
                string reply;
                try { reply = "ok\n" + Run(line); }
                catch (TargetInvocationException e) { reply = "err\n" + e.InnerException; }
                catch (Exception e) { reply = "err\n" + e; }
                string tmp = Path.Combine(_dir, "reply-" + id + ".tmp");
                File.WriteAllText(tmp, reply);
                File.Move(tmp, Path.Combine(_dir, "reply-" + id + ".txt"), true);
            }
        }

        static string Run(string line)
        {
            int sp = line.IndexOf(' ');
            string verb = sp < 0 ? line : line.Substring(0, sp);
            string arg = sp < 0 ? "" : line.Substring(sp + 1).Trim();
            switch (verb)
            {
                case "ping": return "pong " + Time.frameCount;
                case "quit": Application.Quit(); return "quitting";
                case "shot": ScreenCapture.CaptureScreenshot(arg); return arg;
                case "timescale": Time.timeScale = float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture); return arg;
                case "scenes": return Scenes();
                case "tree": return Tree(arg);
                case "call": return Call(arg);
                case "invoke": return Invoke(arg);
                default: throw new ArgumentException("unknown verb " + verb);
            }
        }

        static string Scenes()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                sb.Append("scene ").Append(s.name).Append(s == SceneManager.GetActiveScene() ? " (active)" : "").AppendLine();
                foreach (var go in s.GetRootGameObjects()) sb.Append("  ").Append(go.name).Append(go.activeSelf ? "" : " (off)").AppendLine();
            }
            return sb.ToString();
        }

        // tree <path> [depth]   path as for GameObject.Find; depth defaults to 2
        static string Tree(string arg)
        {
            int depth = 2;
            int bar = arg.LastIndexOf('|');
            if (bar >= 0) { depth = int.Parse(arg.Substring(bar + 1)); arg = arg.Substring(0, bar).Trim(); }
            var go = GameObject.Find(arg);
            if (go == null) throw new ArgumentException("not found: " + arg);
            var sb = new StringBuilder();
            Walk(go.transform, 0, depth, sb);
            return sb.ToString();
        }

        static void Walk(Transform t, int level, int depth, StringBuilder sb)
        {
            sb.Append(' ', level * 2).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (off)").Append("  [");
            var comps = t.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] == null) continue;
                string n = comps[i].GetIl2CppType().Name;
                if (n == "Transform") continue;
                sb.Append(n).Append(' ');
            }
            sb.Append(']');
            var rt = t.TryCast<RectTransform>();
            if (rt != null) sb.Append(" pos=").Append(rt.anchoredPosition.ToString()).Append(" size=").Append(rt.sizeDelta.ToString());
            sb.AppendLine();
            if (level >= depth) return;
            for (int i = 0; i < t.childCount; i++) Walk(t.GetChild(i), level + 1, depth, sb);
        }

        // invoke <GameType> <member> [args...]   method or property on the first live (active first) object of that type
        static string Invoke(string arg)
        {
            var parts = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Type t = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies()) { t = asm.GetType(parts[0], false); if (t != null) break; }
            if (t == null) throw new ArgumentException("type not found: " + parts[0]);
            var all = Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.From(t));
            UnityEngine.Object pick = null;
            foreach (var o in all)
            {
                var c = o.TryCast<Component>();
                if (c != null && c.gameObject.scene.IsValid() && c.gameObject.activeInHierarchy) { pick = o; break; }
                if (pick == null && (c == null || c.gameObject.scene.IsValid())) pick = o;
            }
            if (pick == null) throw new ArgumentException("no live object of type " + parts[0] + " (" + all.Length + " loaded)");
            object target = typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase).GetMethod("Cast").MakeGenericMethod(t).Invoke(pick, null);
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            int argc = parts.Length - 2;
            if (argc == 0)
            {
                var prop = t.GetProperty(parts[1], F);
                if (prop != null) return prop.GetValue(target)?.ToString() ?? "null";
            }
            foreach (var m in t.GetMethods(F))
            {
                var ps = m.GetParameters();
                if (m.Name != parts[1] || ps.Length != argc) continue;
                var args = new object[argc];
                for (int i = 0; i < argc; i++)
                {
                    var pt = ps[i].ParameterType; string v = parts[i + 2];
                    args[i] = v == "null" ? null : pt.IsEnum ? Enum.Parse(pt, v) : Convert.ChangeType(v, pt, System.Globalization.CultureInfo.InvariantCulture);
                }
                return m.Invoke(target, args)?.ToString() ?? "void";
            }
            throw new ArgumentException("no member " + parts[1] + " with " + argc + " args on " + parts[0]);
        }

        // call <Namespace.Type.Method> [string arg]   static method of any loaded plugin assembly
        static string Call(string arg)
        {
            int sp = arg.IndexOf(' ');
            string target = sp < 0 ? arg : arg.Substring(0, sp);
            string param = sp < 0 ? null : arg.Substring(sp + 1);
            int dot = target.LastIndexOf('.');
            string typeName = target.Substring(0, dot), method = target.Substring(dot + 1);
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(typeName, false);
                if (t == null) continue;
                var m = t.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null) throw new ArgumentException("no static method " + method + " on " + typeName);
                object r = m.GetParameters().Length == 0 ? m.Invoke(null, null) : m.Invoke(null, new object[] { param });
                return r?.ToString() ?? "";
            }
            throw new ArgumentException("type not found: " + typeName);
        }
    }
}
