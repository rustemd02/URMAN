using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

/// <summary>
/// Presentation-only accessibility contract. Runtime state and narrative data
/// never depend on these settings; Godot UI owners consume the same snapshot
/// that SaveGameV3 persists.
/// </summary>
public interface IAccessibilitySettingsTarget
{
    void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings);
}

public static class AccessibilityPresentation
{
    public const string TargetGroup = "accessibility_target";

    /// <summary>
    /// VIS-047: how fast a seated carry grip may follow the body, in seconds of
    /// easing. Ordinary walking bobs the camera, so the grip settles over a few
    /// frames instead of snapping against the coat every tick. In the reduced-motion
    /// mode the camera is already steady, so the grip is placed at once and held:
    /// easing there would make the log creep toward the body frame by frame and the
    /// carried pose would never come to rest. The eased mode never moves the item
    /// more than one frame's travel, so a step or a doorway cannot lurch it.
    /// </summary>
    public static float CarryGripSettleSeconds(bool reducedMotion) => reducedMotion ? 0f : .12f;

    /// <summary>VIS-047: the gap a held thing must close to read as held, in metres.</summary>
    public const float CarryGripContactTolerance = .010f;

    public static void ApplyToTree(SceneTree tree, AccessibilitySettingsSnapshot settings)
    {
        foreach (var node in tree.GetNodesInGroup(TargetGroup))
        {
            if (node is IAccessibilitySettingsTarget target)
            {
                target.ApplyAccessibilitySettings(settings);
            }
        }
    }

    public static void ApplyToControl(Control root, AccessibilitySettingsSnapshot settings)
    {
        // Scale the text metrics instead of transforming the whole layout.
        // A transformed container grows from its pivot and can push fixed
        // panels, buttons and scrollbars outside a 720p viewport.
        root.Scale = Vector2.One;
        root.SetMeta("accessibilityTextScale", settings.TextScale);
        root.SetMeta("accessibilityHighContrast", settings.HighContrast);
        root.SetMeta("accessibilityReducedMotion", settings.ReducedMotion);

        // ACT1-UI.1: a screen without its own scene theme takes the shared
        // theme; high contrast swaps the whole theme instead of recolouring
        // nodes one by one, so type variations keep their own colours.
        if (root.Theme is null || UrmanUiTheme.IsShared(root.Theme)) root.Theme = UrmanUiTheme.For(settings);
        if (UsesSharedTheme(root))
        {
            ApplyThemedText(root, settings);
            return;
        }

        foreach (var node in root.FindChildren("*", "Control", recursive: true, owned: false))
        {
            if (node is Label label)
            {
                ApplyFontScale(label, "font_size", (float)settings.TextScale, 16);
                label.AddThemeColorOverride("font_color", settings.HighContrast ? Colors.White : new Color("e5dbc7"));
                label.AddThemeColorOverride("font_shadow_color", Colors.Black);
                label.AddThemeConstantOverride("shadow_offset_x", settings.HighContrast ? 3 : 2);
                label.AddThemeConstantOverride("shadow_offset_y", settings.HighContrast ? 3 : 2);
            }
            else if (node is RichTextLabel richText)
            {
                ApplyFontScale(richText, "normal_font_size", (float)settings.TextScale, 18);
                richText.AddThemeColorOverride("default_color", settings.HighContrast ? Colors.White : new Color("e5dbc7"));
            }
            else if (node is ItemList itemList)
            {
                // ItemList draws focus over its rows; keep only the outline.
                if (itemList.GetThemeStylebox("focus") is StyleBoxFlat { DrawCenter: true } focus)
                {
                    var outline = (StyleBoxFlat)focus.Duplicate();
                    outline.DrawCenter = false;
                    itemList.AddThemeStyleboxOverride("focus", outline);
                }
                ApplyFontScale(itemList, "font_size", (float)settings.TextScale, 18);
                itemList.AddThemeColorOverride("font_color", settings.HighContrast ? Colors.White : new Color("e5dbc7"));
                itemList.AddThemeColorOverride("font_selected_color", settings.HighContrast ? Colors.White : new Color("f0c46b"));
            }
            else if (node is LineEdit lineEdit)
            {
                ApplyFontScale(lineEdit, "font_size", (float)settings.TextScale, 18);
            }
            else if (node is BaseButton button)
            {
                ApplyFontScale(button, "font_size", (float)settings.TextScale, 18);
                var color = settings.HighContrast ? Colors.White : new Color("e5dbc7");
                button.AddThemeColorOverride("font_color", color);
                button.AddThemeColorOverride("font_hover_color", Colors.White);
                button.AddThemeColorOverride("font_pressed_color", Colors.White);
                button.AddThemeColorOverride("font_focus_color", Colors.White);
                button.AddThemeColorOverride("font_disabled_color", new Color(1, 1, 1, 0.62f));
                button.AddThemeColorOverride("font_outline_color", Colors.Black);
                button.AddThemeConstantOverride("outline_size", settings.HighContrast ? 3 : 2);
            }
        }
    }

    private static bool UsesSharedTheme(Control control)
    {
        for (Node? node = control; node is not null; node = node.GetParent())
        {
            if (node is Control { Theme: { } theme }) return UrmanUiTheme.IsShared(theme);
        }
        return false;
    }

    /// <summary>Text under the shared theme: only the size follows the player's
    /// scale; colour, outline and shadow come from the theme or its variation.</summary>
    private static void ApplyThemedText(Control root, AccessibilitySettingsSnapshot settings)
    {
        var scale = (float)settings.TextScale;
        foreach (var node in root.FindChildren("*", "Control", recursive: true, owned: false).Prepend(root))
        {
            switch (node)
            {
                case RichTextLabel richText:
                    ApplyFontScale(richText, "normal_font_size", scale, UrmanUiTheme.Size.Body);
                    ApplyFontScale(richText, "bold_font_size", scale, UrmanUiTheme.Size.Body);
                    ApplyFontScale(richText, "italics_font_size", scale, UrmanUiTheme.Size.Body);
                    break;
                case Label or LineEdit or TextEdit or ItemList or TabBar:
                    ApplyFontScale((Control)node, "font_size", scale, UrmanUiTheme.Size.Body);
                    break;
                case BaseButton button:
                    ApplyFontScale(button, "font_size", scale, UrmanUiTheme.Size.Button);
                    if (button is Button plain) UrmanUiTheme.BindFocusAsHover(plain);
                    if (button is OptionButton options)
                        options.GetPopup().AddThemeFontSizeOverride("font_size",
                            Mathf.RoundToInt(UrmanUiTheme.Size.WorldPrompt * Mathf.Clamp(scale, 0.8f, 1.6f)));
                    break;
            }
        }
    }

    private static void ApplyFontScale(Control control, string property, float scale, int fallback)
    {
        var metaName = $"accessibilityBase_{property}";
        if (!control.HasMeta(metaName))
        {
            var themeSize = control.GetThemeFontSize(property);
            control.SetMeta(metaName, themeSize > 0 ? themeSize : fallback);
        }

        control.AddThemeFontSizeOverride(property,
            Mathf.RoundToInt(control.GetMeta(metaName).AsInt32() * Mathf.Clamp(scale, 0.8f, 1.6f)));
    }

}
