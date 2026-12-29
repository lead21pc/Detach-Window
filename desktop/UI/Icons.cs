using Avalonia.Controls;
using Avalonia.Media;

namespace FoldCall.UI;

/// <summary>Line icons on a 24 by 24 grid.</summary>
public static class Icons
{
    public static readonly Geometry Bind = Geometry.Parse("M10,14 A4,4 0 0 0 16,14.4 L19,11.4 A4,4 0 0 0 13.3,5.7 L11.8,7.2 M14,10 A4,4 0 0 0 8,9.6 L5,12.6 A4,4 0 0 0 10.7,18.3 L12.2,16.8");
    public static readonly Geometry Detach = Geometry.Parse("M13,5 H19 V11 M19,5 L11,13 M11,6 H5 V19 H18 V13");
    public static readonly Geometry Settings = Geometry.Parse("M5,8 H12 M16,8 H19 M14,6 A2,2 0 1 0 14.01,6 M5,16 H8 M12,16 H19 M10,14 A2,2 0 1 0 10.01,14");
    public static readonly Geometry Add = Geometry.Parse("M12,6 V18 M6,12 H18");
    public static readonly Geometry Record = Geometry.Parse("M12,6 A6,6 0 1 0 12.01,6 Z M12,9.5 A2.5,2.5 0 1 0 12.01,9.5 Z");
    public static readonly Geometry Play = Geometry.Parse("M9,6.5 L17.5,12 L9,17.5 Z");
    public static readonly Geometry Minimise = Geometry.Parse("M7,12 H17");
    public static readonly Geometry Maximise = Geometry.Parse("M7,7 H17 V17 H7 Z");
    public static readonly Geometry Close = Geometry.Parse("M7,7 L17,17 M17,7 L7,17");
    public static readonly Geometry Back = Geometry.Parse("M14,6 L8,12 L14,18");
    public static readonly Geometry Forward = Geometry.Parse("M10,6 L16,12 L10,18");
    public static readonly Geometry Up = Geometry.Parse("M12,18 V6 M7,11 L12,6 L17,11");
    public static readonly Geometry Refresh = Geometry.Parse("M18,12 A6,6 0 1 1 15.8,7.4 M16,4 V8 H12");
    public static readonly Geometry Details = Geometry.Parse("M5,7 H19 M5,12 H19 M5,17 H19");
    /// <summary>Two columns of short lines, as the List view of Explorer.</summary>
    public static readonly Geometry List = Geometry.Parse("M5,7 H10 M5,12 H10 M5,17 H10 M14,7 H19 M14,12 H19 M14,17 H19");
    public static readonly Geometry Tiles = Geometry.Parse("M6,6 H10.5 V10.5 H6 Z M13.5,6 H18 V10.5 H13.5 Z M6,13.5 H10.5 V18 H6 Z M13.5,13.5 H18 V18 H13.5 Z");
    /// <summary>A stem with branches, for the panel that goes to another folder.</summary>
    public static readonly Geometry Jump = Geometry.Parse("M7,5 V19 M7,9 H13 M7,15 H13 M16,9 H18 M16,15 H18");
    public static readonly Geometry Subfolders = Geometry.Parse("M4,5 V17 H8 M4,10 H8 M14.5,8 A4,4 0 1 0 14.51,8 M17.4,14.4 L20.5,17.5");
    public static readonly Geometry Delete = Geometry.Parse("M6,8 H18 M10,8 V6 H14 V8 M8,8 L8.6,18 H15.4 L16,8");

    public static readonly IImage Folder = Draw("M2,5 A1.5,1.5 0 0 1 3.5,3.5 H9 L11,6 H20.5 A1.5,1.5 0 0 1 22,7.5 V18.5 A1.5,1.5 0 0 1 20.5,20 H3.5 A1.5,1.5 0 0 1 2,18.5 Z", "#F2B63D", null);
    public static readonly IImage File = Draw("M5,2.5 H14 L19,7.5 V21.5 H5 Z M14,2.5 V7.5 H19", "#F4F6F8", "#8A94A0");

    public static Button Button(string name, string tip, Geometry icon)
    {
        var button = new Button { Name = name, Content = new Avalonia.Controls.Shapes.Path { Data = icon } };
        button.Classes.Add("tool");
        ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, tip);
        return button;
    }

    private static DrawingImage Draw(string path, string fill, string? stroke)
    {
        var picture = new GeometryDrawing
        {
            Geometry = Geometry.Parse(path),
            Brush = Brush.Parse(fill),
            Pen = stroke is null ? null : new Pen(Brush.Parse(stroke))
        };
        // The transparent square keeps the margins of the grid.
        var grid = new GeometryDrawing { Geometry = Geometry.Parse("M0,0 H24 V24 H0 Z"), Brush = Brushes.Transparent };
        return new DrawingImage(new DrawingGroup { Children = { grid, picture } });
    }
}
