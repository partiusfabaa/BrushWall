namespace BrushWall.Models;

public class Config
{
    public int DefaultQuota { get; set; } = 6;
    public Dictionary<int, Brush> Brushes { get; set; } = new();
}