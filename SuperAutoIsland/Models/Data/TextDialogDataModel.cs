using SuperAutoIsland.Shared;

namespace SuperAutoIsland.Models.Data;

public class TextDialogDataModel
{
    public string Header { get; set; } = DialogDefaults.TextHeader;
    public string Message { get; set; } = DialogDefaults.TextMessage;
    public string DefaultText { get; set; } = DialogDefaults.TextDefaultText;
    public string OkText { get; set; } = "确定";
    public string CancelText { get; set; } = "取消";
    public bool Topmost { get; set; } = false;
    public bool CountdownEnabled { get; set; } = true;
    public double CountdownTime { get; set; } = 5;
}