using Avalonia.Controls;
using Avalonia.Layout;

namespace Tallgrass.App;

/// <summary>LF3-7: a fold. A ghost button shows the title with an arrow; the rows sit under it once it is opened. Closed by default,
/// so a dialog leads with the few facts a player needs and keeps the detail one click away.</summary>
internal sealed class FoldPanel : StackPanel
{
    private readonly string _title;
    private readonly Button _header;
    private readonly StackPanel _body = new() { Spacing = 8, IsVisible = false };

    public FoldPanel(string title, params Control[] rows)
    {
        _title = title;
        Spacing = 8;
        // V142-6: the sm pill (32 px, label centred since V200-13) -a 44 px box with no label correction sat its title 11 px high and left
        // about 50 px of empty card under a closed fold (review v1.41 minor 3).
        _header = new Button { HorizontalAlignment = HorizontalAlignment.Left, Name = "FoldHeader", Margin = new Avalonia.Thickness(-12, 0, 0, 0) };
        _header.Classes.Add("ghost");
        _header.Classes.Add("sm");
        Avalonia.Automation.AutomationProperties.SetName(_header, title);
        _header.Click += (_, _) => Toggle();
        foreach (var row in rows)
        {
            _body.Children.Add(row);
        }

        Children.Add(_header);
        Children.Add(_body);
        Refresh();
    }

    public bool IsOpen => _body.IsVisible;

    public string Title => _title;

    public void Toggle()
    {
        _body.IsVisible = !_body.IsVisible;
        Refresh();
    }

    private void Refresh() => _header.Content = (IsOpen ? "▾ " : "▸ ") + _title;
}
