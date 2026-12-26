using System;
using System.Collections.Generic;
using System.Xml.Serialization;
using System.Windows.Controls;
using Rectangle = System.Drawing.Rectangle;
public class Entry
{
    public string FileName;
    public bool Enabled = true;
    public int Delay = 3;
    [XmlIgnore]
    public string Target, Args, Name, App;
    [XmlIgnore]
    public int Vm = -1, Pid;
    [XmlIgnore]
    public TextBlock State;
}
public class LaunchList
{
    public List<Entry> Items = new List<Entry>();
    public bool Auto;
    public int WaitSeconds = 60;
}
public class Slot
{
    public bool On { get; set; }
    public string Title { get; set; }
    public string App { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    public int Vm = -1;
    public int GridMode = -1;
    public Slot Copy()
    {
        return (Slot)MemberwiseClone();
    }
    [XmlIgnore]
    public IntPtr Handle;
    [XmlIgnore]
    public int PID;
}
class Win
{
    public string Title, App;
    public int PID, Vm = -1;
    public IntPtr Handle;
    public override string ToString()
    {
        return Title + "    ·    " + App + "  (" + PID + ")";
    }
}
public class Zone
{
    public string Device;
    public Rectangle Bounds;
}
public class Layout
{
    public List<Slot> Items;
    public List<Zone> Zones;
    public string Display;
    public int Grid;
}