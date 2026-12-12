using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

// The host owns the modal, cursor and session. Only a deliberate departure
// hands the host a copy of the game at the family table.
internal partial class BabaiDominoes : Control, IAccessibilitySettingsTarget
{
    private const int TargetScore = 100;
    private readonly record struct Bone(int A, int B)
    {
        public int Points => A + B;
        public int OpeningRank => A == B ? 100 + A : Points * 7 + B;
        public bool Fits(int end) => A == end || B == end;
        public Bone Reversed => new(B, A);
        public override string ToString() => $"{A}–{B}";
    }

    [Flags] private enum Ends { None = 0, First = 1, Last = 2, Both = First | Last }
    private readonly List<Bone> _mine = [], _his = [], _stock = [], _line = [];
    private readonly RandomNumberGenerator _random = new();
    private Bone _opening;
    private int _myScore, _hisScore, _round, _passes, _selected;
    private bool _babai, _finished, _choosing, _first, _rules;
    private string _message = "", _result = "";
    private float _thinkTime, _settle;
    private int _landing;
    private Action<JsonElement>? _close;
    private AudioStreamPlayer? _sound;
    private AccessibilitySettingsSnapshot _settings = AccessibilitySettingsSnapshot.Default;
    private bool MatchOver => _myScore >= TargetScore || _hisScore >= TargetScore;
    private bool MyTurn => !_finished && !_babai;
    private bool NeedDrawOrPass => MyTurn && _selected < 0;

    internal void Start(Action<JsonElement> close, JsonElement saved)
    {
        _close = close;
        ProcessMode = ProcessModeEnum.Always;
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        GrabFocus();
        Resized += QueueRedraw;
        AddToGroup(AccessibilityPresentation.TargetGroup);
        ApplyAccessibilitySettings((GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)
            ?.Accessibility ?? AccessibilitySettingsSnapshot.Default);
        _sound = UiFoley.Attach(this);
        _random.Randomize();
        if (!TryResume(saved))
        {
            _myScore = _hisScore = _round = 0;
            Deal();
        }
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _settings = settings;
        if (settings.ReducedMotion)
        {
            _settle = 0;
            if (!_babai || _finished) SetProcess(false);
        }
        QueueRedraw();
    }

    private void Deal()
    {
        if (MatchOver) _myScore = _hisScore = _round = 0;
        if (_round < int.MaxValue) _round++;
        _stock.Clear();
        for (int a = 0; a <= 6; a++)
        for (int b = a; b <= 6; b++)
            _stock.Add(new(a, b));
        for (int i = _stock.Count - 1; i > 0; i--)
        {
            int other = _random.RandiRange(0, i);
            (_stock[i], _stock[other]) = (_stock[other], _stock[i]);
        }
        StartDeal();
    }

    private void StartDeal()
    {
        _deal = _stock.Select(bone => bone.A * 7 + bone.B).ToArray();
        _moves.Clear();
        _startingMine = _myScore;
        _startingHis = _hisScore;
        _mine.Clear(); _his.Clear(); _line.Clear();
        for (int i = 0; i < 7; i++)
        {
            Take(_mine);
            Take(_his);
        }
        _opening = _mine.Concat(_his).MaxBy(bone => bone.OpeningRank);
        _babai = _his.Contains(_opening);
        _message = _opening.A == _opening.B ? $"Старший дубль  {_opening}" : $"Без дублей. Старшая кость  {_opening}";
        _finished = false;
        _passes = 0;
        _settle = 0;
        BeginTurn();
    }

    private Bone Take(List<Bone> hand)
    {
        var bone = _stock[^1];
        _stock.RemoveAt(_stock.Count - 1);
        hand.Add(bone);
        return bone;
    }

    // One legal-move rule for the player, the opponent and the draw button.
    // Equal ends are equivalent. Do not ask a redundant second question.
    private Ends Fits(Bone bone)
    {
        if (_line.Count == 0) return bone == _opening ? Ends.Last : Ends.None;
        int a = _line[0].A, b = _line[^1].B;
        var ends = bone.Fits(b) ? Ends.Last : Ends.None;
        if (a != b && bone.Fits(a)) ends |= Ends.First;
        return ends;
    }

    private void BeginTurn()
    {
        if (_replaying) return;
        _choosing = false;
        _selected = MyTurn ? _mine.FindIndex(bone => Fits(bone) != Ends.None) : -1;
        _thinkTime = _babai ? _random.RandfRange(.68f, 1.24f) : 0;
        _hover = default;
        MouseDefaultCursorShape = CursorShape.Arrow;
        SetProcess((_babai && !_finished) || _settle > 0);
        QueueRedraw();
    }

    private void Lay(int index, bool first)
    {
        var hand = _babai ? _his : _mine;
        var bone = hand[index];
        if ((Fits(bone) & (first ? Ends.First : Ends.Last)) == 0) return;
        _moves.Add(1 + index * 2 + (first ? 1 : 0));
        hand.RemoveAt(index);
        if (_line.Count != 0 && (first ? bone.B != _line[0].A : bone.A != _line[^1].B))
            bone = bone.Reversed;
        _landing = first ? 0 : _line.Count;
        _line.Insert(_landing, bone);
        _settle = _settings.ReducedMotion ? 0 : .17f;
        _passes = 0;
        Tap();
        _message = _babai ? $"Бабай положил  {bone}" : $"Вы положили  {bone}";
        if (hand.Count == 0) { FinishRound(); return; }
        _babai = !_babai;
        BeginTurn();
    }

    private void DrawOrPass()
    {
        var hand = _babai ? _his : _mine;
        if (hand.Any(bone => Fits(bone) != Ends.None)) return;
        _moves.Add(0);
        if (_stock.Count > 0)
        {
            var bone = Take(hand);
            _message = _babai ? "Бабай берёт из базара" : $"Из базара вам досталась  {bone}";
            Tap(quiet: true);
            BeginTurn();
            if (_babai && !_replaying) _thinkTime = _random.RandfRange(.34f, .58f);
            return;
        }
        if (++_passes == 2) { FinishRound(); return; }
        _message = _babai ? "Бабай пасует" : "Вы пропустили ход";
        _babai = !_babai;
        BeginTurn();
    }

    private void FinishRound()
    {
        _finished = true;
        int mine = _mine.Sum(bone => bone.Points), his = _his.Sum(bone => bone.Points);
        int gain = Math.Abs(mine - his);
        if (his > mine) _myScore += gain;
        if (mine > his) _hisScore += gain;
        bool blocked = _passes == 2;
        bool won = blocked ? mine < his : _mine.Count == 0;
        _result = blocked && mine == his ? "Рыба. Ничья"
            : MatchOver ? (won ? "Вы выиграли серию!" : "Бабай выиграл серию")
            : won ? $"Вы выиграли  +{gain}" : $"Бабай выиграл  +{gain}";
        _message = (blocked ? "Рыба. " : "") + $"Осталось очков у вас — {mine}, у бабая — {his}";
        BeginTurn();
    }

    // Babai can count his own spots and preserve replies at either open end.
    // He cannot inspect the stock or the player's hand to decide what to play.
    private void BabaiMove()
    {
        int best = -1;
        bool first = false;
        float value = float.NegativeInfinity;
        for (int i = 0; i < _his.Count; i++)
        {
            var bone = _his[i];
            var ends = Fits(bone);
            if ((ends & Ends.First) != 0) Consider(true);
            if ((ends & Ends.Last) != 0) Consider(false);

            void Consider(bool left)
            {
                int a = bone.A, b = bone.B;
                if (_line.Count > 0)
                {
                    int old = left ? _line[0].A : _line[^1].B;
                    a = old == bone.A ? bone.B : bone.A;
                    b = left ? _line[^1].B : _line[0].A;
                }
                int replies = _his.Count(other => other != bone && (other.Fits(a) || other.Fits(b)));
                float score = bone.Points + replies * 3 + (bone.A == bone.B ? 2 : 0) + _random.RandfRange(0, 3f);
                if (score <= value) return;
                (best, first, value) = (i, left, score);
            }
        }
        if (best >= 0) Lay(best, first);
        else DrawOrPass();
    }

    public override void _Process(double delta)
    {
        if (_close is null || _rules || !IsVisibleInTree()) return;
        if (_settle > 0)
        {
            _settle = Mathf.Max(0, _settle - (float)delta);
            QueueRedraw();
            if (_settle == 0 && (!_babai || _finished)) SetProcess(false);
        }
        if (_babai && !_finished && (_thinkTime -= (float)delta) <= 0) BabaiMove();
    }

    private void Tap(bool quiet = false)
    {
        if (_replaying || _sound is null) return;
        _sound.PitchScale = _random.RandfRange(.96f, 1.09f);
        _sound.VolumeDb = quiet ? -21f : -14f;
        UiFoley.Play(_sound, "wood_tap");
    }

    private void SelectBone(int index)
    {
        if (!MyTurn || index < 0 || index >= _mine.Count) return;
        var ends = Fits(_mine[index]);
        if (ends == Ends.None) return;
        _selected = index;
        if (ends == Ends.Both)
        {
            _choosing = true;
            _first = true;
            QueueRedraw();
        }
        else Lay(index, ends == Ends.First);
    }

    private void Navigate(int step)
    {
        if (_choosing) _first = step < 0;
        else if (MyTurn && _selected >= 0)
        {
            do _selected = (_selected + step + _mine.Count) % _mine.Count;
            while (Fits(_mine[_selected]) == Ends.None);
        }
        QueueRedraw();
    }

    private void Confirm()
    {
        if (_finished) Deal();
        else if (NeedDrawOrPass) DrawOrPass();
        else if (_choosing) Lay(_selected, _first);
        else SelectBone(_selected);
    }

    private void ToggleRules()
    {
        _rules = !_rules;
        _hover = default;
        MouseDefaultCursorShape = CursorShape.Arrow;
        SetProcess(!_rules && ((_babai && !_finished) || _settle > 0));
        QueueRedraw();
    }

    private void Leave()
    {
        var close = _close;
        _close = null;
        SetProcess(false);
        close?.Invoke(CaptureMatch());
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (_close is null || !IsVisibleInTree()) return;
        if (inputEvent.IsActionPressed("pause") || inputEvent.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            Leave();
            return;
        }
        if (inputEvent is InputEventKey or InputEventJoypadButton or InputEventJoypadMotion or InputEventAction)
        {
            GetViewport().SetInputAsHandled();
            if (inputEvent is InputEventJoypadMotion || !inputEvent.IsPressed() || inputEvent.IsEcho()) return;
            if (inputEvent is InputEventKey { Keycode: Key.F1 }) { ToggleRules(); return; }
            bool accept = inputEvent.IsActionPressed("ui_accept");
            if (_rules) { if (accept) ToggleRules(); return; }
            _hover = default;
            MouseDefaultCursorShape = CursorShape.Arrow;
            if (accept) Confirm();
            else if (inputEvent.IsActionPressed("ui_left")) Navigate(-1);
            else if (inputEvent.IsActionPressed("ui_right")) Navigate(1);
            else if (inputEvent is InputEventKey { Keycode: Key.Backspace or Key.Down }) { _choosing = false; QueueRedraw(); }
            return;
        }
        if (inputEvent is not InputEventMouse mouse) return;
        GetViewport().SetInputAsHandled();
        var hit = HitTest((mouse.Position - BoardOrigin) / BoardScale);
        if (hit != _hover)
        {
            _hover = hit;
            MouseDefaultCursorShape = hit.Area == Area.None ? CursorShape.Arrow : CursorShape.PointingHand;
            if (!_choosing && hit.Area == Area.Hand) _selected = hit.Index;
            if (hit.Area is Area.First or Area.Last) _first = hit.Area == Area.First;
            QueueRedraw();
        }
        if (mouse is not InputEventMouseButton { Pressed: true } button) return;
        if (button.ButtonIndex == MouseButton.Right) { _choosing = false; QueueRedraw(); return; }
        if (button.ButtonIndex != MouseButton.Left) return;
        switch (hit.Area)
        {
            case Area.Exit: Leave(); break;
            case Area.Help: ToggleRules(); break;
            case Area.Hand: SelectBone(hit.Index); break;
            case Area.First: Lay(_selected, true); break;
            case Area.Last: Lay(_selected, false); break;
            case Area.Confirm: Confirm(); break;
        }
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (_close is not null && IsVisibleInTree()) GetViewport().SetInputAsHandled();
    }
}
