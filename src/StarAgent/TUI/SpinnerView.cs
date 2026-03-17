using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using TgSpinnerView = Terminal.Gui.Views.SpinnerView;

namespace StarAgent.TUI;

/// <summary>
/// 封装 Terminal.Gui 内置 SpinnerView，添加附带文字标签的加载动画。
/// </summary>
internal sealed class AgentSpinnerView : View, IDisposable
{
    private readonly TgSpinnerView _spinner;
    private readonly Label _label;

    public AgentSpinnerView()
    {
        Height = 1;
        Width = Dim.Fill();
        CanFocus = false;
        Visible = false;

        _spinner = new TgSpinnerView
        {
            X = 0,
            Y = 0,
            Width = 2,
            Height = 1,
            AutoSpin = true
        };

        _label = new Label
        {
            X = 2,
            Y = 0,
            Width = Dim.Fill(),
            Height = 1
        };

        Add(_spinner, _label);
    }

    public void Start(string text)
    {
        _label.Text = text;
        Visible = true;
    }

    public void Stop()
    {
        Visible = false;
    }

    public new void Dispose()
    {
        base.Dispose();
    }
}
