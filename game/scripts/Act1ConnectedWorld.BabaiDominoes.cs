using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const string DominoesKey = "babai/dominoes";
    // A visit to a photo can dispose the house. Keep an uncommitted deal
    // with its exact runtime session, never with a scene name or save slot.
    private sealed class PendingDominoes
    {
        internal JsonElement Match;
        internal bool Writing;
    }

    private static readonly ConditionalWeakTable<object, PendingDominoes> DominoesDrafts = new();
    private InteractionTarget? _dominoesTarget;
    private Node3D? _dominoesMansur;
    private CanvasLayer? _dominoesLayer;
    private RuntimeBridge? _dominoesBridge;
    private FirstPersonController? _dominoesPlayer;
    private object? _dominoesSession;
    private object? _dominoesStorySession;
    private bool _dominoesStoryReady;
    private Input.MouseModeEnum _dominoesMouseMode;

    private void BuildBabaiDominoes()
    {
        var home = _zoneInstances["house_old_pc"];
        _dominoesMansur = home.GetNode<Node3D>("MansurPresentation/Npc_mansur");
        var cloth = home.GetNode<Node3D>("Kitchen/KitchenCottonTablecloth");
        // The narrow free strip between the two front saucers. Following
        // the cloth also follows the kitchen rotation and parcel relocation.
        var box = new Node3D { Name = "FamilyDominoes", Position = new(0,.001f,.30f) };
        cloth.AddChild(box);
        DressDominoesBox(box);
        var target = new InteractionTarget
        {
            Name = "InviteMansur", InteractionId = "urman.fullgame:local/home-dominoes",
            Prompt = "Сыграть с бабаем в домино", CollisionLayer = 4, CollisionMask = 0,
            Position = new(.01f,.048f,-.023f),
            PresentationRepeatAvailable = () => true,
            PresentationGate = CanInviteMansur,
            PresentationRepeat = OpenBabaiDominoes
        };
        target.AddChild(new CollisionShape3D { Name = "BoxAndTilesRay", Shape = new BoxShape3D { Size = new(.397f,.096f,.208f) } });
        box.AddChild(target);
        target.SetPresentationEnabled(false);
        _dominoesTarget = target;
    }

    private static void DressDominoesBox(Node3D box)
    {
        // A double-six set packs in two layers of seven pairs. The lid
        // slides to the right, exposing face-down tiles and three vacancies.
        using var walnut = new SurfaceTool();
        using var green = new SurfaceTool();
        using var bone = new SurfaceTool();
        using var ink = new SurfaceTool();
        using var brass = new SurfaceTool();
        foreach (var tool in new[] { walnut, green, bone, ink, brass }) tool.Begin(Mesh.PrimitiveType.Triangles);
        static void Board(SurfaceTool tool, Vector3 size, Vector3 at) =>
            tool.AppendFrom(RuralPropGeometry.ChamferBox(size,.0012f),0,new Transform3D(Basis.Identity,at));
        Board(walnut,new(.212f,.005f,.124f),new(0,.0025f,0));
        foreach (var sign in new[] {-1,1})
        {
            Board(walnut,new(.007f,.031f,.112f),new(sign*.1025f,.0205f,0));
            Board(walnut,new(.212f,.036f,.006f),new(0,.023f,sign*.059f));
            Board(green,new(.212f,.003f,.006f),new(0,.0395f,sign*.056f));
        }
        Board(green,new(.204f,.005f,.111f),new(.079f,.0345f,0));
        Board(brass,new(.009f,.003f,.042f),new(.161f,.0385f,0));

        var tile = RuralPropGeometry.ChamferBox(new(.025f,.012f,.052f),.0015f);
        for (var column = 0; column < 7; column++)
        for (var row = 0; row < 2; row++)
        {
            var at = new Vector3((column-3)*.0276f,.011f,(row-.5f)*.054f);
            green.AppendFrom(tile,0,new Transform3D(Basis.Identity,at));
            if (column*2+row >= 3)
                green.AppendFrom(tile,0,new Transform3D(Basis.Identity,at+Vector3.Up*.012f));
        }
        var dot = RuralPropGeometry.Lathe("BabaiDominoPip",[new(0,0),new(.00215f,0),new(.0021f,.00032f),new(0,.00032f)],8);
        var line = RuralPropGeometry.ChamferBox(new(.023f,.00034f,.0008f),.0001f);
        void Face(Vector3 at, float yaw, int first, int second)
        {
            var pose = new Transform3D(new Basis(Vector3.Up,Mathf.DegToRad(yaw)),at);
            bone.AppendFrom(tile,0,pose);
            void Stamp(SurfaceTool tool, Mesh mark, float x, float z) =>
                tool.AppendFrom(mark,0,pose * new Transform3D(Basis.Identity,new Vector3(x,.006f,z)));
            Stamp(ink,line,0,0);
            Stamp(brass,dot,0,0);
            void Half(int count, float z)
            {
                if (count%2 == 1) Stamp(ink,dot,0,z);
                foreach (var sign in new[] {-1,1})
                {
                    if (count >= 2) Stamp(ink,dot,sign*.0069f,z+sign*.007f);
                    if (count >= 4) Stamp(ink,dot,sign*.0069f,z-sign*.007f);
                    if (count == 6) Stamp(ink,dot,sign*.0069f,z);
                }
            }
            Half(first,-.013f);
            Half(second,.013f);
        }
        Face(new(-.151f,.006f,.009f),-19,6,6);
        Face(new(-.155f,.006f,-.058f),62,6,3);
        Face(new(-.084f,.006f,-.099f),70,3,5);
        // Keep the five static finishes in five batches, including the pips.
        void Finish(SurfaceTool tool, string name, string color, string surface)
        {
            var mesh = RuralPropGeometry.Part(box,name,tool.Commit(),Vector3.Zero,
                PainterlyMaterialLibrary.ForColor(color,surface,sheltered:true));
            mesh.VisibilityRangeEnd = 16f;
        }
        Finish(walnut,"WalnutTray","72533c","wood_prop");
        Finish(green,"SlidingLidAndBacks","23463f","painted");
        Finish(bone,"IvoryFaces","f2e7ca","enamel");
        Finish(ink,"DominoPips","292624","painted");
        Finish(brass,"PivotsAndGrip","b18a4d","metal");
    }

    private void RefreshBabaiDominoes()
    {
        if (_dominoesTarget is not { } target || !IsInstanceValid(target)) return;
        // A walk through the open front door can precede the logical zone
        // change. Restore only this local ray, then check the actual kitchen.
        _dominoesStorySession = null;
        target.SetPresentationEnabled(BabaiWindowsActive);
        if (_dominoesLayer is not null && (_runtimeBridge is not { } bridge
            || !DominoesStoryReady(bridge) || !MansurIsHome())) CloseBabaiDominoes();
    }

    private bool DominoesStoryReady(RuntimeBridge bridge)
    {
        if (bridge.IsPhotoWorldPresentationDeferred || bridge.SessionIdentity is not { } session) return false;
        // Routing invalidates this snapshot on story changes. Looking at the
        // box for several frames must not keep selecting the whole save.
        if (ReferenceEquals(_dominoesStorySession,session)) return _dominoesStoryReady;
        _dominoesStorySession = session;
        _dominoesStoryReady = bridge.IsPhotoWorldsCampaign
            ? bridge.ActiveSceneId == "urman.fullgame:scene/pw-home" && bridge.CanInspectReceivedPhotoBook
            : bridge.ActiveSceneId == "urman.chapter1:scene/house"
                && bridge.IsInteractionAvailable("urman.chapter1:interaction/oldpc-power");
        return _dominoesStoryReady;
    }

    private bool MansurIsHome()
    {
        if (!BabaiWindowsActive || _dominoesMansur is not { } elder || !IsInstanceValid(elder)
            || elder.IsQueuedForDeletion() || !elder.IsVisibleInTree()) return false;
        var home = _zoneInstances["house_old_pc"];
        var p = home.ToLocal(elder.GlobalPosition);
        return home.IsAncestorOf(elder) && p.X > BabaiHousePlan.West && p.X < BabaiHousePlan.East
            && p.Z > BabaiHousePlan.Back && p.Z < BabaiHousePlan.Front && p.Y is > -.25f and < BabaiHousePlan.Headroom;
    }

    private bool CanInviteMansur()
    {
        if (_dominoesLayer is not null || !IsInsideTree() || IsQueuedForDeletion() || GetTree().Paused
            || _dominoesTarget is not { } target || !target.IsVisibleInTree()
            || _runtimeBridge is not { } bridge || !IsInstanceValid(bridge)
            || LifePlayer() is not { ModalOpen: false, VehicleControlled: false, IsClimbingLadder: false,
                HasPhotoBookGrip: false } player
            || _carryCoordinator is { HeldItem: not null } or { ActionInProgress: true }
            || !MansurIsHome() || !DominoesStoryReady(bridge)) return false;
        var feet = _zoneInstances["house_old_pc"].ToLocal(player.GlobalPosition);
        return feet.Y is > -.25f and < 1f && feet.Z > BabaiHousePlan.Back && feet.Z < BabaiHousePlan.ZalBack
            && player.GlobalPosition.DistanceSquaredTo(target.GlobalPosition) < 2.8f*2.8f;
    }

    private void OpenBabaiDominoes()
    {
        if (!CanInviteMansur() || _runtimeBridge is not { } bridge || bridge.SessionIdentity is not { } session
            || LifePlayer() is not { } player || bridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None
            || OtherDominoesModalOpen()) return;
        var layer = new CanvasLayer { Name = "BabaiDominoesLayer", Layer = 22, ProcessMode = ProcessModeEnum.Always };
        _dominoesLayer = layer;
        _dominoesBridge = bridge;
        _dominoesPlayer = player;
        _dominoesSession = session;
        _dominoesMouseMode = Input.MouseMode;
        bridge.PlayTimeBoundary += OnDominoesBoundary;
        // Like other modal readers, keep the play clock, save queue and
        // orderly shutdown running. SetModalOpen also requires a fresh E.
        player.SetModalOpen(true);
        void CloseThisBoard()
        {
            if (ReferenceEquals(_dominoesLayer,layer)) CloseBabaiDominoes();
        }
        try
        {
            AddChild(layer);
            var board = new BabaiDominoes { Name = "Board" };
            layer.AddChild(board);
            // The guard exists only for this match. Neither its moves nor a
            // pending computer turn can be projected into another session.
            layer.AddChild(new Act1FacilityPresentation
            {
                Name = "DominoesOwner",
                Tick = _ =>
                {
                    if (!IsInstanceValid(bridge) || !ReferenceEquals(bridge, _runtimeBridge)
                        || !ReferenceEquals(session,bridge.SessionIdentity) || !IsInstanceValid(player)
                        || !ReferenceEquals(player,LifePlayer()) || !player.UiModalOpen || player.SessionTransitionActive
                        || !IsInstanceValid(board) || !board.IsVisibleInTree()
                        || !MansurIsHome() || OtherDominoesModalOpen()) CloseThisBoard();
                },
                Detached = CloseThisBoard
            });
            var saved = DominoesDrafts.TryGetValue(session, out var draft) ? draft.Match : SavedDominoes(bridge);
            board.Start(match =>
            {
                // Only Esc and the table's Leave button arrive here. Loading,
                // replacement and teardown use CloseThisBoard directly.
                if (!ReferenceEquals(_dominoesLayer, layer)) return;
                if (IsInstanceValid(bridge) && ReferenceEquals(session, bridge.SessionIdentity)
                    && IsInstanceValid(player) && !player.SessionTransitionActive && !GetViewport().GuiDisableInput)
                    _ = RememberDominoesAsync(bridge, session, match);
                CloseThisBoard();
            }, saved);
        }
        catch
        {
            CloseThisBoard();
            throw;
        }
    }

    private static JsonElement SavedDominoes(RuntimeBridge bridge)
    {
        var props = bridge.SelectWorldProps();
        return props.TryGetProperty(DominoesKey, out var record) && record.ValueKind == JsonValueKind.Object
            && record.TryGetProperty("match", out var match) ? match : default;
    }

    private static async Task RememberDominoesAsync(RuntimeBridge bridge, object session, JsonElement match)
    {
        var draft = DominoesDrafts.GetValue(session, static _ => new PendingDominoes());
        draft.Match = match;
        if (draft.Writing) return;
        draft.Writing = true;
        try
        {
            // A quick return to the table can overtake a pending dispatch.
            // Serialize the latest revision only. Normal saves own disk I/O.
            while (IsInstanceValid(bridge) && bridge.IsInsideTree() && ReferenceEquals(session, bridge.SessionIdentity)
                && (bridge.CapturePlayTimeBlocks() & RuntimeBridge.PlayTimeBlock.Loading) == 0)
            {
                var current = draft.Match;
                var prior = SavedDominoes(bridge);
                if (prior.ValueKind != JsonValueKind.Object || !JsonElement.DeepEquals(prior, current))
                {
                    var change = new JsonObject { ["propId"] = DominoesKey, ["match"] = JsonSerializer.SerializeToNode(current) };
                    if (!await bridge.DispatchWorldPropsAsync(new JsonArray(change))) return;
                }
                if (!draft.Match.Equals(current)) continue;
                DominoesDrafts.Remove(session);
                return;
            }
        }
        catch (Exception error)
        {
            GD.PushWarning($"Dominoes retained for this session: {error.Message}");
        }
        finally { draft.Writing = false; }
    }

    private void OnDominoesBoundary(string boundary)
    {
        if (boundary == "load-start") CloseBabaiDominoes();
    }

    private bool OtherDominoesModalOpen()
    {
        var tree = GetTree();
        return GetViewport().GuiDisableInput || MainMenuUi.AnyUndismissed(tree)
            || tree.GetFirstNodeInGroup("act1_demo_root") is Act1DemoRoot { DemoEnded: true } or Act1DemoRoot { IntroVisible: true }
            || tree.GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
            || tree.GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true }
            || tree.GetFirstNodeInGroup("dialogue_ui") is DialogueUi { IsOpen: true }
            || tree.GetFirstNodeInGroup("document_ui") is DocumentUi { IsOpen: true }
            || tree.GetFirstNodeInGroup("bath_ignition_choice_ui") is BathIgnitionChoiceUi { IsOpen: true }
            || tree.GetFirstNodeInGroup("village_shop_ui")?.GetNodeOrNull<Control>("Screen") is { Visible: true }
            || tree.GetFirstNodeInGroup("journal_ui")?.GetNodeOrNull<Control>("Screen") is { Visible: true }
            || tree.GetFirstNodeInGroup("old_pc_ui")?.GetNodeOrNull<Control>("Screen") is { Visible: true };
    }

    private void CloseBabaiDominoes()
    {
        if (_dominoesLayer is not { } layer) return;
        var player = _dominoesPlayer;
        var bridge = _dominoesBridge;
        var session = _dominoesSession;
        _dominoesLayer = null;
        _dominoesPlayer = null;
        _dominoesBridge = null;
        _dominoesSession = null;
        if (bridge is not null && IsInstanceValid(bridge)) bridge.PlayTimeBoundary -= OnDominoesBoundary;
        if (IsInstanceValid(layer))
        {
            layer.Visible = false;
            if (!layer.IsQueuedForDeletion()) layer.QueueFree();
        }
        // Never recapture the pointer from another menu, a new player or
        // shutdown. The bridge still owns its transition gate during a load.
        if (!IsInsideTree() || bridge is null || !IsInstanceValid(bridge)
            || !ReferenceEquals(session,bridge.ProjectionSessionIdentity) || player is null || !IsInstanceValid(player)
            || !ReferenceEquals(player,GetTree().GetFirstNodeInGroup("player_controller"))
            || !player.UiModalOpen || OtherDominoesModalOpen()) return;
        player.SetModalOpen(false);
        Input.MouseMode = _dominoesMouseMode;
    }
}
