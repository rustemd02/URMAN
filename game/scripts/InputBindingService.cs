using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public static class InputBindingService
{
    public static readonly string[] RemappableActions =
    [
        "move_forward",
        "move_backward",
        "move_left",
        "move_right",
        "look_left",
        "look_right",
        "look_up",
        "look_down",
        "interact",
        "crouch",
        "jump",
        "sprint",
        "carry_rotate",
        "carry_place",
        "carry_use",
        "radio_station",
        "vehicle_high_beam",
        "vehicle_wipers",
        "journal",
        "inventory",
        "map",
        "pause",
        "skip_prologue",
        "quick_save",
        "quick_load"
    ];

    private static IReadOnlyList<InputBindingSnapshot>? _defaults;

    // ActionHint runs every frame from the interaction prompt while a target is
    // focused, and InputMap.ActionGetEvents hands out a fresh native array each call
    // before a LINQ scan. The text depends only on the bound events, the device kind
    // and the action, and every mutation of those events happens in this file, so the
    // cache is dropped from each of those five call sites.
    private static readonly Dictionary<(string Action, bool Gamepad), string> _hintCache = new();
    private static void MarkBindingsChanged() => _hintCache.Clear();

    /// <summary>
    /// UIUX-008: capture the pristine project-default bindings once, before
    /// any rebind or saved-settings apply can mutate the input map.
    /// </summary>
    public static void InitializeDefaults() => _defaults ??= Capture();

    public static IReadOnlyList<InputBindingSnapshot> Capture() => RemappableActions
        .Select(CaptureAction)
        .ToArray();

    public static string ActionHint(string action, bool gamepad)
    {
        if (_hintCache.TryGetValue((action, gamepad), out var cached)) return cached;
        var text = ComputeActionHint(action, gamepad);
        _hintCache[(action, gamepad)] = text;
        return text;
    }

    private static string ComputeActionHint(string action, bool gamepad)
    {
        if (!InputMap.HasAction(action)) return "[—]";
        var events = InputMap.ActionGetEvents(action);
        if (gamepad)
        {
            var button = events.OfType<InputEventJoypadButton>().FirstOrDefault();
            if (button is not null)
            {
                var label = button.ButtonIndex switch
                {
                    JoyButton.A or JoyButton.B or JoyButton.X or JoyButton.Y => button.ButtonIndex.ToString(),
                    JoyButton.LeftShoulder => "LB", JoyButton.RightShoulder => "RB",
                    JoyButton.LeftStick => "L3", JoyButton.RightStick => "R3",
                    JoyButton.DpadUp => "Крестовина ↑", JoyButton.DpadDown => "Крестовина ↓",
                    JoyButton.DpadLeft => "Крестовина ←", JoyButton.DpadRight => "Крестовина →",
                    JoyButton.Start => "Menu", JoyButton.Back => "View", JoyButton.Guide => "Главная",
                    JoyButton.Touchpad => "Тачпад",
                    JoyButton.Paddle1 => "P1", JoyButton.Paddle2 => "P2",
                    JoyButton.Paddle3 => "P3", JoyButton.Paddle4 => "P4",
                    _ => $"Кнопка {(int)button.ButtonIndex + 1}"
                };
                return $"[{label}]";
            }
            var axis = events.OfType<InputEventJoypadMotion>().FirstOrDefault();
            // Some profiles have no free controller button left. Show the
            // actual keyboard alternative rather than an unusable device name.
            if (axis is null) return ActionHint(action, false);
            return axis.Axis switch
            {
                JoyAxis.LeftX => axis.AxisValue < 0 ? "[Левый стик ←]" : "[Левый стик →]",
                JoyAxis.LeftY => axis.AxisValue < 0 ? "[Левый стик ↑]" : "[Левый стик ↓]",
                JoyAxis.RightX => axis.AxisValue < 0 ? "[Правый стик ←]" : "[Правый стик →]",
                JoyAxis.RightY => axis.AxisValue < 0 ? "[Правый стик ↑]" : "[Правый стик ↓]",
                _ => $"[{axis.Axis} {(axis.AxisValue < 0 ? "−" : "+")}]"
            };
        }
        var key = events.OfType<InputEventKey>().FirstOrDefault();
        return key is null ? "[Key]" : $"[{OS.GetKeycodeString(key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode)}]";
    }

    public static void Apply(IEnumerable<InputBindingSnapshot> bindings)
    {
        InitializeDefaults();
        var byAction = bindings.ToDictionary(binding => binding.Action, StringComparer.Ordinal);
        foreach (var action in RemappableActions)
        {
            if (!byAction.TryGetValue(action, out var binding))
            {
                if (!action.StartsWith("look_", StringComparison.Ordinal)
                    && action is not ("vehicle_high_beam" or "vehicle_wipers")) continue;
                // Use the project default, never another slot's remap. A legacy
                // profile may already use arrows to walk or L for the brake.
                binding = _defaults!.First(item => item.Action == action);
                if (byAction.Values.Any(item => item.KeyboardPhysicalKeycode == binding.KeyboardPhysicalKeycode))
                {
                    var preferred = action switch
                    {
                        "look_left" => Key.Kp4, "look_right" => Key.Kp6,
                        "look_up" => Key.Kp8, "look_down" => Key.Kp2,
                        "vehicle_high_beam" => Key.U, _ => Key.P
                    };
                    Key[] candidates = [preferred, Key.Y, Key.O, Key.N, Key.Kp1, Key.Kp3, Key.Kp5, Key.Kp0];
                    var fallback = candidates.FirstOrDefault(key =>
                        !byAction.Values.Any(item => item.KeyboardPhysicalKeycode == (long)key));
                    if (fallback != Key.None) binding = binding with { KeyboardPhysicalKeycode = (long)fallback };
                }
                if (binding.GamepadButton is { } preferredButton &&
                    byAction.Values.Any(item => item.GamepadButton == preferredButton))
                {
                    // A player's existing brake or exit always takes priority
                    // over the newly introduced accessory's factory button.
                    JoyButton[] directions = [JoyButton.DpadLeft, JoyButton.DpadUp, JoyButton.DpadDown, JoyButton.DpadRight];
                    var free = directions.FirstOrDefault(button =>
                        !byAction.Values.Any(item => item.GamepadButton == (int)button), JoyButton.Invalid);
                    binding = binding with { GamepadButton = free == JoyButton.Invalid ? null : (int)free };
                }
                if (binding.GamepadAxis is { } lookAxis && byAction.Values.Any(item =>
                        item.GamepadAxis == lookAxis && item.GamepadAxisSign == binding.GamepadAxisSign))
                    binding = binding with { GamepadAxis = null, GamepadAxisSign = null };
                byAction[action] = binding;
            }

            RebindKeyboard(action, (Key)binding.KeyboardPhysicalKeycode);
            ClearGamepadEvents(action);
            if (binding.GamepadButton is { } button)
            {
                AddGamepadButton(action, (JoyButton)button);
            }
            if (binding.GamepadAxis is { } axis && binding.GamepadAxisSign is { } sign)
            {
                AddGamepadAxis(action, axis, (float)sign);
            }
        }
    }

    /// <summary>
    /// UIUX-008: remappable actions already bound to the same physical key
    /// (excluding the action being rebound). Empty means no conflict.
    /// </summary>
    public static IReadOnlyList<string> FindKeyboardConflicts(Key physicalKeycode, string excludingAction)
    {
        InitializeDefaults();
        return RemappableActions
            .Where(action => !string.Equals(action, excludingAction, StringComparison.Ordinal))
            .Where(action => InputMap.ActionGetEvents(action)
                .OfType<InputEventKey>()
                .Any(keyEvent => keyEvent.PhysicalKeycode == physicalKeycode))
            .ToArray();
    }

    /// <summary>UIUX-008: restore the pristine project-default bindings.</summary>
    public static void RestoreDefaults()
    {
        _defaults ??= Capture();
        Apply(_defaults);
    }

    public static void RebindKeyboard(string action, Key physicalKeycode)
    {
        RequireAction(action);
        foreach (var inputEvent in InputMap.ActionGetEvents(action).OfType<InputEventKey>().ToArray())
        {
            InputMap.ActionEraseEvent(action, inputEvent);
        }

        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = physicalKeycode });
        MarkBindingsChanged();
    }

    public static void RebindGamepad(string action, JoyButton button)
    {
        RequireAction(action);
        ClearGamepadEvents(action);
        AddGamepadButton(action, button);
    }

    public static void RebindGamepadAxis(string action, int axis, float sign)
    {
        RequireAction(action);
        if (axis is < 0 or > 7 || Math.Abs(Math.Abs(sign) - 1f) > 0.0001f)
        {
            throw new ArgumentOutOfRangeException(nameof(axis), "A gamepad axis must be 0..7 with a sign of -1 or 1.");
        }

        ClearGamepadEvents(action);
        AddGamepadAxis(action, axis, sign);
    }

    public static string Label(string action)
    {
        var binding = CaptureAction(action);
        var keyboard = OS.GetKeycodeString((Key)binding.KeyboardPhysicalKeycode);
        return binding.GamepadButton is not null || binding.GamepadAxis is not null
            ? $"{keyboard} / {ActionHint(action, true).Trim('[', ']')}"
            : keyboard;
    }

    private static InputBindingSnapshot CaptureAction(string action)
    {
        RequireAction(action);
        var events = InputMap.ActionGetEvents(action);
        var keyboard = events.OfType<InputEventKey>().FirstOrDefault()
            ?? throw new InvalidOperationException($"Input action {action} has no keyboard binding.");
        var gamepad = events.OfType<InputEventJoypadButton>().FirstOrDefault();
        var axis = events.OfType<InputEventJoypadMotion>().FirstOrDefault();
        return new(
            action,
            (long)keyboard.PhysicalKeycode,
            gamepad is null ? null : (int)gamepad.ButtonIndex,
            axis is null ? null : (int)axis.Axis,
            axis is null ? null : Math.Sign(axis.AxisValue));
    }

    private static void ClearGamepadEvents(string action)
    {
        foreach (var inputEvent in InputMap.ActionGetEvents(action)
                     .Where(inputEvent => inputEvent is InputEventJoypadButton or InputEventJoypadMotion)
                     .ToArray())
        {
            InputMap.ActionEraseEvent(action, inputEvent);
        }
        MarkBindingsChanged();
    }

    private static void AddGamepadButton(string action, JoyButton button)
    {
        InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button });
        MarkBindingsChanged();
    }

    private static void AddGamepadAxis(string action, int axis, float sign)
    {
        InputMap.ActionAddEvent(action, new InputEventJoypadMotion
        {
            Axis = (JoyAxis)axis,
            AxisValue = sign
        });
        MarkBindingsChanged();
    }

    private static void RequireAction(string action)
    {
        if (!RemappableActions.Contains(action, StringComparer.Ordinal) || !InputMap.HasAction(action))
        {
            throw new KeyNotFoundException($"Unknown remappable input action {action}.");
        }
    }
}
