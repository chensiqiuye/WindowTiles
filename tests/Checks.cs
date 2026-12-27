using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

partial class Desk
{
    static void Check(bool pass, string name)
    {
        if (!pass) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }

    public static void CheckMatching()
    {
        var manager = new Win { App = "MuMuNxMain", Title = "Manager", Vm = 1 };
        var device = new Win { App = "MuMuNxDevice", Title = "Device", Vm = 1 };
        var open = new List<Win> { manager, device };
        Check(Find(new Slot { App = manager.App, Title = manager.Title }, open) == null,
              "exclude manager");
        Check(Find(new Slot { Vm = 1, Title = "Old title" }, open) == device,
              "match device by index");
        Check(Find(new Slot { Vm = 0, Title = "Device" }, open) == null,
              "absent instance remains empty");
        var item = new Slot { App = "editor", Title = "notes" };
        open.Add(new Win { App = "Editor", Title = "notes.txt" });
        Check(Find(item, open) == open.Last(), "unique keyword");
        open.Add(new Win { App = "editor", Title = "notes.md" });
        Check(Find(item, open) == null, "ambiguous keyword");
        var queue = new LaunchList();
        Check(!queue.Auto && queue.Items.Count == 0 && queue.WaitSeconds == 60, "empty queue");
        Check(Limit(-1, 0, 3) == 0 && Limit(8, 0, 3) == 3, "grid bounds");
    }
}

class Checks
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Contains("--samples"))
        {
            Desk.DemoWindows();
            return;
        }
        Desk.CheckMatching();
        Desk.TestClose();
    }
}
