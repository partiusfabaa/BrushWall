using System.Drawing;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

namespace BrushWall;

public static class CBaseModelEntityExtensions
{
    public static void SetRender(this CBaseModelEntity? entity, Color color)
    {
        if (entity == null || !entity.IsValid)
            return;

        entity.Render = color;
        Utilities.SetStateChanged(entity, "CBaseModelEntity", "m_clrRender");
    }
}