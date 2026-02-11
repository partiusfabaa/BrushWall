using System.Text.Json.Serialization;
using CounterStrikeSharp.API.Core;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;

namespace BrushWall.Models;

public class Brush
{
    public int Quota { get; set; }
    public bool Gradient { get; set; } = true;
    public Positions Positions { get; set; } = new();

    [JsonIgnore] public List<CBeam?> Beams { get; set; } = [];
    [JsonIgnore] public CBaseEntity? FuncBreakable { get; set; }
    [JsonIgnore] public Timer? Timer { get; set; }
}