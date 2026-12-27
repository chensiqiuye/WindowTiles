using System;
using System.Windows.Input;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.IO;
using System.Xml.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Management;

partial class Desk : Window
{
    delegate bool Callback(IntPtr h, IntPtr l);
    [DllImport("user32")]
    static extern bool EnumWindows(Callback cb, IntPtr p);
    [DllImport("user32")]
    static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")]
    static extern bool IsIconic(IntPtr h);
    [DllImport("user32")]
    static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")]
    static extern bool ShowWindowAsync(IntPtr h, int mode);
    [DllImport("user32")]
    static extern bool SetWindowPos(IntPtr h, IntPtr z, int x, int y, int w, int ht, uint flags);
    [DllImport("user32")]
    static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32")]
    static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")]
    static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32")]
    static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("dwmapi")]
    static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
    [DllImport("shcore")]
    static extern int SetProcessDpiAwareness(int mode);
    struct Rect
    {
        public int x, y, r, b;
    }
    static List<Win> Scan()
    {
        var list = new List<Win>();
        int self = Process.GetCurrentProcess().Id;
        EnumWindows(delegate(IntPtr h, IntPtr l) {
            int pid, c;
            GetWindowThreadProcessId(h, out pid);
            if (pid == self || !IsWindowVisible(h) || DwmGetWindowAttribute(h, 14, out c, 4) == 0 && c != 0)
                return true;
            var s = new StringBuilder(1024);
            if (GetWindowText(h, s, 1024) == 0)
                return true;
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    string a = p.ProcessName;
                    if (!IsManager(a) && a != "ShellExperienceHost" && a != "TextInputHost" &&
                        s.ToString() != "Program Manager")
                        list.Add(new Win { Title = s.ToString(), App = a, Handle = h, PID = pid });
                }
            }
            catch
            {
            }
            return true;
        }, IntPtr.Zero);
        list.RemoveAll(w => IsManager(w.App) || IsPlayer(w.App) && w.Title == "MuMuNxDevice");
        // MuMu uses one device process per instance. Never treat its manager as a game.
        if (list.Any(w => IsPlayer(w.App)))
            try
            {
                using (var q = new ManagementObjectSearcher(
                           "SELECT ProcessId,CommandLine FROM Win32_Process WHERE " +
                           "Name='MuMuNxDevice.exe'")) using (var records =
                                                                  q.Get()) foreach (ManagementObject record in
                                                                                        records)
                {
                    var m = Regex.Match((string)record["CommandLine"] ?? "", @"(?:^|\s)-v\s+""?(\d+)\b");
                    int id;
                    if (m.Success && int.TryParse(m.Groups[1].Value, out id))
                        foreach (var w in list.Where(t => t.PID == Convert.ToInt32(record["ProcessId"])))
                            w.Vm = id;
                }
            }
            catch (ManagementException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (COMException)
            {
            }
        return list;
    }

    static bool IsManager(string app)
    {
        return string.Equals(app, "MuMuNxMain", StringComparison.OrdinalIgnoreCase);
    }
    static bool IsPlayer(string app)
    {
        return string.Equals(app, "MuMuNxDevice", StringComparison.OrdinalIgnoreCase);
    }
    static void MinimizeManager()
    {
        foreach (var p in Process.GetProcessesByName("MuMuNxMain"))
            using (p)
            try
            {
                var h = p.MainWindowHandle;
                if (h != IntPtr.Zero && IsWindowVisible(h) && !IsIconic(h))
                    ShowWindowAsync(h, 7);
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.ComponentModel.Win32Exception)
            {
            }
    }
    static void UpgradeSlots(List<Slot> items)
    {
        items.RemoveAll(t => IsManager(t.App) && t.Vm < 0);
        foreach (var t in items)
            if (t.Vm >= 0 && IsManager(t.App))
                t.App = "MuMuNxDevice";
    }
    static Win Device(Slot s, List<Win> all)
    {
        var active = all.Where(w => IsPlayer(w.App) && w.Title != "MuMuNxDevice").ToList();
        var found = active.Where(w => w.Vm == s.Vm).ToList();
        if (found.Count == 1)
            return found[0];
        if (found.Count > 1)
            return null;
        var other = active.Where(w => w.Vm < 0 && w.Title == s.Title).ToList();
        return other.Count == 1 ? other[0] : null;
    }
    static string ToolId(string app, string title)
    {
        app = (app ?? "").ToLowerInvariant();
        title = (title ?? "").Trim();
        if (app == "maa" && Regex.IsMatch(title, @"^MAA(?:\b|$)", RegexOptions.IgnoreCase))
            return "MAA";
        if (app == "alas" && Regex.IsMatch(title, @"^alas(?:\b|$)", RegexOptions.IgnoreCase))
            return "Alas";
        if ((app == "pythonw" || app == "python" || app.StartsWith("bluearchiveautoscript")) &&
            Regex.IsMatch(title, @"^BlueArchiveAutoScript(?:\b|$)", RegexOptions.IgnoreCase))
            return "BlueArchiveAutoScript";
        return null;
    }
    static Win MainTool(string id, List<Win> all)
    {
        if (id == null)
            return null;
        return all.Where(w => ToolId(w.App, w.Title) == id)
            .OrderByDescending(w =>
                               {
                                   Rect r;
                                   return VisibleFrame(w.Handle, out r) ? (long)(r.r - r.x) * (r.b - r.y)
                                                                        : 0L;
                               })
            .FirstOrDefault();
    }
    static bool ForceSize(Win w)
    {
        return ToolId(w.App, w.Title) != null;
    }
    static async System.Threading.Tasks.Task PlaceTargets(Dictionary<Slot, Win> targets,
                                                          System.Threading.CancellationToken token)
    {
        bool hasDevices = targets.Values.Any(w => IsPlayer(w.App));
        if (hasDevices)
            MinimizeManager();
        bool special = targets.Values.Any(ForceSize);
        int[] waits = special ? new[] { 220, 350, 550, 850, 550 } : new[] { 300, 300, 300 };
        foreach (int ms in waits)
        {
            token.ThrowIfCancellationRequested();
            foreach (var pair in targets)
            {
                var w = pair.Value;
                int pid;
                GetWindowThreadProcessId(w.Handle, out pid);
                if (pid != w.PID || Fits(pair.Key, w))
                    continue;
                if (IsIconic(w.Handle) || IsZoomed(w.Handle))
                {
                    ShowWindowAsync(w.Handle, 9);
                    continue;
                }
                Arrange(pair.Key, w);
            }
            await System.Threading.Tasks.Task.Delay(ms, token);
            if (!special && targets.All(p => Fits(p.Key, p.Value)))
                break;
        }
        AlignEdges(targets);
        await System.Threading.Tasks.Task.Delay(200, token);
        RememberPlacements(targets);
        if (hasDevices)
            MinimizeManager();
    }
    static Win Find(Slot s, List<Win> all)
    {
        if (s.Vm >= 0)
            return Device(s, all);
        if (IsManager(s.App))
            return null;
        var a = all.Where(w => string.Equals(w.App, s.App, StringComparison.OrdinalIgnoreCase)).ToList();
        var exact = a.FirstOrDefault(w => s.Handle != IntPtr.Zero && w.Handle == s.Handle && w.PID == s.PID);
        if (exact != null)
            return exact;
        var tool = ToolId(s.App, s.Title);
        if (tool != null)
        {
            var unique = all.Where(w => ToolId(w.App, w.Title) == tool && w.Title == s.Title).ToList();
            return unique.Count == 1 ? unique[0] : MainTool(tool, all);
        }
        {
            var matches = a.Where(w => w.Title == s.Title).ToList();
            if (matches.Count > 1)
                return null;
            if (matches.Count == 1)
                return matches[0];
            a = a.Where(w => w.Title.IndexOf(s.Title, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }
        return a.Count == 1 ? a[0] : null;
    }
    static void Read(Slot s, Win w)
    {
        Rect r;
        if (!VisibleFrame(w.Handle, out r) || IsIconic(w.Handle))
            throw new Exception("请先还原窗口：" + w.Title);
        s.X = r.x;
        s.Y = r.y;
        s.W = r.r - r.x;
        s.H = r.b - r.y;
    }
    void Save()
    {
        foreach (var s in slots)
            s.GridMode = mode;

        foreach (var s in slots)
            if (s.On &&
                (string.IsNullOrWhiteSpace(s.Title) || s.W < 1 || s.H < 1 || s.W > 65535 || s.H > 65535 ||
                 !Screen.AllScreens.Any(sc => sc.Bounds.IntersectsWith(new Rectangle(s.X, s.Y, s.W, s.H)))))
                throw new Exception("请检查标题、宽高和坐标，窗口须与屏幕相交。");
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp = file + "." + Guid.NewGuid() + ".tmp";
        using (var f = File.Create(tmp)) new XmlSerializer(typeof(Layout)).Serialize(f, Snapshot());
        if (File.Exists(file))
            File.Replace(tmp, file, null);
        else
            File.Move(tmp, file);
        status.Text = "布局已保存，已启用 " + slots.Count(s => s.On) + " 个窗口。";
    }
    static void AlignEdges(Dictionary<Slot, Win> targets)
    {
        foreach (var pair in targets.OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X))
        {
            var s = pair.Key;
            var w = pair.Value;
            Rect actual;
            int pid;
            GetWindowThreadProcessId(w.Handle, out pid);
            if (pid != w.PID || !VisibleFrame(w.Handle, out actual))
                continue;
            int x = s.X, y = s.Y;
            foreach (var other in targets)
            {
                var t = other.Key;
                Rect f;
                if (t == s || !VisibleFrame(other.Value.Handle, out f))
                    continue;
                if (t.X + t.W == s.X && t.Y < s.Y + s.H && t.Y + t.H > s.Y && Math.Abs(f.r - s.X) <= 2)
                    x = Math.Max(x == s.X ? f.r : x, f.r);
                if (t.Y + t.H == s.Y && t.X < s.X + s.W && t.X + t.W > s.X && Math.Abs(f.b - s.Y) <= 2)
                    y = Math.Max(y == s.Y ? f.b : y, f.b);
            }
            if ((x != s.X || y != s.Y) && (x != actual.x || y != actual.y))
            {
                var adjusted = s.Copy();
                adjusted.W += s.X - x;
                adjusted.H += s.Y - y;
                adjusted.X = x;
                adjusted.Y = y;
                Arrange(adjusted, w);
            }
        }
    }
    static bool CloseEnough(Slot s, Win w)
    {
        Rect r;
        return VisibleFrame(w.Handle, out r) && Math.Abs(s.X - r.x) <= 2 && Math.Abs(s.Y - r.y) <= 2 &&
               Math.Abs(s.W - r.r + r.x) <= 2 && Math.Abs(s.H - r.b + r.y) <= 2;
    }
    static bool Fits(Slot s, Win w)
    {
        Rect r;
        return VisibleFrame(w.Handle, out r) && Math.Abs(s.X - r.x) == 0 && Math.Abs(s.Y - r.y) == 0 &&
               Math.Abs(s.W - r.r + r.x) == 0 && Math.Abs(s.H - r.b + r.y) == 0;
    }
    async void Apply(bool capture = false)
    {
        busy = true;
        try
        {
            if (!capture && !quick)
                Save();
            var a = slots.Where(s => s.On).ToList();
            if (a.Count == 0)
                throw new Exception("请先拖入窗口。");
            rows.IsEnabled = false;
            status.Text = "正在查找窗口…";
            var all = Scan();
            var errors = new List<string>();
            var targets = new Dictionary<Slot, Win>();
            var used = new HashSet<IntPtr>();
            foreach (var s in a)
            {
                var w = Find(s, all);
                if (w == null)
                {
                    errors.Add(s.Title + " 未找到");
                    continue;
                }
                if (!used.Add(w.Handle))
                {
                    errors.Add(s.Title + " 重复");
                    continue;
                }
                if (capture && IsIconic(w.Handle))
                {
                    errors.Add(s.Title + " 已最小化");
                    continue;
                }
                targets.Add(s, w);
                if (capture)
                    Read(s, w);
                else if (IsIconic(w.Handle) || IsZoomed(w.Handle))
                    ShowWindowAsync(w.Handle, 9);
            }
            if (capture)
                Bind(0);
            else if (targets.Count > 0)
            {
                await System.Threading.Tasks.Task.Delay(180);
                await PlaceTargets(targets, System.Threading.CancellationToken.None);
                UpdateCloseButton(all);
                foreach (var pair in targets)
                    if (!CloseEnough(pair.Key, pair.Value))
                    {
                        Rect v;
                        errors.Add((ToolId(pair.Value.App, pair.Value.Title) ?? pair.Key.Title) + " 未贴合" +
                                   (VisibleFrame(pair.Value.Handle, out v)
                                        ? "（实际 " + (v.r - v.x) + " × " + (v.b - v.y) + "）"
                                        : ""));
                    }
            }
            string msg = (capture ? "已读取 " : "已排列 ") + (a.Count - errors.Count) + " / " + a.Count +
                         " 个窗口。" + string.Join("，", errors);
            status.Text = msg;
            if (quick)
            {
                if (errors.Count > 0)
                    MessageBox.Show(msg, "窗口排列");
                Close();
            }
            else if (!capture && errors.Count == 0)
                WindowState = WindowState.Minimized;
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            busy = false;
            if (!IsDisposed)
                rows.IsEnabled = true;
        }
    }
    [STAThread]
    static void Main(string[] args)
    {
        try
        {
            SetProcessDpiAwareness(2);
            var app = new Application();
            var d = new Desk(args.Contains("/apply"));
            d.autoRun = args.Contains("/startup");
            if (d.quick)
            {
                d.WindowStartupLocation = WindowStartupLocation.Manual;
                d.Left = -50000;
                d.Top = -50000;
                d.ShowActivated = false;
                d.Opacity = 0;
                d.ShowInTaskbar = false;
            }
            app.Run(d);
        }
        catch (Exception e)
        {
            MessageBox.Show(e.ToString(), "窗口排列助手");
        }
    }
}
