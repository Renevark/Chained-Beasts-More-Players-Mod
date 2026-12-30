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
            _dir = Path.Combine(BepInEx.Paths.BepInExRootPath, "cbdev" + Environment.GetEnvironmentVariable("CB_DEV_ID"));
            Directory.CreateDirectory(_dir);
            foreach (var f in Directory.GetFiles(_dir, "cmd-*.txt")) File.Delete(f);
        }

        string _scenes;

        void StampScenes()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < SceneManager.sceneCount; i++) sb.Append(SceneManager.GetSceneAt(i).name).Append(SceneManager.GetSceneAt(i).isLoaded ? " " : "(loading) ");
            var now = sb.ToString();
            if (now == _scenes) return;
            _scenes = now;
            Plugin.L.LogInfo("scenes: " + now + "frame " + Time.frameCount);
        }

        void Update()
        {
            try
            {
                if (AudioListener.volume != 0f) AudioListener.volume = 0f;
                if (UnityEngine.CrashReportHandler.CrashReportHandler.enableCaptureExceptions)
                {
                    UnityEngine.CrashReportHandler.CrashReportHandler.enableCaptureExceptions = false;
                    Plugin.L.LogWarning("crash report capture was on again; turned off");
                }
                if (Plugin.Stamp) StampScenes();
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
                case "guards": return Plugin.Guards();
                case "quit": Application.Quit(); return "quitting";
                case "shot": ScreenCapture.CaptureScreenshot(arg); return arg;
                case "timescale":
                    if (string.IsNullOrWhiteSpace(arg)) return Time.timeScale.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                    Time.timeScale = float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture); return arg;
                case "scenes": return Scenes();
                case "tree": return Tree(arg);
                case "call": return Call(arg);
                case "invoke": return Invoke(arg);
                case "find": return Find(arg);
                case "dump": return Dump(arg);
                case "rects": return Rects(arg);
                case "pos": return Pos(arg);
                case "set": return Set(arg);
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

        // tree <path>|@<GameType>[#index] [|depth]   depth defaults to 2
        static string Tree(string arg)
        {
            int depth = 2;
            int bar = arg.LastIndexOf('|');
            if (bar >= 0) { depth = int.Parse(arg.Substring(bar + 1)); arg = arg.Substring(0, bar).Trim(); }
            var sb = new StringBuilder();
            Walk(Resolve(arg), 0, depth, sb);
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

        // invoke <GameType> <member> [args...]   method or property on the first live (active first) object of that type, or a static
        static string Invoke(string arg)
        {
            var parts = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Type t = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies()) { t = asm.GetType(parts[0], false); if (t != null) break; }
            if (t == null) throw new ArgumentException("type not found: " + parts[0]);
            object target = null;
            if (typeof(UnityEngine.Object).IsAssignableFrom(t))
            {
                var all = Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.From(t));
                UnityEngine.Object pick = null;
                foreach (var o in all)
                {
                    var c = o.TryCast<Component>();
                    if (c != null && c.gameObject.scene.IsValid() && c.gameObject.activeInHierarchy) { pick = o; break; }
                    if (pick == null && (c == null || c.gameObject.scene.IsValid())) pick = o;
                }
                if (pick == null) throw new ArgumentException("no live object of type " + parts[0] + " (" + all.Length + " loaded)");
                target = typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase).GetMethod("Cast").MakeGenericMethod(t).Invoke(pick, null);
            }
            else
            {
                // plain class: statics, plus instance members through its Current/Instance singleton when it has one
                var single = t.GetProperty("Current", BindingFlags.Static | BindingFlags.Public) ?? t.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public);
                if (single != null) target = single.GetValue(null);
            }
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            int argc = parts.Length - 2;
            if (argc == 0)
            {
                var prop = t.GetProperty(parts[1], F);
                if (prop != null) return prop.GetValue(prop.GetMethod.IsStatic ? null : target)?.ToString() ?? "null";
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
                return m.Invoke(m.IsStatic ? null : target, args)?.ToString() ?? "void";
            }
            throw new ArgumentException("no member " + parts[1] + " with " + argc + " args on " + parts[0]);
        }

        static Type GameType(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies()) { var t = asm.GetType(name, false); if (t != null) return t; }
            throw new ArgumentException("type not found: " + name);
        }

        static string PathOf(Transform t)
        {
            string p = t.name;
            for (var u = t.parent; u != null; u = u.parent) p = u.name + "/" + p;
            return p;
        }

        // find <GameType>   every loaded object of the type; the index is what dump and rects take after '#'
        static string Find(string arg)
        {
            var all = Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.From(GameType(arg)));
            var sb = new StringBuilder();
            for (int i = 0; i < all.Length; i++)
            {
                var c = all[i].TryCast<Component>();
                sb.Append('#').Append(i).Append(' ');
                if (c == null) sb.Append("object ").Append(all[i].name);
                else sb.Append(c.gameObject.scene.IsValid() ? c.gameObject.scene.name : "asset").Append(c.gameObject.activeInHierarchy ? " on  " : " off ").Append(PathOf(c.transform));
                sb.AppendLine();
            }
            return sb.Length == 0 ? "none loaded" : sb.ToString();
        }

        static UnityEngine.Object Pick(Type t, int index)
        {
            var all = Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.From(t));
            if (index >= 0) return all[index];
            UnityEngine.Object pick = null;
            foreach (var o in all)
            {
                var c = o.TryCast<Component>();
                if (c != null && c.gameObject.scene.IsValid() && c.gameObject.activeInHierarchy) return o;
                if (pick == null) pick = o;
            }
            return pick;
        }

        static void SplitRef(string token, out string name, out int index)
        {
            int h = token.IndexOf('#');
            index = h < 0 ? -1 : int.Parse(token.Substring(h + 1));
            name = h < 0 ? token : token.Substring(0, h);
        }

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // dump <GameType>[#index] [member[.member[n]...]] [|depth]   fields of a live object, or statics when the type is not a Unity object
        static string Dump(string arg)
        {
            int depth = 1;
            int bar = arg.LastIndexOf('|');
            if (bar >= 0) { depth = int.Parse(arg.Substring(bar + 1)); arg = arg.Substring(0, bar).Trim(); }
            var parts = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            SplitRef(parts[0], out string tn, out int index);
            Type t = GameType(tn);
            object cur = null;
            if (typeof(UnityEngine.Object).IsAssignableFrom(t))
            {
                var o = Pick(t, index);
                if (o == null) throw new ArgumentException("no object of type " + tn);
                cur = typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase).GetMethod("Cast").MakeGenericMethod(t).Invoke(o, null);
            }
            var sb = new StringBuilder();
            if (parts.Length > 1)
                foreach (var seg in parts[1].Split('.'))
                {
                    int br = seg.IndexOf('[');
                    string name = br < 0 ? seg : seg.Substring(0, br);
                    if (name.Length > 0)
                    {
                        var owner = cur != null ? cur.GetType() : t;
                        var prop = owner.GetProperty(name, Any);
                        var field = prop == null ? owner.GetField(name, Any) : null;
                        if (prop == null && field == null) throw new ArgumentException("no member " + name + " on " + owner.Name);
                        cur = prop != null ? prop.GetValue(cur) : field.GetValue(cur);
                    }
                    if (br >= 0) cur = Element(cur, int.Parse(seg.Substring(br + 1).TrimEnd(']')));
                    if (cur == null) return "null at " + seg;
                }
            if (cur == null) Members(null, t, depth, 0, sb); else Describe(cur, depth, 0, sb);
            return sb.ToString();
        }

        // set <GameType>[#index] <member.path> <value>   number, bool, string, enum or x,y,z
        static string Set(string arg)
        {
            var parts = arg.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) throw new ArgumentException("set <Type>[#i] <member.path> <value>");
            SplitRef(parts[0], out string tn, out int index);
            Type t = GameType(tn);
            object cur = null;
            if (typeof(UnityEngine.Object).IsAssignableFrom(t))
            {
                var o = Pick(t, index);
                if (o == null) throw new ArgumentException("no object of type " + tn);
                cur = typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase).GetMethod("Cast").MakeGenericMethod(t).Invoke(o, null);
            }
            var segs = parts[1].Split('.');
            for (int i = 0; i < segs.Length; i++)
            {
                string seg = segs[i];
                int br = seg.IndexOf('[');
                string name = br < 0 ? seg : seg.Substring(0, br);
                var owner = cur != null ? cur.GetType() : t;
                var prop = owner.GetProperty(name, Any);
                var field = prop == null ? owner.GetField(name, Any) : null;
                if (prop == null && field == null) throw new ArgumentException("no member " + name + " on " + owner.Name);
                if (i == segs.Length - 1 && br < 0)
                {
                    object v = Parse(parts[2], prop != null ? prop.PropertyType : field.FieldType);
                    if (prop != null) prop.SetValue(cur, v); else field.SetValue(cur, v);
                    return name + " = " + Short(prop != null ? prop.GetValue(cur) : field.GetValue(cur));
                }
                cur = prop != null ? prop.GetValue(cur) : field.GetValue(cur);
                if (br >= 0) cur = Element(cur, int.Parse(seg.Substring(br + 1).TrimEnd(']')));
                if (cur == null) return "null at " + seg;
            }
            return "nothing set";
        }

        static object Parse(string text, Type type)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (type == typeof(Vector3) || type == typeof(Vector2))
            {
                var n = text.Split(',');
                float x = float.Parse(n[0], ci), y = float.Parse(n[1], ci), z = n.Length > 2 ? float.Parse(n[2], ci) : 0f;
                return type == typeof(Vector3) ? new Vector3(x, y, z) : (object)new Vector2(x, y);
            }
            if (type.IsEnum) return Enum.Parse(type, text, true);
            return Convert.ChangeType(text, type, ci);
        }

        static int Count(object o)
        {
            var p = o.GetType().GetProperty("Length") ?? o.GetType().GetProperty("Count");
            return p == null || o.GetType().GetProperty("Item") == null ? -1 : Convert.ToInt32(p.GetValue(o));
        }

        static object Element(object o, int i) => o.GetType().GetProperty("Item").GetValue(o, new object[] { i });

        static bool Leaf(object o) => o == null || o is string || o.GetType().IsPrimitive || o.GetType().IsEnum || o is UnityEngine.Object
            || (o.GetType().IsValueType && o.GetType().Namespace != null && o.GetType().Namespace.StartsWith("UnityEngine"));

        static string Short(object o)
        {
            if (o == null) return "null";
            if (o is UnityEngine.Object u) return u == null ? "null" : o.GetType().Name + "(" + u.name + ")";
            if (o is float f) return f.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            if (Leaf(o)) return o.ToString();
            int n = Count(o);
            return n >= 0 ? "[" + n + "]" : o.GetType().Name;
        }

        static void Describe(object o, int depth, int level, StringBuilder sb)
        {
            if (Leaf(o) && !(level == 0 && o is UnityEngine.Object)) { sb.Append(Short(o)).AppendLine(); return; }
            int n = Count(o);
            if (n >= 0)
            {
                sb.Append('[').Append(n).Append(']');
                int show = Math.Min(n, 40);
                bool flat = true;
                var items = new object[show];
                for (int i = 0; i < show; i++) { items[i] = Element(o, i); flat &= Leaf(items[i]); }
                if (flat) { for (int i = 0; i < show; i++) sb.Append(' ').Append(Short(items[i])); sb.AppendLine(); return; }
                sb.AppendLine();
                if (depth <= 0) return;
                for (int i = 0; i < show; i++) { sb.Append(' ', level * 2 + 2).Append('[').Append(i).Append("] "); Describe(items[i], depth - 1, level + 1, sb); }
                return;
            }
            sb.Append(o.GetType().Name);
            if (o is UnityEngine.Object u) sb.Append('(').Append(u.name).Append(')');
            sb.AppendLine();
            if (depth > 0 || level == 0) Members(o, o.GetType(), depth, level, sb);
        }

        static void Members(object o, Type t, int depth, int level, StringBuilder sb)
        {
            var flags = (o == null ? BindingFlags.Static : BindingFlags.Instance) | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (var ty = t; ty != null && ty.Assembly.GetName().Name == "Assembly-CSharp"; ty = ty.BaseType)
            {
                foreach (var f in ty.GetFields(flags))
                {
                    if (f.Name.StartsWith("NativeFieldInfoPtr") || f.Name.StartsWith("NativeMethodInfoPtr") || f.Name.StartsWith("NativeClassPtr")) continue;
                    sb.Append(' ', level * 2 + 2).Append(f.Name).Append(" = ");
                    try { Describe(f.GetValue(o), depth - 1, level + 1, sb); } catch (Exception e) { sb.Append("<").Append((e.InnerException ?? e).GetType().Name).AppendLine(">"); }
                }
                foreach (var p in ty.GetProperties(flags))
                {
                    if (!p.CanRead || p.GetIndexParameters().Length > 0) continue;
                    sb.Append(' ', level * 2 + 2).Append(p.Name).Append(" = ");
                    try { Describe(p.GetValue(o), depth - 1, level + 1, sb); } catch (Exception e) { sb.Append("<").Append((e.InnerException ?? e).GetType().Name).AppendLine(">"); }
                }
            }
        }

        // <path> as for GameObject.Find, or @<GameType>[#index] for the object holding that component
        static Transform Resolve(string arg)
        {
            Transform root;
            if (arg.StartsWith("@"))
            {
                SplitRef(arg.Substring(1), out string tn, out int index);
                var o = Pick(GameType(tn), index);
                root = o == null ? null : o.Cast<Component>().transform;
            }
            else { var go = GameObject.Find(arg); root = go == null ? null : go.transform; }
            if (root == null) throw new ArgumentException("not found: " + arg);
            return root;
        }

        // rects <path>|@<GameType>[#index] [|depth]   screen rectangle of every RectTransform below, as a percentage of the screen
        // pos <path>|@<GameType>[#index] [|depth]   world position, rotation and scale of each transform
        static string Pos(string arg)
        {
            int depth = 1;
            int bar = arg.LastIndexOf('|');
            if (bar >= 0) { depth = int.Parse(arg.Substring(bar + 1)); arg = arg.Substring(0, bar).Trim(); }
            var sb = new StringBuilder();
            PosWalk(Resolve(arg), 0, depth, sb);
            return sb.ToString();
        }

        static void PosWalk(Transform t, int level, int depth, StringBuilder sb)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            Vector3 p = t.position, r = t.eulerAngles, s = t.lossyScale;
            sb.Append(' ', level * 2).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (off)")
              .Append(string.Format(ci, "  p({0:0.##},{1:0.##},{2:0.##}) r({3:0.#},{4:0.#},{5:0.#}) s({6:0.##},{7:0.##},{8:0.##})",
                  p.x, p.y, p.z, r.x, r.y, r.z, s.x, s.y, s.z)).AppendLine();
            if (level >= depth) return;
            for (int i = 0; i < t.childCount; i++) PosWalk(t.GetChild(i), level + 1, depth, sb);
        }

        static string Rects(string arg)
        {
            int depth = 2;
            int bar = arg.LastIndexOf('|');
            if (bar >= 0) { depth = int.Parse(arg.Substring(bar + 1)); arg = arg.Substring(0, bar).Trim(); }
            Transform root = Resolve(arg);
            var sb = new StringBuilder();
            sb.Append("screen ").Append(Screen.width).Append('x').Append(Screen.height).Append("  root ").AppendLine(PathOf(root));
            RectWalk(root, 0, depth, sb);
            return sb.ToString();
        }

        static void RectWalk(Transform t, int level, int depth, StringBuilder sb)
        {
            sb.Append(' ', level * 2).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (off)");
            var rt = t.TryCast<RectTransform>();
            if (rt != null)
            {
                var canvas = t.GetComponentInParent<Canvas>(true);
                Camera cam = canvas == null || canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.rootCanvas.worldCamera;
                var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
                rt.GetWorldCorners(corners);
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                for (int i = 0; i < 4; i++)
                {
                    Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, corners[i]);
                    x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y);
                }
                var c = System.Globalization.CultureInfo.InvariantCulture;
                sb.Append("  x ").Append((100 * x0 / Screen.width).ToString("0.#", c)).Append("..").Append((100 * x1 / Screen.width).ToString("0.#", c))
                  .Append("%  y ").Append((100 * y0 / Screen.height).ToString("0.#", c)).Append("..").Append((100 * y1 / Screen.height).ToString("0.#", c))
                  .Append("%  rect ").Append(rt.rect.width.ToString("0", c)).Append('x').Append(rt.rect.height.ToString("0", c));
                var lg = t.GetComponent<UnityEngine.UI.LayoutGroup>();
                if (lg != null) sb.Append("  ").Append(lg.GetIl2CppType().Name);
            }
            sb.AppendLine();
            if (level >= depth) return;
            for (int i = 0; i < t.childCount; i++) RectWalk(t.GetChild(i), level + 1, depth, sb);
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
