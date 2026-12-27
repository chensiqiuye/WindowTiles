using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Controls;

partial class Desk
{
    // The marker belongs to this HWND. It survives /apply exiting, but not HWND destruction.
    // Never use a process name or a saved title alone to decide which windows to close.
    const string PlacementMark = "WindowTiles.Placed.6A948496.v1";
    const uint WM_CLOSE = 0x0010;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetProp(IntPtr hwnd, string key, IntPtr value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetProp(IntPtr hwnd, string key);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern IntPtr GetShellWindow();

    static readonly int HelperPid = Process.GetCurrentProcess().Id;

    static bool SameWindow(Win w)
    {
        if (w == null || w.Handle == IntPtr.Zero || IsManager(w.App) || w.Handle == GetShellWindow())
            return false;
        int pid;
        return GetWindowThreadProcessId(w.Handle, out pid) != 0 && pid == w.PID &&
               pid != HelperPid && IsWindowVisible(w.Handle);
    }

    static void RememberPlacements(Dictionary<Slot, Win> targets)
    {
        foreach (var pair in targets)
        {
            var w = pair.Value;
            if (SameWindow(w) && CloseEnough(pair.Key, w) &&
                SetProp(w.Handle, PlacementMark, new IntPtr(w.PID)))
            {
                pair.Key.Handle = w.Handle;
                pair.Key.PID = w.PID;
            }
        }
    }

    static bool Marked(Win w)
    {
        return SameWindow(w) && GetProp(w.Handle, PlacementMark) == new IntPtr(w.PID);
    }

    static List<Win> CloseTargets(IEnumerable<Slot> layout, List<Win> windows)
    {
        var selected = new List<Win>();
        var handles = new HashSet<IntPtr>();
        foreach (var s in layout.Where(item => item.On && !IsManager(item.App)))
        {
            var w = Find(s, windows);
            if (Marked(w) && handles.Add(w.Handle))
                selected.Add(w);
        }
        return selected;
    }

    static bool RequestClose(Win w)
    {
        // Send the same close request as the title-bar button. A save dialog can still veto it.
        return Marked(w) && IsWindowEnabled(w.Handle) &&
               PostMessage(w.Handle, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    void UpdateCloseButton(List<Win> windows)
    {
        if (quick || IsDisposed) return;
        var button = Get<Button>("closePlaced");
        var selected = CloseTargets(slots, windows);
        button.Content = "关闭已排列窗口 (" + selected.Count + ")";
        button.Opacity = selected.Count == 0 ? .65 : 1;
        button.ToolTip = selected.Count == 0
            ? "先执行一次排列。仅放在画布上的窗口不会被关闭。"
            : "关闭所有屏幕上已排列且仍在画布中的窗口\n" +
                string.Join("\n", selected.Select(w => "· " + w.Title));
    }

    void InitCloseButton()
    {
        Click("closePlaced", ClosePlaced);
        Get<Button>("closePlaced").MouseEnter += (o, e) =>
        {
            if (!busy && drag == null) UpdateCloseButton(Scan());
        };
        Activated += (o, e) =>
        {
            if (!quick && !busy && !first) UpdateCloseButton(Scan());
        };
    }

    async void ClosePlaced()
    {
        busy = true;
        var button = Get<Button>("closePlaced");
        button.IsEnabled = false;
        try
        {
            var selected = CloseTargets(slots, Scan());
            if (selected.Count == 0)
            {
                status.Text = "没有可关闭的已排列窗口。请先点击「一键排列」。";
                return;
            }
            var sent = selected.Where(RequestClose).ToList();
            status.Text = "已向 " + sent.Count + " 个窗口发送关闭请求…";
            for (int i = 0; i < 10 && sent.Any(Marked); i++)
                await System.Threading.Tasks.Task.Delay(140);
            if (IsDisposed) return;
            int pending = sent.Count(Marked);
            int skipped = selected.Count - sent.Count;
            status.Text = "已关闭或隐藏 " + (sent.Count - pending) + " 个窗口。"
                + (pending > 0 ? "仍有 " + pending + " 个窗口打开，请查看应用提示。" : "")
                + (skipped > 0 ? "另有 " + skipped + " 个窗口未发送请求，请检查弹窗或权限。" : "");
        }
        catch (Exception error) { status.Text = error.Message; }
        finally
        {
            busy = false;
            if (!IsDisposed)
            {
                button.IsEnabled = true;
                Run(RefreshList);
            }
        }
    }
}
