using Grab.Config;
using Microsoft.Extensions.Options;
using SwiftlyS2.Shared;
using SwiftlyS2.Shared.Commands;
using SwiftlyS2.Shared.Events;
using SwiftlyS2.Shared.GameEventDefinitions;
using SwiftlyS2.Shared.Misc;
using SwiftlyS2.Shared.Natives;
using SwiftlyS2.Shared.Players;
using SwiftlyS2.Shared.SchemaDefinitions;
using SwiftlyS2.Shared.Trace;
using SwiftlyS2.Shared.Translation;

namespace Grab.Services;

public class GrabService
{
    private sealed class GrabState
    {
        public int TargetPlayerId = -1;
        public CHandle<CBaseEntity>? TargetEntity;
        public float Distance;
        public bool PorArma;
    }

    private readonly ISwiftlyCore _core;
    private readonly IOptionsMonitor<GrabConfig> _config;

    private readonly Dictionary<int, GrabState> _grabs = new();
    private readonly HashSet<int> _modoGrab = new();
    private readonly HashSet<int> _acercando = new();
    private readonly HashSet<int> _alejando = new();
    private Guid? _roundStartHookId;
    private Guid? _playerSpawnHookId;

    public GrabService(ISwiftlyCore core, IOptionsMonitor<GrabConfig> config)
    {
        _core = core;
        _config = config;
        core.Registrator.Register(this);

        core.Event.OnTick += OnTick;
        core.Event.OnClientKeyStateChanged += OnClientKeyStateChanged;
        core.Event.OnClientDisconnected += OnClientDisconnected;
#pragma warning disable CS0618 // mismo evento que usa CuffsManager; migrar a GameHooks.Entities.TakeDamage cuando este documentado
        core.Event.OnEntityTakeDamage += OnEntityTakeDamage;
#pragma warning restore CS0618
        _roundStartHookId = core.GameEvent.HookPost<EventRoundStart>(OnRoundStart);
        _playerSpawnHookId = core.GameEvent.HookPost<EventPlayerSpawn>(OnPlayerSpawn);
    }

    [Command("grab", registerRaw: true)]
    public void OnGrabCommand(ICommandContext context)
    {
        var cfg = _config.CurrentValue;

        if (!context.IsSentByPlayer || context.Sender == null)
        {
            context.Reply($"{cfg.Prefijo} {_core.Localizer["grab.players_only"]}");
            return;
        }

        var player = context.Sender;
        var localizer = _core.Translation.GetPlayerLocalizer(player);

        if (!TienePermiso(player, cfg))
        {
            context.Reply($"{cfg.Prefijo} {localizer["grab.no_permission"]}");
            return;
        }

        var playerId = player.PlayerID;

        if (_modoGrab.Remove(playerId))
        {
            ReleaseGrab(playerId);
            DesbloquearDisparo(player, cfg);
            context.Reply($"{cfg.Prefijo} {localizer["grab.mode_disabled"]}");
            return;
        }

        if (!player.IsAlive)
        {
            context.Reply($"{cfg.Prefijo} {localizer["grab.must_be_alive"]}");
            return;
        }

        _modoGrab.Add(playerId);
        DarArmaGrab(player, cfg);
        context.Reply($"{cfg.Prefijo} {localizer["grab.mode_enabled", NombreArma(cfg.ArmaGrab)]}");
    }

    private void OnClientKeyStateChanged(IOnClientKeyStateChangedEvent @event)
    {
        if (@event.Key != KeyKind.Mouse2)
            return;

        var playerId = @event.PlayerId;

        if (!@event.Pressed)
        {
            // Solo soltamos los agarres hechos con el arma; los de +grab se sueltan con -grab.
            if (_grabs.TryGetValue(playerId, out var state) && state.PorArma)
                ReleaseGrab(playerId);
            return;
        }

        if (!_modoGrab.Contains(playerId))
            return;

        var player = _core.PlayerManager.GetPlayer(playerId);
        if (player == null || !TieneArmaGrabEnMano(player, _config.CurrentValue))
            return;

        StartGrab(playerId, porArma: true);
    }

    // Fallback por si el cliente reenvia comandos desconocidos al servidor (bind x +grab).
    [ClientCommandHookHandler]
    public HookResult OnClientCommand(int playerId, string commandLine)
    {
        var command = commandLine.Trim();
        var space = command.IndexOf(' ');
        if (space >= 0)
            command = command[..space];

        switch (command.ToLowerInvariant())
        {
            case "+grab":
                StartGrab(playerId, porArma: false);
                return HookResult.Stop;
            case "-grab":
                ReleaseGrab(playerId);
                return HookResult.Stop;
            case "+acercar":
                _acercando.Add(playerId);
                return HookResult.Stop;
            case "-acercar":
                _acercando.Remove(playerId);
                return HookResult.Stop;
            case "+alejar":
                _alejando.Add(playerId);
                return HookResult.Stop;
            case "-alejar":
                _alejando.Remove(playerId);
                return HookResult.Stop;
            case "acercar":
                AjustarDistancia(playerId, -_config.CurrentValue.PasoAjuste);
                return HookResult.Stop;
            case "alejar":
                AjustarDistancia(playerId, _config.CurrentValue.PasoAjuste);
                return HookResult.Stop;
            default:
                return HookResult.Continue;
        }
    }

    private void StartGrab(int playerId, bool porArma)
    {
        var cfg = _config.CurrentValue;

        var player = _core.PlayerManager.GetPlayer(playerId);
        if (player == null || player.IsFakeClient)
            return;

        var localizer = _core.Translation.GetPlayerLocalizer(player);

        if (!TienePermiso(player, cfg))
        {
            player.SendMessage(MessageType.Chat, $"{cfg.Prefijo} {localizer["grab.no_permission"]}");
            return;
        }

        var pawn = player.PlayerPawn;
        if (!player.IsAlive || pawn == null || !pawn.IsValid)
            return;

        var start = GetEyePosition(player);
        pawn.EyeAngles.ToDirectionVectors(out var forward, out _, out _);

        var options = TraceParams.Builder()
            .WithLineRay()
            .WithIterateEntities(true)
            .WithInteraction(MaskTrace.Player | MaskTrace.Solid | MaskTrace.Hitbox, MaskTrace.Empty, MaskTrace.Player)
            .WithCollisionGroup(CollisionGroup.PlayerMovement)
            .WithObjectQuery(RnQueryObjectSet.AllGameEntities)
            .WithShouldHitEntity(entity => entity.Address != pawn.Address)
            .HitSolid()
            .Build();

        var trace = _core.Trace.TraceShapeAngle(start, pawn.EyeAngles, cfg.DistanciaMaxima, options);
        var distance = Math.Clamp(trace.Distance, cfg.DistanciaMinima, cfg.DistanciaMaxima);

        if (cfg.AgarrarJugadores && trace.HitPlayer(out var target) && target != null && target.IsAlive)
        {
            _grabs[playerId] = new GrabState { TargetPlayerId = target.PlayerID, Distance = distance, PorArma = porArma };
            player.SendMessage(MessageType.Chat, $"{cfg.Prefijo} {localizer["grab.player_grabbed", target.Name]}");
            return;
        }

        if (cfg.AgarrarObjetos)
        {
            // 1) Lo que haya golpeado el trace directamente.
            if (trace.Entity is { } hitEntity && EsObjetoAgarrable(hitEntity, cfg))
            {
                var entity = hitEntity.As<CBaseEntity>();
                if (entity.IsValid && !entity.OwnerEntity.IsValid)
                {
                    AgarrarObjeto(playerId, player, entity, distance, porArma, cfg, localizer);
                    return;
                }
            }

            // 2) Fallback: objetos pequenos (armas del suelo) cerca de la linea de mira,
            //    que el trace suele atravesar sin tocarlos.
            var objeto = BuscarObjetoCercaDeLaMira(start, forward, cfg, trace.Distance, out var distObjeto);
            if (objeto != null)
            {
                AgarrarObjeto(playerId, player, objeto, Math.Clamp(distObjeto, cfg.DistanciaMinima, cfg.DistanciaMaxima), porArma, cfg, localizer);
                return;
            }
        }

        player.SendMessage(MessageType.Chat, $"{cfg.Prefijo} {localizer["grab.no_target"]}");
    }

    private void AgarrarObjeto(int playerId, IPlayer player, CBaseEntity entity, float distance, bool porArma, GrabConfig cfg, ILocalizer localizer)
    {
        _grabs[playerId] = new GrabState
        {
            TargetEntity = _core.EntitySystem.GetRefEHandle(entity),
            Distance = distance,
            PorArma = porArma
        };
        player.SendMessage(MessageType.Chat, $"{cfg.Prefijo} {localizer["grab.object_grabbed"]}");
    }

    private CBaseEntity? BuscarObjetoCercaDeLaMira(Vector start, Vector forward, GrabConfig cfg, float distanciaPared, out float distancia)
    {
        distancia = 0;
        CBaseEntity? mejor = null;
        var mejorAlong = float.MaxValue;
        var radio2 = cfg.RadioBusqueda * cfg.RadioBusqueda;
        var alcance = Math.Min(cfg.DistanciaMaxima, distanciaPared + cfg.RadioBusqueda);

        foreach (var instance in _core.EntitySystem.GetAllEntities())
        {
            if (!EsObjetoAgarrable(instance, cfg))
                continue;

            var entity = instance.As<CBaseEntity>();
            if (!entity.IsValid || entity.OwnerEntity.IsValid)
                continue;

            if (entity.AbsOrigin is not Vector origin)
                continue;

            var dx = origin.X - start.X;
            var dy = origin.Y - start.Y;
            var dz = origin.Z - start.Z;

            var along = dx * forward.X + dy * forward.Y + dz * forward.Z;
            if (along < 30.0f || along > alcance || along >= mejorAlong)
                continue;

            var perp2 = dx * dx + dy * dy + dz * dz - along * along;
            if (perp2 > radio2)
                continue;

            mejor = entity;
            mejorAlong = along;
        }

        distancia = mejorAlong;
        return mejor;
    }

    private void ReleaseGrab(int playerId)
    {
        _grabs.Remove(playerId);
    }

    private void AjustarDistancia(int playerId, float delta)
    {
        if (!_grabs.TryGetValue(playerId, out var state))
            return;

        var cfg = _config.CurrentValue;
        state.Distance = Math.Clamp(state.Distance + delta, cfg.DistanciaMinima, cfg.DistanciaMaxima);
    }

    private void OnTick()
    {
        if (_grabs.Count == 0 && _modoGrab.Count == 0)
            return;

        var cfg = _config.CurrentValue;

        // Mientras el modo grab esta activo, el arma gravitatoria no puede disparar.
        foreach (var modoId in _modoGrab)
        {
            var modoPlayer = _core.PlayerManager.GetPlayer(modoId);
            if (modoPlayer == null || !modoPlayer.IsAlive)
                continue;

            var arma = FindArmaGrab(modoPlayer, cfg);
            if (arma != null)
            {
                arma.NextPrimaryAttackTick.Value = int.MaxValue;
                arma.NextPrimaryAttackTickUpdated();
            }
        }

        if (_grabs.Count == 0)
            return;

        foreach (var (playerId, state) in _grabs.ToArray())
        {
            var grabber = _core.PlayerManager.GetPlayer(playerId);
            var pawn = grabber?.PlayerPawn;
            if (grabber == null || !grabber.IsAlive || pawn == null || !pawn.IsValid)
            {
                ReleaseGrab(playerId);
                continue;
            }

            if (state.PorArma)
            {
                // Seguridad: soltar si ya no mantiene Mouse2 o cambio de arma.
                if ((grabber.PressedButtons & GameButtonFlags.Mouse2) == 0 || !TieneArmaGrabEnMano(grabber, cfg))
                {
                    ReleaseGrab(playerId);
                    continue;
                }
            }

            // Ajuste de distancia: E acerca, R aleja (o +acercar/+alejar por bind).
            var buttons = grabber.PressedButtons;
            if (_acercando.Contains(playerId) || (buttons & GameButtonFlags.E) != 0)
                state.Distance = Math.Max(cfg.DistanciaMinima, state.Distance - cfg.VelocidadAjuste);
            if (_alejando.Contains(playerId) || (buttons & GameButtonFlags.R) != 0)
                state.Distance = Math.Min(cfg.DistanciaMaxima, state.Distance + cfg.VelocidadAjuste);

            var start = GetEyePosition(grabber);
            pawn.EyeAngles.ToDirectionVectors(out var forward, out _, out _);

            if (state.TargetPlayerId >= 0)
            {
                var target = _core.PlayerManager.GetPlayer(state.TargetPlayerId);
                var targetPawn = target?.PlayerPawn;
                if (target == null || !target.IsAlive || targetPawn == null || !targetPawn.IsValid)
                {
                    ReleaseGrab(playerId);
                    continue;
                }

                var pos = start + new Vector(
                    forward.X * state.Distance,
                    forward.Y * state.Distance,
                    forward.Z * state.Distance - cfg.OffsetVertical
                );

                target.Teleport(pos: pos, velocity: Vector.Zero);
            }
            else if (state.TargetEntity is { } handle)
            {
                if (!handle.IsValid || handle.Value is not { IsValid: true } entity)
                {
                    ReleaseGrab(playerId);
                    continue;
                }

                var pos = start + new Vector(
                    forward.X * state.Distance,
                    forward.Y * state.Distance,
                    forward.Z * state.Distance
                );

                entity.Teleport(pos, null, Vector.Zero);
            }
            else
            {
                ReleaseGrab(playerId);
            }
        }
    }

    private bool TienePermiso(IPlayer player, GrabConfig cfg)
    {
        return string.IsNullOrEmpty(cfg.Permiso) || _core.Permission.PlayerHasPermission(player.SteamID, cfg.Permiso);
    }

    private static bool TieneArmaGrabEnMano(IPlayer player, GrabConfig cfg)
    {
        var activeWeapon = player.PlayerPawn?.WeaponServices?.ActiveWeapon.Value;
        return activeWeapon != null
            && activeWeapon.DesignerName.Equals(cfg.ArmaGrab, StringComparison.OrdinalIgnoreCase);
    }

    private static CBasePlayerWeapon? FindArmaGrab(IPlayer player, GrabConfig cfg)
    {
        return player.PlayerPawn?.WeaponServices?.MyValidWeapons
            .FirstOrDefault(w => w.DesignerName.Equals(cfg.ArmaGrab, StringComparison.OrdinalIgnoreCase));
    }

    private static void DesbloquearDisparo(IPlayer player, GrabConfig cfg)
    {
        var arma = FindArmaGrab(player, cfg);
        if (arma == null)
            return;

        arma.NextPrimaryAttackTick.Value = 0;
        arma.NextPrimaryAttackTickUpdated();
    }

#pragma warning disable CS0618
    private void OnEntityTakeDamage(IOnEntityTakeDamageEvent @event)
    {
        // Red de seguridad: anula cualquier dano hecho con el arma gravitatoria en modo grab.
        if (_modoGrab.Count == 0)
            return;

        var attackerPawn = @event.Info.AttackerInfo.AttackerPawn.Value;
        if (attackerPawn == null)
            return;

        var attacker = attackerPawn.ToPlayer();
        if (attacker == null || !_modoGrab.Contains(attacker.PlayerID))
            return;

        var cfg = _config.CurrentValue;

        var ability = @event.Info.Ability.Value;
        var esArmaGrab = ability != null && ability.DesignerName.Equals(cfg.ArmaGrab, StringComparison.OrdinalIgnoreCase);

        if (!esArmaGrab && !TieneArmaGrabEnMano(attacker, cfg))
            return;

        @event.Info.Damage = 0;
        @event.Info.TotalledDamage = 0;
        @event.DamageResult.DamageDealt = 0;
        @event.Result = HookResult.Stop;
    }
#pragma warning restore CS0618

    private void DarArmaGrab(IPlayer player, GrabConfig cfg)
    {
        var tieneArma = player.PlayerPawn?.WeaponServices?.MyValidWeapons
            .Any(w => w.DesignerName.Equals(cfg.ArmaGrab, StringComparison.OrdinalIgnoreCase)) ?? false;

        if (tieneArma)
            return;

        var pawn = player.Pawn;
        if (pawn == null || !pawn.IsValid)
            return;

        _core.Scheduler.NextWorldUpdate(() =>
        {
            pawn.ItemServices?.GiveItem<CBaseEntity>(cfg.ArmaGrab);
        });
    }

    private static string NombreArma(string designerName)
    {
        return designerName.StartsWith("weapon_", StringComparison.OrdinalIgnoreCase)
            ? designerName["weapon_".Length..]
            : designerName;
    }

    private static bool EsObjetoAgarrable(CEntityInstance entity, GrabConfig cfg)
    {
        var name = entity.DesignerName;
        if (string.IsNullOrEmpty(name))
            return false;

        return cfg.PrefijosObjetos.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private Vector GetEyePosition(IPlayer player)
    {
        var pawn = player.PlayerPawn;
        if (pawn?.EyePosition is Vector eyes)
            return eyes;

        var origin = pawn?.AbsOrigin ?? Vector.Zero;
        return origin + new Vector(0, 0, 64);
    }

    private void OnClientDisconnected(IOnClientDisconnectedEvent @event)
    {
        var playerId = @event.PlayerId;

        _grabs.Remove(playerId);
        _modoGrab.Remove(playerId);
        _acercando.Remove(playerId);
        _alejando.Remove(playerId);

        foreach (var pair in _grabs.Where(x => x.Value.TargetPlayerId == playerId).ToList())
            _grabs.Remove(pair.Key);
    }

    private HookResult OnRoundStart(EventRoundStart @event)
    {
        _grabs.Clear();
        _acercando.Clear();
        _alejando.Clear();
        return HookResult.Continue;
    }

    private HookResult OnPlayerSpawn(EventPlayerSpawn @event)
    {
        var player = @event.UserIdPlayer;
        if (player == null || !_modoGrab.Contains(player.PlayerID))
            return HookResult.Continue;

        _core.Scheduler.DelayBySeconds(0.5f, () =>
        {
            var alive = _core.PlayerManager.GetPlayer(player.PlayerID);
            if (alive != null && alive.IsAlive && _modoGrab.Contains(alive.PlayerID))
                DarArmaGrab(alive, _config.CurrentValue);
        });

        return HookResult.Continue;
    }

    public void Cleanup()
    {
        _grabs.Clear();
        _modoGrab.Clear();
        _acercando.Clear();
        _alejando.Clear();
    }

    public void Unregister()
    {
        _core.Event.OnTick -= OnTick;
        _core.Event.OnClientKeyStateChanged -= OnClientKeyStateChanged;
        _core.Event.OnClientDisconnected -= OnClientDisconnected;
#pragma warning disable CS0618
        _core.Event.OnEntityTakeDamage -= OnEntityTakeDamage;
#pragma warning restore CS0618

        foreach (var playerId in _modoGrab)
        {
            var player = _core.PlayerManager.GetPlayer(playerId);
            if (player != null)
                DesbloquearDisparo(player, _config.CurrentValue);
        }

        if (_roundStartHookId.HasValue)
        {
            _core.GameEvent.Unhook(_roundStartHookId.Value);
            _roundStartHookId = null;
        }

        if (_playerSpawnHookId.HasValue)
        {
            _core.GameEvent.Unhook(_playerSpawnHookId.Value);
            _playerSpawnHookId = null;
        }

        Cleanup();
    }
}
