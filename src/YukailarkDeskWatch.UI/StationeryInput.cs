using Microsoft.Xna.Framework.Input;
using StationeryUI.Canvas;
using StationeryUI.Controls;

namespace YukailarkDeskWatch.UI;

public sealed class WatchButton(string id, IconButtonModel model, string label, Action click, bool isCheckbox = false)
{
    public string Id { get; } = id;
    public IconButtonModel Model { get; } = model;
    public string Label { get; set; } = label;
    public Action Click { get; } = click;
    public bool IsCheckbox { get; } = isCheckbox;
    public bool IsVisible { get; set; } = true;
}

/// <summary>Shares StationeryUI hit models between drawing and input. Inactive and
/// reactivation frames only synchronize input, preventing clicks through other windows.</summary>
public sealed class StationeryInput
{
    private bool wasActive;
    private bool previousDown;
    private KeyboardState previousKeys;
    private int focus = -1;

    public void Update(IReadOnlyList<WatchButton> buttons, bool active, ScreenPoint pointer, bool down, KeyboardState keys)
    {
        if (!active || !wasActive)
        {
            foreach (var button in buttons) button.Model.ClearPointerState();
            previousDown = down;
            previousKeys = keys;
            wasActive = active;
            return;
        }
        foreach (var button in buttons) button.Model.UpdatePointer(pointer);
        if (down && !previousDown)
        {
            for (int index = 0; index < buttons.Count; index++)
                if (buttons[index].Model.Press(pointer)) focus = index;
        }
        if (!down && previousDown)
        {
            WatchButton? clicked = null;
            foreach (var button in buttons)
                if (button.Model.Release(pointer)) clicked = button;
            clicked?.Click();
        }
        if (Pressed(Keys.Tab))
        {
            int direction = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift) ? -1 : 1;
            if (focus < 0 && direction < 0) focus = 0;
            for (int count = 0; count < buttons.Count; count++)
            {
                focus = (focus + direction + buttons.Count) % buttons.Count;
                if (buttons[focus].Model.IsEnabled) break;
            }
        }
        for (int index = 0; index < buttons.Count; index++) buttons[index].Model.IsFocused = focus == index;
        if ((Pressed(Keys.Enter) || Pressed(Keys.Space)) && focus >= 0 && focus < buttons.Count && buttons[focus].Model.IsEnabled)
            buttons[focus].Click();
        previousDown = down;
        previousKeys = keys;
        wasActive = true;
        bool Pressed(Keys key) => keys.IsKeyDown(key) && previousKeys.IsKeyUp(key);
    }
}
