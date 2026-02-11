using BrushWall.Models;

namespace BrushWall;

public class BWPlayer
{
    public ZoneCreationState CreationStage { get; set; } = ZoneCreationState.None;
    public bool IsQuotaSetting { get; set; }
    public Brush? Brush { get; set; }
    public Positions? Positions { get; set; }
}

public enum ZoneCreationState
{
    Pos1,
    Pos2,
    None
}