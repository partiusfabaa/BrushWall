using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Text.Json;
using BrushWall.Models;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;
using CounterStrikeSharp.API.Core.Translations;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;
using MenuManager;
using Microsoft.Extensions.Logging;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;

namespace BrushWall;

public class BrushWall : BasePlugin
{
    private const string MagicZoneModel = "models/props/de_mirage/roof_plank_a.vmdl";

    public override string ModuleAuthor => "thesamefabius";
    public override string ModuleName => "Brush Wall";
    public override string ModuleVersion => "v1.0.0";

    private Config _config = null!;

    private readonly Color _defaultColor = Color.Blue;
    private readonly BWPlayer?[] _players = new BWPlayer?[65];

    private readonly MemoryFunctionVoid<IntPtr, IntPtr, IntPtr> _setCollisionBounds =
        new(GameData.GetSignature("SetCollisionBounds"));

    private IMenuApi? _api;
    private readonly PluginCapability<IMenuApi?> _pluginCapability = new("menu:nfcore");

    public override void OnAllPluginsLoaded(bool hotReload)
    {
        _api = _pluginCapability.Get();
        if (_api == null)
            throw new Exception("MenuManager Core not found...");
    }

    public override void Load(bool hotReload)
    {
        AddCommand("css_brush", "", OnCmdZones);

        AddCommandListener("say", OnSay);
        AddCommandListener("say_team", OnSay);

        RegisterListener<Listeners.OnClientAuthorized>((slot, id) => _players[slot] = new BWPlayer());
        RegisterListener<Listeners.OnClientDisconnectPost>(slot => _players[slot] = null);

        RegisterListener<Listeners.OnMapStart>(OnMapStart);
        RegisterListener<Listeners.OnServerPrecacheResources>(manifest => manifest.AddResource(MagicZoneModel));

        RegisterEventHandler<EventPlayerPing>(OnPlayerPing);
        RegisterEventHandler<EventRoundStart>(OnRoundStart);

        if (hotReload)
        {
            foreach (var player in Utilities.GetPlayers().Where(p => p.IsValid))
            {
                _players[player.Slot] = new BWPlayer();
            }

            _config = LoadConfig(Server.MapName);
        }
    }

    private HookResult OnSay(CCSPlayerController? player, CommandInfo commandinfo)
    {
        if (!TryGetPlayer(player, out var bwPlayer)) return HookResult.Continue;

        if (bwPlayer.IsQuotaSetting)
        {
            if (!int.TryParse(commandinfo.GetArg(1), out var value))
            {
                player.PrintToChat(Localizer.ForPlayer(player, "invalid_value"));
                return HookResult.Handled;
            }

            bwPlayer.IsQuotaSetting = false;
            bwPlayer.Brush.Quota = value;

            player.PrintToChat(Localizer.ForPlayer(player, "quota_set", value));
            return HookResult.Handled;
        }

        return HookResult.Continue;
    }


    private HookResult OnRoundStart(EventRoundStart @event, GameEventInfo info)
    {
        var players = Utilities.GetPlayers()
            .Where(u => u is { IsValid: true, Team: CsTeam.Terrorist or CsTeam.CounterTerrorist })
            .ToList();

        var terrorists = players.Count(p => p.Team == CsTeam.Terrorist);
        var counterTerrorists = players.Count(p => p.Team == CsTeam.CounterTerrorist);

        var brushes = _config.Brushes
            .Where(b => b.Value.Quota > terrorists && b.Value.Quota > counterTerrorists)
            .ToList();

        foreach (var brush in brushes.Select(s => s.Value))
        {
            if (brush.FuncBreakable is { IsValid: true } b)
                b.AcceptInput("Kill");
            brush.Beams.ForEach(s =>
            {
                if (s != null && s.IsValid)
                    s.AcceptInput("Kill");
            });

            brush.Timer?.Kill();
            brush.Timer = null;
        }

        foreach (var (_, brush) in brushes)
        {
            brush.FuncBreakable = CreateWall(brush.Positions);
            brush.Beams = DrawWireframe(brush.Positions);
            ApplyGradient(brush);
        }

        return HookResult.Continue;
    }

    private void ApplyGradient(Brush brush)
    {
        if (brush.Gradient)
        {
            var hue = 0.0f;
            brush.Timer = AddTimer(0.2f, () =>
            {
                hue += 0.02f;
                if (hue > 1.0f) hue = 0.0f;

                var color = GetRainbowColor(hue);
                foreach (var beam in brush.Beams.Where(b => b is { IsValid: true }).Select(b => b!))
                {
                    beam.SetRender(color);
                }
            }, TimerFlags.REPEAT | TimerFlags.STOP_ON_MAPCHANGE);
        }
    }

    private Color GetRainbowColor(float progress)
    {
        var div = progress % 1.0f * 6;
        var ascending = (int)(255 * (div % 1.0f));
        var descending = 255 - ascending;

        return (int)div switch
        {
            0 => Color.FromArgb(255, 255, ascending, 0),
            1 => Color.FromArgb(255, descending, 255, 0),
            2 => Color.FromArgb(255, 0, 255, ascending),
            3 => Color.FromArgb(255, 0, descending, 255),
            4 => Color.FromArgb(255, ascending, 0, 255),
            _ => Color.FromArgb(255, 255, 0, descending),
        };
    }

    private void OnMapStart(string map)
    {
        Logger.LogInformation("Map name: {map}", map);
        _config = LoadConfig(map);
    }

    [RequiresPermissions("@css/root")]
    private void OnCmdZones(CCSPlayerController? player, CommandInfo commandinfo)
    {
        if (player is null)
            return;

        if (_api == null)
            throw new Exception("MenuManager not found");

        player.PrintToChat(Localizer.ForPlayer(player, "chat_start"));
        CreateMenu(player);
    }

    private void CreateMenu(CCSPlayerController player)
    {
        if (!TryGetPlayer(player, out var bwPlayer))
            return;

        var menu = _api!.GetMenu(Localizer.ForPlayer(player, "menu_main_title"));
        var createOption = bwPlayer.CreationStage is ZoneCreationState.None
            ? Localizer.ForPlayer(player, "menu_create")
            : Localizer.ForPlayer(player, "menu_cancel");

        menu.AddMenuOption(createOption, ProcessCreatingWall);
        menu.AddMenuOption(Localizer.ForPlayer(player, "menu_view_all"), (c, _) =>
        {
            if (_config.Brushes.Count == 0)
            {
                c.PrintToChat(Localizer.ForPlayer(c, "chat_no_brushes"));
                return;
            }

            ShowAllWallsMenu(c, menu);
        });
        menu.AddMenuOption(Localizer.ForPlayer(player, "menu_save"), SaveWalls);

        menu.Open(player);
    }

    private void ProcessCreatingWall(CCSPlayerController player, ChatMenuOption option)
    {
        if (!TryGetPlayer(player, out var bwPlayer))
            return;

        if (bwPlayer.CreationStage is ZoneCreationState.None)
            bwPlayer.CreationStage = ZoneCreationState.Pos1;
        else
        {
            bwPlayer.CreationStage = ZoneCreationState.None;
            bwPlayer.Positions = null;
        }

        Server.NextFrame(() => CreateMenu(player));
    }

    private void ShowAllWallsMenu(CCSPlayerController player, IMenu parent)
    {
        var menu = _api!.GetMenu(Localizer.ForPlayer(player, "menu_all_walls_title"), parent.Open);

        foreach (var (key, value) in _config.Brushes)
        {
            menu.AddMenuOption(Localizer.ForPlayer(player, "menu_wall_item", key),
                (controller, menuOption) =>
                    ShowWallControlMenu(controller, menuOption, value, menu, parent, key));
        }

        menu.Open(player);
    }

    private void ShowWallControlMenu(
        CCSPlayerController player,
        ChatMenuOption option,
        Brush brush,
        IMenu parent,
        IMenu mainMenu,
        int remove)
    {
        var menu = _api!.GetMenu(Localizer.ForPlayer(player, "menu_control_title"), parent.Open);

        menu.AddMenuOption(Localizer.ForPlayer(player, "menu_option_quota", brush.Quota), (controller, _) =>
        {
            if (!TryGetPlayer(controller, out var bwPlayer))
                return;

            bwPlayer.Brush = brush;
            bwPlayer.IsQuotaSetting = true;
            controller.PrintToChat(Localizer.ForPlayer(controller, "chat_type_quota"));
        });
        var yesNo = brush.Gradient ? Localizer.ForPlayer(player, "yes") : Localizer.ForPlayer(player, "no");
        menu.AddMenuOption(Localizer.ForPlayer(player, "menu_option_gradient", yesNo),
            (_, _) =>
            {
                brush.Gradient ^= true;
                if (!brush.Gradient)
                {
                    brush.Timer?.Kill();
                    foreach (var beam in brush.Beams.Where(b => b != null && b.IsValid))
                        beam?.SetRender(_defaultColor);
                }

                ApplyGradient(brush);
                Server.NextFrame(() => ShowWallControlMenu(player, option, brush, parent, mainMenu, remove));
            });
        menu.AddMenuOption(Localizer.ForPlayer(player, "menu_teleport"), (_, _) =>
        {
            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn is null) return;

            playerPawn.Teleport(brush.Positions.Center);
        });
        menu.AddMenuOption(Localizer.ForPlayer(player, "menu_delete"), (_, _) =>
        {
            foreach (var beam in brush.Beams.OfType<CBeam>().Where(beam => beam.IsValid))
                beam.AcceptInput("Kill");

            var funcBreakable = brush.FuncBreakable;
            if (funcBreakable is not null && funcBreakable.IsValid)
                funcBreakable.AcceptInput("Kill");

            player.PrintToChat(Localizer.ForPlayer(player, "chat_wall_deleted"));

            if (parent.MenuOptions.Count == 1 && parent.MenuOptions.Any(o => o.Text == option.Text))
                Server.NextFrame(() => CreateMenu(player));
            else
                Server.NextFrame(() => ShowAllWallsMenu(player, mainMenu));

            parent.MenuOptions.Remove(option);
            _config.Brushes.Remove(remove);
        });

        menu.Open(player);
    }

    private void SaveWalls(CCSPlayerController player, ChatMenuOption arg2)
    {
        var mapsDirectory = Path.Combine(ModuleDirectory, "maps");

        if (!Directory.Exists(mapsDirectory))
            Directory.CreateDirectory(mapsDirectory);

        var path = Path.Combine(mapsDirectory, $"{Server.MapName}.json");

        File.WriteAllText(path, JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true }));
        player.PrintToChat(Localizer.ForPlayer(player, "chat_config_saved"));
    }

    private HookResult OnPlayerPing(EventPlayerPing @event, GameEventInfo info)
    {
        var player = @event.Userid;
        if (!TryGetPlayer(player, out var bwPlayer))
            return HookResult.Continue;

        if (bwPlayer.CreationStage == ZoneCreationState.None)
            return HookResult.Continue;

        var pos = new Vector(@event.X, @event.Y, @event.Z);
        bwPlayer.Positions ??= new Positions();

        switch (bwPlayer.CreationStage)
        {
            case ZoneCreationState.Pos1:
            {
                bwPlayer.CreationStage = ZoneCreationState.Pos2;
                bwPlayer.Positions.Pos1 = pos;

                player.PrintToChat(Localizer.ForPlayer(player, "chat_pos1_set"));
                break;
            }
            case ZoneCreationState.Pos2:
            {
                bwPlayer.CreationStage = ZoneCreationState.None;
                Server.NextFrame(() => CreateMenu(player));
                bwPlayer.Positions.Pos2 = pos;
                var positions = bwPlayer.Positions;

                var centerX = (positions.Pos1.X + positions.Pos2.X) / 2;
                var centerY = (positions.Pos1.Y + positions.Pos2.Y) / 2;
                var centerZ = (positions.Pos1.Z + positions.Pos2.Z) / 2;

                positions.Center = new Vector(centerX, centerY, centerZ);

                var cubeBounds = GetCubeBounds(positions);
                positions.Min = cubeBounds.mins;
                positions.Max = cubeBounds.maxs;

                CreateFuncBreakable(positions);

                player.PrintToChat(Localizer.ForPlayer(player, "chat_done"));
                break;
            }
        }

        return HookResult.Continue;
    }

    private void CreateFuncBreakable(Positions pushZone)
    {
        var wall = CreateWall(pushZone);
        if (wall is null) return;
        var beams = DrawWireframe(pushZone);

        var config = _config.Brushes;
        var key = config.Keys.DefaultIfEmpty(0).Max() + 1;

        var brush = new Brush
        {
            Quota = _config.DefaultQuota,
            Gradient = true,
            Positions = new Positions
            {
                Pos1 = pushZone.Pos1,
                Pos2 = pushZone.Pos2,
                Center = pushZone.Center,
                Min = pushZone.Min,
                Max = pushZone.Max
            },
            FuncBreakable = wall,
            Beams = beams
        };
        config.Add(key, brush);
        ApplyGradient(brush);
    }

    public List<CBeam?> DrawWireframe(Positions positions)
    {
        var pos1 = positions.Pos1;
        var pos2 = positions.Pos2;

        var minX = Math.Min(pos1.X, pos2.X);
        var maxX = Math.Max(pos1.X, pos2.X);
        var minY = Math.Min(pos1.Y, pos2.Y);
        var maxY = Math.Max(pos1.Y, pos2.Y);
        var minZ = Math.Min(pos1.Z, pos2.Z);
        var maxZ = Math.Max(pos1.Z, pos2.Z);

        var corner1 = new Vector(minX, minY, minZ);
        var corner2 = new Vector(maxX, minY, minZ);
        var corner3 = new Vector(maxX, maxY, minZ);
        var corner4 = new Vector(minX, maxY, minZ);

        var corner1Top = new Vector(minX, minY, maxZ);
        var corner2Top = new Vector(maxX, minY, maxZ);
        var corner3Top = new Vector(maxX, maxY, maxZ);
        var corner4Top = new Vector(minX, maxY, maxZ);

        var beams = new List<CBeam?>();
        for (var i = 0; i < 2; i++)
        {
            beams.Add(DrawLaserBetween(corner1, corner2));
            beams.Add(DrawLaserBetween(corner2, corner3));
            beams.Add(DrawLaserBetween(corner3, corner4));
            beams.Add(DrawLaserBetween(corner4, corner1));

            beams.Add(DrawLaserBetween(corner1Top, corner2Top));
            beams.Add(DrawLaserBetween(corner2Top, corner3Top));
            beams.Add(DrawLaserBetween(corner3Top, corner4Top));
            beams.Add(DrawLaserBetween(corner4Top, corner1Top));

            beams.Add(DrawLaserBetween(corner1, corner1Top));
            beams.Add(DrawLaserBetween(corner2, corner2Top));
            beams.Add(DrawLaserBetween(corner3, corner3Top));
            beams.Add(DrawLaserBetween(corner4, corner4Top));
        }

        return beams;
    }

    private CBaseEntity? CreateWall(Positions positions)
    {
        var wall = Utilities.CreateEntityByName<CFuncBrush>("func_brush");
        if (wall == null || !wall.IsValid) return null;

        wall.RenderMode = RenderMode_t.kRenderNone;
        wall.Teleport(positions.Center);
        wall.DispatchSpawn();
        Server.NextFrame(() => { wall.SetModel(MagicZoneModel); });

        var min = (Vector)positions.Min;
        var max = (Vector)positions.Max;

        wall.Collision.SurroundType = SurroundingBoundsType_t.USE_SPECIFIED_BOUNDS;
        wall.Collision.SurroundingMaxs.X = min.X;
        wall.Collision.SurroundingMaxs.Y = min.Y;
        wall.Collision.SurroundingMaxs.Z = min.Z;

        wall.Collision.SurroundingMins.X = max.X;
        wall.Collision.SurroundingMins.Y = max.Y;
        wall.Collision.SurroundingMins.Z = max.Z;
        wall.Collision.Mins.X = min.X;
        wall.Collision.Mins.Y = min.Y;
        wall.Collision.Mins.Z = min.Z;

        wall.Collision.Maxs.X = max.X;
        wall.Collision.Maxs.Y = max.Y;
        wall.Collision.Maxs.Z = max.Z;

        wall.Collision.CollisionAttribute.CollisionGroup = (byte)CollisionGroup.COLLISION_GROUP_NONE;
        wall.Collision.CollisionGroup = (byte)CollisionGroup.COLLISION_GROUP_NONE;
        wall.Collision.SolidType = SolidType_t.SOLID_BBOX;

        Server.NextFrame(() => { _setCollisionBounds.Invoke(wall.Handle, min.Handle, max.Handle); });
        wall.SetRender(Color.FromArgb(0, 0, 0, 0));
        return wall;
    }

    private CBeam? DrawLaserBetween(Vector startPos, Vector endPos)
    {
        var beam = Utilities.CreateEntityByName<CEnvBeam>("env_beam");
        if (beam == null || !beam.IsValid) return null;

        beam.Render = _defaultColor;
        beam.Width = 0.5f;
        beam.Teleport(startPos, new QAngle(0, 0, 0), new Vector(0, 0, 0));
        beam.EndPos.X = endPos.X;
        beam.EndPos.Y = endPos.Y;
        beam.EndPos.Z = endPos.Z;

        beam.DispatchSpawn();
        return beam;
    }

    private (Vector mins, Vector maxs) GetCubeBounds(Positions positions)
    {
        var mins = new Vector();
        var maxs = new Vector();

        var startPos = positions.Pos1;
        var endPos = positions.Pos2;
        var center = positions.Center;

        for (var i = 0; i < 3; i++)
        {
            if (startPos[i] > endPos[i])
            {
                center[i] = (startPos[i] + endPos[i]) / 2;
                maxs[i] = startPos[i] - center[i];
            }
            else
            {
                center[i] = (startPos[i] + endPos[i]) / 2;
                maxs[i] = endPos[i] - center[i];
            }

            mins[i] = -maxs[i];
        }

        return (mins, maxs);
    }

    private bool TryGetPlayer(
        [NotNullWhen(true)] CCSPlayerController? player,
        [NotNullWhen(true)] out BWPlayer? pluginPlayer)
    {
        pluginPlayer = null;
        if (player == null || !player.IsValid)
            return false;

        pluginPlayer = _players[player.Slot];
        return pluginPlayer != null;
    }

    private Config LoadConfig(string mapName)
    {
        try
        {
            var mapsPath = Path.Combine(ModuleDirectory, "maps");
            Directory.CreateDirectory(mapsPath);

            var path = Path.Combine(mapsPath, $"{mapName}.json");

            if (!File.Exists(path))
            {
                return CreateConfig(path);
            }

            var config = JsonSerializer.Deserialize<Config>(File.ReadAllText(path))!;
            return config;
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
        }

        return new Config();
    }

    private Config CreateConfig(string path)
    {
        var config = new Config();
        File.WriteAllText(path,
            JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));

        return config;
    }
}