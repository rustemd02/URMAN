using Godot;
using Urman.Core.Capabilities.OldPc;

namespace Urman.Godot;

public partial class OldPcUi
{
    private OldPcMosaic _mosaic = null!;
    private void BuildMosaic(Control parent)
    {
        var tools = new HFlowContainer();
        parent.AddChild(tools);
        var status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _mosaic = new OldPcMosaic { Name = "Photo", SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new(360,180), FocusMode = Control.FocusModeEnum.All };
        parent.AddChild(_mosaic);
        parent.AddChild(status);
        _mosaic.Status = text => status.Text = text;
        _mosaic.Changed = MarkDesktopChanged;
        foreach (var level in new[] { 4, 8, 12, 16 })
            DesktopButton(tools, "Size"+level, $"{level} × {level*3/4}", () => _mosaic.Shuffle(level));
        var peek = DesktopButton(tools, "Peek", "Оригинал", () => {});
        peek.ButtonDown += () => _mosaic.Peek(true);
        peek.ButtonUp += () => _mosaic.Peek(false);
        DesktopButton(tools, "Wallpaper", "На рабочий стол", () =>
        {
            _desktop.CatWallpaper = !_desktop.CatWallpaper;
            ((OldPcWallpaper)_desktopBackground).SetPhoto(_desktop.CatWallpaper ? _mosaic.Photo : null);
            MarkDesktopChanged();
        }).TooltipText = "Сменить обои между двором и лугом";
    }
}

public partial class OldPcMosaic : Control
{
    internal Action<string>? Status;
    internal Action? Changed;
    private OldPcDesktopSnapshot _state = null!;
    private int _selected = -1;
    private bool _peek, _done;
    private Texture2D? _photo;
    internal Texture2D Photo => _photo ??= OldPcWallpaper.LoadPhoto("res://assets/textures/mansur_cat.png");
    private int Columns => (int)Math.Sqrt(_state.PhotoPieces.Length*4/3);
    private int Rows => Columns*3/4;

    internal void Restore(OldPcDesktopSnapshot state)
    {
        _state = state;
        _selected = -1;
        _peek = false;
        if (_state.PhotoPieces.Length == 0) Shuffle(4);
        else Refresh();
    }

    internal void Shuffle(int columns)
    {
        var tiles = Enumerable.Range(0, columns*columns*3/4).ToArray();
        Random.Shared.Shuffle(tiles);
        _state.PhotoPieces = tiles;
        _state.PhotoMoves = 0;
        _selected = -1;
        Refresh();
        Changed?.Invoke();
    }

    private void Refresh()
    {
        int correct = _state.PhotoPieces.Where((piece,index) => piece == index).Count();
        _done = correct == _state.PhotoPieces.Length;
        Status?.Invoke(_done
            ? $"Собрано за {_state.PhotoMoves} ходов. На обороте карандашом — «За яблоками следит. За сметаной больше не прошу»."
            : $"На месте {correct} из {_state.PhotoPieces.Length}   •   Ходов {_state.PhotoMoves}   •   Выберите две части, чтобы поменять их местами. Удерживайте «Оригинал» для сверки.");
        QueueRedraw();
    }

    public override void _Ready() => Resized += QueueRedraw;
    internal void Peek(bool value) { _peek = value; QueueRedraw(); }

    private Rect2 Frame()
    {
        var size = Photo.GetSize();
        size *= Math.Min(Size.X/size.X,Size.Y/size.Y);
        return new Rect2((Size-size)*.5f,size);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (_done || _peek || e is not InputEventMouseButton { Pressed:true, ButtonIndex:MouseButton.Left } mouse) return;
        var frame = Frame();
        if (!frame.HasPoint(mouse.Position)) return;
        var ratio = (mouse.Position-frame.Position)/frame.Size;
        int cell = (int)(ratio.Y*Rows)*Columns + (int)(ratio.X*Columns);
        if (_selected < 0) _selected = cell;
        else
        {
            if (_selected != cell)
            {
                var tiles = _state.PhotoPieces;
                (tiles[_selected],tiles[cell]) = (tiles[cell],tiles[_selected]);
                _state.PhotoMoves++;
                Changed?.Invoke();
            }
            _selected = -1;
        }
        Refresh();
        AcceptEvent();
    }

    public override void _Draw()
    {
        if (_state == null) return;
        DrawRect(new Rect2(Vector2.Zero,Size),new Color("242834"));
        var frame = Frame();
        if (_peek || _done) { DrawTextureRect(Photo,frame,false); return; }
        var grid = new Vector2(Columns,Rows);
        var src = Photo.GetSize()/grid;
        var dst = frame.Size/grid;
        Vector2 At(int index) => new(index%Columns,index/Columns);
        for (int i=0;i<_state.PhotoPieces.Length;i++)
        {
            var tile = new Rect2(frame.Position+At(i)*dst,dst);
            DrawTextureRectRegion(Photo,tile.Grow(-1),new Rect2(At(_state.PhotoPieces[i])*src,src));
            if (i==_selected) DrawRect(tile.Grow(-2),new Color("fff83d"),false,4);
        }
    }
}
