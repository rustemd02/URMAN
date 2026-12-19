using Godot;

namespace Urman.Godot;

public partial class Act1DemoRoot
{
    // URMAN_START=newgame: the real campaign start, exactly as the menu's «Новая игра» does it.
    private async void DevNewGameBoot()
    {
        if (System.Environment.GetEnvironmentVariable("URMAN_START") != "newgame") return;
        for (var frame = 0; frame < 3600 && IsInsideTree(); frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (_mainMenu is null && _playerSessionSelected) return;
            if (!MainMenuVisible || _main is null || _player is null || _menuBusy
                || _mainMenu is not { IsSaveLookupPending: false }) continue;
            GD.Print("dev-quick-start: newgame");
            await OnMenuStartSessionAsync(startNewGame: true);
        }
    }

    // URMAN_SHOT_DIR=<dir> [URMAN_SHOT_EVERY=sec] [URMAN_SHOT_SECONDS=sec]: once a session has
    // started, save a still of the whole game view on a timer and quit at the end. Development only.
    private async void DevTimedShotsBoot()
    {
        var dir = System.Environment.GetEnvironmentVariable("URMAN_SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        float Number(string name, float fallback) => float.TryParse(System.Environment.GetEnvironmentVariable(name),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : fallback;
        var every = Number("URMAN_SHOT_EVERY", 2f);
        var total = Number("URMAN_SHOT_SECONDS", 90f);
        System.IO.Directory.CreateDirectory(dir);
        // macOS stops drawing a covered window, and a capture of it repeats one stale frame.
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop, true);
        while (IsInsideTree() && !_playerSessionSelected) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var index = 0;
        for (var elapsed = 0f; elapsed < total && IsInsideTree(); elapsed += every)
        {
            await ToSignal(GetTree().CreateTimer(every), SceneTreeTimer.SignalName.Timeout);
            if (!IsInsideTree()) return;
            // A covered Metal window can keep the last drawable for the entire shot sequence.
            if (OS.GetName() == "macOS") RenderingServer.ForceDraw(false);
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/s{index++:000}.png");
        }
        RequestOrderlyShutdown();
    }

    private bool _changingVillage;

    private bool DevQuickKey(InputEvent inputEvent)
    {
        if (inputEvent is not InputEventKey { Pressed: true, Echo: false } key
            || key.AltPressed || key.CtrlPressed || key.MetaPressed || key.ShiftPressed
            || key.Keycode is not (Key.F5 or Key.F6) || !_playerSessionSelected || MainMenuVisible
            || _main is not { CanChangeVillageLook: true }
            || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true }
            || InputBindingService.FindKeyboardConflicts(key.Keycode, "").Count != 0)
            return false;
        GetViewport().SetInputAsHandled();
        if (_pauseMenu?.IsOpen == true) _pauseMenu.Resume();
        ChangeVillageLook(key.Keycode == Key.F5 ? null : VillageSeason.Scene switch
        {
            VillageSeason.Setting.Winter => VillageSeason.Setting.Still,
            VillageSeason.Setting.Still => VillageSeason.Setting.Tea,
            VillageSeason.Setting.Tea => VillageSeason.Setting.Lanterns,
            _ => VillageSeason.Setting.Winter
        });
        return true;
    }

    private async void ChangeVillageLook(VillageSeason.Setting? season)
    {
        if (_changingVillage || _menuBusy || _orderlyShutdownRequested || _main is not { } main
            || _bridge is not { } bridge || _player is not { ModalOpen: false, SessionTransitionActive: false } player)
            return;
        if (!await main.ExpandStreetAsync() || main.ConnectedWorld is not { } world)
        {
            player.NotifyTraversal("Вернитесь в деревню, чтобы изменить освещение и сезон.");
            return;
        }
        if (season is null)
        {
            VillageSeason.Light = VillageSeason.IsNight(world.ActiveZoneId == "kara_urman_night")
                ? VillageSeason.Lighting.Day : VillageSeason.Lighting.Night;
            world.SetActiveLogicalZone(world.ActiveZoneId);
            player.NotifyTraversal(VillageSeason.Night ? "Ночь" : "День");
            return;
        }
        if (player.VehicleControlled || GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator { HeldItem: not null })
        {
            player.NotifyTraversal("Для смены сезона выйдите из транспорта и освободите руки.");
            return;
        }
        _changingVillage = true;
        player.SetSessionTransition(true);
        var screen = LoadingScreenUi.Show(this, "Смена сезона", "Готовим деревню");
        try
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (_orderlyShutdownRequested || main.ConnectedWorld != world) return;
            VillageSeason.Scene = season.Value;
            await main.RebuildSeasonAsync(bridge, player);
            player.NotifyTraversal(VillageSeason.Scene switch
            {
                VillageSeason.Setting.Still => "Лето · Тишина",
                VillageSeason.Setting.Tea => "Лето · Чаепитие",
                VillageSeason.Setting.Lanterns => "Осенняя ярмарка",
                _ => "Зима"
            });
        }
        catch (System.Exception error)
        {
            GD.PushError($"Season change failed: {error}");
            if (IsInstanceValid(player)) player.NotifyTraversal("Не удалось сменить сезон.");
        }
        finally
        {
            if (IsInstanceValid(screen)) screen.Hide();
            if (IsInstanceValid(player)) player.SetSessionTransition(bridge.NeedsPhysicalRecovery);
            _changingVillage = false;
        }
    }
}
