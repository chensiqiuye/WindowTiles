using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Forms = System.Windows.Forms;

// All close requests in this test are limited to windows created by the child test process.
partial class Desk
{
    public static void DemoWindows()
    {
        var normal = new Forms.Form { Text = "WindowTiles test A" };
        var removed = new Forms.Form { Text = "WindowTiles test B" };
        var veto = new Forms.Form { Text = "WindowTiles test C" };
        var untouched = new Forms.Form { Text = "WindowTiles test D" };
        bool cleanup = false;
        veto.FormClosing += (sender, e) => e.Cancel = !cleanup;
        normal.FormClosed += (sender, e) => new Forms.Form { Text = "WindowTiles test A" }.Show();
        untouched.FormClosed += (sender, e) => { cleanup = true; Forms.Application.ExitThread(); };
        var timer = new Forms.Timer { Interval = 15000 };
        timer.Tick += (sender, e) => untouched.Close();
        timer.Start();
        foreach (var window in new[] { normal, removed, veto, untouched })
        {
            window.ShowInTaskbar = false;
            window.Show();
        }
        Forms.Application.Run();
    }

    public static void TestClose()
    {
        using (var child = Process.Start(Assembly.GetExecutingAssembly().Location, "--samples"))
        {
            Func<List<Win>> sampleWindows = () => Scan().Where(w => w.PID == child.Id &&
                w.Title.StartsWith("WindowTiles test ")).OrderBy(w => w.Title).ToList();
            try
            {
                List<Win> windows = sampleWindows();
                for (int i = 0; i < 40 && windows.Count != 4; i++)
                {
                    Thread.Sleep(100);
                    windows = sampleWindows();
                }
                Check(windows.Count == 4, "isolated sample windows");
                var items = windows.Select(w => new Slot { App = w.App, Title = w.Title, On = true }).ToList();
                Check(CloseTargets(items, windows).Count == 0, "no close before placement");
                var targets = new Dictionary<Slot, Win>();
                for (int i = 0; i < 3; i++)
                {
                    Read(items[i], windows[i]);
                    targets.Add(items[i], windows[i]);
                }
                RememberPlacements(targets);
                items[1].On = false;
                items.Add(items[0].Copy());
                var selected = CloseTargets(items, windows);
                Check(selected.Count == 2 && selected.Contains(windows[0]) && selected.Contains(windows[2]),
                      "skip removed and unplaced windows and deduplicate");
                Check(selected.All(w => w.PID == child.Id && RequestClose(w)), "request normal close");
                Thread.Sleep(600);
                var remaining = sampleWindows();
                Check(remaining.Any(w => w.Title == windows[0].Title && !Marked(w)),
                      "same-title replacement stays open");
                var pending = CloseTargets(items, remaining);
                Check(pending.Count == 1 && pending[0].Handle == windows[2].Handle,
                      "application can veto close");
            }
            finally
            {
                var control = sampleWindows().FirstOrDefault(w => w.Title == "WindowTiles test D");
                if (control != null)
                    PostMessage(control.Handle, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                child.WaitForExit(2500);
            }
        }
    }
}
