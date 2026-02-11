using CounterStrikeSharp.API.Modules.Utils;

namespace BrushWall.Models;

public class Positions
{
    public SerializableVector Pos1 { get; set; } = new();
    public SerializableVector Pos2 { get; set; } = new();
    public SerializableVector Center { get; set; } = new();
    public SerializableVector Min { get; set; } = new();
    public SerializableVector Max { get; set; } = new();
}