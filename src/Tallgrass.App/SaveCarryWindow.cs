using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V12-5: "Bring your save across?" when a hack update's author has not said old saves work (or has said they do
/// not). The old version's save is backed up and stays with the old version either way. Closes true to copy the save.
/// Looks like every dialog (V115-13e, <see cref="DialogShell"/>).</summary>
internal sealed class SaveCarryWindow : Window
{
    internal SaveCarryWindow(SaveVerdict verdict, string why)
    {
        Title = "Bring your save across?";
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 480);

        var risk = verdict == SaveVerdict.Incompatible
            ? "Copying it anyway can crash the game or damage that copy of the save."
            : "It may work, or the game may crash or misbehave with it.";
        var text = Ui.Text($"{why} {risk} Your save is backed up and stays with the old version either way, and you can roll back at any time.");
        text.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var copy = DialogShell.Primary("Copy my save across", isDefault: false);
        var fresh = DialogShell.Ghost("Start the new version fresh");
        fresh.IsDefault = true;
        copy.Click += (_, _) => Close(true);
        fresh.Click += (_, _) => Close(false);

        Content = DialogShell.Build("FloppyDisk", "Bring your save across?", text, [copy, fresh]);
    }
}
