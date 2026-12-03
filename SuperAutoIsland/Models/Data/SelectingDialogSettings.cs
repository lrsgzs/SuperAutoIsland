using SuperAutoIsland.Enums;
using SuperAutoIsland.Shared;

namespace SuperAutoIsland.Models.Data;

public class SelectingDialogSettings
{
    public string Header { get; set; } = DialogDefaults.SelectingHeader;
    public string Message { get; set; } = DialogDefaults.SelectingMessage;
    public Dictionary<string, string> Items { get; set; } = [];
    public string Default { get; set; } = DialogDefaults.SelectingDefault;

    public bool Topmost { get; set; } = false;
    public bool CountdownEnabled { get; set; } = true;
    public SelectingCountdownMode CountdownMode { get; set; } = SelectingCountdownMode.Enable;
    public double CountdownTime { get; set; } = 5;
}